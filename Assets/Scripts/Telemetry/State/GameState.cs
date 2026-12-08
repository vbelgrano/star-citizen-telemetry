using System;
using System.Collections.Generic;
using System.Linq;
using SCTelemetry.Telemetry.Live;

namespace SCTelemetry.Telemetry.State
{
    /// <summary>
    /// Estado de juego combinado de las dos fuentes:
    /// - <see cref="ApplyLive"/>: snapshot de la API gRPC (asiento, nave, saldo...).
    /// - <see cref="Apply"/>: eventos de Game.log y eventos/conexión de gRPC.
    /// Se usa desde un único hilo (el principal de Unity). <see cref="Version"/> sube con cada cambio.
    /// </summary>
    public sealed partial class GameState
    {
        public const int MaxTimeline = 300;
        public const int MaxTransactions = 100;
        public const int MaxDestructions = 50;

        /// <summary>Tiempo sin datos de nave tras el cual se considera que ya no estás en ella.</summary>
        public static readonly TimeSpan LiveVehicleTimeout = TimeSpan.FromSeconds(2);

        private readonly List<TimelineEntry> _timeline = new List<TimelineEntry>();
        private readonly List<MissionInfo> _missions = new List<MissionInfo>();
        private readonly List<Transaction> _transactions = new List<Transaction>();
        private readonly List<DestructionInfo> _destructions = new List<DestructionInfo>();

        private VehicleRef _logVehicle;
        private VehicleRef _liveVehicle;
        private VehicleRef _seatVehicle;
        private long _lastLiveSequence = -1;
        private DateTime _lastLiveDeathUtc;
        private LiveConnectionState _liveConnection = LiveConnectionState.Stopped;

        public int Version { get; private set; }

        // ── Sesión ──
        public DateTime? SessionStartedUtc { get; private set; }
        public GameMode Mode { get; private set; }
        public string GameRules { get; private set; }
        public bool Connected { get; private set; }
        public string Nickname { get; private set; }
        public long PlayerGeid { get; private set; }
        public string ShardId { get; private set; }
        /// <summary>Nombre del shard, p. ej. "pub_euw1b_13165946_330" (ver <see cref="DisplayNames.Shard"/>).</summary>
        public string ShardName { get; private set; }
        public DateTime? SpawnedUtc { get; private set; }
        public LiveConnectionState LiveConnection => _liveConnection;

        // ── Personaje / nave ──
        public LocomotionState Locomotion { get; private set; }
        public CrewRole CrewRole { get; private set; }
        public string SeatName { get; private set; }
        public string SeatRole { get; private set; }
        /// <summary>Nave o vehículo actual: datos de gRPC → asiento → deducido del log.</summary>
        public VehicleRef CurrentVehicle => _liveVehicle ?? _seatVehicle ?? _logVehicle;
        public VehicleRef LastVehicle { get; private set; }

        // ── Ubicación y zonas ──
        public string LocationCode { get; private set; }
        public string LocationName { get; private set; }
        public DateTime? LocationSinceUtc { get; private set; }
        /// <summary>True si la ubicación se ha deducido del viaje cuántico (origen de la ruta o llegada) y no es exacta.</summary>
        public bool LocationApproximate { get; private set; }
        public bool? InArmistice { get; private set; }
        public bool? InMonitoredSpace { get; private set; }
        public bool InRestrictedArea { get; private set; }
        public string Jurisdiction { get; private set; }

        // ── Viaje cuántico (Game.log) ──
        public QuantumPhase QuantumPhase { get; private set; }
        public string QuantumOrigin { get; private set; }
        public string QuantumDestinationCode { get; private set; }
        public string QuantumDestination => DisplayNames.Location(QuantumDestinationCode);
        public double? QuantumFuelEstimate { get; private set; }
        public DateTime? QuantumUpdatedUtc { get; private set; }
        public int QuantumJumps { get; private set; }

        // ── Misiones ──
        public IReadOnlyList<MissionInfo> Missions => _missions;
        public int ActiveMissions => _missions.Count(m => m.Status == MissionStatus.Active);
        public int CompletedMissions => _missions.Count(m => m.Status == MissionStatus.Completed);
        public int FailedMissions => _missions.Count(m => m.Status == MissionStatus.Failed);
        public int AbandonedMissions => _missions.Count(m => m.Status == MissionStatus.Abandoned);

        // ── Economía ──
        /// <summary>Saldo actual según gRPC (null si no hay datos en directo).</summary>
        public long? UecBalance { get; private set; }
        public long? SessionStartBalance { get; private set; }
        public long BalanceChange => UecBalance.HasValue && SessionStartBalance.HasValue ? UecBalance.Value - SessionStartBalance.Value : 0;
        /// <summary>Cuándo se vio el primer saldo: puede ser después del inicio de sesión si la app se abrió más tarde.</summary>
        public DateTime? SessionStartBalanceUtc { get; private set; }

        /// <summary>
        /// Variación real del saldo (misiones, ventas, compras…) por hora desde el primer saldo visto.
        /// null sin saldo o con menos de 5 minutos.
        /// </summary>
        public double? BalancePerHour(DateTime nowUtc)
        {
            if (!SessionStartBalanceUtc.HasValue || !UecBalance.HasValue) return null;
            var elapsed = nowUtc - SessionStartBalanceUtc.Value;
            return elapsed.TotalMinutes < 5 ? (double?)null : BalanceChange / elapsed.TotalHours;
        }
        public double Spent { get; private set; }
        public double Earned { get; private set; }
        /// <summary>Compras de vehículos y equipo de nave de la sesión (incluidas en <see cref="Spent"/>).</summary>
        public IReadOnlyList<Transaction> Investments => _investments;
        private readonly List<Transaction> _investments = new List<Transaction>();
        /// <summary>Premios de misión (aviso "Awarded N aUEC"); aparte del comercio.</summary>
        public double AwardsEarned { get; private set; }
        public IReadOnlyList<Transaction> Transactions => _transactions;

        // ── Solo con gRPC 5.0+ (null con 4.10.3) ──
        /// <summary>True si la ubicación viene de gRPC (5.0) en vez de deducirse de Game.log.</summary>
        public bool LocationFromLive { get; private set; }
        public ContractDetails TrackedContract { get; private set; }
        public QuantumTravelInfo LiveQuantum { get; private set; }
        public uint? CrimeStat { get; private set; }

        // ── Personaje: lesiones ──
        public IReadOnlyList<InjuryInfo> Injuries => _injuries;
        private readonly List<InjuryInfo> _injuries = new List<InjuryInfo>();

        // ── Grupo y tripulación ──
        public IReadOnlyList<GroupMember> GroupMembers => _group;
        private readonly List<GroupMember> _group = new List<GroupMember>();
        public string GroupLeader { get; private set; }
        /// <summary>Estás en una party (aunque no se sepan los nombres: crearla no los dice).</summary>
        public bool InParty { get; private set; }
        /// <summary>Compañeros de party con marcador cerca de ti (ids; el log no da el nombre).</summary>
        public int PartyNearby => _peers.Values.Count(x => x.Nearby);
        /// <summary>Compañeros de party por id (marcadores), con nombre si se conoce.</summary>
        public IReadOnlyCollection<PartyPeer> PartyPeers => _peers.Values;
        private readonly Dictionary<long, PartyPeer> _peers = new Dictionary<long, PartyPeer>();
        /// <summary>Nombres conocidos por id (aprendidos o puestos por el usuario). No se borran al reiniciar la sesión.</summary>
        private readonly Dictionary<long, string> _peerNames = new Dictionary<long, string>();
        private (string name, DateTime t)? _pendingJoin;
        /// <summary>Se ha aprendido el nombre de un compañero (para guardarlo en los ajustes).</summary>
        public event Action<long, string> PartyNameLearned;

        /// <summary>Asigna un nombre a un id de jugador (lo pone el usuario o viene de los ajustes guardados).</summary>
        public void SetPartyName(long playerId, string name)
        {
            if (playerId == 0) return;
            name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            if (name == null) _peerNames.Remove(playerId); else _peerNames[playerId] = name;
            if (_peers.TryGetValue(playerId, out var p)) p.Name = name;
            Touch();
        }
        /// <summary>Canal de nave en el que estás (p. ej. "RSI Galaxy") y su dueño.</summary>
        public string CrewChannelShip { get; private set; }
        public string CrewChannelOwner { get; private set; }

        // ── Servicios ──
        public IReadOnlyList<RefineryOrder> RefineryOrders => _refinery;
        private readonly List<RefineryOrder> _refinery = new List<RefineryOrder>();
        public DateTime? HangarReadyUtc { get; private set; }
        public int? HangarQueuePlace { get; private set; }
        public double? HangarQueueWaitSeconds { get; private set; }
        public DateTime? HangarQueueUtc { get; private set; }

        /// <summary>Naves y vehículos usados en la sesión (nombre legible, en orden de uso).</summary>
        public IReadOnlyList<string> VehiclesUsed => _vehiclesUsed;

        /// <summary>SCU de mercancía comprados y vendidos en terminal esta sesión (el juego no informa de la bodega real).</summary>
        public double ScuBought { get; private set; }
        public double ScuSold { get; private set; }
        private readonly List<string> _vehiclesUsed = new List<string>();

        // ── Combate ──
        public IReadOnlyList<DestructionInfo> Destructions => _destructions;
        public int Deaths { get; private set; }
        public int Kills { get; private set; }

        /// <summary>Registro de actividad, el más reciente primero.</summary>
        public IReadOnlyList<TimelineEntry> Timeline => _timeline;

        /// <summary>Vacía todo (al cambiar de fuente).</summary>
        public void Reset()
        {
            ResetSession();
            _timeline.Clear();
            _liveConnection = LiveConnectionState.Stopped;
            _lastLiveSequence = -1;
            Touch();
        }

        private void ResetSession()
        {
            SessionStartedUtc = null;
            Mode = GameMode.Unknown;
            GameRules = null;
            Connected = false;
            ShardId = null;
            ShardName = null;
            SpawnedUtc = null;
            _logVehicle = null;
            _liveVehicle = null;
            _seatVehicle = null;
            LastVehicle = null;
            Locomotion = LocomotionState.Unknown;
            CrewRole = CrewRole.Unknown;
            SeatName = null;
            SeatRole = null;
            LocationCode = null;
            LocationName = null;
            LocationSinceUtc = null;
            LocationApproximate = false;
            InArmistice = null;
            InMonitoredSpace = null;
            InRestrictedArea = false;
            Jurisdiction = null;
            QuantumPhase = QuantumPhase.Idle;
            QuantumOrigin = null;
            QuantumDestinationCode = null;
            QuantumFuelEstimate = null;
            QuantumUpdatedUtc = null;
            QuantumJumps = 0;
            _missions.Clear();
            UecBalance = null;
            SessionStartBalance = null;
            SessionStartBalanceUtc = null;
            Spent = 0;
            Earned = 0;
            AwardsEarned = 0;
            _transactions.Clear();
            _investments.Clear();
            _destructions.Clear();
            Deaths = 0;
            Kills = 0;
            ResetLogSignals();
            LocationFromLive = false;
            TrackedContract = null;
            LiveQuantum = null;
            CrimeStat = null;
            _injuries.Clear();
            _group.Clear();
            GroupLeader = null;
            CrewChannelShip = null;
            CrewChannelOwner = null;
            InParty = false;
            _peers.Clear();
            _pendingJoin = null;
            _refinery.Clear();
            HangarReadyUtc = null;
            HangarQueuePlace = null;
            HangarQueueWaitSeconds = null;
            HangarQueueUtc = null;
            _vehiclesUsed.Clear();
            ScuBought = 0;
            ScuSold = 0;
        }

        // ═══════════════════════ gRPC: snapshot continuo ═══════════════════════

        public void ApplyLive(LiveTelemetrySnapshot s, DateTime nowUtc)
        {
            if (s == null || s.FrameCount == 0 || s.Sequence == _lastLiveSequence) return;
            _lastLiveSequence = s.Sequence;
            bool changed = false;

            // Nave (solo naves espaciales envían el bloque vehicle en 4.10.3).
            VehicleRef live = null;
            if (s.Vehicle != null && !LiveTelemetrySnapshot.IsStale(s.VehicleUtc, LiveVehicleTimeout, s.LastFrameUtc))
            {
                live = ParseVehicle(s.Vehicle.Name, s.Vehicle.ClassName);
            }

            // Asiento y locomoción (los eventos de asiento llegan incompletos: se deduce del estado).
            var st = s.Actor?.State;
            if (st != null)
            {
                if (st.Locomotion != Locomotion || st.CrewRole != CrewRole) changed = true;
                Locomotion = st.Locomotion;
                CrewRole = st.CrewRole;

                string seat = string.IsNullOrEmpty(st.SeatName) ? null : st.SeatName;
                if (!string.Equals(seat, SeatName, StringComparison.Ordinal))
                {
                    string previousSeat = SeatName;
                    SeatName = seat;
                    if (seat != null && DisplayNames.TryParseSeat(seat, out var cls, out var role))
                    {
                        SeatRole = role;
                        _seatVehicle = new VehicleRef(cls, 0, cls);
                        NoteVehicleUsed(_seatVehicle);
                        AddTimeline(s.LastFrameUtc, TimelineCategory.Vehicle,
                            $"Te sientas: {DisplayNames.SeatRole(role)} de {Pretty(_seatVehicle)}", null, false, false);
                    }
                    else if (seat != null)
                    {
                        SeatRole = null;
                        _seatVehicle = null;
                        AddTimeline(s.LastFrameUtc, TimelineCategory.Vehicle, $"Te sientas ({seat})", null, false, false);
                    }
                    else
                    {
                        SeatRole = null;
                        if (_seatVehicle != null) LastVehicle = _seatVehicle;
                        _seatVehicle = null;
                        if (previousSeat != null)
                            AddTimeline(s.LastFrameUtc, TimelineCategory.Vehicle, "Te levantas del asiento", null, false, false);
                    }
                    changed = true;
                }

                // Saldo
                if (SessionStartBalance == null && st.UecBalance > 0) // 0 = aún cargando
                {
                    SessionStartBalance = st.UecBalance;
                    SessionStartBalanceUtc = s.LastFrameUtc;
                }
                if (UecBalance.HasValue && st.UecBalance != UecBalance.Value)
                {
                    long delta = st.UecBalance - UecBalance.Value;
                    AddTimeline(s.LastFrameUtc, TimelineCategory.Economy,
                        $"Saldo {(delta > 0 ? "+" : "")}{delta:N0} aUEC", $"Saldo: {st.UecBalance:N0} aUEC", false, Math.Abs(delta) >= 100000);
                }
                if (UecBalance != st.UecBalance) changed = true;
                UecBalance = st.UecBalance;
            }

            if (st != null) changed |= ApplyLive50(st, s);
            changed |= ApplyLiveVehicle50(live != null ? s.Vehicle : null, s.LastFrameUtc);
            changed |= ApplyLiveGame50(s.Game);

            if (!Equals(live, _liveVehicle))
            {
                if (live != null)
                {
                    AddTimeline(s.LastFrameUtc, TimelineCategory.Vehicle, $"A los mandos de {Pretty(live)}", live.EntityName, false, false);
                    NoteVehicleUsed(live);
                }
                else if (_liveVehicle != null)
                    LastVehicle = _liveVehicle;
                _liveVehicle = live;
                changed = true;
            }

            if (changed) Touch();
        }

        // ── Campos de 5.0: prevalecen sobre lo deducido de Game.log cuando llegan ──

        private bool ApplyLive50(ActorStatus st, LiveTelemetrySnapshot s)
        {
            bool changed = false;
            var t = s.LastFrameUtc;

            if (string.IsNullOrEmpty(Nickname) && !string.IsNullOrEmpty(st.PlayerName)) { Nickname = st.PlayerName; changed = true; }

            var loc = st.Location;
            if (loc != null)
            {
                var cur = loc.Current;
                if (cur != null && !string.Equals(cur.Id, LocationCode, StringComparison.OrdinalIgnoreCase))
                {
                    LocationCode = cur.Id;
                    LocationName = string.IsNullOrEmpty(cur.DisplayName) ? DisplayNames.Location(cur.Id) : cur.DisplayName;
                    LocationSinceUtc = t;
                    string path = string.Join(" › ", loc.Hierarchy.Select(h => h.ToString()));
                    AddTimeline(t, TimelineCategory.Location, $"Ubicación: {LocationName}", path, false, false);
                    changed = true;
                }
                LocationFromLive = true;

                string jur = loc.Jurisdiction?.ToString();
                if (!string.IsNullOrEmpty(jur) && jur != Jurisdiction)
                {
                    Jurisdiction = jur;
                    AddTimeline(t, TimelineCategory.Zone, $"Jurisdicción: {jur}", null, false, false);
                    changed = true;
                }
                if (InArmistice != loc.ArmisticeZone)
                {
                    if (InArmistice.HasValue)
                        AddTimeline(t, TimelineCategory.Zone, loc.ArmisticeZone ? "Entras en zona de armisticio" : "Sales de la zona de armisticio", null, false, false);
                    InArmistice = loc.ArmisticeZone;
                    changed = true;
                }
            }

            var contract = st.TrackedContract?.Details;
            if (st.TrackedContract != null && !SameContract(contract, TrackedContract))
            {
                if (contract != null && contract.ContractId != TrackedContract?.ContractId)
                    AddTimeline(t, TimelineCategory.Mission, $"Contrato seguido: {contract.Title}", contract.GiverName, false, false);
                TrackedContract = contract;
                changed = true;
            }

            if (s.Actor?.State != null && (st.Location != null || st.TrackedContract != null || st.OperatorMode.HasValue))
            {
                // Solo 5.0 informa CrimeStat de forma fiable (en 4.10.3 el campo no existe y valdría 0).
                if (CrimeStat.HasValue && st.CrimeStat > CrimeStat.Value)
                    AddTimeline(t, TimelineCategory.Combat, $"CrimeStat sube a {st.CrimeStat}", null, false, true);
                if (CrimeStat != st.CrimeStat) { CrimeStat = st.CrimeStat; changed = true; }
            }
            return changed;
        }

        private bool ApplyLiveVehicle50(VehicleTelemetry v, DateTime t)
        {
            var qt = v?.QuantumTravel;
            var prev = LiveQuantum;
            if (qt == null && prev == null) return false;

            if (qt != null && qt.State == QuantumTravelState.Traveling && prev?.State != QuantumTravelState.Traveling)
                AddTimeline(t, TimelineCategory.Quantum, $"Salto cuántico hacia {qt.Destination?.ToString() ?? "destino desconocido"}",
                    qt.RemainingDistanceMeters.HasValue ? $"{qt.RemainingDistanceMeters.Value / 1000:N0} km" : null, false, false);

            // ETA y distancia cambian en cada trama: la UI las lee del snapshot en directo.
            // Aquí solo cuenta como cambio de estado la fase o el destino.
            bool changed = prev?.State != qt?.State || prev?.Destination?.Id != qt?.Destination?.Id;
            LiveQuantum = qt;
            return changed;
        }

        private bool ApplyLiveGame50(GameInfo g)
        {
            if (g == null) return false;
            bool changed = false;
            var shard = g.Debug?.ShardName ?? g.Debug?.ShardId;
            if (!string.IsNullOrEmpty(shard) && shard != ShardName) { ShardName = shard; changed = true; }
            if (g.State == GameStateKind.FrontEnd && Mode != GameMode.Menu) { Mode = GameMode.Menu; changed = true; }
            else if (g.State == GameStateKind.InGame && (Mode == GameMode.Unknown || Mode == GameMode.Menu))
            {
                Mode = GameMode.PersistentUniverse;
                changed = true;
            }
            return changed;
        }

        private static bool SameContract(ContractDetails a, ContractDetails b) =>
            a == null ? b == null : b != null && a.ContractId == b.ContractId && a.CurrentObjective == b.CurrentObjective &&
                                    a.ObjectivesCompleted == b.ObjectivesCompleted && a.ObjectivesTotal == b.ObjectivesTotal;

        // ═══════════════════════ Eventos (Game.log + gRPC) ═══════════════════════

        public void Apply(TelemetryEvent e)
        {
            if (e == null) return;
            bool hist = e.IsCatchUp;
            var t = e.Timestamp;

            var signal = ApplyLogSignal(e, t, hist);
            if (signal != Signal.NotMine)
            {
                if (signal == Signal.Changed) Touch();
                return;
            }

            switch (e)
            {
                case SessionStartedEvent _:
                    ResetSession();
                    SessionStartedUtc = t;
                    AddTimeline(t, TimelineCategory.System, "Juego iniciado", null, hist, false);
                    break;

                case ServerConnectedEvent c:
                {
                    // Patrón real (4.10): menú = conexión "GameClient" (local) + "Replicant", ambas SC_Frontend.
                    // Al entrar al PU solo se reconecta "Replicant" (sigue diciendo SC_Frontend): no cambia el modo.
                    if (c.PlayerGeid != 0) PlayerGeid = c.PlayerGeid;
                    if (!string.IsNullOrEmpty(c.Nickname)) Nickname = c.Nickname;
                    GameMode mode = Mode;
                    if (c.GameRules != null && c.GameRules.StartsWith("EA_", StringComparison.Ordinal)) mode = GameMode.ArenaCommander;
                    else if (string.Equals(c.HostType, "GameClient", StringComparison.Ordinal)) mode = GameMode.Menu;
                    else if (mode == GameMode.Unknown) mode = ModeFor(c.GameRules);

                    if (mode != Mode || !Connected)
                        AddTimeline(t, TimelineCategory.Network, $"Conectado: {ModeText(mode)}", c.GameRules, hist, false);
                    Mode = mode;
                    GameRules = c.GameRules;
                    Connected = true;
                    break;
                }

                case ServerDisconnectedEvent d:
                    // "Nub destroyed" (local) ocurre en cada transición menú → PU; solo cuenta la desconexión remota.
                    if (d.IsRemote)
                    {
                        Connected = false;
                        if (Mode == GameMode.PersistentUniverse) { ShardId = null; ShardName = null; }
                        AddTimeline(t, TimelineCategory.Network, $"Desconectado de {ModeText(Mode)}", d.Reason, hist, false);
                    }
                    break;

                case JoinPuEvent j:
                    ShardId = j.ShardId;
                    Mode = GameMode.PersistentUniverse;
                    Connected = true;
                    AddTimeline(t, TimelineCategory.Network, "Entrando al universo persistente", $"Shard {j.ShardId}", hist, false);
                    break;

                case ShardAssignedEvent sa:
                    if (sa.ShardName == ShardName) return;
                    ShardName = sa.ShardName;
                    AddTimeline(t, TimelineCategory.Network, $"Shard {DisplayNames.Shard(sa.ShardName)}", sa.ShardName, hist, false);
                    break;

                case PlayerSpawnedEvent _:
                    SpawnedUtc = t;
                    AddTimeline(t, TimelineCategory.System, "Has aparecido en el mundo", null, hist, false);
                    break;

                case LocationReportedEvent l:
                    // Con gRPC 5.0 la ubicación viene del stream, que es más precisa y continua.
                    if (!LocationFromLive && (LocationApproximate || !string.Equals(l.Location, LocationCode, StringComparison.OrdinalIgnoreCase)))
                    {
                        bool changed = !string.Equals(l.Location, LocationCode, StringComparison.OrdinalIgnoreCase);
                        LocationCode = l.Location;
                        LocationName = DisplayNames.Location(l.Location);
                        LocationApproximate = false;
                        if (changed)
                        {
                            LocationSinceUtc = t;
                            AddTimeline(t, TimelineCategory.Location, $"Ubicación: {LocationName}", l.Location, hist, false);
                        }
                    }
                    break;

                case VehicleControlReleasedEvent r:
                    if (_logVehicle != null && _logVehicle.Equals(r.Vehicle)) _logVehicle = null;
                    LastVehicle = r.Vehicle;
                    if (_liveVehicle == null && _seatVehicle == null)
                        AddTimeline(t, TimelineCategory.Vehicle, $"Dejas los mandos de {Pretty(r.Vehicle)}", r.Vehicle.EntityName, hist, false);
                    break;

                case QuantumTargetSelectedEvent q:
                    NoteLogVehicle(q.Vehicle, t, hist);
                    if (!string.Equals(q.Destination, QuantumDestinationCode, StringComparison.Ordinal) || QuantumPhase == QuantumPhase.Arrived)
                        AddTimeline(t, TimelineCategory.Quantum, $"Destino cuántico: {DisplayNames.Location(q.Destination)}", q.Destination, hist, false);
                    QuantumPhase = QuantumPhase.TargetSelected;
                    QuantumDestinationCode = q.Destination;
                    QuantumFuelEstimate = null;
                    QuantumUpdatedUtc = t;
                    break;

                case QuantumRouteCalculatedEvent rc:
                    NoteLogVehicle(rc.Vehicle, t, hist);
                    QuantumOrigin = DisplayNames.Location(rc.StartLocation);
                    QuantumDestinationCode = rc.Destination;
                    QuantumUpdatedUtc = t;
                    // El origen proyectado de la ruta es una buena pista de dónde estás si no hay nada mejor.
                    if (!LocationFromLive && (LocationName == null || LocationApproximate))
                        SetApproximateLocation(rc.StartLocation, t);
                    break;

                case QuantumRouteReadyEvent rr:
                    NoteLogVehicle(rr.Vehicle, t, hist);
                    QuantumDestinationCode = rr.Destination;
                    QuantumFuelEstimate = rr.FuelEstimate;
                    QuantumPhase = QuantumPhase.RouteReady;
                    QuantumUpdatedUtc = t;
                    break;

                case QuantumArrivedEvent a:
                    NoteLogVehicle(a.Vehicle, t, hist);
                    QuantumPhase = QuantumPhase.Arrived;
                    QuantumJumps++;
                    QuantumUpdatedUtc = t;
                    // Tras un salto, la ubicación anterior ya no vale: pasa a ser el destino (aproximada).
                    if (!LocationFromLive && !string.IsNullOrEmpty(QuantumDestinationCode))
                        SetApproximateLocation(QuantumDestinationCode, t);
                    AddTimeline(t, TimelineCategory.Quantum, $"Llegada a {QuantumDestination}", null, hist, false);
                    break;

                case HudNotificationEvent n:
                    ApplyNotification(n, t, hist);
                    break;

                case MissionEndedEvent mend:
                    ApplyMissionEnded(mend, t, hist);
                    break;

                case PartyMarkerEvent pm:
                    if (pm.PlayerId != 0 && pm.PlayerId == PlayerGeid) break; // el tuyo propio
                    ApplyPartyMarker(pm, t);
                    break;

                case ShopPurchaseRequestedEvent p:
                    AddTransaction(new Transaction
                    {
                        TimeUtc = t,
                        Description = $"Compra: {DisplayNames.Item(p.ItemName)}" + (p.Quantity > 1 ? $" ×{p.Quantity}" : ""),
                        Shop = DisplayNames.Shop(p.ShopName),
                        Amount = -p.Price,
                        IsShopItem = true,
                        IsInvestment = PurchaseKind.IsInvestment(p.ItemName),
                    }, hist);
                    break;

                case CommodityTradeRequestedEvent ct:
                    double scu = ct.QuantityUnit == "cSCU" ? ct.Quantity / 100.0 : ct.Quantity * Math.Max(1, ct.BoxSize);
                    AddTransaction(new Transaction
                    {
                        TimeUtc = t,
                        Description = (ct.Direction == TradeDirection.Buy ? "Compra de mercancía" : "Venta de mercancía") + $" ({scu:0.##} SCU)",
                        Shop = DisplayNames.Shop(ct.ShopName),
                        Amount = ct.Direction == TradeDirection.Buy ? -ct.TotalPrice : ct.TotalPrice,
                        Scu = ct.Direction == TradeDirection.Buy ? scu : -scu,
                    }, hist);
                    if (ct.Direction == TradeDirection.Buy) ScuBought += scu; else ScuSold += scu;
                    break;

                case ShopTransactionResultEvent sr when !sr.Success:
                    var last = _transactions.FirstOrDefault(x => !x.Failed);
                    if (last != null && (t - last.TimeUtc).TotalSeconds <= 30)
                    {
                        last.Failed = true;
                        if (last.Amount < 0) Spent += last.Amount; else Earned -= last.Amount;
                        if (last.Scu > 0) ScuBought -= last.Scu; else if (last.Scu < 0) ScuSold += last.Scu;
                        AddTimeline(t, TimelineCategory.Economy, $"Operación rechazada: {last.Description}", sr.Result, hist, false);
                    }
                    break;

                case VehicleDestroyedEvent vd:
                    bool local = PlayerGeid != 0 && (vd.OwnerId == PlayerGeid || vd.KillerId == PlayerGeid || vd.DriverId == PlayerGeid);
                    _destructions.Insert(0, new DestructionInfo
                    {
                        TimeUtc = t,
                        Vehicle = vd.Vehicle,
                        Reason = vd.Reason,
                        Killer = vd.KillerName,
                        InvolvesLocalPlayer = local,
                        FullyDestroyed = vd.LevelTo >= 2,
                    });
                    Trim(_destructions, MaxDestructions);
                    if (local || vd.LevelTo >= 2)
                        AddTimeline(t, TimelineCategory.Combat,
                            $"{Pretty(vd.Vehicle)} {(vd.LevelTo >= 2 ? "destruida" : "inutilizada")} ({vd.Reason})",
                            string.IsNullOrEmpty(vd.KillerName) || vd.KillerName == "none" ? null : $"Por {vd.KillerName}", hist, local);
                    if (_logVehicle != null && _logVehicle.Equals(vd.Vehicle) && vd.LevelTo >= 2) _logVehicle = null;
                    break;

                case ActorDeathEvent ad:
                    bool me = !string.IsNullOrEmpty(Nickname) && string.Equals(ad.Victim, Nickname, StringComparison.OrdinalIgnoreCase);
                    bool killedByMe = !me && !string.IsNullOrEmpty(Nickname) && string.Equals(ad.Killer, Nickname, StringComparison.OrdinalIgnoreCase);
                    if (me && (t - _lastLiveDeathUtc).TotalSeconds > 10) Deaths++;
                    if (killedByMe) Kills++;
                    AddTimeline(t, TimelineCategory.Combat,
                        me ? $"Has muerto ({ad.DamageType})" : $"{ad.Victim} muerto por {ad.Killer}",
                        ad.Weapon, hist, me || killedByMe);
                    break;

                case LiveGameEvent lg:
                    ApplyLiveEvent(lg, t);
                    break;

                case LiveConnectionChangedEvent lc:
                    var prev = _liveConnection;
                    _liveConnection = lc.State;
                    if (lc.State == LiveConnectionState.Streaming && prev != LiveConnectionState.Streaming)
                        AddTimeline(t, TimelineCategory.System, "Telemetría en directo conectada", null, false, false);
                    else if (prev == LiveConnectionState.Streaming && lc.State != LiveConnectionState.Streaming)
                        AddTimeline(t, TimelineCategory.System, "Telemetría en directo perdida", lc.Detail, false, false);
                    break;

                default:
                    return; // evento no relevante para el estado: no cambia la versión
            }

            Touch();
        }

        private void ApplyLiveEvent(LiveGameEvent e, DateTime t)
        {
            switch (e.Kind)
            {
                case LiveGameEventKind.ActorDead:
                    if (!DeathAlreadyCounted(t)) Deaths++; // puede haberse contado ya desde el log
                    _lastLiveDeathUtc = t;
                    AddTimeline(t, TimelineCategory.Combat, "Has muerto", null, false, true);
                    break;
                case LiveGameEventKind.ActorDowned:
                    AddTimeline(t, TimelineCategory.Combat, "Has caído (derribado)", null, false, true);
                    break;
                case LiveGameEventKind.ActorRespawn:
                    _injuries.Clear();
                    AddTimeline(t, TimelineCategory.System, "Reapareces", null, false, false);
                    break;
                case LiveGameEventKind.ActorSpawn:
                    AddTimeline(t, TimelineCategory.System, "Apareces en el mundo", null, false, false);
                    break;
                // Sentarse/levantarse se deducen del snapshot (los eventos llegan incompletos en 4.10.3).
            }
        }

        private void ApplyNotification(HudNotificationEvent n, DateTime t, bool hist)
        {
            if (ApplyRichNotification(n, t, hist)) return;
            if (NotificationClassifier.TryParseReward(n.Title, out double reward))
            {
                AwardsEarned += reward;
                AddTimeline(t, TimelineCategory.Economy, $"Premio de misión: +{reward:N0} aUEC", null, hist, reward >= 100000);
                return;
            }
            var kind = NotificationClassifier.Classify(n.Title, out var jurisdiction);
            switch (kind)
            {
                case NotificationKind.ArmisticeEnter: InArmistice = true; break;
                case NotificationKind.ArmisticeLeave: InArmistice = false; break;
                case NotificationKind.MonitoredEnter: InMonitoredSpace = true; break;
                case NotificationKind.MonitoredExit: InMonitoredSpace = false; break;
                case NotificationKind.RestrictedEnter: InRestrictedArea = true; break;
                case NotificationKind.RestrictedLeave: InRestrictedArea = false; break;
                case NotificationKind.Jurisdiction: Jurisdiction = jurisdiction; break;
            }

            if (NotificationClassifier.IsMission(kind))
            {
                ApplyMission(n, kind, t, hist);
                return;
            }

            var category = kind == NotificationKind.Other ? TimelineCategory.Notification : TimelineCategory.Zone;
            string text = string.IsNullOrEmpty(n.Body) ? n.Title : $"{n.Title}: {n.Body}";
            AddTimeline(t, category, text, null, hist, false);
        }

        /// <summary>&lt;EndMission&gt;: cierra la misión aunque no haya aviso (abandono o retirada).</summary>
        private void ApplyMissionEnded(MissionEndedEvent e, DateTime t, bool hist)
        {
            if (PlayerGeid != 0 && e.PlayerId != 0 && e.PlayerId != PlayerGeid) return;
            var m = _missions.FirstOrDefault(x => x.MissionId == e.MissionId);
            MissionStatus status;
            switch (e.CompletionType)
            {
                case "Complete": status = MissionStatus.Completed; break;
                case "Fail": status = MissionStatus.Failed; break;
                default: status = MissionStatus.Abandoned; break; // Abandon, Deactivate y lo que venga
            }
            bool alreadyClosed = m != null && m.Status != MissionStatus.Active;
            if (m != null)
            {
                if (m.Status == MissionStatus.Active || status == MissionStatus.Abandoned) m.Status = status;
                m.UpdatedUtc = t;
            }
            // Completar y fallar ya tienen su aviso del HUD; abandonar y retirar no.
            if (status == MissionStatus.Abandoned && !alreadyClosed)
            {
                string name = m?.Name ?? "Contrato";
                AddTimeline(t, TimelineCategory.Mission,
                    e.CompletionType == "Abandon" ? $"Contrato abandonado: {name}" : $"Contrato retirado: {name}", null, hist, false);
            }
        }

        private void ApplyMission(HudNotificationEvent n, NotificationKind kind, DateTime t, bool hist)
        {
            string key = n.MissionId?.ToString() ?? "name:" + n.Body;
            var m = _missions.FirstOrDefault(x => x.Key == key);
            bool isContract = kind == NotificationKind.ContractAccepted || kind == NotificationKind.ContractComplete ||
                              kind == NotificationKind.ContractFailed;

            if (m == null && (isContract || kind == NotificationKind.ObjectiveNew || kind == NotificationKind.ObjectiveComplete))
            {
                m = new MissionInfo { Key = key, MissionId = n.MissionId, AcceptedUtc = t, Status = MissionStatus.Active };
                _missions.Insert(0, m);
            }

            string text;
            bool important = false;
            switch (kind)
            {
                case NotificationKind.ContractAccepted:
                    m.Name = n.Body;
                    m.Status = MissionStatus.Active;
                    text = $"Contrato aceptado: {n.Body}";
                    break;
                case NotificationKind.ContractComplete:
                    if (string.IsNullOrEmpty(m.Name)) m.Name = n.Body;
                    m.Status = MissionStatus.Completed;
                    text = $"Contrato completado: {n.Body}";
                    important = true;
                    break;
                case NotificationKind.ContractFailed:
                    if (string.IsNullOrEmpty(m.Name)) m.Name = n.Body;
                    m.Status = MissionStatus.Failed;
                    text = $"Contrato fallido: {n.Body}";
                    important = true;
                    break;
                case NotificationKind.ObjectiveNew:
                    m.CurrentObjective = n.Body;
                    text = $"Nuevo objetivo: {n.Body}";
                    break;
                case NotificationKind.ObjectiveComplete:
                    m.ObjectivesCompleted++;
                    text = $"Objetivo completado: {n.Body}";
                    break;
                case NotificationKind.ObjectiveWithdrawn:
                case NotificationKind.ObjectiveFailed:
                    text = $"{n.Title}: {n.Body}";
                    break;
                default: // compartido, no aceptado
                    text = string.IsNullOrEmpty(n.Body) ? n.Title : $"{n.Title}: {n.Body}";
                    break;
            }

            if (m != null)
            {
                m.UpdatedUtc = t;
                if (string.IsNullOrEmpty(m.Name)) m.Name = "Contrato";
                // Más reciente primero
                _missions.Remove(m);
                _missions.Insert(0, m);
            }
            AddTimeline(t, TimelineCategory.Mission, text, null, hist, important);
        }

        // ═══════════════════════ Utilidades ═══════════════════════

        private void SetApproximateLocation(string code, DateTime t)
        {
            if (string.IsNullOrWhiteSpace(code)) return;
            string name = DisplayNames.Location(code);
            if (name != LocationName || !LocationApproximate) LocationSinceUtc = t;
            LocationCode = code;
            LocationName = name;
            LocationApproximate = true;
        }

        private void NoteLogVehicle(VehicleRef v, DateTime t, bool hist)
        {
            if (v == null || v.EntityId == 0) return;
            if (!v.Equals(_logVehicle) && _liveVehicle == null && _seatVehicle == null)
                AddTimeline(t, TimelineCategory.Vehicle, $"A los mandos de {Pretty(v)}", v.EntityName, hist, false);
            _logVehicle = v;
            NoteVehicleUsed(v);
        }

        private void AddTransaction(Transaction tx, bool hist)
        {
            _transactions.Insert(0, tx);
            Trim(_transactions, MaxTransactions);
            if (tx.IsInvestment) _investments.Add(tx);
            if (tx.Amount < 0) Spent -= tx.Amount; else Earned += tx.Amount;
            AddTimeline(tx.TimeUtc, TimelineCategory.Economy, $"{tx.Description} · {Math.Abs(tx.Amount):N0} aUEC", tx.Shop, hist, false);
        }

        private void AddTimeline(DateTime t, TimelineCategory c, string text, string detail, bool hist, bool important)
        {
            _timeline.Insert(0, new TimelineEntry(t, c, text, detail, hist, important));
            Trim(_timeline, MaxTimeline);
        }

        private static void Trim<T>(List<T> list, int max)
        {
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
        }

        private void Touch() => Version++;

        /// <summary>"DRAK_Golem_Teach_955546703108" (+ clase) → VehicleRef con fabricante deducido del prefijo.</summary>
        public static VehicleRef ParseVehicle(string entityName, string className)
        {
            string name = string.IsNullOrEmpty(entityName) ? className : entityName;
            if (string.IsNullOrEmpty(name)) return null;
            int us = name.LastIndexOf('_');
            long id = 0;
            if (us > 0) long.TryParse(name.Substring(us + 1), out id);
            return new VehicleRef(name, id, string.IsNullOrEmpty(className) ? null : className);
        }

        public static string Pretty(VehicleRef v)
        {
            if (v == null) return "—";
            string mfr = v.ManufacturerName;
            return string.IsNullOrEmpty(mfr) ? v.ModelName : $"{mfr} {v.ModelName}";
        }

        public static GameMode ModeFor(string gameRules)
        {
            if (string.IsNullOrEmpty(gameRules)) return GameMode.Unknown;
            if (gameRules == "SC_Frontend") return GameMode.Menu;
            if (gameRules.StartsWith("EA_", StringComparison.Ordinal)) return GameMode.ArenaCommander;
            return GameMode.Other;
        }

        public static string ModeText(GameMode m) => m switch
        {
            GameMode.Menu => "menú principal",
            GameMode.PersistentUniverse => "universo persistente",
            GameMode.ArenaCommander => "Arena Commander",
            GameMode.Other => "otro modo",
            _ => "desconocido",
        };
    }
}
