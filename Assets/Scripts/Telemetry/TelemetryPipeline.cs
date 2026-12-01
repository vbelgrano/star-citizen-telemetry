using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using SCTelemetry.Telemetry.Parsing;
using SCTelemetry.Telemetry.Sources;

namespace SCTelemetry.Telemetry
{
    /// <summary>
    /// Une fuente de líneas + parser y deja los eventos en una cola thread-safe.
    /// El consumidor (hilo principal de Unity) llama a <see cref="Drain"/> para publicarlos en un <see cref="EventBus"/>.
    /// </summary>
    public sealed class TelemetryPipeline : IDisposable
    {
        private readonly ConcurrentQueue<TelemetryEvent> _queue = new ConcurrentQueue<TelemetryEvent>();
        private readonly List<TelemetryEvent> _scratch = new List<TelemetryEvent>(4);
        private int _resetCount;
        private volatile bool _catchingUp;
        private long _linesRead;

        public ILogLineSource Source { get; }
        public TelemetryParser Parser { get; }

        /// <summary>True mientras se lee el contenido que ya existía al arrancar.</summary>
        public bool IsCatchingUp => _catchingUp;
        public long LinesRead => Interlocked.Read(ref _linesRead);
        public int PendingEvents => _queue.Count;

        /// <summary>Errores de la fuente o de las reglas (se disparan en el hilo de fondo).</summary>
        public event Action<Exception> Error;

        /// <summary>La fuente ha alcanzado el final de los datos disponibles (hilo de fondo).</summary>
        public event Action CaughtUp;

        public TelemetryPipeline(ILogLineSource source, TelemetryParser parser = null)
        {
            Source = source ?? throw new ArgumentNullException(nameof(source));
            Parser = parser ?? TelemetryParser.CreateDefault();

            Source.LineRead += OnLine;
            Source.SourceReset += OnReset;
            Source.Idle += OnIdle;
            Source.Error += OnError;
            Parser.RuleFailed += (rule, raw, ex) =>
                Error?.Invoke(new InvalidOperationException($"La regla '{rule.Id}' falló con: {raw}", ex));
        }

        /// <summary>
        /// Si es true (por defecto), los eventos del contenido que ya existía al arrancar se marcan IsCatchUp.
        /// Ponlo a false para reproducciones, donde todo debe tratarse como "en directo".
        /// </summary>
        public bool CatchUpInitialContent { get; set; } = true;

        public void Start()
        {
            _resetCount = 0;
            _catchingUp = CatchUpInitialContent;
            Source.Start();
        }

        public void Stop() => Source.Stop();

        public bool TryDequeue(out TelemetryEvent evt) => _queue.TryDequeue(out evt);

        /// <summary>Publica en <paramref name="bus"/> hasta <paramref name="max"/> eventos. Devuelve cuántos.</summary>
        public int Drain(EventBus bus, int max = int.MaxValue)
        {
            int n = 0;
            while (n < max && _queue.TryDequeue(out var evt))
            {
                bus.Publish(evt);
                n++;
            }
            return n;
        }

        private void OnLine(string raw)
        {
            Interlocked.Increment(ref _linesRead);
            _scratch.Clear();
            Parser.ParseLine(raw, _scratch);
            Enqueue();
        }

        private void OnReset(string path)
        {
            _scratch.Clear();
            Parser.Flush(_scratch);
            Enqueue();
            Parser.Reset();

            // El primer fichero al arrancar se lee "poniéndose al día"; los siguientes (juego relanzado) son en directo.
            if (_resetCount++ > 0)
                _catchingUp = false;

            var evt = new LogResetEvent(path);
            evt.Stamp(DateTime.UtcNow, null);
            evt.IsCatchUp = _catchingUp;
            _queue.Enqueue(evt);
        }

        private void OnIdle()
        {
            // Sin datos nuevos: cerrar cualquier entrada multilínea pendiente.
            _scratch.Clear();
            Parser.Flush(_scratch);
            Enqueue();

            if (_catchingUp)
            {
                _catchingUp = false;
                CaughtUp?.Invoke();
            }
        }

        private void OnError(Exception ex) => Error?.Invoke(ex);

        private void Enqueue()
        {
            foreach (var e in _scratch)
            {
                e.IsCatchUp = _catchingUp;
                _queue.Enqueue(e);
            }
            _scratch.Clear();
        }

        public void Dispose()
        {
            Source.LineRead -= OnLine;
            Source.SourceReset -= OnReset;
            Source.Idle -= OnIdle;
            Source.Error -= OnError;
            Source.Dispose();
        }
    }
}
