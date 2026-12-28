using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Audio
{
    internal enum StepKind { Stride, Plant, Pivot, Land }

    // Movement owns the timing. No loops or queued future footsteps.
    internal static class BootSteps
    {
        internal static void Play(Vector3 position, SurfaceType surface, float strength, bool local,
            bool left, int actorId, StepKind kind = StepKind.Stride)
        {
            if (TacOpsServices.Audio is TacOpsAudioManager manager && manager && manager.isActiveAndEnabled)
                manager.PlayContact(position, surface, Mathf.Clamp01(strength), local, left, actorId, kind);
        }
    }

    public sealed partial class TacOpsAudioManager
    {
        private enum SoleBank { Stone, Steel, Wood, Soil, Snow, Wet, Roll, Drive, Brake, Land, Kit, Room }
        private const int Variants = 8;
        private const float LocalStepGain = 1.4962f;  // +3.5 dB
        private const float RemoteStepGain = 1.41254f; // +3 dB
        private readonly AudioClip[] _footfalls = new AudioClip[((int)SoleBank.Room + 1) * Variants];

        // Shuffle each family without replacement. Across the seam of two decks
        // keep the last three takes out until other variants have played.
        private struct StepDeck
        {
            private int _used, _last, _previous, _third;

            public int Draw(uint random)
            {
                if (_used == 255) _used = 0;
                int blocked = _used | _last | _previous | _third;
                int index = (int)(random & 7);
                int bit = 1 << index;
                // Odd strides visit every slot in this eight-take bank.
                int stride = (int)((random >> 3) & 7) | 1;
                while ((blocked & bit) != 0)
                {
                    index = (index + stride) & 7;
                    bit = 1 << index;
                }
                _used |= bit;
                _third = _previous;
                _previous = _last;
                _last = bit;
                return index;
            }
        }

        private struct StepMemory
        {
            public int actor;
            public SoleBank floor;
            public StepDeck contacts;
        }

        private struct BootVoice
        {
            public AudioSource source;
            public AudioLowPassFilter filter;
            public float gain, cutoff;
        }

        // A stride can overlap the release of the previous step. Details are
        // lower priority than the direct path and can virtualize during gunfire.
        private const int Layers = 4;
        private const int Strides = 3;
        private readonly BootVoice[] _boots = new BootVoice[Layers * Strides];
        private readonly StepMemory[] _stepHistory = new StepMemory[64];
        private readonly StepDeck[] _detailDecks = new StepDeck[(int)SoleBank.Room];
        private int _soleCursor;
        private uint _localSeed = 0x9d73c57b, _otherSeed = 0x324d50a7;

        private static uint StepNoise(ref uint seed)
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return seed;
        }

        private static float StepUnit(ref uint seed) => (StepNoise(ref seed) >> 8) * (1f / 16777216f);

        private void PrepareFootfalls()
        {
            foreach (SoleBank bank in System.Enum.GetValues(typeof(SoleBank)))
                for (int i = 0; i < Variants; ++i)
                    _footfalls[(int)bank * Variants + i] = Resources.Load<AudioClip>("Footfalls/" + bank + i);
            for (int i = 0; i < _boots.Length; ++i)
            {
                int priority = (i % Layers) switch { 0 => 56, 1 => 74, 2 => 124, _ => 147 };
                _boots[i].source = Create2DSource("Boot_" + i, sfxMixerGroup, priority, false, out _boots[i].filter, true);
            }
        }

        private AudioClip PickContact(SoleBank bank, bool local, int actor, uint random)
        {
            int slot = local ? 0 : 1 + (actor & 0x7fffffff) % (_stepHistory.Length - 1);
            ref StepMemory state = ref _stepHistory[slot];
            if (state.actor != actor || state.floor != bank)
                state = new StepMemory { actor = actor, floor = bank };
            return _footfalls[(int)bank * Variants + state.contacts.Draw(random)];
        }

        private AudioClip PickDetail(SoleBank bank) =>
            _footfalls[(int)bank * Variants + _detailDecks[(int)bank].Draw(StepNoise(ref _localSeed))];

        private void StopFootfalls()
        {
            for (int i = 0; i < _boots.Length; ++i)
            {
                if (_boots[i].source) _boots[i].source.Stop();
                _boots[i].gain = 0f;
            }
            System.Array.Clear(_stepAttacks, 0, _stepAttacks.Length);
        }

        private float BootGain() => GetSoftwareBusGain(AudioBusGroup.SFX) *
            DbToLinear(_pauseBlend * pauseDuckDb + _playerDeadBlend * playerDeadDuckDb);

        private void MixBoot(ref BootVoice voice, float master, int layer)
        {
            float trim = layer >= 2 ? 1f - .46f * _duckCurrent : 1f;
            voice.source.volume = Mathf.Clamp01(voice.gain * master * trim);
#if !UNITY_WEBGL
            float cutoff = Mathf.Min(_currentLowPassHz, voice.cutoff);
            ApplyLowPass(voice.filter, cutoff < 19500f, cutoff);
#endif
        }

        private void UpdateFootfalls()
        {
            float master = -1f;
            for (int i = 0; i < _boots.Length; ++i)
            {
                ref BootVoice voice = ref _boots[i];
                if (voice.gain <= 0f) continue;
                if (!voice.source || !voice.source.isPlaying)
                {
                    voice.gain = 0f;
                    continue;
                }
                if (master < 0f) master = BootGain();
                MixBoot(ref voice, master, i % Layers);
            }
        }

        private void PlayBoot(int index, AudioClip clip, float master, float gain, float pitch, float pan,
            float cutoff, float delay = 0f)
        {
            if (!clip || gain <= .0001f) return;
            ref BootVoice voice = ref _boots[index];
            AudioSource source = voice.source;
            source.clip = clip;
            source.panStereo = pan;
            source.pitch = pitch;
            voice.gain = gain;
            voice.cutoff = cutoff;
            MixBoot(ref voice, master, index % Layers);
            if (delay > 0f) source.PlayDelayed(delay);
            else source.Play();
        }

        internal void PlayContact(Vector3 position, SurfaceType surface, float weight, bool local, bool left,
            int actor, StepKind kind)
        {
            if (!_initialized || _isPaused || weight <= .001f) return;
            float reach = Mathf.Lerp(8f, 31f, weight);
            Vector3 listener = default;
            if (!local && (!TryGetListenerPosition(out listener) || (position-listener).sqrMagnitude >= reach*reach))
                return;

            SoleBank floor = surface switch {
                SurfaceType.Metal => SoleBank.Steel, SurfaceType.Wood => SoleBank.Wood,
                SurfaceType.Dirt => SoleBank.Soil, SurfaceType.Snow => SoleBank.Snow,
                SurfaceType.WetRoad => SoleBank.Wet, _ => SoleBank.Stone
            };
            ref uint rng = ref (local ? ref _localSeed : ref _otherSeed);
            AudioClip contact = PickContact(floor, local, actor, StepNoise(ref rng));
            float stepGain = local ? LocalStepGain : RemoteStepGain;
            if (!contact)
            {
                PlayOneShot(floor == SoleBank.Steel ? SoundEventId.FootstepMetal :
                    floor == SoleBank.Soil || floor == SoleBank.Snow ? SoundEventId.FootstepDirt :
                    SoundEventId.FootstepConcrete, position, weight * stepGain);
                return;
            }
            float side = left ? -1f : 1f;
            float pitch = 1.018f - .047f * weight + side * .009f + (StepUnit(ref rng) - .5f) * .064f;
            float trim = floor == SoleBank.Snow ? .86f : floor == SoleBank.Wet ? .94f : 1f;
            float amplitude = (.07f + .435f * weight) * trim * (.934f + .124f * StepUnit(ref rng)) * stepGain;
            if (!local)
            {
                // A single positional emitter per remote contact keeps the bearing
                // stable. Never place a remote actor's kit inside the listener.
                if (kind == StepKind.Land)
                {
                    // Ease off the heaviest landings before the spatial pool's 0.82 ceiling.
                    amplitude *= Mathf.Lerp(1.23f, 1.08f, Mathf.InverseLerp(.81f, 1f, weight));
                    pitch *= .89f;
                }
                if (kind == StepKind.Pivot || kind == StepKind.Plant) pitch *= .93f;
                PlayRemoteStep(contact, position, listener, reach, weight, amplitude, pitch, surface, actor);
                return;
            }

            float master = BootGain();
            if (master <= 0f) return;
            int slot = _soleCursor * Layers;
            _soleCursor = (_soleCursor + 1) % Strides;
            bool land = kind == StepKind.Land;
            bool brake = kind == StepKind.Plant || kind == StepKind.Pivot;
            float run = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.44f, .9f, weight));
            bool drive = run > StepUnit(ref rng);
            SoleBank motion = land ? SoleBank.Land : brake ? SoleBank.Brake : drive ? SoleBank.Drive : SoleBank.Roll;

            float level = amplitude * .78f;
            float pan = side * (land ? .019f : .068f);
            float focus = Mathf.Lerp(3900f, 15600f, weight);
            float ground = land ? .83f : brake ? .55f : Mathf.Lerp(.64f, .90f, weight);
            float pressure = land ? .90f : kind == StepKind.Pivot ? .92f : brake ? .74f :
                drive ? Mathf.Lerp(.25f, .46f, run) : Mathf.Lerp(.74f, .42f, weight);
            if (floor == SoleBank.Snow || floor == SoleBank.Wet) pressure *= land ? .88f : .67f;
            PlayBoot(slot, contact, master, level * ground, pitch, pan, focus);
            PlayBoot(slot + 1, PickDetail(motion), master, level * pressure,
                (brake ? .86f : .94f) + .105f * StepUnit(ref rng), pan * .65f, focus);

            // Fabric settles behind the sole. Vary the amount, timing and side
            // independently of the ground texture to avoid a repeating jingle.
            float gear = (land ? .26f : .064f + .127f * weight) * (.63f + .62f * StepUnit(ref rng));
            PlayBoot(slot + 2, PickDetail(SoleBank.Kit), master, level * gear, .91f + .16f * StepUnit(ref rng),
                -.11f * side, Mathf.Min(focus, 10400f), .006f + .035f * StepUnit(ref rng));

            if (!enableSpatialAcoustics || !_hasRoom || _room.Return < .055f) return;
            // Diffuse, pre-rendered wet-only material responses, no extra geometry
            // queries or runtime convolution. Slots 6 and 7 are alternate hard returns.
            int wet = (int)floor;
            if (wet < 2 && StepUnit(ref rng) < .5f) wet += 6;
            float bearing = _cachedListenerTransform ? Vector3.Dot(_room.Bearing, _cachedListenerTransform.right) : 0f;
            float send = _room.Return * (land ? .39f : .27f) * (brake ? .7f : 1f);
            PlayBoot(slot + 3, _footfalls[(int)SoleBank.Room * Variants + wet], master, level * send,
                pitch * Mathf.Lerp(1.12f, .86f, _room.Size), .32f * bearing, _room.Cutoff, _room.Delay);
        }
    }
}
