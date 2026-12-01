using System;
using System.Text.RegularExpressions;

namespace SCTelemetry.Telemetry.Parsing.Rules
{
    /// <summary>&lt;RequestLocationInventory&gt; Player[Name] requested inventory for Location[Stanton1_Lorville]</summary>
    public sealed class LocationReportedRule : RegexRule
    {
        public LocationReportedRule() : base("RequestLocationInventory",
            @"Player\[(?<p>[^\]]*)\] requested inventory for Location\[(?<loc>[^\]]*)\]") { }

        public override string Id => "player.location";

        protected override TelemetryEvent Build(Match m, in LogLine line) =>
            new LocationReportedEvent { Player = m.Groups["p"].Value, Location = m.Groups["loc"].Value };
    }

    /// <summary>
    /// &lt;SHUDEvent_OnNotification&gt; Added notification "Título: Cuerpo: " [241] to queue. New queue size: 1,
    /// MissionId: [guid], ObjectiveId: []
    /// El texto puede contener saltos de línea; en ese caso la entrada continúa en las líneas siguientes.
    /// </summary>
    /// <summary>
    /// &lt;EndMission&gt; Ending mission for player. MissionId[guid] Player[nick] PlayerId[123] CompletionType[Abandon] Reason[Player left]
    /// </summary>
    public sealed class MissionEndedRule : LogRule
    {
        private static readonly Regex Rx = new Regex(
            @"MissionId\[(?<mid>[0-9a-fA-F-]+)\].*?PlayerId\[(?<pid>\d+)\].*?CompletionType\[(?<type>\w+)\](?:.*?Reason\[(?<reason>[^\]]*)\])?", Opts);

        public override string Id => "mission.ended";
        public override string Category => "EndMission";

        public override TelemetryEvent TryParse(in LogLine line)
        {
            var m = Rx.Match(line.Message);
            if (!m.Success || !Guid.TryParse(m.Groups["mid"].Value, out var id)) return null;
            long.TryParse(m.Groups["pid"].Value, out var pid);
            return new MissionEndedEvent
            {
                MissionId = id,
                PlayerId = pid,
                CompletionType = m.Groups["type"].Value,
                Reason = m.Groups["reason"].Success ? m.Groups["reason"].Value : null,
            };
        }
    }

    /// <summary>&lt;CPartyMarkerComponent RWES&gt; Streamed in party marker id 9271. TrackedEntityId: 100000000001 (UFES = Streaming out)</summary>
    public sealed class PartyMarkerRule : LogRule
    {
        private static readonly Regex Rx = new Regex(@"TrackedEntityId: (?<id>\d+)", Opts);
        private readonly string _category;
        private readonly bool _in;
        private PartyMarkerRule(string category, bool streamedIn) { _category = category; _in = streamedIn; }
        public static PartyMarkerRule In() => new PartyMarkerRule("CPartyMarkerComponent RWES", true);
        public static PartyMarkerRule Out() => new PartyMarkerRule("CPartyMarkerComponent UFES", false);

        public override string Id => "party.marker:" + (_in ? "in" : "out");
        public override string Category => _category;

        public override TelemetryEvent TryParse(in LogLine line)
        {
            var m = Rx.Match(line.Message);
            return m.Success && long.TryParse(m.Groups["id"].Value, out var id) ? new PartyMarkerEvent { PlayerId = id, StreamedIn = _in } : null;
        }
    }

    public sealed class HudNotificationRule : LogRule
    {
        private static readonly Regex Rx = new Regex(
            @"^Added notification ""(?<text>.*)"" \[(?<nid>\d+)\] to queue\..*?MissionId: \[(?<mid>[0-9a-fA-F-]*)\]",
            Opts | RegexOptions.Singleline);

        public override string Id => "hud.notification";
        public override string Category => "SHUDEvent_OnNotification";

        public override bool NeedsContinuation(in LogLine line) =>
            line.Message.StartsWith("Added notification", StringComparison.Ordinal) &&
            line.Message.IndexOf("to queue.", StringComparison.Ordinal) < 0;

        public override TelemetryEvent TryParse(in LogLine line)
        {
            var m = Rx.Match(line.Message);
            if (!m.Success) return null;

            // El juego mete etiquetas de formato propias (p. ej. "<EM4>[25 Rep]</EM4>"): se quitan.
            string text = StripMarkup(m.Groups["text"].Value);
            SplitTitle(text, out var title, out var body);

            Guid? missionId = null;
            if (Guid.TryParse(m.Groups["mid"].Value, out var g) && g != Guid.Empty)
                missionId = g;

            return new HudNotificationEvent
            {
                Text = text,
                Title = title,
                Body = body,
                NotificationId = ParseInt(m.Groups["nid"].Value),
                MissionId = missionId,
            };
        }

        private static readonly Regex MarkupRx = new Regex(@"</?[A-Za-z][A-Za-z0-9]*(=[^>]*)?>", Opts);

        /// <summary>Quita etiquetas tipo &lt;EM4&gt;…&lt;/EM4&gt; y espacios dobles.</summary>
        public static string StripMarkup(string s) =>
            string.IsNullOrEmpty(s) ? s : Regex.Replace(MarkupRx.Replace(s, ""), @"[ \t]{2,}", " ");

        /// <summary>"Contract Accepted:  Orison Platforms Under Attack: " → ("Contract Accepted", "Orison Platforms Under Attack")</summary>
        public static void SplitTitle(string text, out string title, out string body)
        {
            text = (text ?? string.Empty).Trim();
            int idx = text.IndexOf(": ", StringComparison.Ordinal);
            if (idx < 0 && text.EndsWith(":", StringComparison.Ordinal))
                idx = text.Length - 1;

            if (idx < 0)
            {
                title = text;
                body = string.Empty;
                return;
            }

            title = text.Substring(0, idx).Trim();
            body = text.Substring(idx + 1).Trim().TrimEnd(':').Trim();
        }
    }
}
