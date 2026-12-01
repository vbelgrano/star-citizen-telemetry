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
    /// Para builds de uso PERSONAL (PC y tablet): mete en la build las imágenes y hologramas que usan las fichas.
    /// Desactivado por defecto porque no hay permiso para publicarlos. La build lleva al lado un fichero marcador y
    /// Tools/Publish/package_release.py se niega a empaquetarla.
    /// </summary>
    public sealed class ShipFilesInBuild : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private const string Menu = "SC Telemetry/Incluir naves en las builds (solo uso personal)";
        private const string Folder = "Assets/ShipFilesLocal"; // ignorada por git
        private const string Marker = "NO_PUBLICAR_lleva_naves.txt";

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
            Debug.LogWarning($"La build incluye {copied} ficheros de naves: es de uso personal, no la publiques.");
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
