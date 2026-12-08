using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.Parsing;
using SCTelemetry.Telemetry.State;

namespace SCTelemetry.Tests
{
    /// <summary>Avisos del HUD con datos (lesiones, refinería, grupo, canal, hangar). Textos reales de Game.log 4.10.</summary>
    public class GameStateNotificationsTests
    {
        private GameState _s;
        private TelemetryParser _parser;
        private int _sec;

        [SetUp]
        public void SetUp()
        {
            _s = new GameState();
            _parser = TelemetryParser.CreateDefault();
            _sec = 0;
            Feed("<2026-11-26T20:41:53.107Z> [Notice] <Channel Connection Complete> map=\"megamap\" gamerules=\"SC_Frontend\" hostType=\"GameClient\" nickname=\"TestPilot\" playerGEID=100000000001 uptime_secs=0.004 [Team_Network][Network][Gateway]");
        }

        private void Feed(params string[] lines)
        {
            var events = new List<TelemetryEvent>();
            foreach (var l in lines) _parser.ParseLine(l, events);
            _parser.Flush(events);
            foreach (var e in events) _s.Apply(e);
        }

        /// <summary>Aviso tal cual lo escribe el juego; si lleva '\n', en dos líneas como en el log real.</summary>
        private void Notify(string text)
        {
            string ts = $"<2026-11-26T21:{_sec / 60:00}:{_sec % 60:00}.100Z>";
            _sec++;
            const string tail = "\" [7] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]";
            int nl = text.IndexOf('\n');
            if (nl < 0)
                Feed($"{ts} [Notice] <SHUDEvent_OnNotification> Added notification \"{text}{tail}");
            else
                Feed($"{ts} [Notice] <SHUDEvent_OnNotification> Added notification \"{text.Substring(0, nl)}",
                     $"{ts} {text.Substring(nl + 1)}{tail}");
        }

        [Test]
        public void Injury_English_And_Spanish_MedBedEntryKeepsInjuries()
        {
            Notify("Minor Injury Detected - Left arm - Tier 3 Treatment Required: ");
            Notify("Lesión moderada detectada - Pierna derecha - Tratamiento de nivel 2 requerido: ");
            Assert.AreEqual(2, _s.Injuries.Count);
            var arm = _s.Injuries.First(i => i.BodyPart == "Left arm");
            Assert.AreEqual("leve", arm.Severity);
            Assert.AreEqual(3, arm.Tier);
            var leg = _s.Injuries.First(i => i.BodyPart == "Pierna derecha");
            Assert.AreEqual("moderada", leg.Severity);
            Assert.AreEqual(2, leg.Tier);

            // Misma parte otra vez: sustituye, no duplica
            Notify("Major Injury Detected - Left arm - Tier 1 Treatment Required: ");
            Assert.AreEqual(2, _s.Injuries.Count);
            Assert.AreEqual("grave", _s.Injuries.First(i => i.BodyPart == "Left arm").Severity);

            Notify("Partial Paralysis : You arms are experiencing Partial Paralysis: ");
            Assert.IsTrue(_s.Injuries.Any(i => i.IsParalysis));

            // Tumbarse restaura la salud, no cura las lesiones (eso lo dice la cirugía, ver LogSignalTests)
            Notify("Cama medica: La cama ha restaurado tu salud: ");
            Assert.AreEqual(2, _s.Injuries.Count);
            Assert.IsFalse(_s.Injuries.Any(i => i.IsParalysis));
        }

        [Test]
        public void Refinery_Completed_EnglishAndSpanish()
        {
            Notify("A Refinery Work Order has been Completed at Levski: ");
            Notify("Se completo una orden de trabajo de refineria en HUR-L1 Estación Green Glade: ");
            Assert.AreEqual(2, _s.RefineryOrders.Count);
            Assert.AreEqual("HUR-L1 Estación Green Glade", _s.RefineryOrders[0].Location);
            Assert.AreEqual("Levski", _s.RefineryOrders[1].Location);
            Assert.AreEqual(TimelineCategory.Economy, _s.Timeline[0].Category);
        }

        [Test]
        public void Party_JoinLeaderLeft_English()
        {
            Notify("New Member Joined\nWingmanOne has joined the party.:");
            Notify("New Member Joined\nOtherGuy has joined the party.:");
            Assert.AreEqual(2, _s.GroupMembers.Count);

            Notify("New Party Leader\nWingmanOne is now party leader.:");
            Assert.AreEqual("WingmanOne", _s.GroupLeader);

            Notify("Member Left\nWingmanOne has left the party.:");
            Assert.AreEqual(1, _s.GroupMembers.Count);
            Assert.IsNull(_s.GroupLeader);

            Notify("Party Disbanded\nThe party has been disbanded.:");
            Assert.AreEqual(0, _s.GroupMembers.Count);
        }

        [Test]
        public void Party_Spanish_And_MeIsNotAMember()
        {
            Notify("Nuevo miembro se unió\nwingman_two se ha unido a canal 'RSI Galaxy : TestPilot'.:");
            Notify("Nuevo líder de grupo\nTestPilot ahora es lider de grupo.:");
            Assert.AreEqual(1, _s.GroupMembers.Count);
            Assert.AreEqual("wingman_two", _s.GroupMembers[0].Name);
            Assert.AreEqual("TestPilot", _s.GroupLeader);
            Assert.AreEqual("Ahora eres el líder del grupo", _s.Timeline[0].Text);

            Notify("Miembro dejó el grupo\nwingman_two ha dejado el canal 'RSI Aurora Mk II : TestPilot'.:");
            Assert.AreEqual(0, _s.GroupMembers.Count);
        }

        [Test]
        public void Party_CreatedWithMarkers_ThenDisbanded()
        {
            // Secuencia real 4.10.3: crear la party no dice quién entra; solo llegan los marcadores (ids)
            Notify("Has creado\ngrupo: ");
            Feed("<2026-11-29T17:26:58.240Z> [Notice] <CPartyMarkerComponent RWES> Streamed in party marker id 927344091419. TrackedEntityId: 100000000001 [Team_GameServices][EntitySubscription]",
                 "<2026-11-29T17:26:58.313Z> [Notice] <CPartyMarkerComponent RWES> Streamed in party marker id 926146891438. TrackedEntityId: 100000000002 [Team_GameServices][EntitySubscription]");
            Assert.IsTrue(_s.InParty);
            Assert.AreEqual("TestPilot", _s.GroupLeader);
            Assert.AreEqual(1, _s.PartyNearby, "el marcador propio no cuenta");

            Feed("<2026-11-29T17:33:44.869Z> [Notice] <CPartyMarkerComponent UFES> Streaming out party marker id 926146891438. TrackedEntityId: 100000000002 [Team_GameServices][EntitySubscription]");
            Assert.AreEqual(0, _s.PartyNearby);
            Assert.IsTrue(_s.InParty);

            Notify("Grupo disuelto\nEl grupo ha sido disuelto.: ");
            Assert.IsFalse(_s.InParty);
            Assert.IsNull(_s.GroupLeader);
        }

        [Test]
        public void QuantumCalibration_ByMember()
        {
            Notify("Quantum Travel Calibration Started By WingmanOne: ");
            Assert.AreEqual("WingmanOne", _s.GroupMembers.Single().Name);
            Assert.AreEqual("calibra un salto", _s.GroupMembers[0].LastActivity);
            Notify("Calibración de salto cuántico completada por WingmanOne: ");
            Assert.AreEqual("salto calibrado", _s.GroupMembers[0].LastActivity);
            Assert.AreEqual(TimelineCategory.Quantum, _s.Timeline[0].Category);
        }

        [Test]
        public void CrewChannel_JoinAndLeave()
        {
            Notify("Te has unido a canal 'RSI Galaxy : TestPilot'.\n:");
            Assert.AreEqual("RSI Galaxy", _s.CrewChannelShip);
            Assert.AreEqual("TestPilot", _s.CrewChannelOwner);
            Assert.AreEqual("Canal de tu nave: RSI Galaxy", _s.Timeline[0].Text);

            Notify("You have joined channel 'Drake Dragonfly Star Kitten : Amigo'.: ");
            Assert.AreEqual("Drake Dragonfly Star Kitten", _s.CrewChannelShip);
            Assert.AreEqual("Amigo", _s.CrewChannelOwner);

            Notify("You have left the channel 'Drake Dragonfly Star Kitten : Amigo'.: ");
            Assert.IsNull(_s.CrewChannelShip);
        }

        [Test]
        public void Hangar_QueueThenReady()
        {
            Notify("Joined hangar queue.\nYour place: 1. Max. estimated wait: 100.000000 s.: ");
            Assert.AreEqual(1, _s.HangarQueuePlace);
            Assert.AreEqual(100.0, _s.HangarQueueWaitSeconds);
            Assert.IsNull(_s.HangarReadyUtc);

            Notify("Solicitud de hangar completada: ");
            Assert.IsNotNull(_s.HangarReadyUtc);
            Assert.IsNull(_s.HangarQueuePlace);
        }

        [Test]
        public void Mission_AbandonedViaEndMission()
        {
            // Secuencia real de Game.log 4.10.3: se acepta y se abandona sin aviso del HUD
            Feed("<2026-11-29T13:10:22.025Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Contrato aceptado: Primer transporte en el sistema <EM4>[25 Rep]</EM4>: \" [1] to queue. New queue size: 1, MissionId: [3acbe5de-6891-4bf0-b04f-94df2aa181ad], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]");
            Assert.AreEqual(1, _s.ActiveMissions);

            Feed("<2026-11-29T16:46:37.379Z> [Notice] <EndMission> Ending mission for player. MissionId[3acbe5de-6891-4bf0-b04f-94df2aa181ad] Player[TestPilot] PlayerId[100000000001] CompletionType[Abandon] Reason[Player left] [Team_MissionFeatures][Missions]");
            Assert.AreEqual(0, _s.ActiveMissions);
            Assert.AreEqual(1, _s.AbandonedMissions);
            Assert.AreEqual(MissionStatus.Abandoned, _s.Missions[0].Status);
            StringAssert.StartsWith("Contrato abandonado: Primer transporte", _s.Timeline[0].Text);
        }

        [Test]
        public void Mission_EndMissionComplete_DoesNotDuplicateTimeline()
        {
            const string mid = "286a3a67-a2d3-4033-8e7f-1b167c9a3219";
            Feed($"<2026-09-11T21:17:08.219Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Contract Accepted:  Orison Platforms Under Attack: \" [241] to queue. New queue size: 1, MissionId: [{mid}], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]");
            Feed($"<2026-09-11T21:22:50.000Z> [Notice] <SHUDEvent_OnNotification> Added notification \"Contract Complete: Orison Platforms Under Attack: \" [259] to queue. New queue size: 1, MissionId: [{mid}], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]");
            int count = _s.Timeline.Count;
            Feed($"<2026-09-11T21:22:52.386Z> [Notice] <EndMission> Ending mission for player. MissionId[{mid}] Player[TestPilot] PlayerId[100000000001] CompletionType[Complete] Reason[Mission Ended] [Team_MissionFeatures][Missions]");
            Assert.AreEqual(count, _s.Timeline.Count);
            Assert.AreEqual(1, _s.CompletedMissions);
        }

        [Test]
        public void OrdinaryNotification_StillClassified()
        {
            int before = _s.Timeline.Count;
            Notify("Entrando a la Zona de Armisticio - Combate Prohibido: ");
            Assert.Greater(_s.Timeline.Count, before);
            Assert.AreEqual(0, _s.Injuries.Count);
            Assert.AreEqual(0, _s.GroupMembers.Count);
        }

        [Test]
        public void Party_NameLearnedFromJoinAndMarker()
        {
            long learnedId = 0; string learnedName = null;
            _s.PartyNameLearned += (id, n) => { learnedId = id; learnedName = n; };
            Notify("Nuevo miembro se unió\nwingman_two se ha unido a grupo.:");
            Feed("<2026-11-26T21:00:01.500Z> [Notice] <CPartyMarkerComponent RWES> Streamed in party marker id 926018995635. TrackedEntityId: 100000000002 [Team_GameServices][EntitySubscription]");
            var peer = _s.PartyPeers.Single();
            Assert.AreEqual("wingman_two", peer.Name);
            Assert.IsTrue(peer.Nearby);
            Assert.AreEqual(100000000002L, learnedId);
            Assert.AreEqual("wingman_two", learnedName);
        }

        [Test]
        public void Party_UnnamedPeer_GetsSavedName()
        {
            _s.SetPartyName(100000000002L, "Amigo");
            Notify("Has creado\ngrupo: ");
            Feed("<2026-11-26T21:00:05.000Z> [Notice] <CPartyMarkerComponent RWES> Streamed in party marker id 926018995635. TrackedEntityId: 100000000002 [Team_GameServices][EntitySubscription]",
                 "<2026-11-26T21:00:09.000Z> [Notice] <CPartyMarkerComponent RWES> Streamed in party marker id 926018995636. TrackedEntityId: 100000000003 [Team_GameServices][EntitySubscription]");
            Assert.AreEqual("Amigo", _s.PartyPeers.Single(x => x.PlayerId == 100000000002L).Name);
            Assert.IsNull(_s.PartyPeers.Single(x => x.PlayerId == 100000000003L).Name);
            Assert.AreEqual(2, _s.PartyNearby);
        }
    }
}
