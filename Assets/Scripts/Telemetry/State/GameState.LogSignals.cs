using System;
using System.Text.RegularExpressions;

namespace SCTelemetry.Telemetry.State
{
    /// <summary>
    /// Señales sueltas del Game.log: muerte al destruirse la nave, ruta cuántica con obstrucción, cola de entrada al
    /// juego, cirugía en cama médica y tamaño de la flota. Textos reales vistos en 4.10.
    /// </summary>
    public sealed partial class GameState
    {
        /// <summary>Naves del jugador según el servidor, y derechos (seguro/alquiler) recuperados. null si no se ha visto.</summary>
        public int? FleetVehicles { get; private set; }
        public int? FleetEntitlements { get; private set; }

        /// <summary>Último estado de la cola de entrada al juego (antes de entrar al universo).</summary>
        public int? LoginQueuePosition { get; private set; }
        public int? LoginQueueEtaSeconds { get; private set; }
        public DateTime? LoginQueueUtc { get; private set; }

        private string _lastObstruction;
        private DateTime _lastObstructionUtc;

        private void ResetLogSignals()
        {
            FleetVehicles = null;
            FleetEntitlements = null;
            LoginQueuePosition = null;
            LoginQueueEtaSeconds = null;
            LoginQueueUtc = null;
            _lastObstruction = null;
        }

        private enum Signal { NotMine, Changed, Unchanged }

        /// <summary>Una misma muerte llega por gRPC, por "Actor Death" y por "[ActorState] Dead": se cuenta una vez (10 s).</summary>
        private bool DeathAlreadyCounted(DateTime t) =>
            _lastLiveDeathUtc != default(DateTime) && (t - _lastLiveDeathUtc).TotalSeconds <= 10;

        private Signal ApplyLogSignal(TelemetryEvent e, DateTime t, bool hist)
        {
            switch (e)
            {
                case ActorDiedInVehicleEvent d:
                    // El log es el del propio jugador; si se conoce el nick y no coincide, se ignora
                    if (!string.IsNullOrEmpty(Nickname) && !string.Equals(d.Actor, Nickname, StringComparison.OrdinalIgnoreCase))
                        return Signal.Unchanged;
                    // El mismo fallecimiento puede llegar también por gRPC o por "Actor Death": se cuenta una vez
                    if (!DeathAlreadyCounted(t)) Deaths++;
                    _lastLiveDeathUtc = t;
                    AddTimeline(t, TimelineCategory.Combat,
                        $"Has muerto al destruirse {Pretty(ParseVehicle(d.Zone, null))}", null, hist, true);
                    return Signal.Changed;

                case RouteObstructedEvent r:
                    // Se recalcula la ruta muchas veces seguidas: una entrada por tramo y minuto
                    string key = r.From + ">" + r.To;
                    if (key == _lastObstruction && (t - _lastObstructionUtc).TotalSeconds < 60) return Signal.Unchanged;
                    _lastObstruction = key;
                    _lastObstructionUtc = t;
                    AddTimeline(t, TimelineCategory.Quantum, $"Ruta de {r.From} a {r.To}: obstrucción, se rodea", r.Obstacle, hist, false);
                    return Signal.Changed;

                case LoginQueueEvent q:
                    bool queueChanged = LoginQueuePosition != q.Position || LoginQueueEtaSeconds != q.EtaSeconds;
                    LoginQueuePosition = q.Position;
                    LoginQueueEtaSeconds = q.EtaSeconds;
                    LoginQueueUtc = t;
                    return queueChanged ? Signal.Changed : Signal.Unchanged;

                case MedBedSurgeryEvent s:
                    if (!s.Success || !s.Any) return Signal.Unchanged;
                    int before = _injuries.Count;
                    _injuries.RemoveAll(x => !x.IsParalysis && Treated(x.BodyPart, s));
                    AddTimeline(t, TimelineCategory.System,
                        $"Cirugía en cama médica: {TreatedParts(s)}", _injuries.Count < before ? "Lesiones tratadas" : null, hist, false);
                    return Signal.Changed;

                case VehicleListEvent v:
                    // Se consulta con mucha frecuencia: solo cuenta si cambia
                    bool fleetChanged = FleetVehicles != v.Vehicles || FleetEntitlements != v.Entitlements;
                    FleetVehicles = v.Vehicles;
                    FleetEntitlements = v.Entitlements;
                    return fleetChanged ? Signal.Changed : Signal.Unchanged;
            }
            return Signal.NotMine;
        }

        // Las lesiones guardan el nombre de la parte en el idioma del juego ("Left arm" / "Brazo izquierdo")
        private static readonly Regex PartHead = new Regex(@"^(head|cabeza)$", Rx);
        private static readonly Regex PartTorso = new Regex(@"^(torso|chest|pecho|tronco)$", Rx);
        private static readonly Regex PartLeftArm = new Regex(@"^(left arm|brazo izquierdo)$", Rx);
        private static readonly Regex PartRightArm = new Regex(@"^(right arm|brazo derecho)$", Rx);
        private static readonly Regex PartLeftLeg = new Regex(@"^(left leg|pierna izquierda)$", Rx);
        private static readonly Regex PartRightLeg = new Regex(@"^(right leg|pierna derecha)$", Rx);

        private static bool Treated(string part, MedBedSurgeryEvent s)
        {
            string p = (part ?? string.Empty).Trim();
            return (s.Head && PartHead.IsMatch(p)) || (s.Torso && PartTorso.IsMatch(p))
                   || (s.LeftArm && PartLeftArm.IsMatch(p)) || (s.RightArm && PartRightArm.IsMatch(p))
                   || (s.LeftLeg && PartLeftLeg.IsMatch(p)) || (s.RightLeg && PartRightLeg.IsMatch(p));
        }

        private static string TreatedParts(MedBedSurgeryEvent s)
        {
            var parts = new System.Collections.Generic.List<string>();
            if (s.Head) parts.Add("cabeza");
            if (s.Torso) parts.Add("torso");
            if (s.LeftArm) parts.Add("brazo izquierdo");
            if (s.RightArm) parts.Add("brazo derecho");
            if (s.LeftLeg) parts.Add("pierna izquierda");
            if (s.RightLeg) parts.Add("pierna derecha");
            return string.Join(" · ", parts); // " · " para que cada parte se traduzca por separado
        }
    }
}
