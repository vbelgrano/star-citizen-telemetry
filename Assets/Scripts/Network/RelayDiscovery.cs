using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SCTelemetry.Relay
{
    /// <summary>PC anunciado en la red local.</summary>
    public sealed class DiscoveredHost
    {
        public string Name { get; internal set; }
        public string Address { get; internal set; }
        public int Port { get; internal set; }
        public bool PinRequired { get; internal set; }
        public DateTime LastSeenUtc { get; internal set; }
        public override string ToString() => $"{Name} ({Address}:{Port})" + (PinRequired ? " [PIN]" : "");
    }

    /// <summary>Escucha las balizas UDP de <see cref="RelayServer"/> para encontrar PCs en la red.</summary>
    public sealed class RelayDiscovery : IDisposable
    {
        private readonly object _sync = new object();
        private readonly Dictionary<string, DiscoveredHost> _hosts = new Dictionary<string, DiscoveredHost>();
        private UdpClient _udp;
        private CancellationTokenSource _cts;

        public int Port { get; }
        public TimeSpan Expiry { get; set; } = TimeSpan.FromSeconds(8);
        public bool IsRunning => _udp != null;

        /// <summary>Se ha descubierto un PC nuevo (hilo de fondo).</summary>
        public event Action<DiscoveredHost> HostFound;

        public RelayDiscovery(int port = RelayProtocol.DiscoveryPort) { Port = port; }

        public IReadOnlyList<DiscoveredHost> Hosts
        {
            get
            {
                var now = DateTime.UtcNow;
                lock (_sync)
                    return _hosts.Values.Where(h => now - h.LastSeenUtc < Expiry).OrderBy(h => h.Name).ToArray();
            }
        }

        public void Start()
        {
            if (IsRunning) return;
            _udp = new UdpClient();
            _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udp.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
            _cts = new CancellationTokenSource();
            var udp = _udp;
            var ct = _cts.Token;
            Task.Run(() => ListenAsync(udp, ct));
        }

        public void Stop()
        {
            _cts?.Cancel();
            try { _udp?.Close(); } catch { /* ignorar */ }
            _udp = null;
            _cts?.Dispose();
            _cts = null;
        }

        public void Dispose() => Stop();

        private async Task ListenAsync(UdpClient udp, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                UdpReceiveResult r;
                try { r = await udp.ReceiveAsync().ConfigureAwait(false); }
                catch { break; }
                if (TryParse(Encoding.UTF8.GetString(r.Buffer), r.RemoteEndPoint.Address.ToString(), out var host))
                    Add(host);
            }
        }

        private void Add(DiscoveredHost h)
        {
            bool isNew;
            lock (_sync)
            {
                string key = $"{h.Address}:{h.Port}";
                isNew = !_hosts.ContainsKey(key);
                _hosts[key] = h;
            }
            if (isNew) HostFound?.Invoke(h);
        }

        /// <summary>"SCTEL1|47621|NOMBRE-PC|1"</summary>
        public static bool TryParse(string message, string address, out DiscoveredHost host)
        {
            host = null;
            var parts = (message ?? "").Split('|');
            if (parts.Length < 4 || parts[0] != RelayProtocol.DiscoveryMagic || !int.TryParse(parts[1], out int port)) return false;
            host = new DiscoveredHost
            {
                Port = port,
                Name = parts[2],
                PinRequired = parts[3] == "1",
                Address = address,
                LastSeenUtc = DateTime.UtcNow,
            };
            return true;
        }
    }
}
