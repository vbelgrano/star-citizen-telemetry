using System;
using System.Collections.Generic;

namespace SCTelemetry.Telemetry
{
    /// <summary>Base de todos los eventos derivados de Game.log.</summary>
    public abstract class TelemetryEvent
    {
        /// <summary>Momento del evento según el log (UTC).</summary>
        public DateTime Timestamp { get; private set; }
        /// <summary>Línea original (o líneas unidas con '\n').</summary>
        public string RawLine { get; private set; }
        /// <summary>True si el evento se leyó al "ponerse al día" con un log ya existente (no es en directo).</summary>
        public bool IsCatchUp { get; internal set; }

        internal void Stamp(in LogLine line) => Stamp(line.Timestamp, line.Raw);

        internal void Stamp(DateTime timestamp, string raw)
        {
            Timestamp = timestamp;
            RawLine = raw;
        }

        public override string ToString() => $"{Timestamp:HH:mm:ss} {GetType().Name}";
    }

    // ───────────────────────── Sesión / red ─────────────────────────

    /// <summary>Arranque del cliente ("Log started on ..."). Primer evento de cada Game.log.</summary>
    public sealed class SessionStartedEvent : TelemetryEvent { }

    /// <summary>El log se ha reiniciado (juego relanzado). Lo emite la fuente, no una regla.</summary>
    public sealed class LogResetEvent : TelemetryEvent
    {
        public string Path { get; }
        public LogResetEvent(string path) { Path = path; }
    }

    /// <summary>Canal de red establecido (menú, universo persistente, Arena Commander...).</summary>
    public sealed class ServerConnectedEvent : TelemetryEvent
    {
        public string Map { get; set; }
        public string GameRules { get; set; }   // "SC_Frontend" (menú), "SC_Default" (PU), "EA_*" (Arena Commander)...
        public string HostType { get; set; }
        public string Nickname { get; set; }
        public long PlayerGeid { get; set; }
        public string Session { get; set; }
        public override string ToString() => base.ToString() + $" {GameRules} as {Nickname}";
    }

    public sealed class ServerDisconnectedEvent : TelemetryEvent
    {
        public int Cause { get; set; }
        public string Reason { get; set; }
        public string GameRules { get; set; }
        public bool IsRemote { get; set; }
        public double UptimeSeconds { get; set; }
        public override string ToString() => base.ToString() + $" {GameRules} ({Reason})";
    }

    /// <summary>Entrada a un shard del universo persistente.</summary>
    public sealed class JoinPuEvent : TelemetryEvent
    {
        public string ShardId { get; set; }
        public int Port { get; set; }
    }

    /// <summary>Shard asignado, p. ej. "pub_euw1b_13165946_330" (región euw1b, servidor 330).</summary>
    public sealed class ShardAssignedEvent : TelemetryEvent
    {
        public string ShardName { get; set; }
        public override string ToString() => base.ToString() + $" {ShardName}";
    }

    /// <summary>El jugador local ha aparecido en el mundo.</summary>
    public sealed class PlayerSpawnedEvent : TelemetryEvent { }

    // ───────────────────────── Naves y viaje cuántico ─────────────────────────

    /// <summary>El jugador local suelta los controles de una nave (se levanta del asiento de piloto).</summary>
    public sealed class VehicleControlReleasedEvent : TelemetryEvent
    {
        public VehicleRef Vehicle { get; set; }
        public override string ToString() => base.ToString() + $" {Vehicle}";
    }

    /// <summary>El jugador selecciona un destino cuántico.</summary>
    public sealed class QuantumTargetSelectedEvent : TelemetryEvent
    {
        public VehicleRef Vehicle { get; set; }
        public string Destination { get; set; }
        public override string ToString() => base.ToString() + $" {Vehicle} -> {Destination}";
    }

    /// <summary>Ruta cuántica calculada (origen proyectado y destino).</summary>
    public sealed class QuantumRouteCalculatedEvent : TelemetryEvent
    {
        public VehicleRef Vehicle { get; set; }
        public string StartLocation { get; set; }
        public string Destination { get; set; }
        public override string ToString() => base.ToString() + $" {StartLocation} -> {Destination}";
    }

    /// <summary>Ruta cuántica lista, con el combustible cuántico estimado para llegar.</summary>
    public sealed class QuantumRouteReadyEvent : TelemetryEvent
    {
        public VehicleRef Vehicle { get; set; }
        public string Destination { get; set; }
        public double FuelEstimate { get; set; }
        public override string ToString() => base.ToString() + $" -> {Destination} (fuel {FuelEstimate:0.##})";
    }

    /// <summary>Llegada al destino final del viaje cuántico.</summary>
    public sealed class QuantumArrivedEvent : TelemetryEvent
    {
        public VehicleRef Vehicle { get; set; }
        public override string ToString() => base.ToString() + $" {Vehicle}";
    }

    /// <summary>Nave destruida (cualquier nave en el área de streaming, no solo la propia).</summary>
    public sealed class VehicleDestroyedEvent : TelemetryEvent
    {
        public VehicleRef Vehicle { get; set; }
        public long OwnerId { get; set; }
        public long DriverId { get; set; }
        public string Reason { get; set; }       // Collision, SelfDestruct, Combat, ...
        /// <summary>Nivel de daño previo/nuevo: 0 = intacta, 1 = inutilizada (soft death), 2 = destruida.</summary>
        public int LevelFrom { get; set; }
        public int LevelTo { get; set; }
        public string KillerName { get; set; }
        public long KillerId { get; set; }
        public override string ToString() => base.ToString() + $" {Vehicle} {Reason} {LevelFrom}->{LevelTo} by {KillerName}";
    }

    // ───────────────────────── Personaje ─────────────────────────

    /// <summary>Muerte de un actor (jugador o NPC).</summary>
    public sealed class ActorDeathEvent : TelemetryEvent
    {
        public string Victim { get; set; }
        public long VictimId { get; set; }
        public string Zone { get; set; }
        public string Killer { get; set; }
        public long KillerId { get; set; }
        public string Weapon { get; set; }
        public string DamageType { get; set; }
        public override string ToString() => base.ToString() + $" {Victim} killed by {Killer} ({DamageType})";
    }

    /// <summary>Ubicación del jugador, deducida al consultar el inventario local (p. ej. "Stanton1_Lorville").</summary>
    public sealed class LocationReportedEvent : TelemetryEvent
    {
        public string Player { get; set; }
        public string Location { get; set; }
        public override string ToString() => base.ToString() + $" {Location}";
    }

    // ───────────────────────── HUD / misiones ─────────────────────────

    /// <summary>
    /// Fin de una misión para el jugador (&lt;EndMission&gt;). Es la única pista de un abandono: el juego no muestra aviso.
    /// CompletionType visto en 4.10: Complete, Fail, Abandon (Reason "Player left") y Deactivate (retirada).
    /// </summary>
    public sealed class MissionEndedEvent : TelemetryEvent
    {
        public Guid MissionId { get; set; }
        public long PlayerId { get; set; }
        public string CompletionType { get; set; }
        public string Reason { get; set; }
        public override string ToString() => base.ToString() + $" {MissionId} {CompletionType} ({Reason})";
    }

    /// <summary>
    /// &lt;CPartyMarkerComponent RWES/UFES&gt;: aparece o desaparece el marcador de un miembro de la party (cerca de ti).
    /// Solo trae el id del jugador (GEID), no el nombre.
    /// </summary>
    public sealed class PartyMarkerEvent : TelemetryEvent
    {
        public long PlayerId { get; set; }
        public bool StreamedIn { get; set; }
        public override string ToString() => base.ToString() + $" {PlayerId} {(StreamedIn ? "in" : "out")}";
    }

    /// <summary>Aviso del HUD. El texto está en el idioma del juego.</summary>
    public sealed class HudNotificationEvent : TelemetryEvent
    {
        public string Text { get; set; }
        /// <summary>Parte antes de los primeros ':' (p. ej. "Contrato aceptado").</summary>
        public string Title { get; set; }
        /// <summary>Resto del texto, sin los ':' finales.</summary>
        public string Body { get; set; }
        public int NotificationId { get; set; }
        /// <summary>Id de misión, o null si el aviso no está ligado a una misión.</summary>
        public Guid? MissionId { get; set; }
        public bool IsMissionRelated => MissionId.HasValue;
        public override string ToString() => base.ToString() + $" \"{Title}\" {Body}";
    }

    // ───────────────────────── Economía ─────────────────────────

    /// <summary>Petición de compra de un objeto en tienda (armadura, armas, vehículos de tierra, comida...).</summary>
    public sealed class ShopPurchaseRequestedEvent : TelemetryEvent
    {
        public string ShopName { get; set; }
        public long ShopId { get; set; }
        public string ItemName { get; set; }
        public double Price { get; set; }
        public int Quantity { get; set; }
        public string Currency { get; set; }
        public override string ToString() => base.ToString() + $" {ItemName} x{Quantity} @ {Price} in {ShopName}";
    }

    public enum TradeDirection { Buy, Sell }

    /// <summary>Petición de compra/venta de mercancía en terminal de comercio.</summary>
    public sealed class CommodityTradeRequestedEvent : TelemetryEvent
    {
        public TradeDirection Direction { get; set; }
        public string ShopName { get; set; }
        public long ShopId { get; set; }
        public string ResourceGuid { get; set; }
        /// <summary>Importe total de la operación (aUEC).</summary>
        public double TotalPrice { get; set; }
        public double Quantity { get; set; }
        /// <summary>Unidad de Quantity: "cSCU" en compras; "box" en ventas (cajas de BoxSize SCU).</summary>
        public string QuantityUnit { get; set; }
        public double BoxSize { get; set; }
        public override string ToString() => base.ToString() + $" {Direction} {Quantity} {QuantityUnit} for {TotalPrice} in {ShopName}";
    }

    /// <summary>Respuesta del servidor a una operación de tienda.</summary>
    public sealed class ShopTransactionResultEvent : TelemetryEvent
    {
        public string ShopName { get; set; }
        public string Result { get; set; }
        public string TransactionType { get; set; }
        public bool Success => string.Equals(Result, "Success", StringComparison.OrdinalIgnoreCase);
        public override string ToString() => base.ToString() + $" {TransactionType} {Result} {ShopName}";
    }

    // ───────────────────────── Genérico ─────────────────────────

    /// <summary>Evento producido por una regla configurable (regex con grupos con nombre).</summary>
    // ───────────────────────── Señales sueltas del log ─────────────────────────

    /// <summary>
    /// <c>&lt;[ActorState] Dead&gt;</c>: el personaje muere al destruirse la nave en la que iba ("expulsado de la zona de una
    /// nave destruida"). Solo sale en el log del propio jugador.
    /// </summary>
    public sealed class ActorDiedInVehicleEvent : TelemetryEvent
    {
        public string Actor { get; set; }
        /// <summary>Zona (nave) de la que sale expulsado, p. ej. "KRIG_P52_Merlin_200000000395".</summary>
        public string Zone { get; set; }
    }

    /// <summary>La ruta cuántica pasa por una obstrucción y se rodea ("Found obsruction while routing from A to B").</summary>
    public sealed class RouteObstructedEvent : TelemetryEvent
    {
        public VehicleRef Vehicle { get; set; }
        public string From { get; set; }
        public string To { get; set; }
        public string Obstacle { get; set; }
    }

    /// <summary>Cola de entrada al juego: posición y espera estimada.</summary>
    public sealed class LoginQueueEvent : TelemetryEvent
    {
        public string Queue { get; set; }
        public int Position { get; set; }
        public int EtaSeconds { get; set; }
    }

    /// <summary>Cirugía en una cama médica, con las partes del cuerpo tratadas.</summary>
    public sealed class MedBedSurgeryEvent : TelemetryEvent
    {
        public bool Success { get; set; }
        public bool Head { get; set; }
        public bool Torso { get; set; }
        public bool LeftArm { get; set; }
        public bool RightArm { get; set; }
        public bool LeftLeg { get; set; }
        public bool RightLeg { get; set; }
        public bool Any => Head || Torso || LeftArm || RightArm || LeftLeg || RightLeg;
    }

    /// <summary>Naves del jugador según el servidor ("Retrieved N entitlements out of M vehicles").</summary>
    public sealed class VehicleListEvent : TelemetryEvent
    {
        public int Entitlements { get; set; }
        public int Vehicles { get; set; }
    }

    public sealed class GenericLogEvent : TelemetryEvent
    {
        public string RuleId { get; }
        public IReadOnlyDictionary<string, string> Fields { get; }

        public GenericLogEvent(string ruleId, IReadOnlyDictionary<string, string> fields)
        {
            RuleId = ruleId;
            Fields = fields;
        }

        public override string ToString() => base.ToString() + $" [{RuleId}] {string.Join(", ", Fields)}";
    }
}
