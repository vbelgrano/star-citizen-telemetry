using System.Text.RegularExpressions;

namespace SCTelemetry.Telemetry.Parsing.Rules
{
    /// <summary>"&lt;ts&gt; Log started on Sat Nov 28 18:49:19 2026"</summary>
    public sealed class SessionStartedRule : LogRule
    {
        public override string Id => "session.started";
        public override string RawContains => "Log started on";

        public override TelemetryEvent TryParse(in LogLine line) =>
            line.IsBare && line.Message.StartsWith("Log started on", System.StringComparison.Ordinal)
                ? new SessionStartedEvent()
                : null;
    }

    /// <summary>"[CSessionManager::OnClientSpawned] Spawned!"</summary>
    public sealed class PlayerSpawnedRule : LogRule
    {
        public override string Id => "player.spawned";
        public override string RawContains => "[CSessionManager::OnClientSpawned]";
        public override TelemetryEvent TryParse(in LogLine line) => new PlayerSpawnedEvent();
    }

    /// <summary>"[+] [CIG] {Join PU} [0] id[91f3...] status[1] port[64295]"</summary>
    public sealed class JoinPuRule : LogRule
    {
        private static readonly Regex Rx = new Regex(@"\{Join PU\}.*?id\[(?<id>[^\]]*)\].*?port\[(?<port>\d+)\]", Opts);

        public override string Id => "session.join_pu";
        public override string RawContains => "{Join PU}";

        public override TelemetryEvent TryParse(in LogLine line)
        {
            var m = Rx.Match(line.Raw);
            if (!m.Success) return null;
            return new JoinPuEvent { ShardId = m.Groups["id"].Value, Port = ParseInt(m.Groups["port"].Value) };
        }
    }

    /// <summary>
    /// &lt;Update Shard Id&gt; New Shard Id: pub_euw1b_13165946_330. Old Shard Id ...
    /// &lt;Join PU&gt; address[...] port[...] shard[pub_euw1b_13165946_330] locationId[...]
    /// </summary>
    public sealed class ShardAssignedRule : LogRule
    {
        private static readonly Regex UpdateRx = new Regex(@"New Shard Id: (?<s>[A-Za-z0-9_\-]+)", Opts);
        private static readonly Regex JoinRx = new Regex(@"shard\[(?<s>[A-Za-z0-9_\-]+)\]", Opts);
        private readonly string _category;
        private readonly Regex _rx;

        private ShardAssignedRule(string category, Regex rx) { _category = category; _rx = rx; }
        public static ShardAssignedRule UpdateVariant() => new ShardAssignedRule("Update Shard Id", UpdateRx);
        public static ShardAssignedRule JoinVariant() => new ShardAssignedRule("Join PU", JoinRx);

        public override string Id => "session.shard:" + _category;
        public override string Category => _category;

        public override TelemetryEvent TryParse(in LogLine line)
        {
            var m = _rx.Match(line.Message);
            return m.Success ? new ShardAssignedEvent { ShardName = m.Groups["s"].Value } : null;
        }
    }

    /// <summary>&lt;Channel Connection Complete&gt; map="megamap" gamerules="SC_Frontend" ... nickname="X" playerGEID=123</summary>
    public sealed class ServerConnectedRule : LogRule
    {
        public override string Id => "net.connected";
        public override string Category => "Channel Connection Complete";

        public override TelemetryEvent TryParse(in LogLine line)
        {
            var f = KeyValueFields(line.Message);
            if (!f.ContainsKey("gamerules")) return null;
            return new ServerConnectedEvent
            {
                Map = Get(f, "map"),
                GameRules = Get(f, "gamerules"),
                HostType = Get(f, "hostType"),
                Nickname = Get(f, "nickname"),
                PlayerGeid = ParseLong(Get(f, "playerGEID")),
                Session = Get(f, "session"),
            };
        }
    }

    /// <summary>&lt;Channel Disconnected&gt; cause=30010 reason="Nub destroyed" ... isRemote=0 ... uptime_secs=555.1</summary>
    public sealed class ServerDisconnectedRule : LogRule
    {
        public override string Id => "net.disconnected";
        public override string Category => "Channel Disconnected";

        public override TelemetryEvent TryParse(in LogLine line)
        {
            var f = KeyValueFields(line.Message);
            if (!f.ContainsKey("cause")) return null;
            return new ServerDisconnectedEvent
            {
                Cause = ParseInt(Get(f, "cause")),
                Reason = Get(f, "reason"),
                GameRules = Get(f, "gamerules"),
                IsRemote = Get(f, "isRemote") == "1",
                UptimeSeconds = ParseDouble(Get(f, "uptime_secs")),
            };
        }
    }
}
