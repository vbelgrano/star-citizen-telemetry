using System;
using System.IO;
using System.Text;
using System.Threading;

namespace SCTelemetry.Telemetry.Sources
{
    /// <summary>
    /// Sigue un fichero de log que crece (como "tail -f"), en un hilo de fondo.
    /// - Abre y cierra el fichero en cada sondeo con FileShare.ReadWrite|Delete, para no bloquear
    ///   al juego ni quedarse enganchado al fichero viejo cuando el launcher lo mueve a logbackups.
    /// - Detecta que el juego se ha relanzado si el fichero encoge o cambia su primera línea
    ///   (no se usa la fecha de creación: Windows la "hereda" al recrear un fichero con el mismo nombre).
    /// </summary>
    public sealed class LogTailer : ILogLineSource
    {
        private const int BufferSize = 64 * 1024;
        private const int SignatureProbeBytes = 512;

        public event Action<string> LineRead;
        public event Action<string> SourceReset;
        public event Action Idle;
        public event Action<Exception> Error;

        /// <summary>Fichero que se está siguiendo (puede cambiar si hay <see cref="PathResolver"/>).</summary>
        public string Path => _path;
        public int PollIntervalMs { get; set; } = 200;

        /// <summary>
        /// Opcional: devuelve el fichero que debería seguirse ahora (p. ej. el Game(N).log más reciente).
        /// Se consulta cada <see cref="ResolveIntervalMs"/>; si cambia, se pasa al nuevo fichero desde el principio.
        /// </summary>
        public Func<string> PathResolver { get; set; }
        public int ResolveIntervalMs { get; set; } = 2000;
        /// <summary>Si es true, ignora el contenido que ya había al arrancar y solo emite lo nuevo.</summary>
        public bool StartAtEnd { get; set; }

        public bool IsRunning => _thread != null && _thread.IsAlive;
        public string Description => "Live: " + Path;

        /// <summary>Bytes leídos del fichero actual.</summary>
        public long Position => Interlocked.Read(ref _position);

        private readonly byte[] _buffer = new byte[BufferSize];
        private readonly char[] _chars = new char[Encoding.UTF8.GetMaxCharCount(BufferSize)];
        private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
        private readonly StringBuilder _partial = new StringBuilder(512);
        private readonly ManualResetEvent _stop = new ManualResetEvent(false);

        private Thread _thread;
        private volatile string _path;
        private DateTime _nextResolveUtc;
        private long _position;
        private string _signature;      // primera línea del fichero actual
        private bool _hasFile;
        private bool _firstOpen = true;
        private bool _idleRaised;

        public LogTailer(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("Ruta vacía", nameof(path));
            _path = path;
        }

        public void Start()
        {
            if (IsRunning) return;
            _stop.Reset();
            _thread = new Thread(Run) { IsBackground = true, Name = "SCTelemetry.LogTailer" };
            _thread.Start();
        }

        public void Stop()
        {
            if (_thread == null) return;
            _stop.Set();
            if (!_thread.Join(2000))
                Error?.Invoke(new TimeoutException("El hilo del LogTailer no terminó a tiempo."));
            _thread = null;
        }

        public void Dispose()
        {
            Stop();
            _stop.Dispose();
        }

        private void Run()
        {
            while (!_stop.WaitOne(0))
            {
                bool gotData = false;
                try
                {
                    gotData = Poll();
                }
                catch (IOException ex) { Error?.Invoke(ex); }
                catch (UnauthorizedAccessException ex) { Error?.Invoke(ex); }
                catch (Exception ex) { Error?.Invoke(ex); }

                if (gotData)
                {
                    _idleRaised = false;
                    continue; // seguir leyendo sin esperar mientras haya datos
                }

                if (!_idleRaised)
                {
                    _idleRaised = true;
                    Idle?.Invoke();
                }
                _stop.WaitOne(PollIntervalMs);
            }
        }

        /// <summary>Lee lo nuevo del fichero. Devuelve true si había datos.</summary>
        private bool Poll()
        {
            ResolvePathIfDue();

            if (!File.Exists(Path))
            {
                if (_hasFile)
                {
                    _hasFile = false;
                    _signature = null;
                }
                return false;
            }

            using (var fs = new FileStream(Path, FileMode.Open, FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan))
            {
                long length = fs.Length;
                string signature = ReadSignature(fs, length);

                bool rotated = !_hasFile
                               || length < _position
                               || (signature != null && _signature != null && signature != _signature);

                if (rotated)
                {
                    bool skipExisting = _firstOpen && StartAtEnd;
                    _firstOpen = false;
                    _hasFile = true;
                    _signature = signature;
                    _partial.Clear();
                    _decoder.Reset();
                    Interlocked.Exchange(ref _position, skipExisting ? length : 0);
                    SourceReset?.Invoke(Path);
                }
                else if (_signature == null)
                {
                    _signature = signature;
                }

                if (length <= _position)
                    return false;

                fs.Seek(_position, SeekOrigin.Begin);
                long remaining = length - _position;
                while (remaining > 0 && !_stop.WaitOne(0))
                {
                    int read = fs.Read(_buffer, 0, (int)Math.Min(_buffer.Length, remaining));
                    if (read <= 0) break;
                    remaining -= read;
                    Interlocked.Add(ref _position, read);
                    EmitLines(read);
                }
                return true;
            }
        }

        private void ResolvePathIfDue()
        {
            var resolver = PathResolver;
            if (resolver == null || DateTime.UtcNow < _nextResolveUtc) return;
            _nextResolveUtc = DateTime.UtcNow.AddMilliseconds(ResolveIntervalMs);

            string candidate;
            try { candidate = resolver(); }
            catch (Exception ex) { Error?.Invoke(ex); return; }

            if (string.IsNullOrEmpty(candidate) ||
                string.Equals(candidate, _path, StringComparison.OrdinalIgnoreCase)) return;

            // Fichero distinto: se empieza desde el principio (se marca como "sin fichero" para forzar el reset).
            _path = candidate;
            _hasFile = false;
            _signature = null;
            _firstOpen = false;
        }

        private void EmitLines(int byteCount)
        {
            int charCount = _decoder.GetChars(_buffer, 0, byteCount, _chars, 0);
            int start = 0;
            for (int i = 0; i < charCount; i++)
            {
                if (_chars[i] != '\n') continue;

                int end = i;
                if (end > start && _chars[end - 1] == '\r') end--;

                string line;
                if (_partial.Length > 0)
                {
                    _partial.Append(_chars, start, end - start);
                    if (_partial.Length > 0 && _partial[_partial.Length - 1] == '\r')
                        _partial.Length--;
                    line = _partial.ToString();
                    _partial.Clear();
                }
                else
                {
                    line = new string(_chars, start, end - start);
                }

                start = i + 1;
                if (line.Length > 0)
                    LineRead?.Invoke(line);
            }

            if (start < charCount)
                _partial.Append(_chars, start, charCount - start);
        }

        /// <summary>Primera línea completa del fichero, o null si todavía no está escrita.</summary>
        private static string ReadSignature(FileStream fs, long length)
        {
            if (length == 0) return null;
            var probe = new byte[(int)Math.Min(SignatureProbeBytes, length)];
            fs.Seek(0, SeekOrigin.Begin);
            int n = 0;
            while (n < probe.Length)
            {
                int r = fs.Read(probe, n, probe.Length - n);
                if (r <= 0) break;
                n += r;
            }
            int nl = Array.IndexOf(probe, (byte)'\n', 0, n);
            return nl < 0 ? null : Encoding.UTF8.GetString(probe, 0, nl);
        }
    }
}
