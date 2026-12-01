using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SCTelemetry.Telemetry.Live
{
    public enum GameActionStatus
    {
        Unknown,
        // Valores del juego (TriggerGameActionStatus, 5.0)
        Ok, UnknownAction, MapInactive, RateLimited, Failed, HoldNotAllowed, Filtered,
        // Propios del cliente
        /// <summary>El juego no implementa acciones (4.10.x) o están desactivadas.</summary>
        NotSupported,
        /// <summary>No se pudo contactar con el juego.</summary>
        Unavailable,
    }

    public sealed class GameActionResult
    {
        public GameActionStatus Status { get; }
        public string Message { get; }
        public bool Success => Status == GameActionStatus.Ok;

        public GameActionResult(GameActionStatus status, string message)
        {
            Status = status;
            Message = message;
        }

        public override string ToString() => string.IsNullOrEmpty(Message) ? Status.ToString() : $"{Status}: {Message}";
    }

    public sealed class TriggerableAction
    {
        public string Name { get; set; }
        public string Category { get; set; }
        /// <summary>Admite mantener pulsado (hold_ms).</summary>
        public bool Holdable { get; set; }
        public override string ToString() => $"{Category}/{Name}" + (Holdable ? " (hold)" : "");
    }

    /// <summary>
    /// Canal de escritura hacia el juego (acciones). En 5.0: GameTelemetryService.TriggerGameAction /
    /// ListTriggerableActions. La UI usa esta interfaz y no sabe nada de gRPC.
    /// </summary>
    public interface IGameActionSink
    {
        /// <summary>null = aún no se sabe; false = el juego no soporta acciones (p. ej. 4.10.x).</summary>
        bool? Supported { get; }

        Task<IReadOnlyList<TriggerableAction>> ListActionsAsync(CancellationToken ct = default);

        /// <param name="actionName">Nombre tal como lo devuelve <see cref="ListActionsAsync"/>.</param>
        /// <param name="holdMs">Mantener pulsado N ms (solo acciones "holdable").</param>
        Task<GameActionResult> TriggerAsync(string actionName, uint? holdMs = null, CancellationToken ct = default);
    }
}
