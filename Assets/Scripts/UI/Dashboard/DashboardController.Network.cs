using System;
using System.Collections.Generic;
using System.Linq;
using SCTelemetry.Core;
using SCTelemetry.Relay;
using SCTelemetry.Telemetry.Live;
using UnityEngine;
using SCTelemetry.Telemetry.Localization;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>Parte de red del dashboard: estado PC↔tablet, panel de conexión de la tablet y panel de acciones.</summary>
    public sealed partial class DashboardController
    {
        private Label _relayPill, _actionsButton, _connectStatus, _actionsStatus;
        private VisualElement _connectOverlay, _discoveredList, _actionsOverlay;
        private ScrollView _actionsList;
        private TextField _hostField, _portField, _pinField;
        private bool _connectDismissed;
        private float _nextNetRefresh;
        private string _discoveredKey = "";

        // Acciones
        private bool? _actionsSupported;
        private bool _actionsBusy;
        private float _nextActionsProbe;
        private LiveConnectionState _lastLiveState;

        private void BuildNetwork()
        {
            _relayPill = _root.Q<Label>("relay-pill");
            if (_relayPill != null)
                MakeIconPill(_relayPill, TelemetryHub.Instance?.Role == TelemetryRole.Remote || Application.isMobilePlatform && !Application.isEditor
                    ? IconKind.Pc : IconKind.Tablet);
            _actionsButton = _root.Q<Label>("actions-button");
            _connectOverlay = _root.Q("connect-overlay");
            _discoveredList = _root.Q("discovered-list");
            _hostField = _root.Q<TextField>("connect-host");
            _portField = _root.Q<TextField>("connect-port");
            _pinField = _root.Q<TextField>("connect-pin");
            _connectStatus = _root.Q<Label>("connect-status");
            _actionsOverlay = _root.Q("actions-overlay");
            _actionsList = _root.Q<ScrollView>("actions-list");
            _actionsStatus = _root.Q<Label>("actions-status");
            if (_relayPill == null || _connectOverlay == null) return; // UXML antiguo

            if (_pinField != null) _pinField.isPasswordField = true;
            Ui.Show(_actionsButton, false);
            Ui.Show(_connectOverlay, false);
            Ui.Show(_actionsOverlay, false);

            _root.Q<Button>("connect-button").clicked += OnConnectClicked;
            _root.Q<Button>("connect-close").clicked += () => { _connectDismissed = true; Ui.Show(_connectOverlay, false); };
            _root.Q<Button>("actions-close").clicked += () => Ui.Show(_actionsOverlay, false);
            _relayPill.RegisterCallback<ClickEvent>(_ =>
            {
                if (_hub?.Role == TelemetryRole.Remote) OpenConnect();
                else if (_hub?.Role == TelemetryRole.Host) ShowTab("ajustes"); // ahí están el PIN y el interruptor
            });
            _actionsButton.RegisterCallback<ClickEvent>(_ => OpenActions());
        }

        private void RefreshNetwork()
        {
            if (_relayPill == null || Time.unscaledTime < _nextNetRefresh) return;
            _nextNetRefresh = Time.unscaledTime + 0.25f;

            switch (_hub.Role)
            {
                case TelemetryRole.Local:
                    Ui.Show(_relayPill, false);
                    break;

                case TelemetryRole.Host:
                    Ui.Show(_relayPill, true);
                    var server = _hub.RelayServer;
                    string pinInfo = !_hub.Settings.tabletsEnabled ? "Conexión de tablets desactivada (Ajustes → Tablets)"
                        : string.IsNullOrEmpty(_hub.TabletPin) ? "Sin PIN: cualquiera de tu red puede ver tus datos"
                        : $"PIN: {_hub.TabletPin}";
                    if (!_hub.Settings.tabletsEnabled) PillState(_relayPill, "Tablets · desactivadas\n" + pinInfo, Severity.Off);
                    else if (server == null) PillState(_relayPill, "Tablets · puerto ocupado", Severity.Crit);
                    else if (server.ClientCount > 0) PillState(_relayPill, $"Tablets · {server.ClientCount} conectada(s)\n{pinInfo}", Severity.Ok);
                    else PillState(_relayPill, $"Tablets · esperando (puerto {server.BoundPort})\n{pinInfo}", Severity.Off);
                    break;

                case TelemetryRole.Remote:
                    Ui.Show(_relayPill, true);
                    RefreshRemote();
                    break;
            }

            RefreshActionsAvailability();
        }

        // ═══════════════════════ Tablet: conexión ═══════════════════════

        private void RefreshRemote()
        {
            var c = _hub.RelayClient;
            var state = c?.State ?? RelayClientState.Stopped;
            string host = _hub.RemoteSettings.host;

            switch (state)
            {
                case RelayClientState.Connected: PillState(_relayPill, $"PC · {c.ServerName}", Severity.Ok); break;
                case RelayClientState.Connecting: PillState(_relayPill, $"PC · conectando con {host}", Severity.Warn); break;
                case RelayClientState.Rejected: PillState(_relayPill, "PC · conexión rechazada", Severity.Crit); break;
                case RelayClientState.Disconnected: PillState(_relayPill, "PC · sin conexión (reintentando)", Severity.Warn); break;
                default: PillState(_relayPill, string.IsNullOrEmpty(host) ? "PC · sin configurar" : "PC · parado", Severity.Warn); break;
            }

            if (state == RelayClientState.Connected)
            {
                Ui.Show(_connectOverlay, false);
                _connectDismissed = false;
            }
            else if (!_connectDismissed && _connectOverlay.style.display != DisplayStyle.Flex &&
                     (string.IsNullOrEmpty(host) || state == RelayClientState.Rejected))
            {
                OpenConnect();
            }

            if (_connectOverlay.style.display == DisplayStyle.Flex)
            {
                Ui.Set(_connectStatus, state == RelayClientState.Stopped ? "" : $"{StateText(state)}: {c?.StateDetail}");
                RefreshDiscovered();
            }
        }

        private void OpenConnect()
        {
            var (host, port, pin) = _hub.RemoteSettings;
            _hostField.value = host;
            _portField.value = port.ToString();
            _pinField.value = pin;
            _discoveredKey = "";
            Ui.Show(_connectOverlay, true);
            RefreshDiscovered();
        }

        private void RefreshDiscovered()
        {
            var hosts = _hub.Discovery?.Hosts ?? (IReadOnlyList<DiscoveredHost>)Array.Empty<DiscoveredHost>();
            string key = string.Join(";", hosts.Select(h => h.ToString()));
            if (key == _discoveredKey) return;
            _discoveredKey = key;

            _discoveredList.Clear();
            if (hosts.Count == 0)
            {
                Ui.Label(_discoveredList, "empty-note", "Buscando PCs en la red… (comprueba que el PC y la tablet están en la misma wifi)");
                return;
            }
            foreach (var h in hosts)
            {
                var b = new Button(() => OnHostPicked(h)) { text = $"{h.Name}   {h.Address}:{h.Port}" + (h.PinRequired ? "   · " + Loc.T("requiere PIN") : "") };
                b.AddToClassList("btn");
                b.AddToClassList("host-button");
                _discoveredList.Add(b);
            }
        }

        private void OnHostPicked(DiscoveredHost h)
        {
            _hostField.value = h.Address;
            _portField.value = h.Port.ToString();
            if (!h.PinRequired || !string.IsNullOrEmpty(_pinField.value)) OnConnectClicked();
            else { Ui.Set(_connectStatus, "Introduce el PIN que aparece configurado en el PC."); _pinField.Focus(); }
        }

        private void OnConnectClicked()
        {
            string host = (_hostField.value ?? "").Trim();
            if (string.IsNullOrEmpty(host)) { Ui.Set(_connectStatus, "Indica la IP del PC."); return; }
            if (!int.TryParse(_portField.value, out int port) || port <= 0 || port > 65535) port = RelayProtocol.DefaultPort;
            _connectDismissed = false;
            _hub.ConnectRemote(host, port, (_pinField.value ?? "").Trim());
            Ui.Set(_connectStatus, $"Conectando con {host}:{port}…");
        }

        private static string StateText(RelayClientState s) => s switch
        {
            RelayClientState.Connecting => "Conectando",
            RelayClientState.Connected => "Conectado",
            RelayClientState.Rejected => "Rechazado",
            RelayClientState.Disconnected => "Sin conexión",
            _ => "Parado",
        };

        // ═══════════════════════ Acciones (5.0+) ═══════════════════════

        /// <summary>
        /// Pregunta al juego (o al PC, desde la tablet) si admite acciones. En 4.10.x la respuesta es "no" y el botón
        /// queda oculto. Se vuelve a preguntar cuando la conexión en directo se restablece (p. ej. juego relanzado).
        /// </summary>
        private async void RefreshActionsAvailability()
        {
            var live = _hub.LiveState;
            if (live == LiveConnectionState.Streaming && _lastLiveState != LiveConnectionState.Streaming)
            {
                _actionsSupported = null;
                _nextActionsProbe = 0;
            }
            _lastLiveState = live;

            Ui.Show(_actionsButton, _actionsSupported == true);

            var sink = _hub.Actions;
            if (sink == null || _actionsBusy || _actionsSupported == false || Time.unscaledTime < _nextActionsProbe) return;
            bool connected = _hub.Role == TelemetryRole.Remote
                ? _hub.RelayClient?.State == RelayClientState.Connected
                : live == LiveConnectionState.Streaming;
            if (!connected) return;

            _actionsBusy = true;
            _nextActionsProbe = Time.unscaledTime + 60f;
            try
            {
                await sink.ListActionsAsync();
                _actionsSupported = sink.Supported;
            }
            catch (Exception ex)
            {
                Debug.Log($"[Telemetry] Acciones: {ex.Message}");
            }
            finally
            {
                _actionsBusy = false;
            }
        }

        private async void OpenActions()
        {
            Ui.Show(_actionsOverlay, true);
            _actionsList.Clear();
            Ui.Set(_actionsStatus, "Cargando acciones…");
            var sink = _hub.Actions;
            if (sink == null) { Ui.Set(_actionsStatus, "Sin conexión con el juego."); return; }

            IReadOnlyList<TriggerableAction> actions;
            try { actions = await sink.ListActionsAsync(); }
            catch (Exception ex) { Ui.Set(_actionsStatus, "Error: " + ex.Message); return; }

            if (actions.Count == 0)
            {
                Ui.Set(_actionsStatus, sink.Supported == false
                    ? "Esta versión del juego (o el PC) no permite acciones."
                    : "El juego no ha devuelto acciones disponibles.");
                return;
            }

            Ui.Set(_actionsStatus, $"{actions.Count} acciones disponibles. Pulsa para ejecutar.");
            foreach (var group in actions.GroupBy(a => string.IsNullOrEmpty(a.Category) ? "general" : a.Category).OrderBy(g => g.Key))
            {
                Ui.Label(_actionsList, "action-category", group.Key.Replace('_', ' ').ToUpperInvariant());
                foreach (var a in group.OrderBy(a => a.Name))
                {
                    var row = Ui.Box(_actionsList, "action-row");
                    var b = new Button(() => Trigger(a.Name, null)) { text = a.Name };
                    b.AddToClassList("btn");
                    row.Add(b);
                    if (a.Holdable)
                    {
                        var hold = new Button(() => Trigger(a.Name, 1000)) { text = Loc.T("Mantener 1 s") };
                        hold.AddToClassList("btn");
                        row.Add(hold);
                    }
                }
            }
        }

        private async void Trigger(string action, uint? holdMs)
        {
            var sink = _hub.Actions;
            if (sink == null) return;
            Ui.Set(_actionsStatus, $"Enviando {action}…");
            try
            {
                var r = await sink.TriggerAsync(action, holdMs);
                Ui.Set(_actionsStatus, r.Success ? $"OK: {action}" : $"Error en {action}: {r}");
            }
            catch (Exception ex)
            {
                Ui.Set(_actionsStatus, $"Error en {action}: {ex.Message}");
            }
        }

        private static void PillState(Label l, string text, Severity s) => Pill(l, text, s);
    }
}
