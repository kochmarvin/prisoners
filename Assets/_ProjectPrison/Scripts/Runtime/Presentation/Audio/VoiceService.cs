using System;
using System.Collections.Generic;
using ProjectPrison.Infrastructure.Networking;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectPrison.Presentation.Audio
{
    /// <summary>
    /// Team voice (COM-01) over the existing Netcode connection: push-to-talk (V), 8 kHz mono, G.711 µ-law, 20 ms frames.
    /// The host decides who hears a frame; this client only captures and plays. Playback is 2D (not spatial) so voice
    /// never becomes a character sound for the other side (AUD-01). Replaceable by Vivox/Steam voice later.
    /// </summary>
    public sealed class VoiceService : MonoBehaviour
    {
        public const int SampleRate = 8000;
        public const int FrameSamples = 160;
        private const int MicRate = 16000;

        [SerializeField, Range(0f, 2f)] private float volume = 1f;

        private InputAction _pushToTalk, _mute;
        private string _device;
        private AudioClip _mic;
        private int _micReadPosition;
        private readonly List<float> _captureBuffer = new List<float>();
        private ushort _sequence;
        private readonly Dictionary<ulong, Speaker> _speakers = new Dictionary<ulong, Speaker>();
        private NetSession _session;

        /// <summary>Development: send a synthetic tone instead of the microphone (automated routing tests).</summary>
        public bool TestTone { get; set; }
        public bool TestToneActive { get; set; }
        public bool Muted { get; set; }
        public bool IsTransmitting { get; private set; }
        public int FramesSent { get; private set; }
        public string MicrophoneStatus { get; private set; } = "aus";
        public IEnumerable<ulong> ActiveSpeakers
        {
            get
            {
                foreach (var pair in _speakers) if (Time.unscaledTime - pair.Value.LastFrameTime < 0.3f) yield return pair.Key;
            }
        }

        private sealed class Speaker
        {
            public AudioSource Source;
            public readonly Queue<float> Samples = new Queue<float>();
            public float LastFrameTime;
            public readonly object Lock = new object();
        }

        private void Awake()
        {
            _pushToTalk = new InputAction("PushToTalk", InputActionType.Button, "<Keyboard>/v");
            _pushToTalk.Enable();
            _mute = new InputAction("Mute", InputActionType.Button, "<Keyboard>/m");
            _mute.Enable();
        }

        private void Start()
        {
            _session = NetSession.Instance;
            if (_session != null) _session.VoiceReceived += OnVoiceFrame;
        }

        private void OnDestroy()
        {
            if (_session != null) _session.VoiceReceived -= OnVoiceFrame;
            _pushToTalk?.Dispose();
            _mute?.Dispose();
        }

        private void Update()
        {
            if (_session == null || !_session.IsRunning || _session.IsConnecting)
            {
                StopMic();
                return;
            }
            if (_mute.WasPressedThisFrame()) Muted = !Muted;
            var talk = TestTone ? TestToneActive : _pushToTalk.IsPressed() && !Muted;
            IsTransmitting = talk;
            if (TestTone)
            {
                if (talk) SendTone();
                return;
            }
            if (talk) Capture();
            else StopMic();
        }

        private void Capture()
        {
            if (_mic == null)
            {
                if (Microphone.devices.Length == 0)
                {
                    MicrophoneStatus = "kein Mikrofon";
                    return;
                }
                _device = Microphone.devices[0];
                _mic = Microphone.Start(_device, true, 1, MicRate);
                _micReadPosition = 0;
                MicrophoneStatus = "an";
                return;
            }
            var position = Microphone.GetPosition(_device);
            if (position == _micReadPosition) return;
            var count = position > _micReadPosition ? position - _micReadPosition : _mic.samples - _micReadPosition + position;
            var data = new float[count];
            ReadWrapped(_mic, _micReadPosition, data);
            _micReadPosition = position;
            // 16 kHz -> 8 kHz by averaging pairs (simple low-pass + decimation).
            for (var i = 0; i + 1 < data.Length; i += 2) _captureBuffer.Add((data[i] + data[i + 1]) * 0.5f);
            FlushFrames();
        }

        private static void ReadWrapped(AudioClip clip, int start, float[] target)
        {
            var firstPart = Math.Min(target.Length, clip.samples - start);
            var first = new float[firstPart];
            clip.GetData(first, start);
            Array.Copy(first, target, firstPart);
            if (firstPart < target.Length)
            {
                var rest = new float[target.Length - firstPart];
                clip.GetData(rest, 0);
                Array.Copy(rest, 0, target, firstPart, rest.Length);
            }
        }

        private void StopMic()
        {
            if (_mic == null) return;
            Microphone.End(_device);
            _mic = null;
            _captureBuffer.Clear();
            MicrophoneStatus = "aus";
        }

        private float _tonePhase;
        private float _toneTimer;

        private void SendTone()
        {
            _toneTimer += Time.unscaledDeltaTime;
            while (_toneTimer >= 0.02f)
            {
                _toneTimer -= 0.02f;
                for (var i = 0; i < FrameSamples; i++)
                {
                    _captureBuffer.Add(Mathf.Sin(_tonePhase) * 0.2f);
                    _tonePhase += 2f * Mathf.PI * 440f / SampleRate;
                }
            }
            FlushFrames();
        }

        private void FlushFrames()
        {
            while (_captureBuffer.Count >= FrameSamples)
            {
                var frame = new byte[FrameSamples];
                for (var i = 0; i < FrameSamples; i++) frame[i] = MuLaw.Encode(_captureBuffer[i]);
                _captureBuffer.RemoveRange(0, FrameSamples);
                _session.SendVoiceFrame(++_sequence, frame);
                FramesSent++;
            }
        }

        private void OnVoiceFrame(ulong speakerId, ushort sequence, byte[] payload)
        {
            if (Muted || payload == null) return;
            if (!_speakers.TryGetValue(speakerId, out var speaker))
            {
                speaker = CreateSpeaker(speakerId);
                _speakers.Add(speakerId, speaker);
            }
            speaker.LastFrameTime = Time.unscaledTime;
            lock (speaker.Lock)
            {
                foreach (var b in payload) speaker.Samples.Enqueue(MuLaw.Decode(b) * volume);
                while (speaker.Samples.Count > SampleRate) speaker.Samples.Dequeue(); // keep latency bounded (1 s)
            }
        }

        private Speaker CreateSpeaker(ulong id)
        {
            var speaker = new Speaker();
            var go = new GameObject("Voice_" + id);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.spatialBlend = 0f;
            source.loop = true;
            source.clip = AudioClip.Create("voice_" + id, SampleRate, 1, SampleRate, true, data =>
            {
                lock (speaker.Lock)
                {
                    for (var i = 0; i < data.Length; i++) data[i] = speaker.Samples.Count > 0 ? speaker.Samples.Dequeue() : 0f;
                }
            });
            source.Play();
            speaker.Source = source;
            return speaker;
        }
    }

    /// <summary>ITU-T G.711 µ-law, 8 bit per sample.</summary>
    public static class MuLaw
    {
        private const int Bias = 0x84;
        private const int Clip = 32635;

        public static byte Encode(float sample)
        {
            var pcm = (int)(Mathf.Clamp(sample, -1f, 1f) * 32767f);
            var sign = (pcm >> 8) & 0x80;
            if (sign != 0) pcm = -pcm;
            if (pcm > Clip) pcm = Clip;
            pcm += Bias;
            var exponent = 7;
            for (var mask = 0x4000; (pcm & mask) == 0 && exponent > 0; mask >>= 1) exponent--;
            var mantissa = (pcm >> (exponent + 3)) & 0x0F;
            return (byte)~(sign | (exponent << 4) | mantissa);
        }

        public static float Decode(byte value)
        {
            value = (byte)~value;
            var sign = value & 0x80;
            var exponent = (value >> 4) & 0x07;
            var mantissa = value & 0x0F;
            var magnitude = (((mantissa << 3) + Bias) << exponent) - Bias;
            return (sign != 0 ? -magnitude : magnitude) / 32768f;
        }
    }
}
