using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SCTelemetry.Telemetry.Localization
{
    public enum UiLanguage { Spanish, English }

    /// <summary>
    /// Traducción de la interfaz. Los textos se escriben en español en el código y aquí se traducen al mostrarse:
    /// coincidencia exacta, plantillas con huecos ({0}, {1}…) y, si no hay ninguna, por trozos separados por " · " o
    /// saltos de línea. Lo que no está en el diccionario (nombres de naves, lugares, avisos del juego) se deja tal cual.
    /// </summary>
    public static class Loc
    {
        private static UiLanguage _language = UiLanguage.Spanish;
        private static readonly Dictionary<string, string> Cache = new Dictionary<string, string>();
        private const int MaxCache = 4000;

        public static UiLanguage Language
        {
            get => _language;
            set
            {
                if (_language == value) return;
                _language = value;
                Cache.Clear();
                Culture = CultureInfo.GetCultureInfo(value == UiLanguage.English ? "en-GB" : "es-ES");
                Changed?.Invoke();
            }
        }

        public static event Action Changed;

        /// <summary>Formato de números y fechas del idioma elegido.</summary>
        public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("es-ES");

        public static bool IsEnglish => _language == UiLanguage.English;

        /// <summary>"es" / "en" (como se guarda en los ajustes). Vacío o desconocido = español.</summary>
        public static UiLanguage Parse(string code) =>
            string.Equals(code, "en", StringComparison.OrdinalIgnoreCase) ? UiLanguage.English : UiLanguage.Spanish;

        public static string Code(UiLanguage l) => l == UiLanguage.English ? "en" : "es";

        /// <summary>Traduce un texto en español al idioma actual.</summary>
        public static string T(string es)
        {
            if (_language == UiLanguage.Spanish || string.IsNullOrEmpty(es)) return es;
            if (Cache.TryGetValue(es, out var hit)) return hit;
            string r = Translate(es);
            if (Cache.Count >= MaxCache) Cache.Clear();
            Cache[es] = r;
            return r;
        }

        private static string Translate(string es)
        {
            if (TryWhole(es, out var r)) return r;
            if (es.IndexOf('\n') >= 0) return Join(es.Split('\n'), "\n");
            if (es.Contains(" · ")) return Join(es.Split(new[] { " · " }, StringSplitOptions.None), " · ");
            return es;
        }

        private static string Join(string[] parts, string sep)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) sb.Append(sep);
                sb.Append(Translate(parts[i]));
            }
            return sb.ToString();
        }

        private static bool TryWhole(string es, out string result)
        {
            // Respeta espacios a los lados ("  (+2)", " · id 5")
            string core = es.Trim();
            if (core.Length == 0) { result = es; return true; }
            if (LocTable.Exact.TryGetValue(core, out var en))
            {
                result = es.Replace(core, en);
                return true;
            }
            foreach (var (rx, repl) in Templates)
            {
                var m = rx.Match(core);
                if (!m.Success) continue;
                var args = new object[m.Groups.Count - 1];
                for (int g = 1; g < m.Groups.Count; g++) args[g - 1] = T(m.Groups[g].Value); // los huecos también se traducen
                result = es.Replace(core, string.Format(CultureInfo.InvariantCulture, repl, args));
                return true;
            }
            result = null;
            return false;
        }

        private static List<(Regex rx, string repl)> _templates;
        private static List<(Regex, string)> Templates
        {
            get
            {
                if (_templates != null) return _templates;
                _templates = new List<(Regex, string)>();
                foreach (var (es, en) in LocTable.Templates)
                {
                    string pattern = "^" + Regex.Replace(Regex.Escape(es), @"\\\{(\d)}|\{(\d)}", "(.+?)") + "$";
                    _templates.Add((new Regex(pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.Singleline), en));
                }
                return _templates;
            }
        }
    }
}
