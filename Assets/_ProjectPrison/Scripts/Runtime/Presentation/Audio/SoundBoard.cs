using System.Collections.Generic;
using ProjectPrison.Domain.Match;
using ProjectPrison.Infrastructure.Networking;
using ProjectPrison.World;
using UnityEngine;

namespace ProjectPrison.Presentation.Audio
{
    /// <summary>
    /// First sound effects (AUD-01), synthesised at startup, no third-party audio files: spatial footsteps for every
    /// figure (identical for NPCs and humans), door clunks, hits, alarm siren, announcement chime and the execution
    /// zap. No continuous background music during regular play.
    /// </summary>
    public sealed class SoundBoard : MonoBehaviour
    {
        private const int Rate = 44100;

        private AudioClip _step, _door, _hit, _knockout, _siren, _chime, _zap;
        private AudioSource _ui;
        private AudioSource _sirenSource;
        private readonly Dictionary<ActorNet, float> _stepTimers = new Dictionary<ActorNet, float>();
        private readonly Dictionary<ActorNet, Vector3> _lastPositions = new Dictionary<ActorNet, Vector3>();
        private readonly Dictionary<DoorNet, bool> _doorStates = new Dictionary<DoorNet, bool>();
        private MatchPhase _lastPhase;
        private NetSession _session;
        private string _lastNotice;

        private void Awake()
        {
            var rng = new System.Random(5);
            _step = Make("step", 0.07f, t => Noise(rng) * Mathf.Exp(-t * 60f) * 0.5f);
            _door = Make("door", 0.35f, t => (Mathf.Sin(t * 2f * Mathf.PI * 70f) * 0.8f + Noise(rng) * 0.3f) * Mathf.Exp(-t * 12f));
            _hit = Make("hit", 0.18f, t => (Mathf.Sin(t * 2f * Mathf.PI * 120f * (1f - t * 2f)) + Noise(rng) * 0.6f) * Mathf.Exp(-t * 22f) * 0.8f);
            _knockout = Make("ko", 0.6f, t => Mathf.Sin(t * 2f * Mathf.PI * (900f - 1300f * t)) * Mathf.Exp(-t * 4f) * 0.4f);
            _siren = Make("siren", 1.2f, t => Mathf.Sign(Mathf.Sin(t * 2f * Mathf.PI * (600f + 300f * Mathf.Sin(t * Mathf.PI * 2f / 1.2f)))) * 0.18f);
            _chime = Make("chime", 0.9f, t => (Mathf.Sin(t * 2f * Mathf.PI * (t < 0.4f ? 660f : 520f))) * Mathf.Exp(-(t % 0.45f) * 6f) * 0.35f);
            _zap = Make("zap", 1.4f, t => (Noise(rng) * 0.7f + Mathf.Sign(Mathf.Sin(t * 2f * Mathf.PI * 95f)) * 0.4f) * (0.6f + 0.4f * Mathf.Sin(t * 60f)) * Mathf.Clamp01(1.4f - t) * 0.45f);

            _ui = gameObject.AddComponent<AudioSource>();
            _ui.spatialBlend = 0f;
            _sirenSource = gameObject.AddComponent<AudioSource>();
            _sirenSource.clip = _siren;
            _sirenSource.loop = true;
            _sirenSource.spatialBlend = 0f;
            _sirenSource.volume = 0.5f;
        }

        private void Start()
        {
            _session = NetSession.Instance;
            if (_session != null) _session.FxReceived += OnFx;
        }

        private void OnDestroy()
        {
            if (_session != null) _session.FxReceived -= OnFx;
        }

        private void Update()
        {
            if (_session == null || !_session.IsRunning) return;
            var match = _session.Client.Match;
            if (match.Phase == MatchPhase.ExecutionSequence && _lastPhase != MatchPhase.ExecutionSequence) _ui.PlayOneShot(_zap, EffectSettings.Reduced ? 0.4f : 0.9f);
            _lastPhase = match.Phase;

            var alarm = match.AlarmActive && match.Phase == MatchPhase.Playing;
            if (alarm && !_sirenSource.isPlaying) _sirenSource.Play();
            else if (!alarm && _sirenSource.isPlaying) _sirenSource.Stop();
            foreach (var light in AlarmLight.All) light.Light.enabled = alarm && Mathf.Repeat(Time.time, 1f) < 0.6f;

            var notice = _session.Client.LastNotice;
            if (notice != _lastNotice)
            {
                _lastNotice = notice;
                if (notice != null && notice.StartsWith("Durchsage")) _ui.PlayOneShot(_chime, 0.8f);
            }

            UpdateFootsteps();
            UpdateDoors();
        }

        private void UpdateFootsteps()
        {
            foreach (var actor in ActorNet.All.Values)
            {
                if (actor == null) continue;
                var p = actor.transform.position;
                if (!_lastPositions.TryGetValue(actor, out var last)) last = p;
                _lastPositions[actor] = p;
                var speed = new Vector2(p.x - last.x, p.z - last.z).magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
                if (speed < 0.6f) continue;
                _stepTimers.TryGetValue(actor, out var timer);
                timer += Time.deltaTime * Mathf.Lerp(1.6f, 3.2f, Mathf.Clamp01(speed / 6f));
                if (timer >= 1f)
                {
                    timer = 0f;
                    AudioSource.PlayClipAtPoint(_step, p, actor.IsCrouchedVisual ? 0.15f : 0.4f);
                }
                _stepTimers[actor] = timer;
            }
        }

        private void UpdateDoors()
        {
            foreach (var door in FindObjectsByType<DoorNet>(FindObjectsInactive.Exclude))
            {
                if (_doorStates.TryGetValue(door, out var open) && open != door.IsOpen) AudioSource.PlayClipAtPoint(_door, door.transform.position, 0.8f);
                _doorStates[door] = door.IsOpen;
            }
        }

        private void OnFx(FxKind kind, Vector3 position)
        {
            switch (kind)
            {
                case FxKind.Hit: AudioSource.PlayClipAtPoint(_hit, position, 1f); break;
                case FxKind.KnockOut:
                    AudioSource.PlayClipAtPoint(_hit, position, 1f);
                    AudioSource.PlayClipAtPoint(_knockout, position, 0.8f);
                    break;
                case FxKind.Alarm: _ui.PlayOneShot(_chime, 0.6f); break;
            }
        }

        private static float Noise(System.Random rng) => (float)(rng.NextDouble() * 2.0 - 1.0);

        private static AudioClip Make(string name, float seconds, System.Func<float, float> wave)
        {
            var samples = Mathf.CeilToInt(seconds * Rate);
            var data = new float[samples];
            for (var i = 0; i < samples; i++) data[i] = wave(i / (float)Rate);
            var clip = AudioClip.Create(name, samples, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
