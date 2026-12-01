using System.Collections.Generic;
using SCTelemetry.Core;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.Live;
using UnityEngine;

namespace SCTelemetry.UI
{
    /// <summary>
    /// Overlay de depuración (IMGUI) para la fase 1: estado de la fuente, contadores y últimos eventos.
    /// Se sustituirá por el dashboard de UI Toolkit en la fase 2.
    /// </summary>
    public sealed class TelemetryDebugOverlay : MonoBehaviour
    {
        [SerializeField, Min(5)] private int maxLines = 40;
        [SerializeField] private bool showCatchUpEvents = true;
        [SerializeField] private KeyCode toggleKey = KeyCode.F1;
        [Tooltip("Visible al arrancar. El dashboard es la vista principal; este overlay es para depurar (F1).")]
        [SerializeField] private bool startVisible;

        private readonly LinkedList<string> _lines = new LinkedList<string>();
        private readonly Dictionary<string, int> _counts = new Dictionary<string, int>();
        private TelemetryHub _hub;
        private bool _visible = true;
        private Vector2 _scroll;
        private GUIStyle _mono;

        private void Start()
        {
            _visible = startVisible;
            _hub = TelemetryHub.Instance;
            if (_hub == null)
            {
                Debug.LogWarning("[Telemetry] TelemetryDebugOverlay necesita un TelemetryHub en la escena.", this);
                enabled = false;
                return;
            }
            _hub.Bus.AnyEvent += OnEvent;
        }

        private void OnDestroy()
        {
            if (_hub != null)
                _hub.Bus.AnyEvent -= OnEvent;
        }

        private void OnEvent(TelemetryEvent e)
        {
            string name = e.GetType().Name.Replace("Event", string.Empty);
            _counts.TryGetValue(name, out var c);
            _counts[name] = c + 1;

            if (e.IsCatchUp && !showCatchUpEvents) return;

            _lines.AddFirst((e.IsCatchUp ? "· " : "● ") + e);
            while (_lines.Count > maxLines)
                _lines.RemoveLast();
        }

        private void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(toggleKey)) _visible = !_visible;
#elif ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && toggleKey == KeyCode.F1 && kb.f1Key.wasPressedThisFrame) _visible = !_visible;
#endif
        }

        private void OnGUI()
        {
            if (!_visible || _hub == null) return;
            _mono ??= new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = false, richText = false };

            var area = new Rect(10, 10, Mathf.Min(Screen.width - 20, 1100), Screen.height - 20);
            GUILayout.BeginArea(area, GUI.skin.box);

            GUILayout.Label($"SC Telemetry — gRPC: {_hub.LiveState}   |   Game.log: {_hub.Status}");
            DrawLive(_hub.Live);
            var p = _hub.Pipeline;
            if (p != null)
                GUILayout.Label($"Líneas: {p.LinesRead:N0}   Eventos: {_hub.EventsPublished:N0}   " +
                                $"Sin parsear: {p.Parser.LinesUnparsed:N0}   En cola: {p.PendingEvents}");

            var sb = new System.Text.StringBuilder();
            foreach (var kv in _counts) sb.Append(kv.Key).Append('=').Append(kv.Value).Append("  ");
            GUILayout.Label(sb.ToString(), _mono);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Live", GUILayout.Width(80))) Restart(TelemetrySourceMode.Live);
            if (GUILayout.Button("Replay", GUILayout.Width(80))) Restart(TelemetrySourceMode.Replay);
            GUILayout.Label("  (● directo · histórico)   F1 oculta");
            GUILayout.EndHorizontal();

            _scroll = GUILayout.BeginScrollView(_scroll);
            foreach (var l in _lines)
                GUILayout.Label(l, _mono);
            GUILayout.EndScrollView();

            GUILayout.EndArea();
        }

        private void DrawLive(LiveTelemetrySnapshot s)
        {
            if (s.FrameCount == 0)
            {
                GUILayout.Label("  Sin telemetría en directo todavía.", _mono);
                return;
            }

            var v = s.Vehicle;
            var i = v?.Flight?.Instruments;
            var a = s.Actor;
            GUILayout.Label($"  Tramas: {s.FrameCount:N0}   Última: {s.LastFrameUtc:HH:mm:ss.fff}", _mono);
            if (v != null)
                GUILayout.Label($"  Nave: {v.Manufacturer} {v.Name} ({v.Kind})   Aterrizada: {v.Flight?.State?.IsLanded}   Tren: {v.Flight?.State?.Gear}", _mono);
            if (i != null)
                GUILayout.Label($"  Vel {i.Speed:0.0}  H2 {i.HydrogenFuel:0.###}  QT {i.QuantumFuel:0.###}  Alt {i.Altitude:0}  Radar {i.RadarAltitude:0}  Rumbo {i.Heading:0}  G {i.GMeter}", _mono);
            if (a?.Vitals != null)
                GUILayout.Label($"  Salud {a.Vitals.Health}  O2 {a.Vitals.Oxygen}  Pulso {a.Vitals.HeartRate:0}  Temp ext {a.Environment?.ExternalTemperature:0.#}", _mono);
            if (a?.State != null)
                GUILayout.Label($"  {a.State.Locomotion} / {a.State.CrewRole}  Asiento: {a.State.SeatName}  aUEC: {a.State.UecBalance:N0}", _mono);
        }

        private void Restart(TelemetrySourceMode mode)
        {
            _lines.Clear();
            _counts.Clear();
            _hub.Restart(mode);
        }
    }
}
