using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SCTelemetry.Telemetry.Live;

namespace SCTelemetry.Relay
{
    /// <summary>
    /// Protocolo PC → tablet. Sobre TCP, cada mensaje es: [tipo: 1 byte][longitud: 4 bytes LE][carga].
    /// Se reenvían en bruto las líneas de Game.log y las tramas protobuf del juego, para que la tablet
    /// use exactamente el mismo parser, mapper y GameState que el PC.
    /// </summary>
    public static class RelayProtocol
    {
        /// <summary>2: el PIN ya no viaja por la red (reto + HMAC).</summary>
        public const int Version = 2;
        public const int DefaultPort = 47621;
        public const int DiscoveryPort = 47622;
        public const string DiscoveryMagic = "SCTEL1";
        public const int MaxPayload = 16 * 1024 * 1024;
    }

    public enum RelayMessageType : byte
    {
        Hello = 1,            // cliente → servidor: versión, nombre
        Welcome = 2,          // servidor → cliente: aceptado, motivo, nombre, acciones permitidas
        Challenge = 3,        // servidor → cliente: número aleatorio y si hace falta PIN
        Auth = 4,             // cliente → servidor: HMAC-SHA256(PIN, reto)
        LogReset = 10,        // nuevo fichero de log (ruta)
        LogLines = 11,        // lote de líneas
        LogIdle = 12,         // fin del histórico / sin datos nuevos
        LiveFrame = 20,       // TelemetryStreamResponse serializado (bytes del juego)
        LiveState = 21,       // estado de conexión del PC con el juego
        ActionListRequest = 30,
        ActionListResponse = 31,
        ActionTriggerRequest = 32,
        ActionTriggerResponse = 33,
        Ping = 40,
        Pong = 41,
        HistoryRequest = 50,  // la tablet pide el historial de sesiones del PC
        HistoryResponse = 51,
    }

    public readonly struct RelayMessage
    {
        public readonly RelayMessageType Type;
        public readonly byte[] Payload;
        public RelayMessage(RelayMessageType type, byte[] payload) { Type = type; Payload = payload ?? Array.Empty<byte>(); }
    }

    /// <summary>Lectura/escritura de mensajes enmarcados.</summary>
    public static class RelayFraming
    {
        public static byte[] Encode(RelayMessageType type, byte[] payload)
        {
            payload ??= Array.Empty<byte>();
            var buf = new byte[5 + payload.Length];
            buf[0] = (byte)type;
            WriteInt32(buf, 1, payload.Length);
            Buffer.BlockCopy(payload, 0, buf, 5, payload.Length);
            return buf;
        }

        public static async Task<RelayMessage?> ReadAsync(Stream s, CancellationToken ct)
        {
            var header = new byte[5];
            if (!await ReadExactlyAsync(s, header, 5, ct).ConfigureAwait(false)) return null;
            int len = BitConverter.ToInt32(header, 1);
            if (!BitConverter.IsLittleEndian) len = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(len);
            if (len < 0 || len > RelayProtocol.MaxPayload) throw new InvalidDataException($"Mensaje de {len} bytes fuera de rango");
            var payload = new byte[len];
            if (len > 0 && !await ReadExactlyAsync(s, payload, len, ct).ConfigureAwait(false)) return null;
            return new RelayMessage((RelayMessageType)header[0], payload);
        }

        private static async Task<bool> ReadExactlyAsync(Stream s, byte[] buf, int count, CancellationToken ct)
        {
            int read = 0;
            while (read < count)
            {
                int n = await s.ReadAsync(buf, read, count - read, ct).ConfigureAwait(false);
                if (n == 0) return false;
                read += n;
            }
            return true;
        }

        private static void WriteInt32(byte[] b, int at, int v)
        {
            b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); b[at + 2] = (byte)(v >> 16); b[at + 3] = (byte)(v >> 24);
        }
    }

    /// <summary>
    /// Autenticación por PIN sin enviarlo: el PC manda un reto aleatorio y la tablet responde HMAC-SHA256(PIN, reto).
    /// Quien escuche la wifi ve el reto y la respuesta, pero no puede sacar el PIN ni reutilizarla (el reto cambia).
    /// </summary>
    public static class RelayAuth
    {
        public const int NonceSize = 16;

        public static byte[] NewNonce()
        {
            var b = new byte[NonceSize];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(b);
            return b;
        }

        public static byte[] Proof(string pin, byte[] nonce)
        {
            using (var h = new System.Security.Cryptography.HMACSHA256(Encoding.UTF8.GetBytes(pin ?? "")))
                return h.ComputeHash(nonce);
        }

        /// <summary>Comparación en tiempo constante (no revela cuántos bytes coinciden).</summary>
        public static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        /// <summary>PIN aleatorio de 6 cifras.</summary>
        public static string NewPin()
        {
            var b = new byte[4];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(b);
            return (BitConverter.ToUInt32(b, 0) % 1_000_000).ToString("000000");
        }
    }

    /// <summary>Codificación de las cargas de cada tipo de mensaje (BinaryWriter, UTF-8).</summary>
    public static class RelayPayloads
    {
        private static byte[] Write(Action<BinaryWriter> w)
        {
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms, Encoding.UTF8))
            {
                w(bw);
                bw.Flush();
                return ms.ToArray();
            }
        }

        private static T Read<T>(byte[] p, Func<BinaryReader, T> r)
        {
            using (var ms = new MemoryStream(p))
            using (var br = new BinaryReader(ms, Encoding.UTF8))
                return r(br);
        }

        // ── Saludo ──
        public static byte[] Hello(string clientName) =>
            Write(w => { w.Write(RelayProtocol.Version); w.Write(clientName ?? ""); });

        /// <summary>Lee versión y nombre (un cliente de la versión 1 añade el PIN detrás: se ignora).</summary>
        public static (int version, string clientName) ReadHello(byte[] p) =>
            Read(p, r =>
            {
                int v = r.ReadInt32();
                string name = r.BaseStream.Position < r.BaseStream.Length ? r.ReadString() : "";
                return (v, name);
            });

        public static byte[] Challenge(byte[] nonce, bool pinRequired) =>
            Write(w => { w.Write(nonce.Length); w.Write(nonce); w.Write(pinRequired); });

        public static (byte[] nonce, bool pinRequired) ReadChallenge(byte[] p) =>
            Read(p, r => { int n = r.ReadInt32(); return (r.ReadBytes(n), r.ReadBoolean()); });

        public static byte[] Welcome(bool accepted, string reason, string serverName, bool actionsAllowed) =>
            Write(w => { w.Write(RelayProtocol.Version); w.Write(accepted); w.Write(reason ?? ""); w.Write(serverName ?? ""); w.Write(actionsAllowed); });

        public static (int version, bool accepted, string reason, string serverName, bool actionsAllowed) ReadWelcome(byte[] p) =>
            Read(p, r => (r.ReadInt32(), r.ReadBoolean(), r.ReadString(), r.ReadString(), r.ReadBoolean()));

        // ── Log ──
        public static byte[] Text(string s) => Encoding.UTF8.GetBytes(s ?? "");
        public static string ReadText(byte[] p) => Encoding.UTF8.GetString(p);

        public static byte[] LogLines(IReadOnlyList<string> lines, int start, int count) =>
            Write(w => { w.Write(count); for (int i = 0; i < count; i++) w.Write(lines[start + i]); });

        public static string[] ReadLogLines(byte[] p) => Read(p, r =>
        {
            int n = r.ReadInt32();
            var a = new string[n];
            for (int i = 0; i < n; i++) a[i] = r.ReadString();
            return a;
        });

        // ── Estado en directo ──
        public static byte[] LiveState(LiveConnectionState s, string detail) =>
            Write(w => { w.Write((byte)s); w.Write(detail ?? ""); });

        public static (LiveConnectionState state, string detail) ReadLiveState(byte[] p) =>
            Read(p, r => ((LiveConnectionState)r.ReadByte(), r.ReadString()));

        // ── Acciones ──
        public static byte[] ActionListRequest(int id) => Write(w => w.Write(id));
        public static int ReadActionListRequest(byte[] p) => Read(p, r => r.ReadInt32());

        public static byte[] ActionListResponse(int id, bool? supported, IReadOnlyList<TriggerableAction> actions) => Write(w =>
        {
            w.Write(id);
            w.Write((byte)(supported == null ? 0 : supported.Value ? 1 : 2));
            w.Write(actions?.Count ?? 0);
            if (actions != null)
                foreach (var a in actions) { w.Write(a.Name ?? ""); w.Write(a.Category ?? ""); w.Write(a.Holdable); }
        });

        public static (int id, bool? supported, TriggerableAction[] actions) ReadActionListResponse(byte[] p) => Read(p, r =>
        {
            int id = r.ReadInt32();
            byte s = r.ReadByte();
            int n = r.ReadInt32();
            var list = new TriggerableAction[n];
            for (int i = 0; i < n; i++) list[i] = new TriggerableAction { Name = r.ReadString(), Category = r.ReadString(), Holdable = r.ReadBoolean() };
            return (id, s == 0 ? (bool?)null : s == 1, list);
        });

        public static byte[] ActionTriggerRequest(int id, string name, uint? holdMs) =>
            Write(w => { w.Write(id); w.Write(name ?? ""); w.Write(holdMs.HasValue); w.Write(holdMs ?? 0); });

        public static (int id, string name, uint? holdMs) ReadActionTriggerRequest(byte[] p) => Read(p, r =>
        {
            int id = r.ReadInt32();
            string name = r.ReadString();
            bool has = r.ReadBoolean();
            uint hold = r.ReadUInt32();
            return (id, name, has ? hold : (uint?)null);
        });

        // ── Historial ──
        public static byte[] HistoryRequest(int id) => Write(w => w.Write(id));
        public static int ReadHistoryRequest(byte[] p) => Read(p, r => r.ReadInt32());

        public static byte[] HistoryResponse(int id, IReadOnlyList<SCTelemetry.Telemetry.History.SessionSummary> sessions) => Write(w =>
        {
            w.Write(id);
            w.Write(sessions?.Count ?? 0);
            if (sessions != null)
            {
                foreach (var s in sessions) SCTelemetry.Telemetry.History.SessionHistory.WriteSummary(w, s);
                foreach (var s in sessions) SCTelemetry.Telemetry.History.SessionHistory.WriteMoney(w, s);
            }
        });

        public static (int id, SCTelemetry.Telemetry.History.SessionSummary[] sessions) ReadHistoryResponse(byte[] p) => Read(p, r =>
        {
            int id = r.ReadInt32();
            int n = r.ReadInt32();
            var a = new SCTelemetry.Telemetry.History.SessionSummary[n];
            for (int i = 0; i < n; i++) a[i] = SCTelemetry.Telemetry.History.SessionHistory.ReadSummary(r);
            // Un PC con una versión anterior no envía este bloque
            if (r.BaseStream.Position < r.BaseStream.Length)
                for (int i = 0; i < n; i++) SCTelemetry.Telemetry.History.SessionHistory.ReadMoney(r, a[i]);
            return (id, a);
        });

        public static byte[] ActionTriggerResponse(int id, GameActionResult result) =>
            Write(w => { w.Write(id); w.Write((byte)result.Status); w.Write(result.Message ?? ""); });

        public static (int id, GameActionResult result) ReadActionTriggerResponse(byte[] p) => Read(p, r =>
        {
            int id = r.ReadInt32();
            var status = (GameActionStatus)r.ReadByte();
            return (id, new GameActionResult(status, r.ReadString()));
        });
    }
}
