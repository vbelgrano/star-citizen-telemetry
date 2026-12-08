using System.Collections.Generic;
using System.Linq;
using SCTelemetry.Telemetry.History;
using SCTelemetry.Telemetry.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>Pestaña HISTORIAL: sesiones pasadas (logbackups del PC; en la tablet, pedidas al PC).</summary>
    public sealed partial class DashboardController
    {
        private Label _historyStatus, _historyTop, _historyJournal;
        private VisualElement _historyTotals, _historyRates;
        private ListView _historyList;
        private readonly List<SessionSummary> _historyItems = new List<SessionSummary>();
        private int _historyShownCount = -1;
        private string _journalText;
        private bool _historyWasLoading;

        private void ResetHistoryView() => _historyShownCount = -1;

        private void BuildHistory()
        {
            _historyStatus = _root.Q<Label>("history-status");
            _historyTop = _root.Q<Label>("history-top");
            _historyTotals = _root.Q("history-totals");
            _historyRates = _root.Q("history-rates");
            _historyJournal = _root.Q<Label>("history-journal");
            _historyList = _root.Q<ListView>("history-list");
            if (_historyList == null) return;
            _historyStatus.enableRichText = false;
            _historyTop.enableRichText = false;

            _root.Q<Button>("history-refresh").clicked += () => { _hub?.RefreshHistory(); _historyShownCount = -1; };

            _historyList.fixedItemHeight = 30;
            _historyList.horizontalScrollingEnabled = false;
            ConfigureTouchScroll(_historyList);
            _historyList.selectionType = SelectionType.Single;
            if (_historyJournal != null)
            {
                _historyJournal.enableRichText = false;
                _historyJournal.style.whiteSpace = WhiteSpace.Normal;
                Ui.Set(_historyJournal, "Toca una sesión para ver su cuaderno de a bordo.");
                _historyList.selectionChanged += items =>
                {
                    var s = items?.OfType<SessionSummary>().FirstOrDefault();
                    if (s == null) return;
                    _journalText = SessionJournal.Write(s);
                    Ui.Set(_historyJournal, _journalText);
                    var c = _root.Q<Button>("history-copy");
                    if (c != null) c.text = Loc.T("Copiar");
                    var sv = _root.Q<ScrollView>("history-summary");
                    if (sv != null) sv.scrollOffset = Vector2.zero;
                };
                var copy = _root.Q<Button>("history-copy");
                if (copy != null) copy.clicked += () =>
                {
                    if (string.IsNullOrEmpty(_journalText)) return;
                    GUIUtility.systemCopyBuffer = _journalText;
                    copy.text = Loc.T("Copiado");
                };
            }
            _historyList.itemsSource = _historyItems;
            _historyList.makeItem = () =>
            {
                var row = Ui.Box(null, "hist-row");
                Ui.Label(row, "hist-date");
                Ui.Label(row, "hist-ch");
                Ui.Label(row, "hist-num");
                Ui.Label(row, "hist-num");
                Ui.Label(row, "hist-num");
                Ui.Label(row, "hist-money amount-neg");
                Ui.Label(row, "hist-money amount-pos");
                Ui.Label(row, "hist-ships");
                return row;
            };
            _historyList.bindItem = (e, i) =>
            {
                if (i < 0 || i >= _historyItems.Count) return;
                var s = _historyItems[i];
                ((Label)e[0]).text = s.StartUtc.ToLocalTime().ToString("ddd dd/MM HH:mm", Es);
                ((Label)e[1]).text = s.Channel;
                ((Label)e[2]).text = s.Duration.TotalHours >= 1 ? $"{(int)s.Duration.TotalHours}h {s.Duration.Minutes:00}m" : $"{s.Duration.Minutes}m";
                ((Label)e[3]).text = s.QuantumJumps == 0 ? "·" : s.QuantumJumps.ToString();
                ((Label)e[4]).text = s.MissionsAccepted == 0 && s.MissionsCompleted == 0 ? "·" : $"{s.MissionsCompleted}/{s.MissionsAccepted}";
                ((Label)e[5]).text = s.Spent > 0 ? s.Spent.ToString("N0", Es) : "·";
                ((Label)e[6]).text = s.Earned > 0 ? s.Earned.ToString("N0", Es) : "·";
                ((Label)e[7]).text = s.Vehicles.Count == 0
                    ? (s.EnteredUniverse ? "" : s.ArenaCommander ? "Arena Commander" : Loc.T("solo menú"))
                    : string.Join(", ", s.Vehicles.Take(3)) + (s.Vehicles.Count > 3 ? $" +{s.Vehicles.Count - 3}" : "");
                e.EnableInClassList("hist-dim", !s.EnteredUniverse && !s.ArenaCommander);
            };
        }

        private static string ShipStatLine(ShipStat v)
        {
            string net = v.NetHours > 0.05 ? (v.NetPerHour >= 0 ? "+" : "-") + System.Math.Abs(v.NetPerHour).ToString("N0", Es) : "·";
            return $"{v.Name} · {v.Hours.ToString("N1", Es)} h · {net}";
        }

        private void RefreshHistoryPage()
        {
            if (_historyList == null) return;
            var h = _hub.History;
            if (h == null)
            {
                Ui.Set(_historyStatus, "Historial no disponible.");
                return;
            }
            // Mientras analiza se van mostrando las sesiones ya listas (la primera vez, o tras cambiar la caché, son muchas)
            bool loading = h.IsLoading;
            var sessions = h.Sessions;
            if (loading)
            {
                Ui.Set(_historyStatus, $"Analizando sesiones… {h.Progress * 100f:0}% · {sessions.Count} listas");
                _historyWasLoading = true;
                if (sessions.Count == _historyShownCount) return;
            }
            else
            {
                if (!_historyWasLoading && _historyShownCount == sessions.Count) return;
                _historyWasLoading = false;
            }
            _historyShownCount = sessions.Count;

            var t = h.ComputeTotals();
            if (!loading)
                Ui.Set(_historyStatus, sessions.Count == 0
                    ? (h.LastError ?? "No se han encontrado logs guardados (carpeta logbackups).")
                    : $"{t.Sessions} sesiones · {t.UniverseSessions} en el universo persistente" + (h.LastError != null ? $" · aviso: {h.LastError}" : ""));

            _historyTotals.Clear();
            new IconStat(_historyTotals, IconKind.Clock, "TIEMPO DE JUEGO", "h").Set(t.PlayTime.TotalHours.ToString("N1", Es), Severity.On);
            new IconStat(_historyTotals, IconKind.Quantum, "SALTOS CUÁNTICOS").Set(t.QuantumJumps.ToString("N0", Es), Severity.On);
            new IconStat(_historyTotals, IconKind.Mission, "MISIONES COMPLETADAS").Set(t.MissionsCompleted.ToString("N0", Es), Severity.On);
            new IconStat(_historyTotals, IconKind.Money, "GASTO CORRIENTE", "aUEC").Set(t.OperatingSpent.ToString("N0", Es), Severity.On);
            new IconStat(_historyTotals, IconKind.Money, "INGRESADO (comercio)", "aUEC").Set(t.Earned.ToString("N0", Es), Severity.Ok);
            new IconStat(_historyTotals, IconKind.Hull, "NAVES PERDIDAS").Set(t.OwnVehiclesLost.ToString("N0", Es), t.OwnVehiclesLost > 0 ? Severity.Warn : Severity.Ok);

            // Rentabilidad: aUEC por hora en el universo persistente. El log no recoge casi ningún pago de misión;
            // el saldo real sí, pero solo en las sesiones jugadas con la app abierta
            _historyRates.Clear();
            new IconStat(_historyRates, IconKind.Money, "COMERCIO / HORA", "aUEC/h").Set(t.CommercePerHour.ToString("N0", Es), Severity.On);
            new IconStat(_historyRates, IconKind.Mission, "PREMIOS DE MISIÓN / HORA", "aUEC/h").Set(t.AwardsPerHour.ToString("N0", Es), Severity.On);
            new IconStat(_historyRates, IconKind.Money, "BALANCE EN EL LOG / HORA", "aUEC/h").Set(t.NetPerHour.ToString("N0", Es), t.NetPerHour >= 0 ? Severity.Ok : Severity.Warn);
            new IconStat(_historyRates, IconKind.Money, "SALDO REAL / HORA", "aUEC/h").Set(
                t.RealHours > 0.05 ? t.RealPerHour.ToString("N0", Es) : "—", t.RealPerHour >= 0 ? Severity.Ok : Severity.Warn);

            var best = t.BestSession;
            Ui.Set(_historyTop,
                (t.Invested > 0 ? Loc.T($"Naves y equipo comprados: {t.Invested.ToString("N0", Es)} aUEC") + "\n" : "") +
                (best != null ? Loc.T($"Mejor sesión: {best.StartUtc.ToLocalTime().ToString("dd/MM", Es)} · {best.Result.ToString("N0", Es)} aUEC") + "\n" : "") +
                (t.ShipStats.Count > 0 ? Loc.T("Naves más usadas (horas · aUEC/h):") + "\n" + string.Join("\n", t.ShipStats.Take(3).Select(v => ShipStatLine(v))) : "") +
                (t.TopLocations.Count > 0 ? "\nLugares más visitados: " + string.Join(" · ", t.TopLocations.Select(v => $"{v.name} ({v.sessions})")) : ""));

            _historyItems.Clear();
            _historyItems.AddRange(sessions);
            _historyList.RefreshItems();
        }
    }
}
