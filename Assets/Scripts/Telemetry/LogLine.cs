using System;
using System.Globalization;

namespace SCTelemetry.Telemetry
{
    /// <summary>
    /// Una línea de Game.log ya troceada.
    /// Formato típico: <c>&lt;2026-11-26T21:01:14.765Z&gt; [Notice] &lt;Categoría&gt; mensaje [Team_X][Tag]</c>
    /// Nivel, categoría y etiquetas son opcionales (pueden ser null).
    /// </summary>
    public readonly struct LogLine
    {
        public readonly DateTime Timestamp; // UTC
        public readonly string Level;       // "Notice", "Error", "+", ... o null
        public readonly string Category;    // texto entre <...> tras el nivel, o null
        public readonly string Message;     // mensaje sin las etiquetas finales [Team_...]
        public readonly string Tags;        // "[Team_CGP4][Vehicle]" o null
        public readonly string Raw;

        public LogLine(DateTime timestamp, string level, string category, string message, string tags, string raw)
        {
            Timestamp = timestamp;
            Level = level;
            Category = category;
            Message = message;
            Tags = tags;
            Raw = raw;
        }

        /// <summary>Línea sin nivel ni categoría (continuaciones, eco de avisos, cabeceras).</summary>
        public bool IsBare => Level == null && Category == null;

        /// <summary>True si tras el timestamp hay más de un espacio (líneas "eco" sangradas).</summary>
        public bool IsIndented
        {
            get
            {
                if (Raw == null) return false;
                int i = Raw.IndexOf('>');
                return i >= 0 && i + 2 < Raw.Length && Raw[i + 1] == ' ' && Raw[i + 2] == ' ';
            }
        }

        /// <summary>Devuelve una copia con el mensaje sustituido (usado al unir líneas de continuación).</summary>
        public LogLine WithMessage(string message, string raw) =>
            new LogLine(Timestamp, Level, Category, message, Tags, raw);

        private const string TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

        public static bool TryParse(string raw, out LogLine line)
        {
            line = default;
            if (string.IsNullOrEmpty(raw) || raw[0] != '<')
                return false;

            int tsEnd = raw.IndexOf('>', 1);
            if (tsEnd < 0)
                return false;

            if (!DateTime.TryParseExact(raw.Substring(1, tsEnd - 1), TimestampFormat, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var ts))
                return false;

            int pos = tsEnd + 1;
            // Exactamente un espacio tras el timestamp; más espacios = línea "eco" (p. ej. '   "Texto" [0]').
            bool singleSpace = pos < raw.Length && raw[pos] == ' ' && (pos + 1 >= raw.Length || raw[pos + 1] != ' ');
            if (pos < raw.Length && raw[pos] == ' ')
                pos++;

            string level = null;
            string category = null;

            if (singleSpace && pos < raw.Length && raw[pos] == '[')
            {
                int end = raw.IndexOf(']', pos + 1);
                if (end > pos && raw.IndexOf(' ', pos, end - pos) < 0)
                {
                    level = raw.Substring(pos + 1, end - pos - 1);
                    pos = end + 1;
                    if (pos < raw.Length && raw[pos] == ' ')
                        pos++;

                    if (pos < raw.Length && raw[pos] == '<')
                    {
                        int catEnd = FindMatchingAngle(raw, pos);
                        if (catEnd > pos)
                        {
                            category = raw.Substring(pos + 1, catEnd - pos - 1);
                            pos = catEnd + 1;
                            if (pos < raw.Length && raw[pos] == ' ')
                                pos++;
                        }
                    }
                }
            }

            string message = pos < raw.Length ? raw.Substring(pos) : string.Empty;
            string tags = null;

            int teamIdx = message.LastIndexOf(" [Team_", StringComparison.Ordinal);
            if (teamIdx >= 0 && message.EndsWith("]", StringComparison.Ordinal))
            {
                tags = message.Substring(teamIdx + 1);
                message = message.Substring(0, teamIdx);
            }

            if (category == null && level == null)
                message = message.Trim();

            line = new LogLine(ts, level, category, message, tags, raw);
            return true;
        }

        // Las categorías pueden contener '<' anidados: "<Foo::<lambda_1>::operator ()>".
        private static int FindMatchingAngle(string s, int start)
        {
            int depth = 0;
            for (int i = start; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '<') depth++;
                else if (c == '>')
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }
            return -1;
        }

        public override string ToString() => Raw;
    }
}
