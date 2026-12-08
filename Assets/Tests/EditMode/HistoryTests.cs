using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SCTelemetry.Telemetry.History;
using SCTelemetry.Telemetry.Sources;

namespace SCTelemetry.Tests
{
    public class HistoryTests
    {
        private static readonly string[] SessionLines =
        {
            "<2026-11-26T20:41:24.303Z> BackupNameAttachment=\" Build(13220821) 26 Nov 26 (21 41 15)\"  -- used by backup system",
            "<2026-11-26T20:41:24.303Z> Log started on Thu Nov 26 20:41:24 2026",
            "<2026-11-26T20:41:53.107Z> [Notice] <Channel Connection Complete> map=\"megamap\" gamerules=\"SC_Frontend\" hostType=\"GameClient\" nickname=\"TestPilot\" playerGEID=1000 uptime_secs=0.004",
            "<2026-11-26T20:45:33.852Z> [+] [CIG] {Join PU} [0] id[244f4919-8f41-45a9-8479-824a7f698289] status[1] port[64382]",
            "<2026-11-26T20:50:00.000Z> [Notice] <RequestLocationInventory> Player[TestPilot] requested inventory for Location[Stanton1_Lorville] [Team_CoreGameplayFeatures][Inventory]",
            "<2026-11-26T21:00:00.000Z> [Notice] <Player Selected Quantum Target - Local> [ItemNavigation][CL][1] | NOT AUTH | RSI_Galaxy_939514380714[939514380714]|CSCItemNavigation::OnPlayerSelectedQuantumTarget|Player has selected point Orison_LOC as their destination, routing locally [Team_CGP4][QuantumTravel]",
            "<2026-11-26T21:05:00.000Z> [Notice] <Quantum Drive Arrived - Arrived at Final Destination> [ItemNavigation][CL][1] | NOT AUTH | RSI_Galaxy_939514380714[939514380714]|CSCItemNavigation::OnQuantumDriveArrived|Quantum Drive has arrived at final destination [Team_CGP4][QuantumTravel]",
            "<2026-11-26T21:06:00.000Z> [Notice] <RequestLocationInventory> Player[TestPilot] requested inventory for Location[Stanton2_Orison] [Team_CoreGameplayFeatures][Inventory]",
            "<2026-11-26T21:10:00.000Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Contract Accepted:  Entrega: \" [1] to queue. New queue size: 1, MissionId: [286a3a67-a2d3-4033-8e7f-1b167c9a3219], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]",
            "<2026-11-26T21:10:01.000Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Contract Accepted:  Entrega: \" [2] to queue. New queue size: 1, MissionId: [286a3a67-a2d3-4033-8e7f-1b167c9a3219], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]",
            "<2026-11-26T21:30:00.000Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Contract Complete: Entrega: \" [3] to queue. New queue size: 1, MissionId: [286a3a67-a2d3-4033-8e7f-1b167c9a3219], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]",
            "<2026-11-26T21:40:00.000Z> [Notice] <CEntityComponentShoppingProvider::SendStandardItemBuyRequest> Sending SShopBuyRequest - playerId[1] shopId[2] shopName[SCShop_X] kioskId[3] client_price[1500.000000] itemClassGUID[x] itemName[Food_burrito] quantity[1] currencyType[UEC] [Team_CoreGameplayFeatures][Shops][UI]",
            "<2026-11-26T21:50:00.000Z> [Notice] <Vehicle Destroyed> Vehicle 'RSI_Galaxy_939514380714' [939514380714] class 'RSI_Galaxy' (owner player [1000], driver [1000]) destroyed: reason [Collision] level [0] -> [2] flags [4066] killer 'TestPilot' [1000] authority [0] [Team_CGP4][Vehicle]",
            "<2026-11-26T22:41:24.303Z> [Notice] <Vehicle Control Flow> CVehicleMovementBase::ClearDriver: Local client node [1000] releasing control token for 'DRAK_Golem_955546703108' [955546703108] [Team_CGP4][Vehicle]",
        };

        [Test]
        public void SummarizesSession()
        {
            var s = SessionSummarizer.FromLines(SessionLines);
            Assert.AreEqual("13220821", s.Build);
            Assert.AreEqual(new DateTime(2026, 11, 26, 20, 41, 24, 303, DateTimeKind.Utc), s.StartUtc);
            Assert.AreEqual(TimeSpan.FromHours(2), s.Duration);
            Assert.IsTrue(s.EnteredUniverse);
            Assert.AreEqual(1, s.QuantumJumps);
            Assert.AreEqual(1, s.MissionsAccepted, "El aviso repetido del mismo contrato cuenta una vez");
            Assert.AreEqual(1, s.MissionsCompleted);
            Assert.AreEqual(1500, s.Spent, 1e-6);
            Assert.AreEqual(1, s.Purchases);
            Assert.AreEqual(1, s.Destructions);
            Assert.AreEqual(1, s.OwnVehiclesLost);
            CollectionAssert.AreEqual(new[] { "Roberts Space Industries Galaxy", "Drake Interplanetary Golem" }, s.Vehicles);
            CollectionAssert.AreEqual(new[] { "Lorville", "Orison" }, s.Locations);
        }

        [Test]
        public void Journal_WritesLines_InBothLanguages()
        {
            var t0 = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);
            var s = new SessionSummary
            {
                StartUtc = t0, EndUtc = t0.AddMinutes(95), EnteredUniverse = true, QuantumJumps = 3,
                MissionsAccepted = 4, MissionsCompleted = 3, MissionsFailed = 1,
                Earned = 12000, Spent = 2000, Awards = 5000, Deaths = 1,
                Vehicles = { "Drake Cutlass" }, Locations = { "Lorville" },
            };
            var prev = SCTelemetry.Telemetry.Localization.Loc.Language;
            try
            {
                SCTelemetry.Telemetry.Localization.Loc.Language = SCTelemetry.Telemetry.Localization.UiLanguage.Spanish;
                var es = SessionJournal.Write(s);
                StringAssert.Contains("Duración: 1 h 35 min", es);
                StringAssert.Contains("Misiones: 3 completadas de 4 aceptadas, 1 falladas", es);
                StringAssert.Contains("Balance registrado en el log: +15.000 aUEC", es);
                StringAssert.Contains("Muertes: 1", es);

                SCTelemetry.Telemetry.Localization.Loc.Language = SCTelemetry.Telemetry.Localization.UiLanguage.English;
                var en = SessionJournal.Write(s);
                StringAssert.Contains("Duration: 1 h 35 min", en);
                StringAssert.Contains("Missions: 3 completed of 4 accepted, 1 failed", en);
                StringAssert.Contains("Trade: earned", en);
                StringAssert.Contains("Deaths: 1", en);
                StringAssert.DoesNotContain("Duración", en);
            }
            finally { SCTelemetry.Telemetry.Localization.Loc.Language = prev; }
        }

        [Test]
        public void ShipStats_SplitSessionsAmongShips_AndSortByHours()
        {
            var t0 = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);
            SessionSummary S(int h, double earned, params string[] ships)
            {
                var x = new SessionSummary { StartUtc = t0, EndUtc = t0.AddHours(h), EnteredUniverse = true, Earned = earned };
                x.Vehicles.AddRange(ships);
                return x;
            }
            var h2 = new SessionHistory(null);
            h2.SetSessions(new[] { S(4, 40000, "Cutlass"), S(2, 10000, "Cutlass", "Golem"), S(1, 0, "Golem") });
            var st = h2.ComputeTotals().ShipStats;
            Assert.AreEqual("Cutlass", st[0].Name);
            Assert.AreEqual(5, st[0].Hours, 1e-9, "4 h + la mitad de 2 h");
            Assert.AreEqual(45000, st[0].Net, 1e-6);
            Assert.AreEqual(2, st[1].Sessions);
            Assert.AreEqual(2, st[1].Hours, 1e-9);
        }

        [Test]
        public void Totals_PerHourUsesUniverseTimeOnly_AndPicksBestSession()
        {
            var t0 = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);
            var sessions = new[]
            {
                new SessionSummary { StartUtc = t0, EndUtc = t0.AddHours(2), EnteredUniverse = true, Earned = 40000, Awards = 20000, Spent = 10000 },
                new SessionSummary { StartUtc = t0.AddDays(1), EndUtc = t0.AddDays(1).AddHours(2), EnteredUniverse = true, Earned = 0, Awards = 0, Spent = 1000 },
                new SessionSummary { StartUtc = t0.AddDays(2), EndUtc = t0.AddDays(2).AddHours(5), EnteredUniverse = false },
            };
            var h = new SessionHistory(null);
            h.SetSessions(sessions);
            var tot = h.ComputeTotals();
            Assert.AreEqual(4, tot.UniversePlayTime.TotalHours, 1e-9, "El menú no cuenta");
            Assert.AreEqual(10000, tot.CommercePerHour, 1e-6);
            Assert.AreEqual(5000, tot.AwardsPerHour, 1e-6);
            Assert.AreEqual(12250, tot.NetPerHour, 1e-6, "(40000 + 20000 - 10000 - 1000) / 4 h");
            Assert.AreEqual(t0, tot.BestSession.StartUtc);
        }

        [TestCase(@"C:\Program Files\Roberts Space Industries\StarCitizen\LIVE\logbackups\Game Build(1).log", "LIVE")]
        [TestCase(@"C:\Program Files\Roberts Space Industries\StarCitizen\PTU\Game.log", "PTU")]
        [TestCase("/home/x/StarCitizen/LIVE/logbackups/Game.log", "LIVE")]
        [TestCase("Game.log", "")]
        public void ChannelOf_WorksWithAnySeparator(string path, string expected)
        {
            Assert.AreEqual(expected, GameLogLocator.ChannelOf(path));
        }

        [Test]
        public void Cache_RoundTripAndInvalidation()
        {
            string dir = Path.Combine(Path.GetTempPath(), "SCTelemetryHistory_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string log = Path.Combine(dir, "Game Build(1) 26 Nov 26.log");
                File.WriteAllLines(log, SessionLines);
                string cache = Path.Combine(dir, "history.bin");

                var h1 = new SessionHistory(cache);
                h1.Refresh(new[] { log });
                Assert.AreEqual(1, h1.Sessions.Count);
                Assert.IsTrue(File.Exists(cache));

                var h2 = new SessionHistory(cache);
                h2.Refresh(new[] { log });
                var a = h1.Sessions[0];
                var b = h2.Sessions[0];
                Assert.AreEqual(a.StartUtc, b.StartUtc);
                Assert.AreEqual(a.QuantumJumps, b.QuantumJumps);
                CollectionAssert.AreEqual(a.Vehicles, b.Vehicles);
                CollectionAssert.AreEqual(a.Locations, b.Locations);
                Assert.AreEqual(a.Spent, b.Spent);

                // Si el fichero cambia, se reanaliza.
                File.AppendAllLines(log, new[] { "<2026-11-26T23:00:00.000Z> [Notice] <Quantum Drive Arrived - Arrived at Final Destination> [ItemNavigation][CL][1] | NOT AUTH | RSI_Galaxy_1[1]|CSCItemNavigation::OnQuantumDriveArrived|Quantum Drive has arrived at final destination [Team_CGP4][QuantumTravel]" });
                var h3 = new SessionHistory(cache);
                h3.Refresh(new[] { log });
                Assert.AreEqual(2, h3.Sessions[0].QuantumJumps);

                var totals = h3.ComputeTotals();
                Assert.AreEqual(1, totals.Sessions);
                Assert.AreEqual(2, totals.QuantumJumps);
                CollectionAssert.AreEquivalent(new[] { "Roberts Space Industries Galaxy", "Drake Interplanetary Golem" },
                    totals.TopVehicles.Select(v => v.name));
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Test]
        public void RealLogs_FullHistory()
        {
            var files = GameLogLocator.FindAllBackupLogs().ToArray();
            if (files.Length == 0) Assert.Ignore("No hay logs de Star Citizen en esta máquina.");

            string cache = Path.Combine(Path.GetTempPath(), "SCTelemetryHistory_" + Guid.NewGuid().ToString("N") + ".bin");
            try
            {
                var sw = Stopwatch.StartNew();
                var h = new SessionHistory(cache);
                h.Refresh(files);
                long first = sw.ElapsedMilliseconds;

                sw.Restart();
                var h2 = new SessionHistory(cache);
                h2.Refresh(files);
                long cached = sw.ElapsedMilliseconds;

                var t = h.ComputeTotals();
                TestContext.WriteLine($"{files.Length} logs → {h.Sessions.Count} sesiones. Análisis: {first} ms; desde caché: {cached} ms");
                TestContext.WriteLine($"Tiempo total: {t.PlayTime.TotalHours:0.0} h · en el PU: {t.UniverseSessions} · saltos: {t.QuantumJumps} · misiones: {t.MissionsCompleted} · gastado: {t.Spent:N0} · ingresado: {t.Earned:N0} · naves perdidas: {t.OwnVehiclesLost}");
                TestContext.WriteLine("Naves: " + string.Join(", ", t.TopVehicles.Select(v => $"{v.name} ({v.sessions})")));
                TestContext.WriteLine("Lugares: " + string.Join(", ", t.TopLocations.Select(v => $"{v.name} ({v.sessions})")));
                TestContext.WriteLine("Canales: " + string.Join(", ", h.Sessions.GroupBy(s => s.Channel).Select(g => $"{g.Key}={g.Count()}")));
                foreach (var s in h.Sessions.Take(5)) TestContext.WriteLine("  " + s);

                Assert.Greater(h.Sessions.Count, 0);
                Assert.AreEqual(h.Sessions.Count, h2.Sessions.Count);
                Assert.Less(cached, Math.Max(500, first / 4), "La segunda carga debe salir de la caché");
                Assert.IsTrue(h.Sessions.Zip(h.Sessions.Skip(1), (a, b) => a.StartUtc >= b.StartUtc).All(x => x), "Orden: más reciente primero");
            }
            finally
            {
                try { File.Delete(cache); } catch { }
            }
        }
    }
}
