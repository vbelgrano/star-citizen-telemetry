using System;
using SCTelemetry.Core;
using SCTelemetry.Telemetry.State;
using UnityEngine;
using SCTelemetry.Telemetry.Localization;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>Pestaña AJUSTES: umbrales de aviso, sonido y unidades. Los cambios se aplican al momento y se guardan.</summary>
    public sealed partial class DashboardController
    {
        private VisualElement _ajSound, _ajFlight, _ajVitals;
        private bool _settingsBuilt;

        /// <summary>Aviso de proyecto no oficial (también en el README).</summary>
        public const string Disclaimer =
            "Proyecto de fans no oficial, no afiliado con el grupo de empresas Cloud Imperium. " +
            "Star Citizen® es una marca registrada de Cloud Imperium Rights LLC.";
        private float _saveAt = -1;

        private void BuildSettings()
        {
            _ajSound = _root.Q("aj-sound");
            _ajFlight = _root.Q("aj-flight");
            _ajVitals = _root.Q("aj-vitals");
            _settingsBuilt = false;
            EnsureSettingsBuilt();
        }

        /// <summary>Se construye cuando el Hub ya existe (los controles leen sus ajustes).</summary>
        private void EnsureSettingsBuilt()
        {
            if (_settingsBuilt || _ajSound == null) return;
            var hub = _hub ?? TelemetryHub.Instance;
            if (hub == null) return;
            _settingsBuilt = true;
            var s = hub.Settings;
            var t = s.thresholds;

            foreach (var c in new[] { _ajSound, _ajFlight, _ajVitals })
                while (c.childCount > 1) c.RemoveAt(1); // conservar el título

            // ── Sonido y unidades ──
            var sound = Ui.Scroll(_ajSound);
            Section(sound, "IDIOMA");
            var langs = Ui.Box(sound, "chips");
            foreach (var (code, name) in new[] { ("es", "Español"), ("en", "English") })
            {
                var chip = new Chip(langs, name);
                chip.Element.AddToClassList("filter");
                chip.SetOn(Loc.Parse(s.language) == Loc.Parse(code));
                chip.Element.RegisterCallback<ClickEvent>(_ =>
                {
                    if (Loc.Parse(s.language) == Loc.Parse(code)) return;
                    s.language = code;
                    MarkSettingsDirty();
                    Loc.Language = Loc.Parse(code); // el dashboard se reconstruye en el siguiente frame
                });
            }
            Toggle(sound, "Avisos sonoros activados", () => s.soundEnabled, v => s.soundEnabled = v);
            Slider(sound, "Volumen", 0, 100, () => s.volume * 100, v => s.volume = v / 100f, "%", 0);
            Section(sound, "QUÉ SUENA");
            Toggle(sound, "Altura sobre el suelo", () => s.soundAltitude, v => s.soundAltitude = v);
            Toggle(sound, "Combustible", () => s.soundFuel, v => s.soundFuel = v);
            Toggle(sound, "Nave (G, boost, casco, escudos)", () => s.soundShip, v => s.soundShip = v);
            Toggle(sound, "Testigos de cabina (misil, impacto...)", () => s.soundAnnunciators, v => s.soundAnnunciators = v);
            Toggle(sound, "Constantes del personaje", () => s.soundVitals, v => s.soundVitals = v);
            Toggle(sound, "Eventos (llegada cuántica, contrato, muerte)", () => s.soundEvents, v => s.soundEvents = v);
            Toggle(sound, "Bip al pulsar los botones de Mandos", () => s.soundButtons, v => s.soundButtons = v);
            Section(sound, "PROBAR SONIDOS");
            var tests = Ui.Box(sound, "chips");
            foreach (var (label, snd) in new[]
                     {
                         ("Suave", AlertSound.Soft), ("Doble", AlertSound.Double), ("Descendente", AlertSound.Falling),
                         ("Crítico", AlertSound.Critical), ("Tono grave", AlertSound.Low), ("Campana", AlertSound.Chime), ("Éxito", AlertSound.Success),
                     })
            {
                var b = new Button(() => TelemetryAudioAlerts.Instance?.Preview(snd)) { text = Loc.T(label) };
                b.AddToClassList("btn");
                b.AddToClassList("btn-small");
                tests.Add(b);
            }
            Section(sound, "UNIDADES");
            Toggle(sound, "Altitudes en pies (en lugar de metros)", () => s.altitudeInFeet, v =>
            {
                s.altitudeInFeet = v;
                _settingsBuilt = false; // reconstruir para mostrar los umbrales de altura en la unidad nueva
            });
            Toggle(sound, "Velocidad en km/h (en lugar de m/s)", () => s.speedInKmh, v => s.speedInKmh = v);
            Toggle(sound, "Naves en 2D (imagen en lugar de 3D)", () => s.shipsAsImage, v => s.shipsAsImage = v);
            Toggle(sound, "Paleta para daltonismo (azul, amarillo y naranja)", () => s.colorBlindPalette, v => s.colorBlindPalette = v);
            Slider(sound, "Tamaño de la interfaz", 60, 160, () => s.uiScale * 100, v => s.uiScale = Mathf.Round(v / 5f) * 5f / 100f, "%", 0);
            if (hub.Role != TelemetryRole.Remote) BuildGameFolderSettings(sound, hub);
            if (hub.Role == TelemetryRole.Host) BuildTabletSettings(sound, hub);
            if (hub.Role != TelemetryRole.Remote) BuildOverlaySettings(sound, hub);

            Section(sound, "");
            var reset = new Button(() =>
            {
                hub.ResetSettings();
                _settingsBuilt = false;
            }) { text = Loc.T("Restaurar valores por defecto") };
            reset.AddToClassList("btn");
            sound.Add(reset);

            Section(sound, "ACERCA DE");
            Ui.Label(sound, "about-text", $"SC Telemetry {Application.version}");
            Ui.Label(sound, "about-text", Disclaimer);
            var path = Ui.Label(sound, "list-sub", "Se guardan en: " + UserSettings.FilePath);
            path.style.whiteSpace = WhiteSpace.Normal;

            // ── Vuelo y nave ──
            var fl = Ui.Scroll(_ajFlight);
            bool ft = s.altitudeInFeet;
            string altUnit = ft ? "ft" : "m";
            float altMax = ft ? 1000 : 300;
            Section(fl, "ALTURA SOBRE EL SUELO (0 = desactivado)");
            Slider(fl, "Aviso por debajo de", 0, altMax, () => Alt(t.LowAltitudeWarn, ft), v => t.LowAltitudeWarn = AltBack(v, ft), altUnit, 0);
            Slider(fl, "Crítico por debajo de", 0, altMax, () => Alt(t.LowAltitudeCrit, ft), v => t.LowAltitudeCrit = AltBack(v, ft), altUnit, 0);
            Section(fl, "COMBUSTIBLE");
            Pair(fl, "Hidrógeno", () => t.HydrogenWarn, v => t.HydrogenWarn = v, () => t.HydrogenCrit, v => t.HydrogenCrit = v);
            Pair(fl, "Combustible cuántico", () => t.QuantumWarn, v => t.QuantumWarn = v, () => t.QuantumCrit, v => t.QuantumCrit = v);
            Slider(fl, "Autonomía: aviso por debajo de", 0, 60, () => t.FuelMinutesWarn, v => t.FuelMinutesWarn = v, "min", 0);
            Slider(fl, "Autonomía: crítico por debajo de", 0, 60, () => t.FuelMinutesCrit, v => t.FuelMinutesCrit = v, "min", 0);
            Section(fl, "NAVE");
            Slider(fl, "Fuerza G: aviso (% del máximo)", 0, 100, () => t.GWarn * 100, v => t.GWarn = v / 100f, "%", 0);
            Slider(fl, "Fuerza G: crítico (% del máximo)", 0, 100, () => t.GCrit * 100, v => t.GCrit = v / 100f, "%", 0);
            Pair(fl, "Boost (reservas)", () => t.BoostWarn, v => t.BoostWarn = v, () => t.BoostCrit, v => t.BoostCrit = v);
            Pair(fl, "Casco (5.0)", () => t.HullWarn, v => t.HullWarn = v, () => t.HullCrit, v => t.HullCrit = v);
            Pair(fl, "Escudos (5.0)", () => t.ShieldsWarn, v => t.ShieldsWarn = v, () => t.ShieldsCrit, v => t.ShieldsCrit = v);
            Section(fl, "SISTEMAS APAGADOS EN VUELO");
            Toggle(fl, "Planta de energía (crítico)", () => t.PowerPlantOffAlert, v => t.PowerPlantOffAlert = v);
            Toggle(fl, "Soporte vital", () => t.LifeSupportOffAlert, v => t.LifeSupportOffAlert = v);
            Toggle(fl, "Escudos", () => t.ShieldsOffAlert, v => t.ShieldsOffAlert = v);
            Toggle(fl, "Refrigeración", () => t.CoolingOffAlert, v => t.CoolingOffAlert = v);
            Toggle(fl, "Motores (solo color)", () => t.EnginesOffWarn, v => t.EnginesOffWarn = v);
            Toggle(fl, "Sensores (solo color)", () => t.SensorsOffWarn, v => t.SensorsOffWarn = v);

            // ── Personaje ──
            var vi = Ui.Scroll(_ajVitals);
            Section(vi, "CONSTANTES (aviso / crítico por debajo de)");
            Pair(vi, "Salud", () => t.HealthWarn, v => t.HealthWarn = v, () => t.HealthCrit, v => t.HealthCrit = v);
            Pair(vi, "Oxígeno", () => t.OxygenWarn, v => t.OxygenWarn = v, () => t.OxygenCrit, v => t.OxygenCrit = v);
            Pair(vi, "Saciedad", () => t.HungerWarn, v => t.HungerWarn = v, () => t.HungerCrit, v => t.HungerCrit = v);
            Pair(vi, "Hidratación", () => t.ThirstWarn, v => t.ThirstWarn = v, () => t.ThirstCrit, v => t.ThirstCrit = v);
            Section(vi, "TEMPERATURA CORPORAL (°C)");
            Slider(vi, "Aviso por debajo de", 30, 37, () => t.BodyTempLowWarn, v => t.BodyTempLowWarn = v, "°C", 1);
            Slider(vi, "Aviso por encima de", 37, 42, () => t.BodyTempHighWarn, v => t.BodyTempHighWarn = v, "°C", 1);
            Slider(vi, "Crítico por debajo de", 28, 36, () => t.BodyTempLowCrit, v => t.BodyTempLowCrit = v, "°C", 1);
            Slider(vi, "Crítico por encima de", 38, 44, () => t.BodyTempHighCrit, v => t.BodyTempHighCrit = v, "°C", 1);
            Section(vi, "PULSO");
            Slider(vi, "Aviso por encima de", 80, 200, () => t.HeartRateWarn, v => t.HeartRateWarn = v, "ppm", 0);
            Slider(vi, "Crítico por encima de", 80, 220, () => t.HeartRateCrit, v => t.HeartRateCrit = v, "ppm", 0);
        }

        private static float Alt(float meters, bool feet) => feet ? UserSettings.MetersToFeet(meters) : meters;
        private static float AltBack(float v, bool feet) => feet ? UserSettings.FeetToMeters(v) : v;

        // ── Controles ──

        private void MarkSettingsDirty() => _saveAt = Time.unscaledTime + 0.5f;

        private void SaveSettingsIfDirty()
        {
            if (!_settingsBuilt) EnsureSettingsBuilt();
            if (_saveAt < 0 || Time.unscaledTime < _saveAt) return;
            _saveAt = -1;
            (_hub ?? TelemetryHub.Instance)?.SaveSettings();
        }

        private static void Section(VisualElement parent, string text)
        {
            var l = Ui.Label(parent, "section-label settings-section", text);
            if (string.IsNullOrEmpty(text)) l.style.height = 6;
        }

        /// <summary>PC: dónde está el juego (Game.log). Vacío = detectar (Windows en varias unidades, Wine/Lutris en Linux).</summary>
        private void BuildGameFolderSettings(VisualElement parent, TelemetryHub hub)
        {
            var s = hub.Settings;
            Section(parent, "CARPETA DEL JUEGO");
            string log = hub.ResolvedGameLog;
            Ui.Label(parent, log != null ? "about-text" : "about-text warn-text",
                log != null ? $"Game.log: {log}" : $"No se encuentra Game.log en: {hub.EffectiveGamePath}");
            var field = new TextField(Loc.T("Ruta")) { isDelayed = true, value = s.gamePath ?? "" };
            field.AddToClassList("form-field");
            field.RegisterValueChangedCallback(e =>
            {
                s.gamePath = (e.newValue ?? "").Trim().Trim('"');
                MarkSettingsDirty();
                hub.ApplyGamePath();
                _settingsBuilt = false;
            });
            parent.Add(field);
            var auto = new Button(() =>
            {
                s.gamePath = "";
                MarkSettingsDirty();
                hub.ApplyGamePath();
                _settingsBuilt = false;
            }) { text = Loc.T("Detectar automáticamente") };
            auto.AddToClassList("btn");
            auto.AddToClassList("btn-small");
            parent.Add(auto);
            Ui.Label(parent, "about-text", "Vale la carpeta StarCitizen, la del canal (LIVE, PTU…) o el propio Game.log. En Linux (Wine/Lutris), la que está dentro de drive_c. Pulsa Intro para aplicarla.");
        }

        /// <summary>PC: permitir tablets y su PIN. Cada cambio reinicia el servidor (las tablets vuelven a entrar).</summary>
        private void BuildTabletSettings(VisualElement parent, TelemetryHub hub)
        {
            var s = hub.Settings;
            Section(parent, "TABLETS");
            Toggle(parent, "Permitir conexión de tablets", () => s.tabletsEnabled, v =>
            {
                s.tabletsEnabled = v;
                hub.ApplyTabletSettings();
                _settingsBuilt = false;
            });
            if (!s.tabletsEnabled)
            {
                Ui.Label(parent, "about-text", "El puerto 47621 está cerrado y el PC no se anuncia en la red.");
                return;
            }
            Toggle(parent, "Pedir PIN a las tablets (recomendado)", () => s.tabletPinRequired, v =>
            {
                s.tabletPinRequired = v;
                hub.ApplyTabletSettings();
                _settingsBuilt = false;
            });
            if (s.tabletPinRequired)
            {
                var row = Ui.Box(parent, "inline-row");
                Ui.Label(row, "pin-value", s.tabletPin);
                var regen = new Button(() =>
                {
                    s.tabletPin = SCTelemetry.Relay.RelayAuth.NewPin();
                    MarkSettingsDirty();
                    hub.ApplyTabletSettings();
                    _settingsBuilt = false;
                }) { text = Loc.T("Nuevo PIN") };
                regen.AddToClassList("btn");
                regen.AddToClassList("btn-small");
                row.Add(regen);
                Ui.Label(parent, "about-text", "Escríbelo en la tablet al conectar; se recuerda. El PIN no viaja por la red y tras 5 intentos fallidos se bloquea esa tablet un minuto.");
            }
            else
            {
                Ui.Label(parent, "about-text warn-text", "Sin PIN, cualquier dispositivo de tu red puede ver tus datos (solo lectura).");
            }
        }

        /// <summary>PC: página local para OBS (Fuente → Navegador). Solo escucha en 127.0.0.1.</summary>
        private void BuildOverlaySettings(VisualElement parent, TelemetryHub hub)
        {
            var s = hub.Settings;
            Section(parent, "OVERLAY PARA STREAMERS");
            Toggle(parent, "Overlay para OBS (página local)", () => s.overlayEnabled, v =>
            {
                s.overlayEnabled = v;
                hub.ApplyOverlaySettings();
                _settingsBuilt = false;
            });
            if (!s.overlayEnabled)
            {
                Ui.Label(parent, "about-text", "Desactivado: no se abre ningún puerto.");
                return;
            }
            var url = hub.Overlay != null ? hub.Overlay.Url : $"http://127.0.0.1:{s.overlayPort}/overlay";
            var row = Ui.Box(parent, "inline-row");
            Ui.Label(row, "pin-value", url);
            var copy = new Button(() => GUIUtility.systemCopyBuffer = url) { text = Loc.T("Copiar enlace") };
            copy.AddToClassList("btn");
            copy.AddToClassList("btn-small");
            row.Add(copy);
            Ui.Label(parent, "about-text", "En OBS: Fuente → Navegador, pega el enlace y marca fondo transparente. Solo es accesible desde este PC y no incluye datos personales.");
            Ui.Label(parent, "about-text", "Opciones al final del enlace: ?scale=1.5 y ?items=ship,speed,alt,fuel,qfuel,boost,g,shields,hull,lights,quantum,loc");
            if (hub.Overlay == null)
                Ui.Label(parent, "about-text warn-text", "No se pudo abrir el puerto (¿en uso?). Cambia overlayPort en settings.json.");
        }

        private void Toggle(VisualElement parent, string label, Func<bool> get, Action<bool> set)
        {
            var t = new Toggle(Loc.T(label)) { value = get() };
            t.AddToClassList("setting-toggle");
            t.RegisterValueChangedCallback(e => { set(e.newValue); MarkSettingsDirty(); });
            parent.Add(t);
        }

        private void Slider(VisualElement parent, string label, float min, float max, Func<float> get, Action<float> set, string unit, int decimals)
        {
            var row = Ui.Box(parent, "setting-row");
            Ui.Label(row, "setting-label", label);
            var slider = new Slider(min, max) { value = Mathf.Clamp(get(), min, max) };
            slider.AddToClassList("setting-slider");
            row.Add(slider);
            var value = Ui.Label(row, "setting-value", Fmt(slider.value, decimals, unit));
            slider.RegisterValueChangedCallback(e =>
            {
                float v = (float)Math.Round(e.newValue, decimals);
                set(v);
                value.text = Fmt(v, decimals, unit);
                MarkSettingsDirty();
            });
        }

        /// <summary>Par aviso/crítico en porcentaje (los umbrales se guardan como fracción 0–1).</summary>
        private void Pair(VisualElement parent, string label, Func<float> getWarn, Action<float> setWarn, Func<float> getCrit, Action<float> setCrit)
        {
            Slider(parent, label + ": aviso", 0, 100, () => getWarn() * 100, v => setWarn(v / 100f), "%", 0);
            Slider(parent, label + ": crítico", 0, 100, () => getCrit() * 100, v => setCrit(v / 100f), "%", 0);
        }

        private static string Fmt(float v, int decimals, string unit) =>
            v.ToString(decimals == 0 ? "0" : "0.0", Es) + (string.IsNullOrEmpty(unit) ? "" : " " + unit);
    }
}
