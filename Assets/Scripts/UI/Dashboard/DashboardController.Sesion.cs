using System;
using System.Collections.Generic;
using System.Linq;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.State;
using UnityEngine;
using SCTelemetry.Telemetry.Localization;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>Pestaña SESIÓN: gráficas, estadísticas, economía, combate y registro de actividad.</summary>
    public sealed partial class DashboardController
    {
        private LineChart _cSpeed, _cAlt, _cH2, _cG;
        private float _nextCharts;
        private readonly List<(DateTime t, float v)> _chartBuf = new List<(DateTime, float)>();

        private IconStat _sDuration, _sDistance, _sMaxSpeed, _sMaxG, _sJumps, _sSinceSpawn, _sInLocation;
        private Label _sVehicles;
        private IconStat _eSpent, _eEarned, _eAwards, _eRate, _eCargo;
        private VisualElement _eTx;
        private IconStat _kDeaths, _kKills, _kDestroyed;
        private VisualElement _kList;

        // Actividad
        private ListView _activity;
        private readonly List<TimelineEntry> _activityItems = new List<TimelineEntry>();
        private readonly HashSet<TimelineCategory> _hidden = new HashSet<TimelineCategory>();

        private void BuildSession()
        {
            var charts = _root.Q("se-charts");
            var grid = Ui.Box(charts, "chart-grid");
            _cSpeed = new LineChart("VELOCIDAD", "m/s", "N0");
            _cAlt = new LineChart("ALTITUD", "m", "N0");
            _cH2 = new LineChart("HIDRÓGENO", "", "0%") { FixedMin = 0, FixedMax = 1 };
            _cG = new LineChart("FUERZA G", "g", "0.0") { FixedMin = 0 };
            _cH2.LineColor = StateColors.Ok;
            _cG.LineColor = StateColors.Warn;
            foreach (var c in new[] { _cSpeed, _cAlt, _cH2, _cG }) grid.Add(c);

            // En scroll: con siete datos y las naves usadas no siempre cabe (tablet)
            var st = Ui.Scroll(_root.Q("se-stats"));
            var sg = Ui.Box(st, "stats istat-grid istat-grid-2");
            MakeResponsiveGrid(sg);
            _sDuration = new IconStat(sg, IconKind.Clock, "DURACIÓN");
            _sDistance = new IconStat(sg, IconKind.Map, "DISTANCIA", "km");
            _sMaxSpeed = new IconStat(sg, IconKind.Speed, "VELOC. MÁXIMA", "m/s");
            _sMaxG = new IconStat(sg, IconKind.Person, "G MÁXIMA", "g");
            _sJumps = new IconStat(sg, IconKind.Quantum, "SALTOS");
            _sSinceSpawn = new IconStat(sg, IconKind.Person, "DESDE QUE APARECISTE");
            _sInLocation = new IconStat(sg, IconKind.Location, "EN ESTE LUGAR");
            _sVehicles = Ui.Label(st, "list-sub");

            // Economía y combate: datos y lista en un único scroll (con la rueda se mueve todo, como en Sesión)
            var ec = Ui.Scroll(_root.Q("se-economy"));
            var eg = Ui.Box(ec, "stats istat-grid istat-grid-2");
            MakeResponsiveGrid(eg);
            _eSpent = new IconStat(eg, IconKind.Money, "GASTADO", "aUEC");
            _eEarned = new IconStat(eg, IconKind.Money, "INGRESADO (comercio)", "aUEC");
            _eAwards = new IconStat(eg, IconKind.Money, "PREMIOS DE MISIÓN", "aUEC");
            _eRate = new IconStat(eg, IconKind.Chart, "BALANCE POR HORA", "aUEC/h");
            _eCargo = new IconStat(eg, IconKind.Ship, "MERCANCÍA (COMPRA − VENTA)", "SCU");
            _eTx = Ui.Box(ec, null);

            var cb = Ui.Scroll(_root.Q("se-combat"));
            var cg = Ui.Box(cb, "stats istat-grid istat-grid-2");
            MakeResponsiveGrid(cg);
            _kDeaths = new IconStat(cg, IconKind.Skull, "MUERTES");
            _kKills = new IconStat(cg, IconKind.Weapon, "BAJAS");
            _kDestroyed = new IconStat(cg, IconKind.Hull, "NAVES PERDIDAS");
            _kList = Ui.Box(cb, null);

            BuildActivity();
        }

        private void RefreshCharts()
        {
            if (Time.unscaledTime < _nextCharts) return;
            _nextCharts = Time.unscaledTime + 0.5f;
            var t = _hub.Trends;
            var to = t.LastSampleUtc == default ? DateTime.UtcNow : t.LastSampleUtc;
            var from = to - LiveTrends.Window;

            t.Speed.CopySince(from, _chartBuf); _cSpeed.SetData(_chartBuf, from, to);
            t.Altitude.CopySince(from, _chartBuf); _cAlt.SetData(_chartBuf, from, to);
            t.Hydrogen.CopySince(from, _chartBuf); _cH2.SetData(_chartBuf, from, to, v => Pct(v));
            t.GForce.CopySince(from, _chartBuf); _cG.SetData(_chartBuf, from, to);
        }

        private void RefreshSessionLive()
        {
            var t = _hub.Trends;
            _sDistance.Set(Num((float)(t.DistanceMeters / 1000.0), t.DistanceMeters < 100000 ? "0.0" : "N0"), Severity.On);
            _sMaxSpeed.Set(Num(SpeedValue(t.MaxSpeed)), Severity.On, SpeedUnit);
            _sMaxG.Set(Num(t.MaxG, "0.0"), Severity.On);
            var s = _hub.State;
            var now = DateTime.UtcNow;
            _sDuration.Set(s?.SessionStartedUtc != null ? Duration(now - s.SessionStartedUtc.Value) : "—", Severity.On);
            _sSinceSpawn.Set(s?.SpawnedUtc != null ? Duration(now - s.SpawnedUtc.Value) : "—", Severity.On);
            _sInLocation.Set(s?.LocationSinceUtc != null ? Duration(now - s.LocationSinceUtc.Value) : "—", Severity.On);
            if (s != null) RefreshProfitRate(s, now);
        }

        /// <summary>Variación real del saldo por hora (incluye misiones). Con menos de 5 minutos no dice nada útil.</summary>
        private void RefreshProfitRate(GameState s, DateTime now)
        {
            var rate = s.BalancePerHour(now);
            if (rate == null)
            {
                _eRate.Set("—");
                return;
            }
            double perHour = rate.Value;
            _eRate.Set((perHour >= 0 ? "+" : "−") + Math.Abs(perHour).ToString("N0", Es), perHour >= 0 ? Severity.Ok : Severity.Warn);
        }

        private void RefreshSessionState(GameState s)
        {
            _sJumps.Set(s.QuantumJumps.ToString(), Severity.On);

            // Economía
            _eSpent.Set(Num((float)s.Spent), Severity.On);
            _eEarned.Set(Num((float)s.Earned), Severity.Ok);
            _eAwards.Set(s.AwardsEarned > 0 ? Num((float)s.AwardsEarned) : "—", Severity.Ok);
            double cargo = s.ScuBought - s.ScuSold;
            _eCargo.Set(s.ScuBought == 0 && s.ScuSold == 0 ? "—" : cargo.ToString("0.##", Es), Severity.On);
            _eCargo.Sub(s.ScuBought == 0 && s.ScuSold == 0 ? "" : $"compradas {s.ScuBought.ToString("0.##", Es)} · vendidas {s.ScuSold.ToString("0.##", Es)} · estimado");
            Ui.Set(_sVehicles, s.VehiclesUsed.Count == 0 ? "" : "Naves usadas: " + string.Join(", ", s.VehiclesUsed));
            Ui.Show(_sVehicles, s.VehiclesUsed.Count > 0);
            _eTx.Clear();
            foreach (var tx in s.Transactions.Take(40))
            {
                var row = Ui.Box(_eTx, "list-row");
                var col = Ui.Box(row, "list-main");
                Ui.Label(col, null, tx.Description + (tx.Failed ? " (rechazada)" : ""));
                Ui.Label(col, "list-sub", $"{tx.TimeUtc.ToLocalTime():HH:mm} · {tx.Shop}");
                var amount = Ui.Label(row, tx.Amount < 0 ? "amount-neg" : "amount-pos",
                    $"{(tx.Amount < 0 ? "−" : "+")}{Math.Abs(tx.Amount).ToString("N0", Es)}");
                if (tx.Failed) amount.style.opacity = 0.4f;
            }
            if (s.Transactions.Count == 0) Ui.Label(_eTx, "empty-note", "Sin compras ni ventas registradas.");

            // Combate
            int lost = s.Destructions.Count(d => d.InvolvesLocalPlayer && d.FullyDestroyed);
            _kDeaths.Set(s.Deaths.ToString(), s.Deaths > 0 ? Severity.Warn : Severity.Ok);
            _kKills.Set(s.Kills.ToString(), Severity.On);
            _kDestroyed.Set(lost.ToString(), lost > 0 ? Severity.Warn : Severity.Ok);
            _kList.Clear();
            foreach (var d in s.Destructions.Take(30))
            {
                var row = Ui.Box(_kList, "list-row");
                var icon = new IconElement(IconKind.Hull, 14);
                icon.Color = d.InvolvesLocalPlayer ? StateColors.Crit : StateColors.Muted;
                row.Add(icon);
                var col = Ui.Box(row, "list-main");
                Ui.Label(col, null, $"{GameState.Pretty(d.Vehicle)} {(d.FullyDestroyed ? "destruida" : "inutilizada")}");
                Ui.Label(col, "list-sub", $"{d.TimeUtc.ToLocalTime():HH:mm} · {d.Reason}" +
                                          (string.IsNullOrEmpty(d.Killer) || d.Killer == "none" ? "" : $" · {d.Killer}"));
            }
            if (s.Destructions.Count == 0) Ui.Label(_kList, "empty-note", "Sin destrucciones registradas.");

            // Actividad
            _activityItems.Clear();
            foreach (var e in s.Timeline)
                if (!_hidden.Contains(e.Category)) _activityItems.Add(e);
            _activity?.RefreshItems();
        }

        private void BuildActivity()
        {
            var filters = _root.Q("activity-filters");
            filters.Clear();
            foreach (var (label, cats) in new (string, TimelineCategory[])[]
                     {
                         ("NAVE", new[] { TimelineCategory.Vehicle }),
                         ("CUÁNTICO", new[] { TimelineCategory.Quantum }),
                         ("LUGAR", new[] { TimelineCategory.Location, TimelineCategory.Zone }),
                         ("MISIONES", new[] { TimelineCategory.Mission }),
                         ("ECONOMÍA", new[] { TimelineCategory.Economy }),
                         ("COMBATE", new[] { TimelineCategory.Combat }),
                         ("SISTEMA", new[] { TimelineCategory.System, TimelineCategory.Network }),
                         ("AVISOS", new[] { TimelineCategory.Notification }),
                     })
            {
                var chip = new Chip(filters, label);
                chip.Element.AddToClassList("filter");
                chip.SetOn(!_hidden.Contains(cats[0]));
                chip.Element.RegisterCallback<ClickEvent>(_ =>
                {
                    bool hide = !_hidden.Contains(cats[0]);
                    foreach (var c in cats) { if (hide) _hidden.Add(c); else _hidden.Remove(c); }
                    chip.SetOn(!hide);
                    _stateVersion = -1; // forzar refresco
                });
            }

            _activity = _root.Q<ListView>("activity-list");
            _activity.horizontalScrollingEnabled = false;
            ConfigureTouchScroll(_activity);
            _activity.virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight;
            _activity.selectionType = SelectionType.None;
            _activity.itemsSource = _activityItems;
            _activity.makeItem = () =>
            {
                var item = Ui.Box(null, "tl-item");
                Ui.Label(item, "tl-time");
                Ui.Box(item, "tl-bar");
                var content = Ui.Box(item, "tl-content");
                Ui.Label(content, "tl-text");
                Ui.Label(content, "tl-detail");
                return item;
            };
            _activity.bindItem = (e, i) =>
            {
                if (i < 0 || i >= _activityItems.Count) return;
                var t = _activityItems[i];
                e.Q<Label>(className: "tl-time").text = t.TimeUtc.ToLocalTime().ToString("HH:mm:ss");
                var bar = e.Q(className: "tl-bar");
                foreach (TimelineCategory c in Enum.GetValues(typeof(TimelineCategory))) bar.RemoveFromClassList("cat-" + c);
                bar.AddToClassList("cat-" + t.Category);
                e.Q<Label>(className: "tl-text").text = Loc.T(t.Text);
                var detail = e.Q<Label>(className: "tl-detail");
                detail.text = Loc.T(t.Detail ?? string.Empty);
                Ui.Show(detail, !string.IsNullOrEmpty(t.Detail));
                e.EnableInClassList("historical", t.IsHistorical);
                e.EnableInClassList("important", t.Important);
            };
        }
    }
}
