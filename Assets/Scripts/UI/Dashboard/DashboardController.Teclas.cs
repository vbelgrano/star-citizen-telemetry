using System.Collections.Generic;
using System.Linq;
using SCTelemetry.Telemetry.Controls;
using SCTelemetry.Telemetry.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>
    /// Mandos → CAMBIAR TECLAS: elegir desde la app qué tecla envía cada botón (no cambia los controles del juego).
    /// </summary>
    public sealed partial class DashboardController
    {
        private bool _remapMode;
        private Button _remapButton;
        private Label _remapHelp;
        private VisualElement _capture;
        private Label _captureText;
        private ControlDef _capturing;
        private readonly HashSet<string> _capMods = new HashSet<string>();

        private void ToggleRemap()
        {
            _remapMode = !_remapMode;
            _remapButton.text = Loc.T(_remapMode ? "TERMINAR" : "CAMBIAR TECLAS");
            _remapButton.EnableInClassList("btn-active", _remapMode);
            _root.Q("mn-panel")?.EnableInClassList("ctl-remapping", _remapMode);
            Ui.Show(_remapHelp, _remapMode);
            if (!_remapMode) EndCapture();
        }

        private void BuildCapture(VisualElement parent)
        {
            _capture = Ui.Box(parent, "ctl-capture");
            _capture.focusable = true;
            _capture.tabIndex = 0;
            _captureText = Ui.Label(_capture, "ctl-capture-text");
            _captureText.enableRichText = false;
            var row = Ui.Box(_capture, "ctl-capture-row");
            var reset = new Button(() =>
            {
                if (_capturing != null) _hub.KeyOverrides.Remove(_capturing.Action);
                EndCapture();
            }) { text = Loc.T("Usar la del juego") };
            reset.AddToClassList("btn");
            reset.AddToClassList("btn-small");
            row.Add(reset);
            var cancel = new Button(EndCapture) { text = Loc.T("Cancelar") };
            cancel.AddToClassList("btn");
            cancel.AddToClassList("btn-small");
            row.Add(cancel);
            _capture.RegisterCallback<KeyDownEvent>(OnCaptureKeyDown, TrickleDown.TrickleDown);
            _capture.RegisterCallback<KeyUpEvent>(e => { var k = KeyName(e.keyCode); if (k != null) _capMods.Remove(k); }, TrickleDown.TrickleDown);
            Ui.Show(_capture, false);
        }

        private void StartCapture(ControlDef def)
        {
            if (_capture == null || KeyBindings.IsChat(def.Action)) return;
            _capturing = def;
            _capMods.Clear();
            _captureText.text = string.Format(Loc.T("Pulsa la tecla para «{0}» (Esc cancela)."), Loc.T(def.Label));
            Ui.Show(_capture, true);
            _capture.Focus();
        }

        private void EndCapture()
        {
            _capturing = null;
            _capMods.Clear();
            if (_capture != null) Ui.Show(_capture, false);
            _bindingsStamp = null; // repintar las teclas
        }

        private void OnCaptureKeyDown(KeyDownEvent e)
        {
            if (_capturing == null || e.keyCode == KeyCode.None) return;
            e.StopPropagation();
            if (e.keyCode == KeyCode.Escape) { EndCapture(); return; }
            string k = KeyName(e.keyCode);
            if (k == null) return;
            if (KeyNames.IsModifier(k)) { _capMods.Add(k); return; }

            // AltGr llega como Ctrl izq. + Alt dcho.: el Ctrl sobra
            var mods = new HashSet<string>(_capMods);
            if (mods.Contains("ralt")) mods.Remove("lctrl");
            var keys = mods.OrderBy(m => m).Append(k).ToList();
            _hub.KeyOverrides.Set(_capturing.Action, keys);
            if (_mnStatus != null)
                _mnStatus.text = Loc.T(_capturing.Label) + " → " + string.Join(" + ", keys.Select(KeyNames.Pretty));
            EndCapture();
        }

        /// <summary>Tecla de Unity → nombre que usa el juego (posición en teclado US). null si no se admite.</summary>
        private static string KeyName(KeyCode c)
        {
            if (c >= KeyCode.A && c <= KeyCode.Z) return ((char)('a' + (c - KeyCode.A))).ToString();
            if (c >= KeyCode.Alpha0 && c <= KeyCode.Alpha9) return ((char)('0' + (c - KeyCode.Alpha0))).ToString();
            if (c >= KeyCode.Keypad0 && c <= KeyCode.Keypad9) return "np_" + (c - KeyCode.Keypad0);
            if (c >= KeyCode.F1 && c <= KeyCode.F12) return "f" + (c - KeyCode.F1 + 1);
            return c switch
            {
                KeyCode.LeftAlt => "lalt", KeyCode.RightAlt => "ralt", KeyCode.AltGr => "ralt",
                KeyCode.LeftControl => "lctrl", KeyCode.RightControl => "rctrl",
                KeyCode.LeftShift => "lshift", KeyCode.RightShift => "rshift",
                KeyCode.Space => "space", KeyCode.Return => "enter", KeyCode.Backspace => "backspace", KeyCode.Tab => "tab",
                KeyCode.Insert => "insert", KeyCode.Delete => "delete", KeyCode.Home => "home", KeyCode.End => "end",
                KeyCode.PageUp => "pgup", KeyCode.PageDown => "pgdn",
                KeyCode.UpArrow => "up", KeyCode.DownArrow => "down", KeyCode.LeftArrow => "left", KeyCode.RightArrow => "right",
                KeyCode.KeypadPlus => "np_add", KeyCode.KeypadMinus => "np_subtract", KeyCode.KeypadMultiply => "np_multiply",
                KeyCode.KeypadDivide => "np_divide", KeyCode.KeypadEnter => "np_enter", KeyCode.KeypadPeriod => "np_period",
                KeyCode.Minus => "minus", KeyCode.Equals => "equals", KeyCode.Comma => "comma", KeyCode.Period => "period",
                KeyCode.Slash => "slash", KeyCode.Backslash => "backslash", KeyCode.Semicolon => "semicolon",
                KeyCode.Quote => "apostrophe", KeyCode.BackQuote => "grave",
                KeyCode.LeftBracket => "lbracket", KeyCode.RightBracket => "rbracket",
                _ => null,
            };
        }
    }
}
