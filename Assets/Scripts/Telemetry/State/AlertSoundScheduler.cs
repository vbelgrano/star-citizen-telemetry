using System;
using System.Collections.Generic;

namespace SCTelemetry.Telemetry.State
{
    /// <summary>Tipos de sonido (los genera el componente de audio de Unity; aquí solo se decide cuál y cuándo).</summary>
    public enum AlertSound { None, Soft, Double, Low, Falling, Critical, Chime, Success, Danger, Missile }

    /// <summary>Cómo suena un aviso: sonido por nivel y cada cuántos segundos se repite (0 = solo al aparecer, &lt;0 = mudo).</summary>
    public sealed class SoundProfile
    {
        public string Category;
        public int Priority;
        public AlertSound WarningSound;
        public float WarningRepeat;
        public AlertSound CriticalSound;
        public float CriticalRepeat;

        public SoundProfile(string category, int priority, AlertSound warn, float warnRepeat, AlertSound crit, float critRepeat)
        {
            Category = category; Priority = priority;
            WarningSound = warn; WarningRepeat = warnRepeat;
            CriticalSound = crit; CriticalRepeat = critRepeat;
        }
    }

    /// <summary>
    /// Decide qué aviso sonoro toca en cada momento: suena una vez al aparecer (o al empeorar) y después solo
    /// a intervalos, más frecuentes cuanto más grave. Nunca dos sonidos seguidos con menos de <see cref="MinGapSeconds"/>;
    /// si coinciden varios, el más grave y prioritario. Lógica pura (sin Unity), probada en tests.
    /// </summary>
    public sealed class AlertSoundScheduler
    {
        public const string CatAltitude = "altitud", CatFuel = "combustible", CatShip = "nave", CatAnnunciators = "testigos",
            CatVitals = "constantes", CatEvents = "eventos", CatOther = "otros";

        public float MinGapSeconds { get; set; } = 0.9f;
        public bool Enabled { get; set; } = true;
        public HashSet<string> MutedCategories { get; } = new HashSet<string>();

        private readonly Dictionary<string, SoundProfile> _profiles = new Dictionary<string, SoundProfile>(StringComparer.Ordinal);
        private readonly Dictionary<string, (AlertLevel level, double lastPlayed)> _active = new Dictionary<string, (AlertLevel, double)>();
        private double _lastAny = double.NegativeInfinity;

        public static readonly SoundProfile DefaultProfile = new SoundProfile(CatOther, 1, AlertSound.Soft, 0, AlertSound.Double, 30);

        public AlertSoundScheduler()
        {
            // Vuelo
            Set("lowalt", new SoundProfile(CatAltitude, 6, AlertSound.Soft, 5, AlertSound.Double, 2.5f));
            Set("g", new SoundProfile(CatShip, 4, AlertSound.None, -1, AlertSound.Soft, 3));
            Set("boost", new SoundProfile(CatShip, 2, AlertSound.None, -1, AlertSound.Soft, 0));
            // Combustible
            Set("h2", new SoundProfile(CatFuel, 5, AlertSound.Falling, 120, AlertSound.Double, 30));
            Set("h2time", new SoundProfile(CatFuel, 5, AlertSound.Falling, 120, AlertSound.Double, 30));
            Set("qt", new SoundProfile(CatFuel, 3, AlertSound.Falling, 0, AlertSound.Falling, 120));
            // Nave (5.0)
            Set("hull", new SoundProfile(CatShip, 7, AlertSound.Falling, 60, AlertSound.Critical, 10));
            Set("shields", new SoundProfile(CatShip, 5, AlertSound.Falling, 0, AlertSound.Double, 15));
            Set("pwr-pp", new SoundProfile(CatShip, 8, AlertSound.Double, 0, AlertSound.Critical, 15));
            Set("pwr-ls", new SoundProfile(CatShip, 6, AlertSound.Falling, 0, AlertSound.Critical, 20));
            Set("pwr-sh", new SoundProfile(CatShip, 3, AlertSound.None, -1, AlertSound.None, -1));
            Set("pwr-cool", new SoundProfile(CatShip, 3, AlertSound.None, -1, AlertSound.None, -1));
            // Testigos
            Set("ann-*", new SoundProfile(CatAnnunciators, 3, AlertSound.Soft, 0, AlertSound.Critical, 30));
            // Misil: alarma propia, la misma en los dos niveles (es lo más urgente que puede sonar)
            Set("ann-MISL", new SoundProfile(CatAnnunciators, 9, AlertSound.Missile, 2, AlertSound.Missile, 2));
            // Te tienen fijado en el radar: sirena de peligro, y se repite mientras dure
            Set("ann-RADR", new SoundProfile(CatAnnunciators, 8, AlertSound.Danger, 6, AlertSound.Danger, 3));
            Set("ann-HIT",new SoundProfile(CatAnnunciators, 6, AlertSound.Low, 0, AlertSound.Low, 0));
            Set("ann-PROX", new SoundProfile(CatAnnunciators, 2, AlertSound.None, -1, AlertSound.Soft, 4));
            // Constantes
            Set("health", new SoundProfile(CatVitals, 8, AlertSound.Falling, 120, AlertSound.Critical, 15));
            Set("o2", new SoundProfile(CatVitals, 9, AlertSound.Falling, 60, AlertSound.Critical, 10));
            Set("hunger", new SoundProfile(CatVitals, 1, AlertSound.Soft, 0, AlertSound.Falling, 300));
            Set("thirst", new SoundProfile(CatVitals, 1, AlertSound.Soft, 0, AlertSound.Falling, 300));
            Set("temp", new SoundProfile(CatVitals, 4, AlertSound.Soft, 0, AlertSound.Falling, 60));
            Set("pulse", new SoundProfile(CatVitals, 2, AlertSound.None, -1, AlertSound.Soft, 60));
            Set("intox", new SoundProfile(CatVitals, 1, AlertSound.Soft, 0, AlertSound.Falling, 120));
            Set("rad", new SoundProfile(CatVitals, 4, AlertSound.Soft, 60, AlertSound.Double, 20));
            // Otros
            Set("crime", new SoundProfile(CatOther, 3, AlertSound.Low, 0, AlertSound.Low, 0));
            Set("restricted", new SoundProfile(CatOther, 6, AlertSound.Double, 20, AlertSound.Double, 20));
        }

        /// <summary>Asigna el perfil de un aviso. "prefijo-*" aplica a todas las claves que empiecen por "prefijo-".</summary>
        public void Set(string key, SoundProfile profile) => _profiles[key] = profile;

        public SoundProfile ProfileFor(string key)
        {
            if (_profiles.TryGetValue(key, out var p)) return p;
            int dash = key.IndexOf('-');
            if (dash > 0 && _profiles.TryGetValue(key.Substring(0, dash + 1) + "*", out p)) return p;
            return DefaultProfile;
        }

        /// <summary>
        /// Llamar periódicamente con los avisos activos. Devuelve el sonido a reproducir ahora (o None) y la clave del aviso.
        /// </summary>
        public (AlertSound sound, string key) Update(IReadOnlyList<ActiveAlert> alerts, double nowSeconds)
        {
            // Olvidar avisos que ya no están (si vuelven, sonarán otra vez al aparecer)
            var present = new HashSet<string>();
            foreach (var a in alerts) present.Add(a.Key);
            if (_active.Count > 0)
            {
                var gone = new List<string>();
                foreach (var k in _active.Keys) if (!present.Contains(k)) gone.Add(k);
                foreach (var k in gone) _active.Remove(k);
            }

            AlertSound bestSound = AlertSound.None;
            string bestKey = null;
            int bestScore = int.MinValue;

            foreach (var a in alerts)
            {
                var p = ProfileFor(a.Key);
                bool crit = a.Level == AlertLevel.Critical;
                var sound = crit ? p.CriticalSound : p.WarningSound;
                float repeat = crit ? p.CriticalRepeat : p.WarningRepeat;

                bool known = _active.TryGetValue(a.Key, out var st);
                bool escalated = known && a.Level > st.level;
                if (!known || escalated)
                {
                    // Recién aparecido o empeorado: suena ya (si no está muteado y tiene sonido)
                    _active[a.Key] = (a.Level, double.NegativeInfinity);
                    st = _active[a.Key];
                }
                else if (a.Level < st.level)
                {
                    _active[a.Key] = (a.Level, st.lastPlayed); // mejora: no suena, pero baja de nivel
                    continue;
                }

                if (sound == AlertSound.None || repeat < 0 || !Enabled || MutedCategories.Contains(p.Category)) continue;

                bool due = double.IsNegativeInfinity(st.lastPlayed) || (repeat > 0 && nowSeconds - st.lastPlayed >= repeat);
                if (!due) continue;

                int score = (int)a.Level * 100 + p.Priority;
                if (score > bestScore) { bestScore = score; bestSound = sound; bestKey = a.Key; }
            }

            if (bestKey == null || nowSeconds - _lastAny < MinGapSeconds) return (AlertSound.None, null);

            _active[bestKey] = (_active[bestKey].level, nowSeconds);
            _lastAny = nowSeconds;
            return (bestSound, bestKey);
        }

        /// <summary>Sonido de un evento puntual (llegada cuántica, contrato completado...). Respeta el silencio y la separación mínima.</summary>
        public bool TryEvent(double nowSeconds)
        {
            if (!Enabled || MutedCategories.Contains(CatEvents)) return false;
            if (nowSeconds - _lastAny < MinGapSeconds) return false;
            _lastAny = nowSeconds;
            return true;
        }

        public void Reset()
        {
            _active.Clear();
            _lastAny = double.NegativeInfinity;
        }
    }
}
