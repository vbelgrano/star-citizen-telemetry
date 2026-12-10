using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;

namespace SCTelemetry.Telemetry.Controls
{
    /// <summary>Cómo hay que pulsar la tecla para que el juego active la acción.</summary>
    public enum PressStyle { Tap, DoubleTap, Hold }

    /// <summary>Tecla (o combinación) de teclado asignada a una acción del juego.</summary>
    public sealed class KeyBinding
    {
        public string Action { get; set; }
        /// <summary>Teclas en minúsculas con el nombre que usa el juego ("ralt", "r", "np_add", "mouse1"...). Vacía = sin tecla.</summary>
        public IReadOnlyList<string> Keys { get; set; } = Array.Empty<string>();
        public PressStyle Style { get; set; }
        /// <summary>Milisegundos que hay que mantener la tecla (Tap ~50 ms; las de "mantener" más).</summary>
        public int HoldMs { get; set; }
        /// <summary>Viene del perfil del jugador (actionmaps.xml) y no de los valores por defecto.</summary>
        public bool Custom { get; set; }
        /// <summary>Cambiada desde la app (tiene prioridad sobre el juego).</summary>
        public bool FromApp { get; set; }

        public bool Bound => Keys.Count > 0;
        public override string ToString() => Bound ? string.Join("+", Keys) : "—";

        /// <summary>Rótulo legible: "AltDcha+R".</summary>
        public string Display => Bound ? string.Join("+", Keys.Select(KeyNames.Pretty)) + (Style == PressStyle.DoubleTap ? " ×2" : "") : "";
    }

    /// <summary>
    /// Asignaciones de teclado del juego: valores por defecto (sacados de defaultProfile.xml de la 4.10) más los
    /// cambios del jugador en <c>user/client/0/Profiles/default/actionmaps.xml</c>. Solo las acciones que usa el panel.
    /// </summary>
    public sealed class KeyBindings
    {
        // Acción → (teclas por defecto, modo de activación del juego). "" = el juego no le da tecla.
        public static readonly Dictionary<string, (string keys, string mode)> Defaults = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["v_flightready"] = ("ralt+r", "press"),
            ["v_power_toggle"] = ("u", "press"),
            ["v_emergency_exit"] = ("u+lshift", "tap"),
            ["v_target_unlock"] = ("lalt+t", "tap"),
            ["toggle_chat"] = ("f12", "press"),
            ["v_view_cycle_fwd"] = ("f4", "tap"),
            ["v_power_toggle_thrusters"] = ("i", "press"),
            ["v_power_toggle_shields"] = ("o", "press"),
            ["v_power_toggle_weapons"] = ("p", "press"),
            ["v_toggle_landing_system"] = ("n", "tap"),
            ["v_vtol_toggle"] = ("k", "tap"),
            ["v_space_brake"] = ("x", "hold"),
            ["v_ifcs_vector_decoupling_toggle"] = ("c", "tap"),
            ["v_ifcs_toggle_gforce_safety"] = ("", "tap"),
            ["v_ifcs_speed_limiter_toggle"] = ("", "tap"),
            ["v_ifcs_toggle_esp"] = ("", "smart_toggle"),
            ["v_auto_precision_mode_toggle"] = ("", "tap"),
            ["v_lights"] = ("l", "press"),
            ["v_light_amplification_toggle"] = ("ralt+l", "tap"),
            ["v_toggle_all_doors"] = ("", "press"),
            ["v_toggle_all_doorlocks"] = ("", "press"),
            ["v_toggle_all_portlocks"] = ("ralt+k", "press"),
            ["v_atc_request"] = ("lalt+n", "tap"),
            ["v_toggle_docking_request"] = ("ralt+n", "tap"),
            ["v_master_mode_cycle_long"] = ("b", "delayed_press"),
            ["v_toggle_quantum_mode"] = ("", "press"),
            ["v_shield_raise_level_forward"] = ("", "press"),
            ["v_shield_raise_level_back"] = ("", "press"),
            ["v_shield_raise_level_left"] = ("", "press"),
            ["v_shield_raise_level_right"] = ("", "press"),
            ["v_shield_reset_level"] = ("", "press"),
            ["v_toggle_scan_mode"] = ("v", "press"),
            ["v_toggle_missile_mode"] = ("", "press"),
            ["v_cycle_industrial_mode"] = ("m", "press"),
            ["v_eject"] = ("ralt+y", "press"),
            ["v_self_destruct"] = ("backspace", "delayed_press_medium"),
            ["v_jettison_volatile_cargo"] = ("lalt+j", "press"),

            // Combate
            ["v_weapon_gimbals_state_toggle"] = ("g", "tap"),
            ["v_weapon_aim_type_cycle"] = ("ralt+g", "tap"),
            ["v_weapon_countermeasure_decoy_launch"] = ("h", "press"),
            ["v_weapon_countermeasure_noise_launch"] = ("j", "press"),
            ["v_weapon_increase_max_missiles"] = ("g", "tap"),
            ["v_weapon_reset_max_missiles"] = ("lalt+g", "tap"),
            ["v_target_cycle_attacker_fwd"] = ("4", "tap"),
            ["v_target_cycle_hostile_fwd"] = ("5", "tap"),
            ["v_target_cycle_friendly_fwd"] = ("6", "tap"),
            ["v_target_cycle_all_fwd"] = ("7", "tap"),
            ["v_target_cycle_subitem_fwd"] = ("r", "tap"),
            ["v_target_remove_all_pins"] = ("0", "tap"),
            ["v_invoke_ping"] = ("tab", "hold"),
            ["turret_gyromode"] = ("e", "press"),
            ["turret_recenter"] = ("c", "hold_no_retrigger"),
            ["turret_toggle_mouse_mode"] = ("q", "smart_toggle"),
            ["turret_change_position"] = ("s", "press"),
            ["turret_remote_exit"] = ("y", "press"),

            // A pie
            ["toggleEquipHelmet"] = ("ralt+h", "tap"),
            ["toggle_flashlight"] = ("t", "press"),
            ["toggle_lowered"] = ("lalt+r", "tap"),
            ["holster"] = ("r", "delayed_press_medium"),
            ["visor_wipe"] = ("lalt+x", "press"),
            ["mobiglas"] = ("f1", "press"),
            ["thirdperson"] = ("f4", "tap"),
            ["emote_cs_yes"] = ("np_4", "press"),
            ["emote_cs_no"] = ("np_6", "press"),
            ["emote_cs_forward"] = ("np_5", "press"),
            ["emote_cs_stop"] = ("np_2", "press"),

            // Herramientas
            ["v_mining_use_consumable1"] = ("lalt+1", "press"),
            ["v_mining_use_consumable2"] = ("lalt+2", "press"),
            ["v_mining_use_consumable3"] = ("lalt+3", "press"),
            ["v_salvage_toggle_gimbal_mode"] = ("g", "press"),
            ["v_salvage_reset_gimbal"] = ("lalt+g", "press"),
            ["v_toggle_refuel_mode"] = ("m", "press"),
            ["v_starmap"] = ("f2", "press"),
            ["objectives"] = ("o", "press"),
            ["toggle_contact"] = ("f11", "press"),
            ["ui_notification_accept"] = ("lbracket", "press"),
            ["ui_notification_decline"] = ("rbracket", "tap"),
            ["headtrack_recenter_device"] = ("np_5", "press"),
            ["cam_toggle_cinematic"] = ("backspace", "tap"),
        };

        /// <summary>
        /// Acciones que no son una tecla sino un comando de chat ("chat:/wave"): Intro, el texto, Intro. Así los emotes
        /// funcionan aunque el jugador no les haya puesto tecla.
        /// </summary>
        public const string ChatPrefix = "chat:";
        public static bool IsChat(string action) => action != null && action.StartsWith(ChatPrefix, StringComparison.Ordinal);

        private readonly Dictionary<string, KeyBinding> _map = new Dictionary<string, KeyBinding>(StringComparer.Ordinal);

        public KeyBindings()
        {
            foreach (var kv in Defaults) _map[kv.Key] = Make(kv.Key, kv.Value.keys, kv.Value.mode, false);
        }

        /// <summary>Asignación de una acción; null si el panel no la conoce.</summary>
        public KeyBinding Find(string action) => action != null && _map.TryGetValue(action, out var b) ? b : null;

        /// <summary>Aplica los cambios del jugador (contenido de actionmaps.xml). Devuelve cuántos ha aplicado.</summary>
        public int ApplyActionMaps(string xml)
        {
            if (string.IsNullOrWhiteSpace(xml)) return 0;
            var doc = new XmlDocument { XmlResolver = null };
            doc.LoadXml(xml);
            int n = 0;
            foreach (XmlElement action in doc.GetElementsByTagName("action"))
            {
                string name = action.GetAttribute("name");
                if (!_map.TryGetValue(name, out var current)) continue;
                foreach (XmlElement rebind in action.GetElementsByTagName("rebind"))
                {
                    string input = rebind.GetAttribute("input");
                    if (!input.StartsWith("kb", StringComparison.OrdinalIgnoreCase)) continue; // joystick, ratón, mando
                    int us = input.IndexOf('_');
                    string keys = us < 0 ? "" : input.Substring(us + 1).Trim();
                    string mode = rebind.GetAttribute("activationMode");
                    if (string.IsNullOrEmpty(mode))
                        mode = rebind.GetAttribute("multiTap") == "2" ? "double_tap" : Defaults[name].mode;
                    _map[name] = Make(name, keys, mode, true);
                    n++;
                }
            }
            return n;
        }

        /// <summary>Aplica las teclas cambiadas en la app (conservan el modo de pulsación de la acción).</summary>
        public void ApplyOverrides(IReadOnlyDictionary<string, string> overrides)
        {
            if (overrides == null) return;
            foreach (var kv in overrides)
            {
                if (!Defaults.TryGetValue(kv.Key, out var d)) continue;
                var b = Make(kv.Key, kv.Value, d.mode, true);
                b.FromApp = true;
                _map[kv.Key] = b;
            }
        }

        public static KeyBinding Make(string action, string keys, string mode, bool custom)
        {
            var list = (keys ?? "").ToLowerInvariant().Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(k => k.Trim()).Where(k => k.Length > 0).ToList();
            // Primero los modificadores: el juego acepta "u+lshift" igual que "lshift+u"
            list = list.OrderBy(k => KeyNames.IsModifier(k) ? 0 : 1).ToList();
            var (style, hold) = StyleOf(mode);
            return new KeyBinding { Action = action, Keys = list, Style = style, HoldMs = hold, Custom = custom };
        }

        /// <summary>Traduce los modos de activación del juego a cómo pulsar (con margen sobre sus umbrales).</summary>
        public static (PressStyle, int) StyleOf(string mode) => (mode ?? "") switch
        {
            "double_tap" or "double_tap_nonblocking" => (PressStyle.DoubleTap, 60),
            "delayed_press" or "delayed_hold" => (PressStyle.Hold, 400),         // umbral 0,25 s
            "delayed_press_quicker" or "delayed_hold_no_retrigger" => (PressStyle.Hold, 300), // 0,15 s
            "delayed_press_medium" => (PressStyle.Hold, 750),                   // 0,5 s
            "delayed_press_long" or "delayed_hold_long" => (PressStyle.Hold, 1800), // 1,5 s
            "hold" or "hold_no_retrigger" or "all" => (PressStyle.Hold, 350),
            _ => (PressStyle.Tap, 90),                                          // press, tap (soltar antes de 0,25 s), smart_toggle
        };
    }

    /// <summary>Nombres de teclas del juego y su código de exploración (posición física, como en un teclado de EE. UU.).</summary>
    public static class KeyNames
    {
        private static readonly Dictionary<string, (ushort scan, bool extended)> Scan = Build();

        public static bool IsModifier(string k) => k is "lalt" or "ralt" or "lctrl" or "rctrl" or "lshift" or "rshift";
        public static bool IsMouse(string k) => k.StartsWith("mouse", StringComparison.Ordinal) || k.StartsWith("mwheel", StringComparison.Ordinal);

        /// <summary>Código de exploración; false si el nombre no es una tecla conocida.</summary>
        public static bool TryScan(string key, out ushort scan, out bool extended)
        {
            if (key != null && Scan.TryGetValue(key, out var v)) { scan = v.scan; extended = v.extended; return true; }
            scan = 0; extended = false;
            return false;
        }

        public static string Pretty(string k) => k switch
        {
            "lalt" => "Alt", "ralt" => "AltGr", "lctrl" => "Ctrl", "rctrl" => "CtrlDcha", "lshift" => "Mayús", "rshift" => "MayúsDcha",
            "space" => "Espacio", "backspace" => "Retroceso", "enter" => "Intro", "escape" => "Esc",
            "mouse1" => "Clic izq.", "mouse2" => "Clic dcho.", "mouse3" => "Clic central",
            "mwheel_up" => "Rueda ↑", "mwheel_down" => "Rueda ↓",
            _ => k.StartsWith("np_", StringComparison.Ordinal) ? "Num " + k.Substring(3) : k.ToUpperInvariant(),
        };

        private static Dictionary<string, (ushort, bool)> Build()
        {
            var d = new Dictionary<string, (ushort, bool)>(StringComparer.Ordinal);
            void Row(ushort first, string keys) { foreach (char c in keys) d[c.ToString()] = (first++, false); }
            Row(0x02, "1234567890");
            Row(0x10, "qwertyuiop");
            Row(0x1E, "asdfghjkl");
            Row(0x2C, "zxcvbnm");
            for (int i = 1; i <= 10; i++) d["f" + i] = ((ushort)(0x3A + i), false);
            d["f11"] = (0x57, false); d["f12"] = (0x58, false);
            (string, ushort, bool)[] other =
            {
                ("escape", 0x01, false), ("minus", 0x0C, false), ("equals", 0x0D, false), ("backspace", 0x0E, false),
                ("tab", 0x0F, false), ("lbracket", 0x1A, false), ("rbracket", 0x1B, false), ("enter", 0x1C, false),
                ("lctrl", 0x1D, false), ("semicolon", 0x27, false), ("apostrophe", 0x28, false), ("grave", 0x29, false),
                ("lshift", 0x2A, false), ("backslash", 0x2B, false), ("comma", 0x33, false), ("period", 0x34, false),
                ("slash", 0x35, false), ("rshift", 0x36, false), ("np_multiply", 0x37, false), ("lalt", 0x38, false),
                ("space", 0x39, false), ("capslock", 0x3A, false), ("numlock", 0x45, false), ("scrolllock", 0x46, false),
                ("np_7", 0x47, false), ("np_8", 0x48, false), ("np_9", 0x49, false), ("np_subtract", 0x4A, false),
                ("np_4", 0x4B, false), ("np_5", 0x4C, false), ("np_6", 0x4D, false), ("np_add", 0x4E, false),
                ("np_1", 0x4F, false), ("np_2", 0x50, false), ("np_3", 0x51, false), ("np_0", 0x52, false),
                ("np_period", 0x53, false), ("np_enter", 0x1C, true), ("rctrl", 0x1D, true), ("np_divide", 0x35, true),
                ("ralt", 0x38, true), ("home", 0x47, true), ("up", 0x48, true), ("pgup", 0x49, true), ("left", 0x4B, true),
                ("right", 0x4D, true), ("end", 0x4F, true), ("down", 0x50, true), ("pgdn", 0x51, true), ("insert", 0x52, true),
                ("delete", 0x53, true),
            };
            foreach (var (n, s, e) in other) d[n] = (s, e);
            return d;
        }
    }
}
