using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SCTelemetry.Telemetry.State
{
    /// <summary>
    /// Convierte códigos internos del juego en nombres legibles. Tabla de casos conocidos + heurística.
    /// Códigos reales vistos en Game.log 4.10.x: Stanton1_Lorville, RR_HUR_LEO, RR_CRU_L1, Nyx_Levski,
    /// RR_JP_StantonMagnus, Outpost_OLP_Stanton2b_Lamina, ObjectContainer_Lorville_City, Area18_City_objectContainer,
    /// Orison_LOC, LOC_RR_S2_L1, OOC_Stanton_2b_Daymar, rs_ext_cru-leo1, LOC_rs_ext_stan-pyro_jp1, pyro2...
    /// </summary>
    public static class DisplayNames
    {
        private static readonly Dictionary<string, string> Bodies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Stanton1", "Hurston" }, { "Stanton1a", "Arial" }, { "Stanton1b", "Aberdeen" }, { "Stanton1c", "Magda" }, { "Stanton1d", "Ita" },
            { "Stanton2", "Crusader" }, { "Stanton2a", "Cellin" }, { "Stanton2b", "Daymar" }, { "Stanton2c", "Yela" },
            { "Stanton3", "ArcCorp" }, { "Stanton3a", "Lyria" }, { "Stanton3b", "Wala" },
            { "Stanton4", "microTech" }, { "Stanton4a", "Calliope" }, { "Stanton4b", "Clio" }, { "Stanton4c", "Euterpe" },
        };

        private static readonly Dictionary<string, string> Planets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "HUR", "Hurston" }, { "CRU", "Crusader" }, { "ARC", "ArcCorp" }, { "MIC", "microTech" },
            { "S1", "HUR" }, { "S2", "CRU" }, { "S3", "ARC" }, { "S4", "MIC" },
        };

        private static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "RR_HUR_LEO", "Everus Harbor" }, { "RR_CRU_LEO", "Seraphim Station" },
            { "RR_ARC_LEO", "Baijini Point" }, { "RR_MIC_LEO", "Port Tressler" },
            { "rs_ext_cru-leo1", "Seraphim Station" }, { "rs_ext_hur-leo1", "Everus Harbor" },
            { "rs_ext_arc-leo1", "Baijini Point" }, { "rs_ext_mic-leo1", "Port Tressler" },
            { "Stanton1_Lorville", "Lorville" }, { "Stanton2_Orison", "Orison" },
            { "Stanton3_Area18", "Area18" }, { "Stanton4_NewBabbage", "New Babbage" },
            { "ObjectContainer_Lorville_City", "Lorville" }, { "Area18_City_objectContainer", "Area18" },
            { "Orison_LOC", "Orison" }, { "NewBabbage_LOC", "New Babbage" },
            { "Nyx_Levski", "Levski" }, { "levski_all-001", "Levski" },
            { "ObjectContainer_RestStop", "Área de descanso" },
            { "pyro1", "Pyro I" }, { "pyro2", "Pyro II" }, { "pyro3", "Pyro III" },
            { "pyro4", "Pyro IV" }, { "pyro5", "Pyro V" }, { "pyro6", "Pyro VI" },
            { "Stanton System", "Sistema Stanton" }, { "Pyro System", "Sistema Pyro" }, { "Nyx System", "Sistema Nyx" },
        };

        private static readonly Regex TrailingId = new Regex(@"[_-]\d{4,}$", RegexOptions.Compiled);

        /// <summary>Nombre legible de una ubicación o destino. Devuelve el código limpio si no se reconoce.</summary>
        public static string Location(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return string.Empty;
            code = code.Trim();
            if (Known.TryGetValue(code, out var known)) return known;

            string c = TrailingId.Replace(code, string.Empty);
            if (Known.TryGetValue(c, out known)) return known;

            if (c.StartsWith("NavPoint_Dynamic", StringComparison.OrdinalIgnoreCase)) return "Marcador de navegación";
            if (c.StartsWith("PartyMemberMarker", StringComparison.OrdinalIgnoreCase)) return "Miembro del grupo";
            if (c.StartsWith("MISSION_QT", StringComparison.OrdinalIgnoreCase)) return "Baliza de misión";

            // Estaciones de descanso: RR_HUR_L1 → HUR-L1; RR_JP_StantonMagnus → Puerta de salto Stanton–Magnus
            var m = Regex.Match(c, @"^(?:LOC_)?RR_(HUR|CRU|ARC|MIC|S[1-4])_(L\d)$", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                string p = m.Groups[1].Value.ToUpperInvariant();
                if (p.StartsWith("S", StringComparison.Ordinal)) p = Planets[p];
                return $"{p}-{m.Groups[2].Value.ToUpperInvariant()}";
            }
            m = Regex.Match(c, @"^RR_JP_([A-Z][a-z]+)([A-Z][a-z]+)$");
            if (m.Success) return $"Puerta de salto {m.Groups[1].Value}–{m.Groups[2].Value}";
            m = Regex.Match(c, @"^(?:LOC_)?rs_ext_([a-z]+)-([a-z]+)_jp\d*$", RegexOptions.IgnoreCase);
            if (m.Success) return $"Puerta de salto {Title(Expand(m.Groups[1].Value))}–{Title(Expand(m.Groups[2].Value))}";

            // OOC_Stanton_2b_Daymar → Daymar ; OOC_Stanton_1_Hurston → Hurston
            m = Regex.Match(c, @"^OOC_[A-Za-z]+_\w+?_([A-Za-z]+)$");
            if (m.Success) return m.Groups[1].Value;

            // Stanton2b_xxx / Outpost_OLP_Stanton2b_Lamina / Nyx_Kaboos
            m = Regex.Match(c, @"(Stanton\d[a-d]?)_(.+)$");
            if (m.Success)
            {
                string rest = Humanize(m.Groups[2].Value.Split('_').Last());
                return Bodies.TryGetValue(m.Groups[1].Value, out var body) ? $"{rest} ({body})" : rest;
            }
            m = Regex.Match(c, @"^(Nyx|Pyro)_(.+)$");
            if (m.Success) return $"{Humanize(m.Groups[2].Value.Replace("_", " "))} ({m.Groups[1].Value})";

            c = Regex.Replace(c, @"^(ObjectContainer_|LOC_)", string.Empty, RegexOptions.IgnoreCase);
            c = Regex.Replace(c, @"(_objectContainer|_City|_LOC)$", string.Empty, RegexOptions.IgnoreCase);
            return Humanize(c.Replace('_', ' '));
        }

        private static string Expand(string s) => s switch
        {
            "stan" => "stanton",
            _ => s,
        };

        /// <summary>
        /// Asiento → (clase del vehículo, puesto). "GRIN_ROC_Seat_Driver_957671360508" → ("GRIN_ROC", "Driver");
        /// "DRAK_Golem_SCItem_Seat_Pilot_955546703145" → ("DRAK_Golem", "Pilot").
        /// </summary>
        public static bool TryParseSeat(string seatName, out string vehicleClass, out string role)
        {
            vehicleClass = null;
            role = null;
            if (string.IsNullOrWhiteSpace(seatName)) return false;

            string s = VehicleRef.StripNumericSuffix(seatName.Trim());
            int idx = s.IndexOf("_SCItem_Seat", StringComparison.OrdinalIgnoreCase);
            int len = "_SCItem_Seat".Length;
            if (idx < 0)
            {
                idx = s.IndexOf("_Seat", StringComparison.OrdinalIgnoreCase);
                len = "_Seat".Length;
            }
            if (idx <= 0) return false;

            vehicleClass = s.Substring(0, idx);
            string suffix = s.Substring(idx + len).TrimStart('_');

            // Formato "Clase_Puesto_Seat...": RSI_Galaxy_Pilot_SeatDashboard → (RSI_Galaxy, Pilot)
            int us = vehicleClass.LastIndexOf('_');
            if (us > 0 && IsSeatRole(vehicleClass.Substring(us + 1)))
            {
                role = vehicleClass.Substring(us + 1);
                vehicleClass = vehicleClass.Substring(0, us);
                return true;
            }

            // Formato "Clase_Seat_Puesto" / "Clase_SCItem_SeatDashboard_Puesto": el puesto conocido del sufijo
            foreach (var part in suffix.Split('_'))
            {
                if (IsSeatRole(part)) { role = part; return true; }
            }
            role = suffix.Length == 0 ? "Seat" : suffix;
            return true;
        }

        private static readonly string[] SeatRoles =
            { "Pilot", "CoPilot", "Copilot", "Driver", "Gunner", "Turret", "Passenger", "Engineer", "Captain", "Navigator", "Operator" };

        private static bool IsSeatRole(string s) =>
            Array.Exists(SeatRoles, r => string.Equals(r, s, StringComparison.OrdinalIgnoreCase));

        public static string SeatRole(string role)
        {
            if (string.IsNullOrEmpty(role)) return "asiento";
            string r = role.ToLowerInvariant();
            if (r.Contains("copilot")) return "copiloto";
            if (r.Contains("pilot")) return "piloto";
            if (r.Contains("driver")) return "conductor";
            if (r.Contains("passenger")) return "pasajero";
            if (r.Contains("engineer")) return "ingeniero";
            if (r.Contains("operator")) return "operador";
            if (r.Contains("turret") || r.Contains("gunner")) return "torreta";
            return Humanize(role.Replace('_', ' ')).ToLowerInvariant();
        }

        /// <summary>"pub_euw1b_13165946_330" → "EUW1B · 330" (región y número de servidor). Otro formato: tal cual.</summary>
        public static string Shard(string shardName)
        {
            if (string.IsNullOrWhiteSpace(shardName)) return "";
            var m = Regex.Match(shardName.Trim(), @"^(?:pub|ptu|eptu|tech)?_?([a-z]+\d[a-z]?)_\d+_(\d+)$", RegexOptions.IgnoreCase);
            return m.Success ? $"{m.Groups[1].Value.ToUpperInvariant()} · {m.Groups[2].Value}" : shardName.Trim();
        }

        /// <summary>"SCShop_AstroArmada_Area18" → "Astro Armada Area18".</summary>
        public static string Shop(string shopName)
        {
            if (string.IsNullOrWhiteSpace(shopName)) return "tienda";
            string s = Regex.Replace(shopName, @"^SCShop_", string.Empty, RegexOptions.IgnoreCase);
            return Humanize(s.Replace('_', ' '));
        }

        /// <summary>"cds_armor_heavy_core_01_01_01" → "cds armor heavy core"; "GRIN_UTV" → "GRIN UTV".</summary>
        public static string Item(string itemName)
        {
            if (string.IsNullOrWhiteSpace(itemName)) return "objeto";
            string s = Regex.Replace(itemName, @"(_\d{1,3})+$", string.Empty);
            return s.Replace('_', ' ');
        }

        /// <summary>Separa CamelCase y espacios dobles: "HDMSPerlman" → "HDMS Perlman", "NewBabbage" → "New Babbage".</summary>
        public static string Humanize(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? string.Empty;
            var sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (i > 0 && char.IsUpper(c) && s[i - 1] != ' ' &&
                    (char.IsLower(s[i - 1]) || (i + 1 < s.Length && char.IsLower(s[i + 1]) && char.IsUpper(s[i - 1]))))
                    sb.Append(' ');
                sb.Append(c);
            }
            return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        }

        private static string Title(string s) =>
            string.IsNullOrEmpty(s) ? s : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant());
    }
}
