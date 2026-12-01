using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.Sources;

namespace SCTelemetry.Simulation
{
    /// <summary>
    /// Reproduce logs grabados respetando (acelerados) los tiempos reales entre líneas.
    /// Permite desarrollar la UI sin tener el juego abierto, usando los ficheros de logbackups.
    /// </summary>
    public sealed class LogReplaySource : ILogLineSource
    {
        public event Action<string> LineRead;
        public event Action<string> SourceReset;
        public event Action Idle;
        public event Action<Exception> Error;

        public IReadOnlyList<string> Files { get; }

        /// <summary>Multiplicador de velocidad (10 = diez veces más rápido). 0 o negativo = sin esperas.</summary>
        public double Speed { get; set; } = 10;

        /// <summary>Pausa máxima entre dos líneas, en segundos de log (evita esperar minutos en tramos sin actividad).</summary>
        public double MaxGapSeconds { get; set; } = 5;

        /// <summary>Volver a empezar al terminar.</summary>
        public bool Loop { get; set; }

        public bool Paused
        {
            get => !_resume.WaitOne(0);
            set { if (value) _resume.Reset(); else _resume.Set(); }
        }

        /// <summary>Timestamp (UTC) de la última línea emitida.</summary>
        public DateTime CurrentLogTime { get; private set; }
        public string CurrentFile { get; private set; }
        public bool IsRunning => _thread != null && _thread.IsAlive;
        public string Description => $"Replay x{Speed}: " + (CurrentFile != null ? Path.GetFileName(CurrentFile) : $"{Files.Count} fichero(s)");

        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private readonly ManualResetEvent _resume = new ManualResetEvent(true);
        private Thread _thread;

        public LogReplaySource(params string[] files) : this((IEnumerable<string>)files) { }

        public LogReplaySource(IEnumerable<string> files)
        {
            Files = (files ?? throw new ArgumentNullException(nameof(files))).ToArray();
            if (Files.Count == 0) throw new ArgumentException("No hay ficheros que reproducir.", nameof(files));
        }

        public void Start()
        {
            if (IsRunning) return;
            _stop.Reset();
            _thread = new Thread(Run) { IsBackground = true, Name = "SCTelemetry.LogReplay" };
            _thread.Start();
        }

        public void Stop()
        {
            if (_thread == null) return;
            _stop.Set();
            _resume.Set();
            _thread.Join(2000);
            _thread = null;
        }

        public void Dispose()
        {
            Stop();
            _stop.Dispose();
            _resume.Dispose();
        }

        private void Run()
        {
            try
            {
                do
                {
                    foreach (var file in Files)
                    {
                        if (Stopping) return;
                        PlayFile(file);
                    }
                    Idle?.Invoke();
                } while (Loop && !Stopping);
            }
            catch (Exception ex)
            {
                Error?.Invoke(ex);
            }
        }

        private bool Stopping => _stop.WaitOne(0);

        private void PlayFile(string file)
        {
            CurrentFile = file;
            SourceReset?.Invoke(file);

            DateTime? prevTs = null;
            var clock = Stopwatch.StartNew();
            double debtMs = 0; // tiempo de log acumulado pendiente de esperar

            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(fs))
            {
                string raw;
                while ((raw = reader.ReadLine()) != null)
                {
                    if (Stopping) return;
                    _resume.WaitOne();

                    if (Speed > 0 && raw.Length > 0 && raw[0] == '<' && LogLine.TryParse(raw, out var line))
                    {
                        if (prevTs.HasValue)
                        {
                            double gap = (line.Timestamp - prevTs.Value).TotalSeconds;
                            if (gap > 0)
                                debtMs += Math.Min(gap, MaxGapSeconds) * 1000.0 / Speed;
                        }
                        prevTs = line.Timestamp;
                        CurrentLogTime = line.Timestamp;

                        // Agrupar esperas pequeñas: dormir solo cuando la deuda supera ~10 ms.
                        if (debtMs > 10)
                        {
                            double elapsed = clock.Elapsed.TotalMilliseconds;
                            clock.Restart();
                            debtMs -= elapsed;
                            if (debtMs > 10)
                            {
                                if (_stop.WaitOne((int)debtMs)) return;
                                debtMs = 0;
                                clock.Restart();
                            }
                            else if (debtMs < 0)
                            {
                                debtMs = 0;
                            }
                        }
                    }

                    if (raw.Length > 0)
                        LineRead?.Invoke(raw);
                }
            }
        }
    }
}
