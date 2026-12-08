using System.Collections.Generic;
using NUnit.Framework;
using SCTelemetry.Telemetry.State;

namespace SCTelemetry.Tests
{
    public class AlertSoundSchedulerTests
    {
        private static List<ActiveAlert> A(params (string key, AlertLevel level)[] items)
        {
            var l = new List<ActiveAlert>();
            foreach (var (k, lv) in items) l.Add(new ActiveAlert(k, k, lv, "vuelo"));
            return l;
        }

        [Test]
        public void LowAltitude_SoftEvery5s_DoubleEvery2_5sWhenCritical()
        {
            var s = new AlertSoundScheduler();
            var warn = A(("lowalt", AlertLevel.Warning));
            Assert.AreEqual(AlertSound.Soft, s.Update(warn, 0).sound, "Suena al aparecer");
            Assert.AreEqual(AlertSound.None, s.Update(warn, 2).sound);
            Assert.AreEqual(AlertSound.None, s.Update(warn, 4.9).sound);
            Assert.AreEqual(AlertSound.Soft, s.Update(warn, 5.1).sound, "Se repite a los 5 s");

            var crit = A(("lowalt", AlertLevel.Critical));
            Assert.AreEqual(AlertSound.Double, s.Update(crit, 6.2).sound, "Al empeorar suena ya");
            Assert.AreEqual(AlertSound.None, s.Update(crit, 8).sound);
            Assert.AreEqual(AlertSound.Double, s.Update(crit, 8.8).sound, "Repite cada 2,5 s");
        }

        [Test]
        public void OnceOnly_WhenRepeatIsZero()
        {
            var s = new AlertSoundScheduler();
            var thirst = A(("thirst", AlertLevel.Warning));
            Assert.AreEqual(AlertSound.Soft, s.Update(thirst, 0).sound);
            for (int t = 1; t < 1000; t += 37) Assert.AreEqual(AlertSound.None, s.Update(thirst, t).sound);
        }

        [Test]
        public void ClearedAlert_SoundsAgainWhenItReturns()
        {
            var s = new AlertSoundScheduler();
            Assert.AreEqual(AlertSound.Soft, s.Update(A(("thirst", AlertLevel.Warning)), 0).sound);
            s.Update(A(), 10);
            Assert.AreEqual(AlertSound.Soft, s.Update(A(("thirst", AlertLevel.Warning)), 20).sound);
        }

        [Test]
        public void MostSevereWins_AndMinGapIsRespected()
        {
            var s = new AlertSoundScheduler();
            var both = A(("thirst", AlertLevel.Warning), ("o2", AlertLevel.Critical));
            var first = s.Update(both, 0);
            Assert.AreEqual("o2", first.key);
            Assert.AreEqual(AlertSound.Critical, first.sound);
            Assert.AreEqual(AlertSound.None, s.Update(both, 0.5).sound, "Separación mínima");
            var second = s.Update(both, 1.0);
            Assert.AreEqual("thirst", second.key, "Después suena el pendiente");
        }

        [Test]
        public void MutedCategory_AndDisabled()
        {
            var s = new AlertSoundScheduler();
            s.MutedCategories.Add(AlertSoundScheduler.CatAltitude);
            Assert.AreEqual(AlertSound.None, s.Update(A(("lowalt", AlertLevel.Critical)), 0).sound);
            s.Enabled = false;
            Assert.AreEqual(AlertSound.None, s.Update(A(("o2", AlertLevel.Critical)), 5).sound);
            Assert.IsFalse(s.TryEvent(10));
        }

        [Test]
        public void AnnunciatorPrefixProfile_AndMissileOverride()
        {
            var s = new AlertSoundScheduler();
            Assert.AreEqual(AlertSoundScheduler.CatAnnunciators, s.ProfileFor("ann-COOL").Category);
            Assert.AreEqual(9, s.ProfileFor("ann-MISL").Priority);
            Assert.AreEqual(AlertSound.Missile, s.Update(A(("ann-MISL", AlertLevel.Warning)), 0).sound, "Misil: alarma propia");
            Assert.AreEqual(AlertSound.Missile, s.Update(A(("ann-MISL", AlertLevel.Critical)), 1).sound, "Al empeorar suena ya");
            Assert.AreEqual(AlertSound.Missile, s.Update(A(("ann-MISL", AlertLevel.Critical)), 3.1).sound, "Misil: cada 2 s");

            var radar = new AlertSoundScheduler();
            Assert.AreEqual(AlertSound.Danger, radar.Update(A(("ann-RADR", AlertLevel.Warning)), 0).sound, "Radar: sirena");
            Assert.AreEqual(AlertSound.None, radar.Update(A(("ann-RADR", AlertLevel.Warning)), 3).sound);
            Assert.AreEqual(AlertSound.Danger, radar.Update(A(("ann-RADR", AlertLevel.Warning)), 6.1).sound, "Se repite a los 6 s");
        }

        [Test]
        public void SilentWarningProfiles()
        {
            var s = new AlertSoundScheduler();
            Assert.AreEqual(AlertSound.None, s.Update(A(("g", AlertLevel.Warning)), 0).sound, "G en ámbar no suena");
            Assert.AreEqual(AlertSound.Soft, s.Update(A(("g", AlertLevel.Critical)), 1).sound);
        }
    }
}
