using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using SCTelemetry.Telemetry.Controls;
using SCTelemetry.Telemetry.Live;

namespace SCTelemetry.Core
{
    /// <summary>
    /// Acciones del juego pulsando sus teclas (como un Stream Deck o un panel táctil): busca la tecla asignada a la
    /// acción (valores por defecto + actionmaps.xml del jugador), pone el juego en primer plano y la pulsa. Solo
    /// Windows. Las teclas van por código de exploración (posición física), que es lo que lee el juego.
    /// </summary>
    public sealed class KeyboardActionSink : IGameActionSink
    {
        private readonly Func<string> _actionMapsPath;
        private readonly KeyOverrides _overrides;
        private int _loadedOverrides = -1;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private KeyBindings _bindings = new KeyBindings();
        private string _loadedPath;
        private DateTime _loadedWrite;

        /// <param name="actionMapsPath">Ruta de actionmaps.xml del canal en uso (puede cambiar con los ajustes).</param>
        /// <param name="overrides">Teclas cambiadas desde la app (prioridad sobre el juego); puede ser null.</param>
        public KeyboardActionSink(Func<string> actionMapsPath, KeyOverrides overrides = null)
        {
            _actionMapsPath = actionMapsPath;
            _overrides = overrides;
        }

        public static bool PlatformSupported =>
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            true;
#else
            false;
#endif

        public bool? Supported => PlatformSupported;

        /// <summary>Asignaciones actuales (relee actionmaps.xml si ha cambiado).</summary>
        public KeyBindings Bindings
        {
            get
            {
                string path = _actionMapsPath?.Invoke();
                try
                {
                    var write = path != null && File.Exists(path) ? File.GetLastWriteTimeUtc(path) : default;
                    int ov = _overrides?.Version ?? 0;
                    if (path != _loadedPath || write != _loadedWrite || ov != _loadedOverrides)
                    {
                        var b = new KeyBindings();
                        if (write != default) b.ApplyActionMaps(File.ReadAllText(path));
                        b.ApplyOverrides(_overrides?.Map);
                        _bindings = b;
                        _loadedPath = path;
                        _loadedWrite = write;
                        _loadedOverrides = ov;
                    }
                }
                catch (Exception) { /* perfil ilegible: quedan los valores por defecto */ }
                return _bindings;
            }
        }

        public Task<IReadOnlyList<TriggerableAction>> ListActionsAsync(CancellationToken ct = default)
        {
            var b = Bindings;
            IReadOnlyList<TriggerableAction> list = KeyBindings.Defaults.Keys
                .Where(a => b.Find(a)?.Bound == true)
                .Select(a => new TriggerableAction { Name = a, Category = "teclado", Holdable = false })
                .ToList();
            return Task.FromResult(list);
        }

        public async Task<GameActionResult> TriggerAsync(string actionName, uint? holdMs = null, CancellationToken ct = default)
        {
            if (!PlatformSupported) return new GameActionResult(GameActionStatus.NotSupported, "Solo en Windows.");
            if (KeyBindings.IsChat(actionName))
            {
                string text = actionName.Substring(KeyBindings.ChatPrefix.Length);
                await _gate.WaitAsync(ct).ConfigureAwait(false);
                try { return await Task.Run(() => TypeChat(text), ct).ConfigureAwait(false); }
                finally { _gate.Release(); }
            }
            var bind = Bindings.Find(actionName);
            if (bind == null) return new GameActionResult(GameActionStatus.UnknownAction, actionName);
            if (!bind.Bound) return new GameActionResult(GameActionStatus.Filtered, "Sin tecla asignada en el juego.");
            if (bind.Keys.Any(k => !KeyNames.IsMouse(k) && !KeyNames.TryScan(k, out _, out _)))
                return new GameActionResult(GameActionStatus.Failed, "Tecla no reconocida: " + bind);

            await _gate.WaitAsync(ct).ConfigureAwait(false); // una pulsación cada vez
            try
            {
                return await Task.Run(() => Press(bind, holdMs), ct).ConfigureAwait(false);
            }
            finally { _gate.Release(); }
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private static GameActionResult Press(KeyBinding bind, uint? holdMs)
        {
            var focus = FocusGame(out bool switched);
            if (focus == null) return Log(new GameActionResult(GameActionStatus.Unavailable, "Star Citizen no está abierto."), bind);
            // Si Windows no deja traerlo al frente, la tecla iría a otra ventana: mejor no pulsar nada
            if (focus == false) return Log(new GameActionResult(GameActionStatus.Failed, "El juego no está en primer plano."), bind);
            // Al recibir el foco, el juego tarda un poco en volver a leer el teclado: una tecla inmediata se pierde
            if (switched) Thread.Sleep(FocusSettleMs);
            _sendFailures = 0;
            int hold = holdMs.HasValue ? (int)holdMs.Value : bind.HoldMs;
            int times = bind.Style == PressStyle.DoubleTap ? 2 : 1;
            var mods = bind.Keys.Where(KeyNames.IsModifier).ToList();
            var main = bind.Keys.Where(k => !KeyNames.IsModifier(k)).ToList();
            try
            {
                foreach (var m in mods) Send(m, down: true);
                if (mods.Count > 0) Thread.Sleep(25);
                for (int i = 0; i < times; i++)
                {
                    foreach (var k in main) Send(k, down: true);
                    Thread.Sleep(hold);
                    foreach (var k in Enumerable.Reverse(main)) Send(k, down: false);
                    if (i + 1 < times) Thread.Sleep(60);
                }
            }
            finally
            {
                if (mods.Count > 0) Thread.Sleep(20);
                foreach (var m in Enumerable.Reverse(mods)) Send(m, down: false);
            }
            if (_sendFailures > 0)
                return Log(new GameActionResult(GameActionStatus.Failed,
                    "Windows ha bloqueado la tecla (¿el juego se ejecuta como administrador?)."), bind);
            return Log(new GameActionResult(GameActionStatus.Ok, bind.Display), bind, switched);
        }

        /// <summary>Comando de chat (emotes): Intro para abrir el chat, el texto y otra vez Intro.</summary>
        private static GameActionResult TypeChat(string text)
        {
            var log = new KeyBinding { Action = "chat", Keys = new List<string> { text }, Style = PressStyle.Tap };
            var focus = FocusGame(out bool switched);
            if (focus == null) return Log(new GameActionResult(GameActionStatus.Unavailable, "Star Citizen no está abierto."), log);
            if (focus == false) return Log(new GameActionResult(GameActionStatus.Failed, "El juego no está en primer plano."), log);
            if (switched) Thread.Sleep(FocusSettleMs);
            _sendFailures = 0;
            // El juego lee el teclado por código de tecla e ignora los caracteres Unicode inyectados: cada letra se
            // envía como la tecla física que la produce con la distribución de teclado del juego ("/" es Mayús+7 en
            // español, otra tecla en inglés)
            IntPtr fg = GetForegroundWindow();
            IntPtr layout = GetKeyboardLayout(fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0);
            Tap("enter");
            Thread.Sleep(400); // que se abra la caja del chat y tome el foco
            foreach (char ch in text)
            {
                TypeChar(ch, layout);
                Thread.Sleep(35);
            }
            Thread.Sleep(150);
            Tap("enter");
            if (_sendFailures > 0)
                return Log(new GameActionResult(GameActionStatus.Failed, "Windows ha bloqueado la tecla (¿el juego se ejecuta como administrador?)."), log);
            return Log(new GameActionResult(GameActionStatus.Ok, text), log, switched);
        }

        private static void Tap(string key)
        {
            Send(key, down: true);
            Thread.Sleep(60);
            Send(key, down: false);
        }

        private static void TypeChar(char ch, IntPtr layout)
        {
            short vk = VkKeyScanEx(ch, layout);
            if (vk == -1) { SendChar(ch, true); SendChar(ch, false); return; } // no está en el teclado: Unicode
            int mods = (vk >> 8) & 0xFF;            // 1 Mayús, 2 Ctrl, 4 Alt
            uint scan = MapVirtualKeyEx((uint)(vk & 0xFF), 0, layout);
            if (scan == 0) { SendChar(ch, true); SendChar(ch, false); return; }
            if ((mods & 2) != 0) SendScan(0x1D, true, false);
            if ((mods & 4) != 0) SendScan(0x38, true, false);
            if ((mods & 1) != 0) SendScan(0x2A, true, false);
            SendScan((ushort)scan, true, false);
            Thread.Sleep(25);
            SendScan((ushort)scan, false, false);
            if ((mods & 1) != 0) SendScan(0x2A, false, false);
            if ((mods & 4) != 0) SendScan(0x38, false, false);
            if ((mods & 2) != 0) SendScan(0x1D, false, false);
        }

        private static void SendScan(ushort scan, bool down, bool extended)
        {
            var input = new INPUT { type = 1 };
            input.u.ki.wScan = scan;
            input.u.ki.dwFlags = 0x0008u | (extended ? 0x0001u : 0u) | (down ? 0u : 0x0002u); // SCANCODE | KEYUP
            if (SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>()) == 0) _sendFailures++;
        }

        private static void SendChar(char ch, bool down)
        {
            var input = new INPUT { type = 1 };
            input.u.ki.wScan = ch;
            input.u.ki.dwFlags = 0x0004u | (down ? 0u : 0x0002u); // UNICODE | KEYUP
            if (SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>()) == 0) _sendFailures++;
        }

        /// <summary>Espera tras traer el juego al frente antes de pulsar (ms).</summary>
        public static int FocusSettleMs = 350;
        [ThreadStatic] private static int _sendFailures;

        // Queda en el registro (Editor.log / Player.log) para poder diagnosticar envíos que el juego no recibe
        private static GameActionResult Log(GameActionResult r, KeyBinding bind, bool switched = false)
        {
            UnityEngine.Debug.Log($"[Mandos] {bind.Action} → {bind} ({bind.Style}, {bind.HoldMs} ms): {r.Status}" +
                                  (string.IsNullOrEmpty(r.Message) ? "" : " · " + r.Message) + (switched ? " · foco cambiado" : ""));
            return r;
        }

        /// <summary>null = el juego no está abierto; false = no se ha podido poner en primer plano.</summary>
        private static bool? FocusGame(out bool switched)
        {
            switched = false;
            // En el Mono de Unity, Process.GetProcessesByName("StarCitizen") no encuentra el juego y MainWindowHandle
            // da 0 (visto en 6000.3): se busca la ventana por su clase ("CryENGINE"; el título es "Star Citizen ", con
            // espacio) y se comprueba que el ejecutable de su proceso sea StarCitizen.exe
            IntPtr game = FindGameWindow();
            if (game == IntPtr.Zero) return null;
            if (GetForegroundWindow() == game) return true;
            switched = true;
            if (IsIconic(game)) ShowWindow(game, 9); // SW_RESTORE

            // Windows solo deja cambiar el primer plano al proceso que lo tiene; este hilo no es el de la ventana de
            // la app, así que se engancha a la cola de entrada del hilo en primer plano mientras se cambia
            IntPtr fg = GetForegroundWindow();
            uint fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0;
            uint me = GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
            try
            {
                BringWindowToTop(game);
                SetForegroundWindow(game);
            }
            finally
            {
                if (attached) AttachThreadInput(me, fgThread, false);
            }
            for (int i = 0; i < 25 && GetForegroundWindow() != game; i++) Thread.Sleep(20);
            return GetForegroundWindow() == game;
        }

        private static IntPtr FindGameWindow()
        {
            IntPtr w = IntPtr.Zero;
            while ((w = FindWindowEx(IntPtr.Zero, w, "CryENGINE", null)) != IntPtr.Zero)
            {
                GetWindowThreadProcessId(w, out uint pid);
                string exe = ProcessImage(pid);
                // Si no se puede leer el ejecutable, basta con la clase de ventana del motor del juego
                if (exe == null || exe.EndsWith("StarCitizen.exe", StringComparison.OrdinalIgnoreCase)) return w;
            }
            return IntPtr.Zero;
        }

        private static string ProcessImage(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new System.Text.StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
            }
            finally { CloseHandle(h); }
        }

        private static void Send(string key, bool down)
        {
            var input = new INPUT();
            if (KeyNames.IsMouse(key))
            {
                input.type = 0; // INPUT_MOUSE
                switch (key)
                {
                    case "mouse1": input.u.mi.dwFlags = down ? 0x0002u : 0x0004u; break;
                    case "mouse2": input.u.mi.dwFlags = down ? 0x0008u : 0x0010u; break;
                    case "mouse3": input.u.mi.dwFlags = down ? 0x0020u : 0x0040u; break;
                    case "mwheel_up": if (!down) return; input.u.mi.dwFlags = 0x0800; input.u.mi.mouseData = 120; break;
                    case "mwheel_down": if (!down) return; input.u.mi.dwFlags = 0x0800; input.u.mi.mouseData = unchecked((uint)-120); break;
                    default: return;
                }
            }
            else
            {
                if (!KeyNames.TryScan(key, out ushort scan, out bool ext)) return;
                input.type = 1; // INPUT_KEYBOARD
                input.u.ki.wScan = scan;
                input.u.ki.dwFlags = 0x0008u | (down ? 0u : 0x0002u) | (ext ? 0x0001u : 0u); // SCANCODE | KEYUP | EXTENDED
            }
            if (SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>()) == 0) _sendFailures++;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT { public uint type; public InputUnion u; }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern short VkKeyScanEx(char ch, IntPtr layout);
        [DllImport("user32.dll")] private static extern uint MapVirtualKeyEx(uint code, uint mapType, IntPtr layout);
        [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint threadId);
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr h, int flags, System.Text.StringBuilder name, ref int size);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
#else
        private static GameActionResult Press(KeyBinding bind, uint? holdMs) =>
            new GameActionResult(GameActionStatus.NotSupported, "Solo en Windows.");

        private static GameActionResult TypeChat(string text) =>
            new GameActionResult(GameActionStatus.NotSupported, "Solo en Windows.");
#endif
    }
}
