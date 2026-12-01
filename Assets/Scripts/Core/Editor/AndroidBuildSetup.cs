using System.IO;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

namespace SCTelemetry.Core.Editor
{
    /// <summary>
    /// Ajustes que necesita la tablet (rol Remote): permiso de Internet (sockets TCP/UDP al PC) y permisos de wifi
    /// multicast para descubrir el PC sola. Unity solo añade INTERNET si detecta UnityWebRequest, no con sockets.
    /// </summary>
    [InitializeOnLoad]
    public static class AndroidBuildSetup
    {
        static AndroidBuildSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (!PlayerSettings.Android.forceInternetPermission)
                {
                    PlayerSettings.Android.forceInternetPermission = true;
                    AssetDatabase.SaveAssets();
                }
                // IL2CPP + ARM64: lo que piden las tablets actuales
                if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) != ScriptingImplementation.IL2CPP)
                    PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
                if ((PlayerSettings.Android.targetArchitectures & AndroidArchitecture.ARM64) == 0)
                    PlayerSettings.Android.targetArchitectures |= AndroidArchitecture.ARM64;
            };
        }
    }

    /// <summary>Añade al AndroidManifest los permisos de wifi multicast (descubrimiento del PC por UDP).</summary>
    internal sealed class AndroidManifestPermissions : IPostGenerateGradleAndroidProject
    {
        private static readonly string[] Permissions =
        {
            "android.permission.INTERNET",
            "android.permission.ACCESS_NETWORK_STATE",
            "android.permission.ACCESS_WIFI_STATE",
            "android.permission.CHANGE_WIFI_MULTICAST_STATE",
        };

        public int callbackOrder => 0;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifest = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifest))
            {
                Debug.LogWarning($"[Telemetry] No se encuentra {manifest}: sin permisos de multicast (la tablet necesitará la IP a mano).");
                return;
            }
            string xml = File.ReadAllText(manifest);
            int at = xml.IndexOf("<application", System.StringComparison.Ordinal);
            if (at < 0) return;
            string add = "";
            foreach (var p in Permissions)
                if (!xml.Contains($"\"{p}\""))
                    add += $"  <uses-permission android:name=\"{p}\" />\n";
            if (add.Length == 0) return;
            File.WriteAllText(manifest, xml.Insert(at, add));
        }
    }
}
