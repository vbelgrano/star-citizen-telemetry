using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SCTelemetry.Telemetry.Parsing
{
    /// <summary>
    /// Definición de una regla configurable (se carga desde JSON, ver StreamingAssets/telemetry_rules.json).
    /// Campos públicos para que funcione con UnityEngine.JsonUtility.
    /// </summary>
    [Serializable]
    public class PatternRuleDefinition
    {
        /// <summary>Identificador del evento genérico producido.</summary>
        public string id;
        /// <summary>Categoría exacta (&lt;...&gt;). Si se deja vacía, se usa <see cref="contains"/>.</summary>
        public string category;
        /// <summary>Texto que debe contener la línea cruda (solo si no hay categoría).</summary>
        public string contains;
        /// <summary>Regex .NET con grupos con nombre; se aplica al mensaje (o a la línea cruda si no hay categoría).</summary>
        public string pattern;
    }

    [Serializable]
    public class PatternRuleSet
    {
        public PatternRuleDefinition[] rules = Array.Empty<PatternRuleDefinition>();
    }

    /// <summary>Regla genérica: regex con grupos con nombre → <see cref="GenericLogEvent"/>.</summary>
    public sealed class PatternRule : LogRule
    {
        private readonly string _id;
        private readonly string _category;
        private readonly string _contains;
        private readonly Regex _regex;
        private readonly string[] _groupNames;

        public PatternRule(PatternRuleDefinition def)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (string.IsNullOrEmpty(def.id)) throw new ArgumentException("La regla necesita 'id'.");
            if (string.IsNullOrEmpty(def.category) && string.IsNullOrEmpty(def.contains))
                throw new ArgumentException($"La regla '{def.id}' necesita 'category' o 'contains'.");

            _id = def.id;
            _category = string.IsNullOrEmpty(def.category) ? null : def.category;
            _contains = _category == null ? def.contains : null;
            _regex = new Regex(string.IsNullOrEmpty(def.pattern) ? ".*" : def.pattern, Opts);

            var names = new List<string>();
            foreach (var n in _regex.GetGroupNames())
                if (!int.TryParse(n, out _))
                    names.Add(n);
            _groupNames = names.ToArray();
        }

        public override string Id => _id;
        public override string Category => _category;
        public override string RawContains => _contains;

        public override TelemetryEvent TryParse(in LogLine line)
        {
            var m = _regex.Match(_category != null ? line.Message : line.Raw);
            if (!m.Success) return null;

            var fields = new Dictionary<string, string>(_groupNames.Length);
            foreach (var n in _groupNames)
                fields[n] = m.Groups[n].Value;
            return new GenericLogEvent(_id, fields);
        }
    }
}
