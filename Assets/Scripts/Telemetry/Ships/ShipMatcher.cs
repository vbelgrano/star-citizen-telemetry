using System;
using System.Collections.Generic;

namespace SCTelemetry.Telemetry.Ships
{
    /// <summary>
    /// Empareja la clase de nave que da el juego ("RSI_Constellation_Mk5_Centaurus") con una ficha.
    /// Gana el prefijo más largo, cortando siempre por "_": una variante sin ficha propia usa la del modelo base.
    /// </summary>
    public static class ShipMatcher
    {
        public static T FindBest<T>(IEnumerable<T> items, Func<T, IEnumerable<string>> prefixesOf, string className) where T : class
        {
            if (items == null || string.IsNullOrEmpty(className)) return null;
            T best = null;
            int bestLength = 0;
            foreach (var item in items)
            {
                var prefixes = prefixesOf(item);
                if (prefixes == null) continue;
                foreach (var p in prefixes)
                {
                    if (string.IsNullOrEmpty(p) || p.Length <= bestLength || !Matches(className, p)) continue;
                    best = item;
                    bestLength = p.Length;
                }
            }
            return best;
        }

        public static bool Matches(string className, string prefix) =>
            className.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            (className.Length == prefix.Length || className[prefix.Length] == '_');
    }
}
