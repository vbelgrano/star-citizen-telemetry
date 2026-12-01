using System.Collections.Generic;
using System.Linq;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.State;
using SCTelemetry.UI.Ships;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>Pestaña NAVE: sistemas en detalle.</summary>
    public sealed partial class DashboardController
    {
        // Ficha
        private Label _shName, _shSub, _shNote, _shSeat;
        private Label _shShieldFaces;
        private ShipView _shView;

        // Potencia
        private readonly Dictionary<string, Tile> _powerTiles = new Dictionary<string, Tile>();
        private Label _powerNote;

        // Armas
        private Label _wNote;
        private VisualElement _wChips, _wSettings;
        private Chip _wPreset, _wGimbals, _wDecoys, _wNoise;
        private readonly Dictionary<string, Chip> _wSettingChips = new Dictionary<string, Chip>();
        private VisualElement _wList;
        private string _wKey;

        // Testigos detallados + force feedback
        private readonly Dictionary<string, (VisualElement row, AnnunciatorTile tile, Label state)> _annunRows =
            new Dictionary<string, (VisualElement, AnnunciatorTile, Label)>();
        private Meter _ffShaker, _ffGunfire;
        private Label _ffAxes;

        // HUD y ajustes extra de la API
        private VisualElement _shExtras;
        private Chip _xTransform, _xHudScm, _xHudNav, _xLabels, _xCourse, _xBrakeBoost, _xBoostNoGsafe, _xLightAmp, _xTurretAmp;

        private void BuildShip()
        {
            // ── Ficha ──
            var info = _root.Q("sh-info");
            _shName = Ui.Label(info, "card-headline", "—");
            _shSub = Ui.Label(info, "card-sub");
            _shSeat = Ui.Label(info, "list-sub");
            _shNote = Ui.Label(info, "empty-note");
            _shShieldFaces = Ui.Label(info, "list-sub");
            _shExtras = Ui.Box(info, "chips");
            Ui.Label(_shExtras, "chip-label", "HUD Y AJUSTES");
            _xTransform = new Chip(_shExtras, "TRANSFORMACIÓN");
            _xHudScm = new Chip(_shExtras, "HUD AVANZ. SCM");
            _xHudNav = new Chip(_shExtras, "HUD AVANZ. NAV");
            _xLabels = new Chip(_shExtras, "ETIQUETAS");
            _xCourse = new Chip(_shExtras, "PREDICCIÓN RUMBO");
            _xBrakeBoost = new Chip(_shExtras, "FRENO + BOOST");
            _xBoostNoGsafe = new Chip(_shExtras, "BOOST SIN G-SAFE");
            _xLightAmp = new Chip(_shExtras, "AMPLIF. LUZ");
            _xTurretAmp = new Chip(_shExtras, "AMPLIF. LUZ TORRETA");

            // ── Potencia ──
            var power = _root.Q("sh-power");
            _powerNote = Ui.Label(power, "empty-note", "Sin datos de potencia (solo naves espaciales a los mandos).");
            var tiles = Ui.Box(power, "tiles");
            foreach (var (key, icon, label) in new[]
                     {
                         ("pp", IconKind.Power, "PLANTA"), ("eng", IconKind.Engine, "MOTORES"), ("wpn", IconKind.Weapon, "ARMAS"),
                         ("cool", IconKind.Cooler, "REFRIGERACIÓN"), ("ls", IconKind.LifeSupport, "SOPORTE VITAL"), ("grav", IconKind.Gravity, "GRAVEDAD"),
                         ("sens", IconKind.Sensor, "SENSORES"), ("shg", IconKind.Shield, "ESC. GENERAD."), ("she", IconKind.Shield, "ESC. EMISORES"),
                     })
                _powerTiles[key] = new Tile(tiles, icon, label);
            _shView = new ShipView(power, factsParent: info); // la nave, en el hueco grande bajo la potencia

            // ── Armas ──
            var w = _root.Q("sh-weapons");
            _wNote = Ui.Label(w, "empty-note", "Sin armas: ocupa un asiento con control de armas.");
            _wChips = Ui.Box(w, "chips");
            _wPreset = new Chip(_wChips, "PRESET");
            _wGimbals = new Chip(_wChips, "GIMBALS");
            _wDecoys = new Chip(_wChips, "SEÑUELOS");
            _wNoise = new Chip(_wChips, "RUIDO");
            _wSettings = Ui.Box(w, "chips");
            Ui.Label(_wSettings, "chip-label", "AJUSTES");
            foreach (var (key, label) in new[]
                     {
                         ("conv", "CONVERGENCIA FIJA"), ("prec", "LÍNEAS PRECISIÓN"), ("stag", "DISPARO ESCALONADO"),
                         ("lag", "PIPS RETRASO"), ("single", "PIP ÚNICO"), ("fade", "PIPS DIFUMINADOS"), ("mag", "UI AMPLIADA"),
                     })
                _wSettingChips[key] = new Chip(_wSettings, label);
            _wList = Ui.Scroll(w);

            // ── Testigos ──
            // Dentro de un scroll: en pantallas bajas (tablet) la tarjeta no da para todo
            var an = Ui.Scroll(_root.Q("sh-annun"));
            var list = Ui.Box(an, "annun-list");
            foreach (var (key, label) in AnnunDefs)
            {
                var row = Ui.Box(list, "annun-row");
                var tile = new AnnunciatorTile(row, key, label);
                Ui.Label(row, "annun-name", label);
                var st = Ui.Label(row, "annun-state", "—");
                _annunRows[key] = (row, tile, st);
            }
            Ui.Label(an, "section-label", "AVISOS HÁPTICOS (FORCE FEEDBACK)");
            var ff = Ui.Box(an, "meters-grid meters-2 meters-compact");
            _ffShaker = new Meter(ff, "VIBRACIÓN DE STICK");
            _ffGunfire = new Meter(ff, "RETROCESO DE DISPARO");
            _ffAxes = Ui.Label(an, "list-sub");
        }

        private void RefreshShip(VehicleTelemetry v, WeaponsTelemetry weapons, ForceFeedbackTelemetry ff, TurretTelemetry turret)
        {
            var state = _hub.State;

            // Ficha
            if (v != null)
            {
                var vr = GameState.ParseVehicle(v.Name, v.ClassName);
                Ui.Set(_shName, GameState.Pretty(vr));
                Ui.Set(_shSub, $"{KindText(v.Kind)} · {vr.ClassName}" + (vr.EntityId != 0 ? $" · id {vr.EntityId}" : ""));
                Ui.Show(_shNote, false);
            }
            else
            {
                var cur = state?.CurrentVehicle;
                Ui.Set(_shName, cur != null ? GameState.Pretty(cur) : state?.Locomotion == LocomotionState.OnFoot ? "A pie" : "Sin nave");
                Ui.Set(_shSub, "");
                Ui.Set(_shNote, cur != null
                    ? "Sin telemetría de nave (los vehículos de tierra no la envían en 4.10)."
                    : state?.LastVehicle != null ? $"Última: {GameState.Pretty(state.LastVehicle)}" : "");
                Ui.Show(_shNote, !string.IsNullOrEmpty(_shNote.text));
            }
            Ui.Set(_shSeat, state?.SeatRole != null ? $"Puesto: {DisplayNames.SeatRole(state.SeatRole)}" + (state.CrewRole != CrewRole.Unknown ? $" · rol {RoleText(state.CrewRole).ToLowerInvariant()}" : "") : "");
            Ui.Show(_shSeat, state?.SeatRole != null);
            var faces = v?.Shields?.Faces;
            Ui.Set(_shShieldFaces, faces != null && faces.Count > 0
                ? "Escudos por cara: " + string.Join("  ", faces.Select(f => Pct(AlertThresholds.Ratio(f))))
                : "");
            Ui.Show(_shShieldFaces, faces != null && faces.Count > 0);
            RefreshShipExtras(v?.Flight, turret);
            _shView.Set(v != null ? GameState.ParseVehicle(v.Name, v.ClassName).ClassName : state?.CurrentVehicle?.ClassName, _hub.Settings.shipsAsImage);

            // Potencia
            var p = v?.Power;
            Ui.Show(_powerNote, p == null);
            foreach (var t in _powerTiles.Values) t.Show(p != null);
            if (p != null)
            {
                _pwrInFlight = v.Flight?.State != null && !v.Flight.State.IsLanded;
                var env = _hub.Live?.Actor?.Environment;
                _pwrBreathable = env == null || env.BreathableAtmosphere;
                PowerTile("pp", p.Powerplants); PowerTile("eng", p.Engines); PowerTile("wpn", p.Weapons);
                PowerTile("cool", p.Coolers); PowerTile("ls", p.LifeSupport); PowerTile("grav", p.GravityGenerators);
                PowerTile("sens", p.Sensors); PowerTile("shg", p.ShieldGenerators); PowerTile("she", p.ShieldEmitters);
            }

            RefreshWeapons(weapons);

            // Testigos detallados
            var a = v?.Annunciators;
            foreach (var (key, _) in AnnunDefs)
            {
                var s = a == null ? (AnnunciatorState?)null : key switch
                {
                    "PWR" => a.Power, "WPN" => a.Weapons, "THR" => a.Thrusters, "SHLD" => a.Shields, "COOL" => a.Coolers,
                    "QDRV" => a.QuantumDrive, "RADR" => a.Radar, "PROX" => a.Proximity, "HIT" => a.Hit, _ => a.Missile,
                };
                var (_, tile, label) = _annunRows[key];
                SetAnnunTile(tile, s, key);
                Ui.Set(label, s.HasValue && AlertThresholds.IsStatusOnly(key, s.Value) ? "Activas" : s switch
                {
                    AnnunciatorState.Nominal => "Nominal",
                    AnnunciatorState.Off => "Apagado",
                    AnnunciatorState.MinorOn => "Aviso",
                    AnnunciatorState.MinorFlashing => "Aviso (parpadeo)",
                    AnnunciatorState.MajorOn => "GRAVE",
                    AnnunciatorState.MajorFlashing => "GRAVE (parpadeo)",
                    _ => "—",
                });
            }

            // Force feedback (sale del snapshot aunque no haya bloque de nave)
            if (ff != null)
            {
                _ffShaker.Set(ff.StickShaker, Pct(ff.StickShaker), ff.StickShaker > 0.5f ? Severity.Crit : ff.StickShaker > 0.05f ? Severity.Warn : Severity.Ok);
                _ffGunfire.Set(ff.Gunfire, Pct(ff.Gunfire), Severity.On);
            }
            else { _ffShaker.Clear(); _ffGunfire.Clear(); }
            Ui.Set(_ffAxes, ff?.Angular != null || ff?.Linear != null
                ? $"Resistencia del stick · giro {Axes(ff.Angular)} · lineal {Axes(ff.Linear)}" : "");
            Ui.Show(_ffAxes, !string.IsNullOrEmpty(_ffAxes.text));
        }

        private static string Axes(FeedbackAxes a) =>
            a == null ? "—" : $"{Pct(a.X.Resistance)}/{Pct(a.Y.Resistance)}/{Pct(a.Z.Resistance)}";

        /// <summary>Ajustes de HUD y vuelo poco habituales que la API sí informa.</summary>
        private void RefreshShipExtras(FlightTelemetry f, TurretTelemetry turret)
        {
            var st = f?.Settings;
            Ui.Show(_shExtras, st != null || turret != null);
            var tr = f?.State?.Transformation;
            Ui.Show(_xTransform.Element, tr.HasValue && tr != DeploymentState.Unknown);
            if (tr.HasValue)
                _xTransform.Set(tr == DeploymentState.Deployed ? Severity.On : tr == DeploymentState.Retracted ? Severity.Off : Severity.Warn,
                    tr switch
                    {
                        DeploymentState.Deployed => "TRANSFORMADA",
                        DeploymentState.Deploying => "TRANSFORMANDO",
                        DeploymentState.Retracting => "VOLVIENDO",
                        _ => "TRANSFORMACIÓN",
                    });
            foreach (var c in new[] { _xHudScm, _xHudNav, _xLabels, _xCourse, _xBrakeBoost, _xBoostNoGsafe, _xLightAmp })
                Ui.Show(c.Element, st != null);
            if (st != null)
            {
                _xHudScm.SetOn(st.AdvancedHudScm);
                _xHudNav.SetOn(st.AdvancedHudNav);
                _xLabels.SetOn(st.AdvancedHudLabels);
                _xCourse.SetOn(st.CoursePrediction);
                _xBrakeBoost.SetOn(st.SpacebrakeEnablesBoost);
                _xBoostNoGsafe.Set(st.GSafeDisabledByBoost ? Severity.Warn : Severity.Off);
                _xLightAmp.SetOn(st.LightAmplification);
            }
            Ui.Show(_xTurretAmp.Element, turret != null);
            if (turret != null) _xTurretAmp.SetOn(turret.LightAmplification);
        }

        private bool _pwrInFlight, _pwrBreathable = true;

        /// <summary>Encendido = verde. Apagado en vuelo = ámbar o rojo según el sistema (ver AlertThresholds.PowerOff); si no, gris.</summary>
        private void PowerTile(string key, bool on)
        {
            if (on) { _powerTiles[key].Set(Severity.Ok); return; }
            var level = _hub.Thresholds.PowerOff(key, false, _pwrInFlight, _pwrBreathable);
            _powerTiles[key].Set(level == AlertLevel.Critical ? Severity.Crit : level == AlertLevel.Warning ? Severity.Warn : Severity.Off);
        }

        private void RefreshWeapons(WeaponsTelemetry w)
        {
            Ui.Show(_wNote, w == null);
            Ui.Show(_wChips, w != null);
            Ui.Show(_wSettings, w?.Settings != null);
            if (w == null) { _wList.Clear(); _wKey = null; return; }

            _wPreset.Set(Severity.On, "PRESET " + w.PresetIndex + (string.IsNullOrEmpty(w.PresetName) ? "" : " · " + w.PresetName.ToUpperInvariant()));
            bool locked = w.Settings?.GimbalsLocked == true;
            _wGimbals.Set(locked ? Severity.Warn : Severity.On, locked ? "GIMBALS BLOQ." : "GIMBALS LIBRES");
            uint decoys = 0, noise = 0;
            foreach (var c in w.Countermeasures)
            {
                if (c.Kind == CountermeasureKind.Decoy) decoys += c.Amount;
                else if (c.Kind == CountermeasureKind.Noise) noise += c.Amount;
            }
            _wDecoys.Set(decoys == 0 ? Severity.Warn : Severity.On, $"SEÑUELOS {decoys}");
            _wNoise.Set(noise == 0 ? Severity.Warn : Severity.On, $"RUIDO {noise}");

            var s = w.Settings;
            if (s != null)
            {
                _wSettingChips["conv"].SetOn(s.FallbackConvergenceDistance);
                _wSettingChips["prec"].SetOn(s.PrecisionLines);
                _wSettingChips["stag"].SetOn(s.StaggeredFire);
                _wSettingChips["lag"].SetOn(s.UseLagPips);
                _wSettingChips["single"].SetOn(s.UseSinglePips);
                _wSettingChips["fade"].SetOn(s.UseFadingPips);
                _wSettingChips["mag"].SetOn(s.MagnifiedUi);
            }

            var groups = w.Weapons
                .GroupBy(x => DisplayNames.Item(VehicleRef.StripNumericSuffix(x.Name)))
                .Select(g => (name: g.Key, count: g.Count(), ready: g.Count(x => x.IsPowered && x.ReadyToFire),
                              powered: g.Count(x => x.IsPowered), outOfPreset: g.Count(x => !x.ContainedInPreset)))
                .ToList();
            string key = string.Join("|", groups.Select(g => $"{g.name}:{g.count}:{g.ready}:{g.powered}:{g.outOfPreset}"));
            if (key == _wKey) return;
            _wKey = key;

            _wList.Clear();
            if (groups.Count == 0) { Ui.Label(_wList, "empty-note", "Sin armas montadas en este asiento."); return; }
            foreach (var g in groups)
            {
                var row = Ui.Box(_wList, "list-row");
                var icon = new IconElement(IconKind.Weapon, 14);
                icon.Color = StateColors.For(g.powered == 0 ? Severity.Off : g.ready == g.count ? Severity.Ok : Severity.Warn);
                row.Add(icon);
                Ui.Label(row, "list-main", (g.count > 1 ? $"{g.count}× " : "") + g.name);
                Ui.Label(row, "list-sub", $"{g.ready}/{g.count} listas" + (g.outOfPreset > 0 ? $" · {g.outOfPreset} fuera del preset" : ""));
            }
        }

        private static string KindText(VehicleKind k) => k switch
        {
            VehicleKind.Spaceship => "Nave espacial",
            VehicleKind.Ground => "Vehículo de tierra",
            VehicleKind.Gravlev => "Gravlev",
            VehicleKind.Boat => "Barco",
            _ => "Vehículo",
        };

        private static string RoleText(CrewRole r) => r switch
        {
            CrewRole.Pilot => "PILOTO",
            CrewRole.Gunner => "ARTILLERO",
            CrewRole.Crew => "TRIPULANTE",
            _ => "—",
        };
    }
}
