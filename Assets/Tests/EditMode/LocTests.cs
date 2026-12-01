using NUnit.Framework;
using SCTelemetry.Telemetry.Localization;

namespace SCTelemetry.Tests
{
    public class LocTests
    {
        [TearDown]
        public void TearDown() => Loc.Language = UiLanguage.Spanish;

        [Test]
        public void Spanish_ReturnsSameText()
        {
            Loc.Language = UiLanguage.Spanish;
            Assert.AreEqual("VELOCIDAD", Loc.T("VELOCIDAD"));
        }

        [Test]
        public void English_ExactTemplateAndSegments()
        {
            Loc.Language = UiLanguage.English;
            Assert.AreEqual("SPEED", Loc.T("VELOCIDAD"));
            Assert.AreEqual("Destination: Lorville", Loc.T("Destino: Lorville"));
            Assert.AreEqual("Aboard Amigo's RSI Galaxy", Loc.T("A bordo de la RSI Galaxy de Amigo"));
            // Por trozos y con huecos que también se traducen
            Assert.AreEqual("3 active · 1 completed · 0 failed", Loc.T("3 activas · 1 completadas · 0 fallidas"));
            Assert.AreEqual("Left arm · moderate", Loc.T("Left arm · moderada"));
            Assert.AreEqual("moderate injury: Left arm", Loc.T("Lesión moderada: Left arm"));
            // Lo desconocido (nombres propios, avisos del juego) se deja igual
            Assert.AreEqual("Drake Interplanetary Golem Teach", Loc.T("Drake Interplanetary Golem Teach"));
            Assert.AreEqual(" · rotation 10 %", Loc.T(" · giro 10 %"));
        }

        [Test]
        public void Culture_FollowsLanguage()
        {
            Loc.Language = UiLanguage.English;
            Assert.AreEqual("8,677,037", 8677037.ToString("N0", Loc.Culture));
            Loc.Language = UiLanguage.Spanish;
            Assert.AreEqual("8.677.037", 8677037.ToString("N0", Loc.Culture));
        }
    }
}
