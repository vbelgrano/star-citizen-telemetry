using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.Parsing;
using SCTelemetry.Telemetry.State;

namespace SCTelemetry.Tests
{
    /// <summary>Señales sueltas del log (líneas reales de 4.10 con nombres e ids sustituidos).</summary>
    public class LogSignalTests
    {
        private GameState _s;
        private TelemetryParser _parser;

        private const string Dead =
            "<2026-10-27T21:14:06.888Z> [Notice] <[ActorState] Dead> [ACTOR STATE][CSCActorControlStateDead::PrePhysicsUpdate] Actor 'TestPilot' [1] " +
            "ejected from zone 'KRIG_P52_Merlin_200000000395' [200000000395] to zone 'SolarSystem_200000000001' [200000000001] " +
            "due to previous zone being in a destroyed vehicle with detached interior. [Team_ActorFeatures][Actor]";

        private const string Obstruction =
            "<2026-09-11T20:04:11.188Z> [Notice] <Found Obstruction while Routing - Routing Around> [ItemNavigation][CL][13180] | NOT AUTH | " +
            "RSI_Constellation_Andromeda_825591212414[825591212414]|CSCItemNavigation::ProcessNextNodeForRouteRecursive|" +
            "Found obsruction while routing from Crusader to Mining Base #R75-5PZ Routing around Obstructing Entity OOC_Stanton_2_Crusader [Team_CGP4][QuantumTravel]";

        private const string Queue =
            "<2026-11-12T20:48:05.409Z> [Notice] <AccountLoginQueueStatus> Received a queue status update message with values: " +
            "queue name global - position 4565 - eta (seconds) 3646 [Team_GameServices][Login]";

        private const string Fleet =
            "<2026-09-11T18:32:01.263Z> [Notice] <VehicleListQuery> Fetching vehicle list for player 1 completed. " +
            "Retrieved 19 entitlements out of 19 vehicules. [Team_GameServices][ASOP][Entitlement][Insurance]";

        private static string MedBed(bool head, bool torso, bool leftArm) =>
            "<2026-09-11T22:41:12.105Z> [Notice] <MED BED HEAL> Actor: TestPilot (Non-Authoritative CLIENT: TestPilot) | " +
            "[CEntityComponentMedBed::HandleComponentEvent:1101] | -> Perform surgery event Success, med bed name: Bed_Single_Medical_Instance_Hospital_SOO003, " +
            $"vehicle name: none, head: {head.ToString().ToLower()} torso: {torso.ToString().ToLower()} leftArm: {leftArm.ToString().ToLower()} " +
            "rightArm: false leftLeg: false rightLeg: false [Team_ActorFeatures][Actor]";

        private static string Injury(string part) =>
            "<2026-09-11T22:30:00.000Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Minor Injury Detected - " + part +
            " - Tier 3 Treatment Required: \" [9] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]";

        [SetUp]
        public void SetUp()
        {
            _s = new GameState();
            _parser = TelemetryParser.CreateDefault();
        }

        private List<TelemetryEvent> Log(params string[] lines)
        {
            var events = new List<TelemetryEvent>();
            foreach (var l in lines) _parser.ParseLine(l, events);
            _parser.Flush(events);
            foreach (var e in events) _s.Apply(e);
            return events;
        }

        [Test]
        public void Death_in_a_destroyed_vehicle_counts_once()
        {
            var ev = Log(Dead).OfType<ActorDiedInVehicleEvent>().Single();
            Assert.AreEqual("TestPilot", ev.Actor);
            Assert.AreEqual("KRIG_P52_Merlin_200000000395", ev.Zone);
            Assert.AreEqual(1, _s.Deaths);

            Log(Dead); // el mismo suceso repetido enseguida
            Assert.AreEqual(1, _s.Deaths);
            Assert.IsTrue(_s.Timeline.Any(x => x.Text.StartsWith("Has muerto al destruirse")));
        }

        [Test]
        public void Route_obstruction_is_parsed_and_not_repeated()
        {
            var ev = Log(Obstruction).OfType<RouteObstructedEvent>().Single();
            Assert.AreEqual("Crusader", ev.From);
            Assert.AreEqual("Mining Base #R75-5PZ", ev.To);
            Assert.AreEqual("OOC_Stanton_2_Crusader", ev.Obstacle);

            Log(Obstruction, Obstruction);
            Assert.AreEqual(1, _s.Timeline.Count(x => x.Text.Contains("obstrucción")));
        }

        [Test]
        public void The_plain_obstruction_category_is_ignored_because_it_repeats_the_same_data()
        {
            Assert.IsEmpty(Log(Obstruction.Replace("Found Obstruction while Routing - Routing Around", "Found Obstruction while Routing"))
                .OfType<RouteObstructedEvent>());
        }

        [Test]
        public void Login_queue_is_kept()
        {
            var ev = Log(Queue).OfType<LoginQueueEvent>().Single();
            Assert.AreEqual(4565, ev.Position);
            Assert.AreEqual(3646, ev.EtaSeconds);
            Assert.AreEqual(4565, _s.LoginQueuePosition);
            Assert.AreEqual(3646, _s.LoginQueueEtaSeconds);
        }

        [Test]
        public void Fleet_size_is_kept()
        {
            var ev = Log(Fleet).OfType<VehicleListEvent>().Single();
            Assert.AreEqual(19, ev.Entitlements);
            Assert.AreEqual(19, _s.FleetVehicles);
        }

        [Test]
        public void Med_bed_only_clears_the_treated_parts()
        {
            Log(Injury("Torso"), Injury("Left arm"));
            Assert.AreEqual(2, _s.Injuries.Count);

            Log(MedBed(head: false, torso: true, leftArm: false));
            Assert.AreEqual(1, _s.Injuries.Count);
            Assert.AreEqual("Left arm", _s.Injuries[0].BodyPart);

            Log(MedBed(head: false, torso: false, leftArm: true));
            Assert.AreEqual(0, _s.Injuries.Count);
        }

        [Test]
        public void Med_bed_with_nothing_selected_changes_nothing()
        {
            Log(Injury("Torso"));
            Log(MedBed(false, false, false));
            Assert.AreEqual(1, _s.Injuries.Count);
        }
    }
}
