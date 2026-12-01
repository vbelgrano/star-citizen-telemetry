using System;
using System.Linq;
using NUnit.Framework;
using SCTelemetry.Grpc.Adapters;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.State;
using Pb = Sc.Game.Telemetry.V1;

namespace SCTelemetry.Tests
{
    /// <summary>Campos añadidos en el esquema 5.0 (PTU 5.0.202). Con 4.10.3 no llegan y quedan null.</summary>
    public class Live50Tests
    {
        public static Pb.TelemetryStreamResponse Sample50()
        {
            var r = ProtoV1MapperTests.SampleResponse();
            r.Header = new Pb.FrameHeader { Sequence = 42, GameTimeUnixMs = 1795900000000 };
            var v = r.Vehicle.State;
            v.Shields = new Pb.VehicleShields { Level = 0.8f, Faces = { 0.9f, 0.7f } };
            v.Health = 0.95f;
            v.MasterMode = new Pb.VehicleMasterModeState { Mode = Pb.VehicleMasterMode.Scm, Spooled = true };
            v.QuantumTravel = new Pb.VehicleQuantumTravel
            {
                State = Pb.QuantumTravelState.Traveling,
                SpoolRatio = 1,
                CalibrationRatio = 1,
                Destination = new Pb.LocationName { Id = "Stanton2_Orison", DisplayName = "Orison" },
                EtaSeconds = 42.5f,
                RemainingDistanceM = 12_500_000,
            };
            var a = r.Actor.State;
            a.OperatorMode = Pb.ActorOperatorMode.QuantumNavigation;
            a.Location = new Pb.ActorLocation
            {
                Hierarchy =
                {
                    new Pb.LocationName { Id = "Stanton", DisplayName = "Stanton" },
                    new Pb.LocationName { Id = "Stanton2", DisplayName = "Crusader" },
                    new Pb.LocationName { Id = "RR_CRU_LEO", DisplayName = "Seraphim Station" },
                },
                Jurisdiction = new Pb.LocationName { Id = "crusader", DisplayName = "Crusader Industries" },
                ArmisticeZone = true,
            };
            a.TrackedContract = new Pb.ActorContract
            {
                Revision = 3,
                Details = new Pb.ContractDetails
                {
                    ContractId = "c-1",
                    Title = "Entrega en Orison",
                    GiverName = "Covalex",
                    CurrentObjective = new Pb.ContractObjective { Text = "Recoge el paquete" },
                    ObjectivesCompleted = 1,
                    ObjectivesTotal = 3,
                    EndsAtUnixMs = 1795903600000,
                },
            };
            a.CrimeStat = 2;
            a.PlayerName = "TestPilot";
            r.Game = new Pb.GameFrame
            {
                State = Pb.GameState.InGame,
                GameMode = "PU",
                Debug = new Pb.GameDebugInfo
                {
                    Fps = 58, FrameTimeMs = 17.2f, ShardName = "EU-14",
                    Network = new Pb.NetworkStats { PingMs = 35, PacketLossPercent = 0.1f },
                    Server = new Pb.ServerPerformance { Fps = 12, HitchCount = 3 },
                },
            };
            return r;
        }

        [Test]
        public void MapsNewVehicleFields()
        {
            var f = ProtoV1Mapper.Map(Sample50(), 1, DateTime.UtcNow);
            var v = f.Vehicle;
            Assert.AreEqual(0.8f, v.Shields.Level);
            CollectionAssert.AreEqual(new[] { 0.9f, 0.7f }, v.Shields.Faces);
            Assert.AreEqual(0.95f, v.Health);
            Assert.AreEqual(VehicleMasterMode.Scm, v.MasterMode.Mode);
            Assert.IsTrue(v.MasterMode.Spooled);
            Assert.AreEqual(QuantumTravelState.Traveling, v.QuantumTravel.State);
            Assert.AreEqual("Orison", v.QuantumTravel.Destination.DisplayName);
            Assert.AreEqual(42.5f, v.QuantumTravel.EtaSeconds);
            Assert.AreEqual(12_500_000d, v.QuantumTravel.RemainingDistanceMeters);
        }

        [Test]
        public void MapsNewActorAndGameFields()
        {
            var f = ProtoV1Mapper.Map(Sample50(), 1, DateTime.UtcNow);
            var st = f.Actor.State;
            Assert.AreEqual(OperatorMode.QuantumNavigation, st.OperatorMode);
            Assert.AreEqual("Seraphim Station", st.Location.Current.DisplayName);
            Assert.AreEqual(3, st.Location.Hierarchy.Count);
            Assert.AreEqual("Crusader Industries", st.Location.Jurisdiction.DisplayName);
            Assert.IsTrue(st.Location.ArmisticeZone);
            Assert.AreEqual("Entrega en Orison", st.TrackedContract.Details.Title);
            Assert.AreEqual("Recoge el paquete", st.TrackedContract.Details.CurrentObjective);
            Assert.AreEqual(3u, st.TrackedContract.Details.ObjectivesTotal);
            Assert.IsNotNull(st.TrackedContract.Details.EndsAtUtc);
            Assert.AreEqual(2u, st.CrimeStat);

            Assert.AreEqual(42ul, f.ServerSequence);
            Assert.IsNotNull(f.GameTimeUtc);
            Assert.AreEqual(GameStateKind.InGame, f.Game.State);
            Assert.AreEqual("EU-14", f.Game.Debug.ShardName);
            Assert.AreEqual(35f, f.Game.Debug.PingMs);
            Assert.AreEqual(3u, f.Game.Debug.ServerHitches);
            Assert.IsNull(f.Game.Debug.GpuMs, "Opcional no enviado");
        }

        [Test]
        public void Schema4103Response_LeavesNewFieldsNull()
        {
            // Una respuesta de 4.10.3 no trae ninguno de los campos nuevos.
            var r = ProtoV1MapperTests.SampleResponse();
            r.Vehicle.State.Flight.Instruments.ClearQuantumFuel();
            var f = ProtoV1Mapper.Map(r, 1, DateTime.UtcNow);
            Assert.IsNull(f.Vehicle.Shields);
            Assert.IsNull(f.Vehicle.Health);
            Assert.IsNull(f.Vehicle.MasterMode);
            Assert.IsNull(f.Vehicle.QuantumTravel);
            Assert.IsNull(f.Vehicle.Flight.Instruments.QuantumFuel);
            Assert.IsNull(f.Actor.State.OperatorMode);
            Assert.IsNull(f.Actor.State.Location);
            Assert.IsNull(f.Game);
            Assert.IsNull(f.ServerSequence);
        }

        [Test]
        public void FltMaxAltitude_MeansNotApplicable()
        {
            // Visto en vivo (4.10.3, Galaxy en el hangar): altitud y altitud radar = 340.282.300.000.000.000.000…
            var r = ProtoV1MapperTests.SampleResponse();
            r.Vehicle.State.Flight.Instruments.Altitude = float.MaxValue;
            r.Vehicle.State.Flight.Instruments.RadarAltitude = float.MaxValue;
            var i = ProtoV1Mapper.Map(r, 1, DateTime.UtcNow).Vehicle.Flight.Instruments;
            Assert.IsNull(i.Altitude);
            Assert.IsNull(i.RadarAltitude);

            r.Vehicle.State.Flight.Instruments.RadarAltitude = 12.1f;
            Assert.AreEqual(12.1f, ProtoV1Mapper.Map(r, 1, DateTime.UtcNow).Vehicle.Flight.Instruments.RadarAltitude);
        }

        [Test]
        public void GameState_Uses50DataOverLog()
        {
            var s = new GameState();
            var frame = ProtoV1Mapper.Map(Sample50(), 1, DateTime.UtcNow);
            s.ApplyLive(LiveTelemetrySnapshot.Empty.With(frame), DateTime.UtcNow);

            Assert.IsTrue(s.LocationFromLive);
            Assert.AreEqual("Seraphim Station", s.LocationName);
            Assert.AreEqual("Crusader Industries", s.Jurisdiction);
            Assert.AreEqual(true, s.InArmistice);
            Assert.AreEqual("Entrega en Orison", s.TrackedContract.Title);
            Assert.AreEqual(2u, s.CrimeStat);
            Assert.AreEqual("TestPilot", s.Nickname);
            Assert.AreEqual("EU-14", s.ShardName);
            Assert.AreEqual(GameMode.PersistentUniverse, s.Mode);
            Assert.AreEqual(QuantumTravelState.Traveling, s.LiveQuantum.State);
            Assert.IsTrue(s.Timeline.Any(e => e.Text == "Salto cuántico hacia Orison"));
            Assert.IsTrue(s.Timeline.Any(e => e.Text == "Contrato seguido: Entrega en Orison"));

            // Un inventario local de Game.log ya no pisa la ubicación precisa de gRPC.
            var parser = SCTelemetry.Telemetry.Parsing.TelemetryParser.CreateDefault();
            var evs = new System.Collections.Generic.List<SCTelemetry.Telemetry.TelemetryEvent>();
            parser.ParseLine("<2026-11-28T22:00:00.000Z> [Notice] <RequestLocationInventory> Player[TestPilot] requested inventory for Location[Stanton1_Lorville] [Team_CoreGameplayFeatures][Inventory]", evs);
            s.Apply(evs[0]);
            Assert.AreEqual("Seraphim Station", s.LocationName);
        }

        [Test]
        public void GameState_QuantumEtaChangesDoNotBumpVersion()
        {
            var s = new GameState();
            var r = Sample50();
            var snap = LiveTelemetrySnapshot.Empty.With(ProtoV1Mapper.Map(r, 1, DateTime.UtcNow));
            s.ApplyLive(snap, DateTime.UtcNow);
            int v = s.Version;

            r.Vehicle.State.QuantumTravel.EtaSeconds = 30f;
            r.Vehicle.State.QuantumTravel.RemainingDistanceM = 9_000_000;
            snap = snap.With(ProtoV1Mapper.Map(r, 2, DateTime.UtcNow));
            s.ApplyLive(snap, DateTime.UtcNow);
            Assert.AreEqual(v, s.Version, "ETA/distancia se leen del snapshot; no deben forzar refrescos del estado");
        }
    }
}
