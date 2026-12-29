using System.Collections.Generic;
using TacOps.Contracts;
using TacOps.Weapons;
using UnityEngine;

namespace TacOps.Audio
{
    public sealed partial class TacOpsAudioManager
    {
        // Keep separate shuffle bags for the shooter and all distant sources.
        // A bot firing between two local shots must not repeat a local take.
        private sealed class TakePool
        {
            private int[] _order;
            private int _left;

            public TakePool(int start, int count, int extraStart, int extra)
            {
                _order = new int[count + extra];
                for (int i=0; i<count; i++) _order[i] = start + i;
                for (int i=0; i<extra; i++) _order[count+i] = extraStart+i;
            }

            public int Pick(System.Random random)
            {
                int pick = _left == 0 ? random.Next(1, _order.Length) : random.Next(_left);
                if (_left == 0) _left = _order.Length;
                int chosen = _order[pick];
                _order[pick] = _order[--_left];
                _order[_left] = chosen;
                return chosen;
            }
        }

        private sealed class ReportBank
        {
            public readonly AudioClip[] Clips = new AudioClip[20];
            public string Code;
            private TakePool _open, _quiet, _remoteOpen, _remoteQuiet;

            public bool Prepare()
            {
                for (int i=0; i<12; ++i) if (!Clips[i]) return false;
                bool expanded = true;
                for (int i=12; i<20; ++i) if (!Clips[i]) expanded = false;
                _open = new TakePool(0, 6, 12, expanded ? 6 : 0);
                _quiet = new TakePool(6, 4, 18, expanded ? 2 : 0);
                _remoteOpen = new TakePool(0, 6, 12, expanded ? 6 : 0);
                _remoteQuiet = new TakePool(6, 4, 18, expanded ? 2 : 0);
                return true;
            }

            public AudioClip Draw(bool quiet, System.Random random, bool remote = false)
            {
                var bag = remote ? (quiet ? _remoteQuiet : _remoteOpen) : (quiet ? _quiet : _open);
                return Clips[bag.Pick(random)];
            }
        }

        private readonly Dictionary<WeaponId, ReportBank> _reports = new Dictionary<WeaponId, ReportBank>();
        private readonly System.Random _reportRandom = new System.Random();
        private readonly AudioSource[] _edgeVoices = new AudioSource[3];
        private int _edgeCursor;
        // Three takes each of stone, metal, timber, earth, glass, fabric, plate and precision contact.
        private readonly AudioClip[] _debrisSounds = new AudioClip[24];
        private readonly int[] _debrisIndex = new int[8];
        private readonly AudioSource[] _contactTails = new AudioSource[2];
        private int _tailIndex;

        private AudioClip NextResponse(int index)
        {
            int take = (_debrisIndex[index] + _reportRandom.Next(1, 3)) % 3;
            _debrisIndex[index] = take;
            return _debrisSounds[index * 3 + take];
        }

        private void PlayContactTail(int priority)
        {
            // Match the highest priority confirmed hit. A broken plate or kill supersedes this voice.
            AudioClip clip = NextResponse(4 + priority);
            if (clip) PlayClipOn2DPool(_contactTails, ref _tailIndex, clip, AudioBusGroup.Feedback,
                priority == 1 ? .42f : .37f, 1f, MarkerAttackSeconds);
        }

        private void CancelContactTail()
        {
            if (_contactFrame != Time.frameCount) return;
            int last = (_tailIndex + _contactTails.Length - 1) % _contactTails.Length;
            if (_contactTails[last]) _contactTails[last].Stop();
        }
        private float _lastSurfaceTime = -1f;
        private int _lastSurfaceFrame = -1;

        internal void PlayRoundImpact(SurfaceType surface, Vector3 point)
        {
            PlaySurfaceImpact(surface, point, .90f);
            // Keep the direct hit spatial. Leave space after its attack for the material to respond.
            int index = surface switch
            {
                SurfaceType.Concrete or SurfaceType.Drywall => 0,
                SurfaceType.Metal => 1, SurfaceType.Wood => 2, SurfaceType.Dirt => 3,
                SurfaceType.Glass => 4, _ => -1
            };
            if (!_initialized || index < 0 || _lastSurfaceFrame == Time.frameCount ||
                !TryGetListenerPosition(out var listener)) return;
            float distance = Vector3.Distance(listener, point);
            if (distance >= 46f) return;
            AudioClip response = NextResponse(index);
            if (!response) return;
            _lastSurfaceFrame = Time.frameCount;
            float burst = Mathf.InverseLerp(.07f, .24f, Time.unscaledTime - _lastSurfaceTime);
            _lastSurfaceTime = Time.unscaledTime;
            float gain = (index == 1 ? .47f : index == 4 ? .48f : .65f) * Mathf.Lerp(.53f, 1f, burst)
                * (1f - Mathf.InverseLerp(22f, 46f, distance));
            PlayClipOnSpatialPool(response, AudioBusGroup.SFX, point, gain,
                .975f + (float)_reportRandom.NextDouble() * .05f, .76f, 6f, 46f, 46);
        }

        private void LoadFieldReports()
        {
            _reports.Clear();
            foreach (var clip in Resources.LoadAll<AudioClip>("FieldReports/Surfaces"))
                if (int.TryParse(clip.name, out int index) && (uint)index < _debrisSounds.Length)
                    _debrisSounds[index] = clip;
            foreach (WeaponId id in TacOpsWeaponPresets.ArsenalSlotOrder)
            {
                var bank = new ReportBank { Code = TacOpsWeaponPresets.GetWeaponCode(id) };
                foreach (AudioClip clip in Resources.LoadAll<AudioClip>("FieldReports/" + id))
                    if (int.TryParse(clip.name, out int index) && (uint)index < bank.Clips.Length)
                        bank.Clips[index] = clip;
                if (bank.Prepare()) _reports[id] = bank;
            }
            for (int i = 0; i < _contactTails.Length; i++)
                _contactTails[i] = Create2DSource($"ContactBody_{i}", feedbackMixerGroup, 9, false, out _);
            for (int i = 0; i < _edgeVoices.Length; i++)
                _edgeVoices[i] = Create2DSource($"NearSnap_{i}", sfxMixerGroup, 6, false, out _);
        }

        internal bool TryPlayFieldShot(WeaponId id, Vector3 muzzle, bool quiet)
        {
            if (!_initialized || !library || !_reports.TryGetValue(id, out ReportBank reports) ||
                !library.TryGetWeaponBank(reports.Code, out WeaponAudioBankEntry bank)) return false;

            StopKitAction();
            float interval = Time.unscaledTime - _lastPlayerShotUnscaledTime;
            float busy = 1f - Mathf.InverseLerp(.066f, .22f, interval);
            float pitch = 1f + ((float)_reportRandom.NextDouble() * 2f - 1f) * (id == WeaponId.Oryx ? .008f : .019f);
            float gain = bank.FireVolume;
            float max = bank.MaxDistance;
            float shellDelay = bank.ShellCasingDelay;
            bool eject = bank.EmitShellCasingEcho;
            float bass = 1f;
            float cutoff = 22000f;
            if (quiet)
            {
                GetSuppressedCaliberProfile(reports.Code, out _, out _, out float scale,
                    out float damp, out bass, out max, out shellDelay, out eject);
                gain *= scale * .94f;
                // Already filtered at the muzzle in these takes. Leave room
                // for the carrier noise instead of low-passing them twice.
                cutoff = Mathf.Max(13700f, damp);
                bass *= .52f;
            }

            if (!PlayPlayerWeaponClip(reports.Draw(quiet, _reportRandom), muzzle, gain,
                bank.MinDistance, max, quiet ? .16f : bank.DuckStrength, quiet ? .12f : bank.DuckDuration,
                AudioBusGroup.SFX, .065f, 4, pitch, cutoff)) return false;

            float edge = (quiet ? .065f : .176f) * (1f - .25f * busy);
            if (_lastEliminationFrame == Time.frameCount) edge *= .38f;
            PlayClipOn2DPool(_edgeVoices, ref _edgeCursor, reports.Clips[10], AudioBusGroup.SFX, edge, pitch, 0f);
            PlayPlayerWeaponSubThump(reports.Code, bass * (1f - .41f * busy));
            float space = (quiet ? .255f : 1f) * (1f - .52f * busy);
            PlayPlayerIndoorTailSlap(muzzle, reports.Code, space);
            float outdoor = enableSpatialAcoustics ? 1f - .85f * _indoorFactor : 1f;
            PlayPlayerWeaponTailClip(reports.Clips[11], muzzle, .225f * space * outdoor, pitch,
                bank.MinDistance, Mathf.Max(max, 110f));
            _autoCombatHeat = Mathf.Clamp01(_autoCombatHeat + bank.CombatHeatDelta * (quiet ? .48f : 1f));
            // Direct SRM-12 reports use ShotOnly. The independently timed bolt
            // survives the automatic-tail duck and can be cancelled on swap.
            if (id == WeaponId.Oryx)
            {
                // Legacy installations without handling tracks use ShotWithBolt.
                if (quiet || _kitCues.Count > 0) PlayPlayerAction("A_W_SRM-12_Bolt");
                shellDelay += .55f;
            }
            if (enableAutomaticPlayerShellCasingEcho && eject && id != WeaponId.HC50)
                ScheduleShellCasing(muzzle + Vector3.down * 1.15f, Mathf.Max(.12f,
                    shellDelay + (float)_reportRandom.NextDouble() * .09f - .04f),
                    autoShellCasingVolume * (quiet ? .85f : 1f));
            return true;
        }
    }
}
