using System;
using System.Collections.Generic;
using System.IO;
using SCTelemetry.Telemetry.Ships;
using UnityEngine;

namespace SCTelemetry.UI.Ships
{
    /// <summary>Fichas de naves y sus imágenes, que cada usuario deja en &lt;datos de la app&gt;/ships.</summary>
    public static class ShipCatalog
    {
        private static ShipData[] _ships;
        private static readonly Dictionary<string, Texture2D> Images = new Dictionary<string, Texture2D>();

        public static string ImageFolder => Path.Combine(Application.persistentDataPath, "ships");

        /// <summary>
        /// El proyecto entra en Play sin recargar el dominio: sin esto, las fichas nuevas o editadas no se verían hasta
        /// la siguiente compilación.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _ships = null;
            Images.Clear();
        }

        /// <summary>Dónde buscar las imágenes: en el editor, primero Assets/Art/Ships.</summary>
        private static IEnumerable<string> ImageFolders()
        {
#if UNITY_EDITOR
            yield return Path.Combine(Application.dataPath, "Art", "Ships");
#endif
            yield return ImageFolder;
        }

        public static ShipData Find(string className)
        {
            if (_ships == null)
            {
                _ships = Resources.LoadAll<ShipData>("Ships");
                try { Directory.CreateDirectory(ImageFolder); } // para que el usuario la encuentre
                catch (Exception e) { Debug.LogWarning($"No se pudo crear {ImageFolder}: {e.Message}"); }
            }
            return ShipMatcher.FindBest(_ships, s => s.classNames, className);
        }

        /// <summary>Imagen de la ficha, o null si el usuario no la tiene.</summary>
        public static Texture2D Image(ShipData ship)
        {
            var name = ship == null ? null : ship.imageName;
            if (string.IsNullOrEmpty(name)) return null;
            if (Images.TryGetValue(name, out var cached) && cached != null) return cached;
            foreach (var folder in ImageFolders())
            foreach (var ext in new[] { ".png", ".jpg" })
            {
                var path = Path.Combine(folder, name + ext);
                try
                {
                    if (!File.Exists(path)) continue;
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp };
                    if (tex.LoadImage(File.ReadAllBytes(path), true)) return Images[name] = tex;
                    UnityEngine.Object.Destroy(tex);
                }
                catch (Exception e) { Debug.LogWarning($"No se pudo leer {path}: {e.Message}"); }
            }

            // Dentro de la build, solo en las de uso personal (ver ShipFilesInBuild)
            var packed = Resources.Load<TextAsset>("ShipFiles/images/" + name);
            if (packed == null) return null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp };
            return texture.LoadImage(packed.bytes, true) ? Images[name] = texture : null;
        }
    }
}
