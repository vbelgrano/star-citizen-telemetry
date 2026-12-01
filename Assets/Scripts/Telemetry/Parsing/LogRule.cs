using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SCTelemetry.Telemetry.Parsing
{
    /// <summary>
    /// Regla que convierte una línea de log en un evento.
    /// Se indexa por <see cref="Category"/> (coincidencia exacta con el &lt;...&gt; de la línea);
    /// si Category es null, se prueba en todas las líneas que contengan <see cref="RawContains"/>.
    /// </summary>
    public abstract class LogRule
    {
        public abstract string Id { get; }
        public virtual string Category => null;
        public virtual string RawContains => null;

        /// <summary>Devuelve el evento o null si la línea no encaja.</summary>
        public abstract TelemetryEvent TryParse(in LogLine line);

        /// <summary>
        /// True si la entrada sigue en las líneas siguientes (texto con saltos de línea).
        /// El parser irá añadiendo las líneas de continuación hasta que devuelva false.
        /// </summary>
        public virtual bool NeedsContinuation(in LogLine line) => false;

        // ── Utilidades compartidas ──

        protected const RegexOptions Opts = RegexOptions.Compiled | RegexOptions.CultureInvariant;

        private static readonly Regex BracketFieldRegex = new Regex(@"(\w+)\[([^\[\]]*)\]", Opts);
        private static readonly Regex KeyValueRegex = new Regex(@"(\w+)=(?:""([^""]*)""|(\S+))", Opts);

        /// <summary>Extrae campos con forma <c>clave[valor]</c>.</summary>
        public static Dictionary<string, string> BracketFields(string text)
        {
            var d = new Dictionary<string, string>();
            foreach (Match m in BracketFieldRegex.Matches(text))
                d[m.Groups[1].Value] = m.Groups[2].Value;
            return d;
        }

        /// <summary>Extrae campos con forma <c>clave=valor</c> o <c>clave="valor"</c>.</summary>
        public static Dictionary<string, string> KeyValueFields(string text)
        {
            var d = new Dictionary<string, string>();
            foreach (Match m in KeyValueRegex.Matches(text))
                d[m.Groups[1].Value] = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
            return d;
        }

        public static string Get(Dictionary<string, string> d, string key) =>
            d.TryGetValue(key, out var v) ? v : null;

        public static long ParseLong(string s) =>
            long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

        public static int ParseInt(string s) =>
            int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

        /// <summary>Lee el primer número de la cadena ("100.000000 cSCU" → 100).</summary>
        public static double ParseDouble(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            int sp = s.IndexOf(' ');
            if (sp > 0) s = s.Substring(0, sp);
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        }
    }

    /// <summary>Regla de una categoría resuelta con una única regex.</summary>
    public abstract class RegexRule : LogRule
    {
        private readonly string _category;
        private readonly Regex _regex;

        protected RegexRule(string category, string pattern)
        {
            _category = category;
            _regex = new Regex(pattern, Opts);
        }

        public override string Category => _category;

        public override TelemetryEvent TryParse(in LogLine line)
        {
            var m = _regex.Match(line.Message);
            return m.Success ? Build(m, line) : null;
        }

        protected abstract TelemetryEvent Build(Match m, in LogLine line);
    }
}
