using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.Sources;

namespace SCTelemetry.Relay
{
    public enum RelayClientState { Stopped, Connecting, Connected, Rejected, Disconnected }

    public sealed class RelayClientOptions
    {
        public string Host { get; set; } = "";
        public int Port { get; set; } = RelayProtocol.DefaultPort;
        public string Pin { get; set; } = "";
        public string ClientName { get; set; } = Environment.MachineName;
        public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(4);
        public TimeSpan ReconnectDelay { get; set; } = TimeSpan.FromSeconds(2);
        public TimeSpan PingInterval { get; set; } = TimeSpan.FromSeconds(4);
        /// <summary>Sin recibir nada en este tiempo se da la conexión por muerta.</summary>
        public TimeSpan DeadAfter { get; set; } = TimeSpan.FromSeconds(15);
        public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(5);
    }

    /// <summary>
    /// Cliente de la tablet. Se conecta al <see cref="RelayServer"/> del PC y expone fuentes con las mismas
    /// interfaces que las locales: <see cref="LogSource"/>, <see cref="LiveSource"/> y <see cref="Actions"/>.
    /// Reconecta solo; al reconectar, el PC reenvía el histórico (empieza por LogReset).
    /// </summary>
    public sealed class RelayClient : IDisposable
    {
        private readonly Func<byte[], long, LiveTelemetryFrame> _decodeFrame;
        private readonly ConcurrentDictionary<int, TaskCompletionSource<RelayMessage>> _pending = new ConcurrentDictionary<int, TaskCompletionSource<RelayMessage>>();
        private readonly SemaphoreSlim _writeLock = new SemaphoreSlim(1, 1);
        private CancellationTokenSource _cts;
        private Task _loop;
        private NetworkStream _stream;
        private int _nextRequestId;
        private long _frameSeq;

        public RelayClientOptions Options { get; }
        public RelayClientState State { get; private set; } = RelayClientState.Stopped;
        public string StateDetail { get; private set; }
        public string ServerName { get; private set; }
        public bool ServerAllowsActions { get; private set; }

        public RemoteLogSource LogSource { get; }
        public RemoteLiveSource LiveSource { get; }
        public RemoteActionSink Actions { get; }

        /// <summary>Cambio de estado de la conexión con el PC (hilo de fondo).</summary>
        public event Action<RelayClientState, string> StateChanged;

        /// <param name="decodeFrame">Convierte los bytes de una trama del juego en el modelo normalizado (lo aporta la capa gRPC).</param>
        public RelayClient(RelayClientOptions options, Func<byte[], long, LiveTelemetryFrame> decodeFrame)
        {
            Options = options ?? throw new ArgumentNullException(nameof(options));
            _decodeFrame = decodeFrame ?? throw new ArgumentNullException(nameof(decodeFrame));
            LogSource = new RemoteLogSource(this);
            LiveSource = new RemoteLiveSource(this);
            Actions = new RemoteActionSink(this);
        }

        public void Start()
        {
            if (_loop != null && !_loop.IsCompleted) return;
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            _loop = Task.Run(() => RunAsync(ct));
        }

        public void Stop()
        {
            if (_cts == null) return;
            _cts.Cancel();
            try { _stream?.Close(); } catch { /* ignorar */ }
            try { _loop?.Wait(TimeSpan.FromSeconds(3)); } catch { /* cancelación */ }
            _cts.Dispose();
            _cts = null;
            _loop = null;
            SetState(RelayClientState.Stopped, null);
        }

        public void Dispose() => Stop();

        private async Task RunAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                bool rejected = false;
                try
                {
                    rejected = await ConnectAndReadAsync(ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    LiveSource.RaiseState(LiveConnectionState.WaitingForGame, "Sin conexión con el PC");
                    SetState(RelayClientState.Disconnected, ex is SocketException se ? $"No se puede conectar con {Options.Host}:{Options.Port} ({se.SocketErrorCode})" : ex.Message);
                }
                finally
                {
                    _stream = null;
                    FailPending();
                    LiveSource.RaiseState(LiveConnectionState.WaitingForGame, "Sin conexión con el PC");
                }

                if (rejected) break; // PIN/versión incorrectos: no insistir
                try { await Task.Delay(Options.ReconnectDelay, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }

        /// <summary>Devuelve true si el PC rechazó la conexión.</summary>
        private async Task<bool> ConnectAndReadAsync(CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(Options.Host))
            {
                SetState(RelayClientState.Disconnected, "Sin dirección del PC");
                return false;
            }

            SetState(RelayClientState.Connecting, $"{Options.Host}:{Options.Port}");
            using (var tcp = new TcpClient { NoDelay = true })
            {
                var connect = tcp.ConnectAsync(Options.Host, Options.Port);
                if (await Task.WhenAny(connect, Task.Delay(Options.ConnectTimeout, ct)).ConfigureAwait(false) != connect)
                {
                    _ = connect.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
                    ct.ThrowIfCancellationRequested();
                    throw new TimeoutException($"Tiempo agotado conectando con {Options.Host}:{Options.Port}");
                }
                await connect.ConfigureAwait(false);

                var stream = tcp.GetStream();
                await WriteAsync(stream, RelayFraming.Encode(RelayMessageType.Hello, RelayPayloads.Hello(Options.ClientName)), ct).ConfigureAwait(false);

                // Reto del PC (o rechazo directo: versión distinta, bloqueo por intentos)
                var first = await RelayFraming.ReadAsync(stream, ct).ConfigureAwait(false);
                if (first == null) throw new IOException("El PC cerró la conexión");
                RelayMessage? welcome = first;
                if (first.Value.Type == RelayMessageType.Challenge)
                {
                    var (nonce, pinRequired) = RelayPayloads.ReadChallenge(first.Value.Payload);
                    byte[] proof = pinRequired ? RelayAuth.Proof(Options.Pin ?? "", nonce) : Array.Empty<byte>();
                    await WriteAsync(stream, RelayFraming.Encode(RelayMessageType.Auth, proof), ct).ConfigureAwait(false);
                    welcome = await RelayFraming.ReadAsync(stream, ct).ConfigureAwait(false);
                }
                if (welcome == null || welcome.Value.Type != RelayMessageType.Welcome)
                    throw new IOException("Respuesta inesperada del PC");
                var w = RelayPayloads.ReadWelcome(welcome.Value.Payload);
                ServerName = w.serverName;
                ServerAllowsActions = w.actionsAllowed;
                if (!w.accepted)
                {
                    SetState(RelayClientState.Rejected, w.reason);
                    return true;
                }

                _stream = stream;
                SetState(RelayClientState.Connected, ServerName);

                using (var pingCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    var pinger = Task.Run(() => PingLoopAsync(stream, pingCts.Token));
                    try
                    {
                        await ReadLoopAsync(stream, ct).ConfigureAwait(false);
                    }
                    finally
                    {
                        pingCts.Cancel();
                    }
                }
                // Primero el directo en espera y luego el estado: quien vea "Disconnected" ya no ve datos en directo
                LiveSource.RaiseState(LiveConnectionState.WaitingForGame, "Sin conexión con el PC");
                SetState(RelayClientState.Disconnected, "El PC cerró la conexión");
                return false;
            }
        }

        private async Task ReadLoopAsync(NetworkStream stream, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                using (var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    readCts.CancelAfter(Options.DeadAfter);
                    RelayMessage? msg;
                    try { msg = await RelayFraming.ReadAsync(stream, readCts.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        throw new TimeoutException("El PC no responde");
                    }
                    if (msg == null) return;
                    Dispatch(msg.Value);
                }
            }
        }

        private void Dispatch(RelayMessage m)
        {
            switch (m.Type)
            {
                case RelayMessageType.LogReset:
                    LogSource.RaiseReset(RelayPayloads.ReadText(m.Payload));
                    break;
                case RelayMessageType.LogLines:
                    foreach (var line in RelayPayloads.ReadLogLines(m.Payload)) LogSource.RaiseLine(line);
                    break;
                case RelayMessageType.LogIdle:
                    LogSource.RaiseIdle();
                    break;
                case RelayMessageType.LiveFrame:
                    LiveTelemetryFrame frame;
                    try { frame = _decodeFrame(m.Payload, Interlocked.Increment(ref _frameSeq)); }
                    catch (Exception ex) { LiveSource.RaiseError(ex); break; }
                    LiveSource.RaiseFrame(frame);
                    break;
                case RelayMessageType.LiveState:
                    var (state, detail) = RelayPayloads.ReadLiveState(m.Payload);
                    LiveSource.RaiseState(state, detail);
                    break;
                case RelayMessageType.ActionListResponse:
                    Complete(RelayPayloads.ReadActionListResponse(m.Payload).id, m);
                    break;
                case RelayMessageType.ActionTriggerResponse:
                    Complete(RelayPayloads.ReadActionTriggerResponse(m.Payload).id, m);
                    break;
                case RelayMessageType.HistoryResponse:
                    Complete(BitConverter.ToInt32(m.Payload, 0), m);
                    break;
                case RelayMessageType.Pong:
                    break;
            }
        }

        private async Task PingLoopAsync(NetworkStream stream, CancellationToken ct)
        {
            var ping = RelayFraming.Encode(RelayMessageType.Ping, null);
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(Options.PingInterval, ct).ConfigureAwait(false);
                    await WriteAsync(stream, ping, ct).ConfigureAwait(false);
                }
            }
            catch { /* el bucle de lectura detectará el corte */ }
        }

        private async Task WriteAsync(NetworkStream stream, byte[] frame, CancellationToken ct)
        {
            await _writeLock.WaitAsync(ct).ConfigureAwait(false);
            try { await stream.WriteAsync(frame, 0, frame.Length, ct).ConfigureAwait(false); }
            finally { _writeLock.Release(); }
        }

        /// <summary>Pide al PC su historial de sesiones. Devuelve null si no hay conexión o no responde a tiempo.</summary>
        public async Task<SCTelemetry.Telemetry.History.SessionSummary[]> GetHistoryAsync(CancellationToken ct = default)
        {
            var r = await RequestAsync(RelayMessageType.HistoryRequest, RelayPayloads.HistoryRequest, ct).ConfigureAwait(false);
            return r == null ? null : RelayPayloads.ReadHistoryResponse(r.Value.Payload).sessions;
        }

        // ── Peticiones con respuesta (acciones) ──

        internal async Task<RelayMessage?> RequestAsync(RelayMessageType type, Func<int, byte[]> payload, CancellationToken ct)
        {
            var stream = _stream;
            if (stream == null || State != RelayClientState.Connected) return null;
            int id = Interlocked.Increment(ref _nextRequestId);
            var tcs = new TaskCompletionSource<RelayMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = tcs;
            try
            {
                await WriteAsync(stream, RelayFraming.Encode(type, payload(id)), ct).ConfigureAwait(false);
                var done = await Task.WhenAny(tcs.Task, Task.Delay(Options.RequestTimeout, ct)).ConfigureAwait(false);
                return done == tcs.Task ? tcs.Task.Result : (RelayMessage?)null;
            }
            catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException) { return null; }
            finally { _pending.TryRemove(id, out _); }
        }

        private void Complete(int id, RelayMessage m)
        {
            if (_pending.TryRemove(id, out var tcs)) tcs.TrySetResult(m);
        }

        private void FailPending()
        {
            foreach (var kv in _pending)
                if (_pending.TryRemove(kv.Key, out var tcs)) tcs.TrySetCanceled();
        }

        private void SetState(RelayClientState s, string detail)
        {
            if (State == s && StateDetail == detail) return;
            State = s;
            StateDetail = detail;
            StateChanged?.Invoke(s, detail);
        }

        // ═══════════════════════ Fuentes remotas ═══════════════════════

        /// <summary>Líneas de Game.log recibidas del PC (misma interfaz que LogTailer).</summary>
        public sealed class RemoteLogSource : ILogLineSource
        {
            private readonly RelayClient _c;
            internal RemoteLogSource(RelayClient c) { _c = c; }

            public event Action<string> LineRead;
            public event Action<string> SourceReset;
            public event Action Idle;
            public event Action<Exception> Error;

            public bool IsRunning => _c.State == RelayClientState.Connected || _c.State == RelayClientState.Connecting;
            public string Description => $"Remoto: {_c.ServerName ?? _c.Options.Host}";
            // El ciclo de vida lo gestiona el RelayClient (una conexión para las tres fuentes).
            public void Start() { }
            public void Stop() { }
            public void Dispose() { }

            internal void RaiseLine(string l) => LineRead?.Invoke(l);
            internal void RaiseReset(string p) => SourceReset?.Invoke(p);
            internal void RaiseIdle() => Idle?.Invoke();
            internal void RaiseError(Exception e) => Error?.Invoke(e);
        }

        /// <summary>Tramas en directo recibidas del PC (misma interfaz que GrpcTelemetrySource).</summary>
        public sealed class RemoteLiveSource : ILiveTelemetrySource
        {
            private readonly RelayClient _c;
            internal RemoteLiveSource(RelayClient c) { _c = c; }

            public event Action<LiveTelemetryFrame> FrameReceived;
            public event Action<LiveConnectionState, string> StateChanged;
            public event Action<Exception> Error;

            public LiveConnectionState State { get; private set; } = LiveConnectionState.Stopped;
            public string Description => $"Remoto: {_c.ServerName ?? _c.Options.Host}";
            public void Start() { }
            public void Stop() { }
            public void Dispose() { }

            internal void RaiseFrame(LiveTelemetryFrame f) => FrameReceived?.Invoke(f);
            internal void RaiseError(Exception e) => Error?.Invoke(e);
            internal void RaiseState(LiveConnectionState s, string d)
            {
                if (State == s) return;
                State = s;
                StateChanged?.Invoke(s, d);
            }
        }

        /// <summary>Acciones reenviadas al PC, que las ejecuta si lo permite.</summary>
        public sealed class RemoteActionSink : IGameActionSink
        {
            private readonly RelayClient _c;
            internal RemoteActionSink(RelayClient c) { _c = c; }

            public bool? Supported { get; private set; }

            public async Task<IReadOnlyList<TriggerableAction>> ListActionsAsync(CancellationToken ct = default)
            {
                var r = await _c.RequestAsync(RelayMessageType.ActionListRequest, RelayPayloads.ActionListRequest, ct).ConfigureAwait(false);
                if (r == null) return Array.Empty<TriggerableAction>();
                var (_, supported, actions) = RelayPayloads.ReadActionListResponse(r.Value.Payload);
                Supported = supported;
                return actions;
            }

            public async Task<GameActionResult> TriggerAsync(string actionName, uint? holdMs = null, CancellationToken ct = default)
            {
                var r = await _c.RequestAsync(RelayMessageType.ActionTriggerRequest,
                    id => RelayPayloads.ActionTriggerRequest(id, actionName, holdMs), ct).ConfigureAwait(false);
                if (r == null) return new GameActionResult(GameActionStatus.Unavailable, "Sin conexión con el PC");
                var result = RelayPayloads.ReadActionTriggerResponse(r.Value.Payload).result;
                if (result.Status == GameActionStatus.NotSupported) Supported = false;
                else if (result.Status != GameActionStatus.Unavailable && result.Status != GameActionStatus.Filtered) Supported = true;
                return result;
            }
        }
    }
}
