using UnityEngine;

namespace SCTelemetry.UI.Ships
{
    /// <summary>
    /// Ficha de una nave (Assets/Resources/Ships). La imagen NO se referencia como asset: se carga en ejecución de la
    /// carpeta del usuario (ver ShipCatalog), así no viaja ni en el repositorio ni en las builds.
    /// </summary>
    [CreateAssetMenu(menuName = "SC Telemetry/Ficha de nave", fileName = "Nave")]
    public sealed class ShipData : ScriptableObject
    {
        public string displayName;
        public string manufacturer;
        [Tooltip("Clases del juego (o su principio): RSI_Galaxy, ANVL_Hornet_F7C…")]
        public string[] classNames;
        [Tooltip("Nombre del fichero de imagen sin extensión (PNG o JPG) en la carpeta 'ships'.")]
        public string imageName;
        [Tooltip("Nombre del .holo (sin extensión) en 'ships/holo'. Si está, se ve en 3D en vez de la imagen.")]
        public string holoName;

        [Header("Datos (vacío o 0 = no se muestra)")]
        public string role;
        public string size;
        public int crew;
        public int cargoScu;
        [TextArea] public string notes;

        [Header("Avisos propios de esta nave (0 = usar los de Ajustes)")]
        [Tooltip("Minutos de hidrógeno por debajo de los cuales avisa. 0 = el valor global de Ajustes.")]
        public float fuelMinutesWarn;
        [Tooltip("Minutos de hidrógeno por debajo de los cuales es crítico. 0 = el valor global de Ajustes.")]
        public float fuelMinutesCrit;
    }
}
