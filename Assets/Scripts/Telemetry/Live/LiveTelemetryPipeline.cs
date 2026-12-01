using System;
using System.Collections.Concurrent;
using System.Threading;

namespace SCTelemetry.Telemetry.Live
{
    /// <summary>Evento discreto recibido por la API gRPC (spawn, muerte, sentarse...).</summary>
    public sealed class LiveGameEvent : TelemetryEvent
    {
        public LiveGameEventKind Kind { get; }
        public LiveGameEvent(LiveGameEventKind kind) { Kind = kind; }
        public override string ToString() => base.ToString() + $" {Kind}";
    }

    /// <summary>Cambio de estado de la conexión con la API gRPC.</summary>
    public sealed class LiveConnectionChangedEvent : TelemetryEvent
    {
        public LiveConnectionState State { get; }
        public string Detail { get; }
        public LiveConnectionChangedEvent(LiveConnectionState state, string detail) { State = state; Detail = detail; }
        public override string ToString() => base.ToString() + $" {State} {Detail}";
    }

    /// <summary>
    /// Conecta una <see cref="ILiveTelemetrySource"/> con Unity:
    /// - Combina las tramas en un <see cref="LiveTelemetrySnapshot"/> que se lee sin bloqueos (último valor gana).
    /// - Encola eventos discretos y cambios de conexión para publicarlos en el <see cref="EventBus"/> desde el hilo principal.
    /// </summary>
    public sealed class LiveTelemetryPipeline : IDisposable
    {
        private readonly ConcurrentQueue<TelemetryEvent> _events = new ConcurrentQueue<TelemetryEvent>();
        private LiveTelemetrySnapshot _snapshot = LiveTelemetrySnapshot.Empty;

        public ILiveTelemetrySource Source { get; }

        /// <summary>Último estado combinado. Seguro de leer desde cualquier hilo.</summary>
        public LiveTelemetrySnapshot Snapshot => Volatile.Read(ref _snapshot);

        public LiveConnectionState State => Source.State;

        public LiveTelemetryPipeline(ILiveTelemetrySource source)
        {
            Source = source ?? throw new ArgumentNullException(nameof(source));
            Source.FrameReceived += OnFrame;
            Source.StateChanged += OnState;
        }

        public void Start()
        {
            Volatile.Write(ref _snapshot, LiveTelemetrySnapshot.Empty);
            Source.Start();
        }

        public void Stop() => Source.Stop();

        /// <summary>Publica en el bus los eventos pendientes. Devuelve cuántos.</summary>
        public int Drain(EventBus bus, int max = int.MaxValue)
        {
            int n = 0;
            while (n < max && _events.TryDequeue(out var e))
            {
                bus.Publish(e);
                n++;
            }
            return n;
        }

        private void OnFrame(LiveTelemetryFrame frame)
        {
            // Solo el hilo de la fuente escribe; los lectores ven siempre un snapshot completo.
            Volatile.Write(ref _snapshot, _snapshot.With(frame));

            if (frame.Events == null) return;
            foreach (var kind in frame.Events)
            {
                var e = new LiveGameEvent(kind);
                e.Stamp(frame.ReceivedAtUtc, null);
                _events.Enqueue(e);
            }
        }

        private void OnState(LiveConnectionState state, string detail)
        {
            var e = new LiveConnectionChangedEvent(state, detail);
            e.Stamp(DateTime.UtcNow, null);
            _events.Enqueue(e);
        }

        public void Dispose()
        {
            Source.FrameReceived -= OnFrame;
            Source.StateChanged -= OnState;
            Source.Dispose();
        }
    }
}
