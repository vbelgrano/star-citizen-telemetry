using System;
using NUnit.Framework;
using SCTelemetry.Telemetry;

namespace SCTelemetry.Tests
{
    public class LogLineTests
    {
        [Test]
        public void ParsesTimestampLevelCategoryMessageAndTags()
        {
            const string raw = "<2026-11-26T21:01:14.765Z> [Notice] <Vehicle Control Flow> CVehicleMovementBase::ClearDriver: hello [Team_CGP4][Vehicle]";
            Assert.IsTrue(LogLine.TryParse(raw, out var l));
            Assert.AreEqual(new DateTime(2026, 11, 26, 21, 1, 14, 765, DateTimeKind.Utc), l.Timestamp);
            Assert.AreEqual(DateTimeKind.Utc, l.Timestamp.Kind);
            Assert.AreEqual("Notice", l.Level);
            Assert.AreEqual("Vehicle Control Flow", l.Category);
            Assert.AreEqual("CVehicleMovementBase::ClearDriver: hello", l.Message);
            Assert.AreEqual("[Team_CGP4][Vehicle]", l.Tags);
            Assert.IsFalse(l.IsBare);
        }

        [Test]
        public void HandlesNestedAngleBracketsInCategory()
        {
            const string raw = "<2026-11-26T20:00:00.000Z> [Notice] <CEntityComponentSpawnClosetManager::HandleComponentEvent::<lambda_2>> body text";
            Assert.IsTrue(LogLine.TryParse(raw, out var l));
            Assert.AreEqual("CEntityComponentSpawnClosetManager::HandleComponentEvent::<lambda_2>", l.Category);
            Assert.AreEqual("body text", l.Message);
        }

        [Test]
        public void BareLinesHaveNoLevelOrCategory()
        {
            Assert.IsTrue(LogLine.TryParse("<2026-11-28T18:49:19.251Z> Log started on Sat Nov 28 18:49:19 2026", out var l));
            Assert.IsTrue(l.IsBare);
            Assert.IsFalse(l.IsIndented);
            Assert.AreEqual("Log started on Sat Nov 28 18:49:19 2026", l.Message);
        }

        [Test]
        public void IndentedEchoLinesAreDetected()
        {
            Assert.IsTrue(LogLine.TryParse("<2026-09-11T22:29:19.489Z>    \"Contract Accepted:  Retake Platforms: \" [0]", out var l));
            Assert.IsTrue(l.IsBare);
            Assert.IsTrue(l.IsIndented);
        }

        [Test]
        public void LevelOnlyLinesKeepRestAsMessage()
        {
            Assert.IsTrue(LogLine.TryParse("<2026-11-26T20:41:56.061Z> [CSessionManager::OnClientSpawned] Spawned!", out var l));
            Assert.AreEqual("CSessionManager::OnClientSpawned", l.Level);
            Assert.IsNull(l.Category);
            Assert.AreEqual("Spawned!", l.Message);
        }

        [TestCase("")]
        [TestCase(null)]
        [TestCase("[PSOCacheGen] 17 duplicated entries")]
        [TestCase(" Size:[27] State:[state: eBS_BatchCompletion]")]
        [TestCase("<not a date> [Notice] <X> y")]
        public void RejectsLinesWithoutTimestamp(string raw)
        {
            Assert.IsFalse(LogLine.TryParse(raw, out _));
        }
    }

    public class VehicleRefTests
    {
        [TestCase("RSI_Galaxy_939514380714", "RSI_Galaxy", "RSI", "Galaxy")]
        [TestCase("RSI_Constellation_Mk5_Centaurus_880931851710", "RSI_Constellation_Mk5_Centaurus", "RSI", "Constellation Mk5 Centaurus")]
        [TestCase("DRAK_Golem_Teach_955546703108", "DRAK_Golem_Teach", "DRAK", "Golem Teach")]
        [TestCase("GRIN_UTV", "GRIN_UTV", "GRIN", "UTV")]
        public void ParsesClassManufacturerAndModel(string entity, string cls, string mfr, string model)
        {
            var v = VehicleRef.Parse(entity, "123");
            Assert.AreEqual(cls, v.ClassName);
            Assert.AreEqual(mfr, v.ManufacturerCode);
            Assert.AreEqual(model, v.ModelName);
            Assert.AreEqual(123, v.EntityId);
        }

        [Test]
        public void KnownManufacturerHasReadableName()
        {
            Assert.AreEqual("Drake Interplanetary", VehicleRef.Parse("DRAK_Cutlass_Black_1", "1").ManufacturerName);
        }
    }
}
