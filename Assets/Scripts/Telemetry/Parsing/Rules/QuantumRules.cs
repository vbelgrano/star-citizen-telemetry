using System.Text.RegularExpressions;

namespace SCTelemetry.Telemetry.Parsing.Rules
{
    /// <summary>
    /// Base para las líneas de navegación cuántica:
    /// [ItemNavigation][CL][3380] | NOT AUTH | RSI_Galaxy_939514380714[939514380714]|CSCItemNavigation::Func|texto
    /// </summary>
    public abstract class NavigationRule : LogRule
    {
        private static readonly Regex NavRx = new Regex(
            @"\|\s*(?:NOT AUTH|AUTH)\s*\|\s*(?<veh>[^|\[]+)\[(?<id>\d+)\]\|[^|]*\|(?<msg>.*)$", Opts);

        private readonly string _category;
        private readonly Regex _detail;

        protected NavigationRule(string category, string detailPattern)
        {
            _category = category;
            _detail = detailPattern != null ? new Regex(detailPattern, Opts) : null;
        }

        public override string Category => _category;

        public override TelemetryEvent TryParse(in LogLine line)
        {
            var nav = NavRx.Match(line.Message);
            if (!nav.Success) return null;

            Match detail = null;
            if (_detail != null)
            {
                detail = _detail.Match(nav.Groups["msg"].Value);
                if (!detail.Success) return null;
            }

            return Build(VehicleRef.Parse(nav.Groups["veh"].Value, nav.Groups["id"].Value), detail);
        }

        protected abstract TelemetryEvent Build(VehicleRef vehicle, Match detail);
    }

    public sealed class QuantumTargetSelectedRule : NavigationRule
    {
        public QuantumTargetSelectedRule() : base("Player Selected Quantum Target - Local",
            @"selected point (?<dest>\S+) as their destination") { }

        public override string Id => "quantum.target_selected";

        protected override TelemetryEvent Build(VehicleRef vehicle, Match d) =>
            new QuantumTargetSelectedEvent { Vehicle = vehicle, Destination = d.Groups["dest"].Value };
    }

    public sealed class QuantumRouteCalculatedRule : NavigationRule
    {
        public QuantumRouteCalculatedRule() : base("Calculate Route",
            @"Projected Start Location is (?<start>.+?) for route to destination (?<dest>\S+)") { }

        public override string Id => "quantum.route_calculated";

        protected override TelemetryEvent Build(VehicleRef vehicle, Match d) => new QuantumRouteCalculatedEvent
        {
            Vehicle = vehicle,
            StartLocation = d.Groups["start"].Value,
            Destination = d.Groups["dest"].Value,
        };
    }

    /// <summary>... |CSCItemNavigation::CalculateRoute|Successfully calculated route to pyro2 fuel estimate 327267.062500</summary>
    public sealed class QuantumRouteReadyRule : NavigationRule
    {
        public QuantumRouteReadyRule() : base("Calculate Route",
            @"Successfully calculated route to (?<dest>\S+) fuel estimate (?<fuel>[0-9.eE+-]+)") { }

        public override string Id => "quantum.route_ready";

        protected override TelemetryEvent Build(VehicleRef vehicle, Match d) => new QuantumRouteReadyEvent
        {
            Vehicle = vehicle,
            Destination = d.Groups["dest"].Value,
            FuelEstimate = ParseDouble(d.Groups["fuel"].Value),
        };
    }

    public sealed class QuantumArrivedRule : NavigationRule
    {
        public QuantumArrivedRule() : base("Quantum Drive Arrived - Arrived at Final Destination", null) { }

        public override string Id => "quantum.arrived";

        protected override TelemetryEvent Build(VehicleRef vehicle, Match d) =>
            new QuantumArrivedEvent { Vehicle = vehicle };
    }
}
