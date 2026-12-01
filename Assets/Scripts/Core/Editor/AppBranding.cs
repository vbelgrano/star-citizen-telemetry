using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace SCTelemetry.Core.Editor
{
    /// <summary>
    /// Icono de la app y datos del reproductor (Windows y Android). Los logos están en Assets/Art/Logos y se generan con
    /// Tools/Logos/make_logos.py. La primera vez que se abre el proyecto sin icono se aplica el logo A.
    /// </summary>
    [InitializeOnLoad]
    public static class AppBranding
    {
        private const string Folder = "Assets/Art/Logos/";
        private const string PrefLogo = "SCTelemetry.Logo";
        public const string ProductName = "SC Telemetry";
        public const string AndroidId = "com.sctelemetry.dashboard";

        static AppBranding()
        {
            EditorApplication.delayCall += () =>
            {
                var current = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
                if (current == null || current.All(t => t == null))
                    Apply(EditorPrefs.GetString(PrefLogo, "a"), quiet: true);
            };
        }

        [MenuItem("SC Telemetry/Logo/A · Retícula HUD", priority = 200)] private static void UseA() => Apply("a");
        [MenuItem("SC Telemetry/Logo/B · Indicador", priority = 201)] private static void UseB() => Apply("b");
        [MenuItem("SC Telemetry/Logo/C · Gráfica", priority = 202)] private static void UseC() => Apply("c");

        public static void Apply(string logo, bool quiet = false)
        {
            var full = Load($"logo_{logo}.png");
            var fg = Load($"logo_{logo}_fg.png");
            var bg = Load("logo_bg.png");
            if (full == null)
            {
                Debug.LogWarning($"[Telemetry] No se encuentra {Folder}logo_{logo}.png");
                return;
            }
            EditorPrefs.SetString(PrefLogo, logo);

            // Datos comunes
            PlayerSettings.companyName = ProductName;
            PlayerSettings.productName = ProductName;
            if (PlayerSettings.bundleVersion == "1.0") PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.runInBackground = true;

            // Icono por defecto (Windows y cualquier plataforma sin icono propio)
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { full }, IconKind.Any);

            // Windows: ventana redimensionable (cómodo en un segundo monitor)
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.visibleInBackground = true;

            // Android: horizontal, identificador e iconos (adaptativo = fondo + figura; redondo y clásico = icono completo)
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AndroidId);
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            foreach (var kind in PlayerSettings.GetSupportedIconKinds(NamedBuildTarget.Android))
            {
                var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
                foreach (var icon in icons)
                {
                    if (icon.maxLayerCount >= 2 && fg != null && bg != null) icon.SetTextures(bg, fg);
                    else icon.SetTextures(full);
                }
                PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
            }

            AssetDatabase.SaveAssets();
            if (!quiet) Debug.Log($"[Telemetry] Logo {logo.ToUpperInvariant()} aplicado: icono de Windows y Android, nombre «{ProductName}».");
        }

        private static Texture2D Load(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + file);
    }

    /// <summary>Importa los logos sin compresión ni mipmaps y con transparencia correcta.</summary>
    internal sealed class LogoImporter : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Art/Logos/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.maxTextureSize = 1024;
        }
    }
}
