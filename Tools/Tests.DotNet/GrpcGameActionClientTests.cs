using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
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
using Pb = Sc.Game.Telemetry.V1;

namespace SCTelemetry.Tests.DotNet
{
    /// <summary>Servidor de acciones: con <see cref="Supported"/> = false se comporta como 4.10.3 (Unimplemented).</summary>
    public sealed class FakeActionService : Pb.GameTelemetryService.GameTelemetryServiceBase
    {
        public static bool Supported = true;
        public static string LastAction;
        public static uint? LastHoldMs;

        public override Task<Pb.ListTriggerableActionsResponse> ListTriggerableActions(Pb.ListTriggerableActionsRequest request, ServerCallContext context)
        {
            if (!Supported) throw new RpcException(new Status(StatusCode.Unimplemented, "Method not found"));
            return Task.FromResult(new Pb.ListTriggerableActionsResponse
            {
                Actions =
                {
                    new Pb.TriggerableAction { ActionName = "v_toggle_landing_system", Category = "spaceship_movement", Holdable = false },
                    new Pb.TriggerableAction { ActionName = "v_ifcs_toggle_vector_decoupling", Category = "spaceship_movement", Holdable = false },
                    new Pb.TriggerableAction { ActionName = "v_self_destruct", Category = "spaceship_general", Holdable = true },
                },
            });
        }

        public override Task<Pb.TriggerGameActionResponse> TriggerGameAction(Pb.TriggerGameActionRequest request, ServerCallContext context)
        {
            if (!Supported) throw new RpcException(new Status(StatusCode.Unimplemented, "Method not found"));
            LastAction = request.ActionName;
            LastHoldMs = request.HasHoldMs ? request.HoldMs : (uint?)null;
            var status = request.ActionName switch
            {
                "v_toggle_landing_system" => Pb.TriggerGameActionStatus.Ok,
                "v_self_destruct" when !request.HasHoldMs => Pb.TriggerGameActionStatus.Failed,
                "v_self_destruct" => Pb.TriggerGameActionStatus.Ok,
                _ => Pb.TriggerGameActionStatus.UnknownAction,
            };
            return Task.FromResult(new Pb.TriggerGameActionResponse { Status = status, Message = status.ToString() });
        }
    }

    [NonParallelizable]
    public class GrpcGameActionClientTests
    {
        private WebApplication _app;
        private int _port;

        [SetUp]
        public async Task SetUp()
        {
            FakeActionService.Supported = true;
            FakeActionService.LastAction = null;
            FakeActionService.LastHoldMs = null;
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            _port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();

            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, _port, o => o.Protocols = HttpProtocols.Http2));
            builder.Services.AddGrpc();
            _app = builder.Build();
            _app.MapGrpcService<FakeActionService>();
            await _app.StartAsync();
        }

        [TearDown]
        public async Task TearDown()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }

        private GrpcGameActionClient Client(int? port = null) =>
            new GrpcGameActionClient(new GrpcTelemetryOptions { Port = port ?? _port }, () => new SocketsHttpHandler());

        [Test]
        public async Task ListsActions()
        {
            using var c = Client();
            var actions = await c.ListActionsAsync();
            Assert.AreEqual(3, actions.Count);
            Assert.AreEqual(true, c.Supported);
            Assert.IsTrue(actions.Single(a => a.Name == "v_self_destruct").Holdable);
            Assert.AreEqual("spaceship_movement", actions[0].Category);
        }

        [Test]
        public async Task TriggersActionAndMapsStatus()
        {
            using var c = Client();
            var ok = await c.TriggerAsync("v_toggle_landing_system");
            Assert.IsTrue(ok.Success);
            Assert.AreEqual("v_toggle_landing_system", FakeActionService.LastAction);
            Assert.IsNull(FakeActionService.LastHoldMs);

            var unknown = await c.TriggerAsync("no_existe");
            Assert.AreEqual(GameActionStatus.UnknownAction, unknown.Status);
        }

        [Test]
        public async Task SendsHoldMs()
        {
            using var c = Client();
            var r = await c.TriggerAsync("v_self_destruct", 1500);
            Assert.IsTrue(r.Success);
            Assert.AreEqual(1500u, FakeActionService.LastHoldMs);
        }

        [Test]
        public async Task Version4103_ReportsNotSupported()
        {
            FakeActionService.Supported = false;
            using var c = Client();
            var r = await c.TriggerAsync("v_toggle_landing_system");
            Assert.AreEqual(GameActionStatus.NotSupported, r.Status);
            Assert.AreEqual(false, c.Supported);
            Assert.IsEmpty(await c.ListActionsAsync());
        }

        [Test]
        public async Task GameClosed_ReportsUnavailable()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int closedPort = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();

            using var c = Client(closedPort);
            var r = await c.TriggerAsync("v_toggle_landing_system");
            Assert.AreEqual(GameActionStatus.Unavailable, r.Status);
            Assert.IsNull(c.Supported, "Sin respuesta del juego no se sabe si hay soporte");
        }
    }
}
