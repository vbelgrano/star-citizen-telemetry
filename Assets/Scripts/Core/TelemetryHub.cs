using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using SCTelemetry.Grpc;
using SCTelemetry.Grpc.Adapters;
using SCTelemetry.Relay;
using SCTelemetry.Simulation;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.History;
using SCTelemetry.Telemetry.Controls;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.Localization;
using SCTelemetry.Telemetry.Parsing;
using SCTelemetry.Telemetry.State;
using SCTelemetry.Telemetry.Sources;
using UnityEngine;

namespace SCTelemetry.Core
{
    public enum TelemetrySourceMode
    {
        /// <summary>Sigue el Game.log del juego en directo.</summary>
        Live,
        /// <summary>Reproduce logs grabados (logbackups) a velocidad acelerada.</summary>
        Replay,
    }

    public enum TelemetryRole
    {
        /// <summary>Lee el juego en este PC y lo muestra aquí.</summary>
        Local,
        /// <summary>Como Local, y además reenvía los datos a tablets de la red local.</summary>
        Host,
        /// <summary>Tablet: recibe los datos de un PC en modo Host.</summary>
        Remote,
    }

    /// <summary>
    /// Punto de entrada en Unity. Según el <see cref="Role"/>:
    /// - Local/Host: fuente principal = API gRPC local del juego; complementaria = Game.log.
    ///   En Host, además, un <see cref="RelayServer"/> reenvía ambas en bruto a las tablets.
    /// - Remote: un <see cref="RelayClient"/> recibe ese flujo del PC y alimenta los mismos pipelines.
    /// Todo se entrega en el hilo principal (Update). La UI solo usa el modelo normalizado.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class TelemetryHub : MonoBehaviour
    {
        public const string CustomRulesFileName = "telemetry_rules.json";
        private const string PrefHost = "sct.remote.host", PrefPort = "sct.remote.port", PrefPin = "sct.remote.pin";

        [Header("Modo de red")]
        [Tooltip("Local: solo este PC. Host: este PC + tablets. Remote: tablet que recibe de un PC (automático en móvil).")]
        [SerializeField] private TelemetryRole role = TelemetryRole.Local;
        [SerializeField] private int relayPort = RelayProtocol.DefaultPort;
        [Tooltip("Remote: PIN por defecto (el del PC se configura en la pestaña Ajustes y se guarda en settings.json).")]
        [SerializeField] private string relayPin = "";
        [Tooltip("Host: permitir que las tablets ejecuten acciones en el juego (requiere 5.0+).")]
        [SerializeField] private bool allowRemoteActions;
        [Tooltip("Remote: IP o nombre del PC. Se recuerda la última conexión hecha desde la interfaz.")]
        [SerializeField] private string remoteHost = "";

        [Header("API gRPC (fuente principal)")]
        [SerializeField] private bool enableGrpc = true;
        [SerializeField] private string grpcHost = GrpcTelemetryOptions.DefaultHost;
        [SerializeField] private int grpcPort = GrpcTelemetryOptions.DefaultPort;

        [Header("Game.log (fuente complementaria)")]
        [SerializeField] private bool enableGameLog = true;
        [SerializeField] private TelemetrySourceMode mode = TelemetrySourceMode.Live;

        [Tooltip("Game.log, carpeta del canal (…\\LIVE) o raíz de instalación. Vacío = ruta por defecto.")]
        [SerializeField] private string gamePath = GameLogLocator.DefaultInstallRoot;

        [Tooltip("Live: leer también lo que ya hay en Game.log al arrancar (reconstruye el estado de la sesión actual).")]
        [SerializeField] private bool readExistingContent = true;

        [Header("Replay")]
        [Tooltip("Ficheros a reproducir. Vacío = los últimos 'replayLatestCount' de logbackups.")]
        [SerializeField] private List<string> replayFiles = new List<string>();
        [SerializeField, Min(1)] private int replayLatestCount = 1;
        [SerializeField, Min(0)] private float replaySpeed = 20f;
        [SerializeField, Min(0.1f)] private float replayMaxGapSeconds = 5f;
        [SerializeField] private bool replayLoop;

        [Header("Proceso")]
        [Tooltip("Máximo de eventos publicados por frame (evita tirones al ponerse al día).")]
        [SerializeField, Min(1)] private int maxEventsPerFrame = 500;
        [SerializeField] private bool logEventsToConsole;
        [SerializeField] private bool loadCustomRules = true;

        public static TelemetryHub Instance { get; private set; }

        public EventBus Bus { get; } = new EventBus();

        /// <summary>Estado de juego combinado (gRPC + Game.log). Se actualiza antes que los demás suscriptores.</summary>
        public GameState State { get; } = new GameState();

        public TelemetryRole Role => role;

        /// <summary>Pipeline de la telemetría en directo (null si está desactivada).</summary>
        public LiveTelemetryPipeline LivePipeline { get; private set; }

        /// <summary>Último estado de la telemetría en directo (actualizado cada frame).</summary>
        public LiveTelemetrySnapshot Live { get; private set; } = LiveTelemetrySnapshot.Empty;

        public LiveConnectionState LiveState => LivePipeline?.State ?? LiveConnectionState.Stopped;

        /// <summary>Historia reciente y derivados (gráficas, autonomía de hidrógeno, máximos de la sesión).</summary>
        public LiveTrends Trends { get; } = new LiveTrends();

        /// <summary>Umbrales de aviso (verde / ámbar / rojo) de todas las métricas (los del usuario).</summary>
        public AlertThresholds Thresholds => Settings.thresholds;

        [Header("Avisos (valores por defecto si el usuario no ha guardado ajustes)")]
        [SerializeField] private AlertThresholds thresholds = new AlertThresholds();

        /// <summary>Preferencias del usuario (pestaña AJUSTES): umbrales, sonido y unidades.</summary>
        public UserSettings Settings { get; private set; } = new UserSettings();

        /// <summary>Se dispara (hilo principal) al cambiar los ajustes desde la interfaz.</summary>
        public event Action SettingsChanged;

        public void SaveSettings()
        {
            Settings.Save();
            SettingsChanged?.Invoke();
        }

        /// <summary>Vuelve a los valores por defecto (los del inspector) y los guarda.</summary>
        public void ResetSettings()
        {
            var old = Settings;
            Settings = new UserSettings { thresholds = JsonUtility.FromJson<AlertThresholds>(JsonUtility.ToJson(thresholds)) };
            // El PIN y el permiso de tablets no se tocan: las tablets ya emparejadas seguirían fuera
            Settings.tabletsEnabled = old.tabletsEnabled;
            Settings.tabletPinRequired = old.tabletPinRequired;
            Settings.tabletPin = old.tabletPin;
            Settings.tabletPinGenerated = old.tabletPinGenerated;
            Settings.language = old.language;
            Settings.partyNames = old.partyNames;
            Settings.gamePath = old.gamePath;
            SaveSettings();
            ApplyOverlaySettings();
        }

        /// <summary>Pone (o quita, con nombre vacío) el nombre de un compañero de party y lo guarda.</summary>
        public void SetPartyName(long playerId, string name)
        {
            State.SetPartyName(playerId, name);
            RememberPartyName(playerId, name);
        }

        private void RememberPartyName(long playerId, string name)
        {
            Settings.partyNames ??= new List<PartyName>();
            Settings.partyNames.RemoveAll(x => x.playerId == playerId);
            if (!string.IsNullOrWhiteSpace(name)) Settings.partyNames.Add(new PartyName { playerId = playerId, name = name.Trim() });
            Settings.Save();
        }

        /// <summary>PIN que deben introducir las tablets ahora mismo (vacío si no se pide).</summary>
        public string TabletPin => Settings.tabletPinRequired ? Settings.tabletPin ?? "" : "";

        /// <summary>
        /// Aplica los ajustes de tablets (activar, PIN) reiniciando el servidor. Las fuentes se reinician también porque
        /// reenvían sus datos al servidor; las tablets conectadas tendrán que volver a entrar.
        /// </summary>
        public void ApplyTabletSettings()
        {
            if (role != TelemetryRole.Host) return;
            StopLive();
            StopSource();
            StopRelayServer();
            State.Reset();
            if (Settings.tabletsEnabled) StartRelayServer();
            StartLive();
            if (enableGameLog) StartSource();
        }

        private void EnsureTabletPin()
        {
            if (Settings.tabletPinGenerated && !string.IsNullOrEmpty(Settings.tabletPin)) return;
            Settings.tabletPin = RelayAuth.NewPin();
            Settings.tabletPinGenerated = true;
            Settings.Save();
        }

        /// <summary>Avisos activos ahora mismo (más graves primero). Se recalculan dos veces por segundo.</summary>
        public IReadOnlyList<ActiveAlert> Alerts => _alerts;
        private List<ActiveAlert> _alerts = new List<ActiveAlert>();
        private float _nextAlertEval;

        /// <summary>Se dispara (hilo principal) tras recalcular <see cref="Alerts"/>.</summary>
        public event Action<IReadOnlyList<ActiveAlert>> AlertsUpdated;

        private static readonly TimeSpan LiveFreshness = TimeSpan.FromSeconds(2);

        /// <summary>
        /// La interfaz lo rellena: autonomía propia (aviso, crítico en minutos) de la nave con esa clase, o (0, 0) si su
        /// ficha no la define. Core no conoce las fichas (están en UI).
        /// </summary>
        public Func<string, (float warn, float crit)> ShipFuelProvider { get; set; }

        private void EvaluateAlerts()
        {
            if (Time.unscaledTime < _nextAlertEval) return;
            _nextAlertEval = Time.unscaledTime + 0.5f;
            var now = DateTime.UtcNow;
            bool streaming = LiveState == LiveConnectionState.Streaming;
            bool vehicleFresh = streaming && !LiveTelemetrySnapshot.IsStale(Live.VehicleUtc, LiveFreshness, now);
            bool actorFresh = streaming && !LiveTelemetrySnapshot.IsStale(Live.ActorUtc, LiveFreshness, now);
            Thresholds.AltitudeInFeet = Settings.altitudeInFeet;
            var fuel = ShipFuelProvider?.Invoke(State?.CurrentVehicle?.ClassName) ?? default;
            Thresholds.ShipFuelMinutesWarn = fuel.warn;
            Thresholds.ShipFuelMinutesCrit = fuel.crit;
            Loc.Language = Loc.Parse(Settings.language);
            _alerts = Thresholds.Evaluate(Live, Trends, State, vehicleFresh, actorFresh);
            AlertsUpdated?.Invoke(_alerts);
        }

        /// <summary>Canal de escritura (acciones del juego, 5.0+). En Remote, se reenvía al PC.</summary>
        /// <summary>
        /// Acciones del juego. En el PC se pulsan las teclas asignadas (la 4.10 no acepta acciones por gRPC); en la
        /// tablet se piden al PC.
        /// </summary>
        public IGameActionSink Actions => role == TelemetryRole.Remote ? (IGameActionSink)RelayClient?.Actions : Keyboard;
        private GrpcGameActionClient _actions; // gRPC (5.0): pendiente de que CIG active las acciones
        private KeyboardActionSink _keyboard;
        public KeyboardActionSink Keyboard => _keyboard ??= new KeyboardActionSink(() => ActionMapsPath, KeyOverrides);
        /// <summary>Teclas cambiadas desde la app (Mandos → Cambiar teclas).</summary>
        public KeyOverrides KeyOverrides => _keyOverrides ??= new KeyOverrides(Path.Combine(Application.persistentDataPath, "keybinds.txt"));
        private KeyOverrides _keyOverrides;

        /// <summary>Perfil de controles del jugador en el canal en uso (…\LIVE\user\client\0\Profiles\default\actionmaps.xml).</summary>
        public string ActionMapsPath
        {
            get
            {
                string log = ResolvedGameLog;
                if (string.IsNullOrEmpty(log)) return null;
                string dir = Path.GetDirectoryName(log);
                return string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, "user", "client", "0", "Profiles", "default", "actionmaps.xml");
            }
        }

        /// <summary>Cronómetros del panel de mandos (se guardan en disco).</summary>
        public TimerStore Timers => _timers ??= new TimerStore(Path.Combine(Application.persistentDataPath, "timers.txt"));
        private TimerStore _timers;
        /// <summary>Un cronómetro ha terminado (hilo principal).</summary>
        public event Action<GameTimer> TimerFinished;
        private float _nextTimerCheck;

        /// <summary>Permitir que las tablets pulsen los botones del panel de mandos.</summary>
        public void SetTabletControl(bool allowed)
        {
            Settings.tabletControl = allowed;
            if (RelayServer != null) RelayServer.Options.AllowActions = allowRemoteActions || allowed;
            SaveSettings();
        }

        /// <summary>Host: servidor que reenvía a las tablets.</summary>
        public RelayServer RelayServer { get; private set; }
        /// <summary>Remote: conexión con el PC.</summary>
        public RelayClient RelayClient { get; private set; }
        /// <summary>Remote: PCs encontrados en la red.</summary>
        public RelayDiscovery Discovery { get; private set; }

        /// <summary>Historial de sesiones (logbackups de todos los canales). null en Remote (los logs están en el PC).</summary>
        public SessionHistory History { get; private set; }
        private WalletLedger _wallet;
        private WalletLedger Wallet => _wallet ??= new WalletLedger(Path.Combine(Application.persistentDataPath, "wallet.txt"));

        /// <summary>Se dispara (hilo principal) cuando llega telemetría nueva.</summary>
        public event Action<LiveTelemetrySnapshot> LiveUpdated;

        /// <summary>Pipeline de Game.log (null si está desactivado).</summary>
        public TelemetryPipeline Pipeline { get; private set; }
        public TelemetrySourceMode Mode => mode;
        public bool IsRunning => Pipeline != null && Pipeline.Source.IsRunning;
        public string Status { get; private set; } = "Parado";
        public long EventsPublished { get; private set; }

        /// <summary>Se dispara (hilo principal) cuando termina la lectura inicial del log existente.</summary>
        public event Action CaughtUp;

        private readonly ConcurrentQueue<string> _errors = new ConcurrentQueue<string>();
        private volatile bool _caughtUpFlag;
        private volatile bool _fetchRemoteHistory;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[Telemetry] Ya existe un TelemetryHub; se desactiva el duplicado.", this);
                enabled = false;
                return;
            }
            Instance = this;

            // Seguir leyendo y reenviando aunque la ventana no tenga el foco (estás jugando a Star Citizen).
            Application.runInBackground = true;
            Settings = UserSettings.Load(new UserSettings { thresholds = JsonUtility.FromJson<AlertThresholds>(JsonUtility.ToJson(thresholds)) });
            Settings.partyNames ??= new List<PartyName>();
            foreach (var pn in Settings.partyNames) State.SetPartyName(pn.playerId, pn.name);
            State.PartyNameLearned += (id, name) => RememberPartyName(id, name);
            // Avisos sonoros (se pueden silenciar desde la barra superior o desactivar en el componente).
            if (GetComponent<TelemetryAudioAlerts>() == null) gameObject.AddComponent<TelemetryAudioAlerts>();
            if (Application.isMobilePlatform && !Application.isEditor)
            {
                role = TelemetryRole.Remote;
                Screen.sleepTimeout = SleepTimeout.NeverSleep; // un panel de instrumentos no debe apagarse solo
            }

            // El estado se suscribe el primero: cuando los demás reciben un evento, State ya está actualizado.
            Bus.AnyEvent += State.Apply;
            Bus.HandlerFailed += (evt, ex) => Debug.LogException(ex);
            Bus.Subscribe<LiveConnectionChangedEvent>(e => Debug.Log($"[Telemetry] Directo: {e.State} {e.Detail}"));
            // Tablet: cada (re)conexión empieza con un LogReset y el histórico completo del PC.
            // Los suscriptores por tipo se ejecutan antes que AnyEvent, así que el estado se vacía antes de reconstruirse.
            Bus.Subscribe<LogResetEvent>(e => { if (role == TelemetryRole.Remote) State.Reset(); });
            if (logEventsToConsole)
                Bus.AnyEvent += e => Debug.Log($"[Telemetry] {e}");
        }

        private void OnEnable()
        {
            if (Instance != this) return;
            Debug.Log($"[Telemetry] Rol: {role}");

            if (role == TelemetryRole.Remote)
            {
                StartRemote();
            }
            else
            {
                EnsureTabletPin();
                if (role == TelemetryRole.Host && Settings.tabletsEnabled) StartRelayServer();
                StartLive();
                if (Settings.overlayEnabled) StartOverlay();
            }
            if (enableGameLog || role == TelemetryRole.Remote)
                StartSource();
            if (role != TelemetryRole.Remote)
                RefreshHistory();
        }

        /// <summary>
        /// Local/Host: analiza (en segundo plano) los logs guardados de todos los canales, con caché.
        /// Remote: pide el historial al PC.
        /// </summary>
        public void RefreshHistory()
        {
            if (role == TelemetryRole.Remote)
            {
                FetchRemoteHistory();
                return;
            }
            History ??= new SessionHistory(Path.Combine(Application.persistentDataPath, "history.bin"), Wallet);
            if (History.IsLoading) return;
            var files = GameLogLocator.FindAllBackupLogs(InstallRoot);
            var history = History;
            _ = history.RefreshAsync(files).ContinueWith(t =>
            {
                if (t.Exception != null) _errors.Enqueue("Historial: " + t.Exception.GetBaseException().Message);
                else if (history.LastError != null) _errors.Enqueue("Historial: " + history.LastError);
            });
        }

        private async void FetchRemoteHistory()
        {
            var client = RelayClient;
            History ??= new SessionHistory(null);
            if (client == null || client.State != RelayClientState.Connected)
            {
                History.BeginExternalLoad("Sin conexión con el PC.");
                return;
            }
            if (History.IsLoading) return;
            History.BeginExternalLoad();
            try
            {
                var sessions = await client.GetHistoryAsync();
                if (sessions == null) History.BeginExternalLoad("El PC no ha respondido.");
                else History.SetSessions(sessions);
            }
            catch (Exception ex)
            {
                History.BeginExternalLoad(ex.Message);
            }
        }

        /// <summary>
        /// Ruta del juego que se usa: la de Ajustes si el usuario la ha puesto; si no, la del inspector si existe; si no,
        /// la primera instalación encontrada (Windows en varias unidades, Wine/Lutris en Linux).
        /// </summary>
        public string EffectiveGamePath
        {
            get
            {
                string user = Settings?.gamePath;
                if (!string.IsNullOrWhiteSpace(user)) return user.Trim().Trim('"');
                string inspector = gamePath?.Trim().Trim('"');
                if (!string.IsNullOrEmpty(inspector) && (File.Exists(inspector) || Directory.Exists(inspector))) return inspector;
                return GameLogLocator.AutoInstallRoot;
            }
        }

        /// <summary>Game.log que se está leyendo (o null si no se encuentra en esa ruta).</summary>
        public string ResolvedGameLog => GameLogLocator.Resolve(EffectiveGamePath);

        /// <summary>Aplica una carpeta del juego nueva: vuelve a leer el log y el historial.</summary>
        public void ApplyGamePath()
        {
            if (role == TelemetryRole.Remote) return;
            Restart();
            RefreshHistory();
        }

        /// <summary>Raíz de instalación (…\StarCitizen) deducida de <c>EffectiveGamePath</c>.</summary>
        private string InstallRoot
        {
            get
            {
                string p = EffectiveGamePath;
                if (File.Exists(p)) p = Path.GetDirectoryName(p);                       // …\LIVE\Game.log → …\LIVE
                if (Directory.Exists(Path.Combine(p, "LIVE")) || Directory.Exists(Path.Combine(p, "PTU"))) return p;
                return Path.GetDirectoryName(p) ?? GameLogLocator.DefaultInstallRoot;   // …\LIVE → …\StarCitizen
            }
        }

        private void OnDisable()
        {
            StopLive();
            StopSource();
            StopRemote();
            StopRelayServer();
            StopOverlay();
            _wallet?.Save();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        // ═══════════════════════ Host: servidor para tablets ═══════════════════════

        private void StartRelayServer()
        {
            try
            {
                RelayServer = new RelayServer(new RelayServerOptions
                {
                    Port = relayPort,
                    Pin = TabletPin,
                    AllowActions = allowRemoteActions || Settings.tabletControl,
                    ServerName = Environment.MachineName,
                });
                RelayServer.Error += ex => _errors.Enqueue("Relay: " + ex.Message);
                RelayServer.HistoryProvider = () => History?.Sessions;
                RelayServer.ActionSink = Keyboard;
                RelayServer.ClientsChanged += n => _errors.Enqueue($"Relay: {n} tablet(s) conectada(s)");
                RelayServer.Start();
                Debug.Log($"[Telemetry] Servidor para tablets en el puerto {RelayServer.BoundPort}" +
                          (string.IsNullOrEmpty(TabletPin) ? " (sin PIN)" : " (con PIN)") +
                          (allowRemoteActions || Settings.tabletControl ? ", mandos desde la tablet PERMITIDOS" : ""));
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Telemetry] No se pudo abrir el puerto {relayPort} para tablets: {ex.Message}");
                RelayServer = null;
            }
        }

        private void StopRelayServer()
        {
            RelayServer?.Stop();
            RelayServer = null;
        }

        // ═══════════════════════ Overlay para streamers ═══════════════════════

        /// <summary>Servidor local (127.0.0.1) de la página del overlay para OBS; null si está desactivado.</summary>
        public OverlayServer Overlay { get; private set; }
        private float _nextOverlay;

        /// <summary>Aplica el ajuste del overlay (activar, puerto) sin tocar el resto de fuentes.</summary>
        public void ApplyOverlaySettings()
        {
            StopOverlay();
            if (role != TelemetryRole.Remote && Settings.overlayEnabled) StartOverlay();
        }

        private void StartOverlay()
        {
            try
            {
                Overlay = new OverlayServer(Settings.overlayPort);
                Overlay.Error += ex => _errors.Enqueue("Overlay: " + ex.Message);
                Overlay.Start();
                Debug.Log($"[Telemetry] Overlay para OBS en {Overlay.Url} (solo este PC)");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Telemetry] No se pudo abrir el puerto {Settings.overlayPort} del overlay: {ex.Message}");
                Overlay = null;
            }
        }

        private void StopOverlay()
        {
            Overlay?.Stop();
            Overlay = null;
        }

        private void PublishOverlay()
        {
            if (Overlay == null || Time.unscaledTime < _nextOverlay) return;
            _nextOverlay = Time.unscaledTime + 0.2f;
            bool streaming = LiveState == LiveConnectionState.Streaming;
            bool fresh = streaming && !LiveTelemetrySnapshot.IsStale(Live.VehicleUtc, LiveFreshness, DateTime.UtcNow);
            Overlay.SetPayload(OverlayData.Build(Live, State, streaming, fresh, Settings.speedInKmh, Settings.altitudeInFeet));
        }

        // ═══════════════════════ Remote: tablet ═══════════════════════

#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject _multicastLock;
#endif

        /// <summary>
        /// Android filtra los paquetes de difusión UDP si no hay un "multicast lock". Requiere el permiso
        /// CHANGE_WIFI_MULTICAST_STATE en el manifiesto; si no está, el descubrimiento puede no funcionar y se usa la IP manual.
        /// </summary>
        private void AcquireMulticastLock()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_multicastLock != null) return;
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var wifi = activity.Call<AndroidJavaObject>("getSystemService", "wifi"))
                {
                    _multicastLock = wifi.Call<AndroidJavaObject>("createMulticastLock", "sctelemetry");
                    _multicastLock.Call("setReferenceCounted", false);
                    _multicastLock.Call("acquire");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Telemetry] Sin multicast lock (descubrimiento limitado): {ex.Message}");
                _multicastLock = null;
            }
#endif
        }

        private void ReleaseMulticastLock()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { _multicastLock?.Call("release"); } catch { /* ignorar */ }
            _multicastLock?.Dispose();
            _multicastLock = null;
#endif
        }

        private void StartRemote()
        {
            StopRemote();
            AcquireMulticastLock();
            Discovery = new RelayDiscovery();
            try { Discovery.Start(); }
            catch (Exception ex) { Debug.LogWarning($"[Telemetry] Descubrimiento no disponible: {ex.Message}"); }

            var (host, port, pin) = RemoteSettings;
            RelayClient = new RelayClient(new RelayClientOptions
            {
                Host = host,
                Port = port,
                Pin = pin,
                ClientName = SystemInfo.deviceName,
            }, ProtoV1Mapper.Decode);
            History = new SessionHistory(null);
            RelayClient.StateChanged += (s, d) =>
            {
                _errors.Enqueue($"PC: {s} {d}");
                if (s == RelayClientState.Connected) _fetchRemoteHistory = true;
            };

            LivePipeline = new LiveTelemetryPipeline(RelayClient.LiveSource);
            LivePipeline.Start();
            if (!string.IsNullOrWhiteSpace(host)) RelayClient.Start();
        }

        private void StopRemote()
        {
            RelayClient?.Stop();
            RelayClient = null;
            Discovery?.Stop();
            Discovery = null;
            ReleaseMulticastLock();
        }

        /// <summary>Ajustes de conexión con el PC: los guardados desde la interfaz o, si no hay, los del inspector.</summary>
        public (string host, int port, string pin) RemoteSettings => (
            PlayerPrefs.GetString(PrefHost, remoteHost ?? ""),
            PlayerPrefs.GetInt(PrefPort, relayPort),
            PlayerPrefs.GetString(PrefPin, relayPin ?? ""));

        /// <summary>Remote: conectar a un PC (desde la interfaz). Se recuerda para la próxima vez.</summary>
        public void ConnectRemote(string host, int port, string pin)
        {
            PlayerPrefs.SetString(PrefHost, host ?? "");
            PlayerPrefs.SetInt(PrefPort, port);
            PlayerPrefs.SetString(PrefPin, pin ?? "");
            PlayerPrefs.Save();
            if (role != TelemetryRole.Remote) return;

            StopLive();
            StopSource();
            StopRemote();
            State.Reset();
            StartRemote();
            StartSource();
        }

        // ═══════════════════════ Telemetría en directo (gRPC) ═══════════════════════

        private void StartLive()
        {
            StopLive();
            if (!enableGrpc) return;

            var options = new GrpcTelemetryOptions { Host = grpcHost, Port = grpcPort };
            // gRPC necesita HTTP/2 y el HttpClient de Unity no lo soporta: YetAnotherHttpHandler lo aporta de forma nativa.
            Func<System.Net.Http.HttpMessageHandler> handler = () => new Cysharp.Net.Http.YetAnotherHttpHandler { Http2Only = true };
            var source = new GrpcTelemetrySource(options, handler);
            _actions = new GrpcGameActionClient(options, handler);

            if (RelayServer != null)
            {
                source.RawFrameReceived += RelayServer.PublishLiveFrame;
                source.StateChanged += RelayServer.PublishLiveState;
            }

            LivePipeline = new LiveTelemetryPipeline(source);
            LivePipeline.Start();
            Debug.Log("[Telemetry] Fuente principal: " + source.Description);
        }

        private void StopLive()
        {
            _actions?.Dispose();
            _actions = null;
            if (LivePipeline == null) return;
            LivePipeline.Stop();
            LivePipeline.Dispose();
            LivePipeline = null;
            Live = LiveTelemetrySnapshot.Empty;
        }

        // ═══════════════════════ Game.log ═══════════════════════

        /// <summary>Reinicia la lectura de Game.log (p. ej. al cambiar entre Live y Replay).</summary>
        public void Restart(TelemetrySourceMode? newMode = null)
        {
            if (newMode.HasValue) mode = newMode.Value;
            StopSource();
            State.Reset();
            StartSource();
        }

        private void StartSource()
        {
            StopSource();

            ILogLineSource source;
            try
            {
                source = CreateSource();
            }
            catch (Exception ex)
            {
                Status = "Error: " + ex.Message;
                Debug.LogError("[Telemetry] " + Status);
                return;
            }

            if (RelayServer != null && role == TelemetryRole.Host)
            {
                source.SourceReset += RelayServer.PublishLogReset;
                source.LineRead += RelayServer.PublishLogLine;
                source.Idle += RelayServer.PublishLogIdle;
            }

            var parser = TelemetryParser.CreateDefault();
            if (loadCustomRules)
                LoadCustomRules(parser);

            Pipeline = new TelemetryPipeline(source, parser)
            {
                CatchUpInitialContent = role == TelemetryRole.Remote || mode == TelemetrySourceMode.Live,
            };
            Pipeline.Error += ex => _errors.Enqueue(ex.Message);
            Pipeline.CaughtUp += () => _caughtUpFlag = true;
            Pipeline.Start();

            Status = source.Description;
            Debug.Log("[Telemetry] Iniciado. " + Status);
        }

        private void StopSource()
        {
            if (Pipeline == null) return;
            Pipeline.Stop();
            Pipeline.Dispose();
            Pipeline = null;
            Status = "Parado";
        }

        private ILogLineSource CreateSource()
        {
            if (role == TelemetryRole.Remote)
            {
                if (RelayClient == null) throw new InvalidOperationException("Sin conexión con el PC.");
                return RelayClient.LogSource;
            }

            string gameLog = GameLogLocator.Resolve(EffectiveGamePath);

            if (mode == TelemetrySourceMode.Live)
            {
                if (gameLog == null)
                {
                    // Puede que el juego aún no se haya lanzado nunca en esta ruta: seguimos esperando al fichero.
                    string folder = EffectiveGamePath;
                    gameLog = folder.EndsWith(".log", StringComparison.OrdinalIgnoreCase)
                        ? folder
                        : Path.Combine(folder, "LIVE", GameLogLocator.GameLogFileName);
                    Debug.LogWarning($"[Telemetry] No se encontró Game.log; esperando a que aparezca en {gameLog}");
                }
                var tailer = new LogTailer(gameLog) { StartAtEnd = !readExistingContent };
                // Salvo que se indique un fichero concreto, seguir siempre el log activo (Game.log o Game(N).log).
                bool explicitFile = !string.IsNullOrWhiteSpace(EffectiveGamePath) &&
                                    EffectiveGamePath.Trim().Trim('"').EndsWith(".log", StringComparison.OrdinalIgnoreCase);
                if (!explicitFile)
                {
                    string where = EffectiveGamePath;
                    tailer.PathResolver = () => GameLogLocator.Resolve(where);
                }
                return tailer;
            }

            var files = new List<string>();
            foreach (var f in replayFiles)
                if (!string.IsNullOrWhiteSpace(f))
                    files.Add(f.Trim().Trim('"'));

            if (files.Count == 0 && gameLog != null)
            {
                var backups = GameLogLocator.FindBackupLogs(gameLog);
                for (int i = Math.Max(0, backups.Count - replayLatestCount); i < backups.Count; i++)
                    files.Add(backups[i]);
            }

            if (files.Count == 0)
                throw new FileNotFoundException("No hay logs que reproducir (configura 'replayFiles' o la carpeta del juego en Ajustes).");

            return new LogReplaySource(files)
            {
                Speed = replaySpeed,
                MaxGapSeconds = replayMaxGapSeconds,
                Loop = replayLoop,
            };
        }

        private static void LoadCustomRules(TelemetryParser parser)
        {
            string path = Path.Combine(Application.streamingAssetsPath, CustomRulesFileName);
            if (!File.Exists(path)) return; // en Android StreamingAssets va dentro del APK: sin reglas propias
            try
            {
                var set = JsonUtility.FromJson<PatternRuleSet>(File.ReadAllText(path));
                parser.AddPatternRules(set);
                Debug.Log($"[Telemetry] {set?.rules?.Length ?? 0} regla(s) personalizada(s) cargada(s) de {CustomRulesFileName}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Telemetry] Error en {CustomRulesFileName}: {ex.Message}");
            }
        }

        /// <summary>Anota el saldo real de la sesión para el Historial (solo en el PC y con el log ya al día).</summary>
        private void RecordWallet(LiveTelemetrySnapshot snap)
        {
            if (role == TelemetryRole.Remote || Mode != TelemetrySourceMode.Live) return;
            if (Pipeline == null || Pipeline.IsCatchingUp) return;
            if (State.SessionStartedUtc is DateTime start && State.UecBalance is long balance)
                Wallet.Record(start, balance, snap.LastFrameUtc);
        }

        private void CheckTimers()
        {
            if (Time.unscaledTime < _nextTimerCheck) return;
            _nextTimerCheck = Time.unscaledTime + 1f;
            foreach (var t in Timers.CollectFinished(DateTime.UtcNow))
            {
                var audio = TelemetryAudioAlerts.Instance;
                if (audio != null && !audio.Muted) audio.Preview(AlertSound.Success);
                TimerFinished?.Invoke(t);
            }
        }

        // ═══════════════════════ Bucle principal ═══════════════════════

        private void Update()
        {
            while (_errors.TryDequeue(out var err))
                Debug.Log("[Telemetry] " + err);
            PublishOverlay();
            CheckTimers();

            if (_fetchRemoteHistory)
            {
                _fetchRemoteHistory = false;
                FetchRemoteHistory();
            }

            if (LivePipeline != null)
            {
                EventsPublished += LivePipeline.Drain(Bus, maxEventsPerFrame);
                var snap = LivePipeline.Snapshot;
                if (!ReferenceEquals(snap, Live))
                {
                    Live = snap;
                    State.ApplyLive(snap, DateTime.UtcNow);
                    RecordWallet(snap);
                    Trends.Add(snap, snap.LastFrameUtc);
                    LiveUpdated?.Invoke(snap);
                }
            }
            EvaluateAlerts();

            if (Pipeline == null) return;

            EventsPublished += Pipeline.Drain(Bus, maxEventsPerFrame);

            if (_caughtUpFlag && Pipeline.PendingEvents == 0)
            {
                _caughtUpFlag = false;
                CaughtUp?.Invoke();
            }

            Status = Pipeline.Source.Description + (Pipeline.IsCatchingUp ? " (leyendo histórico…)" : string.Empty);
        }
    }
}
