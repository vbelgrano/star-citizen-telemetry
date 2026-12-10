using System;
using System.Collections.Generic;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.Live;
using SCTelemetry.Telemetry.State;
using UnityEngine;

namespace SCTelemetry.Core
{
    /// <summary>
    /// Avisos sonoros suaves a partir de <see cref="TelemetryHub.Alerts"/> (mismos umbrales que los colores) y de algunos
    /// eventos (llegada cuántica, contrato completado, muerte). No son alarmas: suenan al aparecer o empeorar y después
    /// a intervalos (ver <see cref="AlertSoundScheduler"/>). Los tonos se generan por código, sin ficheros de audio.
    /// El TelemetryHub añade este componente automáticamente.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class TelemetryAudioAlerts : MonoBehaviour
    {
        // Volumen, categorías y activado se configuran en la pestaña AJUSTES (TelemetryHub.Settings).

        public static TelemetryAudioAlerts Instance { get; private set; }

        private readonly AlertSoundScheduler _scheduler = new AlertSoundScheduler();
        private readonly Dictionary<AlertSound, AudioClip> _clips = new Dictionary<AlertSound, AudioClip>();
        private AudioSource _source;
        private TelemetryHub _hub;
        private float _nextCheck;
        private readonly List<IDisposable> _subs = new List<IDisposable>();

        private UserSettings Settings => (_hub != null ? _hub : TelemetryHub.Instance)?.Settings;

        /// <summary>Silenciado (botón de la barra superior). Se guarda en los ajustes del usuario.</summary>
        public bool Muted
        {
            get => Settings != null && !Settings.soundEnabled;
            set
            {
                var s = Settings;
                if (s == null) return;
                s.soundEnabled = !value;
                (_hub != null ? _hub : TelemetryHub.Instance)?.SaveSettings();
            }
        }

        private void Awake()
        {
            Instance = this;
            _source = GetComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.ignoreListenerPause = true;

            foreach (AlertSound s in Enum.GetValues(typeof(AlertSound)))
                if (s != AlertSound.None) _clips[s] = ToneLibrary.Create(s);

            // Sin AudioListener en la escena no se oiría nada.
            if (FindAnyObjectByType<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
        }

        private void Start()
        {
            _hub = TelemetryHub.Instance;
            if (_hub == null) return;
            _subs.Add(_hub.Bus.Subscribe<QuantumArrivedEvent>(e => PlayEvent(e, AlertSound.Chime)));
            _subs.Add(_hub.Bus.Subscribe<HudNotificationEvent>(e =>
            {
                var kind = NotificationClassifier.Classify(e.Title, out _);
                if (kind == NotificationKind.ContractComplete) PlayEvent(e, AlertSound.Success);
                // Salir de una zona de armisticio = pasas a estar expuesto (importante en Pyro).
                else if (kind == NotificationKind.ArmisticeLeave) PlayEvent(e, AlertSound.Falling);
            }));
            _subs.Add(_hub.Bus.Subscribe<LiveGameEvent>(e =>
            {
                if (e.Kind == LiveGameEventKind.ActorDead || e.Kind == LiveGameEventKind.ActorDowned) PlayEvent(e, AlertSound.Low);
            }));
        }

        private void OnDestroy()
        {
            foreach (var s in _subs) s.Dispose();
            _subs.Clear();
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (_hub == null || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.25f;
            ApplySettings();
            var (sound, _) = _scheduler.Update(_hub.Alerts, Time.unscaledTimeAsDouble);
            Play(sound);
        }

        private void ApplySettings()
        {
            var s = Settings;
            if (s == null) return;
            _scheduler.Enabled = s.soundEnabled;
            Mute(AlertSoundScheduler.CatAltitude, !s.soundAltitude);
            Mute(AlertSoundScheduler.CatFuel, !s.soundFuel);
            Mute(AlertSoundScheduler.CatShip, !s.soundShip);
            Mute(AlertSoundScheduler.CatAnnunciators, !s.soundAnnunciators);
            Mute(AlertSoundScheduler.CatVitals, !s.soundVitals);
            Mute(AlertSoundScheduler.CatEvents, !s.soundEvents);
        }

        private void Mute(string cat, bool muted)
        {
            if (muted) _scheduler.MutedCategories.Add(cat);
            else _scheduler.MutedCategories.Remove(cat);
        }

        private void PlayEvent(TelemetryEvent e, AlertSound sound)
        {
            if (e.IsCatchUp) return; // nada de sonidos por el histórico leído al arrancar
            ApplySettings();
            if (_scheduler.TryEvent(Time.unscaledTimeAsDouble)) Play(sound);
        }

        /// <summary>Reproduce un sonido de prueba (desde la interfaz o el inspector).</summary>
        public void Preview(AlertSound sound) => Play(sound, force: true);

        // Clic derecho en el componente (en Play) para escuchar cada sonido.
        [ContextMenu("Probar: suave (altura baja, aviso)")] private void P1() => Preview(AlertSound.Soft);
        [ContextMenu("Probar: doble (altura muy baja)")] private void P2() => Preview(AlertSound.Double);
        [ContextMenu("Probar: descendente (combustible, constantes)")] private void P3() => Preview(AlertSound.Falling);
        [ContextMenu("Probar: crítico (testigo grave)")] private void P4() => Preview(AlertSound.Critical);
        [ContextMenu("Probar: grave (impacto, muerte)")] private void P5() => Preview(AlertSound.Low);
        [ContextMenu("Probar: campana (llegada cuántica)")] private void P6() => Preview(AlertSound.Chime);
        [ContextMenu("Probar: éxito (contrato completado)")] private void P7() => Preview(AlertSound.Success);
        [ContextMenu("Probar: peligro (radar)")] private void P8() => Preview(AlertSound.Danger);
        [ContextMenu("Probar: misil")] private void P9() => Preview(AlertSound.Missile);

        private AudioClip _clickOk, _clickFail;

        /// <summary>
        /// Bip corto al pulsar un botón de Mandos (aceptado / rechazado). Respeta el silencio general y el ajuste de
        /// sonido de botones; va más bajo que los avisos.
        /// </summary>
        public void PlayClick(bool ok)
        {
            var s = Settings;
            if (s == null || !s.soundEnabled || !s.soundButtons) return;
            if (_clickOk == null) _clickOk = ToneLibrary.CreateBlip(1320f, 0.045f, "sct-click");
            if (_clickFail == null) _clickFail = ToneLibrary.CreateBlip(330f, 0.12f, "sct-click-fail");
            _source.PlayOneShot(ok ? _clickOk : _clickFail, s.volume * 0.45f);
        }

        private void Play(AlertSound sound, bool force = false)
        {
            var s = Settings;
            if (sound == AlertSound.None || (!force && (s == null || !s.soundEnabled))) return;
            if (_clips.TryGetValue(sound, out var clip)) _source.PlayOneShot(clip, s?.volume ?? 0.5f);
        }
    }

    /// <summary>Tonos generados por código: senoides con un armónico suave y envolvente corta (sin clics).</summary>
    public static class ToneLibrary
    {
        private const int Rate = 44100;

        /// <summary>
        /// Sirena de peligro: tres barridos ascendentes (520 → 1040 Hz) con armónicos impares, que suenan ásperos y se
        /// distinguen de cualquier pitido de aviso.
        /// </summary>
        private static AudioClip CreateDanger()
        {
            const int sweeps = 3;
            const float dur = 0.24f, gap = 0.05f, from = 520f, to = 1040f;
            var data = new float[Mathf.CeilToInt((sweeps * (dur + gap) + 0.05f) * Rate)];
            for (int s = 0; s < sweeps; s++)
            {
                int start = Mathf.RoundToInt(s * (dur + gap) * Rate);
                int len = Mathf.RoundToInt(dur * Rate);
                double phase = 0;
                for (int i = 0; i < len && start + i < data.Length; i++)
                {
                    float t = i / (float)Rate;
                    phase += 2 * Mathf.PI * Mathf.Lerp(from, to, t / dur) / Rate;
                    float p = (float)phase;
                    float w = Mathf.Sin(p) + 0.45f * Mathf.Sin(3 * p) + 0.22f * Mathf.Sin(5 * p);
                    data[start + i] = 0.5f * Envelope(t, dur) * w;
                }
            }
            var clip = AudioClip.Create("sct-" + AlertSound.Danger, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Alarma de misil: ráfaga de ocho pitidos agudos y muy rápidos, como un aviso de lanzamiento. No se parece a
        /// la sirena del radar (barridos largos).
        /// </summary>
        private static AudioClip CreateMissile()
        {
            const int beeps = 8;
            const float dur = 0.045f, gap = 0.035f, freq = 1850f;
            var data = new float[Mathf.CeilToInt((beeps * (dur + gap) + 0.05f) * Rate)];
            for (int b = 0; b < beeps; b++)
            {
                int start = Mathf.RoundToInt(b * (dur + gap) * Rate);
                int len = Mathf.RoundToInt(dur * Rate);
                for (int i = 0; i < len && start + i < data.Length; i++)
                {
                    float t = i / (float)Rate;
                    float p = 2 * Mathf.PI * freq * t;
                    data[start + i] = 0.5f * Envelope(t, dur) * (Mathf.Sin(p) + 0.35f * Mathf.Sin(3 * p));
                }
            }
            var clip = AudioClip.Create("sct-" + AlertSound.Missile, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static AudioClip Create(AlertSound sound)
        {
            if (sound == AlertSound.Danger) return CreateDanger();
            if (sound == AlertSound.Missile) return CreateMissile();

            var notes = sound switch
            {
                AlertSound.Soft => new[] { (880f, 0.11f, 0f) },
                AlertSound.Double => new[] { (880f, 0.09f, 0f), (880f, 0.09f, 0.07f) },
                // Dos notas graves con armónicos: el oído oye el tono grave aunque el altavoz pequeño no reproduzca
                // bien la fundamental (un 330 Hz puro casi no se oía en portátiles y tablets).
                AlertSound.Low => new[] { (392f, 0.16f, 0f), (294f, 0.30f, 0.02f) },
                AlertSound.Falling => new[] { (880f, 0.10f, 0f), (660f, 0.10f, 0.02f), (440f, 0.14f, 0.02f) },
                AlertSound.Critical => new[] { (1000f, 0.09f, 0f), (750f, 0.09f, 0.02f), (1000f, 0.09f, 0.02f), (750f, 0.09f, 0.02f) },
                AlertSound.Chime => new[] { (660f, 0.14f, 0f), (990f, 0.30f, 0.01f) },
                AlertSound.Success => new[] { (523f, 0.11f, 0f), (659f, 0.11f, 0.01f), (784f, 0.28f, 0.01f) },
                _ => new[] { (880f, 0.1f, 0f) },
            };

            float total = 0;
            foreach (var (_, dur, gap) in notes) total += gap + dur;
            total += 0.05f;
            var data = new float[Mathf.CeilToInt(total * Rate)];

            bool rich = sound == AlertSound.Low;
            float t0 = 0;
            foreach (var (freq, dur, gap) in notes)
            {
                t0 += gap;
                int start = Mathf.RoundToInt(t0 * Rate);
                int len = Mathf.RoundToInt(dur * Rate);
                for (int i = 0; i < len && start + i < data.Length; i++)
                {
                    float t = i / (float)Rate;
                    float env = Envelope(t, dur);
                    float w = Mathf.Sin(2 * Mathf.PI * freq * t) + 0.22f * Mathf.Sin(4 * Mathf.PI * freq * t);
                    if (rich)
                        w = (Mathf.Sin(2 * Mathf.PI * freq * t) + 0.65f * Mathf.Sin(4 * Mathf.PI * freq * t) +
                             0.4f * Mathf.Sin(6 * Mathf.PI * freq * t) + 0.18f * Mathf.Sin(8 * Mathf.PI * freq * t)) * 0.75f;
                    data[start + i] += (rich ? 0.42f : 0.32f) * env * w;
                }
                t0 += dur;
            }

            var clip = AudioClip.Create("sct-" + sound, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Bip corto de interfaz (senoide con envolvente rápida, sin clics).</summary>
        public static AudioClip CreateBlip(float freq, float dur, string name)
        {
            var data = new float[Mathf.CeilToInt((dur + 0.01f) * Rate)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                if (t > dur) break;
                float attack = Mathf.Min(1f, t / 0.003f), release = Mathf.Clamp01((dur - t) / (dur * 0.6f));
                data[i] = 0.6f * attack * release * (Mathf.Sin(2 * Mathf.PI * freq * t) + 0.2f * Mathf.Sin(4 * Mathf.PI * freq * t));
            }
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static float Envelope(float t, float dur)
        {
            const float attack = 0.006f;
            float release = Mathf.Min(0.06f, dur * 0.5f);
            if (t < attack) return t / attack;
            if (t > dur - release) return Mathf.Clamp01((dur - t) / release);
            return 1f;
        }
    }
}
