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
            var focus = FocusGame();
            if (focus == null) return new GameActionResult(GameActionStatus.Unavailable, "Star Citizen no está abierto.");
            // Si Windows no deja traerlo al frente, la tecla iría a otra ventana: mejor no pulsar nada
            if (focus == false) return new GameActionResult(GameActionStatus.Failed, "El juego no está en primer plano.");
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
            return new GameActionResult(GameActionStatus.Ok, bind.Display);
        }

        /// <summary>null = el juego no está abierto; false = no se ha podido poner en primer plano.</summary>
        private static bool? FocusGame()
        {
            // Process.MainWindowHandle devuelve 0 en el Mono de Unity: se busca la ventana por su clase ("CryENGINE";
            // el título lleva un espacio al final, "Star Citizen ") y se comprueba que sea del proceso del juego
            var pids = new HashSet<uint>();
            foreach (var p in Process.GetProcessesByName("StarCitizen"))
            {
                try { pids.Add((uint)p.Id); } catch (Exception) { }
                finally { p.Dispose(); }
            }
            if (pids.Count == 0) return null;
            IntPtr game = IntPtr.Zero, w = IntPtr.Zero;
            while ((w = FindWindowEx(IntPtr.Zero, w, "CryENGINE", null)) != IntPtr.Zero)
            {
                GetWindowThreadProcessId(w, out uint pid);
                if (pids.Contains(pid)) { game = w; break; }
            }
            if (game == IntPtr.Zero) return false;
            if (GetForegroundWindow() != game)
            {
                if (IsIconic(game)) ShowWindow(game, 9); // SW_RESTORE
                SetForegroundWindow(game);
                Thread.Sleep(80); // que el juego reciba el foco antes de la tecla
            }
            return GetForegroundWindow() == game;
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
            SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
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
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
#else
        private static GameActionResult Press(KeyBinding bind, uint? holdMs) =>
            new GameActionResult(GameActionStatus.NotSupported, "Solo en Windows.");
#endif
    }
}
