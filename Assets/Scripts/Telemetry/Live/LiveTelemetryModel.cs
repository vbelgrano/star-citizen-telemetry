using System;
using System.Collections.Generic;

// Modelo normalizado de la telemetría en directo (API gRPC del juego).
// Es independiente de protobuf/gRPC: la UI y la lógica solo ven estos tipos.
// Si una versión futura del juego cambia el esquema, se adapta el mapper, no esto.
// Campos y enums reflejan sc.game.telemetry.v1 (4.10.3); ver docs/GRPC_API.md.

namespace SCTelemetry.Telemetry.Live
{
    public enum DeploymentState { Unknown, Retracted, Deploying, Deployed, Retracting }
    public enum VehicleKind { Unknown, Spaceship, Ground, Gravlev, Boat }
    public enum LocomotionState { Unknown, OnFoot, Eva, Seated }
    public enum CrewRole { Unknown, Pilot, Gunner, Crew }
    public enum DoorOpenState { Unknown, Opened, Closed }
    public enum DoorLockState { Unknown, Unlocked, Locked }
    public enum CountermeasureKind { Unknown, Decoy, Noise }

    public enum AnnunciatorState { Unknown, Nominal, Off, MinorFlashing, MinorOn, MajorFlashing, MajorOn }

    public enum LiveGameEventKind { Unknown, ActorSpawn, ActorDead, ActorEnterSeat, ActorLeaveSeat, ActorRespawn, ActorDowned }

    // ── Añadidos en 5.0 (con 4.10.3 no llegan y quedan en Unknown / null) ──
    public enum VehicleMasterMode { Unknown, Navigation, Scm, Stealth }
    public enum OperatorMode
    {
        Unknown = 0, Inactive = 1, Flight = 2, Combat = 3, Turret = 4, Missile = 5,
        Scanning = 6, Mining = 7, QuantumNavigation = 8, Refuel = 9, Salvage = 11,
    }
    public enum QuantumTravelState { Unknown, Off, Idle, Aligning, Traveling, Cooldown }
    public enum GameStateKind { Unknown, FrontEnd, Loading, InGame }

    /// <summary>Sistema que puede estar disponible (enabled) y además activado (active). Proto: Availability.</summary>
    public readonly struct Availability
    {
        public readonly bool Enabled;
        public readonly bool Active;
        public Availability(bool enabled, bool active) { Enabled = enabled; Active = active; }
        public override string ToString() => !Enabled ? "n/d" : Active ? "ON" : "OFF";
    }

    /// <summary>Valor con máximo. Proto: Gauge.</summary>
    public readonly struct Gauge
    {
        public readonly float Current;
        public readonly float Max;
        public Gauge(float current, float max) { Current = current; Max = max; }
        public float Ratio => Max > 0 ? Current / Max : 0f;
        public override string ToString() => $"{Current:0.##}/{Max:0.##}";
    }

    // ───────────────────────── Nave ─────────────────────────

    public sealed class VehicleTelemetry
    {
        public string Name { get; set; }
        public string ClassName { get; set; }
        public string Manufacturer { get; set; }
        public VehicleKind Kind { get; set; }
        public bool LightsEnabled { get; set; }
        /// <summary>null si el juego no lo envía (campo opcional).</summary>
        public DoorStatus Doors { get; set; }
        public AnnunciatorPanel Annunciators { get; set; }
        public FlightTelemetry Flight { get; set; }
        public PowerTelemetry Power { get; set; }

        // 5.0
        public VehicleShields Shields { get; set; }
        /// <summary>Salud del casco (5.0). null si no llega.</summary>
        public float? Health { get; set; }
        public MasterModeState MasterMode { get; set; }
        public QuantumTravelInfo QuantumTravel { get; set; }

        /// <summary>
        /// Al encender o con los motores apagados el juego manda el hidrógeno a 0 (visto en 4.10 incluso con la planta
        /// encendida): no es que el depósito esté vacío.
        /// </summary>
        public bool FuelUnknown => Power != null && (!Power.Powerplants || !Power.Engines)
                                   && (Flight?.Instruments?.HydrogenFuel ?? 1f) <= 0f;
    }

    /// <summary>Escudos (5.0): nivel global y por cara.</summary>
    public sealed class VehicleShields
    {
        public float Level { get; set; }
        public IReadOnlyList<float> Faces { get; set; } = Array.Empty<float>();
    }

    public sealed class MasterModeState
    {
        public VehicleMasterMode Mode { get; set; }
        public bool Spooled { get; set; }
    }

    /// <summary>Nombre de ubicación con id interno y nombre visible (5.0).</summary>
    public sealed class LocationName
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public override string ToString() => string.IsNullOrEmpty(DisplayName) ? Id : DisplayName;
    }

    /// <summary>Viaje cuántico en curso (5.0).</summary>
    public sealed class QuantumTravelInfo
    {
        public QuantumTravelState State { get; set; }
        public float SpoolRatio { get; set; }
        public float CalibrationRatio { get; set; }
        public LocationName Destination { get; set; }
        public float? EtaSeconds { get; set; }
        public double? RemainingDistanceMeters { get; set; }
    }

    public sealed class DoorStatus
    {
        public DoorOpenState Open { get; set; }
        public DoorLockState Lock { get; set; }
    }

    public sealed class FlightTelemetry
    {
        public FlightState State { get; set; }
        public FlightSettings Settings { get; set; }
        public FlightInstruments Instruments { get; set; }
    }

    public sealed class FlightState
    {
        public bool IsLanded { get; set; }
        /// <summary>null = la nave no tiene ese componente o el juego no lo informa.</summary>
        public DeploymentState? Gear { get; set; }
        public DeploymentState? Vtol { get; set; }
        public DeploymentState? Transformation { get; set; }
    }

    /// <summary>Ajustes del IFCS (control de vuelo) y del HUD.</summary>
    public sealed class FlightSettings
    {
        public Availability Coupled { get; set; }
        public Availability Esp { get; set; }
        public Availability GravityCompensation { get; set; }
        public Availability GSafe { get; set; }
        public Availability CruiseMode { get; set; }
        public bool SpacebrakeEnablesBoost { get; set; }
        public Availability SpeedLimiter { get; set; }
        public Availability ProximityAssist { get; set; }
        public Availability ProximityAssistLanding { get; set; }
        public Availability Stability { get; set; }
        public Availability Core { get; set; }
        public bool AdvancedHudScm { get; set; }
        public bool AdvancedHudNav { get; set; }
        public bool AdvancedHudLabels { get; set; }
        public bool CoursePrediction { get; set; }
        public Availability WindCompensation { get; set; }
        public bool GSafeDisabledByBoost { get; set; }
        public Availability CommandBehaviour { get; set; }
        public bool LightAmplification { get; set; }
    }

    /// <summary>
    /// Instrumentos de vuelo. Las unidades no están documentadas por CIG;
    /// se anotan en docs/GRPC_API.md a medida que se verifiquen en vivo.
    /// </summary>
    public sealed class FlightInstruments
    {
        public float Speed { get; set; }
        public float HydrogenFuel { get; set; }
        /// <summary>Fracción 0–1. null = no aplica (opcional desde 5.0; en 4.10.3, null también cuando vale 0).</summary>
        public float? QuantumFuel { get; set; }
        public Gauge? GMeter { get; set; }
        public ThrusterBoost Boost { get; set; }
        /// <summary>m sobre el nivel del mar. null = no aplica (p. ej. en el espacio; opcional desde 5.0).</summary>
        public float? Altitude { get; set; }
        /// <summary>m sobre el suelo. null = no aplica (el juego envía FLT_MAX).</summary>
        public float? RadarAltitude { get; set; }
        public float VerticalSpeed { get; set; }
        public float AtmosphericDensity { get; set; }
        public float Heading { get; set; }
    }

    public sealed class ThrusterBoost
    {
        public bool Engaged { get; set; }
        public float Output { get; set; }
        public float Reserves { get; set; }
        public bool Critical { get; set; }
    }

    public sealed class PowerTelemetry
    {
        public bool Powerplants { get; set; }
        public bool Engines { get; set; }
        public bool Weapons { get; set; }
        public bool Coolers { get; set; }
        public bool LifeSupport { get; set; }
        public bool GravityGenerators { get; set; }
        public bool Sensors { get; set; }
        public bool ShieldGenerators { get; set; }
        public bool ShieldEmitters { get; set; }
    }

    /// <summary>Testigos de aviso del panel (PWR, WPN, THR...).</summary>
    public sealed class AnnunciatorPanel
    {
        public AnnunciatorState Power { get; set; }
        public AnnunciatorState Weapons { get; set; }
        public AnnunciatorState Thrusters { get; set; }
        public AnnunciatorState Shields { get; set; }
        public AnnunciatorState Coolers { get; set; }
        public AnnunciatorState QuantumDrive { get; set; }
        public AnnunciatorState Radar { get; set; }
        public AnnunciatorState Proximity { get; set; }
        public AnnunciatorState Hit { get; set; }
        public AnnunciatorState Missile { get; set; }
    }

    // ───────────────────────── Armas ─────────────────────────

    public sealed class WeaponsTelemetry
    {
        public WeaponsSettings Settings { get; set; }
        public uint PresetIndex { get; set; }
        public string PresetName { get; set; }
        public IReadOnlyList<WeaponStatus> Weapons { get; set; } = Array.Empty<WeaponStatus>();
        public IReadOnlyList<CountermeasureStatus> Countermeasures { get; set; } = Array.Empty<CountermeasureStatus>();
    }

    public sealed class WeaponsSettings
    {
        public bool FallbackConvergenceDistance { get; set; }
        public bool MagnifiedUi { get; set; }
        public bool PrecisionLines { get; set; }
        public bool StaggeredFire { get; set; }
        public bool UseLagPips { get; set; }
        public bool UseSinglePips { get; set; }
        public bool UseFadingPips { get; set; }
        public bool GimbalsLocked { get; set; }
    }

    public sealed class WeaponStatus
    {
        public string Name { get; set; }
        public bool IsPowered { get; set; }
        public bool ReadyToFire { get; set; }
        public bool ContainedInPreset { get; set; }
    }

    public sealed class CountermeasureStatus
    {
        public CountermeasureKind Kind { get; set; }
        public uint Amount { get; set; }
    }

    // ───────────────────────── Personaje ─────────────────────────

    public sealed class ActorTelemetry
    {
        public ActorVitals Vitals { get; set; }
        public ActorStatus State { get; set; }
        public ActorEnvironment Environment { get; set; }
    }

    public sealed class ActorVitals
    {
        public Gauge Health { get; set; }
        public Gauge Oxygen { get; set; }
        public Gauge Hunger { get; set; }
        public Gauge Thirst { get; set; }
        public Gauge BodyTemperature { get; set; }
        public float HeartRate { get; set; }
        public float Gravity { get; set; }
        public float Pressure { get; set; }
        public int IntoxicationLevel { get; set; }
    }

    public sealed class ActorStatus
    {
        public LocomotionState Locomotion { get; set; }
        public CrewRole CrewRole { get; set; }
        public string SeatName { get; set; }
        /// <summary>Saldo de aUEC del jugador.</summary>
        public long UecBalance { get; set; }

        // 5.0
        public OperatorMode? OperatorMode { get; set; }
        public ActorLocation Location { get; set; }
        public TrackedContract TrackedContract { get; set; }
        public uint CrimeStat { get; set; }
        public string PlayerName { get; set; }
    }

    /// <summary>Ubicación del jugador (5.0): jerarquía de más general a más concreta, jurisdicción y armisticio.</summary>
    public sealed class ActorLocation
    {
        public IReadOnlyList<LocationName> Hierarchy { get; set; } = Array.Empty<LocationName>();
        public LocationName Jurisdiction { get; set; }
        public bool ArmisticeZone { get; set; }
        /// <summary>El nivel más concreto de la jerarquía.</summary>
        public LocationName Current => Hierarchy.Count > 0 ? Hierarchy[Hierarchy.Count - 1] : null;
    }

    /// <summary>Contrato seguido (5.0). <see cref="Details"/> null = ninguno.</summary>
    public sealed class TrackedContract
    {
        public uint Revision { get; set; }
        public ContractDetails Details { get; set; }
    }

    public sealed class ContractDetails
    {
        public string ContractId { get; set; }
        public string Title { get; set; }
        public string GiverName { get; set; }
        public string CurrentObjective { get; set; }
        public uint ObjectivesCompleted { get; set; }
        public uint ObjectivesTotal { get; set; }
        public DateTime? EndsAtUtc { get; set; }
    }

    public sealed class ActorEnvironment
    {
        public float ExternalTemperature { get; set; }
        public float AmbientRadiationRate { get; set; }
        public bool BreathableAtmosphere { get; set; }
    }

    // ───────────────────────── Otros ─────────────────────────

    public readonly struct AxisFeedback
    {
        public readonly float Resistance;
        public readonly float Damping;
        public AxisFeedback(float resistance, float damping) { Resistance = resistance; Damping = damping; }
    }

    public sealed class FeedbackAxes
    {
        public AxisFeedback X { get; set; }
        public AxisFeedback Y { get; set; }
        public AxisFeedback Z { get; set; }
    }

    public sealed class ForceFeedbackTelemetry
    {
        public FeedbackAxes Angular { get; set; }
        public FeedbackAxes Linear { get; set; }
        public float Gunfire { get; set; }
        public float StickShaker { get; set; }
    }

    public sealed class TurretTelemetry
    {
        public bool LightAmplification { get; set; }
    }

    // ───────────────────────── Juego (5.0) ─────────────────────────

    public sealed class GameInfo
    {
        public GameStateKind State { get; set; }
        public bool MenuOpen { get; set; }
        public string GameMode { get; set; }
        public GameDebugInfo Debug { get; set; }
    }

    public sealed class GameDebugInfo
    {
        public float Fps { get; set; }
        public float FrameTimeMs { get; set; }
        public float MainThreadMs { get; set; }
        public float RenderThreadMs { get; set; }
        public float? GpuMs { get; set; }
        public uint? VramUsedMb { get; set; }
        public uint? VramBudgetMb { get; set; }
        public float? PingMs { get; set; }
        public float? PacketLossPercent { get; set; }
        public uint? BitsPerSecondIn { get; set; }
        public uint? BitsPerSecondOut { get; set; }
        public float? ServerFps { get; set; }
        public uint? ServerHitches { get; set; }
        public DateTime? UniverseTimeUtc { get; set; }
        public string ShardId { get; set; }
        public string ShardName { get; set; }
    }

    // ───────────────────────── Trama ─────────────────────────

    /// <summary>
    /// Una respuesta del stream ya normalizada. Cada parte es null si esa respuesta no la incluía
    /// (el juego no tiene por qué enviar todas las partes en cada mensaje).
    /// </summary>
    public sealed class LiveTelemetryFrame
    {
        public DateTime ReceivedAtUtc { get; set; }
        public long Sequence { get; set; }
        public VehicleTelemetry Vehicle { get; set; }
        public WeaponsTelemetry Weapons { get; set; }
        public ActorTelemetry Actor { get; set; }
        public ForceFeedbackTelemetry ForceFeedback { get; set; }
        public TurretTelemetry Turret { get; set; }
        /// <summary>null si la respuesta no traía bloque de eventos.</summary>
        public IReadOnlyList<LiveGameEventKind> Events { get; set; }

        // 5.0
        /// <summary>Secuencia del servidor (FrameHeader). null con 4.10.3.</summary>
        public ulong? ServerSequence { get; set; }
        public DateTime? GameTimeUtc { get; set; }
        public GameInfo Game { get; set; }
    }
}
