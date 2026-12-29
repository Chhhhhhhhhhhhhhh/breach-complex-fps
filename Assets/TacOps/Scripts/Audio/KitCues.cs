using System.Collections.Generic;
using TacOps.Contracts;
using UnityEngine;

namespace TacOps.Audio
{
    public sealed partial class TacOpsAudioManager
    {
        // Keep a selector / aim gesture from cutting off a magazine, pump or bolt.
        private readonly Dictionary<string,AudioClip> _kitCues = new(System.StringComparer.Ordinal);
        private AudioSource _kitHands, _kitSwitch;
        private float _handsGain, _switchGain;

        private void LoadKitCues()
        {
            _kitCues.Clear();
            foreach (var clip in Resources.LoadAll<AudioClip>("FieldReports/Handling"))
                _kitCues[clip.name] = clip;
            _kitHands = Create2DSource("Kit_Hardware", sfxMixerGroup, 9, false, out _);
            _kitSwitch = Create2DSource("Kit_Switch", sfxMixerGroup, 14, false, out _);
        }

        internal bool PlayKitAction(WeaponId id, string action, float duration = 0f)
        {
            if (!_initialized || string.IsNullOrEmpty(action)) return false;
            bool decoupled = action is "AimIn" or "AimOut" or "FireMode";
            var voice = decoupled ? _kitSwitch : _kitHands;
            if (!voice) return false;
            if (id == WeaponId.Chigurh) id = WeaponId.M870;
            if (action == "Equip" && id != WeaponId.MP7) action = "Draw";
            if (action == "QuickDraw" && !_kitCues.ContainsKey(action)) action = "Draw";
            if (action == "QuickHolster" && !_kitCues.ContainsKey(action)) action = "Holster";
            // Non-receiver cues (selector, bipod, etc.) are shared.
            if (!_kitCues.TryGetValue(action, out var clip) &&
                !_kitCues.TryGetValue(id + "_" + action, out clip)) return false;
            if (!clip) return false;
            float gain = action switch
            {
                "AimIn" => .40f, "AimOut" => .35f, "FireMode" => .54f,
                "Draw" or "QuickDraw" => .71f, "Holster" or "QuickHolster" => .55f, "Pickup" => .58f,
                "Inspect" => .85f, "Check" => .80f, _ => .82f
            };
            if (decoupled) _switchGain = gain;
            else _handsGain = gain;
            voice.Stop();
            voice.clip = clip;
            voice.volume = Mathf.Clamp01(gain * PlayerEffectsGain);
            voice.pitch = duration > .045f
                ? Mathf.Clamp(clip.length / duration, .70f, action is "Draw" or "Holster" or "QuickDraw" or "QuickHolster" ? 1.38f : 2.25f)
                : 1f;
            voice.Play();
            if (_isPaused) voice.Pause();
            return true;
        }

        internal void StopKitAction()
        {
            if (!_kitHands || !_kitHands.clip) return;
            _kitHands.Stop();
            _kitHands.clip = null;
        }

        private static void SetKitPaused(AudioSource source, bool paused)
        {
            if (!source || !source.clip) return;
            if (paused) source.Pause();
            else source.UnPause();
        }

        private void UpdateKitGains()
        {
            if (_kitHands && _kitHands.isPlaying) _kitHands.volume = Mathf.Clamp01(_handsGain * PlayerEffectsGain);
            if (_kitSwitch && _kitSwitch.isPlaying) _kitSwitch.volume = Mathf.Clamp01(_switchGain * PlayerEffectsGain);
        }
    }
}
