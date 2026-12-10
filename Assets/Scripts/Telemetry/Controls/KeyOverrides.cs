using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SCTelemetry.Telemetry.Controls
{
    /// <summary>
    /// Teclas cambiadas desde la app (sin tocar los controles del juego). Tienen prioridad sobre actionmaps.xml.
    /// Fichero de texto: acción=teclas ("v_lights=lalt+l").
    /// </summary>
    public sealed class KeyOverrides
    {
        private readonly string _path;
        private readonly Dictionary<string, string> _map = new Dictionary<string, string>(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, string> Map => _map;
        /// <summary>Cambia con cada modificación (para releer las asignaciones).</summary>
        public int Version { get; private set; }
        public string LastError { get; private set; }

        public KeyOverrides(string path)
        {
            _path = path;
            Load();
        }

        public void Set(string action, IEnumerable<string> keys)
        {
            string v = string.Join("+", keys.Select(k => k.Trim().ToLowerInvariant()).Where(k => k.Length > 0));
            if (string.IsNullOrEmpty(action) || v.Length == 0) return;
            _map[action] = v;
            Changed();
        }

        public void Remove(string action)
        {
            if (action != null && _map.Remove(action)) Changed();
        }

        private void Changed()
        {
            Version++;
            if (string.IsNullOrEmpty(_path)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                File.WriteAllLines(_path, _map.OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value));
            }
            catch (Exception ex) { LastError = "No se pudieron guardar las teclas: " + ex.Message; }
        }

        private void Load()
        {
            if (string.IsNullOrEmpty(_path) || !File.Exists(_path)) return;
            try
            {
                foreach (var line in File.ReadAllLines(_path))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0 && eq < line.Length - 1) _map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch (Exception ex) { LastError = "No se pudieron leer las teclas: " + ex.Message; }
        }
    }
}
