using NUnit.Framework;
using SCTelemetry.Telemetry.Live;

namespace SCTelemetry.Tests
{
    public class FuelUnknownTests
    {
        private static VehicleTelemetry Ship(bool plant, float hydrogen, bool engines = true) => new VehicleTelemetry
        {
            Power = new PowerTelemetry { Powerplants = plant, Engines = engines },
            Flight = new FlightTelemetry { Instruments = new FlightInstruments { HydrogenFuel = hydrogen } },
        };

        [Test]
        public void ZeroWithPowerOffIsNotAReading() => Assert.IsTrue(Ship(false, 0f).FuelUnknown);

        [Test]
        public void ZeroWithEnginesOffIsNotAReading() => Assert.IsTrue(Ship(true, 0f, engines: false).FuelUnknown);

        [Test]
        public void ZeroWithPowerOnIsEmpty() => Assert.IsFalse(Ship(true, 0f).FuelUnknown);

        [Test]
        public void ValueWithPowerOffIsKept() => Assert.IsFalse(Ship(false, 0.4f).FuelUnknown);
    }
}
