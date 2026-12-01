using NUnit.Framework;
using SCTelemetry.Telemetry.Localization;

namespace SCTelemetry.Tests
{
    public class LocSettingsTests
    {
        [TestCase("Hidrógeno: aviso", "Hydrogen: warning")]
        [TestCase("Combustible cuántico: crítico", "Quantum fuel: critical")]
        [TestCase("Boost (reservas): aviso", "Boost (reserves): warning")]
        [TestCase("Escudos (5.0): crítico", "Shields (5.0): critical")]
        [TestCase("Hidratación: aviso", "Hydration: warning")]
        [TestCase("Puesto: piloto · rol piloto", "Station: pilot · role pilot")]
        [TestCase("VELOCIDAD", "SPEED")]
        [TestCase("FUERZA G", "G-FORCE")]
        [TestCase("MANDO", "CONTROL")]
        [TestCase("solo menú", "menu only")]
        public void SpanishTextsAreTranslated(string es, string en)
        {
            var before = Loc.Language;
            Loc.Language = UiLanguage.English;
            try { Assert.AreEqual(en, Loc.T(es)); }
            finally { Loc.Language = before; }
        }
    }
}
