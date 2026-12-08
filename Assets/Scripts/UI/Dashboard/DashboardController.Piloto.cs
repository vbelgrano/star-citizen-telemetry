using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.State;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>Pestaña PILOTO: el personaje.</summary>
    public sealed partial class DashboardController
    {
        private Label _piNote;
        private VisualElement _piVitals;
        private IconMeter _pHealth, _pO2, _pHunger, _pThirst;
        private IconStat _pBodyTemp, _pPulse, _pIntox, _pGravity, _pPressure;
        private IconStat _pExtTemp, _pRadiation;
        private Tile _tBreath;
        private Tile _tLocomotion, _tRole, _tCrime;
        private Label _pSeat, _pName;
        private VisualElement _pInjuries;
        private int _pInjuriesKey = -1;

        private void BuildPilot()
        {
            var vit = _root.Q("pi-vitals");
            _piNote = Ui.Label(vit, "empty-note", "Sin telemetría en directo del personaje.");
            _piVitals = Ui.Box(vit, "meters-grid meters-2");
            _pHealth = new IconMeter(_piVitals, IconKind.Heart, "SALUD");
            _pO2 = new IconMeter(_piVitals, IconKind.Oxygen, "OXÍGENO");
            _pHunger = new IconMeter(_piVitals, IconKind.Food, "SACIEDAD");
            _pThirst = new IconMeter(_piVitals, IconKind.Water, "HIDRATACIÓN");

            var st = _root.Q("pi-status");
            _pName = Ui.Label(st, "card-headline one-line");
            var tiles = Ui.Box(st, "tiles");
            _tLocomotion = new Tile(tiles, IconKind.Person, "—");
            _tRole = new Tile(tiles, IconKind.Ship, "—");
            _tCrime = new Tile(tiles, IconKind.Crime, "CRIMESTAT");
            _pSeat = Ui.Label(st, "list-sub");

            var body = _root.Q("pi-body");
            var bg = Ui.Box(body, "stats istat-grid");
            _pBodyTemp = new IconStat(bg, IconKind.Temperature, "TEMP. CORPORAL", "°C");
            _pPulse = new IconStat(bg, IconKind.Heart, "PULSO", "ppm");
            _pIntox = new IconStat(bg, IconKind.Warning, "INTOXICACIÓN", "");
            _pGravity = new IconStat(bg, IconKind.Gravity, "GRAVEDAD", "g");
            _pPressure = new IconStat(bg, IconKind.Atmosphere, "PRESIÓN", "");

            var env = _root.Q("pi-env");
            var eg = Ui.Box(env, "stats istat-grid");
            _pExtTemp = new IconStat(eg, IconKind.Temperature, "TEMP. EXTERIOR", "°C");
            _pRadiation = new IconStat(eg, IconKind.Radiation, "RADIACIÓN", "");
            var et = Ui.Box(env, "tiles");
            _tBreath = new Tile(et, IconKind.Atmosphere, "ATMÓSFERA");

            _pInjuries = Ui.Box(_root.Q("pi-injuries"), "list");
        }

        private void RefreshPilot(ActorTelemetry a)
        {
            var th = _hub.Thresholds;
            Ui.Show(_piNote, a == null);
            Ui.Show(_piVitals, a != null);

            var v = a?.Vitals;
            if (v != null)
            {
                _pHealth.Set(v.Health.Ratio, $"{Num(v.Health.Current)}/{Num(v.Health.Max)}", Low(v.Health.Ratio, th.HealthWarn, th.HealthCrit));
                _pO2.Set(v.Oxygen.Ratio, Pct(v.Oxygen.Ratio), Low(v.Oxygen.Ratio, th.OxygenWarn, th.OxygenCrit));
                _pHunger.Set(v.Hunger.Ratio, $"{Num(v.Hunger.Current)}/{Num(v.Hunger.Max)}", Low(v.Hunger.Ratio, th.HungerWarn, th.HungerCrit));
                _pThirst.Set(v.Thirst.Ratio, $"{Num(v.Thirst.Current)}/{Num(v.Thirst.Max)}", Low(v.Thirst.Ratio, th.ThirstWarn, th.ThirstCrit));
                _pBodyTemp.Set(Num(v.BodyTemperature.Current, "0.0"), th.BodyTemperature(v.BodyTemperature.Current).ToSeverity());
                _pPulse.Set(Num(v.HeartRate), AlertThresholds.High(v.HeartRate, th.HeartRateWarn, th.HeartRateCrit).ToSeverity());
                _pIntox.Set(v.IntoxicationLevel.ToString(),
                    AlertThresholds.High(v.IntoxicationLevel, th.IntoxicationWarn - 0.5f, th.IntoxicationCrit - 0.5f).ToSeverity());
                _pGravity.Set(Num(v.Gravity, "0.00"), Severity.On);
                _pPressure.Set(Num(v.Pressure, "0.00"), Severity.On);
            }
            else
            {
                _pBodyTemp.Clear(); _pPulse.Clear(); _pIntox.Clear(); _pGravity.Clear(); _pPressure.Clear();
            }

            var env = a?.Environment;
            if (env != null)
            {
                _pExtTemp.Set(Num(env.ExternalTemperature, "0.0"), Severity.On);
                _pRadiation.Set(Num(env.AmbientRadiationRate, "0.##"), env.AmbientRadiationRate > 0 ? Severity.Warn : Severity.Ok);
                _tBreath.Set(env.BreathableAtmosphere ? Severity.Ok : Severity.Warn, env.BreathableAtmosphere ? "RESPIRABLE" : "NO RESPIRABLE");
            }
            else
            {
                _pExtTemp.Clear(); _pRadiation.Clear();
                _tBreath.Set(Severity.Off, "ATMÓSFERA");
            }

            var s = a?.State;
            _tLocomotion.Set(s == null ? Severity.Off : Severity.On, s == null ? "—" : s.Locomotion switch
            {
                LocomotionState.OnFoot => "A PIE",
                LocomotionState.Eva => "EVA",
                LocomotionState.Seated => "SENTADO",
                _ => "—",
            });
            _tRole.Show(s != null && s.CrewRole != CrewRole.Unknown);
            if (s != null) _tRole.Set(Severity.On, RoleText(s.CrewRole));
        }

        private void RefreshPilotState(GameState s)
        {
            Ui.Set(_pName, string.IsNullOrEmpty(s.Nickname) ? "Piloto" : s.Nickname);
            Ui.Set(_pSeat, s.SeatName != null && s.SeatRole != null
                ? $"Asiento: {DisplayNames.SeatRole(s.SeatRole)} de {GameState.Pretty(s.CurrentVehicle)}"
                : s.SeatName != null ? $"Asiento: {s.SeatName}" : "");
            Ui.Show(_pSeat, s.SeatName != null);
            _tCrime.Show(s.CrimeStat.HasValue);
            if (s.CrimeStat.HasValue)
                _tCrime.Set(s.CrimeStat == 0 ? Severity.Ok : s.CrimeStat < 3 ? Severity.Warn : Severity.Crit, $"CRIMESTAT {s.CrimeStat}");
            RefreshInjuries(s);
        }

        private void RefreshInjuries(GameState s)
        {
            int key = s.Injuries.Count == 0 ? 0 : s.Injuries.Count * 31 + s.Injuries[s.Injuries.Count - 1].TimeUtc.GetHashCode();
            if (key == _pInjuriesKey) return;
            _pInjuriesKey = key;
            _pInjuries.Clear();
            if (s.Injuries.Count == 0)
            {
                var row = Ui.Box(_pInjuries, "list-row");
                var ok = new IconElement(IconKind.Heart, 16) { Color = StateColors.Ok };
                row.Add(ok);
                Ui.Label(row, "list-main", "Sin lesiones");
                return;
            }
            foreach (var i in s.Injuries)
            {
                var sev = i.IsParalysis || i.Severity == "grave" ? Severity.Crit : i.Severity == "moderada" ? Severity.Warn : Severity.Warn;
                var row = Ui.Box(_pInjuries, "list-row");
                var icon = new IconElement(IconKind.Warning, 16) { Color = StateColors.For(sev) };
                row.Add(icon);
                var col = Ui.Box(row, "list-main");
                Ui.Label(col, null, i.IsParalysis ? "Parálisis parcial (brazos)" : $"{i.BodyPart} · {i.Severity}");
                Ui.Label(col, "list-sub", i.IsParalysis ? "Trátala con un opioide (p. ej. Roxaphen)"
                    : $"Tratamiento de nivel {i.Tier} · {i.TimeUtc.ToLocalTime():HH:mm}");
            }
            Ui.Label(_pInjuries, "list-sub", "Se borran cuando la cama médica las opera o al reaparecer.");
        }
    }
}
