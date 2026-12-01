using System.Text.RegularExpressions;

namespace SCTelemetry.Telemetry.Parsing.Rules
{
    /// <summary>
    /// &lt;Vehicle Control Flow&gt; CVehicleMovementBase::ClearDriver: Local client node [100000000001]
    /// releasing control token for 'RSI_Galaxy_939514380714' [939514380714]
    /// </summary>
    public sealed class VehicleControlReleasedRule : RegexRule
    {
        public VehicleControlReleasedRule() : base("Vehicle Control Flow",
            @"releasing control token for '(?<name>[^']+)' \[(?<id>\d+)\]") { }

        public override string Id => "vehicle.control_released";

        protected override TelemetryEvent Build(Match m, in LogLine line) =>
            new VehicleControlReleasedEvent { Vehicle = VehicleRef.Parse(m.Groups["name"].Value, m.Groups["id"].Value) };
    }

    /// <summary>
    /// &lt;Vehicle Destroyed&gt; Vehicle 'X_123' [123] class 'X' (owner player [1], driver [0]) destroyed:
    /// reason [Collision] level [0] -> [2] flags [4066] killer 'Name' [1] authority [0]
    /// </summary>
    public sealed class VehicleDestroyedRule : RegexRule
    {
        public VehicleDestroyedRule() : base("Vehicle Destroyed",
            @"Vehicle '(?<name>[^']+)' \[(?<id>\d+)\] class '(?<cls>[^']+)' \(owner player \[(?<owner>\d+)\], driver \[(?<driver>\d+)\]\) destroyed: " +
            @"reason \[(?<reason>[^\]]*)\] level \[(?<from>-?\d+)\] -> \[(?<to>-?\d+)\].*?killer '(?<killer>[^']*)' \[(?<kid>\d+)\]") { }

        public override string Id => "vehicle.destroyed";

        protected override TelemetryEvent Build(Match m, in LogLine line) => new VehicleDestroyedEvent
        {
            Vehicle = VehicleRef.Parse(m.Groups["name"].Value, m.Groups["id"].Value, m.Groups["cls"].Value),
            OwnerId = ParseLong(m.Groups["owner"].Value),
            DriverId = ParseLong(m.Groups["driver"].Value),
            Reason = m.Groups["reason"].Value,
            LevelFrom = ParseInt(m.Groups["from"].Value),
            LevelTo = ParseInt(m.Groups["to"].Value),
            KillerName = m.Groups["killer"].Value,
            KillerId = ParseLong(m.Groups["kid"].Value),
        };
    }

    /// <summary>
    /// &lt;Actor Death&gt; CActor::Kill: 'Victim' [id] in zone 'Zone' killed by 'Killer' [id] using 'Weapon' [Class X]
    /// with damage type 'Bullet' ...
    /// Nota: no aparece en los logs revisados; el formato es el conocido de versiones anteriores y la regla es tolerante.
    /// </summary>
    public sealed class ActorDeathRule : RegexRule
    {
        public ActorDeathRule() : base("Actor Death",
            @"'(?<victim>[^']+)' \[(?<vid>\d+)\] in zone '(?<zone>[^']*)' killed by '(?<killer>[^']+)' \[(?<kid>\d+)\]" +
            @"(?: using '(?<weapon>[^']*)')?(?:.*?damage type '(?<dmg>[^']*)')?") { }

        public override string Id => "actor.death";

        protected override TelemetryEvent Build(Match m, in LogLine line) => new ActorDeathEvent
        {
            Victim = m.Groups["victim"].Value,
            VictimId = ParseLong(m.Groups["vid"].Value),
            Zone = m.Groups["zone"].Value,
            Killer = m.Groups["killer"].Value,
            KillerId = ParseLong(m.Groups["kid"].Value),
            Weapon = m.Groups["weapon"].Success ? m.Groups["weapon"].Value : null,
            DamageType = m.Groups["dmg"].Success ? m.Groups["dmg"].Value : null,
        };
    }
}
