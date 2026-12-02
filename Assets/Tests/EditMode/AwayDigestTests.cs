using System;
using System.Collections.Generic;
using NUnit.Framework;
using SCTelemetry.Telemetry.State;

namespace SCTelemetry.Tests
{
    public class AwayDigestTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);

        private static TimelineEntry E(int min, TimelineCategory c, string text, bool important = false, bool hist = false) =>
            new TimelineEntry(T0.AddMinutes(min), c, text, null, hist, important);

        [Test]
        public void OnlyRecentImportantEntries_Grouped_AndInjuriesCounted()
        {
            var tl = new List<TimelineEntry>
            {
                E(1, TimelineCategory.Combat, "Has muerto", true),          // antes de salir: no cuenta
                E(6, TimelineCategory.Combat, "Has muerto", true),
                E(7, TimelineCategory.Combat, "Has muerto", true),
                E(8, TimelineCategory.Mission, "Contrato completado: X", true),
                E(9, TimelineCategory.Combat, "Lesión grave: cabeza"),
                E(10, TimelineCategory.Combat, "Lesión leve: brazo"),
                E(11, TimelineCategory.Location, "Ubicación: Lorville"),   // no importante: se omite
                E(12, TimelineCategory.Mission, "Del histórico", true, hist: true),
            };
            var lines = AwayDigest.Build(tl, T0.AddMinutes(5));
            CollectionAssert.AreEqual(new[] { "Has muerto (×2)", "Contrato completado: X", "Lesiones nuevas: 2" }, lines);
        }

        [Test]
        public void NothingNew_GivesNoLines()
        {
            Assert.IsEmpty(AwayDigest.Build(new List<TimelineEntry> { E(1, TimelineCategory.System, "x") }, T0.AddMinutes(5)));
            Assert.IsEmpty(AwayDigest.Build(null, T0));
        }

        [Test]
        public void MaxLines_IsRespected()
        {
            var tl = new List<TimelineEntry>();
            for (int i = 0; i < 10; i++) tl.Add(E(10 + i, TimelineCategory.Mission, "Evento " + i, true));
            Assert.AreEqual(3, AwayDigest.Build(tl, T0, max: 3).Count);
        }
    }
}
