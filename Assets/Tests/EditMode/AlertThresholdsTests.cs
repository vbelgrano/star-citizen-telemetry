using System;
using System.Linq;
using NUnit.Framework;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.State;

namespace SCTelemetry.Tests
{
    public class AlertThresholdsTests
    {
        private readonly AlertThresholds _t = AlertThresholds.Default;

        [TestCase(0.36f, AlertLevel.Warning)]   // caso del usuario: hidratación 36/100
        [TestCase(0.15f, AlertLevel.Critical)]
        [TestCase(0.71f, AlertLevel.Normal)]
        public void Thirst(float ratio, AlertLevel expected)
        {
            Assert.AreEqual(expected, AlertThresholds.Low(ratio, _t.ThirstWarn, _t.ThirstCrit));
        }

        [TestCase(36.5f, AlertLevel.Normal)]
        [TestCase(38.5f, AlertLevel.Warning)]
        [TestCase(41f, AlertLevel.Critical)]
        [TestCase(32f, AlertLevel.Critical)]
        public void BodyTemperature(float c, AlertLevel expected) => Assert.AreEqual(expected, _t.BodyTemperature(c));

        [Test]
        public void FuelMinutes_ShipValueOverridesGlobal_ZeroFallsBack()
        {
            var t = new AlertThresholds { FuelMinutesWarn = 10f, FuelMinutesCrit = 3f };
            var left = (TimeSpan?)TimeSpan.FromMinutes(7);
            Assert.AreEqual(AlertLevel.Warning, t.FuelTimeLeft(left), "Sin valor de nave: el global (7 < 10)");

            t.ShipFuelMinutesWarn = 5f; t.ShipFuelMinutesCrit = 2f;
            Assert.AreEqual(AlertLevel.Normal, t.FuelTimeLeft(left), "Nave con 5 min: 7 min es normal");
            Assert.AreEqual(AlertLevel.Critical, t.FuelTimeLeft(TimeSpan.FromMinutes(1)));

            t.ShipFuelMinutesWarn = 0f; t.ShipFuelMinutesCrit = 0f;
            Assert.AreEqual(AlertLevel.Warning, t.FuelTimeLeft(left), "0 = vuelve al global");
        }

        [Test]
        public void GForce_RelativeToShipMax()
        {
            Assert.AreEqual(AlertLevel.Normal, _t.GForce(new Gauge(3f, 9f)));
            Assert.AreEqual(AlertLevel.Warning, _t.GForce(new Gauge(7f, 9f)));
            Assert.AreEqual(AlertLevel.Critical, _t.GForce(new Gauge(8.5f, 9f)));
            Assert.AreEqual(AlertLevel.Normal, _t.GForce(null));
        }

        [Test]
        public void Evaluate_ListsAlertsMostSevereFirst()
        {
            var snap = LiveTelemetrySnapshot.Empty.With(new LiveTelemetryFrame
            {
                Sequence = 1,
                ReceivedAtUtc = DateTime.UtcNow,
                Vehicle = new VehicleTelemetry
                {
                    Name = "RSI_Galaxy_1",
                    Flight = new FlightTelemetry { Instruments = new FlightInstruments { HydrogenFuel = 0.1f, Speed = 0 } },
                    Annunciators = new AnnunciatorPanel { Thrusters = AnnunciatorState.MinorOn, Power = AnnunciatorState.Nominal },
                },
                Actor = new ActorTelemetry
                {
                    Vitals = new ActorVitals
                    {
                        Health = new Gauge(100, 100), Oxygen = new Gauge(1, 1), Hunger = new Gauge(80, 100),
                        Thirst = new Gauge(36, 100), BodyTemperature = new Gauge(36.5f, 100), HeartRate = 60,
                    },
                },
            });

            var alerts = _t.Evaluate(snap, null, new GameState(), vehicleFresh: true, actorFresh: true);
            Assert.AreEqual(AlertLevel.Critical, alerts[0].Level);
            Assert.AreEqual("h2", alerts[0].Key);
            Assert.IsTrue(alerts.Any(a => a.Key == "thirst" && a.Level == AlertLevel.Warning && a.Tab == "piloto"));
            Assert.IsTrue(alerts.Any(a => a.Key == "ann-THR" && a.Level == AlertLevel.Warning));
            Assert.IsFalse(alerts.Any(a => a.Key == "health" || a.Key == "ann-PWR"));
        }

        [Test]
        public void LowAltitude_OnlyWhenFlying()
        {
            LiveTelemetrySnapshot Snap(float radar, bool landed) => LiveTelemetrySnapshot.Empty.With(new LiveTelemetryFrame
            {
                Sequence = 1, ReceivedAtUtc = DateTime.UtcNow,
                Vehicle = new VehicleTelemetry
                {
                    Flight = new FlightTelemetry
                    {
                        State = new FlightState { IsLanded = landed },
                        Instruments = new FlightInstruments { HydrogenFuel = 1, RadarAltitude = radar },
                    },
                },
            });

            Assert.IsFalse(_t.Evaluate(Snap(100, false), null, null, true, false).Any(a => a.Key == "lowalt"));
            Assert.AreEqual(AlertLevel.Warning, _t.Evaluate(Snap(25, false), null, null, true, false).Single(a => a.Key == "lowalt").Level);
            Assert.AreEqual(AlertLevel.Critical, _t.Evaluate(Snap(5, false), null, null, true, false).Single(a => a.Key == "lowalt").Level);
            Assert.IsFalse(_t.Evaluate(Snap(0.5f, true), null, null, true, false).Any(a => a.Key == "lowalt"), "Aterrizada: sin aviso");
        }

        [Test]
        public void Evaluate_IgnoresStaleParts()
        {
            var snap = LiveTelemetrySnapshot.Empty.With(new LiveTelemetryFrame
            {
                Sequence = 1, ReceivedAtUtc = DateTime.UtcNow,
                Vehicle = new VehicleTelemetry { Flight = new FlightTelemetry { Instruments = new FlightInstruments { HydrogenFuel = 0.05f } } },
            });
            Assert.IsEmpty(_t.Evaluate(snap, null, null, vehicleFresh: false, actorFresh: false));
        }

        [Test]
        public void WeaponsAnnunciator_MinorOnIsStatusNotWarning()
        {
            // 4.10.3: WPN pasa a ámbar fijo al encender las armas; no es un fallo
            Assert.AreEqual(AlertLevel.Normal, AlertThresholds.Annunciator("WPN", AnnunciatorState.MinorOn));
            Assert.AreEqual(AlertLevel.Warning, AlertThresholds.Annunciator("WPN", AnnunciatorState.MinorFlashing));
            Assert.AreEqual(AlertLevel.Critical, AlertThresholds.Annunciator("WPN", AnnunciatorState.MajorOn));
            Assert.AreEqual(AlertLevel.Warning, AlertThresholds.Annunciator("PWR", AnnunciatorState.MinorOn));
        }

        [Test]
        public void PowerOff_OnlyMattersInFlight()
        {
            var th = new AlertThresholds();
            Assert.AreEqual(AlertLevel.Normal, th.PowerOff("pp", false, inFlight: false, breathable: true));
            Assert.AreEqual(AlertLevel.Critical, th.PowerOff("pp", false, inFlight: true, breathable: true));
            Assert.AreEqual(AlertLevel.Warning, th.PowerOff("ls", false, true, breathable: true));
            Assert.AreEqual(AlertLevel.Critical, th.PowerOff("ls", false, true, breathable: false));
            Assert.AreEqual(AlertLevel.Warning, th.PowerOff("shg", false, true, true));
            Assert.AreEqual(AlertLevel.Normal, th.PowerOff("wpn", false, true, true), "armas apagadas: normal");
            Assert.AreEqual(AlertLevel.Normal, th.PowerOff("pp", true, true, true), "encendido");
            th.ShieldsOffAlert = false;
            Assert.AreEqual(AlertLevel.Normal, th.PowerOff("she", false, true, true), "regla desactivada");
        }
    }
}
