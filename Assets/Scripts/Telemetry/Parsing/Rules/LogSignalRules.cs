using System.Text.RegularExpressions;

namespace SCTelemetry.Telemetry.Parsing.Rules
{
    /// <summary>
    /// <c>&lt;[ActorState] Dead&gt; [ACTOR STATE][CSCActorControlStateDead::PrePhysicsUpdate] Actor 'Nombre' [id] ejected from
    /// zone 'KRIG_P52_Merlin_2000…' [id] to zone '…' due to previous zone being in a destroyed vehicle…</c>
    /// </summary>
    public sealed class ActorDiedInVehicleRule : RegexRule
    {
        public ActorDiedInVehicleRule() : base("[ActorState] Dead",
            @"Actor '(?<actor>[^']+)' \[\d+\] ejected from zone '(?<zone>[^']+)'") { }

        public override string Id => "actor.died_in_vehicle";

        protected override TelemetryEvent Build(Match m, in LogLine line) => new ActorDiedInVehicleEvent
        {
            Actor = m.Groups["actor"].Value,
            Zone = m.Groups["zone"].Value,
        };
    }

    /// <summary>
    /// <c>…|CSCItemNavigation::ProcessNextNodeForRouteRecursive|Found obsruction while routing from Crusader to Mining Base
    /// #R75-5PZ Routing around Obstructing Entity OOC_Stanton_2_Crusader</c> (el log escribe "obsruction").
    /// Solo se usa la categoría "- Routing Around": la otra repite la misma información.
    /// </summary>
    public sealed class RouteObstructedRule : NavigationRule
    {
        public RouteObstructedRule() : base("Found Obstruction while Routing - Routing Around",
            @"obst?ruction while routing from (?<from>.+?) to (?<to>.+?)\s+(?:Routing around\s+)?Obstructing Entity (?<obs>\S+)") { }

        public override string Id => "quantum.route_obstructed";

        protected override TelemetryEvent Build(VehicleRef vehicle, Match d) => new RouteObstructedEvent
        {
            Vehicle = vehicle,
            From = d.Groups["from"].Value.Trim(),
            To = d.Groups["to"].Value.Trim(),
            Obstacle = d.Groups["obs"].Value,
        };
    }

    /// <summary><c>Received a queue status update message with values: queue name global - position 4565 - eta (seconds) 3646</c></summary>
    public sealed class LoginQueueRule : RegexRule
    {
        public LoginQueueRule() : base("AccountLoginQueueStatus",
            @"queue name (?<q>\S+) - position (?<pos>\d+) - eta \(seconds\) (?<eta>\d+)") { }

        public override string Id => "session.login_queue";

        protected override TelemetryEvent Build(Match m, in LogLine line) => new LoginQueueEvent
        {
            Queue = m.Groups["q"].Value,
            Position = ParseInt(m.Groups["pos"].Value),
            EtaSeconds = ParseInt(m.Groups["eta"].Value),
        };
    }

    /// <summary>
    /// <c>Actor: Nombre (…) | [CEntityComponentMedBed::HandleComponentEvent:1101] | -&gt; Perform surgery event Success, med bed
    /// name: Bed_…, vehicle name: none, head: false torso: true leftArm: false rightArm: false leftLeg: false rightLeg: false</c>
    /// </summary>
    public sealed class MedBedSurgeryRule : RegexRule
    {
        public MedBedSurgeryRule() : base("MED BED HEAL",
            @"Perform surgery event (?<res>\w+),.*?head: (?<h>\w+) torso: (?<t>\w+) leftArm: (?<la>\w+) rightArm: (?<ra>\w+) leftLeg: (?<ll>\w+) rightLeg: (?<rl>\w+)") { }

        public override string Id => "actor.medbed_surgery";

        protected override TelemetryEvent Build(Match m, in LogLine line) => new MedBedSurgeryEvent
        {
            Success = m.Groups["res"].Value == "Success",
            Head = Yes(m, "h"), Torso = Yes(m, "t"),
            LeftArm = Yes(m, "la"), RightArm = Yes(m, "ra"),
            LeftLeg = Yes(m, "ll"), RightLeg = Yes(m, "rl"),
        };

        private static bool Yes(Match m, string g) => m.Groups[g].Value == "true";
    }

    /// <summary><c>Fetching vehicle list for player 123 completed. Retrieved 19 entitlements out of 19 vehicules.</c></summary>
    public sealed class VehicleListRule : RegexRule
    {
        public VehicleListRule() : base("VehicleListQuery",
            @"Retrieved (?<ent>\d+) entitlements out of (?<veh>\d+) vehic\w+") { }

        public override string Id => "session.vehicle_list";

        protected override TelemetryEvent Build(Match m, in LogLine line) => new VehicleListEvent
        {
            Entitlements = ParseInt(m.Groups["ent"].Value),
            Vehicles = ParseInt(m.Groups["veh"].Value),
        };
    }
}
