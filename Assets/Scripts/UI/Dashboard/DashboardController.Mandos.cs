using System;
using System.Collections.Generic;
using System.Linq;
using SCTelemetry.Core;
using SCTelemetry.Telemetry.Controls;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.Localization;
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

            _mnStatus = Ui.Label(panel, "list-sub mn-status");
            _mnStatus.enableRichText = false;
            Ui.Set(_mnStatus, IsTablet
                ? "Los botones se pulsan en el PC, en la ventana del juego."
                : "Al pulsar un botón, el juego pasa a primer plano y recibe tu tecla asignada.");
            if (!IsTablet)
                Toggle(panel, "Permitir que las tablets pulsen estos botones", () => _hub.Settings.tabletControl, v => _hub.SetTabletControl(v));

            var bar = Ui.Box(panel, "ctl-bar");
            foreach (var d in ControlPanel.Bar) AddControl(bar, d);

            foreach (var group in ControlPanel.Flight.GroupBy(d => d.Group))
            {
                Ui.Label(panel, "section-label", group.Key);
                var grid = Ui.Box(panel, "ctl-grid");
                if (group.Key == "PELIGRO")
                {
                    grid.AddToClassList("ctl-danger-zone");
                    Ui.Label(panel, "list-sub", "Mantén pulsado un segundo para confirmar.");
                }
                foreach (var d in group) AddControl(grid, d);
            }

            BuildTimers();
            if (_hub != null)
            {
                _hub.TimerFinished -= OnTimerFinished;
                _hub.TimerFinished += OnTimerFinished;
            }
            _bindingsStamp = null;
        }

        private void AddControl(VisualElement parent, ControlDef d)
        {
            var root = Ui.Box(parent, "ctl");
            if (d.Danger) root.AddToClassList("ctl-danger");
            var fill = Ui.Box(root, "ctl-fill");
            fill.pickingMode = PickingMode.Ignore;
            var icon = new IconElement(Enum.TryParse(d.Icon, out IconKind k) ? k : IconKind.Settings, 22) { pickingMode = PickingMode.Ignore };
            root.Add(icon);
            var label = Ui.Label(root, "ctl-label", d.Label);
            label.pickingMode = PickingMode.Ignore;
            var key = Ui.Label(root, "ctl-key");
            key.pickingMode = PickingMode.Ignore;
            var b = new ControlButton { Def = d, Root = root, Key = key, Fill = fill };
            _controls.Add(b);

            if (d.Danger)
            {
                root.RegisterCallback<PointerDownEvent>(_ => { _holding = b; _holdStart = Time.unscaledTime; });
                root.RegisterCallback<PointerUpEvent>(_ => CancelHold(b));
                root.RegisterCallback<PointerLeaveEvent>(_ => CancelHold(b));
            }
            else root.RegisterCallback<ClickEvent>(_ => Fire(b));
        }

        private void CancelHold(ControlButton b)
        {
            if (_holding != b) return;
            _holding = null;
            b.Fill.style.width = Length.Percent(0);
        }

        private async void Fire(ControlButton b)
        {
            var sink = _hub?.Actions;
            if (sink == null)
            {
                Ui.Set(_mnStatus, IsTablet ? "Sin conexión con el PC." : "Acciones no disponibles.");
                return;
            }
            b.Root.AddToClassList("ctl-sent");
            try
            {
                var r = await sink.TriggerAsync(b.Def.Action);
                if (_mnStatus == null) return;
                if (r.Success) _mnStatus.text = Loc.T(b.Def.Label) + (string.IsNullOrEmpty(r.Message) ? "" : " · " + r.Message);
                else _mnStatus.text = Loc.T("No enviado") + ": " + Loc.T(string.IsNullOrEmpty(r.Message) ? r.Status.ToString() : r.Message);
                b.Root.EnableInClassList("ctl-failed", !r.Success);
            }
            catch (Exception ex)
            {
                if (_mnStatus != null) _mnStatus.text = Loc.T("No enviado") + ": " + ex.Message;
            }
            finally
            {
                b.Root.schedule.Execute(() => b.Root.RemoveFromClassList("ctl-sent")).StartingIn(250);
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
                c.Root.EnableInClassList("ctl-on", st == ControlState.On);
                c.Root.EnableInClassList("ctl-moving", st == ControlState.Moving);
            }

            // Teclas asignadas (solo en el PC, que es quien las pulsa). Se relee si cambia el perfil del juego.
            if (!IsTablet)
            {
                var kb = _hub.Keyboard.Bindings;
                string stamp = _hub.ActionMapsPath + "|" + kb.GetHashCode();
                if (stamp != _bindingsStamp)
                {
                    _bindingsStamp = stamp;
                    foreach (var c in _controls)
                    {
                        var bind = kb.Find(c.Def.Action);
                        bool bound = bind?.Bound == true;
                        c.Key.text = bound ? bind.Display : Loc.T("sin tecla");
                        c.Root.EnableInClassList("ctl-unbound", !bound);
                        c.Root.tooltip = bound ? "" : Loc.T("Asígnale una tecla en Opciones → Controles del juego.");
                    }
                }
            }
            else Ui.Show(_controls[0].Key, false);

            RefreshTimers();
        }

        // ═══════════════════════ Cronómetros ═══════════════════════

        private void BuildTimers()
        {
            var host = _root.Q("mn-timers");
            if (host == null) return;
            var sc = Ui.Scroll(host);
            _timerRows.Clear();
            _timersVersion = -1;

            var presets = Ui.Box(sc, "timer-presets");
            foreach (var (name, duration) in TimerStore.Presets)
            {
                var b = new Button(() => StartTimer(name, duration)) { text = Loc.T(name) + " · " + TimerStore.Format(duration) };
                b.AddToClassList("btn");
                b.AddToClassList("btn-small");
                presets.Add(b);
            }

            var form = Ui.Box(sc, "timer-form");
            _timerName = new TextField { value = "" };
            _timerName.AddToClassList("timer-input");
            _timerName.textEdition.placeholder = Loc.T("Nombre (p. ej. Refinería)");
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

            _timerNote = Ui.Label(sc, "list-sub");
            Ui.Set(_timerNote, "Siguen contando con la app cerrada: al volver verás si ya están listos.");
            _timerList = Ui.Box(sc, "timer-list");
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
            Ui.Set(_timerNote, "Siguen contando con la app cerrada: al volver verás si ya están listos.");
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
                    var row = Ui.Box(_timerList, "timer-row");
                    var top = Ui.Box(row, "timer-top");
                    var name = Ui.Label(top, "timer-name");
                    name.text = t.Name; // nombre del jugador: sin traducir
                    var left = Ui.Label(top, "timer-left");
                    string id = t.Id;
                    var del = new Button(() => { _hub.Timers.Remove(id); RefreshTimers(); }) { text = "✕" };
                    del.AddToClassList("btn");
                    del.AddToClassList("btn-small");
                    del.AddToClassList("timer-del");
                    top.Add(del);
                    var track = Ui.Box(row, "timer-track");
                    var bar = Ui.Box(track, "timer-bar");
                    var end = Ui.Label(row, "timer-end");
                    end.text = Loc.T("Termina") + " " + t.EndUtc.ToLocalTime().ToString("ddd dd/MM HH:mm", Loc.Culture);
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
