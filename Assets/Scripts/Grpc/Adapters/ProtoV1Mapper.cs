using System;
using System.Collections.Generic;
using System.Linq;
using SCTelemetry.Telemetry.Live;
using Pb = Sc.Game.Telemetry.V1;

namespace SCTelemetry.Grpc.Adapters
{
    /// <summary>
    /// Traduce mensajes de sc.game.telemetry.v1 al modelo normalizado. El código generado procede del esquema
    /// 5.0 (PTU), superconjunto compatible del de 4.10.3: con 4.10.3 los campos nuevos simplemente no llegan.
    /// Es el único sitio que conoce los tipos generados. Si una versión del juego cambia el esquema
    /// de forma incompatible, se crea otro mapper (V2...) y se elige en <see cref="GrpcTelemetrySource"/>.
    /// Los campos nuevos compatibles (proto3) se ignoran hasta regenerar el código y mapearlos aquí.
    /// </summary>
    public static class ProtoV1Mapper
    {
        /// <summary>Decodifica una trama serializada (p. ej. reenviada por el PC a la tablet).</summary>
        public static LiveTelemetryFrame Decode(byte[] bytes, long sequence) =>
            Map(Pb.TelemetryStreamResponse.Parser.ParseFrom(bytes), sequence, DateTime.UtcNow);

        public static LiveTelemetryFrame Map(Pb.TelemetryStreamResponse r, long sequence, DateTime receivedAtUtc)
        {
            if (r == null) throw new ArgumentNullException(nameof(r));
            return new LiveTelemetryFrame
            {
                Sequence = sequence,
                ReceivedAtUtc = receivedAtUtc,
                Vehicle = r.Vehicle?.State != null ? Map(r.Vehicle.State) : null,
                Weapons = r.Weapons != null ? Map(r.Weapons) : null,
                Actor = r.Actor != null ? Map(r.Actor) : null,
                ForceFeedback = r.ForceFeedback != null ? Map(r.ForceFeedback) : null,
                Turret = r.Turret != null ? new TurretTelemetry { LightAmplification = r.Turret.LightAmplification } : null,
                Events = r.Events != null ? Map(r.Events) : null,
                ServerSequence = r.Header?.Sequence,
                GameTimeUtc = r.Header != null && r.Header.GameTimeUnixMs > 0 ? FromUnixMs(r.Header.GameTimeUnixMs) : (DateTime?)null,
                Game = r.Game != null ? Map(r.Game) : null,
            };
        }

        // ── Juego (5.0) ──

        public static GameInfo Map(Pb.GameFrame g)
        {
            var d = g.Debug;
            return new GameInfo
            {
                State = E<GameStateKind>((int)g.State),
                MenuOpen = g.MenuOpen,
                GameMode = g.GameMode,
                Debug = d == null ? null : new GameDebugInfo
                {
                    Fps = d.Fps,
                    FrameTimeMs = d.FrameTimeMs,
                    MainThreadMs = d.MainThreadMs,
                    RenderThreadMs = d.RenderThreadMs,
                    GpuMs = d.HasGpuMs ? d.GpuMs : (float?)null,
                    VramUsedMb = d.Vram?.UsedMb,
                    VramBudgetMb = d.Vram?.BudgetMb,
                    PingMs = d.Network?.PingMs,
                    PacketLossPercent = d.Network?.PacketLossPercent,
                    BitsPerSecondIn = d.Network?.BitsPerSecondIn,
                    BitsPerSecondOut = d.Network?.BitsPerSecondOut,
                    ServerFps = d.Server?.Fps,
                    ServerHitches = d.Server?.HitchCount,
                    UniverseTimeUtc = d.UniverseTimeUnixMs > 0 ? FromUnixMs(d.UniverseTimeUnixMs) : (DateTime?)null,
                    ShardId = d.HasShardId ? d.ShardId : null,
                    ShardName = d.HasShardName ? d.ShardName : null,
                },
            };
        }

        private static LocationName Loc(Pb.LocationName l) =>
            l == null ? null : new LocationName { Id = l.Id, DisplayName = l.DisplayName };

        private static DateTime FromUnixMs(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;

        // ── Nave ──

        public static VehicleTelemetry Map(Pb.VehicleState s) => new VehicleTelemetry
        {
            Name = s.Name,
            ClassName = s.ClassName,
            Manufacturer = s.Manufacturer,
            Kind = E<VehicleKind>((int)s.Type),
            LightsEnabled = s.LightsEnabled,
            Doors = s.Doors == null ? null : new DoorStatus
            {
                Open = E<DoorOpenState>((int)s.Doors.OpenState),
                Lock = E<DoorLockState>((int)s.Doors.LockState),
            },
            Annunciators = s.Annunciators == null ? null : Map(s.Annunciators),
            Flight = s.Flight == null ? null : Map(s.Flight),
            Power = s.Power == null ? null : Map(s.Power),
            Shields = s.Shields == null ? null : new VehicleShields { Level = s.Shields.Level, Faces = s.Shields.Faces.ToArray() },
            Health = s.HasHealth ? s.Health : (float?)null,
            MasterMode = s.MasterMode == null ? null : new MasterModeState
            {
                Mode = E<VehicleMasterMode>((int)s.MasterMode.Mode),
                Spooled = s.MasterMode.Spooled,
            },
            QuantumTravel = s.QuantumTravel == null ? null : new QuantumTravelInfo
            {
                State = E<QuantumTravelState>((int)s.QuantumTravel.State),
                SpoolRatio = s.QuantumTravel.SpoolRatio,
                CalibrationRatio = s.QuantumTravel.CalibrationRatio,
                Destination = Loc(s.QuantumTravel.Destination),
                EtaSeconds = s.QuantumTravel.HasEtaSeconds ? s.QuantumTravel.EtaSeconds : (float?)null,
                RemainingDistanceMeters = s.QuantumTravel.HasRemainingDistanceM ? s.QuantumTravel.RemainingDistanceM : (double?)null,
            },
        };

        private static AnnunciatorPanel Map(Pb.VehicleAnnunciator a) => new AnnunciatorPanel
        {
            Power = E<AnnunciatorState>((int)a.Pwr),
            Weapons = E<AnnunciatorState>((int)a.Wpn),
            Thrusters = E<AnnunciatorState>((int)a.Thr),
            Shields = E<AnnunciatorState>((int)a.Shld),
            Coolers = E<AnnunciatorState>((int)a.Cool),
            QuantumDrive = E<AnnunciatorState>((int)a.Qdrv),
            Radar = E<AnnunciatorState>((int)a.Radr),
            Proximity = E<AnnunciatorState>((int)a.Prox),
            Hit = E<AnnunciatorState>((int)a.Hit),
            Missile = E<AnnunciatorState>((int)a.Misl),
        };

        private static FlightTelemetry Map(Pb.VehicleFlight f) => new FlightTelemetry
        {
            State = f.State == null ? null : new FlightState
            {
                IsLanded = f.State.IsLanded,
                Gear = f.State.HasGear ? E<DeploymentState>((int)f.State.Gear) : (DeploymentState?)null,
                Vtol = f.State.HasVtol ? E<DeploymentState>((int)f.State.Vtol) : (DeploymentState?)null,
                Transformation = f.State.HasTransformation ? E<DeploymentState>((int)f.State.Transformation) : (DeploymentState?)null,
            },
            Settings = f.Settings == null ? null : Map(f.Settings),
            Instruments = f.Instruments == null ? null : Map(f.Instruments),
        };

        private static FlightSettings Map(Pb.VehicleFlightSettings s) => new FlightSettings
        {
            Coupled = A(s.IfcsCoupled),
            Esp = A(s.IfcsEsp),
            GravityCompensation = A(s.IfcsGravityCompensation),
            GSafe = A(s.IfcsGSafe),
            CruiseMode = A(s.IfcsCruiseMode),
            SpacebrakeEnablesBoost = s.IfcsSpacebreakEnablesBoost,
            SpeedLimiter = A(s.IfcsSpeedLimiter),
            ProximityAssist = A(s.IfcsProximityAssist),
            ProximityAssistLanding = A(s.IfcsProximityAssistLanding),
            Stability = A(s.IfcsStability),
            Core = A(s.IfcsCore),
            AdvancedHudScm = s.AdvancedHudEnabledScm,
            AdvancedHudNav = s.AdvancedHudEnabledNav,
            AdvancedHudLabels = s.AdvancedHudLabels,
            CoursePrediction = s.CoursePrediction,
            WindCompensation = A(s.IfcsWindCompensation),
            GSafeDisabledByBoost = s.IfcsGSafeDisabledByBoost,
            CommandBehaviour = A(s.IfcsCommandBehaviour),
            LightAmplification = s.FlightLightAmplification,
        };

        private static FlightInstruments Map(Pb.VehicleFlightInstruments i) => new FlightInstruments
        {
            Speed = i.Speed,
            HydrogenFuel = i.HydrogenFuel,
            QuantumFuel = i.HasQuantumFuel ? i.QuantumFuel : (float?)null,
            GMeter = i.GMeter == null ? (Gauge?)null : G(i.GMeter),
            Boost = i.Boost == null ? null : new ThrusterBoost
            {
                Engaged = i.Boost.Engaged,
                Output = i.Boost.Output,
                Reserves = i.Boost.Reserves,
                Critical = i.Boost.Critical,
            },
            Altitude = i.HasAltitude ? Valid(i.Altitude) : null,
            RadarAltitude = Valid(i.RadarAltitude),
            VerticalSpeed = i.VerticalSpeedIndicator,
            AtmosphericDensity = i.AtmosphericDensity,
            Heading = i.Heading,
        };

        private static PowerTelemetry Map(Pb.VehiclePowerState p) => new PowerTelemetry
        {
            Powerplants = p.Powerplants,
            Engines = p.Engines,
            Weapons = p.Weapons,
            Coolers = p.Coolers,
            LifeSupport = p.LifeSupport,
            GravityGenerators = p.GravityGenerators,
            Sensors = p.Sensors,
            ShieldGenerators = p.ShieldGenerators,
            ShieldEmitters = p.ShieldEmitters,
        };

        // ── Armas ──

        public static WeaponsTelemetry Map(Pb.WeaponsFrame w)
        {
            var weapons = new List<WeaponStatus>(w.Weapons.Count);
            foreach (var x in w.Weapons)
                weapons.Add(new WeaponStatus
                {
                    Name = x.Name,
                    IsPowered = x.IsPowered,
                    ReadyToFire = x.ReadyToFire,
                    ContainedInPreset = x.ContainedInPreset,
                });

            var cms = new List<CountermeasureStatus>(w.Countermeasures.Count);
            foreach (var c in w.Countermeasures)
                cms.Add(new CountermeasureStatus { Kind = E<CountermeasureKind>((int)c.Type), Amount = c.Amount });

            return new WeaponsTelemetry
            {
                Settings = w.Settings == null ? null : new WeaponsSettings
                {
                    FallbackConvergenceDistance = w.Settings.FallbackConvergenceDistance,
                    MagnifiedUi = w.Settings.MagnifiedUi,
                    PrecisionLines = w.Settings.PrecisionLines,
                    StaggeredFire = w.Settings.StaggeredFire,
                    UseLagPips = w.Settings.UseLagPips,
                    UseSinglePips = w.Settings.UseSinglePips,
                    UseFadingPips = w.Settings.UseFadingPips,
                    GimbalsLocked = w.Settings.GimbalsLocked,
                },
                PresetIndex = w.PresetIndex,
                PresetName = w.PresetName,
                Weapons = weapons,
                Countermeasures = cms,
            };
        }

        // ── Personaje ──

        public static ActorTelemetry Map(Pb.ActorFrame a) => new ActorTelemetry
        {
            Vitals = a.Vitals == null ? null : new ActorVitals
            {
                Health = G(a.Vitals.Health),
                Oxygen = G(a.Vitals.Oxygen),
                Hunger = G(a.Vitals.Hunger),
                Thirst = G(a.Vitals.Thirst),
                BodyTemperature = G(a.Vitals.BodyTemperature),
                HeartRate = a.Vitals.HeartRate,
                Gravity = a.Vitals.Gravity,
                Pressure = a.Vitals.Pressure,
                IntoxicationLevel = a.Vitals.IntoxicationLevel,
            },
            State = a.State == null ? null : new ActorStatus
            {
                Locomotion = E<LocomotionState>((int)a.State.Locomotion),
                CrewRole = E<CrewRole>((int)a.State.CrewRole),
                SeatName = a.State.SeatName,
                UecBalance = a.State.UecBalance,
                OperatorMode = a.State.HasOperatorMode ? E<OperatorMode>((int)a.State.OperatorMode) : (OperatorMode?)null,
                Location = a.State.Location == null ? null : new ActorLocation
                {
                    Hierarchy = a.State.Location.Hierarchy.Select(Loc).ToArray(),
                    Jurisdiction = Loc(a.State.Location.Jurisdiction),
                    ArmisticeZone = a.State.Location.ArmisticeZone,
                },
                TrackedContract = a.State.TrackedContract == null ? null : new TrackedContract
                {
                    Revision = a.State.TrackedContract.Revision,
                    Details = MapContract(a.State.TrackedContract.Details),
                },
                CrimeStat = a.State.CrimeStat,
                PlayerName = a.State.PlayerName,
            },
            Environment = a.Environment == null ? null : new ActorEnvironment
            {
                ExternalTemperature = a.Environment.ExternalTemperature,
                AmbientRadiationRate = a.Environment.AmbientRadiationRate,
                BreathableAtmosphere = a.Environment.BreathableAtmosphere,
            },
        };

        private static ContractDetails MapContract(Pb.ContractDetails d) => d == null ? null : new ContractDetails
        {
            ContractId = d.ContractId,
            Title = d.Title,
            GiverName = d.GiverName,
            CurrentObjective = d.CurrentObjective?.Text,
            ObjectivesCompleted = d.ObjectivesCompleted,
            ObjectivesTotal = d.ObjectivesTotal,
            EndsAtUtc = d.HasEndsAtUnixMs ? FromUnixMs(d.EndsAtUnixMs) : (DateTime?)null,
        };

        // ── Otros ──

        public static ForceFeedbackTelemetry Map(Pb.ForceFeedbackFrame f) => new ForceFeedbackTelemetry
        {
            Angular = Axes(f.Angular),
            Linear = Axes(f.Linear),
            Gunfire = f.Gunfire,
            StickShaker = f.StickShaker,
        };

        public static IReadOnlyList<LiveGameEventKind> Map(Pb.EventsFrame e)
        {
            var list = new List<LiveGameEventKind>(e.Events.Count);
            foreach (var ev in e.Events)
                list.Add(E<LiveGameEventKind>((int)ev.Type));
            return list;
        }

        // ── Utilidades ──

        private static FeedbackAxes Axes(Pb.FeedbackAxes a) => a == null ? null : new FeedbackAxes
        {
            X = Axis(a.X),
            Y = Axis(a.Y),
            Z = Axis(a.Z),
        };

        private static AxisFeedback Axis(Pb.AxisFeedback a) =>
            a == null ? default : new AxisFeedback(a.Resistance, a.Damping);

        /// <summary>
        /// El juego usa FLT_MAX (3,4·10³⁸) como "no aplica" (visto en vivo en la altitud dentro de un hangar).
        /// Esos valores, infinitos y NaN se convierten en null.
        /// </summary>
        private static float? Valid(float v) =>
            float.IsNaN(v) || float.IsInfinity(v) || Math.Abs(v) >= 1e30f ? (float?)null : v;

        private static Availability A(Pb.Availability a) =>
            a == null ? default : new Availability(a.Enabled, a.Active);

        private static Gauge G(Pb.Gauge g) => g == null ? default : new Gauge(g.Current, g.Max);

        /// <summary>
        /// Enum por valor numérico. Los enums del modelo siguen el orden del proto (0 = Unknown/UNSPECIFIED).
        /// Un valor que no exista (añadido en una versión futura) se convierte en Unknown.
        /// </summary>
        private static T E<T>(int value) where T : struct, Enum =>
            Enum.IsDefined(typeof(T), value) ? (T)Enum.ToObject(typeof(T), value) : default;
    }
}
