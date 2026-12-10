using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SCTelemetry.Telemetry.Controls
{
    /// <summary>Cronómetro de cuenta atrás (cuantanio a punto de estallar, refinería...). Se guarda la hora de fin.</summary>
    public sealed class GameTimer
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; }
        public DateTime StartUtc { get; set; }
        public DateTime EndUtc { get; set; }
        /// <summary>Ya se avisó de que había terminado (no se repite el sonido).</summary>
        public bool Notified { get; set; }

        public TimeSpan Remaining(DateTime nowUtc) => EndUtc > nowUtc ? EndUtc - nowUtc : TimeSpan.Zero;
        public bool IsDone(DateTime nowUtc) => nowUtc >= EndUtc;
        /// <summary>Fracción transcurrida (0–1).</summary>
        public float Progress(DateTime nowUtc)
        {
            double total = (EndUtc - StartUtc).TotalSeconds;
            return total <= 0 ? 1f : (float)Math.Min(1, Math.Max(0, (nowUtc - StartUtc).TotalSeconds / total));
        }
    }

    /// <summary>
    /// Cronómetros guardados en disco: siguen contando con la app cerrada (al volver otro día, un cronómetro de
    /// refinería aparece como terminado). Fichero de texto: id;nombre;inicio;fin;avisado (ticks UTC).
    /// </summary>
    public sealed class TimerStore
    {
        /// <summary>Atajos: el cuantanio se vuelve inestable a los ~15 min de extraerlo.</summary>
        public static readonly (string name, TimeSpan duration)[] Presets =
        {
            ("Cuantanio", TimeSpan.FromMinutes(15)),
            ("Cuantanio (margen)", TimeSpan.FromMinutes(20)),
        };

        private readonly string _path;
        private readonly List<GameTimer> _timers = new List<GameTimer>();

        public IReadOnlyList<GameTimer> Timers => _timers;
        public string LastError { get; private set; }
        /// <summary>Cambia con cada alta, baja o aviso (para que la interfaz sepa si redibujar).</summary>
        public int Version { get; private set; }

        public TimerStore(string path)
        {
            _path = path;
            Load();
        }

        public GameTimer Start(string name, TimeSpan duration, DateTime nowUtc)
        {
            if (duration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));
            var t = new GameTimer
            {
                Name = string.IsNullOrWhiteSpace(name) ? "Cronómetro" : name.Trim().Replace(";", ",").Replace("\n", " "),
                StartUtc = nowUtc,
                EndUtc = nowUtc + duration,
            };
            _timers.Add(t);
            Changed();
            return t;
        }

        public void Remove(string id)
        {
            if (_timers.RemoveAll(t => t.Id == id) > 0) Changed();
        }

        /// <summary>Cronómetros que acaban de terminar (cada uno se devuelve una sola vez).</summary>
        public IReadOnlyList<GameTimer> CollectFinished(DateTime nowUtc)
        {
            var done = _timers.Where(t => !t.Notified && t.IsDone(nowUtc)).ToList();
            if (done.Count == 0) return done;
            foreach (var t in done) t.Notified = true;
            Changed();
            return done;
        }

        /// <summary>Más urgentes primero; los terminados, arriba del todo.</summary>
        public IReadOnlyList<GameTimer> Sorted() => _timers.OrderBy(t => t.EndUtc).ToList();

        private void Changed()
        {
            Version++;
            Save();
        }

        private void Save()
        {
            if (string.IsNullOrEmpty(_path)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                var c = CultureInfo.InvariantCulture;
                File.WriteAllLines(_path, _timers.Select(t => string.Join(";", t.Id, t.Name,
                    t.StartUtc.Ticks.ToString(c), t.EndUtc.Ticks.ToString(c), t.Notified ? "1" : "0")));
            }
            catch (Exception ex) { LastError = "No se pudieron guardar los cronómetros: " + ex.Message; }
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
                    if (!long.TryParse(f[2], NumberStyles.Integer, c, out var start) || !long.TryParse(f[3], NumberStyles.Integer, c, out var end)) continue;
                    _timers.Add(new GameTimer
                    {
                        Id = f[0], Name = f[1],
                        StartUtc = new DateTime(start, DateTimeKind.Utc), EndUtc = new DateTime(end, DateTimeKind.Utc),
                        Notified = f[4] == "1",
                    });
                }
            }
            catch (Exception ex) { LastError = "No se pudieron leer los cronómetros: " + ex.Message; }
        }

        /// <summary>"1h 30m", "90m", "1:30", "45" (minutos), "18h 20m". null si no se entiende.</summary>
        public static TimeSpan? ParseDuration(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string s = text.Trim().ToLowerInvariant().Replace(" ", "");
            var c = CultureInfo.InvariantCulture;
            if (s.Contains(":"))
            {
                var p = s.Split(':');
                if (p.Length == 2 && int.TryParse(p[0], NumberStyles.None, c, out int hh) && int.TryParse(p[1], NumberStyles.None, c, out int mm))
                    return Positive(new TimeSpan(hh, mm, 0));
                return null;
            }
            if (int.TryParse(s, NumberStyles.None, c, out int minutes)) return Positive(TimeSpan.FromMinutes(minutes));

            double total = 0; int i = 0; bool any = false;
            while (i < s.Length)
            {
                int j = i;
                while (j < s.Length && char.IsDigit(s[j])) j++;
                if (j == i || j >= s.Length) return null;
                double n = double.Parse(s.Substring(i, j - i), c);
                char u = s[j];
                if (u == 'h') total += n * 60;
                else if (u == 'm') total += n;
                else if (u == 'd') total += n * 1440;
                else if (u == 's') total += n / 60;
                else return null;
                any = true;
                i = j + 1;
                if (u == 'm' && i < s.Length && s[i] == 'i') { while (i < s.Length && char.IsLetter(s[i])) i++; } // "min"
            }
            return any ? Positive(TimeSpan.FromMinutes(total)) : null;
        }

        private static TimeSpan? Positive(TimeSpan t) => t > TimeSpan.Zero ? t : (TimeSpan?)null;

        /// <summary>"18h 20m", "14:05", "0:42" según lo que falte.</summary>
        public static string Format(TimeSpan t)
        {
            if (t.TotalHours >= 24) return $"{(int)t.TotalDays}d {t.Hours}h {t.Minutes:00}m";
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h {t.Minutes:00}m";
            return $"{t.Minutes}:{t.Seconds:00}";
        }
    }
}
