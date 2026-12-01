using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SCTelemetry.Relay
{
    /// <summary>
    /// Servidor HTTP mínimo para el overlay de streamers: sirve la página (/overlay) y el último JSON (/api/overlay).
    /// Solo escucha en 127.0.0.1 (no sale del PC), solo atiende GET/HEAD y rechaza cabeceras Host ajenas (contra
    /// páginas web que intenten leerlo desde el navegador del propio usuario). No envía cabeceras CORS.
    /// </summary>
    public sealed class OverlayServer : IDisposable
    {
        public const int DefaultPort = 47622;
        private const int MaxHeaderBytes = 8 * 1024;
        private static readonly TimeSpan IoTimeout = TimeSpan.FromSeconds(3);

        private volatile string _json = OverlayData.Disconnected;
        private TcpListener _listener;
        private CancellationTokenSource _cts;
        private Task _loop;

        public int Port { get; }
        public int BoundPort { get; private set; }
        public bool IsRunning => _listener != null;
        public string Url => $"http://127.0.0.1:{BoundPort}/overlay";
        public event Action<Exception> Error;

        /// <param name="port">0 = que elija el sistema (tests).</param>
        public OverlayServer(int port = DefaultPort) { Port = port; }

        /// <summary>Última copia de los datos (se llama desde el hilo principal; es seguro entre hilos).</summary>
        public void SetPayload(string json) => _json = string.IsNullOrEmpty(json) ? OverlayData.Disconnected : json;

        public void Start()
        {
            if (IsRunning) return;
            _cts = new CancellationTokenSource();
            _listener = new TcpListener(IPAddress.Loopback, Port);
            _listener.Start();
            BoundPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
            var token = _cts.Token;
            _loop = Task.Run(() => AcceptLoop(_listener, token));
        }

        public void Stop()
        {
            if (!IsRunning) return;
            _cts.Cancel();
            try { _listener.Stop(); } catch (Exception) { /* ya cerrado */ }
            _listener = null;
        }

        public void Dispose() => Stop();

        private async Task AcceptLoop(TcpListener listener, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(); }
                catch (Exception) when (token.IsCancellationRequested) { return; }
                catch (ObjectDisposedException) { return; }
                catch (Exception ex) { Error?.Invoke(ex); continue; }
                _ = Task.Run(() => Handle(client, token));
            }
        }

        private async Task Handle(TcpClient client, CancellationToken token)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = (int)IoTimeout.TotalMilliseconds;
                    client.SendTimeout = (int)IoTimeout.TotalMilliseconds;
                    var stream = client.GetStream();
                    var head = await ReadHead(stream, token);
                    if (head == null) return;

                    var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
                    var req = lines[0].Split(' ');
                    if (req.Length < 2) { await Send(stream, 400, "text/plain", "Bad request", false, token); return; }
                    string method = req[0], path = req[1];
                    int q = path.IndexOf('?');
                    if (q >= 0) path = path.Substring(0, q);

                    if (!HostAllowed(lines))
                    {
                        await Send(stream, 421, "text/plain", "Misdirected request", false, token);
                        return;
                    }
                    if (method != "GET" && method != "HEAD")
                    {
                        await Send(stream, 405, "text/plain", "Method not allowed", false, token);
                        return;
                    }

                    bool head_ = method == "HEAD";
                    if (path == "/" || path == "/overlay")
                        await Send(stream, 200, "text/html; charset=utf-8", OverlayPage.Html, head_, token);
                    else if (path == "/api/overlay")
                        await Send(stream, 200, "application/json; charset=utf-8", _json, head_, token);
                    else
                        await Send(stream, 404, "text/plain", "Not found", head_, token);
                }
                catch (Exception) when (token.IsCancellationRequested) { }
                catch (IOException) { /* el navegador cerró la conexión */ }
                catch (SocketException) { }
                catch (Exception ex) { Error?.Invoke(ex); }
            }
        }

        /// <summary>Solo se acepta 127.0.0.1 o localhost con nuestro puerto (o sin Host: HTTP/1.0).</summary>
        private bool HostAllowed(string[] lines)
        {
            for (int i = 1; i < lines.Length; i++)
            {
                if (!lines[i].StartsWith("Host:", StringComparison.OrdinalIgnoreCase)) continue;
                string host = lines[i].Substring(5).Trim().ToLowerInvariant();
                return host == "127.0.0.1:" + BoundPort || host == "localhost:" + BoundPort || host == "[::1]:" + BoundPort;
            }
            return true;
        }

        private static async Task<string> ReadHead(Stream stream, CancellationToken token)
        {
            var buf = new byte[MaxHeaderBytes];
            int len = 0;
            while (len < buf.Length)
            {
                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    cts.CancelAfter(IoTimeout);
                    int n = await stream.ReadAsync(buf, len, buf.Length - len, cts.Token);
                    if (n <= 0) return null;
                    len += n;
                }
                string s = Encoding.ASCII.GetString(buf, 0, len);
                int end = s.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (end >= 0) return s.Substring(0, end);
            }
            return null; // cabecera demasiado grande
        }

        private static async Task Send(Stream stream, int code, string type, string body, bool headOnly, CancellationToken token)
        {
            byte[] data = Encoding.UTF8.GetBytes(body);
            string reason = code == 200 ? "OK" : code == 404 ? "Not Found" : code == 405 ? "Method Not Allowed"
                : code == 421 ? "Misdirected Request" : "Bad Request";
            string head = $"HTTP/1.1 {code} {reason}\r\nContent-Type: {type}\r\nContent-Length: {data.Length}\r\n" +
                          "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n";
            byte[] h = Encoding.ASCII.GetBytes(head);
            await stream.WriteAsync(h, 0, h.Length, token);
            if (!headOnly) await stream.WriteAsync(data, 0, data.Length, token);
            await stream.FlushAsync(token);
        }
    }
}
