using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SCTelemetry.Telemetry.Sources
{
    /// <summary>Localiza el Game.log de Star Citizen (LIVE, PTU, EPTU...).</summary>
    public static class GameLogLocator
    {
        public const string GameLogFileName = "Game.log";
        public const string BackupFolderName = "logbackups";
        public const string DefaultInstallRoot = @"C:\Program Files\Roberts Space Industries\StarCitizen";

        public static readonly string[] Channels = { "LIVE", "PTU", "EPTU", "TECH-PREVIEW", "HOTFIX" };

        private const string RsiSubPath = "Roberts Space Industries/StarCitizen";

        /// <summary>
        /// Ubicaciones típicas de la instalación. En Windows, "Program Files" en varias unidades. En Linux el juego va
        /// con Wine/Proton: prefijos de Lutris (~/Games/star-citizen), del instalador de la comunidad y de Wine.
        /// </summary>
        public static IReadOnlyList<string> CandidateInstallRoots(string home, bool windows)
        {
            var list = new List<string>();
            if (windows)
            {
                list.Add(DefaultInstallRoot);
                foreach (var drive in new[] { "D", "E", "F", "G" })
                {
                    list.Add($@"{drive}:\Program Files\Roberts Space Industries\StarCitizen");
                    list.Add($@"{drive}:\Roberts Space Industries\StarCitizen");
                    list.Add($@"{drive}:\Games\Roberts Space Industries\StarCitizen");
                }
                return list;
            }
            if (string.IsNullOrEmpty(home)) return list;
            foreach (var prefix in new[] { "Games/star-citizen", "Games/StarCitizen", "Games/star-citizen-lutris", ".wine", ".local/share/lutris/prefixes/star-citizen" })
                list.Add(Path.Combine(home, prefix, "drive_c", "Program Files", RsiSubPath));
            return list;
        }

        /// <summary>Primera instalación que existe en este equipo; si no hay ninguna, la de Windows por defecto.</summary>
        public static string AutoInstallRoot
        {
            get
            {
                bool windows = Path.DirectorySeparatorChar == '\\';
                string home = Environment.GetEnvironmentVariable("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                var candidates = CandidateInstallRoots(home, windows);
                foreach (var c in candidates)
                    if (Directory.Exists(c)) return c;
                return candidates.Count > 0 ? candidates[0] : DefaultInstallRoot;
            }
        }

        /// <summary>
        /// Acepta la ruta a un Game.log, a una carpeta de canal (…\LIVE) o a la raíz (…\StarCitizen).
        /// Si viene vacía usa la ruta de instalación por defecto. Devuelve null si no encuentra nada.
        /// </summary>
        public static string Resolve(string pathOrFolder)
        {
            if (string.IsNullOrWhiteSpace(pathOrFolder))
                pathOrFolder = AutoInstallRoot;

            pathOrFolder = pathOrFolder.Trim().Trim('"');

            if (File.Exists(pathOrFolder))
                return pathOrFolder;

            if (!Directory.Exists(pathOrFolder))
                return null;

            return FindActiveLogInChannel(pathOrFolder) ?? FindLatestGameLog(pathOrFolder);
        }

        /// <summary>
        /// Log activo de una carpeta de canal. Normalmente es Game.log, pero si el juego arranca como segunda
        /// instancia (p. ej. con un PSOCacheGen del PTU en marcha) escribe en Game(1).log, Game(2).log...
        /// Se elige el más reciente por max(creación, última escritura): NTFS retrasa la fecha de escritura
        /// de los ficheros abiertos, y al recrear Game.log puede "heredar" la fecha de creación del anterior.
        /// </summary>
        public static string FindActiveLogInChannel(string channelDir)
        {
            if (string.IsNullOrEmpty(channelDir) || !Directory.Exists(channelDir)) return null;
            try
            {
                return Directory.GetFiles(channelDir, "Game*.log")
                    .Where(IsGameLogName)
                    .OrderByDescending(LastActivityUtc)
                    .FirstOrDefault();
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>"Game.log" o "Game(N).log".</summary>
        public static bool IsGameLogName(string path)
        {
            string name = Path.GetFileName(path);
            if (string.Equals(name, GameLogFileName, StringComparison.OrdinalIgnoreCase)) return true;
            if (!name.StartsWith("Game(", StringComparison.OrdinalIgnoreCase) ||
                !name.EndsWith(").log", StringComparison.OrdinalIgnoreCase)) return false;
            string n = name.Substring(5, name.Length - 10);
            return n.Length > 0 && n.All(char.IsDigit);
        }

        private static DateTime LastActivityUtc(string path)
        {
            var c = File.GetCreationTimeUtc(path);
            var w = File.GetLastWriteTimeUtc(path);
            return c > w ? c : w;
        }

        /// <summary>Entre todos los canales instalados, el log activo más reciente.</summary>
        public static string FindLatestGameLog(string installRoot = DefaultInstallRoot)
        {
            if (!Directory.Exists(installRoot)) return null;
            return Channels
                .Select(c => FindActiveLogInChannel(Path.Combine(installRoot, c)))
                .Where(p => p != null)
                .OrderByDescending(LastActivityUtc)
                .FirstOrDefault();
        }

        /// <summary>Logs de sesiones anteriores de todos los canales instalados (LIVE, PTU...).</summary>
        public static IReadOnlyList<string> FindAllBackupLogs(string installRoot = DefaultInstallRoot)
        {
            if (!Directory.Exists(installRoot)) return Array.Empty<string>();
            return Channels
                .SelectMany(c => FindBackupLogs(Path.Combine(installRoot, c)))
                .ToArray();
        }

        /// <summary>Canal de un log ("LIVE", "PTU"...): la carpeta que contiene Game.log o logbackups.</summary>
        public static string ChannelOf(string logPath)
        {
            // Separadores de Windows y Unix: la ruta puede venir del PC y procesarse en una tablet Android/iOS.
            var parts = (logPath ?? "").Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return "";
            int i = parts.Length - 2; // carpeta que contiene el fichero
            if (string.Equals(parts[i], BackupFolderName, StringComparison.OrdinalIgnoreCase)) i--;
            return i >= 0 ? parts[i] : "";
        }

        /// <summary>Logs de sesiones anteriores (carpeta logbackups junto al Game.log), del más antiguo al más nuevo.</summary>
        public static IReadOnlyList<string> FindBackupLogs(string gameLogOrChannelFolder)
        {
            string channel = File.Exists(gameLogOrChannelFolder)
                ? Path.GetDirectoryName(gameLogOrChannelFolder)
                : gameLogOrChannelFolder;
            if (string.IsNullOrEmpty(channel)) return Array.Empty<string>();

            string dir = Path.Combine(channel, BackupFolderName);
            if (!Directory.Exists(dir)) return Array.Empty<string>();

            return Directory.GetFiles(dir, "Game*.log")
                .OrderBy(File.GetLastWriteTimeUtc)
                .ToArray();
        }
    }
}
