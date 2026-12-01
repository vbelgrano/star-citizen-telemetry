using System.IO;
using NUnit.Framework;
using SCTelemetry.Telemetry.Ships;

namespace SCTelemetry.Tests
{
    public class HoloReaderTests
    {
        /// <summary>Un triángulo con sus tres aristas.</summary>
        private static byte[] Triangle(ushort lastIndex = 2, uint level1 = 3, string magic = "SCH2")
        {
            var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms))
            {
                foreach (var c in magic) w.Write((byte)c);
                w.Write((ushort)2); w.Write((ushort)60); w.Write(0u);
                w.Write(3u); w.Write(1u); w.Write(3u); w.Write(level1); w.Write(3u);
                w.Write(1f);
                foreach (var v in new[] { 0f, 0f, 0f, 1f, 1f, 0f }) w.Write(v);
                foreach (var v in new[] { 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f }) w.Write(v);
                foreach (var i in new ushort[] { 0, 1, 2 }) w.Write(i);
                foreach (var i in new ushort[] { 0, 1, 1, 2, 2, 0 }) w.Write(i == 2 ? lastIndex : i);
            }
            return ms.ToArray();
        }

        [Test]
        public void ReadsTriangle()
        {
            var m = HoloReader.Read(Triangle());
            Assert.AreEqual(9, m.Vertices.Length);
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, m.Triangles);
            CollectionAssert.AreEqual(new[] { 0, 1, 1, 2, 2, 0 }, m.Edges);
            Assert.AreEqual(3, m.Level2Edges);
            Assert.AreEqual(1f, m.Bounds[3]);
        }

        [Test]
        public void RejectsBrokenFiles()
        {
            Assert.Throws<InvalidDataException>(() => HoloReader.Read(null));
            Assert.Throws<InvalidDataException>(() => HoloReader.Read(Triangle(magic: "NOPE")));
            Assert.Throws<InvalidDataException>(() => HoloReader.Read(Triangle(lastIndex: 3)));
            Assert.Throws<InvalidDataException>(() => HoloReader.Read(Triangle(level1: 4)));
            var cut = Triangle();
            System.Array.Resize(ref cut, cut.Length - 1);
            Assert.Throws<InvalidDataException>(() => HoloReader.Read(cut));
        }
    }
}
