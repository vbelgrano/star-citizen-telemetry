using System;

namespace SCTelemetry.Telemetry.Live
{
    public enum LiveConnectionState
    {
        /// <summary>Fuente parada.</summary>
        Stopped,
        /// <summary>No hay nada escuchando en el puerto: juego cerrado o API desactivada.</summary>
        WaitingForGame,
        /// <summary>El puerto responde; abriendo el stream gRPC.</summary>
        Connecting,
        /// <summary>Recibiendo tramas.</summary>
        Streaming,
        /// <summary>El stream se cortó o falló; se reintentará tras una espera.</summary>
        Reconnecting,
    }

    /// <summary>
    /// Fuente de telemetría en directo (API gRPC del juego, simulador...).
    /// Los eventos se disparan desde un hilo de fondo.
    /// </summary>
    public interface ILiveTelemetrySource : IDisposable
    {
        event Action<LiveTelemetryFrame> FrameReceived;

        /// <summary>Cambio de estado de conexión, con un detalle legible (motivo del error, dirección...).</summary>
        event Action<LiveConnectionState, string> StateChanged;

        LiveConnectionState State { get; }
        string Description { get; }

        void Start();
        void Stop();
    }
}
