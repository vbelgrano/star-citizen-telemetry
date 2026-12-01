using System;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;
using SCTelemetry.Grpc.Adapters;
using SCTelemetry.Telemetry.Live;
using Pb = Sc.Game.Telemetry.V1;

namespace SCTelemetry.Grpc
{
    public sealed class GrpcTelemetryOptions
    {
        public const string DefaultHost = "127.0.0.1";
        public const int DefaultPort = 2942;

        public string Host { get; set; } = DefaultHost;
        public int Port { get; set; } = DefaultPort;

        /// <summary>Cada cuánto se comprueba si el puerto está abierto mientras el juego no está.</summary>
        public TimeSpan ProbeInterval { get; set; } = TimeSpan.FromSeconds(2);
        public TimeSpan ProbeTimeout { get; set; } = TimeSpan.FromMilliseconds(500);

        /// <summary>Espera tras un fallo; se duplica en cada fallo seguido hasta <see cref="ReconnectMaxDelay"/>.</summary>
        public TimeSpan ReconnectMinDelay { get; set; } = TimeSpan.FromSeconds(1);
        public TimeSpan ReconnectMaxDelay { get; set; } = TimeSpan.FromSeconds(10);

        public int MaxReceiveMessageSize { get; set; } = 16 * 1024 * 1024;

        public string Address => $"http://{Host}:{Port}";
    }

    /// <summary>
    /// Cliente de sc.game.telemetry.v1.GameTelemetryService/TelemetryStream.
    /// Bucle en segundo plano: comprobar puerto → abrir stream → leer tramas → si se corta, esperar y repetir.
    ///
    /// El HttpMessageHandler se inyecta porque gRPC necesita HTTP/2:
    /// en Unity se usa YetAnotherHttpHandler (HTTP/2 nativo); en tests .NET, SocketsHttpHandler.
    /// </summary>
    public sealed class GrpcTelemetrySource : ILiveTelemetrySource
    {
        public event Action<LiveTelemetryFrame> FrameReceived;
        public event Action<LiveConnectionState, string> StateChanged;

        /// <summary>
        /// Trama tal como llega del juego (TelemetryStreamResponse serializado). Para reenviarla sin perder campos
        /// (modo servidor/tablet). Solo se serializa si hay suscriptores.
        /// </summary>
        public event Action<byte[]> RawFrameReceived;

        public GrpcTelemetryOptions Options { get; }
        public LiveConnectionState State { get; private set; } = LiveConnectionState.Stopped;
        public string Description => "gRPC " + Options.Address;

        /// <summary>Último error de conexión o del stream (para diagnóstico en la UI).</summary>
        public string LastError { get; private set; }

        private readonly Func<HttpMessageHandler> _handlerFactory;
        private CancellationTokenSource _cts;
        private Task _loop;
        private long _sequence;

        public GrpcTelemetrySource(GrpcTelemetryOptions options, Func<HttpMessageHandler> handlerFactory)
        {
            Options = options ?? new GrpcTelemetryOptions();
            _handlerFactory = handlerFactory ?? throw new ArgumentNullException(nameof(handlerFactory));
        }

        public void Start()
        {
            if (_loop != null && !_loop.IsCompleted) return;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _loop = Task.Run(() => RunAsync(token));
        }

        public void Stop()
        {
            if (_cts == null) return;
            _cts.Cancel();
            try { _loop?.Wait(TimeSpan.FromSeconds(3)); }
            catch (AggregateException) { /* cancelación */ }
            _cts.Dispose();
            _cts = null;
            _loop = null;
            SetState(LiveConnectionState.Stopped, null);
        }

        public void Dispose() => Stop();

        private async Task RunAsync(CancellationToken ct)
        {
            var delay = Options.ReconnectMinDelay;

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    if (!await IsPortOpenAsync(ct).ConfigureAwait(false))
                    {
                        SetState(LiveConnectionState.WaitingForGame,
                            $"Nada escuchando en {Options.Host}:{Options.Port} (¿juego cerrado o GRPC_CLIENT_SERVER_ENABLED sin activar?)");
                        delay = Options.ReconnectMinDelay;
                        await Task.Delay(Options.ProbeInterval, ct).ConfigureAwait(false);
                        continue;
                    }

                    SetState(LiveConnectionState.Connecting, Options.Address);
                    bool receivedAny = await StreamAsync(ct).ConfigureAwait(false);
                    if (receivedAny) delay = Options.ReconnectMinDelay;
                    SetState(LiveConnectionState.Reconnecting, "El servidor cerró el stream");
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (RpcException ex) when (ct.IsCancellationRequested && ex.StatusCode == StatusCode.Cancelled)
                {
                    break;
                }
                catch (RpcException ex)
                {
                    LastError = $"{ex.StatusCode}: {ex.Status.Detail}";
                    SetState(LiveConnectionState.Reconnecting, LastError);
                }
                catch (Exception ex)
                {
                    LastError = ex.GetType().Name + ": " + ex.Message;
                    SetState(LiveConnectionState.Reconnecting, LastError);
                }

                try { await Task.Delay(delay, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }

                var next = TimeSpan.FromTicks(delay.Ticks * 2);
                delay = next > Options.ReconnectMaxDelay ? Options.ReconnectMaxDelay : next;
            }
        }

        /// <summary>Abre el stream y lee hasta que termine. Devuelve true si llegó al menos una trama.</summary>
        private async Task<bool> StreamAsync(CancellationToken ct)
        {
            using (var channel = GrpcChannel.ForAddress(Options.Address, new GrpcChannelOptions
                   {
                       HttpHandler = _handlerFactory(),
                       DisposeHttpClient = true,
                       MaxReceiveMessageSize = Options.MaxReceiveMessageSize,
                   }))
            {
                var client = new Pb.GameTelemetryService.GameTelemetryServiceClient(channel);
                using (var call = client.TelemetryStream(new Pb.TelemetryStreamRequest(), cancellationToken: ct))
                {
                    bool any = false;
                    while (await call.ResponseStream.MoveNext(ct).ConfigureAwait(false))
                    {
                        if (!any)
                        {
                            any = true;
                            LastError = null;
                            SetState(LiveConnectionState.Streaming, Options.Address);
                        }

                        var response = call.ResponseStream.Current;
                        var frame = ProtoV1Mapper.Map(response, Interlocked.Increment(ref _sequence), DateTime.UtcNow);
                        FrameReceived?.Invoke(frame);
                        RawFrameReceived?.Invoke(response.ToByteArray());
                    }
                    return any;
                }
            }
        }

        private async Task<bool> IsPortOpenAsync(CancellationToken ct)
        {
            using (var tcp = new TcpClient())
            {
                var connect = tcp.ConnectAsync(Options.Host, Options.Port);
                var finished = await Task.WhenAny(connect, Task.Delay(Options.ProbeTimeout, ct)).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (finished != connect)
                {
                    _ = connect.ContinueWith(t => _ = t.Exception, TaskScheduler.Default); // evitar excepción no observada
                    return false;
                }
                try
                {
                    await connect.ConfigureAwait(false);
                    return tcp.Connected;
                }
                catch (SocketException)
                {
                    return false;
                }
            }
        }

        private void SetState(LiveConnectionState state, string detail)
        {
            if (State == state) return;
            State = state;
            StateChanged?.Invoke(state, detail);
        }
    }
}
