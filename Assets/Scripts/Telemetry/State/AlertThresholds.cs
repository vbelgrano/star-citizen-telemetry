using System;
using System.Collections.Generic;
using SCTelemetry.Telemetry.Live;

namespace SCTelemetry.Telemetry.State
{
    public enum AlertLevel { Normal, Warning, Critical }

    /// <summary>Aviso activo (para la barra superior y los puntos en las pestañas).</summary>
    public readonly struct ActiveAlert
    {
        public readonly string Key;
        public readonly string Text;
        public readonly AlertLevel Level;
        /// <summary>Pestaña a la que pertenece: "vuelo", "nave", "piloto"...</summary>
        public readonly string Tab;

        public ActiveAlert(string key, string text, AlertLevel level, string tab)
        {
            Key = key; Text = text; Level = level; Tab = tab;
        }

        public override string ToString() => $"{Level}: {Text}";
    }

    /// <summary>
    /// Umbrales de aviso de todas las métricas, en un único sitio. Valores en fracción 0–1 salvo que se indique.
    /// "Bajo" = malo por debajo (combustible, salud...); "alto" = malo por encima (pulso, G...).
    /// </summary>
    [Serializable]
    public sealed class AlertThresholds
    {
        public float HealthWarn = 0.60f, HealthCrit = 0.30f;
        public float OxygenWarn = 0.50f, OxygenCrit = 0.25f;
        public float HungerWarn = 0.40f, HungerCrit = 0.20f;
        public float ThirstWarn = 0.40f, ThirstCrit = 0.20f;
        public float HydrogenWarn = 0.30f, HydrogenCrit = 0.15f;
        public float QuantumWarn = 0.30f, QuantumCrit = 0.15f;
        public float HullWarn = 0.50f, HullCrit = 0.25f;
        public float ShieldsWarn = 0.40f, ShieldsCrit = 0.15f;
        public float BoostWarn = 0.25f, BoostCrit = 0.10f;
        /// <summary>Autonomía de hidrógeno en minutos.</summary>
        public float FuelMinutesWarn = 10f, FuelMinutesCrit = 3f;
        /// <summary>Temperatura corporal (°C): fuera de [Low, High] = aviso; fuera de [LowCrit, HighCrit] = crítico.</summary>
        public float BodyTempLowWarn = 35f, BodyTempHighWarn = 38f, BodyTempLowCrit = 33f, BodyTempHighCrit = 40f;
        public float HeartRateWarn = 120f, HeartRateCrit = 150f;
        /// <summary>Fuerza G como fracción del máximo de la nave.</summary>
        public float GWarn = 0.70f, GCrit = 0.90f;
        public int IntoxicationWarn = 1, IntoxicationCrit = 3;
        /// <summary>
        /// Altura sobre el suelo (m, altitud radar) en vuelo: por debajo = aviso. 30 m ≈ 100 ft; 10 m ≈ 33 ft.
        /// Solo cuando la nave no está aterrizada. 0 = desactivado.
        /// </summary>
        public float LowAltitudeWarn = 30f, LowAltitudeCrit = 10f;

        /// <summary>
        /// Sistemas apagados EN VUELO (aterrizado todo apagado es normal). La API solo dice encendido/apagado; las averías
        /// llegan por los testigos del juego. Planta = crítico; soporte vital = aviso (crítico sin atmósfera respirable);
        /// escudos y refrigeración = aviso; motores y sensores = color ámbar en la tarjeta, sin aviso arriba.
        /// </summary>
        public bool PowerPlantOffAlert = true, LifeSupportOffAlert = true, ShieldsOffAlert = true, CoolingOffAlert = true,
                    EnginesOffWarn = true, SensorsOffWarn = true;

        /// <summary>Nivel de un sistema de potencia ("pp", "eng", "wpn", "cool", "ls", "grav", "sens", "shg", "she").</summary>
        public AlertLevel PowerOff(string key, bool on, bool inFlight, bool breathable)
        {
            if (on || !inFlight) return AlertLevel.Normal;
            switch (key)
            {
                case "pp": return PowerPlantOffAlert ? AlertLevel.Critical : AlertLevel.Normal;
                case "ls": return !LifeSupportOffAlert ? AlertLevel.Normal : breathable ? AlertLevel.Warning : AlertLevel.Critical;
                case "shg": case "she": return ShieldsOffAlert ? AlertLevel.Warning : AlertLevel.Normal;
                case "cool": return CoolingOffAlert ? AlertLevel.Warning : AlertLevel.Normal;
                case "eng": return EnginesOffWarn ? AlertLevel.Warning : AlertLevel.Normal;
                case "sens": return SensorsOffWarn ? AlertLevel.Warning : AlertLevel.Normal;
                default: return AlertLevel.Normal; // armas y gravedad apagadas: normal
            }
        }

        /// <summary>Solo para el texto de los avisos: mostrar alturas en pies (lo fija el Hub según los ajustes).</summary>
        [NonSerialized] public bool AltitudeInFeet;

        public static AlertThresholds Default { get; } = new AlertThresholds();

        /// <summary>Malo cuando baja.</summary>
        public static AlertLevel Low(float ratio, float warn, float crit) =>
            ratio < crit ? AlertLevel.Critical : ratio < warn ? AlertLevel.Warning : AlertLevel.Normal;

        /// <summary>Malo cuando sube.</summary>
        public static AlertLevel High(float value, float warn, float crit) =>
            value > crit ? AlertLevel.Critical : value > warn ? AlertLevel.Warning : AlertLevel.Normal;

        public AlertLevel BodyTemperature(float c) =>
            c < BodyTempLowCrit || c > BodyTempHighCrit ? AlertLevel.Critical
            : c < BodyTempLowWarn || c > BodyTempHighWarn ? AlertLevel.Warning
            : AlertLevel.Normal;

        /// <summary>
        /// Autonomía propia de la nave actual (de su ficha). 0 = sin valor: se usan los de Ajustes. Lo fija el Hub en
        /// cada evaluación; no se guarda.
        /// </summary>
        [NonSerialized] public float ShipFuelMinutesWarn, ShipFuelMinutesCrit;

        public float EffectiveFuelMinutesWarn => ShipFuelMinutesWarn > 0 ? ShipFuelMinutesWarn : FuelMinutesWarn;
        public float EffectiveFuelMinutesCrit => ShipFuelMinutesCrit > 0 ? ShipFuelMinutesCrit : FuelMinutesCrit;

        public AlertLevel FuelTimeLeft(TimeSpan? left) =>
            !left.HasValue ? AlertLevel.Normal
            : Low((float)left.Value.TotalMinutes, EffectiveFuelMinutesWarn, EffectiveFuelMinutesCrit);

        public AlertLevel GForce(Gauge? g) =>
            !g.HasValue || g.Value.Max <= 0 ? AlertLevel.Normal : High(g.Value.Current / g.Value.Max, GWarn, GCrit);

        /// <summary>
        /// Testigos que el juego enciende en ámbar fijo como estado, no como fallo. Visto en 4.10.3: WPN pasa a MinorOn
        /// al encender las armas. Se muestran (azul, "Activas") pero no generan aviso ni sonido.
        /// </summary>
        public static bool IsStatusOnly(string key, AnnunciatorState s) => key == "WPN" && s == AnnunciatorState.MinorOn;

        public static AlertLevel Annunciator(string key, AnnunciatorState s) => IsStatusOnly(key, s) ? AlertLevel.Normal : Annunciator(s);

        private static AlertLevel Max(AlertLevel x, AlertLevel y) => (int)x >= (int)y ? x : y;

        public static AlertLevel Annunciator(AnnunciatorState s) => s switch
        {
            AnnunciatorState.MajorOn or AnnunciatorState.MajorFlashing => AlertLevel.Critical,
            AnnunciatorState.MinorOn or AnnunciatorState.MinorFlashing => AlertLevel.Warning,
            _ => AlertLevel.Normal,
        };

        /// <summary>Avisos activos según el snapshot en directo, el estado y las tendencias. Más graves primero.</summary>
        public List<ActiveAlert> Evaluate(LiveTelemetrySnapshot live, LiveTrends trends, GameState state, bool vehicleFresh, bool actorFresh)
        {
            var list = new List<ActiveAlert>();
            void Add(string key, string text, AlertLevel level, string tab)
            {
                if (level != AlertLevel.Normal) list.Add(new ActiveAlert(key, text, level, tab));
            }

            var v = vehicleFresh ? live?.Vehicle : null;
            var i = v?.Flight?.Instruments;
            if (i != null)
            {
                if (!v.FuelUnknown)
                {
                    Add("h2", $"Hidrógeno {i.HydrogenFuel:P0}", Low(i.HydrogenFuel, HydrogenWarn, HydrogenCrit), "vuelo");
                    if (i.QuantumFuel.HasValue) Add("qt", $"Combustible cuántico {i.QuantumFuel.Value:P0}", Low(i.QuantumFuel.Value, QuantumWarn, QuantumCrit), "vuelo");
                    var left = trends?.HydrogenTimeLeft;
                    Add("h2time", $"Hidrógeno para {left?.TotalMinutes:0} min", FuelTimeLeft(left), "vuelo");
                }
                Add("g", $"Fuerza G {i.GMeter?.Current:0.0} g", GForce(i.GMeter), "vuelo");
                var fs = v.Flight.State;
                if (LowAltitudeWarn > 0 && fs != null && !fs.IsLanded && i.RadarAltitude.HasValue)
                    Add("lowalt", AltitudeInFeet
                            ? $"Altura sobre el suelo {i.RadarAltitude.Value * 3.28084f:0} ft"
                            : $"Altura sobre el suelo {i.RadarAltitude.Value:0} m",
                        Low(i.RadarAltitude.Value, LowAltitudeWarn, LowAltitudeCrit), "vuelo");
                if (i.Boost?.Critical == true) Add("boost", "Boost crítico", AlertLevel.Critical, "vuelo");
            }
            if (v?.Health.HasValue == true) Add("hull", $"Casco {Ratio(v.Health.Value):P0}", Low(Ratio(v.Health.Value), HullWarn, HullCrit), "nave");
            if (v?.Shields != null) Add("shields", $"Escudos {Ratio(v.Shields.Level):P0}", Low(Ratio(v.Shields.Level), ShieldsWarn, ShieldsCrit), "nave");

            var p = v?.Power;
            if (p != null)
            {
                bool inFlight = v.Flight?.State != null && !v.Flight.State.IsLanded;
                bool breathable = !actorFresh || live?.Actor?.Environment == null || live.Actor.Environment.BreathableAtmosphere;
                Add("pwr-pp", "Planta de energía apagada en vuelo", PowerOff("pp", p.Powerplants, inFlight, breathable), "nave");
                Add("pwr-ls", "Soporte vital apagado", PowerOff("ls", p.LifeSupport, inFlight, breathable), "nave");
                var sh = Max(PowerOff("shg", p.ShieldGenerators, inFlight, breathable), PowerOff("she", p.ShieldEmitters, inFlight, breathable));
                Add("pwr-sh", "Escudos apagados en vuelo", sh, "nave");
                Add("pwr-cool", "Refrigeración apagada en vuelo", PowerOff("cool", p.Coolers, inFlight, breathable), "nave");
            }

            var a = v?.Annunciators;
            if (a != null)
            {
                foreach (var (key, label, s) in new[]
                         {
                             ("PWR", "Energía", a.Power), ("WPN", "Armas", a.Weapons), ("THR", "Propulsores", a.Thrusters),
                             ("SHLD", "Escudos", a.Shields), ("COOL", "Refrigeración", a.Coolers), ("QDRV", "Motor cuántico", a.QuantumDrive),
                             ("RADR", "Radar", a.Radar), ("PROX", "Proximidad", a.Proximity), ("HIT", "Impacto", a.Hit), ("MISL", "Misil", a.Missile),
                         })
                    Add("ann-" + key, $"Aviso {key} · {label}", Annunciator(key, s), "nave");
            }

            var vit = actorFresh ? live?.Actor?.Vitals : null;
            if (vit != null)
            {
                Add("health", $"Salud {vit.Health.Ratio:P0}", Low(vit.Health.Ratio, HealthWarn, HealthCrit), "piloto");
                Add("o2", $"Oxígeno {vit.Oxygen.Ratio:P0}", Low(vit.Oxygen.Ratio, OxygenWarn, OxygenCrit), "piloto");
                Add("hunger", $"Saciedad {vit.Hunger.Ratio:P0}", Low(vit.Hunger.Ratio, HungerWarn, HungerCrit), "piloto");
                Add("thirst", $"Hidratación {vit.Thirst.Ratio:P0}", Low(vit.Thirst.Ratio, ThirstWarn, ThirstCrit), "piloto");
                Add("temp", $"Temperatura corporal {vit.BodyTemperature.Current:0.0} °C", BodyTemperature(vit.BodyTemperature.Current), "piloto");
                Add("pulse", $"Pulso {vit.HeartRate:0} ppm", High(vit.HeartRate, HeartRateWarn, HeartRateCrit), "piloto");
                Add("intox", $"Intoxicación nivel {vit.IntoxicationLevel}", High(vit.IntoxicationLevel, IntoxicationWarn - 0.5f, IntoxicationCrit - 0.5f), "piloto");
            }
            var env = actorFresh ? live?.Actor?.Environment : null;
            if (env != null && env.AmbientRadiationRate > 0)
                Add("rad", $"Radiación {env.AmbientRadiationRate:0.##}", AlertLevel.Warning, "piloto");

            if (state?.CrimeStat > 0)
                Add("crime", $"CrimeStat {state.CrimeStat}", state.CrimeStat >= 3 ? AlertLevel.Critical : AlertLevel.Warning, "piloto");
            if (state?.InRestrictedArea == true)
                Add("restricted", "Zona restringida", AlertLevel.Critical, "navegacion");

            list.Sort((x, y) => y.Level.CompareTo(x.Level));
            return list;
        }

        /// <summary>Casco y escudos pueden venir en 0–1 o 0–100 (sin verificar en 5.0).</summary>
        public static float Ratio(float v) => v > 1f ? v / 100f : v;
    }
}
