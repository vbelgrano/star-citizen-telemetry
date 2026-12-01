using System.Collections.Generic;
using NUnit.Framework;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.Parsing;
using SCTelemetry.Telemetry.State;

namespace SCTelemetry.Tests
{
    /// <summary>
    /// Ingresos del comercio y premios de misión. Líneas tomadas de logs reales (sin datos personales):
    /// una venta de mercancía fallida (InvalidQuantityError) no debe contar como ingreso.
    /// </summary>
    public class BalanceTests
    {
        private GameState _s;
        private TelemetryParser _parser;

        private const string SellRequest =
            "<2026-11-30T23:52:29.534Z> [Notice] <CEntityComponentCommodityUIProvider::SendCommoditySellRequest> Sending SShopCommoditySellRequest - " +
            "playerId[1] shopId[926421751589] shopName[SCShop_Admin_lt_base_g] kioskId[926421751588] amount[2217600.000000] " +
            "resourceGUID[98aa6a70-80e7-41d7-9128-9692053d57a2] autoLoading[0] quantity[176] transactionMode[ResourceContainer] " +
            "Cargo Box Data:  [boxSize[4] | unitAmount[20]] [Team_CoreGameplayFeatures][Shops][UI]";

        private const string SellFailed =
            "<2026-11-30T23:52:29.999Z> [Error] <CEntityComponentCommodityUIProvider::RmToken_CommodityTransactionResponse> " +
            "Commodity Transaction Response Error - playerId[1] result[InvalidQuantityError] type[Selling] [Team_CoreGameplayFeatures][Shops]";

        [SetUp]
        public void SetUp()
        {
            _s = new GameState();
            _parser = TelemetryParser.CreateDefault();
        }

        private void Log(params string[] lines)
        {
            var events = new List<TelemetryEvent>();
            foreach (var l in lines) _parser.ParseLine(l, events);
            _parser.Flush(events);
            foreach (var e in events) _s.Apply(e);
        }

        [Test]
        public void SellRequest_CountsAsEarned_UntilItFails()
        {
            Log(SellRequest);
            Assert.AreEqual(2217600, _s.Earned, 0.5);

            Log(SellFailed);
            Assert.AreEqual(0, _s.Earned, 0.5, "la venta rechazada no es un ingreso");
        }

        [Test]
        public void RepeatedFailedSells_DoNotInflateEarned()
        {
            for (int i = 0; i < 5; i++) Log(SellRequest, SellFailed);
            Assert.AreEqual(0, _s.Earned, 0.5);
            Assert.AreEqual(0, _s.ScuSold, 0.001);
        }

        [Test]
        public void Reward_IsCountedApartFromTrading()
        {
            Log("<2026-11-13T01:17:48.341Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Awarded 21875 aUEC: \" [127] to queue. " +
                "New queue size: 5, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]");
            Assert.AreEqual(21875, _s.AwardsEarned, 0.5);
            Assert.AreEqual(0, _s.Earned, 0.5);
        }

        [TestCase("Awarded 21875 aUEC", 21875)]
        [TestCase("Awarded 1,250,000 aUEC", 1250000)]
        public void TryParseReward_ReadsTheAmount(string title, double expected)
        {
            Assert.IsTrue(NotificationClassifier.TryParseReward(title, out var amount));
            Assert.AreEqual(expected, amount, 0.5);
        }

        [TestCase("Contract Complete")]
        [TestCase("Awarded 0 aUEC")]
        [TestCase("Transaction Complete")]
        public void TryParseReward_IgnoresOtherNotices(string title)
        {
            Assert.IsFalse(NotificationClassifier.TryParseReward(title, out _));
        }
    }
}
