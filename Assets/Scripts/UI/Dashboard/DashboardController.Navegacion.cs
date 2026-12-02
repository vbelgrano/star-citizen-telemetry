using System;
using System.Collections.Generic;
using System.Linq;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.State;
using SCTelemetry.Telemetry.Localization;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>Pestaña NAVEGACIÓN: dónde estás, adónde vas y qué misiones tienes.</summary>
    public sealed partial class DashboardController
    {
        private Label _nLocation, _nLocationSub, _nHierarchy;
        private Tile _tArmistice, _tMonitored, _tRestricted, _tJurisdiction;
        private Label _nQtLive, _nQtPhase, _nQtFrom, _nQtFuel, _nQtJumps;
        private IconElement _nQtIcon;
        private Label _nContract, _nMissionsSummary;
        private VisualElement _nMissions;
        private Label _nGroupHead, _nChannel;
        private VisualElement _nGroup;
        private Label _nHangar;
        private VisualElement _nRefinery;

        private void BuildNav()
        {
            var loc = _root.Q("nv-location");
            var head = Ui.Box(loc, "icon-head");
            var pin = new IconElement(IconKind.Location, 26);
            pin.Color = StateColors.On;
            head.Add(pin);
            var col = Ui.Box(head, "icon-head-col");
            _nLocation = Ui.Label(col, "card-headline", "Desconocida");
            _nLocationSub = Ui.Label(col, "card-sub");
            _nHierarchy = Ui.Label(loc, "list-sub");
            var zones = Ui.Box(loc, "tiles");
            _tArmistice = new Tile(zones, IconKind.Armistice, "ARMISTICIO");
            _tMonitored = new Tile(zones, IconKind.Sensor, "MONITORIZADO");
            _tRestricted = new Tile(zones, IconKind.Warning, "RESTRINGIDA");
            _tJurisdiction = new Tile(zones, IconKind.Jurisdiction, "JURISDICCIÓN");

            var qt = _root.Q("nv-quantum");
            var qhead = Ui.Box(qt, "icon-head");
            _nQtIcon = new IconElement(IconKind.Quantum, 26);
            qhead.Add(_nQtIcon);
            var qcol = Ui.Box(qhead, "icon-head-col");
            _nQtPhase = Ui.Label(qcol, "card-headline", "Sin ruta");
            _nQtLive = Ui.Label(qcol, "card-sub");
            _nQtFrom = Ui.Label(qt, "list-sub");
            _nQtFuel = Ui.Label(qt, "list-sub");
            _nQtJumps = Ui.Label(qt, "list-sub");

            var m = _root.Q("nv-missions");
            _nContract = Ui.Label(m, "list-main");
            _nMissionsSummary = Ui.Label(m, "card-sub");
            _nMissions = Ui.Scroll(m);

            var g = _root.Q("nv-group");
            _nChannel = Ui.Label(g, "list-head");
            _nGroupHead = Ui.Label(g, "card-sub");
            _nGroup = Ui.Box(g, "list");

            var sv = _root.Q("nv-services");
            _nHangar = Ui.Label(sv, "list-head");
            Ui.Label(sv, "section-label", "REFINERÍA · ÓRDENES LISTAS");
            _nRefinery = Ui.Box(sv, "list");
        }

        private void RefreshNavGroup(GameState s)
        {
            // Canal de nave
            Ui.Set(_nChannel, s.CrewChannelShip == null ? "Sin canal de nave"
                : string.Equals(s.CrewChannelOwner, s.Nickname, StringComparison.OrdinalIgnoreCase)
                    ? $"Canal de tu {s.CrewChannelShip}" : $"A bordo de la {s.CrewChannelShip} de {s.CrewChannelOwner}");
            bool inParty = s.InParty || s.GroupMembers.Count > 0 || s.GroupLeader != null;
            string head;
            if (!inParty) head = "Sin grupo en esta sesión";
            else
            {
                int members = Math.Max(s.GroupMembers.Count, s.PartyPeers.Count);
                head = members > 0 ? $"{members} {(members == 1 ? "miembro" : "miembros")}" : "En grupo";
                if (s.GroupLeader != null)
                    head += $" · líder: {(string.Equals(s.GroupLeader, s.Nickname, StringComparison.OrdinalIgnoreCase) ? "tú" : s.GroupLeader)}";
                if (s.PartyNearby > 0)
                    head += $" · {s.PartyNearby} {(s.PartyNearby == 1 ? "compañero cerca" : "compañeros cerca")}";
                if (s.PartyPeers.Any(x => x.Name == null))
                    head += "\nEl juego no siempre da el nombre: toca un compañero para ponérselo.";
            }
            Ui.Set(_nGroupHead, head);
            _nGroup.Clear();
            // Compañeros vistos por su marcador (id): con nombre si se conoce; si no, se les puede poner uno
            var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in s.PartyPeers.OrderByDescending(x => x.Nearby).ThenBy(x => x.Name ?? "~").Take(8))
            {
                var row = Ui.Box(_nGroup, "list-row clickable");
                var icon = new IconElement(IconKind.Person, 16)
                {
                    Color = p.Name != null && string.Equals(p.Name, s.GroupLeader, StringComparison.OrdinalIgnoreCase) ? StateColors.On
                          : p.Nearby ? StateColors.Ok : StateColors.Muted,
                };
                row.Add(icon);
                var col = Ui.Box(row, "list-main");
                Ui.Label(col, null, p.Name ?? "Compañero sin nombre");
                Ui.Label(col, "list-sub", $"id …{p.ShortId} · {(p.Nearby ? "cerca" : "lejos")}" + (p.Name == null ? " · toca para ponerle nombre" : ""));
                long id = p.PlayerId;
                string current = p.Name;
                row.RegisterCallback<ClickEvent>(_ => OpenPartyNameDialog(id, current));
                if (p.Name != null) named.Add(p.Name);
            }
            foreach (var m in s.GroupMembers.Where(x => !named.Contains(x.Name)).OrderByDescending(x => x.LastSeenUtc).Take(8))
            {
                var row = Ui.Box(_nGroup, "list-row");
                var icon = new IconElement(IconKind.Person, 16)
                {
                    Color = string.Equals(m.Name, s.GroupLeader, StringComparison.OrdinalIgnoreCase) ? StateColors.On : StateColors.Muted,
                };
                row.Add(icon);
                Ui.Label(row, "list-main", m.Name);
                Ui.Label(row, "list-sub", $"{m.LastActivity} · {m.LastSeenUtc.ToLocalTime():HH:mm}");
            }

            // Hangar
            string hangar;
            if (s.HangarQueuePlace.HasValue)
            {
                hangar = $"Hangar: en cola, puesto {s.HangarQueuePlace}";
                if (s.HangarQueueWaitSeconds.HasValue && s.HangarQueueUtc.HasValue)
                {
                    double left = s.HangarQueueWaitSeconds.Value - (DateTime.UtcNow - s.HangarQueueUtc.Value).TotalSeconds;
                    hangar += left > 0 ? $" · máx. {TimeSpan.FromSeconds(left):m\\:ss}" : " · debería estar al llegar";
                }
            }
            else if (s.HangarReadyUtc.HasValue)
                hangar = $"Hangar listo desde las {s.HangarReadyUtc.Value.ToLocalTime():HH:mm}";
            else
                hangar = "Hangar: sin solicitud en esta sesión";
            if (s.FleetVehicles.HasValue) hangar += $" · {s.FleetVehicles.Value} naves en tu flota";
            Ui.Set(_nHangar, hangar);

            // Refinería
            _nRefinery.Clear();
            foreach (var r in s.RefineryOrders.Take(5))
            {
                var row = Ui.Box(_nRefinery, "list-row");
                var icon = new IconElement(IconKind.Mission, 16) { Color = StateColors.Ok };
                row.Add(icon);
                Ui.Label(row, "list-main", r.Location);
                Ui.Label(row, "list-sub", r.TimeUtc.ToLocalTime().ToString("HH:mm"));
            }
            if (s.RefineryOrders.Count == 0) Ui.Label(_nRefinery, "empty-note", "Ninguna orden completada en esta sesión.");
        }

        /// <summary>Viaje cuántico en directo (5.0): fase, destino, ETA y distancia.</summary>
        private void RefreshNavLive(QuantumTravelInfo q)
        {
            Ui.Show(_nQtLive, q != null);
            if (q == null) return;
            string phase = q.State switch
            {
                QuantumTravelState.Off => "Motor cuántico apagado",
                QuantumTravelState.Idle => "Motor cuántico listo",
                QuantumTravelState.Aligning => $"Alineando · spool {Pct(q.SpoolRatio)} · calibración {Pct(q.CalibrationRatio)}",
                QuantumTravelState.Traveling => "EN SALTO CUÁNTICO",
                QuantumTravelState.Cooldown => "Enfriando motor cuántico",
                _ => "Motor cuántico",
            };
            string dest = q.Destination != null ? $" → {q.Destination}" : "";
            string eta = q.EtaSeconds.HasValue ? $" · ETA {TimeSpan.FromSeconds(q.EtaSeconds.Value):mm\\:ss}" : "";
            string dist = q.RemainingDistanceMeters.HasValue ? $" · {(q.RemainingDistanceMeters.Value / 1000).ToString("N0", Es)} km" : "";
            Ui.Set(_nQtLive, phase + dest + eta + dist);
            _nQtIcon.Color = q.State == QuantumTravelState.Traveling ? StateColors.On : StateColors.Muted;
        }

        private void RefreshNavState(GameState s)
        {
            // Ubicación
            Ui.Set(_nLocation, string.IsNullOrEmpty(s.LocationName) ? "Desconocida" : s.LocationName);
            Ui.Set(_nLocationSub, !s.LocationSinceUtc.HasValue ? "Se actualiza al abrir el inventario local o con el viaje cuántico"
                : (s.LocationApproximate ? "Aproximada (según el viaje cuántico) · " : "") + $"desde las {s.LocationSinceUtc.Value.ToLocalTime():HH:mm}");
            Ui.Set(_nHierarchy, s.LocationCode != null && s.LocationCode != s.LocationName ? $"Código: {s.LocationCode}" : "");
            ZoneTile(_tArmistice, s.InArmistice, Severity.Ok, "ARMISTICIO");
            ZoneTile(_tMonitored, s.InMonitoredSpace, Severity.On, "MONITORIZADO");
            ZoneTile(_tRestricted, s.InRestrictedArea ? true : (bool?)null, Severity.Crit, "RESTRINGIDA");
            _tJurisdiction.Show(!string.IsNullOrEmpty(s.Jurisdiction));
            if (!string.IsNullOrEmpty(s.Jurisdiction)) _tJurisdiction.Set(Severity.On, s.Jurisdiction.ToUpperInvariant());

            // Cuántico (Game.log)
            bool active = s.QuantumPhase != QuantumPhase.Idle;
            Ui.Set(_nQtPhase, s.QuantumPhase switch
            {
                QuantumPhase.TargetSelected => $"Destino: {s.QuantumDestination}",
                QuantumPhase.RouteReady => $"Ruta lista a {s.QuantumDestination}",
                QuantumPhase.Arrived => $"Llegada a {s.QuantumDestination}",
                _ => "Sin ruta",
            });
            if (_nQtLive.style.display != DisplayStyle.Flex)
                _nQtIcon.Color = s.QuantumPhase == QuantumPhase.RouteReady ? StateColors.On
                    : s.QuantumPhase == QuantumPhase.Arrived ? StateColors.Ok : StateColors.Muted;
            Ui.Set(_nQtFrom, active && !string.IsNullOrEmpty(s.QuantumOrigin) ? $"Desde: {s.QuantumOrigin}" : "");
            Ui.Set(_nQtFuel, active && s.QuantumFuelEstimate.HasValue ? $"Combustible estimado: {s.QuantumFuelEstimate.Value.ToString("N1", Es)}" : "");
            Ui.Set(_nQtJumps, $"Saltos en la sesión: {s.QuantumJumps}");

            // Misiones
            var c = s.TrackedContract;
            Ui.Show(_nContract, c != null);
            if (c != null)
                Ui.Set(_nContract, $"Seguido: {c.Title}" + (c.ObjectivesTotal > 0 ? $" ({c.ObjectivesCompleted}/{c.ObjectivesTotal})" : "") +
                                   (string.IsNullOrEmpty(c.CurrentObjective) ? "" : $"\n› {c.CurrentObjective}") +
                                   (c.EndsAtUtc.HasValue ? $"\nTermina {c.EndsAtUtc.Value.ToLocalTime():HH:mm}" : ""));
            Ui.Set(_nMissionsSummary, $"{s.ActiveMissions} activas · {s.CompletedMissions} completadas · {s.FailedMissions} fallidas" +
                                         (s.AbandonedMissions > 0 ? $" · {s.AbandonedMissions} abandonadas" : ""));
            _nMissions.Clear();
            foreach (var m in s.Missions.Take(20))
            {
                var row = Ui.Box(_nMissions, "list-row");
                var icon = new IconElement(IconKind.Mission, 16);
                icon.Color = StateColors.For(m.Status switch
                {
                    MissionStatus.Active => Severity.Warn,
                    MissionStatus.Completed => Severity.Ok,
                    MissionStatus.Abandoned => Severity.Off,
                    _ => Severity.Crit,
                });
                row.Add(icon);
                var col = Ui.Box(row, "list-main");
                Ui.Label(col, null, m.Name);
                if (!string.IsNullOrEmpty(m.CurrentObjective) && m.Status == MissionStatus.Active)
                    Ui.Label(col, "list-sub", "› " + m.CurrentObjective);
                Ui.Label(row, "list-sub", m.Status switch
                {
                    MissionStatus.Active => "activa",
                    MissionStatus.Completed => "completada",
                    MissionStatus.Failed => "fallida",
                    MissionStatus.Abandoned => "abandonada",
                    _ => "",
                });
            }
            if (s.Missions.Count == 0) Ui.Label(_nMissions, "empty-note", "Sin contratos en esta sesión.");
            RefreshNavGroup(s);
        }

        // ── Diálogo para poner nombre a un compañero (se recuerda por su id) ──
        private VisualElement _nameOverlay;
        private TextField _nameField;
        private Label _nameInfo;
        private long _nameFor;

        private void OpenPartyNameDialog(long playerId, string current)
        {
            if (_nameOverlay == null || _nameOverlay.panel == null)
            {
                var host = _root.Q("connect-overlay")?.parent ?? _root;
                _nameOverlay = Ui.Box(host, "overlay");
                var dlg = Ui.Box(_nameOverlay, "dialog");
                Ui.Label(dlg, "card-title", "NOMBRE DEL COMPAÑERO");
                _nameInfo = Ui.Label(dlg, "card-sub");
                _nameField = new TextField(Loc.T("Nombre")) { maxLength = 40 };
                _nameField.AddToClassList("form-field");
                dlg.Add(_nameField);
                var row = Ui.Box(dlg, "form-row");
                var save = new Button(() =>
                {
                    _hub?.SetPartyName(_nameFor, _nameField.value);
                    Ui.Show(_nameOverlay, false);
                    _stateVersion = -1;
                }) { text = Loc.T("Guardar") };
                save.AddToClassList("btn"); save.AddToClassList("btn-primary");
                var cancel = new Button(() => Ui.Show(_nameOverlay, false)) { text = Loc.T("Cancelar") };
                cancel.AddToClassList("btn");
                row.Add(save); row.Add(cancel);
            }
            _nameFor = playerId;
            Ui.Set(_nameInfo, $"El juego solo da su id (…{playerId % 1_000_000:000000}). El nombre se guarda en este dispositivo y se usará cada vez que aparezca. Déjalo vacío para quitarlo.");
            _nameField.value = current ?? "";
            Ui.Show(_nameOverlay, true);
            _nameField.Focus();
        }

        private static void ZoneTile(Tile t, bool? inside, Severity whenInside, string label)
        {
            t.Set(inside == true ? whenInside : Severity.Off, label);
            t.SetDim(inside != true);
        }
    }
}
