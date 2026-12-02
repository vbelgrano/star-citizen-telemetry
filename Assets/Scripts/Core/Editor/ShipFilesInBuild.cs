using System;
using System.Collections.Generic;
using System.IO;
using SCTelemetry.UI.Ships;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SCTelemetry.Core.Editor
{
    /// <summary>
    /// Mete en la build (PC y tablet) las imágenes y hologramas que usan las fichas de naves. Desactivado por defecto:
    /// márcalo para las builds que quieras con naves (el autor tiene permiso para publicarlas).
    /// </summary>
    public sealed class ShipFilesInBuild : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private const string Menu = "SC Telemetry/Incluir naves en las builds";
        private const string Folder = "Assets/ShipFilesLocal"; // ignorada por git
        private const string OldMarker = "NO_PUBLICAR_lleva_naves.txt"; // ya no se crea; se borra de builds antiguas

        private static string Key => "SCTelemetry.ShipFilesInBuild:" + Application.dataPath;
        private static bool Enabled => EditorPrefs.GetBool(Key, false);

        public int callbackOrder => 0;

        [MenuItem(Menu)]
        private static void Toggle() => EditorPrefs.SetBool(Key, !Enabled);

        [MenuItem(Menu, true)]
        private static bool ToggleState()
        {
            UnityEditor.Menu.SetChecked(Menu, Enabled);
            return true;
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            Remove(); // restos de una build fallida
            if (!Enabled) return;

            var images = new HashSet<string>();
            var holos = new HashSet<string>();
            foreach (var ship in Resources.LoadAll<ShipData>("Ships"))
            {
                if (!string.IsNullOrEmpty(ship.imageName)) images.Add(ship.imageName);
                if (!string.IsNullOrEmpty(ship.holoName)) holos.Add(ship.holoName);
            }

            int copied = 0;
            var project = Path.Combine(Application.dataPath, "Art", "Ships");
            foreach (var name in images)
                copied += Copy($"{Folder}/Resources/ShipFiles/images/{name}.bytes",
                    Path.Combine(project, name + ".png"), Path.Combine(project, name + ".jpg"),
                    Path.Combine(ShipCatalog.ImageFolder, name + ".png"), Path.Combine(ShipCatalog.ImageFolder, name + ".jpg"));
            foreach (var name in holos)
                copied += Copy($"{Folder}/Resources/ShipFiles/holo/{name}.bytes",
                    Path.Combine(project, "holo", name + ".holo"), Path.Combine(HoloRenderer.Folder, name + ".holo"));

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"La build incluye {copied} ficheros de naves.");
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            var output = Path.GetDirectoryName(report.summary.outputPath);
            if (!string.IsNullOrEmpty(output) && Directory.Exists(output))
            {
                var marker = Path.Combine(output, Marker);
                if (Enabled) File.WriteAllText(marker, "Esta build incluye imágenes y hologramas de naves sin permiso de publicación.\n");
                else if (File.Exists(marker)) File.Delete(marker);
            }
            Remove();
        }

        private static int Copy(string destination, params string[] sources)
        {
            foreach (var source in sources)
            {
                if (!File.Exists(source)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(destination) ?? Folder);
                File.Copy(source, destination, true);
                return 1;
            }
            return 0;
        }

        private static void Remove()
        {
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
        }
    }
}
