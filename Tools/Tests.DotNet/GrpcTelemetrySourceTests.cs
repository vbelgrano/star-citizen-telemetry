using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using SCTelemetry.Grpc;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Tests;
using Pb = Sc.Game.Telemetry.V1;

namespace SCTelemetry.Tests.DotNet
{
    /// <summary>Servidor que imita a GameTelemetryService del juego.</summary>
    public sealed class FakeGameTelemetryService : Pb.GameTelemetryService.GameTelemetryServiceBase
    {
        public static int Connections;
        public static int FramesPerConnection = 3;
        /// <summary>true: cierra el stream tras enviar las tramas; false: lo mantiene abierto.</summary>
        public static bool EndStreamAfterFrames;

        public override async Task TelemetryStream(Pb.TelemetryStreamRequest request,
            IServerStreamWriter<Pb.TelemetryStreamResponse> responseStream, ServerCallContext context)
        {
            Interlocked.Increment(ref Connections);
            for (int i = 0; i < FramesPerConnection; i++)
            {
                var r = ProtoV1MapperTests.SampleResponse();
                r.Vehicle.State.Flight.Instruments.Speed = i;
                await responseStream.WriteAsync(r);
            }

            if (EndStreamAfterFrames) return;
            try { await Task.Delay(Timeout.Infinite, context.CancellationToken); }
            catch (OperationCanceledException) { }
        }
    }

    [NonParallelizable]
    public class GrpcTelemetrySourceTests
    {
        private WebApplication _app;
        private int _port;

        [SetUp]
        public void SetUp()
        {
            FakeGameTelemetryService.Connections = 0;
            FakeGameTelemetryService.FramesPerConnection = 3;
            FakeGameTelemetryService.EndStreamAfterFrames = false;
            _port = FreePort();
        }

        [TearDown]
        public async Task TearDown()
        {
            if (_app != null)
            {
                await _app.StopAsync();
                await _app.DisposeAsync();
                _app = null;
            }
        }

        private async Task StartServerAsync()
        {
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k =>
                k.Listen(IPAddress.Loopback, _port, o => o.Protocols = HttpProtocols.Http2)); // h2c, como el juego
            builder.Services.AddGrpc();
            _app = builder.Build();
            _app.MapGrpcService<FakeGameTelemetryService>();
            await _app.StartAsync();
        }

        private GrpcTelemetrySource CreateSource() => new GrpcTelemetrySource(
            new GrpcTelemetryOptions
            {
                Port = _port,
                ProbeInterval = TimeSpan.FromMilliseconds(100),
                ReconnectMinDelay = TimeSpan.FromMilliseconds(100),
                ReconnectMaxDelay = TimeSpan.FromMilliseconds(400),
            },
            () => new SocketsHttpHandler());

        private static int FreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int p = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return p;
        }

        private static void WaitUntil(Func<bool> cond, int timeoutMs = 10000)
        {
            var sw = Stopwatch.StartNew();
            while (!cond())
            {
                if (sw.ElapsedMilliseconds > timeoutMs) Assert.Fail("Tiempo de espera agotado");
                Thread.Sleep(20);
            }
        }

        [Test]
        public void WaitsForGameWhenNothingListens()
        {
            using (var src = CreateSource())
            {
                var states = new ConcurrentQueue<LiveConnectionState>();
                src.StateChanged += (s, d) => states.Enqueue(s);
                src.Start();
                WaitUntil(() => src.State == LiveConnectionState.WaitingForGame);
                Thread.Sleep(300);
                Assert.IsFalse(states.Contains(LiveConnectionState.Streaming));
            }
        }

        [Test]
        public async Task StreamsAndMapsFrames()
        {
            await StartServerAsync();
            var frames = new ConcurrentQueue<LiveTelemetryFrame>();
            using (var src = CreateSource())
            {
                src.FrameReceived += frames.Enqueue;
                src.Start();
                WaitUntil(() => frames.Count >= 3);
                Assert.AreEqual(LiveConnectionState.Streaming, src.State);
            }

            var list = frames.ToList();
            CollectionAssert.AreEqual(new[] { 0f, 1f, 2f }, list.Take(3).Select(f => f.Vehicle.Flight.Instruments.Speed));
            Assert.AreEqual("DRAK_Cutlass_Black", list[0].Vehicle.ClassName);
            Assert.AreEqual(1234567L, list[0].Actor.State.UecBalance);
            Assert.Less(list[0].Sequence, list[1].Sequence);
        }

        [Test]
        public async Task StartsBeforeGameAndConnectsWhenItAppears()
        {
            using (var src = CreateSource())
            {
                int frames = 0;
                src.FrameReceived += _ => Interlocked.Increment(ref frames);
                src.Start();
                WaitUntil(() => src.State == LiveConnectionState.WaitingForGame);

                await StartServerAsync();
                WaitUntil(() => frames >= 3);
                Assert.AreEqual(LiveConnectionState.Streaming, src.State);
            }
        }

        [Test]
        public async Task ReconnectsWhenServerEndsStream()
        {
            FakeGameTelemetryService.EndStreamAfterFrames = true;
            await StartServerAsync();
            using (var src = CreateSource())
            {
                int frames = 0;
                src.FrameReceived += _ => Interlocked.Increment(ref frames);
                src.Start();
                WaitUntil(() => FakeGameTelemetryService.Connections >= 3 && frames >= 9);
            }
        }

        [Test]
        public async Task GoesBackToWaitingWhenGameCloses()
        {
            await StartServerAsync();
            using (var src = CreateSource())
            {
                src.Start();
                WaitUntil(() => src.State == LiveConnectionState.Streaming);

                await _app.StopAsync();
                await _app.DisposeAsync();
                _app = null;

                WaitUntil(() => src.State == LiveConnectionState.WaitingForGame);
                Assert.IsNotNull(src.LastError, "Debe quedar registrado el motivo del corte");
            }
        }

        [Test]
        public async Task StopIsQuickAndReportsStopped()
        {
            await StartServerAsync();
            var src = CreateSource();
            src.Start();
            WaitUntil(() => src.State == LiveConnectionState.Streaming);

            var sw = Stopwatch.StartNew();
            src.Stop();
            Assert.Less(sw.ElapsedMilliseconds, 2000);
            Assert.AreEqual(LiveConnectionState.Stopped, src.State);
        }

        [Test]
        public async Task PipelineExposesSnapshotAndEvents()
        {
            await StartServerAsync();
            var bus = new SCTelemetry.Telemetry.EventBus();
            var events = new List<LiveGameEvent>();
            bus.Subscribe<LiveGameEvent>(events.Add);

            using (var p = new LiveTelemetryPipeline(CreateSource()))
            {
                p.Start();
                WaitUntil(() => p.Snapshot.FrameCount >= 3);
                p.Drain(bus);
                Assert.AreEqual(2f, p.Snapshot.Vehicle.Flight.Instruments.Speed);
            }

            Assert.AreEqual(3, events.Count);
            Assert.IsTrue(events.All(e => e.Kind == LiveGameEventKind.ActorEnterSeat));
        }
    }
}
