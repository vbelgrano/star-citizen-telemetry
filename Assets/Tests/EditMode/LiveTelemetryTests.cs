using System;
using System.Collections.Generic;
using NUnit.Framework;
using SCTelemetry.Grpc.Adapters;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.Live;
using Pb = Sc.Game.Telemetry.V1;

namespace SCTelemetry.Tests
{
    public class ProtoV1MapperTests
    {
        public static Pb.TelemetryStreamResponse SampleResponse()
        {
            return new Pb.TelemetryStreamResponse
            {
                Vehicle = new Pb.VehicleFrame
                {
                    State = new Pb.VehicleState
                    {
                        Name = "Cutlass Black",
                        ClassName = "DRAK_Cutlass_Black",
                        Manufacturer = "Drake Interplanetary",
                        Type = Pb.VehicleType.Spaceship,
                        LightsEnabled = true,
                        Doors = new Pb.VehicleDoorState
                        {
                            OpenState = Pb.VehicleDoorState.Types.DoorOpenState.Closed,
                            LockState = Pb.VehicleDoorState.Types.DoorLockState.Locked,
                        },
                        Annunciators = new Pb.VehicleAnnunciator
                        {
                            Pwr = Pb.VehicleAnnunciator.Types.AnnunciatorState.Nominal,
                            Shld = Pb.VehicleAnnunciator.Types.AnnunciatorState.MajorFlashing,
                        },
                        Flight = new Pb.VehicleFlight
                        {
                            State = new Pb.VehicleFlightState
                            {
                                IsLanded = false,
                                Gear = Pb.VehicleComponentDeploymentState.Retracted,
                            },
                            Settings = new Pb.VehicleFlightSettings
                            {
                                IfcsCoupled = new Pb.Availability { Enabled = true, Active = true },
                                IfcsGSafe = new Pb.Availability { Enabled = true, Active = false },
                            },
                            Instruments = new Pb.VehicleFlightInstruments
                            {
                                Speed = 212.5f,
                                HydrogenFuel = 0.75f,
                                QuantumFuel = 0.5f,
                                GMeter = new Pb.Gauge { Current = 1.2f, Max = 9f },
                                Boost = new Pb.VehicleThrusterBoost { Engaged = true, Reserves = 0.4f },
                                Altitude = 1500f,
                                Heading = 270f,
                            },
                        },
                        Power = new Pb.VehiclePowerState { Powerplants = true, ShieldGenerators = true },
                    },
                },
                Weapons = new Pb.WeaponsFrame
                {
                    PresetIndex = 1,
                    PresetName = "Guns",
                    Weapons = { new Pb.WeaponState { Name = "S3 Gatling", IsPowered = true, ReadyToFire = true } },
                    Countermeasures = { new Pb.Countermeasures { Type = Pb.Countermeasures.Types.CountermeasureType.Decoy, Amount = 12 } },
                },
                Actor = new Pb.ActorFrame
                {
                    Vitals = new Pb.ActorVitals { Health = new Pb.Gauge { Current = 80, Max = 100 }, HeartRate = 95 },
                    State = new Pb.ActorState
                    {
                        Locomotion = Pb.ActorLocomotionState.Seated,
                        CrewRole = Pb.ActorCrewRole.Pilot,
                        SeatName = "Pilot",
                        UecBalance = 1234567,
                    },
                    Environment = new Pb.ActorEnvironment { BreathableAtmosphere = true, ExternalTemperature = 21.5f },
                },
                Events = new Pb.EventsFrame
                {
                    Events = { new Pb.GameEvent { Type = Pb.GameEvent.Types.GameEventType.ActorEnterSeat } },
                },
            };
        }

        [Test]
        public void MapsVehicleFlightAndPower()
        {
            var t = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
            var f = ProtoV1Mapper.Map(SampleResponse(), 7, t);

            Assert.AreEqual(7, f.Sequence);
            Assert.AreEqual(t, f.ReceivedAtUtc);

            var v = f.Vehicle;
            Assert.AreEqual("DRAK_Cutlass_Black", v.ClassName);
            Assert.AreEqual(VehicleKind.Spaceship, v.Kind);
            Assert.AreEqual(DoorOpenState.Closed, v.Doors.Open);
            Assert.AreEqual(DoorLockState.Locked, v.Doors.Lock);
            Assert.AreEqual(AnnunciatorState.Nominal, v.Annunciators.Power);
            Assert.AreEqual(AnnunciatorState.MajorFlashing, v.Annunciators.Shields);
            Assert.AreEqual(AnnunciatorState.Unknown, v.Annunciators.Missile);

            Assert.IsFalse(v.Flight.State.IsLanded);
            Assert.AreEqual(DeploymentState.Retracted, v.Flight.State.Gear);
            Assert.IsNull(v.Flight.State.Vtol, "Campo opcional no enviado debe quedar null");
            Assert.IsTrue(v.Flight.Settings.Coupled.Active);
            Assert.IsTrue(v.Flight.Settings.GSafe.Enabled);
            Assert.IsFalse(v.Flight.Settings.GSafe.Active);
            Assert.IsFalse(v.Flight.Settings.Esp.Enabled, "Availability no enviada = deshabilitada");

            var i = v.Flight.Instruments;
            Assert.AreEqual(212.5f, i.Speed);
            Assert.AreEqual(0.75f, i.HydrogenFuel);
            Assert.AreEqual(0.5f, i.QuantumFuel);
            Assert.IsTrue(i.GMeter.HasValue);
            Assert.AreEqual(9f, i.GMeter.Value.Max);
            Assert.IsTrue(i.Boost.Engaged);
            Assert.AreEqual(270f, i.Heading);

            Assert.IsTrue(v.Power.Powerplants);
            Assert.IsTrue(v.Power.ShieldGenerators);
            Assert.IsFalse(v.Power.Engines);
        }

        [Test]
        public void MapsWeaponsActorAndEvents()
        {
            var f = ProtoV1Mapper.Map(SampleResponse(), 1, DateTime.UtcNow);

            Assert.AreEqual("Guns", f.Weapons.PresetName);
            Assert.AreEqual(1, f.Weapons.Weapons.Count);
            Assert.IsTrue(f.Weapons.Weapons[0].ReadyToFire);
            Assert.AreEqual(CountermeasureKind.Decoy, f.Weapons.Countermeasures[0].Kind);
            Assert.AreEqual(12u, f.Weapons.Countermeasures[0].Amount);
            Assert.IsNull(f.Weapons.Settings);

            Assert.AreEqual(0.8f, f.Actor.Vitals.Health.Ratio, 1e-5);
            Assert.AreEqual(LocomotionState.Seated, f.Actor.State.Locomotion);
            Assert.AreEqual(CrewRole.Pilot, f.Actor.State.CrewRole);
            Assert.AreEqual(1234567L, f.Actor.State.UecBalance);
            Assert.IsTrue(f.Actor.Environment.BreathableAtmosphere);

            CollectionAssert.AreEqual(new[] { LiveGameEventKind.ActorEnterSeat }, f.Events);
            Assert.IsNull(f.ForceFeedback);
            Assert.IsNull(f.Turret);
        }

        [Test]
        public void EmptyResponseMapsToEmptyFrame()
        {
            var f = ProtoV1Mapper.Map(new Pb.TelemetryStreamResponse(), 1, DateTime.UtcNow);
            Assert.IsNull(f.Vehicle);
            Assert.IsNull(f.Weapons);
            Assert.IsNull(f.Actor);
            Assert.IsNull(f.Events);
        }

        [Test]
        public void UnknownFutureEnumValueBecomesUnknown()
        {
            var r = new Pb.TelemetryStreamResponse
            {
                Events = new Pb.EventsFrame { Events = { new Pb.GameEvent { Type = (Pb.GameEvent.Types.GameEventType)99 } } },
            };
            var f = ProtoV1Mapper.Map(r, 1, DateTime.UtcNow);
            Assert.AreEqual(LiveGameEventKind.Unknown, f.Events[0]);
        }
    }

    public class LiveSnapshotTests
    {
        [Test]
        public void PartsMissingFromAFrameKeepTheirLastValue()
        {
            var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var full = ProtoV1Mapper.Map(ProtoV1MapperTests.SampleResponse(), 1, t0);
            var actorOnly = new LiveTelemetryFrame
            {
                Sequence = 2,
                ReceivedAtUtc = t0.AddSeconds(1),
                Actor = new ActorTelemetry { State = new ActorStatus { UecBalance = 5 } },
            };

            var s = LiveTelemetrySnapshot.Empty.With(full).With(actorOnly);

            Assert.AreEqual(2, s.FrameCount);
            Assert.AreEqual(2, s.Sequence);
            Assert.AreEqual("DRAK_Cutlass_Black", s.Vehicle.ClassName, "La nave se conserva");
            Assert.AreEqual(t0, s.VehicleUtc);
            Assert.AreEqual(5, s.Actor.State.UecBalance, "El personaje se actualiza");
            Assert.AreEqual(t0.AddSeconds(1), s.ActorUtc);
            Assert.IsTrue(LiveTelemetrySnapshot.IsStale(s.VehicleUtc, TimeSpan.FromMilliseconds(500), t0.AddSeconds(1)));
            Assert.IsFalse(LiveTelemetrySnapshot.IsStale(s.ActorUtc, TimeSpan.FromMilliseconds(500), t0.AddSeconds(1)));
            Assert.IsTrue(LiveTelemetrySnapshot.IsStale(s.TurretUtc, TimeSpan.FromSeconds(10), t0), "Nunca recibido = obsoleto");
        }

        [Test]
        public void PipelinePublishesGameEventsAndConnectionChanges()
        {
            var source = new FakeLiveSource();
            var bus = new EventBus();
            var received = new List<TelemetryEvent>();
            bus.AnyEvent += received.Add;

            using (var p = new LiveTelemetryPipeline(source))
            {
                p.Start();
                source.Raise(LiveConnectionState.Streaming, "test");
                source.Push(new LiveTelemetryFrame
                {
                    Sequence = 1,
                    ReceivedAtUtc = DateTime.UtcNow,
                    Events = new[] { LiveGameEventKind.ActorDead, LiveGameEventKind.ActorRespawn },
                });

                Assert.AreEqual(1, p.Snapshot.FrameCount);
                Assert.AreEqual(3, p.Drain(bus));
            }

            Assert.IsInstanceOf<LiveConnectionChangedEvent>(received[0]);
            Assert.AreEqual(LiveConnectionState.Streaming, ((LiveConnectionChangedEvent)received[0]).State);
            Assert.AreEqual(LiveGameEventKind.ActorDead, ((LiveGameEvent)received[1]).Kind);
            Assert.AreEqual(LiveGameEventKind.ActorRespawn, ((LiveGameEvent)received[2]).Kind);
            Assert.AreNotEqual(default(DateTime), received[1].Timestamp);
        }

        private sealed class FakeLiveSource : ILiveTelemetrySource
        {
            public event Action<LiveTelemetryFrame> FrameReceived;
            public event Action<LiveConnectionState, string> StateChanged;
            public LiveConnectionState State { get; private set; }
            public string Description => "fake";
            public void Start() { }
            public void Stop() { }
            public void Dispose() { }
            public void Push(LiveTelemetryFrame f) => FrameReceived?.Invoke(f);
            public void Raise(LiveConnectionState s, string d) { State = s; StateChanged?.Invoke(s, d); }
        }
    }
}
