using System;
using System.Collections.Generic;
using System.IO;
using SCTelemetry.Telemetry.Ships;
using UnityEngine;
using UnityEngine.Rendering;

namespace SCTelemetry.UI.Ships
{
    /// <summary>
    /// Dibuja un holograma girando en una RenderTexture. Los .holo los pone cada usuario en &lt;datos de la app&gt;/ships/holo.
    /// </summary>
    public sealed class HoloRenderer : IDisposable
    {
        private const float TiltDegrees = 28f;
        private const int DetailMinHeight = 320;
        private static readonly Dictionary<string, Model> Models = new Dictionary<string, Model>();
        private static Material _material;

        private sealed class Model
        {
            public Mesh Mesh;       // submallas: 0 = triángulos, 1 = aristas principales, 2 = con detalle
            public Vector3 Center;
            public float Radius;    // en el plano horizontal, para que quepa en cualquier giro
            public float HalfHeight;
        }

        private readonly CommandBuffer _commands = new CommandBuffer { name = "ShipHolo" };
        private Model _model;

        public RenderTexture Texture { get; private set; }
        public bool HasModel => _model != null;

        /// <summary>
        /// En el editor, Assets/Art/Ships/holo si existe; en las builds, la carpeta del usuario, para
        /// que nunca viajen dentro de lo que se publica.
        /// </summary>
        public static string Folder
        {
            get
            {
#if UNITY_EDITOR
                var local = Path.Combine(Application.dataPath, "Art", "Ships", "holo");
                if (Directory.Exists(local)) return local;
#endif
                return Path.Combine(ShipCatalog.ImageFolder, "holo");
            }
        }

        /// <summary>Carga el holograma; false si no está o no se puede usar.</summary>
        public bool Load(string holoName)
        {
            _model = null;
            if (string.IsNullOrEmpty(holoName)) return false;
            if (_material == null)
            {
                var shader = Resources.Load<Shader>("Shaders/ShipHolo");
                if (shader == null || !shader.isSupported) return false;
                _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (Models.TryGetValue(holoName, out _model) && _model.Mesh != null) return true;
            _model = null;

            var path = Path.Combine(Folder, holoName + ".holo");
            try
            {
                byte[] data;
                if (File.Exists(path) && new FileInfo(path).Length <= HoloReader.MaxFileBytes)
                    data = File.ReadAllBytes(path);
                else
                {
                    var packed = Resources.Load<TextAsset>("ShipFiles/holo/" + holoName); // builds de uso personal
                    if (packed == null) return false;
                    data = packed.bytes;
                }
                _model = Models[holoName] = Build(HoloReader.Read(data));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"No se pudo cargar {path}: {e.Message}");
                return false;
            }
        }

        private static Model Build(HoloMesh holo)
        {
            // Nave (x proa, y babor, z arriba) → Unity (x estribor, y arriba, z proa)
            var vertices = new Vector3[holo.Vertices.Length / 3];
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = new Vector3(-holo.Vertices[i * 3 + 1], holo.Vertices[i * 3 + 2], holo.Vertices[i * 3]);

            // Niveles 1 y 2: el 3 (todas las aristas) emborrona a estos tamaños
            var main = new int[holo.Level1Edges * 2];
            Array.Copy(holo.Edges, main, main.Length);
            var detail = new int[holo.Level2Edges * 2];
            Array.Copy(holo.Edges, detail, detail.Length);

            var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.subMeshCount = 3;
            mesh.SetIndices(holo.Triangles, MeshTopology.Triangles, 0);
            mesh.SetIndices(main, MeshTopology.Lines, 1);
            mesh.SetIndices(detail, MeshTopology.Lines, 2);
            mesh.RecalculateBounds();

            var center = mesh.bounds.center;
            float radius = 0.1f;
            foreach (var v in vertices)
                radius = Mathf.Max(radius, new Vector2(v.x - center.x, v.z - center.z).magnitude);
            mesh.UploadMeshData(true);
            return new Model { Mesh = mesh, Center = center, Radius = radius, HalfHeight = mesh.bounds.extents.y };
        }

        /// <param name="tiltDegrees">Inclinación de la cámara: 28 = vista de tres cuartos; 90 = desde arriba, proa arriba.</param>
        /// <param name="colors">Colores propios (_Fill, _Lit, _Rim, _Line) o null para los del shader.</param>
        public void Render(int width, int height, float yawDegrees, float tiltDegrees = TiltDegrees, MaterialPropertyBlock colors = null)
        {
            if (_model == null || width < 8 || height < 8) return;
            if (Texture == null || Texture.width != width || Texture.height != height)
            {
                ReleaseTexture();
                Texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8, name = "ShipHolo" };
            }

            float tilt = tiltDegrees * Mathf.Deg2Rad;
            float vertical = _model.Radius * Mathf.Sin(tilt) + _model.HalfHeight * Mathf.Cos(tilt);
            float halfHeight = Mathf.Max(vertical, _model.Radius * height / width) * 1.04f;
            float halfWidth = halfHeight * width / height;
            float distance = (_model.Radius + _model.HalfHeight) * 3f;

            var rotation = Quaternion.Euler(tiltDegrees, 0f, 0f);
            var camera = Matrix4x4.TRS(rotation * new Vector3(0f, 0f, -distance), rotation, Vector3.one);
            var view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * camera.inverse;
            var projection = Matrix4x4.Ortho(-halfWidth, halfWidth, -halfHeight, halfHeight, 0.1f, distance * 2f);
            var model = Matrix4x4.Rotate(Quaternion.Euler(0f, yawDegrees, 0f)) * Matrix4x4.Translate(-_model.Center);

            _commands.Clear();
            _commands.SetRenderTarget(Texture);
            _commands.ClearRenderTarget(true, true, Color.clear);
            _commands.SetViewProjectionMatrices(view, projection);
            _commands.DrawMesh(_model.Mesh, model, _material, 0, 0, colors);
            // En pequeño, solo las aristas principales: con todas se vuelve una mancha
            _commands.DrawMesh(_model.Mesh, model, _material, height < DetailMinHeight ? 1 : 2, 1, colors);
            Graphics.ExecuteCommandBuffer(_commands);
        }

        private void ReleaseTexture()
        {
            if (Texture == null) return;
            Texture.Release();
            UnityEngine.Object.Destroy(Texture);
            Texture = null;
        }

        public void Dispose()
        {
            ReleaseTexture();
            _commands.Release();
        }
    }
}
