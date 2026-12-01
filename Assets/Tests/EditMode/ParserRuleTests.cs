using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.Parsing;

namespace SCTelemetry.Tests
{
    /// <summary>Líneas reales de Game.log (4.10), con el nombre del jugador sustituido por "TestPilot".</summary>
    public class ParserRuleTests
    {
        private TelemetryParser _parser;

        [SetUp]
        public void SetUp() => _parser = TelemetryParser.CreateDefault();

        private List<TelemetryEvent> ParseAll(params string[] lines)
        {
            var output = new List<TelemetryEvent>();
            foreach (var l in lines) _parser.ParseLine(l, output);
            _parser.Flush(output);
            return output;
        }

        private T ParseSingle<T>(string line) where T : TelemetryEvent
        {
            var events = ParseAll(line);
            Assert.AreEqual(1, events.Count, "Se esperaba exactamente un evento");
            Assert.IsInstanceOf<T>(events[0]);
            return (T)events[0];
        }

        [Test]
        public void SessionStarted()
        {
            var e = ParseSingle<SessionStartedEvent>("<2026-11-28T18:49:19.251Z> Log started on Sat Nov 28 18:49:19 2026");
            Assert.AreEqual(new DateTime(2026, 11, 28, 18, 49, 19, 251, DateTimeKind.Utc), e.Timestamp);
        }

        [Test]
        public void PlayerSpawned()
        {
            ParseSingle<PlayerSpawnedEvent>("<2026-11-26T20:41:56.061Z> [CSessionManager::OnClientSpawned] Spawned!");
        }

        [Test]
        public void JoinPu()
        {
            var e = ParseSingle<JoinPuEvent>("<2026-09-11T18:30:01.549Z> [+] [CIG] {Join PU} [0] id[91f3530b-42bf-45fa-ad0e-6acdece636f1] status[1] port[64295]");
            Assert.AreEqual("91f3530b-42bf-45fa-ad0e-6acdece636f1", e.ShardId);
            Assert.AreEqual(64295, e.Port);
        }

        [Test]
        public void ShardAssigned_FromUpdateAndJoinLines()
        {
            var a = ParseSingle<ShardAssignedEvent>("<2026-11-26T20:45:34.000Z> [Notice] <Update Shard Id> New Shard Id: pub_euw1b_13165946_330. Old Shard Id  [Team_OnlineTech][Telemetry][Services]");
            Assert.AreEqual("pub_euw1b_13165946_330", a.ShardName);
            var b = ParseSingle<ShardAssignedEvent>("<2026-11-28T22:41:31.780Z> [Notice] <Join PU> address[8.228.73.96] port[64349] shard[ptu_use1b_13284307_070] locationId[-281470681677823] [Team_GameServices]");
            Assert.AreEqual("ptu_use1b_13284307_070", b.ShardName);
            Assert.AreEqual("EUW1B · 330", SCTelemetry.Telemetry.State.DisplayNames.Shard(a.ShardName));
            Assert.AreEqual("USE1B · 070", SCTelemetry.Telemetry.State.DisplayNames.Shard(b.ShardName));
            Assert.AreEqual("APSE2A · 070", SCTelemetry.Telemetry.State.DisplayNames.Shard("pub_apse2a_13165946_070"));
        }

        [Test]
        public void HudNotification_StripsGameMarkup()
        {
            // Visto en vivo: "Contrato aceptado: Primer transporte en el sistema <EM4>[25 Rep]</EM4>"
            var e = ParseSingle<HudNotificationEvent>("<2026-11-29T14:10:22.000Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Contrato aceptado: Primer transporte en el sistema <EM4>[25 Rep]</EM4>: \" [7] to queue. New queue size: 1, MissionId: [286a3a67-a2d3-4033-8e7f-1b167c9a3219], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]");
            Assert.AreEqual("Contrato aceptado", e.Title);
            Assert.AreEqual("Primer transporte en el sistema [25 Rep]", e.Body);
        }

        [Test]
        public void ServerConnected()
        {
            var e = ParseSingle<ServerConnectedEvent>("<2026-09-10T00:50:52.898Z> [Notice] <Channel Connection Complete> map=\"megamap\" gamerules=\"SC_Frontend\" hostType=\"GameClient\" remoteAddr=<local>:16 localAddr=<local>:12300 connection={2, 0} session=104fa792d6d057f93e514eb8a7960be4 node_id=00000000-0000-0000-0000-00000049a2fb nickname=\"TestPilot\" playerGEID=100000000001 uptime_secs=0.004758 [Team_Network][Network][Gateway]");
            Assert.AreEqual("megamap", e.Map);
            Assert.AreEqual("SC_Frontend", e.GameRules);
            Assert.AreEqual("TestPilot", e.Nickname);
            Assert.AreEqual(100000000001L, e.PlayerGeid);
        }

        [Test]
        public void ServerDisconnected()
        {
            var e = ParseSingle<ServerDisconnectedEvent>("<2026-10-27T19:59:46.367Z> [Notice] <Channel Disconnected> cause=30016 reason=\"Remote Disconnect - Player requested disconnect\" frame=36073 isRemote=1 viewState=eCVS_InGame map=\"megamap\" gamerules=\"EA_VanduulSwarm\" hostType=\"Replicant\" nickname=\"TestPilot\" playerGEID=100000000001 uptime_secs=555.18145");
            Assert.AreEqual(30016, e.Cause);
            Assert.AreEqual("Remote Disconnect - Player requested disconnect", e.Reason);
            Assert.AreEqual("EA_VanduulSwarm", e.GameRules);
            Assert.IsTrue(e.IsRemote);
            Assert.AreEqual(555.18145, e.UptimeSeconds, 1e-6);
        }

        [Test]
        public void VehicleControlReleased()
        {
            var e = ParseSingle<VehicleControlReleasedEvent>("<2026-11-26T21:01:14.765Z> [Notice] <Vehicle Control Flow> CVehicleMovementBase::ClearDriver: Local client node [100000000001] releasing control token for 'RSI_Galaxy_939514380714' [939514380714] [Team_CGP4][Vehicle]");
            Assert.AreEqual("RSI_Galaxy", e.Vehicle.ClassName);
            Assert.AreEqual(939514380714L, e.Vehicle.EntityId);
        }

        [Test]
        public void VehicleDestroyed()
        {
            var e = ParseSingle<VehicleDestroyedEvent>("<2026-11-15T00:49:38.526Z> [Notice] <Vehicle Destroyed> Vehicle 'ANVL_Paladin_PU_AI_CRIM_932769833675' [932769833675] class 'ANVL_Paladin_PU_AI_CRIM' (owner player [0], driver [0]) destroyed: reason [SelfDestruct] level [0] -> [2] flags [2022] killer 'SomeoneElse' [100000000003] authority [0] [Team_CGP4][Vehicle]");
            Assert.AreEqual("ANVL_Paladin_PU_AI_CRIM", e.Vehicle.ClassName);
            Assert.AreEqual("ANVL", e.Vehicle.ManufacturerCode);
            Assert.AreEqual("SelfDestruct", e.Reason);
            Assert.AreEqual(0, e.LevelFrom);
            Assert.AreEqual(2, e.LevelTo);
            Assert.AreEqual("SomeoneElse", e.KillerName);
            Assert.AreEqual(100000000003L, e.KillerId);
        }

        [Test]
        public void ActorDeath_KnownFormat()
        {
            var e = ParseSingle<ActorDeathEvent>("<2026-11-01T10:00:00.000Z> [Notice] <Actor Death> CActor::Kill: 'TestPilot' [100000000001] in zone 'ANVL_Hornet_F7A_Mk2_1234' killed by 'Enemy' [2000000001] using 'GATS_BallisticGatling_S3_99' [Class unknown] with damage type 'VehicleDestruction' from direction x: 0.000000, y: 0.000000, z: 0.000000 [Team_ActorTech][Actor]");
            Assert.AreEqual("TestPilot", e.Victim);
            Assert.AreEqual("ANVL_Hornet_F7A_Mk2_1234", e.Zone);
            Assert.AreEqual("Enemy", e.Killer);
            Assert.AreEqual("GATS_BallisticGatling_S3_99", e.Weapon);
            Assert.AreEqual("VehicleDestruction", e.DamageType);
        }

        [Test]
        public void QuantumTargetSelected()
        {
            var e = ParseSingle<QuantumTargetSelectedEvent>("<2026-09-11T20:00:56.513Z> [Notice] <Player Selected Quantum Target - Local> [ItemNavigation][CL][13180] | NOT AUTH | RSI_Constellation_Andromeda_825591212414[825591212414]|CSCItemNavigation::OnPlayerSelectedQuantumTarget|Player has selected point Orison_LOC as their destination, routing locally [Team_CGP4][QuantumTravel]");
            Assert.AreEqual("Orison_LOC", e.Destination);
            Assert.AreEqual("RSI_Constellation_Andromeda", e.Vehicle.ClassName);
        }

        [Test]
        public void QuantumRouteCalculated()
        {
            var e = ParseSingle<QuantumRouteCalculatedEvent>("<2026-11-26T22:00:08.500Z> [Notice] <Calculate Route> [ItemNavigation][CL][3380] | NOT AUTH | RSI_Galaxy_939514380714[939514380714]|CSCItemNavigation::CalculateRoute|Projected Start Location is Stanton System for route to destination ObjectContainer_Lorville_City [Team_CGP4][QuantumTravel]");
            Assert.AreEqual("Stanton System", e.StartLocation);
            Assert.AreEqual("ObjectContainer_Lorville_City", e.Destination);
        }

        [Test]
        public void CalculateRouteWithBangIsIgnored()
        {
            var events = ParseAll("<2026-11-26T22:00:08.500Z> [Notice] <Calculate Route!> [ItemNavigation][CL][3380] | NOT AUTH | RSI_Galaxy_939514380714[939514380714]|CSCItemNavigation::CalculateRoute|Adding surface location ObjectContainer_Lorville_City to end of route. New final index 1 [Team_CGP4][QuantumTravel]");
            Assert.IsEmpty(events);
        }

        [Test]
        public void QuantumRouteReady_WithFuelEstimate()
        {
            var e = ParseSingle<QuantumRouteReadyEvent>("<2026-11-26T22:00:08.600Z> [Notice] <Calculate Route> [ItemNavigation][CL][3380] | NOT AUTH | RSI_Galaxy_939514380714[939514380714]|CSCItemNavigation::CalculateRoute|Successfully calculated route to ObjectContainer_RestStop fuel estimate 53.774857 [Team_CGP4][QuantumTravel]");
            Assert.AreEqual("ObjectContainer_RestStop", e.Destination);
            Assert.AreEqual(53.774857, e.FuelEstimate, 1e-6);
        }

        [Test]
        public void HudNotification_MultiLine_ContinuationWithLaterTimestamp()
        {
            var events = ParseAll(
                "<2026-09-12T01:43:12.773Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Friend Added",
                "<2026-09-12T01:43:12.775Z> SomeFriend: \" [159] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]",
                "<2026-09-12T01:43:12.775Z>    \"Friend Added",
                "<2026-09-12T01:43:12.775Z> SomeFriend: \" [159]");
            Assert.AreEqual(1, events.Count);
            var n = (HudNotificationEvent)events[0];
            Assert.AreEqual(159, n.NotificationId);
            StringAssert.Contains("SomeFriend", n.Text);
        }

        [Test]
        public void QuantumArrived()
        {
            var e = ParseSingle<QuantumArrivedEvent>("<2026-09-11T18:52:27.261Z> [Notice] <Quantum Drive Arrived - Arrived at Final Destination> [ItemNavigation][CL][13180] | NOT AUTH | RSI_Constellation_Andromeda_825221478252[825221478252]|CSCItemNavigation::OnQuantumDriveArrived|Quantum Drive has arrived at final destination [Team_CGP4][QuantumTravel]");
            Assert.AreEqual(825221478252L, e.Vehicle.EntityId);
        }

        [Test]
        public void LocationReported()
        {
            var e = ParseSingle<LocationReportedEvent>("<2026-09-11T18:30:45.813Z> [Notice] <RequestLocationInventory> Player[TestPilot] requested inventory for Location[Stanton1_Lorville] [Team_CoreGameplayFeatures][Inventory]");
            Assert.AreEqual("Stanton1_Lorville", e.Location);
            Assert.AreEqual("TestPilot", e.Player);
        }

        [Test]
        public void HudNotification_Mission()
        {
            var e = ParseSingle<HudNotificationEvent>("<2026-09-11T21:17:08.219Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Contract Accepted:  Orison Platforms Under Attack: \" [241] to queue. New queue size: 1, MissionId: [286a3a67-a2d3-4033-8e7f-1b167c9a3219], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]");
            Assert.AreEqual("Contract Accepted", e.Title);
            Assert.AreEqual("Orison Platforms Under Attack", e.Body);
            Assert.AreEqual(241, e.NotificationId);
            Assert.IsTrue(e.IsMissionRelated);
            Assert.AreEqual(Guid.Parse("286a3a67-a2d3-4033-8e7f-1b167c9a3219"), e.MissionId);
        }

        [Test]
        public void HudNotification_NoMission()
        {
            var e = ParseSingle<HudNotificationEvent>("<2026-11-26T20:46:07.099Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Has entrado en la jurisdicción de UEE: \" [0] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]");
            Assert.AreEqual("Has entrado en la jurisdicción de UEE", e.Title);
            Assert.AreEqual(string.Empty, e.Body);
            Assert.IsFalse(e.IsMissionRelated);
        }

        [Test]
        public void HudNotification_MultiLine_IsJoinedAndEchoIgnored()
        {
            var events = ParseAll(
                "<2026-11-17T17:00:47.603Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Te has unido a canal 'RSI Galaxy : TestPilot'.",
                "<2026-11-17T17:00:47.603Z> : \" [33] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]",
                "<2026-11-17T17:00:47.603Z>    \"Te has unido a canal 'RSI Galaxy : TestPilot'.",
                "<2026-11-17T17:00:47.603Z> : \" [33]",
                "<2026-11-26T21:01:14.765Z> [Notice] <Vehicle Control Flow> CVehicleMovementBase::ClearDriver: Local client node [1] releasing control token for 'RSI_Galaxy_939514380714' [939514380714] [Team_CGP4][Vehicle]");

            Assert.AreEqual(2, events.Count);
            var n = (HudNotificationEvent)events[0];
            StringAssert.StartsWith("Te has unido a canal 'RSI Galaxy : TestPilot'.", n.Text);
            Assert.AreEqual(33, n.NotificationId);
            Assert.IsInstanceOf<VehicleControlReleasedEvent>(events[1]);
        }

        [Test]
        public void ShopPurchase_Kiosk()
        {
            var e = ParseSingle<ShopPurchaseRequestedEvent>("<2026-09-11T19:09:12.544Z> [Notice] <CEntityComponentShopUIProvider::SendShopBuyRequest> Sending SShopBuyRequest - playerId[100000000001] shopId[783737305168] shopName[SCShop_Entity_CubbyBlast_Area18] kioskId[783737305161] client_price[5587.000000] itemClassGUID[8eabeef4-5d8d-4db4-a4df-9fa151062b42] itemName[cds_armor_heavy_core_01_01_01] quantity[1]  [Team_CoreGameplayFeatures][Shops][UI]");
            Assert.AreEqual("SCShop_Entity_CubbyBlast_Area18", e.ShopName);
            Assert.AreEqual("cds_armor_heavy_core_01_01_01", e.ItemName);
            Assert.AreEqual(5587.0, e.Price, 1e-6);
            Assert.AreEqual(1, e.Quantity);
        }

        [Test]
        public void ShopPurchase_Standard()
        {
            var e = ParseSingle<ShopPurchaseRequestedEvent>("<2026-09-11T19:06:56.033Z> [Notice] <CEntityComponentShoppingProvider::SendStandardItemBuyRequest> Sending SShopBuyRequest - playerId[100000000001] shopId[783737303118] shopName[SCShop_AstroArmada_Area18] kioskId[783737303102] client_price[75600.000000] itemClassGUID[bfdf94df-32fc-497c-b9fa-c98f3fa4c83b] itemName[GRIN_UTV] quantity[1] currencyType[UEC] [Team_CoreGameplayFeatures][Shops][UI]");
            Assert.AreEqual("GRIN_UTV", e.ItemName);
            Assert.AreEqual(75600.0, e.Price, 1e-6);
            Assert.AreEqual("UEC", e.Currency);
        }

        [Test]
        public void CommodityBuy()
        {
            var e = ParseSingle<CommodityTradeRequestedEvent>("<2026-11-27T01:59:14.014Z> [Notice] <CEntityComponentCommodityUIProvider::SendCommodityBuyRequest> Sending SShopCommodityBuyRequest - playerId[100000000001] shopId[956031615076] shopName[SCShop_Admin_lt_base_g] kioskId[956031615075] price[6869.000000] shopPricePerCentiSCU[68.680000] resourceGUID[1fdb2e84-1622-4685-8194-2d108498d90f] autoLoading[0] quantity[100.000000 cSCU] Cargo Box Data: boxSize[1.000000] | unitAmount[1] [Team_CoreGameplayFeatures][Shops][UI]");
            Assert.AreEqual(TradeDirection.Buy, e.Direction);
            Assert.AreEqual(6869.0, e.TotalPrice, 1e-6);
            Assert.AreEqual(100.0, e.Quantity, 1e-6);
            Assert.AreEqual("cSCU", e.QuantityUnit);
            Assert.AreEqual(1.0, e.BoxSize, 1e-6);
        }

        [Test]
        public void CommoditySell()
        {
            var e = ParseSingle<CommodityTradeRequestedEvent>("<2026-11-25T03:13:49.305Z> [Notice] <CEntityComponentCommodityUIProvider::SendCommoditySellRequest> Sending SShopCommoditySellRequest - playerId[100000000001] shopId[926445699176] shopName[SCShop_Admin_lt_base_g] kioskId[926445699175] amount[37243.000000] resourceGUID[d5506a24-5729-4354-81fb-0959173357c4] autoLoading[0] quantity[8] transactionMode[ResourceContainer] Cargo Box Data:  [boxSize[8] | unitAmount[1]] [Team_CoreGameplayFeatures][Shops][UI]");
            Assert.AreEqual(TradeDirection.Sell, e.Direction);
            Assert.AreEqual(37243.0, e.TotalPrice, 1e-6);
            Assert.AreEqual(8.0, e.Quantity, 1e-6);
            Assert.AreEqual("box", e.QuantityUnit);
            Assert.AreEqual(8.0, e.BoxSize, 1e-6);
        }

        [Test]
        public void ShopResult()
        {
            var e = ParseSingle<ShopTransactionResultEvent>("<2026-11-17T01:52:52.131Z> [Notice] <CEntityComponentShopUIProvider::RmShopFlowResponse> Received ShopFlowResponse - playerId[100000000001] shopId[926897445554] shopName[SCShop_Levski_Refinery_Store] kioskId[926897445561] kioskState[BuyRequestProcessing] result[Success] type[Buying] [Team_CoreGameplayFeatures][Shops][UI]");
            Assert.IsTrue(e.Success);
            Assert.AreEqual("Buying", e.TransactionType);
            Assert.AreEqual("SCShop_Levski_Refinery_Store", e.ShopName);
        }

        [Test]
        public void PatternRule_ProducesGenericEvent()
        {
            _parser.AddPatternRules(new PatternRuleSet
            {
                rules = new[]
                {
                    new PatternRuleDefinition
                    {
                        id = "cargo.platform_state",
                        category = "CSCLoadingPlatformManager::OnLoadingPlatformStateChanged",
                        pattern = @"Loading Platform Manager \[(?<platform>[^\]]+)\] Platform state changed to (?<state>\w+)",
                    },
                },
            });

            var e = ParseSingle<GenericLogEvent>("<2026-11-26T22:03:39.563Z> [Notice] <CSCLoadingPlatformManager::OnLoadingPlatformStateChanged> [Loading Platform] Loading Platform Manager [LoadingPlatformManager_FreightElevator_Util_HangarLarge] Platform state changed to OpenIdle [Team_CoreGameplayFeatures][Cargo]");
            Assert.AreEqual("cargo.platform_state", e.RuleId);
            Assert.AreEqual("OpenIdle", e.Fields["state"]);
            Assert.AreEqual("LoadingPlatformManager_FreightElevator_Util_HangarLarge", e.Fields["platform"]);
        }

        [Test]
        public void UnrelatedLinesProduceNothing()
        {
            var events = ParseAll(
                "<2026-11-26T20:41:24.937Z> [Notice] <Stream started> Result: OK(0) [Team_OnlineTech][CigTrace]",
                "[PSOCacheGen] 17 duplicated entries",
                "<2026-11-26T20:41:24.937Z> [Error] <Invalid path> whatever");
            Assert.IsEmpty(events);
            Assert.AreEqual(1, _parser.LinesUnparsed);
        }

        [Test]
        public void ThrowingRuleDoesNotBreakParsing()
        {
            var p = new TelemetryParser().Add(new ThrowingRule());
            var errors = new List<Exception>();
            p.RuleFailed += (r, raw, ex) => errors.Add(ex);
            var output = new List<TelemetryEvent>();
            p.ParseLine("<2026-11-26T20:41:24.937Z> [Notice] <Boom> x", output);
            Assert.IsEmpty(output);
            Assert.AreEqual(1, errors.Count);
        }

        private sealed class ThrowingRule : LogRule
        {
            public override string Id => "boom";
            public override string Category => "Boom";
            public override TelemetryEvent TryParse(in LogLine line) => throw new InvalidOperationException("boom");
        }
    }
}
