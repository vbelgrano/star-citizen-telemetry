using System;
using System.Collections.Generic;
using NUnit.Framework;
using SCTelemetry.Telemetry.Live;

namespace SCTelemetry.Tests
{
    public class LiveTrendsTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
        private LiveTelemetrySnapshot _snap = LiveTelemetrySnapshot.Empty;
        private long _seq;

        private LiveTelemetrySnapshot Frame(double seconds, float speed, float h2, float? g = 1f, string vehicle = "RSI_Galaxy_1", float? alt = 1000f)
        {
            _snap = _snap.With(new LiveTelemetryFrame
            {
                Sequence = ++_seq,
                ReceivedAtUtc = T0.AddSeconds(seconds),
                Vehicle = new VehicleTelemetry
                {
                    Name = vehicle,
                    ClassName = "RSI_Galaxy",
                    Flight = new FlightTelemetry
                    {
                        Instruments = new FlightInstruments
                        {
                            Speed = speed, HydrogenFuel = h2, Altitude = alt, QuantumFuel = 0.5f,
                            GMeter = g.HasValue ? new Gauge(g.Value, 9) : (Gauge?)null,
                        },
                    },
                },
            });
            return _snap;
        }

        [Test]
        public void SamplesAtTwoHertz_AndTracksMaxima()
        {
            var t = new LiveTrends();
            for (int i = 0; i < 40; i++) // 10 s a 4 Hz → 20 muestras
            {
                double s = i * 0.25;
                t.Add(Frame(s, speed: i, h2: 1f, g: i == 5 ? 25f : 1.5f), T0.AddSeconds(s));
            }
            Assert.AreEqual(20, t.Speed.Count);
            Assert.AreEqual(38f, t.MaxSpeed);
            Assert.AreEqual(1.5f, t.MaxG, "El pico de 25 g al encender se ignora");
        }

        [Test]
        public void HydrogenConsumption_AndTimeLeft()
        {
            var t = new LiveTrends();
            // Consumo constante: 1 % por minuto, partiendo del 50 %.
            for (int i = 0; i <= 120; i++)
            {
                double s = i * 0.5;
                float h2 = 0.5f - (float)(0.01 * s / 60.0);
                t.Add(Frame(s, 100, h2), T0.AddSeconds(s));
            }
            Assert.IsNotNull(t.HydrogenPerMinute);
            Assert.AreEqual(0.01, t.HydrogenPerMinute.Value, 0.0005);
            Assert.AreEqual(49, t.HydrogenTimeLeft.Value.TotalMinutes, 1.5);
        }

        [Test]
        public void NoConsumption_WhenFuelConstant()
        {
            var t = new LiveTrends();
            for (int i = 0; i <= 60; i++) t.Add(Frame(i * 0.5, 0, 0.8f), T0.AddSeconds(i * 0.5));
            Assert.IsNull(t.HydrogenPerMinute);
            Assert.IsNull(t.HydrogenTimeLeft);
        }

        [Test]
        public void Refuel_ResetsConsumptionWindow()
        {
            var t = new LiveTrends();
            for (int i = 0; i <= 80; i++)
            {
                double s = i * 0.5;
                t.Add(Frame(s, 100, 0.5f - (float)(0.02 * s / 60.0)), T0.AddSeconds(s));
            }
            Assert.IsNotNull(t.HydrogenPerMinute);
            // Repostaje al 100 % y depósito estable: deja de haber consumo (no mezcla la ventana anterior).
            for (int i = 81; i <= 140; i++) t.Add(Frame(i * 0.5, 0, 1f), T0.AddSeconds(i * 0.5));
            Assert.IsNull(t.HydrogenPerMinute);
        }

        [Test]
        public void Distance_IntegratesSpeed()
        {
            var t = new LiveTrends();
            for (int i = 0; i <= 20; i++) t.Add(Frame(i * 0.5, 200, 1f), T0.AddSeconds(i * 0.5)); // 10 s a 200 m/s
            Assert.AreEqual(2000, t.DistanceMeters, 1);
        }

        [Test]
        public void VehicleChange_ResetsFuelData_ButKeepsSessionMaxima()
        {
            var t = new LiveTrends();
            for (int i = 0; i <= 60; i++) t.Add(Frame(i * 0.5, 300, 0.9f - i * 0.001f), T0.AddSeconds(i * 0.5));
            Assert.Greater(t.Hydrogen.Count, 0);
            t.Add(Frame(31, 10, 0.5f, vehicle: "DRAK_Golem_2"), T0.AddSeconds(31));
            Assert.AreEqual(1, t.Hydrogen.Count);
            Assert.AreEqual(300f, t.MaxSpeed);
        }

        [Test]
        public void IgnoresStaleOrMissingVehicle()
        {
            var t = new LiveTrends();
            t.Add(Frame(0, 50, 1f), T0.AddSeconds(10)); // trama de hace 10 s
            Assert.AreEqual(0, t.Speed.Count);
            t.Add(LiveTelemetrySnapshot.Empty, T0);
            Assert.AreEqual(0, t.Speed.Count);
        }

        [Test]
        public void Series_RingBufferAndCopySince()
        {
            var s = new TrendSeries(3);
            for (int i = 0; i < 5; i++) s.Add(T0.AddSeconds(i), i);
            Assert.AreEqual(3, s.Count);
            Assert.AreEqual(2f, s[0].v);
            Assert.AreEqual(4f, s.Last);
            var pts = new List<(DateTime, float)>();
            Assert.AreEqual(2, s.CopySince(T0.AddSeconds(3), pts));
        }
    }
}
