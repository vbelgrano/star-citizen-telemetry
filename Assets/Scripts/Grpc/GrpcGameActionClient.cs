using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Grpc.Core;
using Grpc.Net.Client;
using SCTelemetry.Telemetry.Live;
using Pb = Sc.Game.Telemetry.V1;

namespace SCTelemetry.Grpc
{
    /// <summary>
    /// Acciones del juego por gRPC (5.0+): TriggerGameAction y ListTriggerableActions.
    /// Con 4.10.x el servidor no implementa estos métodos: se devuelve <see cref="GameActionStatus.NotSupported"/>.
    /// Es seguro usarlo desde el hilo principal de Unity (todo es asíncrono).
    /// </summary>
    public sealed class GrpcGameActionClient : IGameActionSink, IDisposable
    {
        private readonly GrpcTelemetryOptions _options;
        private readonly Func<HttpMessageHandler> _handlerFactory;
        private readonly object _gate = new object();
        private GrpcChannel _channel;
        private Pb.GameTelemetryService.GameTelemetryServiceClient _client;

        public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(3);
        public bool? Supported { get; private set; }

        public GrpcGameActionClient(GrpcTelemetryOptions options, Func<HttpMessageHandler> handlerFactory)
        {
            _options = options ?? new GrpcTelemetryOptions();
            _handlerFactory = handlerFactory ?? throw new ArgumentNullException(nameof(handlerFactory));
        }

        public async Task<IReadOnlyList<TriggerableAction>> ListActionsAsync(CancellationToken ct = default)
        {
            try
            {
                var r = await Client.ListTriggerableActionsAsync(new Pb.ListTriggerableActionsRequest(),
                    deadline: DateTime.UtcNow + Timeout, cancellationToken: ct).ResponseAsync.ConfigureAwait(false);
                Supported = true;
                return r.Actions.Select(a => new TriggerableAction { Name = a.ActionName, Category = a.Category, Holdable = a.Holdable }).ToArray();
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Unimplemented)
            {
                Supported = false;
                return Array.Empty<TriggerableAction>();
            }
        }

        public async Task<GameActionResult> TriggerAsync(string actionName, uint? holdMs = null, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(actionName))
                return new GameActionResult(GameActionStatus.UnknownAction, "Nombre de acción vacío");

            var request = new Pb.TriggerGameActionRequest { ActionName = actionName };
            if (holdMs.HasValue) request.HoldMs = holdMs.Value;

            try
            {
                var r = await Client.TriggerGameActionAsync(request, deadline: DateTime.UtcNow + Timeout, cancellationToken: ct)
                    .ResponseAsync.ConfigureAwait(false);
                Supported = true;
                return new GameActionResult(MapStatus(r.Status), r.Message);
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Unimplemented)
            {
                Supported = false;
                return new GameActionResult(GameActionStatus.NotSupported, "Esta versión del juego no admite acciones por gRPC (requiere 5.0+).");
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Unavailable || ex.StatusCode == StatusCode.DeadlineExceeded)
            {
                return new GameActionResult(GameActionStatus.Unavailable, ex.Status.Detail);
            }
            catch (RpcException ex)
            {
                return new GameActionResult(GameActionStatus.Failed, $"{ex.StatusCode}: {ex.Status.Detail}");
            }
            catch (HttpRequestException ex)
            {
                return new GameActionResult(GameActionStatus.Unavailable, ex.Message);
            }
        }

        private static GameActionStatus MapStatus(Pb.TriggerGameActionStatus s) => s switch
        {
            Pb.TriggerGameActionStatus.Ok => GameActionStatus.Ok,
            Pb.TriggerGameActionStatus.UnknownAction => GameActionStatus.UnknownAction,
            Pb.TriggerGameActionStatus.MapInactive => GameActionStatus.MapInactive,
            Pb.TriggerGameActionStatus.RateLimited => GameActionStatus.RateLimited,
            Pb.TriggerGameActionStatus.Failed => GameActionStatus.Failed,
            Pb.TriggerGameActionStatus.HoldNotAllowed => GameActionStatus.HoldNotAllowed,
            Pb.TriggerGameActionStatus.Filtered => GameActionStatus.Filtered,
            _ => GameActionStatus.Unknown,
        };

        private Pb.GameTelemetryService.GameTelemetryServiceClient Client
        {
            get
            {
                lock (_gate)
                {
                    if (_client != null) return _client;
                    _channel = GrpcChannel.ForAddress(_options.Address, new GrpcChannelOptions
                    {
                        HttpHandler = _handlerFactory(),
                        DisposeHttpClient = true,
                    });
                    _client = new Pb.GameTelemetryService.GameTelemetryServiceClient(_channel);
                    return _client;
                }
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _channel?.Dispose();
                _channel = null;
                _client = null;
            }
        }
    }
}
