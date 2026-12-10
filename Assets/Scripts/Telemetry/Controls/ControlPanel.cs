using System.Collections.Generic;
using SCTelemetry.Telemetry.Live;

namespace SCTelemetry.Telemetry.Controls
{
    /// <summary>Estado de un botón según la telemetría.</summary>
    public enum ControlState
    {
        /// <summary>El juego no informa de este dato: el botón no muestra estado.</summary>
        None,
        Off,
        On,
        /// <summary>Cambiando (tren o VTOL desplegándose).</summary>
        Moving,
        /// <summary>La nave no tiene esto (p. ej. VTOL): el botón se oculta.</summary>
        NotAvailable,
    }

    /// <summary>Botón del panel de mandos. Texto en español; la interfaz lo traduce.</summary>
    public sealed class ControlDef
    {
        public string Id;
        public string Label;
        /// <summary>Acción del juego (nombre de actionmaps).</summary>
        public string Action;
        /// <summary>Nombre del icono (IconKind) para la interfaz.</summary>
        public string Icon;
        public string Group;
        /// <summary>Peligroso: hay que mantenerlo pulsado para confirmar.</summary>
        public bool Danger;
        /// <summary>Qué dato de la telemetría da su estado (ver <see cref="ControlPanel.StateOf"/>); null = sin estado.</summary>
        public string StateKey;
        /// <summary>Activado es una situación de riesgo (p. ej. ir desacoplado): se pinta en rojo.</summary>
        public bool AlertWhenOn;

        public ControlDef(string id, string label, string action, string icon, string group, string stateKey = null, bool danger = false,
            bool alertWhenOn = false)
        {
            Id = id; Label = label; Action = action; Icon = icon; Group = group; StateKey = stateKey; Danger = danger; AlertWhenOn = alertWhenOn;
        }
    }

    /// <summary>
    /// Botones del panel de mandos: una barra fija (siempre visible) y páginas. Por ahora la página VUELO; las de
    /// COMBATE, A PIE y HERRAMIENTAS llegarán en próximas entregas.
    /// </summary>
    public static class ControlPanel
    {
        public static readonly IReadOnlyList<ControlDef> Bar = new[]
        {
            new ControlDef("flightready", "Preparar vuelo", "v_flightready", "Ship", "barra", "power"),
            new ControlDef("power", "Energía", "v_power_toggle", "Power", "barra", "power"),
            new ControlDef("exit", "Salir del asiento", "v_emergency_exit", "Person", "barra"),
            new ControlDef("unlock", "Soltar objetivo", "v_target_unlock", "Link", "barra"),
            new ControlDef("camera", "Cámara", "v_view_cycle_fwd", "Map", "barra"),
            new ControlDef("chat", "Chat", "toggle_chat", "Server", "barra"),
        };

        public static readonly IReadOnlyList<ControlDef> Flight = new[]
        {
            // Sistemas
            new ControlDef("engines", "Motores", "v_power_toggle_thrusters", "Engine", "SISTEMAS", "engines"),
            new ControlDef("shields", "Escudos", "v_power_toggle_shields", "Shield", "SISTEMAS", "shields"),
            new ControlDef("weapons", "Armas", "v_power_toggle_weapons", "Weapon", "SISTEMAS", "weapons"),
            new ControlDef("lights", "Luces", "v_lights", "Lights", "SISTEMAS", "lights"),
            new ControlDef("nightvision", "Visión nocturna", "v_light_amplification_toggle", "Sensor", "SISTEMAS", "lightamp"),
            // Vuelo
            new ControlDef("gear", "Tren de aterrizaje", "v_toggle_landing_system", "Gear", "VUELO", "gear"),
            new ControlDef("vtol", "VTOL", "v_vtol_toggle", "Vtol", "VUELO", "vtol"),
            new ControlDef("brake", "Freno espacial", "v_space_brake", "Speed", "VUELO"),
            new ControlDef("decoupled", "Desacoplado", "v_ifcs_vector_decoupling_toggle", "Link", "VUELO", "decoupled", alertWhenOn: true),
            new ControlDef("gsafe", "G-safe", "v_ifcs_toggle_gforce_safety", "Person", "VUELO", "gsafe"),
            new ControlDef("limiter", "Limitador", "v_ifcs_speed_limiter_toggle", "Speed", "VUELO", "limiter"),
            new ControlDef("esp", "ESP", "v_ifcs_toggle_esp", "Sensor", "VUELO", "esp"),
            new ControlDef("precision", "Precisión", "v_auto_precision_mode_toggle", "Altitude", "VUELO"),
            // Modos de operador
            // En 4.x, mantener B cambia entre SCM y NAV (cuántico)
            new ControlDef("quantum", "Cuántico / NAV", "v_master_mode_cycle_long", "Quantum", "MODOS", "nav"),
            new ControlDef("scan", "Escáner", "v_toggle_scan_mode", "Sensor", "MODOS"),
            new ControlDef("missiles", "Misiles", "v_toggle_missile_mode", "Weapon", "MODOS"),
            new ControlDef("industrial", "Minería / Salvamento", "v_cycle_industrial_mode", "Settings", "MODOS"),
            // Puertas y hangar
            new ControlDef("doors", "Puertas", "v_toggle_all_doors", "Doors", "PUERTAS Y HANGAR", "doors"),
            new ControlDef("doorlocks", "Cerrojos", "v_toggle_all_doorlocks", "Doors", "PUERTAS Y HANGAR", "doorlocks"),
            new ControlDef("portlocks", "Anclajes", "v_toggle_all_portlocks", "Link", "PUERTAS Y HANGAR"),
            new ControlDef("atc", "Pedir hangar", "v_atc_request", "Location", "PUERTAS Y HANGAR"),
            new ControlDef("docking", "Acoplamiento", "v_toggle_docking_request", "Link", "PUERTAS Y HANGAR"),
            // Peligro: mantener pulsado
            new ControlDef("jettison", "Soltar carga volátil", "v_jettison_volatile_cargo", "Warning", "PELIGRO", danger: true),
            new ControlDef("eject", "Eyectar", "v_eject", "Person", "PELIGRO", danger: true),
            new ControlDef("selfdestruct", "Autodestrucción", "v_self_destruct", "Skull", "PELIGRO", danger: true),
        };

        /// <summary>Reparto de escudos (teclado numérico en muchos perfiles: 8/2/4/6 y 5 para igualar).</summary>
        public static readonly IReadOnlyList<ControlDef> Shields = new[]
        {
            new ControlDef("sh_front", "Delante", "v_shield_raise_level_forward", "Shield", "ESCUDOS"),
            new ControlDef("sh_back", "Detrás", "v_shield_raise_level_back", "Shield", "ESCUDOS"),
            new ControlDef("sh_left", "Izquierda", "v_shield_raise_level_left", "Shield", "ESCUDOS"),
            new ControlDef("sh_right", "Derecha", "v_shield_raise_level_right", "Shield", "ESCUDOS"),
            new ControlDef("sh_reset", "Igualar", "v_shield_reset_level", "Shield", "ESCUDOS"),
        };

        public static readonly IReadOnlyList<ControlDef> Combat = new[]
        {
            new ControlDef("gimbal", "Gimbal / fijo", "v_weapon_gimbals_state_toggle", "Weapon", "ARMAS"),
            new ControlDef("aimtype", "Tipo de puntería", "v_weapon_aim_type_cycle", "Weapon", "ARMAS"),
            new ControlDef("missilemode", "Modo misiles", "v_toggle_missile_mode", "Weapon", "ARMAS"),
            new ControlDef("moremissiles", "Más misiles", "v_weapon_increase_max_missiles", "Weapon", "ARMAS"),
            new ControlDef("resetmissiles", "Misiles a 1", "v_weapon_reset_max_missiles", "Weapon", "ARMAS"),

            new ControlDef("decoy", "Señuelos", "v_weapon_countermeasure_decoy_launch", "Countermeasure", "DEFENSA"),
            new ControlDef("noise", "Ruido", "v_weapon_countermeasure_noise_launch", "Countermeasure", "DEFENSA"),
            new ControlDef("ping", "Ping radar", "v_invoke_ping", "Sensor", "DEFENSA"),

            new ControlDef("tgt_attacker", "Atacante", "v_target_cycle_attacker_fwd", "Crime", "OBJETIVOS"),
            new ControlDef("tgt_hostile", "Hostil", "v_target_cycle_hostile_fwd", "Warning", "OBJETIVOS"),
            new ControlDef("tgt_friendly", "Aliado", "v_target_cycle_friendly_fwd", "Person", "OBJETIVOS"),
            new ControlDef("tgt_all", "Todos", "v_target_cycle_all_fwd", "Sensor", "OBJETIVOS"),
            new ControlDef("tgt_sub", "Subcomponente", "v_target_cycle_subitem_fwd", "Settings", "OBJETIVOS"),
            new ControlDef("tgt_unpin", "Quitar marcas", "v_target_remove_all_pins", "Link", "OBJETIVOS"),

            new ControlDef("t_gyro", "Giroscopio", "turret_gyromode", "Gravity", "TORRETA"),
            new ControlDef("t_recenter", "Centrar", "turret_recenter", "Altitude", "TORRETA"),
            new ControlDef("t_mouse", "Modo ratón", "turret_toggle_mouse_mode", "Settings", "TORRETA"),
            new ControlDef("t_position", "Cambiar posición", "turret_change_position", "Location", "TORRETA"),
            new ControlDef("t_exit", "Salir de torreta", "turret_remote_exit", "Person", "TORRETA"),
        };

        public static readonly IReadOnlyList<ControlDef> OnFoot = new[]
        {
            new ControlDef("helmet", "Casco", "toggleEquipHelmet", "Oxygen", "EQUIPO"),
            new ControlDef("flashlight", "Linterna", "toggle_flashlight", "Lights", "EQUIPO"),
            new ControlDef("lower", "Bajar arma", "toggle_lowered", "Weapon", "EQUIPO"),
            new ControlDef("holster", "Enfundar", "holster", "Weapon", "EQUIPO"),
            new ControlDef("visor", "Limpiar visor", "visor_wipe", "Sensor", "EQUIPO"),
            new ControlDef("mobi", "mobiGlas", "mobiglas", "Tablet", "EQUIPO"),
            new ControlDef("third", "Tercera persona", "thirdperson", "Person", "EQUIPO"),

            new ControlDef("e_wave", "Saludar", "chat:/wave", "Person", "EMOTES"),
            new ControlDef("e_salute", "Saludo militar", "chat:/salute", "Person", "EMOTES"),
            new ControlDef("e_point", "Señalar", "chat:/point", "Location", "EMOTES"),
            new ControlDef("e_come", "Ven", "chat:/come", "Person", "EMOTES"),
            new ControlDef("e_wait", "Espera", "chat:/wait", "Clock", "EMOTES"),
            new ControlDef("e_yes", "Sí", "chat:/yes", "Person", "EMOTES"),
            new ControlDef("e_no", "No", "chat:/no", "Person", "EMOTES"),
            new ControlDef("e_clap", "Aplaudir", "chat:/clap", "Person", "EMOTES"),
            new ControlDef("e_cheer", "Celebrar", "chat:/cheer", "Person", "EMOTES"),
            new ControlDef("e_laugh", "Reír", "chat:/laugh", "Person", "EMOTES"),
            new ControlDef("e_sit", "Sentarse", "chat:/sit", "Person", "EMOTES"),
            new ControlDef("e_dance", "Bailar", "chat:/dance", "Person", "EMOTES"),
        };

        public static readonly IReadOnlyList<ControlDef> Tools = new[]
        {
            new ControlDef("industrial2", "Minería / Salvamento", "v_cycle_industrial_mode", "Settings", "MINERÍA Y SALVAMENTO"),
            new ControlDef("cons1", "Consumible 1", "v_mining_use_consumable1", "Boost", "MINERÍA Y SALVAMENTO"),
            new ControlDef("cons2", "Consumible 2", "v_mining_use_consumable2", "Boost", "MINERÍA Y SALVAMENTO"),
            new ControlDef("cons3", "Consumible 3", "v_mining_use_consumable3", "Boost", "MINERÍA Y SALVAMENTO"),
            new ControlDef("sgimbal", "Gimbal de salvamento", "v_salvage_toggle_gimbal_mode", "Link", "MINERÍA Y SALVAMENTO"),
            new ControlDef("sgimbal0", "Centrar cabezales", "v_salvage_reset_gimbal", "Altitude", "MINERÍA Y SALVAMENTO"),
            new ControlDef("refuel", "Modo repostaje", "v_toggle_refuel_mode", "Fuel", "MINERÍA Y SALVAMENTO"),

            new ControlDef("starmap", "Mapa estelar", "v_starmap", "Map", "PANTALLAS"),
            new ControlDef("mobi2", "mobiGlas", "mobiglas", "Tablet", "PANTALLAS"),
            new ControlDef("objectives", "Objetivos", "objectives", "Mission", "PANTALLAS"),
            new ControlDef("contacts", "Contactos", "toggle_contact", "Person", "PANTALLAS"),
            new ControlDef("cinema", "Cámara de cine", "cam_toggle_cinematic", "Map", "PANTALLAS"),

            new ControlDef("accept", "Aceptar aviso", "ui_notification_accept", "Mission", "COMUNICACIÓN"),
            new ControlDef("decline", "Rechazar aviso", "ui_notification_decline", "Warning", "COMUNICACIÓN"),
            new ControlDef("chat2", "Chat", "toggle_chat", "Server", "COMUNICACIÓN"),
            new ControlDef("trackir", "Recentrar TrackIR", "headtrack_recenter_device", "Altitude", "COMUNICACIÓN"),
        };

        /// <summary>Páginas del panel (la barra fija y la columna de sistemas/escudos quedan fuera).</summary>
        public static readonly IReadOnlyList<(string id, string title, IReadOnlyList<ControlDef> controls)> Pages = new[]
        {
            ("vuelo", "VUELO", Flight),
            ("combate", "COMBATE", Combat),
            ("apie", "A PIE", OnFoot),
            ("herramientas", "HERRAMIENTAS", Tools),
        };

        public static IEnumerable<ControlDef> All()
        {
            foreach (var c in Bar) yield return c;
            foreach (var c in Flight) yield return c;
            foreach (var c in Shields) yield return c;
            foreach (var c in Combat) yield return c;
            foreach (var c in OnFoot) yield return c;
            foreach (var c in Tools) yield return c;
        }

        /// <summary>Estado del botón según el último snapshot (sin nave: no se sabe).</summary>
        public static ControlState StateOf(string key, VehicleTelemetry v)
        {
            if (key == null) return ControlState.None;
            var f = v?.Flight;
            var s = f?.Settings;
            var p = v?.Power;
            switch (key)
            {
                case "power": return p == null ? ControlState.None : On(p.Powerplants);
                case "engines": return p == null ? ControlState.None : On(p.Engines);
                case "shields": return p == null ? ControlState.None : On(p.ShieldGenerators);
                case "weapons": return p == null ? ControlState.None : On(p.Weapons);
                case "lights": return v == null ? ControlState.None : On(v.LightsEnabled);
                case "lightamp": return s == null ? ControlState.None : On(s.LightAmplification);
                case "gear": return Deploy(f?.State?.Gear, f != null);
                case "vtol": return Deploy(f?.State?.Vtol, f != null);
                case "decoupled": return s == null ? ControlState.None : Avail(s.Coupled, invert: true);
                case "gsafe": return s == null ? ControlState.None : Avail(s.GSafe);
                case "limiter": return s == null ? ControlState.None : Avail(s.SpeedLimiter);
                case "esp": return s == null ? ControlState.None : Avail(s.Esp);
                // Modo maestro (5.0); en 4.10 no llega y queda sin estado
                case "nav":
                    var mm = v?.MasterMode?.Mode ?? VehicleMasterMode.Unknown;
                    return mm == VehicleMasterMode.Unknown ? ControlState.None : On(mm == VehicleMasterMode.Navigation);
                case "doors":
                    return v?.Doors == null ? ControlState.None
                        : v.Doors.Open == DoorOpenState.Opened ? ControlState.On
                        : v.Doors.Open == DoorOpenState.Closed ? ControlState.Off : ControlState.None;
                case "doorlocks":
                    return v?.Doors == null ? ControlState.None
                        : v.Doors.Lock == DoorLockState.Locked ? ControlState.On
                        : v.Doors.Lock == DoorLockState.Unlocked ? ControlState.Off : ControlState.None;
            }
            return ControlState.None;
        }

        private static ControlState On(bool b) => b ? ControlState.On : ControlState.Off;

        private static ControlState Avail(Availability a, bool invert = false)
        {
            if (!a.Enabled) return ControlState.NotAvailable;
            return (a.Active ^ invert) ? ControlState.On : ControlState.Off;
        }

        private static ControlState Deploy(DeploymentState? d, bool haveFlight)
        {
            if (!haveFlight) return ControlState.None;
            if (d == null) return ControlState.NotAvailable; // la nave no lo tiene
            return d.Value switch
            {
                DeploymentState.Deployed => ControlState.On,
                DeploymentState.Retracted => ControlState.Off,
                DeploymentState.Deploying or DeploymentState.Retracting => ControlState.Moving,
                _ => ControlState.None,
            };
        }
    }
}
