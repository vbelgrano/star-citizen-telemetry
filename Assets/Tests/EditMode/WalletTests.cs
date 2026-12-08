using System;
using System.IO;
using NUnit.Framework;
using SCTelemetry.Telemetry.History;
using SCTelemetry.Telemetry.State;

namespace SCTelemetry.Tests
{
    public class WalletTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);

        [TestCase("DRAK_Vulture", true)]
        [TestCase("ARGO_MPUV_1T", true)]
        [TestCase("BEHR_LaserCannon_S5", true)]
        [TestCase("QDRV_RACO_S01_Zephyr_SCItem", true)]
        [TestCase("Cargo_ShipMining_Pod_Golem", true)]
        [TestCase("behr_rifle_ballistic_01_black02", false)]
        [TestCase("grin_multitool_01", false)]
        [TestCase("MISL_S02_IR_NOVP_Rattler", false)]
        [TestCase("Food_burrito_01_beef_a", false)]
        public void PurchaseKind_SeparatesShipsAndShipEquipment(string item, bool investment)
        {
            Assert.AreEqual(investment, PurchaseKind.IsInvestment(item));
        }

        [Test]
        public void Summary_KeepsInvestmentsOutOfTheLoggedBalance()
        {
            string Buy(string time, string item, int price) =>
                $"<2026-11-01T{time}.000Z> [Notice] <CEntityComponentShoppingProvider::SendStandardItemBuyRequest> Sending SShopBuyRequest - " +
                $"playerId[1] shopId[2] shopName[SCShop_X] kioskId[3] client_price[{price}.000000] itemClassGUID[x] itemName[{item}] quantity[1] currencyType[UEC] [Team_CoreGameplayFeatures][Shops][UI]";

            var s = SessionSummarizer.FromLines(new[] { Buy("10:00:00", "DRAK_Vulture", 2000000), Buy("11:00:00", "Food_burrito", 100) });
            Assert.AreEqual(2000100, s.Spent, 1e-6);
            Assert.AreEqual(2000000, s.Invested, 1e-6);
            Assert.AreEqual(-100, s.Net, 1e-6);
        }

        [Test]
        public void Ledger_KeepsFirstAndLastBalance_AndSurvivesRestart()
        {
            string path = Path.Combine(Path.GetTempPath(), "SCTelemetryWallet_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                var a = new WalletLedger(path);
                a.Record(T0, 0, T0);                       // cargando: no cuenta
                a.Record(T0, 100000, T0.AddMinutes(5));
                a.Record(T0, 150000, T0.AddMinutes(30));
                a.Record(T0, 150000, T0.AddHours(1).AddMinutes(5));
                a.Save();

                var w = new WalletLedger(path).Find(T0);
                Assert.AreEqual(100000, w.Start);
                Assert.AreEqual(150000, w.End);
                Assert.AreEqual(1, (w.ToUtc - w.FromUtc).TotalHours, 1e-9);

                // El historial lo aplica a su sesión: se gana lo que sube el saldo más lo gastado en inversiones
                var s = new SessionSummary { StartUtc = T0, EndUtc = T0.AddHours(2), EnteredUniverse = true, Spent = 30000 };
                s.Investments.Add((T0.AddMinutes(10), 30000));
                s.Vehicles.Add("Golem");
                var h = new SessionHistory(null, new WalletLedger(path));
                h.SetSessions(new[] { s });
                var t = h.ComputeTotals();
                Assert.AreEqual(50000, t.RealPerHour, 1e-6);
                Assert.AreEqual(80000, h.Sessions[0].Result, 1e-6);
                Assert.AreEqual(80000, t.ShipStats[0].NetPerHour, 1e-6);
            }
            finally { try { File.Delete(path); } catch { } }
        }

        [Test]
        public void Money_RoundTrips()
        {
            var s = new SessionSummary { WalletFromUtc = T0, WalletToUtc = T0.AddHours(1), WalletStart = 5, WalletEnd = 9 };
            s.Investments.Add((T0, 1234));
            var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) SessionHistory.WriteMoney(bw, s);
            ms.Position = 0;
            var r = new SessionSummary();
            SessionHistory.ReadMoney(new BinaryReader(ms), r);
            Assert.AreEqual(1234, r.Invested, 1e-6);
            Assert.AreEqual(4, r.RealChange);
        }
    }
}
