using System;
using System.IO;
using System.Linq;
using SCTelemetry.Telemetry.Ships;
using SCTelemetry.UI.Ships;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SCTelemetry.Core.Editor
{
    /// <summary>
    /// Permite arrastrar una imagen a la ficha de una nave. No guarda la referencia (iría dentro de las builds): copia la
    /// imagen como PNG a la carpeta que lee la app y apunta su nombre en la ficha.
    /// </summary>
    [CustomEditor(typeof(ShipData))]
    public sealed class ShipDataEditor : UnityEditor.Editor
    {
        private const int MaxSize = 512;
        private Texture2D _preview;
        private string _previewKey;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var ship = (ShipData)target;

            HoloSection(ship);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Imagen", EditorStyles.boldLabel);
            var dropped = EditorGUILayout.ObjectField("Arrastra aquí sprite o imagen", null, typeof(Object), false);
            if (dropped is Sprite sprite) Assign(ship, sprite.texture, sprite.textureRect);
            else if (dropped is Texture2D texture) Assign(ship, texture, new Rect(0, 0, texture.width, texture.height));
            else if (dropped != null) Debug.LogWarning($"{dropped.name} no es una imagen ni un sprite.");

            var preview = Preview(ship.imageName);
            if (preview == null)
            {
                EditorGUILayout.HelpBox("Sin imagen en la carpeta de la app.", MessageType.Info);
            }
            else
            {
                var rect = GUILayoutUtility.GetRect(200, 200, GUILayout.ExpandWidth(true));
                GUI.DrawTexture(rect, preview, ScaleMode.ScaleToFit);
            }
            if (GUILayout.Button("Abrir la carpeta de imágenes"))
            {
                Directory.CreateDirectory(ShipCatalog.ImageFolder);
                EditorUtility.RevealInFinder(ShipCatalog.ImageFolder);
            }
        }

        /// <summary>Los .holo están fuera del proyecto: se eligen de la lista, con el explorador o arrastrándolos aquí.</summary>
        private void HoloSection(ShipData ship)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Holograma 3D", EditorStyles.boldLabel);

            var names = Directory.Exists(HoloRenderer.Folder)
                ? Directory.GetFiles(HoloRenderer.Folder, "*.holo").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n).ToList()
                : new System.Collections.Generic.List<string>();
            names.Insert(0, "(ninguno)");
            int current = string.IsNullOrEmpty(ship.holoName) ? 0 : names.IndexOf(ship.holoName);
            int chosen = EditorGUILayout.Popup("Elegir", current, names.ToArray());
            if (chosen != current && chosen >= 0) SetHolo(ship, chosen == 0 ? "" : names[chosen]);
            if (current < 0) EditorGUILayout.HelpBox($"No está {ship.holoName}.holo en tu carpeta.", MessageType.Warning);

            var area = GUILayoutUtility.GetRect(0, 40, GUILayout.ExpandWidth(true));
            GUI.Box(area, "Arrastra aquí un fichero .holo", EditorStyles.helpBox);
            var e = Event.current;
            if ((e.type == EventType.DragUpdated || e.type == EventType.DragPerform) && area.Contains(e.mousePosition))
            {
                var path = DragAndDrop.paths.FirstOrDefault(IsHolo);
                DragAndDrop.visualMode = path != null ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                if (e.type == EventType.DragPerform && path != null)
                {
                    DragAndDrop.AcceptDrag();
                    ImportHolo(ship, path);
                }
                e.Use();
            }

            if (GUILayout.Button("Buscar un fichero .holo…"))
            {
                var path = EditorUtility.OpenFilePanel("Holograma de la nave", HoloRenderer.Folder, "holo");
                if (!string.IsNullOrEmpty(path)) ImportHolo(ship, path);
                GUIUtility.ExitGUI();
            }
        }

        private static bool IsHolo(string path) => path.EndsWith(".holo", StringComparison.OrdinalIgnoreCase);

        /// <summary>Comprueba el fichero, lo copia a la carpeta de la app si viene de fuera y lo apunta en la ficha.</summary>
        private void ImportHolo(ShipData ship, string source)
        {
            try
            {
                if (!IsHolo(source)) throw new InvalidDataException("No es un fichero .holo.");
                if (new FileInfo(source).Length > HoloReader.MaxFileBytes) throw new InvalidDataException("Demasiado grande.");
                HoloReader.Read(File.ReadAllBytes(source));

                Directory.CreateDirectory(HoloRenderer.Folder);
                var name = Path.GetFileNameWithoutExtension(source);
                var dest = Path.Combine(HoloRenderer.Folder, name + ".holo");
                if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(dest) && !EditorUtility.DisplayDialog("Holograma", $"Ya hay un {name}.holo. ¿Sustituirlo?", "Sustituir", "Cancelar"))
                        return;
                    File.Copy(source, dest, true);
                }
                SetHolo(ship, name);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"No se pudo usar {source}: {ex.Message}");
            }
        }

        private static void SetHolo(ShipData ship, string name)
        {
            Undo.RecordObject(ship, "Asignar holograma de nave");
            ship.holoName = name;
            EditorUtility.SetDirty(ship);
        }

        private void Assign(ShipData ship, Texture2D source, Rect area)
        {
            Directory.CreateDirectory(ShipCatalog.ImageFolder);
            File.WriteAllBytes(Path.Combine(ShipCatalog.ImageFolder, ship.name + ".png"), ToPng(source, area));
            Undo.RecordObject(ship, "Asignar imagen de nave");
            ship.imageName = ship.name;
            EditorUtility.SetDirty(ship);
            _previewKey = null;
        }

        /// <summary>Copia por GPU: vale aunque la textura importada esté comprimida o no sea legible.</summary>
        private static byte[] ToPng(Texture2D source, Rect area)
        {
            float scale = Mathf.Min(1f, MaxSize / Mathf.Max(area.width, area.height));
            int w = Mathf.Max(1, Mathf.RoundToInt(area.width * scale));
            int h = Mathf.Max(1, Mathf.RoundToInt(area.height * scale));
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                // Solo la zona del sprite (puede ser parte de una hoja)
                var size = new Vector2(area.width / source.width, area.height / source.height);
                var offset = new Vector2(area.x / source.width, area.y / source.height);
                Graphics.Blit(source, rt, size, offset);
                RenderTexture.active = rt;
                copy.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                copy.Apply();
                return copy.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                DestroyImmediate(copy);
            }
        }

        private Texture2D Preview(string imageName)
        {
            if (string.IsNullOrEmpty(imageName)) return null;
            var path = Path.Combine(ShipCatalog.ImageFolder, imageName + ".png");
            if (!File.Exists(path)) path = Path.ChangeExtension(path, ".jpg");
            if (!File.Exists(path)) return null;
            var key = path + File.GetLastWriteTimeUtc(path).Ticks;
            if (key == _previewKey && _preview != null) return _preview;
            if (_preview != null) DestroyImmediate(_preview);
            _preview = new Texture2D(2, 2);
            _preview.LoadImage(File.ReadAllBytes(path));
            _previewKey = key;
            return _preview;
        }

        private void OnDisable()
        {
            if (_preview != null) DestroyImmediate(_preview);
        }
    }
}
