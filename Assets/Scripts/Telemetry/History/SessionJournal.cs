using System;
using System.Collections.Generic;
using System.Globalization;
using SCTelemetry.Telemetry.Localization;

namespace SCTelemetry.Telemetry.History
{
    /// <summary>
    /// Cuaderno de a bordo: resume una sesión en unas líneas legibles (y copiables). Solo usa lo que ya sabe el
    /// <see cref="SessionSummary"/>; cada línea se traduce con <see cref="Loc"/> según el idioma de la interfaz.
    /// </summary>
    public static class SessionJournal
    {
        private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

        public static string Write(SessionSummary s)
        {
            if (s == null) return "";
            var lines = new List<string>();
            void Add(string es) { if (!string.IsNullOrEmpty(es)) lines.Add(Loc.T(es)); }

            string where = s.EnteredUniverse ? "Universo persistente" : s.ArenaCommander ? "Arena Commander" : "Solo menú";
            Add($"{s.StartUtc.ToLocalTime().ToString("dddd d MMMM, HH:mm", Loc.Culture)} · {where}");
            Add($"Duración: {Duration(s.Duration)}");
            if (s.Vehicles.Count > 0) Add($"Naves: {string.Join(", ", s.Vehicles)}");
            if (s.Locations.Count > 0) Add($"Lugares: {string.Join(", ", s.Locations)}");
            if (s.QuantumJumps > 0) Add($"Saltos cuánticos: {s.QuantumJumps}");
            if (s.MissionsAccepted > 0 || s.MissionsCompleted > 0)
                Add($"Misiones: {s.MissionsCompleted} completadas de {s.MissionsAccepted} aceptadas" +
                    (s.MissionsFailed > 0 ? $", {s.MissionsFailed} falladas" : ""));
            if (s.Earned > 0 || s.Spent > 0) Add($"Comercio: ingresado {N(s.Earned)} aUEC, gastado {N(s.Spent)} aUEC");
            if (s.Awards > 0) Add($"Premios de misión: {N(s.Awards)} aUEC");
            if (s.Invested > 0) Add($"Naves y equipo comprados: {N(s.Invested)} aUEC");
            if (s.EnteredUniverse && (s.Earned > 0 || s.Awards > 0 || s.Spent > s.Invested))
                Add($"Balance registrado en el log: {Signed(s.Net)} aUEC");
            if (s.HasRealBalance)
                Add($"Saldo real: {Signed(s.RealChange)} aUEC en {Duration(TimeSpan.FromHours(s.RealHours))}");
            if (s.Deaths > 0) Add($"Muertes: {s.Deaths}");
            if (s.OwnVehiclesLost > 0) Add($"Naves propias perdidas: {s.OwnVehiclesLost}");
            return string.Join("\n", lines);
        }

        private static string N(double v) => v.ToString("N0", Es);
        private static string Signed(double v) => (v >= 0 ? "+" : "-") + N(Math.Abs(v));

        private static string Duration(TimeSpan d) =>
            d.TotalHours >= 1 ? $"{(int)d.TotalHours} h {d.Minutes} min" : $"{d.Minutes} min";
    }
}
