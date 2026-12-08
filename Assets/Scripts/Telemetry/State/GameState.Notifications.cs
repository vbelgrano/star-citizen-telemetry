using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace SCTelemetry.Telemetry.State
{
    /// <summary>
    /// Avisos del HUD que traen datos útiles: lesiones, refinería, grupo y tripulación, hangar.
    /// Textos reales vistos en Game.log 4.10 (inglés y español); los marcados "supuesto" aún no se han visto.
    /// </summary>
    public sealed partial class GameState
    {
        private const RegexOptions Rx = RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;

        // Lesiones: "Minor Injury Detected - Left arm - Tier 3 Treatment Required" /
        //           "Lesión menor detectada - Brazo izquierdo - Tratamiento de nivel 3 requerido"
        private static readonly Regex InjuryEn = new Regex(@"^(Minor|Moderate|Major|Severe|Critical) Injury Detected - (.+?) - Tier (\d)", Rx);
        private static readonly Regex InjuryEs = new Regex(@"^Lesi[oó]n (menor|leve|moderada|mayor|grave|severa|cr[ií]tica) detectada - (.+?) - Tratamiento de nivel (\d)", Rx);
        private static readonly Regex Paralysis = new Regex(@"^(Partial Paralysis|Par[aá]lisis parcial)", Rx);
        private static readonly Regex MedBedHealed = new Regex(@"^(Medical Bed|Cama m[eé]dica)\b.*(restored|restaurado)", Rx | RegexOptions.Singleline);

        // Refinería: "A Refinery Work Order has been Completed at Levski" / "Se completo una orden de trabajo de refineria en HUR-L1 ..."
        private static readonly Regex RefineryEn = new Regex(@"Refinery Work Order has been Completed at (.+?)\s*:?\s*$", Rx);
        private static readonly Regex RefineryEs = new Regex(@"orden de trabajo de refiner[ií]a en (.+?)\s*:?\s*$", Rx);

        // Grupo: "WingmanOne has joined the party." / "wingman_two se ha unido a canal 'RSI Galaxy : Yo'."
        private static readonly Regex PartyJoinEn = new Regex(@"(\S+) has joined the party", Rx);
        private static readonly Regex PartyLeftEn = new Regex(@"(\S+) has left the party", Rx);
        private static readonly Regex PartyJoinEs = new Regex(@"(\S+) se ha unido a(?:l)? (?:canal|grupo)", Rx);
        private static readonly Regex PartyLeftEs = new Regex(@"(\S+) ha dejado (?:el|la) (?:canal|grupo)", Rx);
        private static readonly Regex LeaderEn = new Regex(@"(\S+) is now party leader", Rx);
        private static readonly Regex LeaderEs = new Regex(@"(\S+) ahora es l[ií]der de grupo", Rx);
        private static readonly Regex Disbanded = new Regex(@"(party has been disbanded|Party Disbanded|grupo (?:se ha )?disuelto)", Rx); // ES supuesto
        // "Has creado\ngrupo:" / "You have created\nparty:"; "You have left the party."
        private static readonly Regex PartyCreated = new Regex(@"^(?:Has creado grupo|You have created party)", Rx);
        private static readonly Regex PartyLeftMe = new Regex(@"^(?:You have left the party|Has dejado el grupo|Has salido del grupo)", Rx); // ES supuesto
        private static readonly Regex QtCalibration = new Regex(@"^(?:Quantum Travel Calibration (Started|Complete) By|Calibraci[oó]n de salto cu[aá]ntico (iniciada|completada) por) (\S+)", Rx);

        // Canal de nave propio: "You have joined channel 'RSI Galaxy : Dueño'." / "Te has unido a canal '...'"
        private static readonly Regex ChannelJoin = new Regex(@"^(?:You have joined channel|Te has unido a(?:l)? canal) '(.+?) : (.+?)'", Rx);
        private static readonly Regex ChannelLeft = new Regex(@"^(?:You have left the channel|Te has salido de(?:l)? canal) '(.+?) : (.+?)'", Rx);

        // Hangar: "Hangar Request Completed" / "Solicitud de hangar completada"; "Joined hangar queue. Your place: 1. Max. estimated wait: 100.000000 s."
        private static readonly Regex HangarReady = new Regex(@"^(Hangar Request Completed|Solicitud de hangar completada)", Rx);
        private static readonly Regex HangarQueue = new Regex(@"(?:hangar queue|cola del hangar).*?(?:place|posici[oó]n):?\s*(\d+).*?(?:wait|espera)[^\d]*([\d.]+)", Rx | RegexOptions.Singleline); // ES supuesto

        /// <summary>Devuelve true si el aviso se ha interpretado (y ya tiene su entrada en el registro).</summary>
        private bool ApplyRichNotification(HudNotificationEvent n, DateTime t, bool hist)
        {
            string text = (n.Text ?? "").Trim();
            string flat = Regex.Replace(text, @"\s*\n\s*", " ");
            Match m;

            // ── Lesiones ──
            if ((m = InjuryEn.Match(flat)).Success || (m = InjuryEs.Match(flat)).Success)
            {
                string part = Capitalize(m.Groups[2].Value.Trim());
                var injury = new InjuryInfo
                {
                    BodyPart = part,
                    Severity = SeverityEs(m.Groups[1].Value),
                    Tier = int.TryParse(m.Groups[3].Value, out var tier) ? tier : 0,
                    TimeUtc = t,
                };
                _injuries.RemoveAll(x => !x.IsParalysis && string.Equals(x.BodyPart, part, StringComparison.OrdinalIgnoreCase));
                _injuries.Add(injury);
                AddTimeline(t, TimelineCategory.Combat, $"Lesión {injury.Severity}: {part}", $"Tratamiento de nivel {injury.Tier}", hist, true);
                return true;
            }
            if (Paralysis.IsMatch(flat))
            {
                if (!_injuries.Any(x => x.IsParalysis))
                {
                    _injuries.Add(new InjuryInfo { BodyPart = "Brazos", Severity = "parálisis", IsParalysis = true, TimeUtc = t });
                    AddTimeline(t, TimelineCategory.Combat, "Parálisis parcial en los brazos", "Se trata con un opioide (p. ej. Roxaphen)", hist, true);
                }
                return true;
            }
            if (MedBedHealed.IsMatch(text))
            {
                // El aviso sale al tumbarse: restaura salud y NDS, pero las lesiones solo se curan con la cirugía
                // (según el nivel de la cama), que llega en MedBedSurgeryEvent. La parálisis sí desaparece.
                _injuries.RemoveAll(x => x.IsParalysis);
                AddTimeline(t, TimelineCategory.System, "Cama médica: salud restaurada", null, hist, false);
                return true;
            }

            // ── Refinería ──
            if ((m = RefineryEn.Match(flat)).Success || (m = RefineryEs.Match(flat)).Success)
            {
                string loc = m.Groups[1].Value.Trim().TrimEnd(':').Trim();
                _refinery.Insert(0, new RefineryOrder { Location = loc, TimeUtc = t });
                Trim(_refinery, 20);
                AddTimeline(t, TimelineCategory.Economy, $"Refinería: orden completada en {loc}", "Pasa a recoger el material", hist, true);
                return true;
            }

            // ── Grupo ──
            if (PartyCreated.IsMatch(flat))
            {
                InParty = true;
                GroupLeader = Nickname;
                AddTimeline(t, TimelineCategory.Network, "Has creado un grupo", null, hist, false);
                return true;
            }
            if (PartyLeftMe.IsMatch(flat))
            {
                LeaveParty();
                AddTimeline(t, TimelineCategory.Network, "Sales del grupo", null, hist, false);
                return true;
            }
            if ((m = QtCalibration.Match(flat)).Success)
            {
                string who = m.Groups[3].Value.TrimEnd(':');
                bool started = m.Groups[1].Success ? m.Groups[1].Value.StartsWith("S", StringComparison.OrdinalIgnoreCase)
                                                   : m.Groups[2].Value.StartsWith("i", StringComparison.OrdinalIgnoreCase);
                if (!IsMe(who)) NoteMember(who, t, started ? "calibra un salto" : "salto calibrado");
                AddTimeline(t, TimelineCategory.Quantum, started ? $"{who} inicia la calibración del salto" : $"{who} completa la calibración del salto", null, hist, false);
                return true;
            }
            if ((m = PartyJoinEn.Match(flat)).Success || (m = PartyJoinEs.Match(flat)).Success)
            {
                string who = m.Groups[1].Value.TrimEnd('.', ':');
                InParty = true;
                if (!IsMe(who)) { NoteMember(who, t, "se unió"); MatchJoinToMarker(who, t); }
                AddTimeline(t, TimelineCategory.Network, $"{who} se une al grupo", null, hist, false);
                return true;
            }
            if ((m = PartyLeftEn.Match(flat)).Success || (m = PartyLeftEs.Match(flat)).Success)
            {
                string who = m.Groups[1].Value;
                _group.RemoveAll(x => string.Equals(x.Name, who, StringComparison.OrdinalIgnoreCase));
                foreach (var peer in _peers.Values.Where(x => string.Equals(x.Name, who, StringComparison.OrdinalIgnoreCase)).ToList())
                    _peers.Remove(peer.PlayerId);
                if (string.Equals(GroupLeader, who, StringComparison.OrdinalIgnoreCase)) GroupLeader = null;
                AddTimeline(t, TimelineCategory.Network, $"{who} deja el grupo", null, hist, false);
                return true;
            }
            if ((m = LeaderEn.Match(flat)).Success || (m = LeaderEs.Match(flat)).Success)
            {
                GroupLeader = m.Groups[1].Value;
                InParty = true;
                if (!IsMe(GroupLeader)) NoteMember(GroupLeader, t, "líder");
                AddTimeline(t, TimelineCategory.Network, IsMe(GroupLeader) ? "Ahora eres el líder del grupo" : $"{GroupLeader} es ahora el líder del grupo", null, hist, false);
                return true;
            }
            if (Disbanded.IsMatch(flat))
            {
                LeaveParty();
                AddTimeline(t, TimelineCategory.Network, "El grupo se ha disuelto", null, hist, false);
                return true;
            }

            // ── Canal de nave ──
            if ((m = ChannelJoin.Match(flat)).Success)
            {
                CrewChannelShip = m.Groups[1].Value.Trim();
                CrewChannelOwner = m.Groups[2].Value.Trim();
                AddTimeline(t, TimelineCategory.Vehicle,
                    IsMe(CrewChannelOwner) ? $"Canal de tu nave: {CrewChannelShip}" : $"Canal de {CrewChannelShip} de {CrewChannelOwner}", null, hist, false);
                return true;
            }
            if ((m = ChannelLeft.Match(flat)).Success)
            {
                if (string.Equals(CrewChannelShip, m.Groups[1].Value.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    CrewChannelShip = null;
                    CrewChannelOwner = null;
                }
                AddTimeline(t, TimelineCategory.Vehicle, $"Sales del canal de {m.Groups[1].Value.Trim()}", null, hist, false);
                return true;
            }

            // ── Hangar ──
            if ((m = HangarQueue.Match(flat)).Success)
            {
                HangarQueuePlace = int.TryParse(m.Groups[1].Value, out var place) ? place : (int?)null;
                HangarQueueWaitSeconds = double.TryParse(m.Groups[2].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var wait) ? wait : (double?)null;
                HangarQueueUtc = t;
                HangarReadyUtc = null;
                AddTimeline(t, TimelineCategory.Location, $"En cola para el hangar (puesto {HangarQueuePlace})",
                    HangarQueueWaitSeconds.HasValue ? $"Espera máxima estimada {HangarQueueWaitSeconds:0} s" : null, hist, false);
                return true;
            }
            if (HangarReady.IsMatch(flat))
            {
                HangarReadyUtc = t;
                HangarQueuePlace = null;
                HangarQueueWaitSeconds = null;
                AddTimeline(t, TimelineCategory.Location, "Hangar listo", null, hist, false);
                return true;
            }

            return false;
        }

        private const double JoinMatchSeconds = 5;

        private void ApplyPartyMarker(PartyMarkerEvent pm, DateTime t)
        {
            if (!pm.StreamedIn)
            {
                if (_peers.TryGetValue(pm.PlayerId, out var gone)) gone.Nearby = false;
                return;
            }
            InParty = true;
            if (!_peers.TryGetValue(pm.PlayerId, out var p))
            {
                p = new PartyPeer { PlayerId = pm.PlayerId, FirstSeenUtc = t };
                _peers[pm.PlayerId] = p;
            }
            p.Nearby = true;
            p.LastSeenUtc = t;
            if (p.Name == null && _peerNames.TryGetValue(pm.PlayerId, out var known)) p.Name = known;
            // "X se ha unido a grupo" acaba de llegar y este marcador es nuevo: es X
            if (p.Name == null && _pendingJoin.HasValue && Math.Abs((t - _pendingJoin.Value.t).TotalSeconds) <= JoinMatchSeconds)
            {
                Learn(p, _pendingJoin.Value.name);
                _pendingJoin = null;
            }
        }

        /// <summary>Alguien se ha unido: si hay justo un marcador nuevo sin nombre en ese momento, es él.</summary>
        private void MatchJoinToMarker(string who, DateTime t)
        {
            var candidates = _peers.Values.Where(x => x.Name == null && Math.Abs((t - x.FirstSeenUtc).TotalSeconds) <= JoinMatchSeconds).ToList();
            if (candidates.Count == 1) Learn(candidates[0], who);
            else _pendingJoin = (who, t);
        }

        private void Learn(PartyPeer p, string name)
        {
            p.Name = name;
            _peerNames[p.PlayerId] = name;
            PartyNameLearned?.Invoke(p.PlayerId, name);
        }

        private void LeaveParty()
        {
            _group.Clear();
            _peers.Clear();
            _pendingJoin = null;
            GroupLeader = null;
            InParty = false;
        }

        private void NoteMember(string name, DateTime t, string activity)
        {
            name = name.TrimEnd('.', ':', ',');
            var m = _group.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            if (m == null) { m = new GroupMember { Name = name }; _group.Add(m); }
            m.LastSeenUtc = t;
            m.LastActivity = activity;
        }

        private void NoteVehicleUsed(VehicleRef v)
        {
            string name = Pretty(v);
            if (string.IsNullOrEmpty(name) || name == "—" || _vehiclesUsed.Contains(name)) return;
            _vehiclesUsed.Add(name);
        }

        private bool IsMe(string name) =>
            !string.IsNullOrEmpty(Nickname) && string.Equals(name?.TrimEnd('.', ':'), Nickname, StringComparison.OrdinalIgnoreCase);

        private static string SeverityEs(string s)
        {
            switch (s.ToLowerInvariant())
            {
                case "minor": case "menor": case "leve": return "leve";
                case "moderate": case "moderada": return "moderada";
                default: return "grave";
            }
        }

        private static string Capitalize(string s) =>
            string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
