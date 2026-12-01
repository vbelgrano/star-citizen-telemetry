using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SCTelemetry.Telemetry.Live;

namespace SCTelemetry.Relay
{
    public sealed class RelayServerOptions
    {
        public int Port { get; set; } = RelayProtocol.DefaultPort;
        /// <summary>PIN que deben enviar las tablets. Vacío = sin PIN (cualquiera en la red local).</summary>
        public string Pin { get; set; } = "";
        public string ServerName { get; set; } = Environment.MachineName;
        /// <summary>Permitir que las tablets ejecuten acciones en el juego (5.0+). Desactivado por defecto.</summary>
        public bool AllowActions { get; set; }
        /// <summary>Anunciar el servidor en la red por UDP para que las tablets lo encuentren solas.</summary>
        public bool Discovery { get; set; } = true;
        public IPAddress DiscoveryAddress { get; set; } = IPAddress.Broadcast;
        public int DiscoveryPort { get; set; } = RelayProtocol.DiscoveryPort;
        public TimeSpan DiscoveryInterval { get; set; } = TimeSpan.FromSeconds(2);
        /// <summary>Máximo de líneas del log que se guardan para enviar a las tablets que se conectan tarde.</summary>
        public int MaxBacklogLines { get; set; } = 400_000;
        public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(5);
        /// <summary>PIN incorrectos seguidos desde una misma dirección antes de bloquearla.</summary>
        public int MaxPinFailures { get; set; } = 5;
        public TimeSpan PinLockout { get; set; } = TimeSpan.FromMinutes(1);
    }

    /// <summary>
    /// Servidor del PC: reenvía a las tablets las líneas de Game.log y las tramas gRPC en bruto.
    /// Los métodos Publish* son thread-safe y no bloquean (cada cliente tiene su cola).
    /// </summary>
    public sealed class RelayServer : IDisposable
    {
        private const int CatchUpBatch = 2000;

        private readonly object _sync = new object();
        private readonly List<string> _backlog = new List<string>();
        private readonly List<ClientConnection> _clients = new List<ClientConnection>();
        private string _backlogPath;
        private bool _logIdle;
        private LiveConnectionState _liveState = LiveConnectionState.Stopped;
        private string _liveDetail;
        private byte[] _lastFrame;
        private readonly Dictionary<IPAddress, (int failures, DateTime lockedUntil)> _pinFailures = new Dictionary<IPAddress, (int, DateTime)>();

        private TcpListener _listener;
        private CancellationTokenSource _cts;
        private Task _acceptLoop, _beaconLoop;

        public RelayServerOptions Options { get; }
        /// <summary>Destino de las acciones pedidas por las tablets (si <see cref="RelayServerOptions.AllowActions"/>).</summary>
        public IGameActionSink ActionSink { get; set; }

        /// <summary>Historial de sesiones que se envía a las tablets que lo piden (null = sin historial).</summary>
        public Func<IReadOnlyList<SCTelemetry.Telemetry.History.SessionSummary>> HistoryProvider { get; set; }
        public bool IsRunning => _listener != null;
        public int ClientCount { get { lock (_sync) return _clients.Count; } }
        public int BoundPort { get; private set; }

        /// <summary>Cambio en el número de clientes conectados (hilo de fondo).</summary>
        public event Action<int> ClientsChanged;
        public event Action<Exception> Error;

        public RelayServer(RelayServerOptions options = null)
        {
            Options = options ?? new RelayServerOptions();
        }

        public void Start()
        {
            if (IsRunning) return;
            _cts = new CancellationTokenSource();
            _listener = new TcpListener(IPAddress.Any, Options.Port);
            _listener.Start();
            BoundPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
            var ct = _cts.Token;
            _acceptLoop = Task.Run(() => AcceptLoopAsync(ct));
            if (Options.Discovery) _beaconLoop = Task.Run(() => BeaconLoopAsync(ct));
        }

        public void Stop()
        {
            if (!IsRunning) return;
            _cts.Cancel();
            try { _listener.Stop(); } catch { /* ignorar */ }
            _listener = null;
            ClientConnection[] clients;
            lock (_sync) { clients = _clients.ToArray(); _clients.Clear(); }
            foreach (var c in clients) c.Close();
            try { Task.WaitAll(new[] { _acceptLoop, _beaconLoop }.WhereNotNull(), 2000); } catch { /* cancelación */ }
            _cts.Dispose();
            _cts = null;
            ClientsChanged?.Invoke(0);
        }

        public void Dispose() => Stop();

        // ═══════════════════════ Publicación (desde las fuentes) ═══════════════════════

        public void PublishLogReset(string path)
        {
            lock (_sync)
            {
                _backlog.Clear();
                _backlogPath = path;
                _logIdle = false;
                Broadcast(RelayMessageType.LogReset, RelayPayloads.Text(path), false);
            }
        }

        public void PublishLogLine(string line)
        {
            lock (_sync)
            {
                if (_backlog.Count >= Options.MaxBacklogLines)
                    _backlog.RemoveRange(0, Options.MaxBacklogLines / 10);
                _backlog.Add(line);
                if (_clients.Count > 0)
                    Broadcast(RelayMessageType.LogLines, RelayPayloads.LogLines(new[] { line }, 0, 1), false);
            }
        }

        public void PublishLogIdle()
        {
            lock (_sync)
            {
                _logIdle = true;
                // No descartable: marca el fin del histórico en la tablet (si se pierde, se quedaría "leyendo histórico").
                Broadcast(RelayMessageType.LogIdle, null, false);
            }
        }

        public void PublishLiveFrame(byte[] frame)
        {
            lock (_sync)
            {
                _lastFrame = frame;
                if (_clients.Count > 0) Broadcast(RelayMessageType.LiveFrame, frame, true);
            }
        }

        public void PublishLiveState(LiveConnectionState state, string detail)
        {
            lock (_sync)
            {
                _liveState = state;
                _liveDetail = detail;
                Broadcast(RelayMessageType.LiveState, RelayPayloads.LiveState(state, detail), false);
            }
        }

        private void Broadcast(RelayMessageType type, byte[] payload, bool droppable)
        {
            if (_clients.Count == 0) return;
            var frame = RelayFraming.Encode(type, payload);
            foreach (var c in _clients) c.Enqueue(frame, droppable);
        }

        // ═══════════════════════ PIN: límite de intentos ═══════════════════════

        private bool IsLockedOut(IPAddress ip)
        {
            if (ip == null) return false;
            lock (_pinFailures)
                return _pinFailures.TryGetValue(ip, out var f) && f.lockedUntil > DateTime.UtcNow;
        }

        /// <summary>Anota un PIN incorrecto. Devuelve true si la dirección queda bloqueada.</summary>
        private bool NotePinFailure(IPAddress ip)
        {
            if (ip == null) return false;
            lock (_pinFailures)
            {
                _pinFailures.TryGetValue(ip, out var f);
                int n = f.failures + 1;
                if (n >= Options.MaxPinFailures)
                {
                    _pinFailures[ip] = (0, DateTime.UtcNow + Options.PinLockout);
                    return true;
                }
                _pinFailures[ip] = (n, DateTime.MinValue);
                return false;
            }
        }

        private void NotePinSuccess(IPAddress ip)
        {
            if (ip == null) return;
            lock (_pinFailures) _pinFailures.Remove(ip);
        }

        // ═══════════════════════ Conexiones ═══════════════════════

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient tcp;
                try { tcp = await _listener.AcceptTcpClientAsync().ConfigureAwait(false); }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex) { Error?.Invoke(ex); continue; }
                _ = Task.Run(() => HandleClientAsync(tcp, ct));
            }
        }

        private async Task HandleClientAsync(TcpClient tcp, CancellationToken ct)
        {
            tcp.NoDelay = true;
            var stream = tcp.GetStream();
            ClientConnection conn = null;
            try
            {
                using (var hsCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    hsCts.CancelAfter(Options.HandshakeTimeout);
                    var hello = await RelayFraming.ReadAsync(stream, hsCts.Token).ConfigureAwait(false);
                    if (hello == null || hello.Value.Type != RelayMessageType.Hello) { tcp.Close(); return; }

                    var (version, clientName) = RelayPayloads.ReadHello(hello.Value.Payload);
                    var remote = (tcp.Client.RemoteEndPoint as IPEndPoint)?.Address;
                    string reject = version != RelayProtocol.Version ? $"Versión distinta: actualiza la app (PC {RelayProtocol.Version}, tablet {version})"
                        : IsLockedOut(remote) ? "Demasiados PIN incorrectos: espera un minuto"
                        : null;

                    if (reject == null)
                    {
                        // Reto: el PIN no viaja por la red
                        bool pinRequired = !string.IsNullOrEmpty(Options.Pin);
                        byte[] nonce = RelayAuth.NewNonce();
                        var challenge = RelayFraming.Encode(RelayMessageType.Challenge, RelayPayloads.Challenge(nonce, pinRequired));
                        await stream.WriteAsync(challenge, 0, challenge.Length, hsCts.Token).ConfigureAwait(false);
                        var auth = await RelayFraming.ReadAsync(stream, hsCts.Token).ConfigureAwait(false);
                        if (auth == null || auth.Value.Type != RelayMessageType.Auth) { tcp.Close(); return; }
                        if (pinRequired && !RelayAuth.FixedTimeEquals(auth.Value.Payload, RelayAuth.Proof(Options.Pin, nonce)))
                        {
                            reject = NotePinFailure(remote) ? "Demasiados PIN incorrectos: espera un minuto" : "PIN incorrecto";
                        }
                        else NotePinSuccess(remote);
                    }

                    var welcome = RelayFraming.Encode(RelayMessageType.Welcome,
                        RelayPayloads.Welcome(reject == null, reject, Options.ServerName, Options.AllowActions));
                    await stream.WriteAsync(welcome, 0, welcome.Length, hsCts.Token).ConfigureAwait(false);
                    if (reject != null) { await Task.Delay(200, ct).ConfigureAwait(false); tcp.Close(); return; }

                    conn = new ClientConnection(tcp, clientName, this);
                }

                // Histórico + estado actual, y alta en la lista, bajo el mismo bloqueo: no se pierde ninguna línea.
                int count;
                lock (_sync)
                {
                    if (_backlogPath != null) conn.Enqueue(RelayFraming.Encode(RelayMessageType.LogReset, RelayPayloads.Text(_backlogPath)), false);
                    for (int i = 0; i < _backlog.Count; i += CatchUpBatch)
                        conn.Enqueue(RelayFraming.Encode(RelayMessageType.LogLines,
                            RelayPayloads.LogLines(_backlog, i, Math.Min(CatchUpBatch, _backlog.Count - i))), false);
                    if (_logIdle) conn.Enqueue(RelayFraming.Encode(RelayMessageType.LogIdle, null), false);
                    conn.Enqueue(RelayFraming.Encode(RelayMessageType.LiveState, RelayPayloads.LiveState(_liveState, _liveDetail)), false);
                    if (_lastFrame != null) conn.Enqueue(RelayFraming.Encode(RelayMessageType.LiveFrame, _lastFrame), true);
                    _clients.Add(conn);
                    count = _clients.Count;
                }
                ClientsChanged?.Invoke(count);

                conn.StartWriter(ct);
                await conn.ReadLoopAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            catch (Exception ex) { Error?.Invoke(ex); }
            finally
            {
                if (conn != null) Remove(conn);
                else try { tcp.Close(); } catch { /* ignorar */ }
            }
        }

        private void Remove(ClientConnection conn)
        {
            int count;
            bool removed;
            lock (_sync)
            {
                removed = _clients.Remove(conn);
                count = _clients.Count;
            }
            conn.Close();
            if (removed) ClientsChanged?.Invoke(count);
        }

        internal async Task<byte[]> HandleRequestAsync(RelayMessage msg, CancellationToken ct)
        {
            switch (msg.Type)
            {
                case RelayMessageType.Ping:
                    return RelayFraming.Encode(RelayMessageType.Pong, null);

                case RelayMessageType.HistoryRequest:
                {
                    int id = RelayPayloads.ReadHistoryRequest(msg.Payload);
                    var sessions = HistoryProvider?.Invoke() ?? Array.Empty<SCTelemetry.Telemetry.History.SessionSummary>();
                    return RelayFraming.Encode(RelayMessageType.HistoryResponse, RelayPayloads.HistoryResponse(id, sessions));
                }

                case RelayMessageType.ActionListRequest:
                {
                    int id = RelayPayloads.ReadActionListRequest(msg.Payload);
                    var sink = ActionSink;
                    if (!Options.AllowActions || sink == null)
                        return RelayFraming.Encode(RelayMessageType.ActionListResponse, RelayPayloads.ActionListResponse(id, false, null));
                    var list = await sink.ListActionsAsync(ct).ConfigureAwait(false);
                    return RelayFraming.Encode(RelayMessageType.ActionListResponse, RelayPayloads.ActionListResponse(id, sink.Supported, list));
                }

                case RelayMessageType.ActionTriggerRequest:
                {
                    var (id, name, hold) = RelayPayloads.ReadActionTriggerRequest(msg.Payload);
                    var sink = ActionSink;
                    GameActionResult result = !Options.AllowActions
                        ? new GameActionResult(GameActionStatus.Filtered, "Las acciones remotas están desactivadas en el PC.")
                        : sink == null
                            ? new GameActionResult(GameActionStatus.NotSupported, "El PC no tiene conexión de acciones con el juego.")
                            : await sink.TriggerAsync(name, hold, ct).ConfigureAwait(false);
                    return RelayFraming.Encode(RelayMessageType.ActionTriggerResponse, RelayPayloads.ActionTriggerResponse(id, result));
                }
            }
            return null;
        }

        // ═══════════════════════ Descubrimiento ═══════════════════════

        private async Task BeaconLoopAsync(CancellationToken ct)
        {
            try
            {
                using (var udp = new UdpClient())
                {
                    udp.EnableBroadcast = true;
                    var target = new IPEndPoint(Options.DiscoveryAddress, Options.DiscoveryPort);
                    while (!ct.IsCancellationRequested)
                    {
                        string msg = $"{RelayProtocol.DiscoveryMagic}|{BoundPort}|{Options.ServerName}|{(string.IsNullOrEmpty(Options.Pin) ? 0 : 1)}";
                        var bytes = Encoding.UTF8.GetBytes(msg);
                        try { await udp.SendAsync(bytes, bytes.Length, target).ConfigureAwait(false); }
                        catch (SocketException) { /* red no disponible: reintentar */ }
                        await Task.Delay(Options.DiscoveryInterval, ct).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Error?.Invoke(ex); }
        }

        // ═══════════════════════ Cliente conectado ═══════════════════════

        private sealed class ClientConnection
        {
            private const long DropLiveAbove = 1 * 1024 * 1024;   // con más de 1 MB en cola se descartan tramas en directo
            private const long CloseAbove = 64 * 1024 * 1024;     // con más de 64 MB se cierra (la tablet reconectará)

            private readonly TcpClient _tcp;
            private readonly NetworkStream _stream;
            private readonly RelayServer _server;
            private readonly ConcurrentQueue<byte[]> _queue = new ConcurrentQueue<byte[]>();
            private readonly SemaphoreSlim _signal = new SemaphoreSlim(0);
            private readonly SemaphoreSlim _writeLock = new SemaphoreSlim(1, 1);
            private long _queuedBytes;
            private volatile bool _closed;

            public string Name { get; }

            public ClientConnection(TcpClient tcp, string name, RelayServer server)
            {
                _tcp = tcp;
                _stream = tcp.GetStream();
                _server = server;
                Name = name;
            }

            public void Enqueue(byte[] frame, bool droppable)
            {
                if (_closed) return;
                long q = Interlocked.Read(ref _queuedBytes);
                if (droppable && q > DropLiveAbove) return;
                if (q > CloseAbove) { Close(); return; }
                Interlocked.Add(ref _queuedBytes, frame.Length);
                _queue.Enqueue(frame);
                _signal.Release();
            }

            public void StartWriter(CancellationToken ct) => _ = Task.Run(() => WriteLoopAsync(ct));

            private async Task WriteLoopAsync(CancellationToken ct)
            {
                try
                {
                    while (!_closed && !ct.IsCancellationRequested)
                    {
                        await _signal.WaitAsync(ct).ConfigureAwait(false);
                        if (!_queue.TryDequeue(out var frame)) continue;
                        Interlocked.Add(ref _queuedBytes, -frame.Length);
                        await SendAsync(frame, ct).ConfigureAwait(false);
                    }
                }
                catch { Close(); }
            }

            private async Task SendAsync(byte[] frame, CancellationToken ct)
            {
                await _writeLock.WaitAsync(ct).ConfigureAwait(false);
                try { await _stream.WriteAsync(frame, 0, frame.Length, ct).ConfigureAwait(false); }
                finally { _writeLock.Release(); }
            }

            public async Task ReadLoopAsync(CancellationToken ct)
            {
                while (!_closed && !ct.IsCancellationRequested)
                {
                    var msg = await RelayFraming.ReadAsync(_stream, ct).ConfigureAwait(false);
                    if (msg == null) break;
                    var m = msg.Value;
                    // Las peticiones de acciones pueden tardar: se atienden aparte para no bloquear la lectura.
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            var reply = await _server.HandleRequestAsync(m, ct).ConfigureAwait(false);
                            if (reply != null) await SendAsync(reply, ct).ConfigureAwait(false);
                        }
                        catch (Exception ex) when (!(ex is OperationCanceledException)) { _server.Error?.Invoke(ex); }
                    });
                }
            }

            public void Close()
            {
                if (_closed) return;
                _closed = true;
                try { _tcp.Close(); } catch { /* ignorar */ }
                _signal.Release();
            }
        }
    }

    internal static class TaskArrayExtensions
    {
        public static Task[] WhereNotNull(this Task[] tasks)
        {
            var l = new List<Task>(tasks.Length);
            foreach (var t in tasks) if (t != null) l.Add(t);
            return l.ToArray();
        }
    }
}
