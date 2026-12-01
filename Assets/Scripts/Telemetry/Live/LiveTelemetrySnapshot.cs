using System;

namespace SCTelemetry.Telemetry.Live
{
    /// <summary>
    /// Último valor conocido de cada parte de la telemetría en directo, con el momento en que llegó.
    /// Inmutable: el pipeline crea uno nuevo por trama y lo publica de forma atómica.
    /// </summary>
    public sealed class LiveTelemetrySnapshot
    {
        public static readonly LiveTelemetrySnapshot Empty = new LiveTelemetrySnapshot();

        public long Sequence { get; private set; }
        public DateTime LastFrameUtc { get; private set; }

        public VehicleTelemetry Vehicle { get; private set; }
        public DateTime VehicleUtc { get; private set; }
        public WeaponsTelemetry Weapons { get; private set; }
        public DateTime WeaponsUtc { get; private set; }
        public ActorTelemetry Actor { get; private set; }
        public DateTime ActorUtc { get; private set; }
        public ForceFeedbackTelemetry ForceFeedback { get; private set; }
        public DateTime ForceFeedbackUtc { get; private set; }
        public TurretTelemetry Turret { get; private set; }
        public DateTime TurretUtc { get; private set; }
        /// <summary>Estado del juego y depuración (5.0).</summary>
        public GameInfo Game { get; private set; }
        public DateTime GameUtc { get; private set; }

        /// <summary>Tramas recibidas desde que arrancó la fuente.</summary>
        public long FrameCount { get; private set; }

        /// <summary>Combina este snapshot con una trama nueva (las partes ausentes conservan su último valor).</summary>
        public LiveTelemetrySnapshot With(LiveTelemetryFrame f)
        {
            var s = (LiveTelemetrySnapshot)MemberwiseClone();
            s.Sequence = f.Sequence;
            s.LastFrameUtc = f.ReceivedAtUtc;
            s.FrameCount = FrameCount + 1;
            if (f.Vehicle != null) { s.Vehicle = f.Vehicle; s.VehicleUtc = f.ReceivedAtUtc; }
            if (f.Weapons != null) { s.Weapons = f.Weapons; s.WeaponsUtc = f.ReceivedAtUtc; }
            if (f.Actor != null) { s.Actor = f.Actor; s.ActorUtc = f.ReceivedAtUtc; }
            if (f.ForceFeedback != null) { s.ForceFeedback = f.ForceFeedback; s.ForceFeedbackUtc = f.ReceivedAtUtc; }
            if (f.Turret != null) { s.Turret = f.Turret; s.TurretUtc = f.ReceivedAtUtc; }
            if (f.Game != null) { s.Game = f.Game; s.GameUtc = f.ReceivedAtUtc; }
            return s;
        }

        /// <summary>True si la parte no se ha actualizado en <paramref name="maxAge"/> (o nunca).</summary>
        public static bool IsStale(DateTime partUtc, TimeSpan maxAge, DateTime nowUtc) =>
            partUtc == default || nowUtc - partUtc > maxAge;
    }
}
