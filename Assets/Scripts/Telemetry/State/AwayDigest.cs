using System;
using System.Collections.Generic;
using System.Linq;

namespace SCTelemetry.Telemetry.State
{
    /// <summary>
    /// Resumen de "lo que pasó mientras no mirabas": las entradas importantes del registro de actividad posteriores a
    /// un instante (más el recuento de lesiones). Texto en español; la interfaz lo traduce.
    /// </summary>
    public static class AwayDigest
    {
        public static List<string> Build(IReadOnlyList<TimelineEntry> timeline, DateTime sinceUtc, int max = 6)
        {
            var lines = new List<string>();
            if (timeline == null) return lines;

            var fresh = timeline.Where(e => !e.IsHistorical && e.TimeUtc > sinceUtc).ToList();

            foreach (var g in fresh.Where(e => e.Important).GroupBy(e => e.Text))
            {
                if (lines.Count >= max) break;
                int n = g.Count();
                lines.Add(n > 1 ? $"{g.Key} (×{n})" : g.Key);
            }

            int injuries = fresh.Count(e => e.Category == TimelineCategory.Combat && !e.Important &&
                                            e.Text.StartsWith("Lesión", StringComparison.Ordinal));
            if (injuries > 0 && lines.Count < max) lines.Add($"Lesiones nuevas: {injuries}");
            return lines;
        }
    }
}
