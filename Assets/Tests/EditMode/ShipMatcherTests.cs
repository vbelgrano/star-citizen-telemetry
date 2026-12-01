using NUnit.Framework;
using SCTelemetry.Telemetry.Ships;

namespace SCTelemetry.Tests
{
    public class ShipMatcherTests
    {
        private static readonly string[][] Ships =
        {
            new[] { "RSI_Constellation" },
            new[] { "RSI_Constellation_Mk5_Centaurus" },
            new[] { "ANVL_Hornet_F7C", "ANVL_Hornet" },
            new[] { "AEGS_Sabre" },
        };

        private static string[] Find(string className) => ShipMatcher.FindBest(Ships, s => s, className);

        [Test]
        public void LongestPrefixWins() => Assert.AreSame(Ships[1], Find("RSI_Constellation_Mk5_Centaurus"));

        [Test]
        public void VariantWithoutOwnEntryUsesBaseModel() => Assert.AreSame(Ships[0], Find("RSI_Constellation_Andromeda_GS"));

        [Test]
        public void MatchIgnoresCaseAndAcceptsExtraPrefixes()
        {
            Assert.AreSame(Ships[2], Find("anvl_hornet_f7c_mk2"));
            Assert.AreSame(Ships[2], Find("ANVL_Hornet_F7CM_Mk2"));
        }

        [Test]
        public void OnlyCutsAtUnderscores() => Assert.IsNull(Find("AEGS_Sabretooth"));

        [Test]
        public void UnknownOrEmptyGivesNull()
        {
            Assert.IsNull(Find("RSI_Galaxy"));
            Assert.IsNull(Find(""));
            Assert.IsNull(Find(null));
        }
    }
}
