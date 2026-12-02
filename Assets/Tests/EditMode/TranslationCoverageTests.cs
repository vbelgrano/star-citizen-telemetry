using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SCTelemetry.Telemetry.Localization;

namespace SCTelemetry.Tests
{
    /// <summary>
    /// Recorre los textos en español de la interfaz (Assets/Scripts/UI) y comprueba que tienen traducción al inglés.
    /// Solo mira literales con tilde o ñ y sin huecos de interpolación; los textos con valores dentro se prueban a mano
    /// (las plantillas están en LocTable.Templates). Antes se revisaba a mano: el 1/12/2026 faltaban seis.
    /// </summary>
    public class TranslationCoverageTests
    {
        // Nombres de idioma y similares que se dejan igual a propósito
        private static readonly HashSet<string> Exceptions = new HashSet<string>(StringComparer.Ordinal)
        {
            "Español",
        };

        private static readonly Regex Literal = new Regex(@"""((?:[^""\\]|\\.)+)""", RegexOptions.Compiled);
        private static readonly Regex Spanish = new Regex("[áéíóúñÁÉÍÓÚÑ¿¡]", RegexOptions.Compiled);
        private static readonly string[] IgnoredLines =
        {
            "Debug.Log", "LogWarning", "LogError", "Exception", "nameof(", "Resources.Load", "[Tooltip", "[Header", "[MenuItem", "[CreateAssetMenu",
            "AddToClassList", "Q(\"", "Q<", "RegisterCallback", "$\"",
        };

        private static string ProjectRoot()
        {
            var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (dir != null && !(Directory.Exists(Path.Combine(dir.FullName, "Assets")) && Directory.Exists(Path.Combine(dir.FullName, "ProjectSettings"))))
                dir = dir.Parent;
            Assert.IsNotNull(dir, "no se encuentra la carpeta del proyecto");
            return dir.FullName;
        }

        [Test]
        public void Every_spanish_ui_text_has_an_english_translation()
        {
            var ui = Path.Combine(ProjectRoot(), "Assets", "Scripts", "UI");
            var missing = new SortedSet<string>(StringComparer.Ordinal);
            int checkedCount = 0;
            var old = Loc.Language;
            Loc.Language = UiLanguage.English;
            try
            {
                foreach (var file in Directory.GetFiles(ui, "*.cs", SearchOption.AllDirectories))
                {
                    if (Path.GetFileName(file) == "TelemetryDebugOverlay.cs") continue; // herramienta de desarrollo (F1), no es la interfaz
                    foreach (var raw in File.ReadLines(file))
                    {
                        var line = raw.TrimStart();
                        if (line.StartsWith("//") || line.StartsWith("///")) continue;
                        if (IgnoredLines.Any(i => line.Contains(i))) continue;
                        foreach (Match m in Literal.Matches(line))
                        {
                            var text = m.Groups[1].Value.Replace(@"\n", "\n").Replace(@"\""", "\"");
                            if (!Spanish.IsMatch(text) || text.Contains("{") || Exceptions.Contains(text)) continue;
                            checkedCount++;
                            if (Loc.T(text) == text) missing.Add($"{Path.GetFileName(file)}: {text}");
                        }
                    }
                }
            }
            finally { Loc.Language = old; }

            Assert.Greater(checkedCount, 50, "el recorrido no ha encontrado textos: ¿ha cambiado la carpeta de la interfaz?");
            Assert.IsEmpty(missing, "Textos sin traducir (añádelos a LocTable.Exact):\n" + string.Join("\n", missing));
        }
    }
}
