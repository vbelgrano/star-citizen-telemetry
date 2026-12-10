using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SCTelemetry.Core;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.State;
using UnityEngine;
using SCTelemetry.Telemetry.Localization;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>
    /// Dashboard principal (UI Toolkit), organizado en pestañas. Solo lee el modelo normalizado:
    /// <see cref="TelemetryHub.Live"/>, <see cref="TelemetryHub.Trends"/> y <see cref="TelemetryHub.State"/>.
    /// Cada pestaña está en su propio fichero parcial (DashboardController.Vuelo.cs, .Nave.cs...).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed partial class DashboardController : MonoBehaviour
    {
        [Tooltip("Refrescos por segundo de los valores en directo.")]
        [SerializeField, Range(2, 60)] private int liveRefreshRate = 15;

        private const string PrefTab = "sct.tab";
        private static CultureInfo Es => Loc.Culture;
        private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(2);

        private static readonly (string id, string title, IconKind icon)[] TabDefs =
        {
            ("vuelo", "VUELO", IconKind.Speed),
            ("nave", "NAVE", IconKind.Ship),
            ("piloto", "PILOTO", IconKind.Person),
            ("navegacion", "NAVEGACIÓN", IconKind.Map),
            ("sesion", "SESIÓN", IconKind.Chart),
            ("historial", "HISTORIAL", IconKind.Clock),
            ("mandos", "MANDOS", IconKind.Power),
            ("ajustes", "AJUSTES", IconKind.Settings),
        };

        private TelemetryHub _hub;
        private VisualElement _root;
        private float _nextLiveRefresh, _nextBlink, _nextAlerts;
        private int _stateVersion = -1;
        private bool _blinkOn;
        private UiLanguage _builtLanguage;

        // Barra superior
        private Label _grpcPill, _logPill, _mode, _shard, _sessionTime, _balance, _balanceDelta;

        // Pestañas y avisos
        private readonly Dictionary<string, VisualElement> _pages = new Dictionary<string, VisualElement>();
        private readonly Dictionary<string, VisualElement> _tabButtons = new Dictionary<string, VisualElement>();
        private readonly Dictionary<string, VisualElement> _tabDots = new Dictionary<string, VisualElement>();
        private string _currentTab;
        private VisualElement _alertBanner;
        private IconElement _alertIcon;
        private Label _alertText;
        private List<ActiveAlert> _alerts = new List<ActiveAlert>();

        /// <summary>Elementos que parpadean (testigos en modo "flashing").</summary>
        private readonly HashSet<VisualElement> _blinking = new HashSet<VisualElement>();

        /// <summary>Resolución de referencia en móvil: la tablet se ve como una ventana de este tamaño en el PC.</summary>
        private static readonly Vector2Int MobileReference = new Vector2Int(1600, 1000);
        private PanelSettings _panel;

        /// <summary>
        /// En PC el panel usa tamaño físico constante (96 ppp = 1:1). En móvil (y en el Device Simulator) se escala por
        /// resolución: los ppp que da Android varían de un dispositivo a otro y el simulador no los reproduce igual.
        /// Se trabaja con una copia para no modificar el asset desde el editor.
        /// </summary>
        private void ConfigurePanel()
        {
            var doc = GetComponent<UIDocument>();
            if (doc.panelSettings == null) return;
            if (_panel == null)
            {
                _panel = Instantiate(doc.panelSettings);
                _panel.name = doc.panelSettings.name + " (runtime)";
                if (Application.isMobilePlatform)
                {
                    _panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                    _panel.referenceResolution = MobileReference;
                    _panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                    _panel.match = 1f;
                }
                doc.panelSettings = _panel;
            }
            float scale = Mathf.Clamp(_hub != null ? _hub.Settings.uiScale : 1f, 0.6f, 1.6f);
            if (!Mathf.Approximately(_panel.scale, scale)) _panel.scale = scale;

            // Paleta para daltonismo: la clase "cb" cambia las variables de color de estado (ver Dashboard.uss)
            if (_root != null)
            {
                if (_paletteRoot == null) _paletteRoot = _root.Q("root");
                _paletteRoot?.EnableInClassList("cb", _hub != null && _hub.Settings.colorBlindPalette);
            }
        }

        private VisualElement _paletteRoot;

        private void OnEnable()
        {
            if (_hub == null) _hub = TelemetryHub.Instance;
            ConfigurePanel();
            _root = GetComponent<UIDocument>().rootVisualElement;
            if (_root == null || _root.Q("root") == null || _root.Q("pages") == null)
            {
                Debug.LogWarning("[Telemetry] DashboardController: el UIDocument no tiene el Dashboard.uxml actual asignado.", this);
                enabled = false;
                return;
            }
            _pages.Clear(); _tabButtons.Clear(); _tabDots.Clear(); _blinking.Clear();

            // Textos fijos del UXML (títulos de tarjetas, cabeceras...). Los creados por código pasan por Ui.Label/Ui.Set.
            if (_hub == null) _hub = TelemetryHub.Instance;
            if (_hub != null) Loc.Language = Loc.Parse(_hub.Settings.language);
            if (_hub != null) _hub.ShipFuelProvider = ShipFuelFor;
            _builtLanguage = Loc.Language;
            _root.Query<TextElement>().ForEach(t => { if (!string.IsNullOrEmpty(t.text)) t.text = Loc.T(t.text); });

            BuildTopBar();
            BuildTabs();
            BuildFlight();
            BuildShip();
            BuildPilot();
            BuildNav();
            BuildSession();
            BuildHistory();
            BuildAway();
            BuildSettings();
            BuildNetwork();
            BuildControls();

            string saved = "vuelo";
            try { saved = PlayerPrefs.GetString(PrefTab, "vuelo"); } catch { /* sin preferencias */ }
            ShowTab(_pages.ContainsKey(saved) ? saved : "vuelo");
        }

        private void Update()
        {
            if (_hub == null) _hub = TelemetryHub.Instance;
            if (_hub == null || _root == null) return;
            if (Loc.Language != _builtLanguage) { Rebuild(); return; }
            ConfigurePanel();
            float now = Time.unscaledTime;
            TickAway(now);

            if (now >= _nextBlink)
            {
                _nextBlink = now + 0.4f;
                _blinkOn = !_blinkOn;
                foreach (var e in _blinking) e.EnableInClassList("dim", !_blinkOn);
            }

            if (now >= _nextLiveRefresh)
            {
                _nextLiveRefresh = now + 1f / liveRefreshRate;
                RefreshTopBar();
                RefreshLive(_hub.Live);
            }

            var state = _hub.State;
            if (state != null && state.Version != _stateVersion)
            {
                _stateVersion = state.Version;
                RefreshState(state);
            }

            RefreshNetwork();
            SaveSettingsIfDirty();
            if (_currentTab == "historial") RefreshHistoryPage();
            if (_currentTab == "sesion") RefreshCharts();
            if (_currentTab == "mandos") RefreshControls();
        }

        /// <summary>
        /// Una rejilla de datos en dos columnas pasa a una sola si no hay sitio (tablet): así los valores largos
        /// ("1 h 12 min", "−12.345") no se pisan con la columna de al lado. USS no tiene media queries.
        /// </summary>
        internal static void MakeResponsiveGrid(VisualElement grid, float minColumnWidth = 175f)
        {
            grid.RegisterCallback<GeometryChangedEvent>(e =>
            {
                float w = e.newRect.width;
                if (w > 0) grid.EnableInClassList("narrow", w < minColumnWidth * 2);
            });
        }

        /// <summary>Scroll de una ListView: arrastrar con el dedo o el ratón, sin rebote y con la barra fina del tema.</summary>
        private static void ConfigureTouchScroll(ListView list)
        {
            var sv = list.Q<ScrollView>();
            if (sv == null) return;
            sv.touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped;
            sv.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            sv.verticalScrollerVisibility = ScrollerVisibility.Auto;
        }

        /// <summary>Vuelve a crear toda la interfaz (p. ej. tras cambiar de idioma) conservando la pestaña actual.</summary>
        private void Rebuild()
        {
            var doc = GetComponent<UIDocument>();
            if (doc == null || doc.visualTreeAsset == null) return;
            doc.rootVisualElement.Clear();
            doc.visualTreeAsset.CloneTree(doc.rootVisualElement);
            _stateVersion = -1;
            _pInjuriesKey = -1;
            _wKey = null;
            ResetHistoryView();
            OnEnable();
        }

        // ═══════════════════════ Barra superior ═══════════════════════

        private void BuildTopBar()
        {
            _grpcPill = _root.Q<Label>("grpc-pill");
            _logPill = _root.Q<Label>("log-pill");
            MakeIconPill(_grpcPill, IconKind.Live);
            MakeIconPill(_logPill, IconKind.LogFile);
            _mode = _root.Q<Label>("mode");
            _shard = _root.Q<Label>("shard");
            _sessionTime = _root.Q<Label>("session-time");
            _balance = _root.Q<Label>("balance");
            _balanceDelta = _root.Q<Label>("balance-delta");
            _balance.tooltip = Loc.T("Saldo (aUEC)");
            _soundPill = _root.Q<Label>("sound-pill");
            _soundPill?.RegisterCallback<ClickEvent>(_ =>
            {
                var audio = TelemetryAudioAlerts.Instance;
                if (audio == null) return;
                audio.Muted = !audio.Muted;
                if (!audio.Muted) audio.Preview(AlertSound.Soft); // confirmación audible
                RefreshSoundPill();
            });
        }

        private Label _soundPill;

        private void RefreshSoundPill()
        {
            if (_soundPill == null) return;
            var audio = TelemetryAudioAlerts.Instance;
            Ui.Show(_soundPill, audio != null);
            if (audio == null) return;
            Pill(_soundPill, audio.Muted ? "SILENCIO" : "SONIDO", audio.Muted ? Severity.Off : Severity.Ok);
            _soundPill.tooltip = Loc.T(audio.Muted ? "Avisos sonoros silenciados (pulsa para activarlos)" : "Avisos sonoros activos (pulsa para silenciar)");
        }

        private void RefreshTopBar()
        {
            switch (_hub.LiveState)
            {
                case LiveConnectionState.Streaming: Pill(_grpcPill, "gRPC · EN DIRECTO", Severity.Ok); break;
                case LiveConnectionState.WaitingForGame: Pill(_grpcPill, "gRPC · esperando al juego", Severity.Warn); break;
                case LiveConnectionState.Connecting: Pill(_grpcPill, "gRPC · conectando", Severity.Warn); break;
                case LiveConnectionState.Reconnecting: Pill(_grpcPill, "gRPC · reconectando", Severity.Warn); break;
                default: Pill(_grpcPill, "gRPC · desactivado", Severity.Off); break;
            }

            var p = _hub.Pipeline;
            if (p == null) Pill(_logPill, "Game.log · desactivado", Severity.Off);
            else if (_hub.Mode == TelemetrySourceMode.Replay) Pill(_logPill, "Game.log · REPLAY", Severity.Warn);
            else if (p.IsCatchingUp) Pill(_logPill, "Game.log · leyendo histórico", Severity.Warn);
            else Pill(_logPill, "Game.log", Severity.Ok);

            RefreshSoundPill();

            var s = _hub.State;
            // Cola de entrada al juego: el servidor la repite cada pocos minutos; pasado un rato se da por terminada
            if (s?.LoginQueueUtc != null && s.LoginQueuePosition.HasValue && s.LoginQueueEtaSeconds.HasValue
                && (DateTime.UtcNow - s.LoginQueueUtc.Value).TotalMinutes < 5 && _hub.Mode == TelemetrySourceMode.Live)
            {
                Ui.Set(_sessionTime, $"En cola: puesto {s.LoginQueuePosition.Value:N0} · ~{Duration(TimeSpan.FromSeconds(s.LoginQueueEtaSeconds.Value))}");
                return;
            }
            if (s?.SessionStartedUtc != null && _hub.Mode == TelemetrySourceMode.Live)
            {
                var span = DateTime.UtcNow - s.SessionStartedUtc.Value;
                Ui.Set(_sessionTime, span.TotalHours >= 1 ? $"Sesión {(int)span.TotalHours}h {span.Minutes:00}m" : $"Sesión {span.Minutes}m");
            }
            else Ui.Set(_sessionTime, string.Empty);
        }

        private void RefreshTopBarState(GameState s)
        {
            Ui.Set(_mode, s.Mode == GameMode.Unknown ? "—" : GameState.ModeText(s.Mode).ToUpperInvariant());
            Ui.Set(_shard, !string.IsNullOrEmpty(s.ShardName) ? $"Shard {DisplayNames.Shard(s.ShardName)}"
                : string.IsNullOrEmpty(s.ShardId) ? string.Empty : $"Shard {s.ShardId.Substring(0, Math.Min(8, s.ShardId.Length))}");
            _shard.tooltip = s.ShardName ?? s.ShardId ?? "";
            Ui.Set(_balance, s.UecBalance.HasValue ? $"¤ {s.UecBalance.Value.ToString("N0", Es)}" : "¤ —");
            long d = s.BalanceChange;
            Ui.Set(_balanceDelta, d == 0 ? string.Empty : $"{(d > 0 ? "+" : "")}{d.ToString("N0", Es)} en la sesión");
            _balanceDelta.EnableInClassList("amount-pos", d > 0);
            _balanceDelta.EnableInClassList("amount-neg", d < 0);
        }

        /// <summary>Convierte una pastilla de texto en un icono de estado; el texto pasa al tooltip.</summary>
        internal static void MakeIconPill(Label l, IconKind kind)
        {
            if (l == null || l.ClassListContains("icon-pill")) return;
            l.AddToClassList("icon-pill");
            l.text = "";
            l.Add(new IconElement(kind, 16) { pickingMode = PickingMode.Ignore });
        }

        internal static void Pill(Label l, string text, Severity s)
        {
            if (l == null) return;
            if (l.ClassListContains("icon-pill"))
            {
                string tip = Loc.T(text);
                if (l.tooltip != tip) l.tooltip = tip;
                var icon = l.Q<IconElement>();
                if (icon != null) icon.Color = StateColors.For(s == Severity.Off ? Severity.Off : s);
            }
            else Ui.Set(l, text);
            l.EnableInClassList("ok", s == Severity.Ok);
            l.EnableInClassList("warn", s == Severity.Warn);
            l.EnableInClassList("off", s == Severity.Off);
            l.EnableInClassList("crit", s == Severity.Crit);
        }

        // ═══════════════════════ Pestañas ═══════════════════════

        /// <summary>
        /// Las pestañas van en una franja desplazable en horizontal: si no caben (ventana estrecha, zoom, tablet) se
        /// arrastran, se mueven con la rueda o con la barra fina de abajo.
        /// </summary>
        private void WrapTabsInScroll(VisualElement bar)
        {
            if (bar.parent is ScrollView || bar.parent?.parent is ScrollView) return;
            var parent = bar.parent;
            int index = parent.IndexOf(bar);
            var scroll = new ScrollView(ScrollViewMode.Horizontal)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Auto,
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
                touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped,
            };
            scroll.AddToClassList("tabscroll");
            parent.Insert(index, scroll);
            scroll.Add(bar);
            // La rueda normal (vertical) desplaza en horizontal
            scroll.RegisterCallback<WheelEvent>(e =>
            {
                float d = Mathf.Abs(e.delta.x) > Mathf.Abs(e.delta.y) ? e.delta.x : e.delta.y;
                scroll.scrollOffset = new Vector2(scroll.scrollOffset.x + d * 40f, 0);
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
        }

        private void BuildTabs()
        {
            var bar = _root.Q("tabbar");
            bar.Clear();
            WrapTabsInScroll(bar);
            foreach (var (id, title, icon) in TabDefs)
            {
                var page = _root.Q("page-" + id);
                if (page == null) continue;
                _pages[id] = page;

                var btn = Ui.Box(bar, "tab");
                btn.Add(new IconElement(icon, 16));
                Ui.Label(btn, "tab-label", title);
                var dot = Ui.Box(btn, "tab-dot");
                Ui.Show(dot, false);
                string tabId = id;
                btn.RegisterCallback<ClickEvent>(_ => { ShowTab(tabId); btn.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(btn); });
                _tabButtons[id] = btn;
                _tabDots[id] = dot;
            }

            _alertBanner = _root.Q("alert-banner");
            _alertBanner.Clear();
            _alertIcon = new IconElement(IconKind.Warning, 16);
            _alertBanner.Add(_alertIcon);
            _alertText = Ui.Label(_alertBanner, "alert-text");
            _alertBanner.RegisterCallback<ClickEvent>(_ =>
            {
                if (_alerts.Count > 0) ShowTab(_alerts[0].Tab);
            });
            Ui.Show(_alertBanner, false);
        }

        private void ShowTab(string id)
        {
            _currentTab = id;
            foreach (var kv in _pages) Ui.Show(kv.Value, kv.Key == id);
            foreach (var kv in _tabButtons) kv.Value.EnableInClassList("tab-active", kv.Key == id);
            try { PlayerPrefs.SetString(PrefTab, id); } catch { /* sin preferencias */ }
            // Refrescar ya la pestaña nueva
            _nextLiveRefresh = 0;
            _stateVersion = -1;
            if (id == "historial") _historyShownCount = -1;
        }

        // ═══════════════════════ Avisos globales ═══════════════════════

        private void RefreshAlerts()
        {
            if (Time.unscaledTime < _nextAlerts) return;
            _nextAlerts = Time.unscaledTime + 0.5f;

            // Los avisos los calcula el Hub (los mismos que usa el sonido).
            _alerts = new List<ActiveAlert>(_hub.Alerts);
            if (_alerts.Count == 0)
            {
                Ui.Show(_alertBanner, false);
            }
            else
            {
                var top = _alerts[0];
                Ui.Show(_alertBanner, true);
                Ui.Set(_alertText, top.Text + (_alerts.Count > 1 ? $"   (+{_alerts.Count - 1})" : ""));
                _alertText.tooltip = string.Join("\n", _alerts.Select(a => Loc.T(a.Text)));
                bool crit = top.Level == AlertLevel.Critical;
                _alertBanner.EnableInClassList("crit", crit);
                _alertBanner.EnableInClassList("warn", !crit);
                _alertIcon.Color = crit ? StateColors.Crit : StateColors.Warn;
            }

            foreach (var kv in _tabDots)
            {
                var worst = AlertLevel.Normal;
                foreach (var a in _alerts) if (a.Tab == kv.Key && a.Level > worst) worst = a.Level;
                Ui.Show(kv.Value, worst != AlertLevel.Normal);
                kv.Value.EnableInClassList("crit", worst == AlertLevel.Critical);
                kv.Value.EnableInClassList("warn", worst == AlertLevel.Warning);
            }
        }

        /// <summary>Nivel actual de un aviso concreto (para colorear su indicador).</summary>
        private Severity AlertSeverity(string key)
        {
            foreach (var a in _alerts) if (a.Key == key) return a.Level.ToSeverity();
            return Severity.Ok;
        }

        // ═══════════════════════ Refresco ═══════════════════════

        private void RefreshLive(LiveTelemetrySnapshot snap)
        {
            var now = snap.LastFrameUtc;
            bool streaming = _hub.LiveState == LiveConnectionState.Streaming;
            bool vehicleFresh = streaming && !LiveTelemetrySnapshot.IsStale(snap.VehicleUtc, Fresh, now);
            bool actorFresh = streaming && !LiveTelemetrySnapshot.IsStale(snap.ActorUtc, Fresh, now);
            bool weaponsFresh = streaming && !LiveTelemetrySnapshot.IsStale(snap.WeaponsUtc, Fresh, now);

            RefreshAlerts();

            var vehicle = vehicleFresh ? snap.Vehicle : null;
            _mnVehicle = vehicle;
            switch (_currentTab)
            {
                case "vuelo": RefreshFlight(vehicle); break;
                case "nave": RefreshShip(vehicle, weaponsFresh ? snap.Weapons : null, snap.ForceFeedback,
                    streaming && !LiveTelemetrySnapshot.IsStale(snap.TurretUtc, Fresh, now) ? snap.Turret : null); break;
                case "piloto": RefreshPilot(actorFresh ? snap.Actor : null); break;
                case "navegacion": RefreshNavLive(vehicle?.QuantumTravel); break;
                case "sesion": RefreshSessionLive(); break;
            }
        }

        private void RefreshState(GameState s)
        {
            RefreshTopBarState(s);
            RefreshNavState(s);
            RefreshSessionState(s);
            RefreshPilotState(s);
        }

        // ═══════════════════════ Utilidades de formato ═══════════════════════

        /// <summary>Velocidad en la unidad elegida en Ajustes (la API da m/s).</summary>
        private float SpeedValue(float metersPerSecond) => _hub.Settings != null && _hub.Settings.speedInKmh ? metersPerSecond * 3.6f : metersPerSecond;
        private string SpeedUnit => _hub.Settings != null && _hub.Settings.speedInKmh ? "km/h" : "m/s";

        private static string Pct(float ratio) => (Mathf.Clamp01(ratio) * 100f).ToString("0", Es) + " %";

        private static string Num(float v, string fmt = "N0") => v.ToString(fmt, Es);

        private static string Duration(TimeSpan t) =>
            t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes:00} min" : t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes} min" : $"{t.Seconds} s";

        /// <summary>Severidad para algo "malo cuando baja" con los umbrales dados.</summary>
        /// <summary>Autonomía propia de la ficha de la nave (0 = la de Ajustes).</summary>
        private static (float warn, float crit) ShipFuelFor(string className)
        {
            var ship = string.IsNullOrEmpty(className) ? null : SCTelemetry.UI.Ships.ShipCatalog.Find(className);
            return ship == null ? default : (ship.fuelMinutesWarn, ship.fuelMinutesCrit);
        }

        private static Severity Low(float ratio, float warn, float crit) => AlertThresholds.Low(ratio, warn, crit).ToSeverity();
    }
}
