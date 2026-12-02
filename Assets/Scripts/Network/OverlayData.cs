using System;
using System.Globalization;
using System.Text;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.State;

namespace SCTelemetry.Relay
{
    /// <summary>
    /// Datos que sirve el overlay para streamers (JSON). Solo lo que se ve en pantalla de la nave: nada personal
    /// (ni nombre, ni saldo, ni grupo). Se construye en el hilo principal y el servidor sirve la última copia.
    /// </summary>
    public static class OverlayData
    {
        public const string Disconnected = "{\"connected\":false}";

        /// <param name="connected">El stream del juego está activo.</param>
        /// <param name="vehicleFresh">El bloque de nave es reciente (no un resto de antes de bajarte).</param>
        /// <param name="speedKmh">true = km/h; false = m/s.</param>
        /// <param name="altitudeFeet">true = pies; false = metros.</param>
        public static string Build(LiveTelemetrySnapshot live, GameState state, bool connected, bool vehicleFresh, bool speedKmh, bool altitudeFeet)
        {
            var v = connected && vehicleFresh ? live?.Vehicle : null;
            if (v == null) return !connected ? Disconnected : BuildNoVehicle(state);

            var inst = v.Flight?.Instruments;
            var sb = new StringBuilder(512);
            sb.Append("{\"connected\":true,\"ship\":");
            Str(sb, ShipName(v, state));

            if (inst != null)
            {
                sb.Append(",\"speed\":").Append(Num(speedKmh ? inst.Speed * 3.6f : inst.Speed));
                sb.Append(",\"speedUnit\":\"").Append(speedKmh ? "km/h" : "m/s").Append('"');
                float k = altitudeFeet ? 3.28084f : 1f;
                sb.Append(",\"altUnit\":\"").Append(altitudeFeet ? "ft" : "m").Append('"');
                if (inst.Altitude.HasValue) sb.Append(",\"altitude\":").Append(Num(inst.Altitude.Value * k));
                if (inst.RadarAltitude.HasValue) sb.Append(",\"radarAltitude\":").Append(Num(inst.RadarAltitude.Value * k));
                if (inst.GMeter.HasValue)
                    sb.Append(",\"g\":").Append(Num(inst.GMeter.Value.Current)).Append(",\"gMax\":").Append(Num(inst.GMeter.Value.Max));
                if (!v.FuelUnknown) sb.Append(",\"fuel\":").Append(Pct(inst.HydrogenFuel));
                if (inst.QuantumFuel.HasValue) sb.Append(",\"quantumFuel\":").Append(Pct(inst.QuantumFuel.Value));
                if (inst.Boost != null) sb.Append(",\"boost\":").Append(Pct(inst.Boost.Reserves));
            }

            var fs = v.Flight?.State;
            if (fs != null) sb.Append(",\"landed\":").Append(fs.IsLanded ? "true" : "false");

            if (v.Shields != null) sb.Append(",\"shields\":").Append(Pct(v.Shields.Level));
            if (v.Health.HasValue) sb.Append(",\"hull\":").Append(Pct(v.Health.Value));

            var q = v.QuantumTravel;
            if (q != null && q.State != QuantumTravelState.Off && q.State != QuantumTravelState.Unknown)
            {
                sb.Append(",\"quantum\":{\"state\":\"").Append(q.State.ToString().ToLowerInvariant()).Append('"');
                if (q.EtaSeconds.HasValue) sb.Append(",\"eta\":").Append(Num(q.EtaSeconds.Value));
                if (q.Destination != null) { sb.Append(",\"to\":"); Str(sb, q.Destination.ToString()); }
                sb.Append('}');
            }

            var a = v.Annunciators;
            if (a != null)
            {
                sb.Append(",\"lights\":{");
                Light(sb, "PWR", a.Power, false); Light(sb, "WPN", a.Weapons, true); Light(sb, "THR", a.Thrusters, false);
                Light(sb, "SHLD", a.Shields, false); Light(sb, "COOL", a.Coolers, false); Light(sb, "QDRV", a.QuantumDrive, false);
                Light(sb, "RADR", a.Radar, false); Light(sb, "PROX", a.Proximity, false); Light(sb, "HIT", a.Hit, false);
                Light(sb, "MISL", a.Missile, false);
                sb.Length--; // última coma
                sb.Append('}');
            }

            if (!string.IsNullOrEmpty(state?.LocationName)) { sb.Append(",\"location\":"); Str(sb, state.LocationName); }
            sb.Append('}');
            return sb.ToString();
        }

        private static string BuildNoVehicle(GameState state)
        {
            var sb = new StringBuilder(96);
            sb.Append("{\"connected\":true");
            if (!string.IsNullOrEmpty(state?.LocationName)) { sb.Append(",\"location\":"); Str(sb, state.LocationName); }
            return sb.Append('}').ToString();
        }

        private static string ShipName(VehicleTelemetry v, GameState state)
        {
            try
            {
                if (!string.IsNullOrEmpty(v.ClassName) || !string.IsNullOrEmpty(v.Name))
                    return GameState.Pretty(GameState.ParseVehicle(v.Name, v.ClassName));
            }
            catch (Exception) { /* nombre raro: se cae al del estado */ }
            return state?.CurrentVehicle != null ? GameState.Pretty(state.CurrentVehicle) : "";
        }

        /// <summary>nominal / off / warn (ámbar) / crit (rojo) / on (encendido fijo, p. ej. WPN con armas activas).</summary>
        public static string LightState(AnnunciatorState s) => s switch
        {
            AnnunciatorState.Nominal => "ok",
            AnnunciatorState.MinorFlashing => "warn",
            AnnunciatorState.MinorOn => "warn",
            AnnunciatorState.MajorFlashing => "crit",
            AnnunciatorState.MajorOn => "crit",
            _ => "off",
        };

        private static void Light(StringBuilder sb, string key, AnnunciatorState s, bool statusOnlyWhenMinorOn)
        {
            // WPN pasa a MinorOn al encender las armas: es estado, no fallo (ver AlertThresholds.IsStatusOnly)
            string st = statusOnlyWhenMinorOn && s == AnnunciatorState.MinorOn ? "on" : LightState(s);
            sb.Append('"').Append(key).Append("\":\"").Append(st).Append("\",");
        }

        private static string Num(float f) =>
            float.IsNaN(f) || float.IsInfinity(f) ? "null" : Math.Round(f, 2).ToString("0.##", CultureInfo.InvariantCulture);

        private static string Pct(float ratio) =>
            float.IsNaN(ratio) ? "null" : Math.Round(Math.Max(0f, Math.Min(1f, ratio)) * 100f).ToString("0", CultureInfo.InvariantCulture);

        private static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s ?? string.Empty)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 0x20) sb.Append(' ');
                else sb.Append(c);
            }
            sb.Append('"');
        }
    }
}
