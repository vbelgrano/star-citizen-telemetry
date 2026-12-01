using System;
using System.IO;

namespace SCTelemetry.Telemetry.Ships
{
    /// <summary>Malla de holograma. Ejes de la nave: x hacia la proa, y a babor, z arriba (metros).</summary>
    public sealed class HoloMesh
    {
        public float[] Vertices;  // x, y, z seguidos
        public int[] Triangles;   // 3 índices por triángulo
        public int[] Edges;       // 2 índices por arista, ordenadas por nivel de detalle
        public int Level1Edges, Level2Edges;
        public float[] Bounds;    // min x, y, z, max x, y, z
    }

    /// <summary>
    /// Lee ficheros .holo (formato SCH2 v2). Son datos de fuera:
    /// se rechaza cualquier longitud, índice o nivel que no cuadre.
    /// </summary>
    public static class HoloReader
    {
        private const int HeaderBytes = 60;
        public const int MaxFileBytes = 32 * 1024 * 1024;

        public static HoloMesh Read(byte[] data)
        {
            if (data == null || data.Length < HeaderBytes || data.Length > MaxFileBytes) throw Bad("tamaño");
            using (var r = new BinaryReader(new MemoryStream(data, false)))
            {
                if (r.ReadByte() != 'S' || r.ReadByte() != 'C' || r.ReadByte() != 'H' || r.ReadByte() != '2') throw Bad("cabecera");
                if (r.ReadUInt16() != 2 || r.ReadUInt16() != HeaderBytes) throw Bad("versión");
                r.ReadUInt32(); // flags
                long vertices = r.ReadUInt32(), triangles = r.ReadUInt32(), edges = r.ReadUInt32();
                long level1 = r.ReadUInt32(), level2 = r.ReadUInt32();
                r.ReadSingle(); // eslora
                var bounds = new float[6];
                for (int i = 0; i < 6; i++) bounds[i] = Finite(r.ReadSingle());

                int indexBytes = vertices < 65536 ? 2 : 4;
                if (vertices <= 0 || vertices > MaxFileBytes / 12 || triangles > MaxFileBytes / 6 || edges > MaxFileBytes / 4)
                    throw Bad("contadores");
                if (HeaderBytes + 12 * vertices + indexBytes * (3 * triangles + 2 * edges) != data.Length) throw Bad("longitud");
                if (level1 > level2 || level2 > edges) throw Bad("niveles");

                var mesh = new HoloMesh
                {
                    Vertices = new float[vertices * 3],
                    Triangles = new int[triangles * 3],
                    Edges = new int[edges * 2],
                    Level1Edges = (int)level1,
                    Level2Edges = (int)level2,
                    Bounds = bounds,
                };
                for (int i = 0; i < mesh.Vertices.Length; i++) mesh.Vertices[i] = Finite(r.ReadSingle());
                ReadIndices(r, mesh.Triangles, indexBytes, vertices);
                ReadIndices(r, mesh.Edges, indexBytes, vertices);
                return mesh;
            }
        }

        private static void ReadIndices(BinaryReader r, int[] into, int indexBytes, long vertexCount)
        {
            for (int i = 0; i < into.Length; i++)
            {
                long index = indexBytes == 2 ? r.ReadUInt16() : r.ReadUInt32();
                if (index >= vertexCount) throw Bad("índice");
                into[i] = (int)index;
            }
        }

        private static float Finite(float v) => float.IsNaN(v) || float.IsInfinity(v) ? throw Bad("número") : v;

        private static InvalidDataException Bad(string what) => new InvalidDataException($"Holograma no válido ({what}).");
    }
}
