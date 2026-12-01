using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.Parsing;
using SCTelemetry.Telemetry.Sources;
using SCTelemetry.Telemetry.State;

namespace SCTelemetry.Tests
{
    public class GameStateTests
    {
        private GameState _s;
        private TelemetryParser _parser;
        private static readonly DateTime T0 = new DateTime(2026, 11, 28, 21, 0, 0, DateTimeKind.Utc);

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

        private LiveTelemetrySnapshot _snap = LiveTelemetrySnapshot.Empty;
        private long _seq;

        private void Live(double seconds, string seat, LocomotionState loc, long uec, VehicleTelemetry vehicle = null)
        {
            var f = new LiveTelemetryFrame
            {
                Sequence = ++_seq,
                ReceivedAtUtc = T0.AddSeconds(seconds),
                Vehicle = vehicle,
                Actor = new ActorTelemetry { State = new ActorStatus { SeatName = seat, Locomotion = loc, UecBalance = uec } },
            };
            _snap = _snap.With(f);
            _s.ApplyLive(_snap, f.ReceivedAtUtc);
        }

        // ── Modo de juego (secuencia real de Game.log 4.10) ──

        [Test]
        public void Mode_MenuThenPuThenBackToMenu()
        {
            Log("<2026-11-26T20:41:24.303Z> Log started on Thu Nov 26 20:41:24 2026",
                "<2026-11-26T20:41:53.107Z> [Notice] <Channel Connection Complete> map=\"megamap\" gamerules=\"SC_Frontend\" hostType=\"GameClient\" nickname=\"TestPilot\" playerGEID=100000000001 uptime_secs=0.004 [Team_Network][Network][Gateway]",
                "<2026-11-26T20:41:53.113Z> [Notice] <Channel Connection Complete> map=\"megamap\" gamerules=\"SC_Frontend\" hostType=\"Replicant\" nickname=\"TestPilot\" playerGEID=100000000001 uptime_secs=0.013 [Team_Network][Network][Gateway]");
            Assert.AreEqual(GameMode.Menu, _s.Mode);
            Assert.AreEqual("TestPilot", _s.Nickname);
            Assert.AreEqual(100000000001L, _s.PlayerGeid);

            Log("<2026-11-26T20:45:33.852Z> [+] [CIG] {Join PU} [0] id[244f4919-8f41-45a9-8479-824a7f698289] status[1] port[64382]",
                "<2026-11-26T20:45:33.868Z> [Notice] <Channel Disconnected> cause=30010 reason=\"Nub destroyed\" frame=1 isRemote=0 gamerules=\"SC_Frontend\" hostType=\"Replicant\" uptime_secs=1",
                "<2026-11-26T20:45:34.219Z> [Notice] <Channel Connection Complete> map=\"megamap\" gamerules=\"SC_Frontend\" hostType=\"Replicant\" nickname=\"TestPilot\" playerGEID=100000000001 uptime_secs=0.3 [Team_Network][Network][Gateway]");
            Assert.AreEqual(GameMode.PersistentUniverse, _s.Mode, "La reconexión Replicant tras Join PU no debe volver a 'menú'");
            Assert.IsTrue(_s.Connected);
            Assert.AreEqual("244f4919-8f41-45a9-8479-824a7f698289", _s.ShardId);

            Log("<2026-11-26T22:27:08.245Z> [Notice] <Channel Disconnected> cause=30016 reason=\"Remote Disconnect - Player requested disconnect\" frame=1 isRemote=1 gamerules=\"SC_Frontend\" hostType=\"Replicant\" uptime_secs=1",
                "<2026-11-26T22:27:08.302Z> [Notice] <Channel Connection Complete> map=\"megamap\" gamerules=\"SC_Frontend\" hostType=\"GameClient\" nickname=\"TestPilot\" playerGEID=100000000001 uptime_secs=0.006 [Team_Network][Network][Gateway]");
            Assert.AreEqual(GameMode.Menu, _s.Mode);
            Assert.IsNull(_s.ShardId);
        }

        [Test]
        public void Mode_ArenaCommander()
        {
            Log("<2026-10-27T19:55:00.000Z> [Notice] <Channel Connection Complete> map=\"megamap\" gamerules=\"EA_FreeFlight\" hostType=\"Replicant\" nickname=\"TestPilot\" playerGEID=1 uptime_secs=0.1");
            Assert.AreEqual(GameMode.ArenaCommander, _s.Mode);
        }

        // ── gRPC: asiento, nave, saldo (secuencias de las capturas reales) ──

        [Test]
        public void Seat_TransitionsAreDerivedFromSnapshot()
        {
            Live(0, null, LocomotionState.OnFoot, 8693105);
            Live(8.8, "GRIN_ROC_Seat_Driver_957671360508", LocomotionState.Seated, 8693105);

            Assert.AreEqual("GRIN_ROC", _s.CurrentVehicle.ClassName);
            Assert.AreEqual("Greycat Industrial", _s.CurrentVehicle.ManufacturerName);
            Assert.AreEqual("Driver", _s.SeatRole);
            StringAssert.Contains("conductor de Greycat Industrial ROC", _s.Timeline[0].Text);

            Live(43.6, "", LocomotionState.OnFoot, 8693105);
            Assert.IsNull(_s.CurrentVehicle);
            Assert.AreEqual("GRIN_ROC", _s.LastVehicle.ClassName);
            Assert.AreEqual("Te levantas del asiento", _s.Timeline[0].Text);
        }

        [Test]
        public void LiveVehicle_TakesPriority_AndManufacturerComesFromClass()
        {
            var golem = new VehicleTelemetry { Name = "DRAK_Golem_Teach_955546703108", ClassName = "DRAK_Golem_Teach", Manufacturer = "" };
            Live(0, "DRAK_Golem_SCItem_Seat_Pilot_955546703145", LocomotionState.Seated, 100, golem);

            Assert.AreEqual(955546703108L, _s.CurrentVehicle.EntityId);
            Assert.AreEqual("DRAK_Golem_Teach", _s.CurrentVehicle.ClassName);
            Assert.AreEqual("Drake Interplanetary", _s.CurrentVehicle.ManufacturerName, "manufacturer llega vacío: se deduce del prefijo");
            Assert.IsTrue(_s.Timeline.Any(e => e.Text == "A los mandos de Drake Interplanetary Golem Teach"));

            // Sin bloque vehicle durante más de 2 s → ya no estás en la nave (aunque el snapshot conserve el último).
            Live(5, "", LocomotionState.OnFoot, 100);
            Assert.IsNull(_s.CurrentVehicle);
            Assert.AreEqual("DRAK_Golem_Teach", _s.LastVehicle.ClassName);
        }

        [Test]
        public void Balance_TracksSessionChange()
        {
            Live(0, null, LocomotionState.OnFoot, 8693105);
            Live(1, null, LocomotionState.OnFoot, 8693105);
            int entries = _s.Timeline.Count;
            Live(2, null, LocomotionState.OnFoot, 8730348);

            Assert.AreEqual(8693105, _s.SessionStartBalance);
            Assert.AreEqual(8730348, _s.UecBalance);
            Assert.AreEqual(37243, _s.BalanceChange);
            var start = _s.SessionStartBalanceUtc.Value;
            Assert.IsNull(_s.BalancePerHour(start.AddMinutes(4)));
            Assert.AreEqual(74486, _s.BalancePerHour(start.AddMinutes(30)).Value, 0.01);
            Assert.AreEqual(entries + 1, _s.Timeline.Count);
            Assert.AreEqual("Saldo +37.243 aUEC".Replace(".", System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator), _s.Timeline[0].Text);
        }

        [Test]
        public void SameSnapshotTwice_DoesNotBumpVersion()
        {
            Live(0, null, LocomotionState.OnFoot, 1);
            int v = _s.Version;
            _s.ApplyLive(_snap, T0);
            Assert.AreEqual(v, _s.Version);
        }

        // ── Game.log: ubicación, zonas, cuántico, misiones, economía ──

        [Test]
        public void LocationZonesAndQuantum()
        {
            Log("<2026-09-11T18:30:45.813Z> [Notice] <RequestLocationInventory> Player[TestPilot] requested inventory for Location[RR_HUR_LEO] [Team_CoreGameplayFeatures][Inventory]",
                "<2026-09-11T18:31:00.000Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Entrando a la Zona de Armisticio - Combate Prohibido: \" [1] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]",
                "<2026-09-11T18:31:01.000Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Has entrado en la jurisdicción de Hurston Dynamics: \" [2] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]",
                "<2026-09-11T18:49:05.017Z> [Notice] <Player Selected Quantum Target - Local> [ItemNavigation][CL][1] | NOT AUTH | RSI_Constellation_Andromeda_825221478252[825221478252]|CSCItemNavigation::OnPlayerSelectedQuantumTarget|Player has selected point Area18_City_objectContainer as their destination, routing locally [Team_CGP4][QuantumTravel]",
                "<2026-09-11T18:49:05.100Z> [Notice] <Calculate Route> [ItemNavigation][CL][1] | NOT AUTH | RSI_Constellation_Andromeda_825221478252[825221478252]|CSCItemNavigation::CalculateRoute|Successfully calculated route to Area18_City_objectContainer fuel estimate 1234.5 [Team_CGP4][QuantumTravel]",
                "<2026-09-11T18:52:27.261Z> [Notice] <Quantum Drive Arrived - Arrived at Final Destination> [ItemNavigation][CL][1] | NOT AUTH | RSI_Constellation_Andromeda_825221478252[825221478252]|CSCItemNavigation::OnQuantumDriveArrived|Quantum Drive has arrived at final destination [Team_CGP4][QuantumTravel]");

            // Tras el salto, la ubicación pasa a ser el destino (aproximada); la exacta anterior queda en el registro.
            Assert.AreEqual("Area18", _s.LocationName);
            Assert.IsTrue(_s.LocationApproximate);
            Assert.IsTrue(_s.Timeline.Any(e => e.Text == "Ubicación: Everus Harbor"));
            Assert.AreEqual(true, _s.InArmistice);
            Assert.AreEqual("Hurston Dynamics", _s.Jurisdiction);
            Assert.AreEqual(QuantumPhase.Arrived, _s.QuantumPhase);
            Assert.AreEqual("Area18", _s.QuantumDestination);
            Assert.AreEqual(1234.5, _s.QuantumFuelEstimate);
            Assert.AreEqual(1, _s.QuantumJumps);
            Assert.AreEqual("RSI_Constellation_Andromeda", _s.CurrentVehicle.ClassName, "Sin gRPC, la nave se deduce del log");
            Assert.AreEqual("Llegada a Area18", _s.Timeline[0].Text);
        }

        [Test]
        public void Location_ApproximateFromRouteStart_ThenExactFromInventory()
        {
            Log("<2026-11-26T22:00:08.500Z> [Notice] <Calculate Route> [ItemNavigation][CL][1] | NOT AUTH | RSI_Galaxy_939514380714[939514380714]|CSCItemNavigation::CalculateRoute|Projected Start Location is ARC-L1 Wide Forest Station for route to destination ObjectContainer_Lorville_City [Team_CGP4][QuantumTravel]");
            Assert.AreEqual("ARC-L1 Wide Forest Station", _s.LocationName);
            Assert.IsTrue(_s.LocationApproximate);

            Log("<2026-11-26T22:01:00.000Z> [Notice] <RequestLocationInventory> Player[TestPilot] requested inventory for Location[RR_ARC_L1] [Team_CoreGameplayFeatures][Inventory]");
            Assert.AreEqual("ARC-L1", _s.LocationName);
            Assert.IsFalse(_s.LocationApproximate);

            // Con una ubicación exacta, el origen de otra ruta no la sustituye.
            Log("<2026-11-26T22:02:00.000Z> [Notice] <Calculate Route> [ItemNavigation][CL][1] | NOT AUTH | RSI_Galaxy_939514380714[939514380714]|CSCItemNavigation::CalculateRoute|Projected Start Location is Stanton System for route to destination ObjectContainer_Lorville_City [Team_CGP4][QuantumTravel]");
            Assert.AreEqual("ARC-L1", _s.LocationName);
        }

        [Test]
        public void Missions_AcceptedObjectiveCompleted()
        {
            const string mid = "286a3a67-a2d3-4033-8e7f-1b167c9a3219";
            Log($"<2026-09-11T21:17:08.219Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Contract Accepted:  Orison Platforms Under Attack: \" [241] to queue. New queue size: 1, MissionId: [{mid}], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]",
                $"<2026-09-11T21:17:10.000Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Nuevo objetivo: Elimina a los hostiles: \" [242] to queue. New queue size: 1, MissionId: [{mid}], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]");
            Assert.AreEqual(1, _s.ActiveMissions);
            var m = _s.Missions[0];
            Assert.AreEqual("Orison Platforms Under Attack", m.Name);
            Assert.AreEqual("Elimina a los hostiles", m.CurrentObjective);

            Log($"<2026-09-11T21:50:00.000Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Contract Complete: Orison Platforms Under Attack: \" [259] to queue. New queue size: 1, MissionId: [{mid}], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]");
            Assert.AreEqual(0, _s.ActiveMissions);
            Assert.AreEqual(1, _s.CompletedMissions);
            Assert.IsTrue(_s.Timeline[0].Important);
        }

        [Test]
        public void Economy_PurchaseAndRejectedSale()
        {
            Log("<2026-09-11T19:06:56.033Z> [Notice] <CEntityComponentShoppingProvider::SendStandardItemBuyRequest> Sending SShopBuyRequest - playerId[1] shopId[2] shopName[SCShop_AstroArmada_Area18] kioskId[3] client_price[75600.000000] itemClassGUID[x] itemName[GRIN_UTV] quantity[1] currencyType[UEC] [Team_CoreGameplayFeatures][Shops][UI]",
                "<2026-11-25T03:13:49.305Z> [Notice] <CEntityComponentCommodityUIProvider::SendCommoditySellRequest> Sending SShopCommoditySellRequest - playerId[1] shopId[2] shopName[SCShop_Admin_lt_base_g] kioskId[3] amount[37243.000000] resourceGUID[x] autoLoading[0] quantity[8] transactionMode[ResourceContainer] Cargo Box Data:  [boxSize[8] | unitAmount[1]] [Team_CoreGameplayFeatures][Shops][UI]");
            Assert.AreEqual(75600, _s.Spent, 1e-6);
            Assert.AreEqual(37243, _s.Earned, 1e-6);
            Assert.AreEqual("Venta de mercancía (64 SCU)", _s.Transactions[0].Description);

            Log("<2026-11-25T03:14:05.652Z> [Error] <CEntityComponentShopUIProvider::RmShopFlowResponse> Received ShopFlowResponse - playerId[1] shopId[2] shopName[x] result[InvalidQuantityError] type[Selling] [Team_CoreGameplayFeatures][Shops]");
            Assert.IsTrue(_s.Transactions[0].Failed);
            Assert.AreEqual(0, _s.Earned, 1e-6, "La venta rechazada se descuenta");
        }

        [Test]
        public void SessionStart_ResetsSessionButKeepsTimeline()
        {
            Log("<2026-09-11T18:30:45.813Z> [Notice] <RequestLocationInventory> Player[TestPilot] requested inventory for Location[Stanton1_Lorville] [Team_CoreGameplayFeatures][Inventory]");
            Assert.AreEqual("Lorville", _s.LocationName);
            int entries = _s.Timeline.Count;
            Log("<2026-09-12T10:00:00.000Z> Log started on Sat Sep 12 10:00:00 2026");
            Assert.IsNull(_s.LocationName);
            Assert.AreEqual(entries + 1, _s.Timeline.Count);
        }

        [Test]
        public void LiveEvents_DeathCountedOnce()
        {
            var dead = new LiveGameEvent(LiveGameEventKind.ActorDead);
            _s.Apply(dead);
            Assert.AreEqual(1, _s.Deaths);
            Assert.IsTrue(_s.Timeline[0].Important);
        }

        // ── Nombres legibles ──

        [TestCase("Stanton1_Lorville", "Lorville")]
        [TestCase("RR_HUR_LEO", "Everus Harbor")]
        [TestCase("RR_CRU_L1", "CRU-L1")]
        [TestCase("LOC_RR_S2_L1", "CRU-L1")]
        [TestCase("RR_JP_StantonMagnus", "Puerta de salto Stanton–Magnus")]
        [TestCase("LOC_rs_ext_stan-pyro_jp1", "Puerta de salto Stanton–Pyro")]
        [TestCase("Outpost_OLP_Stanton2b_Lamina", "Lamina (Daymar)")]
        [TestCase("Stanton1c_HurdynMining_HDMSPerlman", "HDMS Perlman (Magda)")]
        [TestCase("OOC_Stanton_2b_Daymar", "Daymar")]
        [TestCase("ObjectContainer_Lorville_City", "Lorville")]
        [TestCase("Area18_City_objectContainer", "Area18")]
        [TestCase("NewBabbage_LOC", "New Babbage")]
        [TestCase("NavPoint_Dynamic_863295499511", "Marcador de navegación")]
        [TestCase("MISSION_QT_Quantum_Beacon_ShortRange_Salvage_928306695881", "Baliza de misión")]
        [TestCase("pyro2", "Pyro II")]
        [TestCase("Nyx_Levski", "Levski")]
        [TestCase("Nyx_Kaboos", "Kaboos (Nyx)")]
        public void LocationNames(string code, string expected)
        {
            Assert.AreEqual(expected, DisplayNames.Location(code));
        }

        [TestCase("GRIN_ROC_Seat_Driver_957671360508", "GRIN_ROC", "Driver")]
        [TestCase("DRAK_Golem_SCItem_Seat_Pilot_955546703145", "DRAK_Golem", "Pilot")]
        [TestCase("GRIN_MDC_SCItem_SeatDashboard_Pilot_956873965897", "GRIN_MDC", "Pilot")]
        [TestCase("RSI_Galaxy_Pilot_SeatDashboard_939514380787", "RSI_Galaxy", "Pilot")] // visto en vivo
        [TestCase("ANVL_Carrack_CoPilot_SeatDashboard_1", "ANVL_Carrack", "CoPilot")]
        public void SeatParsing(string seat, string cls, string role)
        {
            Assert.IsTrue(DisplayNames.TryParseSeat(seat, out var c, out var r));
            Assert.AreEqual(cls, c);
            Assert.AreEqual(role, r);
        }

        // ── Integración con logs reales ──

        [Test]
        public void ReplayOfLatestRealLog_ProducesSaneState()
        {
            string gameLog = GameLogLocator.Resolve(null);
            var backups = gameLog == null ? Array.Empty<string>() : GameLogLocator.FindBackupLogs(gameLog).ToArray();
            if (backups.Length == 0) Assert.Ignore("No hay logs de Star Citizen en esta máquina.");

            // El log de backup más grande suele ser una sesión completa en el PU.
            string file = backups.OrderByDescending(f => new FileInfo(f).Length).First();
            foreach (var line in File.ReadLines(file))
            {
                var evs = new List<TelemetryEvent>();
                _parser.ParseLine(line, evs);
                foreach (var e in evs) _s.Apply(e);
            }

            TestContext.WriteLine($"{Path.GetFileName(file)}: modo={_s.Mode} ubicación={_s.LocationName} saltos={_s.QuantumJumps} " +
                                  $"misiones={_s.Missions.Count} gastado={_s.Spent:N0} timeline={_s.Timeline.Count}");
            foreach (var e in _s.Timeline.Take(15)) TestContext.WriteLine("  " + e);

            Assert.IsNotNull(_s.SessionStartedUtc);
            Assert.Greater(_s.Timeline.Count, 0);
            Assert.LessOrEqual(_s.Timeline.Count, GameState.MaxTimeline);
        }
    }
}
