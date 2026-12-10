using System;
using System.Collections.Generic;
using System.IO;
using SCTelemetry.Telemetry.State;
using UnityEngine;

namespace SCTelemetry.Core
{
    /// <summary>Nombre de un compañero de party por su id de jugador.</summary>
    [Serializable]
    public sealed class PartyName
    {
        public long playerId;
        public string name;
    }

    /// <summary>
    /// Preferencias del usuario (pestaña AJUSTES): umbrales de aviso, sonido y unidades.
    /// Se guardan en JSON en <c>Application.persistentDataPath/settings.json</c>.
    /// </summary>
    [Serializable]
    public sealed class UserSettings
    {
        public const string FileName = "settings.json";

        public AlertThresholds thresholds = new AlertThresholds();

        [Header("Sonido")]
        public bool soundEnabled = true;
        [Range(0, 1)] public float volume = 0.5f;
        public bool soundAltitude = true;
        public bool soundFuel = true;
        public bool soundShip = true;
        public bool soundAnnunciators = true;
        public bool soundVitals = true;
        public bool soundEvents = true;

        [Header("Unidades")]
        /// <summary>Mostrar altitudes en pies en lugar de metros.</summary>
        public bool altitudeInFeet;
        /// <summary>Mostrar la velocidad en km/h en lugar de m/s.</summary>
        public bool speedInKmh;

        [Tooltip("Naves como imagen 2D en lugar del holograma 3D")]
        public bool shipsAsImage;

        [Tooltip("Colores de estado seguros para daltonismo (azul, amarillo y naranja en vez de verde, ámbar y rojo)")]
        public bool colorBlindPalette;

        /// <summary>Tamaño de la interfaz (1 = normal). Multiplica la escala del panel.</summary>
        [Range(0.6f, 1.6f)] public float uiScale = 1f;

        [Header("Tablets (PC)")]
        /// <summary>Abrir el puerto para tablets y anunciar el PC en la red local.</summary>
        public bool tabletsEnabled = true;
        /// <summary>Pedir PIN a las tablets (recomendado).</summary>
        public bool tabletPinRequired = true;
        /// <summary>PIN de las tablets. Se genera uno aleatorio de 6 cifras la primera vez.</summary>
        public string tabletPin = "";
        public bool tabletPinGenerated;
        /// <summary>Dejar que las tablets pulsen botones del panel de mandos (teclas en el juego). Desactivado por defecto.</summary>
        public bool tabletControl;
        /// <summary>Bip al pulsar un botón de Mandos.</summary>
        public bool soundButtons = true;

        [Header("Overlay para streamers (PC)")]
        /// <summary>Página local para OBS (solo 127.0.0.1). Desactivado por defecto.</summary>
        public bool overlayEnabled;
        [Range(1024, 65535)] public int overlayPort = 47622;

        [Header("Juego")]
        /// <summary>Carpeta del juego (StarCitizen, la del canal LIVE o el Game.log). Vacío = detectar automáticamente.</summary>
        public string gamePath = "";

        [Header("Grupo")]
        /// <summary>Nombres de compañeros de party por id de jugador (el log solo da el id). Solo en este dispositivo.</summary>
        public List<PartyName> partyNames = new List<PartyName>();

        [Header("Idioma")]
        /// <summary>Idioma de la interfaz: "es" o "en".</summary>
        public string language = "es";

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>Carga los ajustes guardados o, si no hay, devuelve <paramref name="defaults"/>.</summary>
        public static UserSettings Load(UserSettings defaults)
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonUtility.FromJson<UserSettings>(File.ReadAllText(FilePath));
                    if (s != null)
                    {
                        s.thresholds ??= new AlertThresholds();
                        return s;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Telemetry] No se pudieron leer los ajustes ({ex.Message}); se usan los valores por defecto.");
            }
            return defaults ?? new UserSettings();
        }

        public void Save()
        {
            try
            {
                File.WriteAllText(FilePath, JsonUtility.ToJson(this, true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Telemetry] No se pudieron guardar los ajustes: {ex.Message}");
            }
        }

        public static float MetersToFeet(float m) => m * 3.28084f;
        public static float FeetToMeters(float ft) => ft / 3.28084f;
    }
}
