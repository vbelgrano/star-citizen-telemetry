using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using NUnit.Framework;
using SCTelemetry.Relay;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.State;

namespace SCTelemetry.Tests
{
    public class OverlayTests
    {
        // ── Servidor ──

        private static string Request(OverlayServer server, string method, string path, string host = null)
        {
            using (var c = new TcpClient("127.0.0.1", server.BoundPort))
            {
                c.ReceiveTimeout = 3000;
                var stream = c.GetStream();
                host = host ?? "127.0.0.1:" + server.BoundPort;
                var req = Encoding.ASCII.GetBytes($"{method} {path} HTTP/1.1\r\nHost: {host}\r\n\r\n");
                stream.Write(req, 0, req.Length);
                using (var r = new StreamReader(stream, Encoding.UTF8)) return r.ReadToEnd();
            }
        }

        private OverlayServer _server;

        [SetUp]
        public void SetUp()
        {
            _server = new OverlayServer(0);
            _server.Start();
        }

        [TearDown]
        public void TearDown() => _server.Dispose();

        [Test]
        public void Serves_the_page_and_the_latest_json()
        {
            _server.SetPayload("{\"connected\":true,\"speed\":123}");

            var page = Request(_server, "GET", "/overlay");
            StringAssert.StartsWith("HTTP/1.1 200", page);
            StringAssert.Contains("text/html", page);
            StringAssert.Contains("/api/overlay", page);

            var json = Request(_server, "GET", "/api/overlay?x=1");
            StringAssert.StartsWith("HTTP/1.1 200", json);
            StringAssert.Contains("application/json", json);
            StringAssert.Contains("\"speed\":123", json);
            StringAssert.Contains("no-store", json);
            StringAssert.DoesNotContain("Access-Control", json, "sin CORS: otras webs no pueden leerlo");
        }

        [Test]
        public void Rejects_other_methods_unknown_paths_and_foreign_hosts()
        {
            StringAssert.StartsWith("HTTP/1.1 405", Request(_server, "POST", "/api/overlay"));
            StringAssert.StartsWith("HTTP/1.1 404", Request(_server, "GET", "/secret"));
            StringAssert.StartsWith("HTTP/1.1 421", Request(_server, "GET", "/api/overlay", host: "evil.example.com"));
            StringAssert.StartsWith("HTTP/1.1 200", Request(_server, "GET", "/api/overlay", host: "localhost:" + _server.BoundPort));
        }

        [Test]
        public void Only_listens_on_loopback()
        {
            Assert.IsTrue(_server.Url.StartsWith("http://127.0.0.1:"));
        }

        // ── Datos ──

        private static LiveTelemetrySnapshot Snapshot(VehicleTelemetry v) =>
            LiveTelemetrySnapshot.Empty.With(new LiveTelemetryFrame { Sequence = 1, ReceivedAtUtc = DateTime.UtcNow, Vehicle = v });

        [Test]
        public void Disconnected_when_the_game_is_not_streaming()
        {
            Assert.AreEqual(OverlayData.Disconnected,
                OverlayData.Build(LiveTelemetrySnapshot.Empty, new GameState(), false, false, true, false));
        }

        [Test]
        public void Builds_flight_data_with_the_chosen_units_and_no_personal_data()
        {
            var v = new VehicleTelemetry
            {
                Name = "RSI_Galaxy_939514380714", ClassName = "RSI_Galaxy",
                Flight = new FlightTelemetry
                {
                    Instruments = new FlightInstruments
                    {
                        Speed = 100f, HydrogenFuel = 0.5f, QuantumFuel = 0.25f, Altitude = 1000f,
                        GMeter = new Gauge(1.5f, 9f),
                    },
                    State = new FlightState { IsLanded = false },
                },
                Power = new PowerTelemetry { Powerplants = true, Engines = true },
                Annunciators = new AnnunciatorPanel
                {
                    Power = AnnunciatorState.Nominal, Weapons = AnnunciatorState.MinorOn, Hit = AnnunciatorState.MajorFlashing,
                    Missile = AnnunciatorState.Off,
                },
            };

            var json = OverlayData.Build(Snapshot(v), new GameState(), true, true, speedKmh: true, altitudeFeet: false);

            StringAssert.Contains("\"connected\":true", json);
            StringAssert.Contains("\"speed\":360", json);          // 100 m/s = 360 km/h
            StringAssert.Contains("\"speedUnit\":\"km/h\"", json);
            StringAssert.Contains("\"altitude\":1000", json);
            StringAssert.Contains("\"fuel\":50", json);
            StringAssert.Contains("\"quantumFuel\":25", json);
            StringAssert.Contains("\"WPN\":\"on\"", json);          // MinorOn en WPN es estado, no fallo
            StringAssert.Contains("\"HIT\":\"crit\"", json);
            StringAssert.Contains("\"PWR\":\"ok\"", json);
            StringAssert.DoesNotContain("balance", json.ToLowerInvariant());
            StringAssert.DoesNotContain("nick", json.ToLowerInvariant());
        }

        [Test]
        public void Uses_feet_and_hides_unknown_fuel()
        {
            var v = new VehicleTelemetry
            {
                ClassName = "RSI_Galaxy",
                Flight = new FlightTelemetry { Instruments = new FlightInstruments { Speed = 10f, HydrogenFuel = 0f, Altitude = 100f } },
                Power = new PowerTelemetry { Powerplants = false, Engines = false }, // con la planta apagada el 0 no es "vacío"
            };
            var json = OverlayData.Build(Snapshot(v), new GameState(), true, true, speedKmh: false, altitudeFeet: true);
            StringAssert.Contains("\"altUnit\":\"ft\"", json);
            StringAssert.Contains("\"altitude\":328.08", json);
            StringAssert.DoesNotContain("\"fuel\"", json);
        }
    }
}
