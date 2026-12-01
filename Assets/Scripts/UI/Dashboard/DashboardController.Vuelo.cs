using System.Collections.Generic;
using SCTelemetry.Core;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.State;
using SCTelemetry.UI.Ships;
using UnityEngine;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>Pestaña VUELO: lo que se mira mientras se pilota.</summary>
    public sealed partial class DashboardController
    {
        private static readonly (string key, string label)[] AnnunDefs =
        {
            ("PWR", "Energía"), ("WPN", "Armas"), ("THR", "Propulsores"), ("SHLD", "Escudos"), ("COOL", "Refrigeración"),
            ("QDRV", "Motor cuántico"), ("RADR", "Radar"), ("PROX", "Proximidad"), ("HIT", "Impacto recibido"), ("MISL", "Misil"),
        };

        // Instrumentos
        private Label _flNote, _flShip, _flAtmo;
        private Chip _flCoupled;
        private VisualElement _flLive;
        private CompassTape _compass;
        private IconStat _flSpeed, _flAlt, _flRadar, _flVs, _flG;

        // Estado
        private Tile _tGear, _tVtol, _tLanded, _tLights, _tDoors, _tMaster;
        private readonly Dictionary<string, AnnunciatorTile> _flAnnun = new Dictionary<string, AnnunciatorTile>();

        // Combustible y energía
        private IconMeter _mH2, _mQt, _mBoost, _mShields, _mHull;
        private Label _h2Detail;

        private ShipView _flView; // la nave, en el hueco bajo los testigos

        // Control de vuelo
        private readonly Dictionary<string, Tile> _ifcsTiles = new Dictionary<string, Tile>();
        private Label _ifcsNote;

        private void BuildFlight()
        {
            // ── Instrumentos ──
            var card = _root.Q("fl-primary");
            _flNote = Ui.Label(card, "empty-note", "Sin datos de vuelo: siéntate a los mandos de una nave espacial (los vehículos de tierra no envían telemetría de vuelo en 4.10).");
            _flLive = Ui.Box(card, "fl-live");
            var flHead = Ui.Box(_flLive, "fl-head");
            _flShip = Ui.Label(flHead, "card-headline one-line", "—");
            _flCoupled = new Chip(flHead, "ACOPLADO"); // bien visible: cambia cómo se interpreta el rumbo
            _compass = new CompassTape();
            _flLive.Add(_compass);
            var big = Ui.Box(_flLive, "fl-big");
            _flSpeed = new IconStat(big, IconKind.Speed, "VELOCIDAD", "m/s", "istat-big");
            var grid = Ui.Box(_flLive, "stats istat-grid istat-grid-4"); // los cuatro en una fila: en la tablet la segunda fila no cabía
            _flAlt = new IconStat(grid, IconKind.Altitude, "ALTITUD", "m");
            _flRadar = new IconStat(grid, IconKind.Landed, "SOBRE EL SUELO", "m");
            _flVs = new IconStat(grid, IconKind.Gravity, "VEL. VERTICAL", "m/s");
            _flG = new IconStat(grid, IconKind.Person, "FUERZA G", "g");
            _flAtmo = Ui.Label(_flLive, "list-sub");

            // ── Estado de la nave ──
            var status = _root.Q("fl-status");
            var tiles = Ui.Box(status, "tiles");
            _tGear = new Tile(tiles, IconKind.Gear, "TREN");
            _tVtol = new Tile(tiles, IconKind.Vtol, "VTOL");
            _tLanded = new Tile(tiles, IconKind.Landed, "EN VUELO");
            _tLights = new Tile(tiles, IconKind.Lights, "LUCES");
            _tDoors = new Tile(tiles, IconKind.Doors, "PUERTAS");
            _tMaster = new Tile(tiles, IconKind.Link, "NAV");
            Ui.Label(status, "section-label", "TESTIGOS");
            var annun = Ui.Box(status, "annun-grid");
            foreach (var (key, label) in AnnunDefs) _flAnnun[key] = new AnnunciatorTile(annun, key, label);
            _flView = new ShipView(status);

            // ── Combustible y energía ──
            var fuel = _root.Q("fl-fuel");
            _mH2 = new IconMeter(fuel, IconKind.Fuel, "HIDRÓGENO");
            _h2Detail = Ui.Label(fuel, "meter-detail");
            _mQt = new IconMeter(fuel, IconKind.Quantum, "COMBUSTIBLE CUÁNTICO");
            _mBoost = new IconMeter(fuel, IconKind.Boost, "BOOST");
            _mShields = new IconMeter(fuel, IconKind.Shield, "ESCUDOS");
            _mHull = new IconMeter(fuel, IconKind.Hull, "CASCO");

            // ── Control de vuelo ──
            var ifcs = _root.Q("fl-ifcs");
            _ifcsNote = Ui.Label(ifcs, "empty-note", "Sin datos del control de vuelo.");
            var itiles = Ui.Box(ifcs, "tiles tiles-small");
            foreach (var (key, icon, label) in new[]
                     {
                         ("coupled", IconKind.Link, "ACOPLADO"), ("esp", IconKind.Weapon, "ESP"), ("gsafe", IconKind.Person, "G-SAFE"),
                         ("limiter", IconKind.Speed, "LIMITADOR"), ("cruise", IconKind.Boost, "CRUCERO"), ("prox", IconKind.Sensor, "ASIST. PROX."),
                         ("landing", IconKind.Landed, "ASIST. ATERR."), ("stab", IconKind.Shield, "ESTABILIDAD"), ("wind", IconKind.Atmosphere, "COMP. VIENTO"),
                         ("gcomp", IconKind.Gravity, "COMP. GRAV."), ("core", IconKind.Power, "NÚCLEO IFCS"), ("cmd", IconKind.Ship, "MANDO"),
                     })
                _ifcsTiles[key] = new Tile(itiles, icon, label, 18);
        }

        private void RefreshFlight(VehicleTelemetry v)
        {
            var i = v?.Flight?.Instruments;
            Ui.Show(_flLive, i != null);
            Ui.Show(_flNote, i == null);
            RefreshShipStatus(v);
            RefreshFuel(v);
            RefreshIfcs(v?.Flight?.Settings);
            _flView.Set(i != null ? GameState.ParseVehicle(v.Name, v.ClassName).ClassName : null, _hub.Settings.shipsAsImage);
            if (i == null) { _compass.SetHeading(null); return; }

            var vr = GameState.ParseVehicle(v.Name, v.ClassName);
            Ui.Set(_flShip, GameState.Pretty(vr));

            _compass.SetHeading(i.Heading);
            var coupled = v.Flight?.Settings?.Coupled;
            // Desacoplado llega como enabled=false (visto en 4.10): no es "no disponible"
            Ui.Show(_flCoupled.Element, coupled.HasValue);
            if (coupled.HasValue)
            {
                bool on = coupled.Value.Enabled && coupled.Value.Active;
                _flCoupled.Set(on ? Severity.On : Severity.Warn, on ? "ACOPLADO" : "DESACOPLADO");
            }
            float spd = SpeedValue(i.Speed);
            _flSpeed.Set(Num(spd, spd < 100 ? "0.0" : "N0"), Severity.On, SpeedUnit);
            bool ft = _hub.Settings.altitudeInFeet;
            string altUnit = ft ? "ft" : "m";
            float? alt = i.Altitude.HasValue ? (ft ? UserSettings.MetersToFeet(i.Altitude.Value) : i.Altitude.Value) : (float?)null;
            float? radar = i.RadarAltitude.HasValue ? (ft ? UserSettings.MetersToFeet(i.RadarAltitude.Value) : i.RadarAltitude.Value) : (float?)null;
            _flAlt.Set(alt.HasValue ? Num(alt.Value) : "—", alt.HasValue ? Severity.On : Severity.None, altUnit);
            // Mismo color que el aviso de altura baja (ámbar/rojo según los ajustes)
            var radarSev = AlertSeverity("lowalt");
            _flRadar.Set(radar.HasValue ? Num(radar.Value, radar < 100 ? "0.0" : "N0") : "—",
                !radar.HasValue ? Severity.None : radarSev != Severity.Ok ? radarSev : Severity.On, altUnit);
            _flVs.Set(Num(i.VerticalSpeed, "+0.0;-0.0;0.0"), Severity.On);
            var gSev = _hub.Thresholds.GForce(i.GMeter).ToSeverity();
            _flG.Set(i.GMeter.HasValue ? Num(i.GMeter.Value.Current, "0.0") : "—", i.GMeter.HasValue ? gSev : Severity.None,
                i.GMeter.HasValue ? $"g / {Num(i.GMeter.Value.Max, "0.0")}" : "g");

            Ui.Set(_flAtmo, i.AtmosphericDensity > 0.001f
                ? $"En atmósfera · densidad {Num(i.AtmosphericDensity, "0.00")}"
                : "En el espacio");
        }

        private void RefreshShipStatus(VehicleTelemetry v)
        {
            var fs = v?.Flight?.State;
            DeployTile(_tGear, fs?.Gear, "TREN BAJADO", "TREN SUBIDO", "TREN BAJANDO", "TREN SUBIENDO");
            DeployTile(_tVtol, fs?.Vtol, "VTOL ACTIVO", "VTOL", "VTOL...", "VTOL...");

            // Con los motores apagados el juego no actualiza el VTOL (se queda con el último valor, p. ej. activo en el hangar)
            if (fs?.Vtol != null && v.Power != null && !v.Power.Engines) _tVtol.Set(Severity.Off, "VTOL");
            _tLanded.Show(fs != null);
            if (fs != null) _tLanded.Set(fs.IsLanded ? Severity.Ok : Severity.On, fs.IsLanded ? "ATERRIZADA" : "EN VUELO");
            _tLights.Show(v != null);
            if (v != null) _tLights.Set(v.LightsEnabled ? Severity.On : Severity.Off, v.LightsEnabled ? "LUCES ON" : "LUCES");
            // 4.10.3 no envía las puertas: solo se muestran si llega el dato.
            _tDoors.Show(v?.Doors != null);
            if (v?.Doors != null)
                _tDoors.Set(v.Doors.Open == DoorOpenState.Opened ? Severity.Warn : Severity.Ok,
                    v.Doors.Open == DoorOpenState.Opened ? "ABIERTAS" : v.Doors.Lock == DoorLockState.Locked ? "BLOQUEADAS" : "CERRADAS");
            _tMaster.Show(v?.MasterMode != null);
            if (v?.MasterMode != null)
                _tMaster.Set(v.MasterMode.Mode == VehicleMasterMode.Scm ? Severity.Warn : Severity.On,
                    v.MasterMode.Mode switch { VehicleMasterMode.Navigation => "NAV", VehicleMasterMode.Scm => "SCM", VehicleMasterMode.Stealth => "SIGILO", _ => "MODO" });

            var a = v?.Annunciators;
            SetAnnun(_flAnnun, "PWR", a?.Power); SetAnnun(_flAnnun, "WPN", a?.Weapons); SetAnnun(_flAnnun, "THR", a?.Thrusters);
            SetAnnun(_flAnnun, "SHLD", a?.Shields); SetAnnun(_flAnnun, "COOL", a?.Coolers); SetAnnun(_flAnnun, "QDRV", a?.QuantumDrive);
            SetAnnun(_flAnnun, "RADR", a?.Radar); SetAnnun(_flAnnun, "PROX", a?.Proximity); SetAnnun(_flAnnun, "HIT", a?.Hit); SetAnnun(_flAnnun, "MISL", a?.Missile);
        }

        private void SetAnnun(Dictionary<string, AnnunciatorTile> tiles, string key, AnnunciatorState? s)
        {
            if (tiles.TryGetValue(key, out var tile)) SetAnnunTile(tile, s, key);
        }

        private void SetAnnunTile(AnnunciatorTile tile, AnnunciatorState? s, string key)
        {
            bool flashing = s == AnnunciatorState.MinorFlashing || s == AnnunciatorState.MajorFlashing;
            bool status = s.HasValue && AlertThresholds.IsStatusOnly(key, s.Value);
            tile.Set(status ? Severity.On : s switch
            {
                AnnunciatorState.Nominal => Severity.Ok,
                AnnunciatorState.MinorOn or AnnunciatorState.MinorFlashing => Severity.Warn,
                AnnunciatorState.MajorOn or AnnunciatorState.MajorFlashing => Severity.Crit,
                _ => Severity.Off,
            });
            if (flashing) _blinking.Add(tile.Root);
            else if (_blinking.Remove(tile.Root)) tile.SetDim(false);
        }

        private static void DeployTile(Tile t, DeploymentState? s, string deployed, string retracted, string deploying, string retracting)
        {
            t.Show(s != null);
            switch (s)
            {
                case DeploymentState.Deployed: t.Set(Severity.On, deployed); break;
                case DeploymentState.Retracted: t.Set(Severity.Off, retracted); break;
                case DeploymentState.Deploying: t.Set(Severity.Warn, deploying); break;
                case DeploymentState.Retracting: t.Set(Severity.Warn, retracting); break;
                case null: break;
                default: t.Set(Severity.Off, retracted); break;
            }
        }

        private void RefreshFuel(VehicleTelemetry v)
        {
            var i = v?.Flight?.Instruments;
            var th = _hub.Thresholds;
            if (i == null || v.FuelUnknown)
            {
                _mH2.Clear(); _mQt.Clear(); _mBoost.Clear();
                Ui.Set(_h2Detail, i != null ? "Sin energía: sin lectura de combustible" : "");
                _h2Detail.RemoveFromClassList("val-warn");
                _h2Detail.RemoveFromClassList("val-crit");
            }
            else
            {
                _mH2.Set(i.HydrogenFuel, Pct(i.HydrogenFuel), Low(i.HydrogenFuel, th.HydrogenWarn, th.HydrogenCrit));
                var t = _hub.Trends;
                if (t.HydrogenPerMinute.HasValue && t.HydrogenTimeLeft.HasValue)
                {
                    var sev = th.FuelTimeLeft(t.HydrogenTimeLeft).ToSeverity();
                    Ui.Set(_h2Detail, $"Consumo {Num((float)(t.HydrogenPerMinute.Value * 100), "0.0")} %/min · autonomía {Duration(t.HydrogenTimeLeft.Value)}");
                    _h2Detail.EnableInClassList("val-warn", sev == Severity.Warn);
                    _h2Detail.EnableInClassList("val-crit", sev == Severity.Crit);
                }
                else
                {
                    Ui.Set(_h2Detail, i.Speed < 1 ? "Sin consumo (parada)" : "Calculando consumo…");
                    _h2Detail.RemoveFromClassList("val-warn");
                    _h2Detail.RemoveFromClassList("val-crit");
                }

                if (i.QuantumFuel.HasValue) _mQt.Set(i.QuantumFuel.Value, Pct(i.QuantumFuel.Value), Low(i.QuantumFuel.Value, th.QuantumWarn, th.QuantumCrit));
                else _mQt.Set(0, "—", Severity.Off);

                var b = i.Boost;
                if (b != null)
                    _mBoost.Set(b.Reserves, (b.Engaged ? $"ACTIVO {Pct(b.Output)} · " : "") + Pct(b.Reserves),
                        b.Critical ? Severity.Crit : Low(b.Reserves, th.BoostWarn, th.BoostCrit));
                else _mBoost.Clear();
            }

            // 5.0: escudos y casco (con 4.10.3 no llegan y se ocultan)
            Ui.Show(_mShields.Root, v?.Shields != null);
            if (v?.Shields != null)
            {
                float lvl = AlertThresholds.Ratio(v.Shields.Level);
                _mShields.Set(lvl, Pct(lvl), Low(lvl, th.ShieldsWarn, th.ShieldsCrit));
            }
            Ui.Show(_mHull.Root, v?.Health != null);
            if (v?.Health != null)
            {
                float hull = AlertThresholds.Ratio(v.Health.Value);
                _mHull.Set(hull, Pct(hull), Low(hull, th.HullWarn, th.HullCrit));
            }
        }

        private void RefreshIfcs(FlightSettings s)
        {
            Ui.Show(_ifcsNote, s == null);
            foreach (var t in _ifcsTiles.Values) t.Show(s != null);
            if (s == null) return;
            IfcsTile("coupled", s.Coupled); IfcsTile("esp", s.Esp); IfcsTile("gsafe", s.GSafe);
            IfcsTile("limiter", s.SpeedLimiter); IfcsTile("cruise", s.CruiseMode); IfcsTile("prox", s.ProximityAssist);
            IfcsTile("landing", s.ProximityAssistLanding); IfcsTile("stab", s.Stability); IfcsTile("wind", s.WindCompensation);
            IfcsTile("gcomp", s.GravityCompensation); IfcsTile("core", s.Core); IfcsTile("cmd", s.CommandBehaviour);
            _ifcsTiles["coupled"].SetDim(false); // desacoplado llega como enabled=false: es un estado, no "no disponible"
        }

        private void IfcsTile(string key, Availability a)
        {
            var t = _ifcsTiles[key];
            t.Set(!a.Enabled ? Severity.Off : a.Active ? Severity.On : Severity.Off);
            t.SetDim(!a.Enabled);
        }
    }
}
