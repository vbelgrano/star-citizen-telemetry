using System.Collections.Generic;
using System.Linq;
using SCTelemetry.Telemetry.History;
using SCTelemetry.Telemetry.Localization;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>Pestaña HISTORIAL: sesiones pasadas (logbackups del PC; en la tablet, pedidas al PC).</summary>
    public sealed partial class DashboardController
    {
        private Label _historyStatus, _historyTop;
        private VisualElement _historyTotals;
        private ListView _historyList;
        private readonly List<SessionSummary> _historyItems = new List<SessionSummary>();
        private int _historyShownCount = -1;
        private bool _historyWasLoading;

        private void ResetHistoryView() => _historyShownCount = -1;

        private void BuildHistory()
        {
            _historyStatus = _root.Q<Label>("history-status");
            _historyTop = _root.Q<Label>("history-top");
            _historyTotals = _root.Q("history-totals");
            _historyList = _root.Q<ListView>("history-list");
            if (_historyList == null) return;
            _historyStatus.enableRichText = false;
            _historyTop.enableRichText = false;

            _root.Q<Button>("history-refresh").clicked += () => { _hub?.RefreshHistory(); _historyShownCount = -1; };

            _historyList.fixedItemHeight = 30;
            _historyList.horizontalScrollingEnabled = false;
            ConfigureTouchScroll(_historyList);
            _historyList.selectionType = SelectionType.None;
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
            new IconStat(_historyTotals, IconKind.Money, "GASTADO", "aUEC").Set(t.Spent.ToString("N0", Es), Severity.On);
            new IconStat(_historyTotals, IconKind.Money, "INGRESADO (comercio)", "aUEC").Set(t.Earned.ToString("N0", Es), Severity.Ok);
            new IconStat(_historyTotals, IconKind.Hull, "NAVES PERDIDAS").Set(t.OwnVehiclesLost.ToString("N0", Es), t.OwnVehiclesLost > 0 ? Severity.Warn : Severity.Ok);

            Ui.Set(_historyTop,
                (t.TopVehicles.Count > 0 ? "Naves más usadas: " + string.Join(" · ", t.TopVehicles.Select(v => $"{v.name} ({v.sessions})")) : "") +
                (t.TopLocations.Count > 0 ? "\nLugares más visitados: " + string.Join(" · ", t.TopLocations.Select(v => $"{v.name} ({v.sessions})")) : ""));

            _historyItems.Clear();
            _historyItems.AddRange(sessions);
            _historyList.RefreshItems();
        }
    }
}
