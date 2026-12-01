using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using NUnit.Framework;
using SCTelemetry.Grpc.Adapters;
using SCTelemetry.Relay;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.Parsing;
using SCTelemetry.Telemetry.State;

namespace SCTelemetry.Tests.DotNet
{
    [NonParallelizable]
    public class RelayTests
    {
        private const string L1 = "<2026-11-28T18:49:19.251Z> Log started on Sat Nov 28 18:49:19 2026";
        private const string L2 = "<2026-09-11T18:30:45.813Z> [Notice] <RequestLocationInventory> Player[TestPilot] requested inventory for Location[RR_HUR_LEO] [Team_CoreGameplayFeatures][Inventory]";
        private const string L3 = "<2026-09-11T18:49:05.017Z> [Notice] <Player Selected Quantum Target - Local> [ItemNavigation][CL][1] | NOT AUTH | RSI_Constellation_Andromeda_825221478252[825221478252]|CSCItemNavigation::OnPlayerSelectedQuantumTarget|Player has selected point Area18_City_objectContainer as their destination, routing locally [Team_CGP4][QuantumTravel]";
        private const string L4 = "<2026-09-11T18:52:27.261Z> [Notice] <Quantum Drive Arrived - Arrived at Final Destination> [ItemNavigation][CL][1] | NOT AUTH | RSI_Constellation_Andromeda_825221478252[825221478252]|CSCItemNavigation::OnQuantumDriveArrived|Quantum Drive has arrived at final destination [Team_CGP4][QuantumTravel]";

        private readonly List<IDisposable> _cleanup = new List<IDisposable>();

        [TearDown]
        public void TearDown()
        {
            foreach (var d in Enumerable.Reverse(_cleanup)) try { d.Dispose(); } catch { }
            _cleanup.Clear();
        }

        private static int FreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int p = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return p;
        }

        private RelayServer Server(int port, string pin = "", bool actions = false, IGameActionSink sink = null)
        {
            var s = new RelayServer(new RelayServerOptions { Port = port, Pin = pin, AllowActions = actions, Discovery = false, ServerName = "PC-TEST" })
            {
                ActionSink = sink,
            };
            s.Start();
            _cleanup.Add(s);
            return s;
        }

        private RelayClient Client(int port, string pin = "")
        {
            var c = new RelayClient(new RelayClientOptions
            {
                Host = "127.0.0.1",
                Port = port,
                Pin = pin,
                ClientName = "TABLET-TEST",
                ReconnectDelay = TimeSpan.FromMilliseconds(200),
            }, ProtoV1Mapper.Decode);
            _cleanup.Add(c);
            return c;
        }

        private static void WaitUntil(Func<bool> cond, int timeoutMs = 8000)
        {
            var sw = Stopwatch.StartNew();
            while (!cond())
            {
                if (sw.ElapsedMilliseconds > timeoutMs) Assert.Fail("Tiempo de espera agotado");
                Thread.Sleep(20);
            }
        }

        [Test]
        public void LateClient_ReceivesBacklogThenLiveLines()
        {
            int port = FreePort();
            var server = Server(port);
            server.PublishLogReset(@"C:\SC\LIVE\Game.log");
            server.PublishLogLine(L1);
            server.PublishLogLine(L2);
            server.PublishLogIdle();

            var client = Client(port);
            var lines = new ConcurrentQueue<string>();
            var resets = new ConcurrentQueue<string>();
            int idles = 0;
            client.LogSource.LineRead += lines.Enqueue;
            client.LogSource.SourceReset += resets.Enqueue;
            client.LogSource.Idle += () => Interlocked.Increment(ref idles);
            client.Start();

            WaitUntil(() => lines.Count == 2 && idles == 1);
            Assert.AreEqual(@"C:\SC\LIVE\Game.log", resets.Single());
            Assert.AreEqual(RelayClientState.Connected, client.State);
            Assert.AreEqual("PC-TEST", client.ServerName);

            server.PublishLogLine(L3);
            WaitUntil(() => lines.Count == 3);
            CollectionAssert.AreEqual(new[] { L1, L2, L3 }, lines.ToArray());
            Assert.AreEqual(1, server.ClientCount);
        }

        [Test]
        public void LogIdle_IsNotDroppedUnderLoad()
        {
            int port = FreePort();
            var server = Server(port);
            var client = Client(port);
            int lines = 0, idles = 0;
            client.LogSource.LineRead += _ => Interlocked.Increment(ref lines);
            client.LogSource.Idle += () => Interlocked.Increment(ref idles);
            client.Start();
            WaitUntil(() => client.State == RelayClientState.Connected);

            // Ráfaga grande (como al leer un Game.log de 10 MB de golpe) seguida del fin de histórico.
            server.PublishLogReset("Game.log");
            var big = new string('x', 300);
            for (int i = 0; i < 30000; i++) server.PublishLogLine(big);
            server.PublishLogIdle();

            WaitUntil(() => idles == 1, 20000);
            Assert.AreEqual(30000, lines);
        }

        [Test]
        public void LiveFramesAndState_AreDecodedOnTablet()
        {
            int port = FreePort();
            var server = Server(port);
            var bytes = Live50Tests.Sample50().ToByteArray();
            server.PublishLiveState(LiveConnectionState.Streaming, "127.0.0.1:2942");
            server.PublishLiveFrame(bytes);   // la tablet que se conecte tarde recibe la última trama

            var client = Client(port);
            var frames = new ConcurrentQueue<LiveTelemetryFrame>();
            var states = new ConcurrentQueue<LiveConnectionState>();
            client.LiveSource.FrameReceived += frames.Enqueue;
            client.LiveSource.StateChanged += (s, d) => states.Enqueue(s);
            client.Start();

            WaitUntil(() => frames.Count >= 1);
            Assert.AreEqual(LiveConnectionState.Streaming, client.LiveSource.State);
            var f = frames.First();
            Assert.AreEqual("DRAK_Cutlass_Black", f.Vehicle.ClassName);
            Assert.AreEqual(0.8f, f.Vehicle.Shields.Level, "Los campos 5.0 viajan intactos");
            Assert.AreEqual("Seraphim Station", f.Actor.State.Location.Current.DisplayName);

            server.PublishLiveFrame(bytes);
            WaitUntil(() => frames.Count >= 2);
        }

        [Test]
        public void WrongPin_IsRejectedAndDoesNotRetry()
        {
            int port = FreePort();
            var server = Server(port, pin: "4321");
            var client = Client(port, pin: "0000");
            client.Start();
            WaitUntil(() => client.State == RelayClientState.Rejected);
            StringAssert.Contains("PIN", client.StateDetail);
            Thread.Sleep(600);
            Assert.AreEqual(RelayClientState.Rejected, client.State);
            Assert.AreEqual(0, server.ClientCount);
        }

        [Test]
        public void CorrectPin_IsAccepted()
        {
            int port = FreePort();
            Server(port, pin: "4321");
            var client = Client(port, pin: "4321");
            client.Start();
            WaitUntil(() => client.State == RelayClientState.Connected);
        }

        [Test]
        public void Pin_IsLockedOutAfterRepeatedFailures()
        {
            int port = FreePort();
            var server = new RelayServer(new RelayServerOptions
            {
                Port = port, Pin = "4321", Discovery = false, ServerName = "PC-TEST",
                MaxPinFailures = 2, PinLockout = TimeSpan.FromMinutes(1),
            });
            _cleanup.Add(server);
            server.Start();

            var bad1 = Client(port, pin: "0000"); bad1.Start();
            WaitUntil(() => bad1.State == RelayClientState.Rejected);
            StringAssert.Contains("PIN incorrecto", bad1.StateDetail);
            var bad2 = Client(port, pin: "1111"); bad2.Start();
            WaitUntil(() => bad2.State == RelayClientState.Rejected);
            StringAssert.Contains("espera", bad2.StateDetail);

            // Ni con el PIN bueno mientras dure el bloqueo
            var good = Client(port, pin: "4321"); good.Start();
            WaitUntil(() => good.State == RelayClientState.Rejected);
            StringAssert.Contains("espera", good.StateDetail);
            Assert.AreEqual(0, server.ClientCount);
        }

        [Test]
        public void OldProtocolClient_IsRejectedWithMessage()
        {
            int port = FreePort();
            Server(port, pin: "4321");
            var tcp = new TcpClient();
            _cleanup.Add(tcp);
            tcp.Connect("127.0.0.1", port);
            // Saludo de la versión 1: versión, nombre y el PIN en claro
            byte[] payload;
            using (var ms = new System.IO.MemoryStream())
            using (var bw = new System.IO.BinaryWriter(ms, System.Text.Encoding.UTF8))
            {
                bw.Write(1); bw.Write("vieja"); bw.Write("4321"); bw.Flush();
                payload = ms.ToArray();
            }
            var hello = RelayFraming.Encode(RelayMessageType.Hello, payload);
            tcp.GetStream().Write(hello, 0, hello.Length);
            var reply = RelayFraming.ReadAsync(tcp.GetStream(), CancellationToken.None).GetAwaiter().GetResult();
            Assert.AreEqual(RelayMessageType.Welcome, reply.Value.Type);
            var w = RelayPayloads.ReadWelcome(reply.Value.Payload);
            Assert.IsFalse(w.accepted);
            StringAssert.Contains("actualiza", w.reason);
        }

        [Test]
        public void Auth_ProofDependsOnPinAndNonce()
        {
            var n1 = RelayAuth.NewNonce();
            var n2 = RelayAuth.NewNonce();
            Assert.IsTrue(RelayAuth.FixedTimeEquals(RelayAuth.Proof("123456", n1), RelayAuth.Proof("123456", n1)));
            Assert.IsFalse(RelayAuth.FixedTimeEquals(RelayAuth.Proof("123456", n1), RelayAuth.Proof("123457", n1)));
            Assert.IsFalse(RelayAuth.FixedTimeEquals(RelayAuth.Proof("123456", n1), RelayAuth.Proof("123456", n2)));
            var pin = RelayAuth.NewPin();
            Assert.AreEqual(6, pin.Length);
            Assert.IsTrue(int.TryParse(pin, out _));
        }

        [Test]
        public void ClientReconnects_WhenPcAppRestarts()
        {
            int port = FreePort();
            var server = Server(port);
            server.PublishLogReset("a.log");
            server.PublishLogLine(L1);

            var client = Client(port);
            var resets = new ConcurrentQueue<string>();
            client.LogSource.SourceReset += resets.Enqueue;
            client.Start();
            WaitUntil(() => resets.Count == 1);

            server.Stop();
            WaitUntil(() => client.State == RelayClientState.Disconnected);
            Assert.AreEqual(LiveConnectionState.WaitingForGame, client.LiveSource.State);

            var server2 = Server(port);
            server2.PublishLogReset("b.log");
            WaitUntil(() => client.State == RelayClientState.Connected && resets.Count == 2);
            Assert.AreEqual("b.log", resets.Last());
        }

        [Test]
        public async Task Actions_ForwardedToPcSink_WhenAllowed()
        {
            int port = FreePort();
            var sink = new FakeSink();
            Server(port, actions: true, sink: sink);
            var client = Client(port);
            client.Start();
            WaitUntil(() => client.State == RelayClientState.Connected);
            Assert.IsTrue(client.ServerAllowsActions);

            var list = await client.Actions.ListActionsAsync();
            Assert.AreEqual(2, list.Count);
            Assert.AreEqual(true, client.Actions.Supported);

            var r = await client.Actions.TriggerAsync("v_toggle_landing_system", 250);
            Assert.IsTrue(r.Success);
            Assert.AreEqual("v_toggle_landing_system", sink.Last);
            Assert.AreEqual(250u, sink.LastHold);
        }

        [Test]
        public async Task Actions_RefusedWhenPcDisallows()
        {
            int port = FreePort();
            var sink = new FakeSink();
            Server(port, actions: false, sink: sink);
            var client = Client(port);
            client.Start();
            WaitUntil(() => client.State == RelayClientState.Connected);

            var r = await client.Actions.TriggerAsync("v_toggle_landing_system");
            Assert.AreEqual(GameActionStatus.Filtered, r.Status);
            Assert.IsNull(sink.Last, "No debe llegar al juego");
            Assert.IsEmpty(await client.Actions.ListActionsAsync());
            Assert.AreEqual(false, client.Actions.Supported);
        }

        [Test]
        public async Task History_IsSentToTablet()
        {
            int port = FreePort();
            var server = Server(port);
            var summary = SCTelemetry.Telemetry.History.SessionSummarizer.FromLines(new[] { L1, L2, L3, L4 });
            summary.FilePath = @"C:\SC\LIVE\logbackups\Game Build(1).log";
            server.HistoryProvider = () => new[] { summary };

            var client = Client(port);
            client.Start();
            WaitUntil(() => client.State == RelayClientState.Connected);

            var sessions = await client.GetHistoryAsync();
            Assert.AreEqual(1, sessions.Length);
            var s = sessions[0];
            Assert.AreEqual("LIVE", s.Channel);
            Assert.AreEqual(summary.StartUtc, s.StartUtc);
            Assert.AreEqual(1, s.QuantumJumps);
            CollectionAssert.AreEqual(summary.Vehicles, s.Vehicles);
            CollectionAssert.AreEqual(summary.Locations, s.Locations);

            server.HistoryProvider = null;
            Assert.IsEmpty(await client.GetHistoryAsync(), "Sin historial en el PC: lista vacía");
        }

        [Test]
        public void SlowClient_DoesNotBlockPublisher()
        {
            int port = FreePort();
            var server = Server(port);

            // Cliente "atascado": se identifica y no vuelve a leer nunca.
            var tcp = new TcpClient();
            _cleanup.Add(tcp);
            tcp.Connect("127.0.0.1", port);
            var hello = RelayFraming.Encode(RelayMessageType.Hello, RelayPayloads.Hello("lento"));
            tcp.GetStream().Write(hello, 0, hello.Length);
            var auth = RelayFraming.Encode(RelayMessageType.Auth, null); // sin PIN: respuesta vacía, sin leer el reto
            tcp.GetStream().Write(auth, 0, auth.Length);
            WaitUntil(() => server.ClientCount == 1);

            var frame = new byte[4096];
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 20000; i++) server.PublishLiveFrame(frame);
            for (int i = 0; i < 5000; i++) server.PublishLogLine(L2);
            Assert.Less(sw.ElapsedMilliseconds, 3000, "Publicar no debe esperar al cliente");
        }

        [Test]
        public void Discovery_FindsServerBeacon()
        {
            int port = FreePort();
            int discoveryPort = FreePort();
            var server = new RelayServer(new RelayServerOptions
            {
                Port = port, Pin = "1", ServerName = "PC-BALIZA",
                Discovery = true, DiscoveryAddress = IPAddress.Loopback, DiscoveryPort = discoveryPort,
                DiscoveryInterval = TimeSpan.FromMilliseconds(100),
            });
            _cleanup.Add(server);

            var discovery = new RelayDiscovery(discoveryPort);
            _cleanup.Add(discovery);
            discovery.Start();
            server.Start();

            WaitUntil(() => discovery.Hosts.Count == 1);
            var h = discovery.Hosts[0];
            Assert.AreEqual("PC-BALIZA", h.Name);
            Assert.AreEqual(port, h.Port);
            Assert.IsTrue(h.PinRequired);
            Assert.AreEqual("127.0.0.1", h.Address);
        }

        [Test]
        public void TabletGameState_MatchesPcGameState()
        {
            int port = FreePort();
            var server = Server(port);
            var lines = new[] { L1, L2, L3, L4 };

            // PC: estado a partir de las líneas locales.
            var pcState = new GameState();
            var pcParser = TelemetryParser.CreateDefault();
            server.PublishLogReset("Game.log");
            foreach (var l in lines)
            {
                server.PublishLogLine(l);
                var evs = new List<TelemetryEvent>();
                pcParser.ParseLine(l, evs);
                foreach (var e in evs) pcState.Apply(e);
            }
            server.PublishLogIdle();

            // Tablet: mismo pipeline, alimentado por el relay.
            var client = Client(port);
            var pipeline = new TelemetryPipeline(client.LogSource);
            _cleanup.Add(pipeline);
            var bus = new EventBus();
            var tabletState = new GameState();
            bus.AnyEvent += tabletState.Apply;
            bool caughtUp = false;
            pipeline.CaughtUp += () => caughtUp = true;
            pipeline.Start();
            client.Start();

            WaitUntil(() => caughtUp && pipeline.PendingEvents > 0 || tabletState.QuantumJumps > 0);
            WaitUntil(() => { pipeline.Drain(bus); return tabletState.QuantumJumps == 1; });

            Assert.AreEqual(pcState.LocationName, tabletState.LocationName);
            Assert.AreEqual(pcState.QuantumDestination, tabletState.QuantumDestination);
            Assert.AreEqual(pcState.QuantumJumps, tabletState.QuantumJumps);
            Assert.AreEqual(pcState.CurrentVehicle.ClassName, tabletState.CurrentVehicle.ClassName);
            CollectionAssert.AreEqual(pcState.Timeline.Select(t => t.Text), tabletState.Timeline.Select(t => t.Text));
        }

        private sealed class FakeSink : IGameActionSink
        {
            public string Last;
            public uint? LastHold;
            public bool? Supported => true;

            public Task<IReadOnlyList<TriggerableAction>> ListActionsAsync(CancellationToken ct = default) =>
                Task.FromResult<IReadOnlyList<TriggerableAction>>(new[]
                {
                    new TriggerableAction { Name = "v_toggle_landing_system", Category = "spaceship_movement" },
                    new TriggerableAction { Name = "v_self_destruct", Category = "spaceship_general", Holdable = true },
                });

            public Task<GameActionResult> TriggerAsync(string actionName, uint? holdMs = null, CancellationToken ct = default)
            {
                Last = actionName;
                LastHold = holdMs;
                return Task.FromResult(new GameActionResult(GameActionStatus.Ok, "ok"));
            }
        }
    }
}
