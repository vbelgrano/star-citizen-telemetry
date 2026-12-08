using System;

namespace SCTelemetry.Telemetry.State
{
    public enum GameMode { Unknown, Menu, PersistentUniverse, ArenaCommander, Other }

    public enum QuantumPhase { Idle, TargetSelected, RouteReady, Arrived }

    public enum TimelineCategory { System, Network, Vehicle, Quantum, Location, Zone, Mission, Economy, Combat, Notification }

    public enum MissionStatus { Active, Completed, Failed, Abandoned }

    /// <summary>Entrada del registro de actividad (texto ya en español, listo para mostrar).</summary>
    public sealed class TimelineEntry
    {
        public DateTime TimeUtc { get; }
        public TimelineCategory Category { get; }
        public string Text { get; }
        public string Detail { get; }
        /// <summary>Viene del histórico del log, no de ahora mismo.</summary>
        public bool IsHistorical { get; }
        /// <summary>Merece destacarse (muerte propia, contrato completado, nave propia destruida...).</summary>
        public bool Important { get; }

        public TimelineEntry(DateTime timeUtc, TimelineCategory category, string text, string detail, bool historical, bool important)
        {
            TimeUtc = timeUtc;
            Category = category;
            Text = text;
            Detail = detail;
            IsHistorical = historical;
            Important = important;
        }

        public override string ToString() => $"{TimeUtc:HH:mm:ss} [{Category}] {Text}";
    }

    public sealed class MissionInfo
    {
        public string Key { get; internal set; }
        public Guid? MissionId { get; internal set; }
        public string Name { get; internal set; }
        public MissionStatus Status { get; internal set; }
        public DateTime AcceptedUtc { get; internal set; }
        public DateTime UpdatedUtc { get; internal set; }
        public string CurrentObjective { get; internal set; }
        public int ObjectivesCompleted { get; internal set; }
    }

    public sealed class Transaction
    {
        public DateTime TimeUtc { get; internal set; }
        public string Description { get; internal set; }
        public string Shop { get; internal set; }
        /// <summary>Negativo = gasto, positivo = ingreso (aUEC).</summary>
        public double Amount { get; internal set; }
        public bool Failed { get; internal set; }
        internal bool IsShopItem;
        /// <summary>Compra de un vehículo o de equipo de nave (ver <see cref="PurchaseKind"/>).</summary>
        public bool IsInvestment { get; internal set; }
        /// <summary>SCU de mercancía: + compra, − venta, 0 si no es comercio.</summary>
        internal double Scu;
    }

    /// <summary>Lesión del personaje (avisos del HUD). Se borran cuando la cama médica opera esa parte o al reaparecer.</summary>
    public sealed class InjuryInfo
    {
        public string BodyPart { get; internal set; }
        /// <summary>"leve", "moderada", "grave" o "parálisis".</summary>
        public string Severity { get; internal set; }
        public int Tier { get; internal set; }
        public bool IsParalysis { get; internal set; }
        public DateTime TimeUtc { get; internal set; }
    }

    public sealed class GroupMember
    {
        public string Name { get; internal set; }
        public DateTime LastSeenUtc { get; internal set; }
        /// <summary>Último motivo por el que se vio: "se unió", "calibra salto"...</summary>
        public string LastActivity { get; internal set; }
    }

    /// <summary>
    /// Compañero de party visto por su marcador (el log solo da su id de jugador). El nombre se aprende cuando llega
    /// "X se ha unido a grupo" junto con su marcador, o lo pone el usuario; se recuerda por id.
    /// </summary>
    public sealed class PartyPeer
    {
        public long PlayerId { get; internal set; }
        public string Name { get; internal set; }
        public bool Nearby { get; internal set; }
        public DateTime FirstSeenUtc { get; internal set; }
        public DateTime LastSeenUtc { get; internal set; }
        /// <summary>Id corto para mostrar (últimas 6 cifras).</summary>
        public string ShortId => (PlayerId % 1_000_000).ToString("000000");
    }

    public sealed class RefineryOrder
    {
        public string Location { get; internal set; }
        public DateTime TimeUtc { get; internal set; }
    }

    public sealed class DestructionInfo
    {
        public DateTime TimeUtc { get; internal set; }
        public VehicleRef Vehicle { get; internal set; }
        public string Reason { get; internal set; }
        public string Killer { get; internal set; }
        public bool InvolvesLocalPlayer { get; internal set; }
        public bool FullyDestroyed { get; internal set; }
    }
}
