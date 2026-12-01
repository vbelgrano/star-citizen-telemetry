using System;

namespace SCTelemetry.Telemetry.Sources
{
    /// <summary>
    /// Fuente de líneas de log (fichero en directo, reproducción, tests...).
    /// Los eventos se disparan desde un hilo de fondo, siempre el mismo para una fuente dada.
    /// </summary>
    public interface ILogLineSource : IDisposable
    {
        /// <summary>Una línea completa (sin '\r' ni '\n').</summary>
        event Action<string> LineRead;

        /// <summary>Se empieza a leer un fichero nuevo (arranque, juego relanzado, siguiente fichero de una reproducción).</summary>
        event Action<string> SourceReset;

        /// <summary>No hay más datos por ahora (la fuente está al día).</summary>
        event Action Idle;

        event Action<Exception> Error;

        bool IsRunning { get; }

        /// <summary>Descripción corta para la UI (ruta, modo...).</summary>
        string Description { get; }

        void Start();
        void Stop();
    }
}
