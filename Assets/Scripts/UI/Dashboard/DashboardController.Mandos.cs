using System;
using System.Collections.Generic;
using System.Linq;
using SCTelemetry.Core;
using SCTelemetry.Telemetry.Controls;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.Localization;
using SCTelemetry.Telemetry.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>
    /// Pestaña MANDOS: botones que pulsan las teclas del juego (con el estado real de cada sistema) y cronómetros.
    /// En la tablet, los botones se piden al PC (si allí se permite).
    /// </summary>
    public sealed partial class DashboardController
    {
        private const float DangerHoldSeconds = 1f;

        private sealed class ControlButton
        {
            public ControlDef Def;
            public VisualElement Root;
            public Label Key;
            public VisualElement Fill;
        }

        private readonly List<ControlButton> _controls = new List<ControlButton>();
        private Label _mnStatus;
        private ControlButton _holding;
        private float _holdStart;
        private float _nextControls;
        private string _bindingsStamp;

        private VisualElement _timerList;
        private Label _timerNote;
        private TextField _timerName, _timerDuration;
        private int _timersVersion = -1;
        private readonly Dictionary<string, (Label left, VisualElement bar, VisualElement row)> _timerRows =
            new Dictionary<string, (Label, VisualElement, VisualElement)>();

        /// <summary>Nave del último snapshot, solo si es reciente (lo pone RefreshLive).</summary>
        private VehicleTelemetry _mnVehicle;

        private bool IsTablet => _hub != null && _hub.Role == TelemetryRole.Remote;

        private void BuildControls()
        {
            var host = _root.Q("mn-panel");
            if (host == null) return;
            _controls.Clear();
            _holding = null;
            var panel = Ui.Scroll(host);

            // Cabecera: subpáginas, la última pulsación (en pequeño) y las herramientas
            var header = Ui.Box(panel, "ctl-header");
            _pageButtons.Clear();
            foreach (var (id, title, _) in ControlPanel.Pages)
            {
                string pid = id;
                var b = new Button(() => ShowControlPage(pid)) { text = Loc.T(title) };
                b.AddToClassList("ctl-page-btn");
                header.Add(b);
                _pageButtons[id] = b;
            }
            _mnStatus = Ui.Label(header, "mn-status");
            _mnStatus.enableRichText = false;
            _mnStatus.text = "";
            _mnStatus.tooltip = Loc.T(IsTablet
                ? "Los botones se pulsan en el PC, en la ventana del juego."
                : "Al pulsar un botón, el juego pasa a primer plano y recibe tu tecla asignada.");
            if (!IsTablet)
            {
                var tools = Ui.Box(header, "ctl-tools");
                Toggle(tools, "Tablets", () => _hub.Settings.tabletControl, v => _hub.SetTabletControl(v));
                tools[tools.childCount - 1].tooltip = Loc.T("Permitir que las tablets pulsen estos botones");
                _remapButton = new Button(ToggleRemap) { text = Loc.T("CAMBIAR TECLAS") };
                _remapButton.AddToClassList("btn");
                _remapButton.AddToClassList("btn-small");
                tools.Add(_remapButton);
                _remapHelp = Ui.Label(panel, "list-sub ctl-remap-help",
                    "Toca un botón y pulsa la tecla que hace eso en el juego. Solo cambia lo que envía la app, no los controles del juego.");
                Ui.Show(_remapHelp, false);
                BuildCapture(panel);
            }

            var bar = Ui.Box(panel, "ctl-bar");
            foreach (var d in ControlPanel.Bar) AddControl(bar, d);

            // Columna derecha: sistemas y escudos
            var sysHost = _root.Q("mn-systems");
            var sys = sysHost != null ? (VisualElement)Ui.Scroll(sysHost) : panel;

            _pageBoxes.Clear();
            foreach (var (pageId, _, defs) in ControlPanel.Pages)
            {
                var subs = Ui.Box(panel, "ctl-subs");
                _pageBoxes[pageId] = subs;
                foreach (var group in defs.GroupBy(d => d.Group))
                {
                    var sub = Ui.Box(group.Key == "SISTEMAS" ? sys : subs, "ctl-sub");
                    Ui.Label(sub, "ctl-sub-title", group.Key);
                    var grid = Ui.Box(sub, "ctl-grid");
                    if (group.Key == "PELIGRO")
                    {
                        sub.AddToClassList("ctl-danger-zone");
                        foreach (var d in group) AddControl(grid, d);
                        Ui.Label(sub, "list-sub", "Mantén pulsado un segundo para confirmar.");
                        continue;
                    }
                    foreach (var d in group) AddControl(grid, d);
                    if (group.Key == "SISTEMAS") { sub.AddToClassList("ctl-sub-systems"); BuildShields(sys); }
                    if (group.Key == "EMOTES")
                        Ui.Label(sub, "list-sub", "Se escriben en el chat del juego (/wave...): no hace falta asignarles tecla.");
                }
            }
            ShowControlPage(_controlPage);

            BuildTimers();
            if (_hub != null)
            {
                _hub.TimerFinished -= OnTimerFinished;
                _hub.TimerFinished += OnTimerFinished;
            }
            _bindingsStamp = null;
        }

        private string _controlPage = "vuelo";
        private readonly Dictionary<string, Button> _pageButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, VisualElement> _pageBoxes = new Dictionary<string, VisualElement>();

        private void ShowControlPage(string id)
        {
            if (!_pageBoxes.ContainsKey(id)) id = "vuelo";
            _controlPage = id;
            foreach (var kv in _pageBoxes) Ui.Show(kv.Value, kv.Key == id);
            foreach (var kv in _pageButtons) kv.Value.EnableInClassList("ctl-page-active", kv.Key == id);
        }

        private void AddControl(VisualElement parent, ControlDef d)
        {
            var root = Ui.Box(parent, "ctl");
            if (d.Danger) root.AddToClassList("ctl-danger");
            var fill = Ui.Box(root, "ctl-fill");
            fill.pickingMode = PickingMode.Ignore;
            var icon = new IconElement(Enum.TryParse(d.Icon, out IconKind k) ? k : IconKind.Settings, 22) { pickingMode = PickingMode.Ignore, Color = d.Danger ? new Color(1f, 0.55f, 0.55f) : new Color(1f, 0.69f, 0.18f) };
            root.Add(icon);
            var label = Ui.Label(root, "ctl-label", d.Label);
            label.pickingMode = PickingMode.Ignore;
            var key = Ui.Label(root, "ctl-key");
            key.pickingMode = PickingMode.Ignore;
            var b = new ControlButton { Def = d, Root = root, Key = key, Fill = fill };
            _controls.Add(b);

            if (d.Danger)
            {
                root.RegisterCallback<PointerDownEvent>(_ => { if (_remapMode) return; _holding = b; _holdStart = Time.unscaledTime; });
                root.RegisterCallback<PointerUpEvent>(_ => CancelHold(b));
                root.RegisterCallback<PointerLeaveEvent>(_ => CancelHold(b));
            }
            else root.RegisterCallback<ClickEvent>(_ => { if (_remapMode) StartCapture(d); else Fire(b); });
            if (d.Danger) root.RegisterCallback<ClickEvent>(_ => { if (_remapMode) StartCapture(d); });
        }

        // ═══════════════════════ Escudos ═══════════════════════

        private ShieldView _shieldView;
        private Label _shieldKeys;

        private void BuildShields(VisualElement subs)
        {
            var sub = Ui.Box(subs, "ctl-sub ctl-sub-shields");
            Ui.Label(sub, "ctl-sub-title", "ESCUDOS");
            _shieldView = new ShieldView();
            sub.Add(_shieldView);
            _shieldKeys = Ui.Label(sub, "ctl-key shield-keys");
            _shieldView.Pressed += z =>
            {
                var def = z switch
                {
                    ShieldView.Zone.Front => ControlPanel.Shields[0],
                    ShieldView.Zone.Back => ControlPanel.Shields[1],
                    ShieldView.Zone.Left => ControlPanel.Shields[2],
                    ShieldView.Zone.Right => ControlPanel.Shields[3],
                    _ => ControlPanel.Shields[4],
                };
                if (_remapMode) StartCapture(def);
                else FireAction(def, null);
            };
        }

        private void RefreshShieldKeys(KeyBindings kb)
        {
            if (_shieldKeys == null) return;
            var parts = ControlPanel.Shields.Select(d =>
            {
                var b = kb.Find(d.Action);
                return Loc.T(d.Label) + " " + (b?.Bound == true ? b.Display : "—");
            });
            _shieldKeys.text = string.Join("  ·  ", parts);
        }

        private void CancelHold(ControlButton b)
        {
            if (_holding != b) return;
            _holding = null;
            b.Fill.style.width = Length.Percent(0);
        }

        private void Fire(ControlButton b) => FireAction(b.Def, b.Root);

        private async void FireAction(ControlDef def, VisualElement root)
        {
            var sink = _hub?.Actions;
            if (sink == null)
            {
                Ui.Set(_mnStatus, IsTablet ? "Sin conexión con el PC." : "Acciones no disponibles.");
                return;
            }
            root?.AddToClassList("ctl-sent");
            try
            {
                var r = await sink.TriggerAsync(def.Action);
                TelemetryAudioAlerts.Instance?.PlayClick(r.Success);
                if (_mnStatus == null) return;
                if (r.Success) _mnStatus.text = Loc.T(def.Label) + (string.IsNullOrEmpty(r.Message) ? "" : " · " + r.Message);
                else _mnStatus.text = Loc.T("No enviado") + ": " + Loc.T(string.IsNullOrEmpty(r.Message) ? r.Status.ToString() : r.Message);
                root?.EnableInClassList("ctl-failed", !r.Success);
            }
            catch (Exception ex)
            {
                if (_mnStatus != null) _mnStatus.text = Loc.T("No enviado") + ": " + ex.Message;
            }
            finally
            {
                root?.schedule.Execute(() => root.RemoveFromClassList("ctl-sent")).StartingIn(250);
            }
        }

        private void RefreshControls()
        {
            if (_controls.Count == 0) return;

            // Pulsación larga de los botones peligrosos
            if (_holding != null)
            {
                float p = (Time.unscaledTime - _holdStart) / DangerHoldSeconds;
                _holding.Fill.style.width = Length.Percent(Mathf.Clamp01(p) * 100f);
                if (p >= 1f)
                {
                    var b = _holding;
                    CancelHold(b);
                    Fire(b);
                }
            }

            if (Time.unscaledTime < _nextControls) return;
            _nextControls = Time.unscaledTime + 0.25f;

            var vehicle = _mnVehicle;
            foreach (var c in _controls)
            {
                var st = ControlPanel.StateOf(c.Def.StateKey, vehicle);
                Ui.Show(c.Root, st != ControlState.NotAvailable);
                bool alert = st == ControlState.On && c.Def.AlertWhenOn;
                c.Root.EnableInClassList("ctl-on", st == ControlState.On && !alert);
                c.Root.EnableInClassList("ctl-alert", alert);
                c.Root.EnableInClassList("ctl-moving", st == ControlState.Moving);
            }
            if (_shieldView != null)
            {
                var shields = ControlPanel.StateOf("shields", vehicle);
                _shieldView.SetPowered(shields == ControlState.None ? (bool?)null : shields == ControlState.On);
                // Holograma de la nave en la que vas sentado; a pie, la silueta genérica
                var st = _hub.State;
                string cls = vehicle != null ? GameState.ParseVehicle(vehicle.Name, vehicle.ClassName).ClassName
                    : st?.SeatRole != null ? st.CurrentVehicle?.ClassName : null;
                _shieldView.SetShip(cls);
            }

            // Teclas asignadas (solo en el PC, que es quien las pulsa). Se relee si cambia el perfil del juego.
            if (!IsTablet)
            {
                var kb = _hub.Keyboard.Bindings;
                string stamp = _hub.ActionMapsPath + "|" + kb.GetHashCode() + "|" + _hub.KeyOverrides.Version;
                if (stamp != _bindingsStamp)
                {
                    _bindingsStamp = stamp;
                    foreach (var c in _controls)
                    {
                        if (KeyBindings.IsChat(c.Def.Action))
                        {
                            c.Key.text = c.Def.Action.Substring(KeyBindings.ChatPrefix.Length);
                            continue;
                        }
                        var bind = kb.Find(c.Def.Action);
                        bool bound = bind?.Bound == true;
                        c.Key.text = bound ? bind.Display : Loc.T("sin tecla");
                        c.Root.EnableInClassList("ctl-unbound", !bound);
                        c.Root.tooltip = bound ? "" : Loc.T("Asígnale una tecla en Opciones → Controles del juego.");
                        c.Root.EnableInClassList("ctl-fromapp", bind?.FromApp == true);
                    }
                    RefreshShieldKeys(kb);
                }
            }
            else
            {
                foreach (var c in _controls) Ui.Show(c.Key, false);
                Ui.Show(_shieldKeys, false);
            }

            RefreshTimers();
        }

        // ═══════════════════════ Cronómetros ═══════════════════════

        private void BuildTimers()
        {
            var host = _root.Q("mn-timers");
            if (host == null) return;
            _timerRows.Clear();
            _timersVersion = -1;
            // Arriba atajos y formulario; debajo la lista, que se desplaza (rueda, arrastre o barra fina)
            var layout = Ui.Box(host, "timer-layout");
            var sc = Ui.Box(layout, "timer-controls");
            var listScroll = Ui.Scroll(layout);
            listScroll.AddToClassList("timer-scroll");
            listScroll.verticalScrollerVisibility = ScrollerVisibility.Auto;

            // Todo en una línea: atajos (cuantanio 15 y 20 min), nombre, duración e iniciar
            var form = Ui.Box(sc, "timer-form");
            foreach (var (name, duration) in TimerStore.Presets)
            {
                var b = new Button(() => StartTimer(name, duration)) { text = TimerStore.Format(duration), tooltip = Loc.T(name) };
                b.AddToClassList("btn");
                b.AddToClassList("btn-small");
                b.AddToClassList("timer-preset");
                form.Add(b);
            }
            _timerName = new TextField { value = "" };
            _timerName.AddToClassList("timer-input");
            _timerName.textEdition.placeholder = Loc.T("Nombre");
            form.Add(_timerName);
            _timerDuration = new TextField { value = "" };
            _timerDuration.AddToClassList("timer-input");
            _timerDuration.AddToClassList("timer-input-short");
            _timerDuration.textEdition.placeholder = Loc.T("18h 20m");
            form.Add(_timerDuration);
            var go = new Button(StartCustomTimer) { text = Loc.T("Iniciar") };
            go.AddToClassList("btn");
            go.AddToClassList("btn-small");
            form.Add(go);

            _timerNote = Ui.Label(sc, "list-sub timer-note");
            _timerNote.text = "";
            _timerNote.tooltip = Loc.T("Siguen contando con la app cerrada: al volver verás si ya están listos.");
            _timerList = Ui.Box(listScroll, "timer-list");
            RefreshTimers();
        }

        private void StartCustomTimer()
        {
            var d = TimerStore.ParseDuration(_timerDuration?.value);
            if (d == null)
            {
                Ui.Set(_timerNote, "Duración no válida. Ejemplos: 15, 1:30, 18h 20m.");
                return;
            }
            StartTimer(_timerName?.value, d.Value);
            if (_timerName != null) _timerName.value = "";
            if (_timerDuration != null) _timerDuration.value = "";
        }

        private void StartTimer(string name, TimeSpan duration)
        {
            if (_hub == null) return;
            _hub.Timers.Start(name, duration, DateTime.UtcNow);
            _timerNote.text = "";
            RefreshTimers();
        }

        private void OnTimerFinished(GameTimer t)
        {
            if (_timerNote != null) _timerNote.text = Loc.T("Listo") + ": " + t.Name;
            _timersVersion = -1;
        }

        private void RefreshTimers()
        {
            if (_timerList == null || _hub == null) return;
            var store = _hub.Timers;
            var now = DateTime.UtcNow;
            if (store.Version != _timersVersion)
            {
                _timersVersion = store.Version;
                _timerList.Clear();
                _timerRows.Clear();
                var timers = store.Sorted();
                if (timers.Count == 0) Ui.Label(_timerList, "list-sub", "Sin cronómetros.");
                foreach (var t in timers)
                {
                    // Una línea por cronómetro: nombre, barra, tiempo y quitar; la hora de fin, al pasar por encima
                    var row = Ui.Box(_timerList, "timer-row");
                    row.tooltip = Loc.T("Termina") + " " + t.EndUtc.ToLocalTime().ToString("ddd dd/MM HH:mm", Loc.Culture);
                    var name = Ui.Label(row, "timer-name");
                    name.text = t.Name; // nombre del jugador: sin traducir
                    var track = Ui.Box(row, "timer-track");
                    var bar = Ui.Box(track, "timer-bar");
                    var left = Ui.Label(row, "timer-left");
                    string id = t.Id;
                    var del = new Button(() => { _hub.Timers.Remove(id); RefreshTimers(); }) { text = "✕" };
                    del.AddToClassList("btn");
                    del.AddToClassList("btn-small");
                    del.AddToClassList("timer-del");
                    row.Add(del);
                    _timerRows[t.Id] = (left, bar, row);
                }
            }
            foreach (var t in store.Timers)
            {
                if (!_timerRows.TryGetValue(t.Id, out var r)) continue;
                bool done = t.IsDone(now);
                r.left.text = done ? Loc.T("¡LISTO!") : TimerStore.Format(t.Remaining(now));
                r.bar.style.width = Length.Percent(t.Progress(now) * 100f);
                r.row.EnableInClassList("timer-done", done);
            }
        }
    }
}
