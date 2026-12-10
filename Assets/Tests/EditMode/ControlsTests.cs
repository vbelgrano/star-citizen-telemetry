using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SCTelemetry.Telemetry.Controls;
using SCTelemetry.Telemetry.Live;

namespace SCTelemetry.Tests
{
    public class ControlsTests
    {
        // Extracto con la forma real de user/client/0/Profiles/default/actionmaps.xml
        private const string ActionMaps = @"<ActionMaps>
 <ActionProfiles version=""1"" optionsVersion=""2"" rebindVersion=""2"" profileName=""default"">
  <actionmap name=""spaceship_general"">
   <action name=""v_toggle_all_doors""><rebind input=""kb1_k"" activationMode=""double_tap""/></action>
  </actionmap>
  <actionmap name=""spaceship_movement"">
   <action name=""v_atc_request""><rebind input=""kb1_n"" multiTap=""2""/></action>
   <action name=""v_ifcs_toggle_gforce_safety""><rebind input=""kb1_lalt+i""/></action>
   <action name=""v_vtol_toggle""><rebind input=""js1_button5""/></action>
   <action name=""v_ifcs_vector_decoupling_toggle""><rebind input=""kb1_ ""/></action>
  </actionmap>
 </ActionProfiles>
</ActionMaps>";

        [Test]
        public void Bindings_DefaultsPlusPlayerChanges()
        {
            var b = new KeyBindings();
            Assert.AreEqual("ralt+r", b.Find("v_flightready").ToString());
            Assert.IsFalse(b.Find("v_ifcs_toggle_gforce_safety").Bound, "Sin tecla por defecto");

            Assert.AreEqual(4, b.ApplyActionMaps(ActionMaps), "La de joystick no cuenta");
            var g = b.Find("v_ifcs_toggle_gforce_safety");
            CollectionAssert.AreEqual(new[] { "lalt", "i" }, g.Keys);
            Assert.IsTrue(g.Custom);
            Assert.AreEqual(PressStyle.DoubleTap, b.Find("v_toggle_all_doors").Style);
            Assert.AreEqual(PressStyle.DoubleTap, b.Find("v_atc_request").Style, "multiTap=2");
            Assert.AreEqual("k", b.Find("v_vtol_toggle").ToString(), "Reasignada al joystick: el teclado sigue igual");
            Assert.IsFalse(b.Find("v_ifcs_vector_decoupling_toggle").Bound, "\"kb1_ \" = tecla quitada");
        }

        [Test]
        public void AppOverrides_WinOverGame_AndPersist()
        {
            string path = Path.Combine(Path.GetTempPath(), "SCTelemetryKeys_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                var o = new KeyOverrides(path);
                o.Set("v_shield_raise_level_forward", new[] { "np_8" });
                o.Set("v_lights", new[] { "lalt", "l" });
                o.Set("no_existe", new[] { "x" });

                var b = new KeyBindings();
                b.ApplyActionMaps(ActionMaps);
                b.ApplyOverrides(new KeyOverrides(path).Map);
                Assert.AreEqual("np_8", b.Find("v_shield_raise_level_forward").ToString());
                Assert.IsTrue(b.Find("v_lights").FromApp);
                Assert.IsNull(b.Find("no_existe"), "Solo acciones conocidas");

                o.Remove("v_lights");
                Assert.IsFalse(new KeyOverrides(path).Map.ContainsKey("v_lights"));
            }
            finally { try { File.Delete(path); } catch { } }
        }

        [Test]
        public void Bindings_ModifiersFirst_AndHoldModes()
        {
            var exit = KeyBindings.Make("v_emergency_exit", "u+lshift", "tap", false);
            CollectionAssert.AreEqual(new[] { "lshift", "u" }, exit.Keys);
            Assert.AreEqual(PressStyle.Hold, KeyBindings.Make("x", "backspace", "delayed_press_medium", false).Style);
            Assert.Greater(KeyBindings.Make("x", "backspace", "delayed_press_medium", false).HoldMs, 500, "Más que el umbral del juego (0,5 s)");
        }

        [Test]
        public void EveryPanelButton_HasAKnownAction_AndKnownKeys()
        {
            var b = new KeyBindings();
            foreach (var c in ControlPanel.All())
            {
                if (KeyBindings.IsChat(c.Action)) continue; // emotes: van por el chat, sin tecla
                var bind = b.Find(c.Action);
                Assert.IsNotNull(bind, c.Action);
                foreach (var k in bind.Keys)
                    Assert.IsTrue(KeyNames.IsMouse(k) || KeyNames.TryScan(k, out _, out _), $"{c.Action}: {k}");
            }
            Assert.AreEqual(4, ControlPanel.Pages.Count);
            Assert.IsTrue(ControlPanel.OnFoot.Any(c => c.Action == "chat:/wave"));
            Assert.IsTrue(KeyNames.TryScan("ralt", out ushort s, out bool ext));
            Assert.AreEqual(0x38, s);
            Assert.IsTrue(ext);
        }

        [Test]
        public void State_FromTelemetry()
        {
            var v = new VehicleTelemetry
            {
                LightsEnabled = true,
                Power = new PowerTelemetry { Engines = true, ShieldGenerators = false },
                Flight = new FlightTelemetry
                {
                    State = new FlightState { Gear = DeploymentState.Deploying, Vtol = null },
                    Settings = new FlightSettings { Coupled = new Availability(true, false), GSafe = new Availability(false, false) },
                },
            };
            Assert.AreEqual(ControlState.On, ControlPanel.StateOf("engines", v));
            Assert.AreEqual(ControlState.Off, ControlPanel.StateOf("shields", v));
            Assert.AreEqual(ControlState.On, ControlPanel.StateOf("lights", v));
            Assert.AreEqual(ControlState.Moving, ControlPanel.StateOf("gear", v));
            Assert.AreEqual(ControlState.NotAvailable, ControlPanel.StateOf("vtol", v), "Sin VTOL: se oculta");
            Assert.AreEqual(ControlState.On, ControlPanel.StateOf("decoupled", v), "Acoplado inactivo = desacoplado");
            Assert.AreEqual(ControlState.NotAvailable, ControlPanel.StateOf("gsafe", v));
            Assert.AreEqual(ControlState.None, ControlPanel.StateOf("engines", null), "Sin nave no se sabe");
            Assert.AreEqual(ControlState.None, ControlPanel.StateOf(null, v));
        }

        [TestCase("15", 15)]
        [TestCase("1:30", 90)]
        [TestCase("18h 20m", 1100)]
        [TestCase("18H20M", 1100)]
        [TestCase("45min", 45)]
        [TestCase("1d", 1440)]
        public void ParseDuration(string text, int minutes)
        {
            Assert.AreEqual(TimeSpan.FromMinutes(minutes), TimerStore.ParseDuration(text));
        }

        [TestCase("")]
        [TestCase("abc")]
        [TestCase("0")]
        [TestCase("5x")]
        public void ParseDuration_Invalid(string text) => Assert.IsNull(TimerStore.ParseDuration(text));

        [Test]
        public void Timers_PersistAndNotifyOnce()
        {
            string path = Path.Combine(Path.GetTempPath(), "SCTelemetryTimers_" + Guid.NewGuid().ToString("N") + ".txt");
            var t0 = new DateTime(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);
            try
            {
                var a = new TimerStore(path);
                a.Start("Refinería; HUR-L1", TimeSpan.FromHours(18) + TimeSpan.FromMinutes(20), t0);
                a.Start("Cuantanio", TimeSpan.FromMinutes(15), t0);

                // Al día siguiente, con la app recién abierta
                var b = new TimerStore(path);
                Assert.AreEqual(2, b.Timers.Count);
                Assert.AreEqual("Cuantanio", b.Sorted()[0].Name, "El más urgente primero");
                Assert.AreEqual("Refinería, HUR-L1", b.Sorted()[1].Name, "Sin ';' en el fichero");
                var next = t0.AddDays(1);
                Assert.AreEqual(2, b.CollectFinished(next).Count);
                Assert.AreEqual(0, b.CollectFinished(next.AddMinutes(1)).Count, "Solo se avisa una vez");
                Assert.AreEqual(0, new TimerStore(path).CollectFinished(next).Count, "Tampoco tras reiniciar");

                b.Remove(b.Timers[0].Id);
                Assert.AreEqual(1, new TimerStore(path).Timers.Count);
                Assert.AreEqual("18h 20m", TimerStore.Format(TimeSpan.FromMinutes(1100)));
                Assert.AreEqual("4:05", TimerStore.Format(TimeSpan.FromSeconds(245)));
            }
            finally { try { File.Delete(path); } catch { } }
        }
    }
}
