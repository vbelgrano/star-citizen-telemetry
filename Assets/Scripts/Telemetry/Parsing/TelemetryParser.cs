using System;
using System.Collections.Generic;
using SCTelemetry.Telemetry.Parsing.Rules;

namespace SCTelemetry.Telemetry.Parsing
{
    /// <summary>
    /// Convierte líneas crudas de Game.log en eventos tipados.
    /// No es thread-safe: úsalo desde un único hilo (el de la fuente de líneas).
    /// </summary>
    public sealed class TelemetryParser
    {
        private const int MaxContinuationLines = 8;
        private const double ContinuationWindowMs = 50;

        private readonly Dictionary<string, List<LogRule>> _byCategory = new Dictionary<string, List<LogRule>>(StringComparer.Ordinal);
        private readonly List<LogRule> _rawRules = new List<LogRule>();

        // Entrada multilínea pendiente de completar.
        private LogRule _pendingRule;
        private LogLine _pendingLine;
        private int _pendingCount;

        /// <summary>Se invoca si una regla lanza una excepción (la línea se descarta y se sigue).</summary>
        public event Action<LogRule, string, Exception> RuleFailed;

        public long LinesSeen { get; private set; }
        public long LinesUnparsed { get; private set; }
        public long EventsEmitted { get; private set; }

        public IEnumerable<LogRule> Rules
        {
            get
            {
                foreach (var list in _byCategory.Values)
                    foreach (var r in list)
                        yield return r;
                foreach (var r in _rawRules)
                    yield return r;
            }
        }

        /// <summary>Parser con todas las reglas integradas.</summary>
        public static TelemetryParser CreateDefault()
        {
            var p = new TelemetryParser();
            p.Add(new SessionStartedRule());
            p.Add(new PlayerSpawnedRule());
            p.Add(new JoinPuRule());
            p.Add(ShardAssignedRule.UpdateVariant());
            p.Add(ShardAssignedRule.JoinVariant());
            p.Add(new ServerConnectedRule());
            p.Add(new ServerDisconnectedRule());
            p.Add(new VehicleControlReleasedRule());
            p.Add(new VehicleDestroyedRule());
            p.Add(new ActorDeathRule());
            p.Add(new ActorDiedInVehicleRule());
            p.Add(new RouteObstructedRule());
            p.Add(new LoginQueueRule());
            p.Add(new MedBedSurgeryRule());
            p.Add(new VehicleListRule());
            p.Add(new QuantumTargetSelectedRule());
            p.Add(new QuantumRouteCalculatedRule());
            p.Add(new QuantumRouteReadyRule());
            p.Add(new QuantumArrivedRule());
            p.Add(new LocationReportedRule());
            p.Add(new HudNotificationRule());
            p.Add(new MissionEndedRule());
            p.Add(PartyMarkerRule.In());
            p.Add(PartyMarkerRule.Out());
            p.Add(ShopPurchaseRule.KioskVariant());
            p.Add(ShopPurchaseRule.StandardVariant());
            p.Add(new CommodityTradeRule(TradeDirection.Buy));
            p.Add(new CommodityTradeRule(TradeDirection.Sell));
            p.Add(new ShopTransactionResultRule("CEntityComponentShopUIProvider::RmShopFlowResponse"));
            p.Add(new ShopTransactionResultRule("CEntityComponentShoppingProvider::RmShopFlowResponse"));
            // Las ventas de mercancía que fallan (p. ej. InvalidQuantityError) solo se anuncian aquí, nivel [Error]
            p.Add(new ShopTransactionResultRule("CEntityComponentCommodityUIProvider::RmToken_CommodityTransactionResponse"));
            return p;
        }

        public TelemetryParser Add(LogRule rule)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));

            if (rule.Category != null)
            {
                if (!_byCategory.TryGetValue(rule.Category, out var list))
                    _byCategory[rule.Category] = list = new List<LogRule>(1);
                list.Add(rule);
            }
            else if (!string.IsNullOrEmpty(rule.RawContains))
            {
                _rawRules.Add(rule);
            }
            else
            {
                throw new ArgumentException($"La regla '{rule.Id}' necesita Category o RawContains.");
            }
            return this;
        }

        public void AddPatternRules(PatternRuleSet set)
        {
            if (set?.rules == null) return;
            foreach (var def in set.rules)
                Add(new PatternRule(def));
        }

        /// <summary>Olvida cualquier entrada multilínea a medias (llamar al cambiar de fichero).</summary>
        public void Reset()
        {
            _pendingRule = null;
            _pendingCount = 0;
        }

        /// <summary>
        /// Procesa una línea cruda y añade a <paramref name="output"/> los eventos que se completen.
        /// Puede añadir 0, 1 o 2 eventos (2 si la línea cierra una entrada pendiente y produce otra).
        /// </summary>
        public void ParseLine(string raw, List<TelemetryEvent> output)
        {
            LinesSeen++;
            if (!LogLine.TryParse(raw, out var line))
            {
                LinesUnparsed++;
                return;
            }

            if (_pendingRule != null)
            {
                // Cada línea física lleva su propio timestamp, que puede ir 1-2 ms por detrás del de la entrada.
                double deltaMs = (line.Timestamp - _pendingLine.Timestamp).TotalMilliseconds;
                bool isContinuation = line.IsBare && !line.IsIndented && deltaMs >= 0 && deltaMs <= ContinuationWindowMs;
                if (isContinuation)
                {
                    _pendingLine = _pendingLine.WithMessage(_pendingLine.Message + "\n" + line.Message,
                        _pendingLine.Raw + "\n" + line.Raw);
                    _pendingCount++;
                    if (_pendingCount >= MaxContinuationLines || !_pendingRule.NeedsContinuation(_pendingLine))
                        FlushPending(output);
                    return;
                }
                FlushPending(output);
            }

            if (line.Category != null && _byCategory.TryGetValue(line.Category, out var rules))
            {
                foreach (var rule in rules)
                {
                    if (SafeNeedsContinuation(rule, line))
                    {
                        _pendingRule = rule;
                        _pendingLine = line;
                        _pendingCount = 0;
                        return;
                    }
                    if (TryRule(rule, line, output))
                        return;
                }
            }

            foreach (var rule in _rawRules)
            {
                if (raw.IndexOf(rule.RawContains, StringComparison.Ordinal) >= 0 && TryRule(rule, line, output))
                    return;
            }
        }

        /// <summary>Emite la entrada pendiente aunque no esté completa (fin de fichero, etc.).</summary>
        public void Flush(List<TelemetryEvent> output)
        {
            if (_pendingRule != null)
                FlushPending(output);
        }

        private void FlushPending(List<TelemetryEvent> output)
        {
            var rule = _pendingRule;
            var line = _pendingLine;
            _pendingRule = null;
            _pendingCount = 0;
            TryRule(rule, line, output);
        }

        private bool SafeNeedsContinuation(LogRule rule, in LogLine line)
        {
            try { return rule.NeedsContinuation(line); }
            catch (Exception ex) { RuleFailed?.Invoke(rule, line.Raw, ex); return false; }
        }

        private bool TryRule(LogRule rule, in LogLine line, List<TelemetryEvent> output)
        {
            TelemetryEvent evt;
            try
            {
                evt = rule.TryParse(line);
            }
            catch (Exception ex)
            {
                RuleFailed?.Invoke(rule, line.Raw, ex);
                return false;
            }

            if (evt == null) return false;
            evt.Stamp(line);
            output.Add(evt);
            EventsEmitted++;
            return true;
        }
    }
}
