using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SCTelemetry.Telemetry.History
{
    /// <summary>Saldo real visto en una sesión mientras la app estaba abierta.</summary>
    public sealed class WalletSpan
    {
        public DateTime FromUtc, ToUtc;
        public long Start, End;
    }

    /// <summary>
    /// Guarda el primer y el último saldo (API del juego) de cada sesión, identificada por su hora de inicio en el log.
    /// El log no recoge la mayoría de pagos de misiones, así que es la única forma de saber lo que se ha ganado de verdad.
    /// Fichero de texto: inicioSesión;desde;saldoInicial;hasta;saldoFinal (ticks UTC).
    /// </summary>
    public sealed class WalletLedger
    {
        private const double SaveEverySeconds = 60;

        private readonly string _path;
        private readonly object _sync = new object();
        private readonly Dictionary<long, WalletSpan> _spans = new Dictionary<long, WalletSpan>();
        private DateTime _savedUtc;
        private bool _dirty;

        public string LastError { get; private set; }

        public WalletLedger(string path)
        {
            _path = path;
            Load();
        }

        /// <summary>Anota el saldo actual de la sesión. Un saldo 0 significa que el juego aún está cargando.</summary>
        public void Record(DateTime sessionStartUtc, long balance, DateTime atUtc)
        {
            if (balance <= 0 || sessionStartUtc == default || atUtc == default) return;
            bool save;
            lock (_sync)
            {
                bool changed = false;
                if (!_spans.TryGetValue(sessionStartUtc.Ticks, out var s))
                {
                    _spans[sessionStartUtc.Ticks] = s = new WalletSpan { FromUtc = atUtc, ToUtc = atUtc, Start = balance, End = balance };
                    changed = true;
                }
                else if (atUtc > s.ToUtc)
                {
                    changed = s.End != balance;
                    s.ToUtc = atUtc;
                    s.End = balance;
                    _dirty = true;
                }
                _dirty |= changed;
                // Los cambios de saldo se guardan ya; el simple paso del tiempo, cada minuto
                save = changed || (_dirty && (atUtc - _savedUtc).TotalSeconds >= SaveEverySeconds);
                if (save) _savedUtc = atUtc;
            }
            if (save) Save();
        }

        public WalletSpan Find(DateTime sessionStartUtc)
        {
            lock (_sync)
                return _spans.TryGetValue(sessionStartUtc.Ticks, out var s)
                    ? new WalletSpan { FromUtc = s.FromUtc, ToUtc = s.ToUtc, Start = s.Start, End = s.End }
                    : null;
        }

        public void Save()
        {
            if (string.IsNullOrEmpty(_path)) return;
            lock (_sync)
            {
                if (!_dirty) return;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_path));
                    var c = CultureInfo.InvariantCulture;
                    File.WriteAllLines(_path, _spans.OrderBy(p => p.Key).Select(p => string.Join(";",
                        p.Key.ToString(c), p.Value.FromUtc.Ticks.ToString(c), p.Value.Start.ToString(c),
                        p.Value.ToUtc.Ticks.ToString(c), p.Value.End.ToString(c))));
                    _dirty = false;
                }
                catch (Exception ex) { LastError = "No se pudo guardar el saldo: " + ex.Message; }
            }
        }

        private void Load()
        {
            if (string.IsNullOrEmpty(_path) || !File.Exists(_path)) return;
            try
            {
                var c = CultureInfo.InvariantCulture;
                foreach (var line in File.ReadAllLines(_path))
                {
                    var f = line.Split(';');
                    if (f.Length != 5) continue;
                    if (long.TryParse(f[0], NumberStyles.Integer, c, out var key) && long.TryParse(f[1], NumberStyles.Integer, c, out var from)
                        && long.TryParse(f[2], NumberStyles.Integer, c, out var start) && long.TryParse(f[3], NumberStyles.Integer, c, out var to)
                        && long.TryParse(f[4], NumberStyles.Integer, c, out var end))
                        _spans[key] = new WalletSpan
                        {
                            FromUtc = new DateTime(from, DateTimeKind.Utc), ToUtc = new DateTime(to, DateTimeKind.Utc), Start = start, End = end,
                        };
                }
            }
            catch (Exception ex) { LastError = "No se pudo leer el saldo guardado: " + ex.Message; }
        }
    }
}
