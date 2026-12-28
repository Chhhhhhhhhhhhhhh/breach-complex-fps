using UnityEngine;

namespace TacOps.Audio
{
    public sealed partial class TacOpsAudioManager
    {
        // Snapshot in world space. The direct gunshot stays at the muzzle; only the
        // reflected voice has a propagation delay and a displaced source.
        private struct RoomResponse
        {
            public float Enclosure, Size, Delay, Return, Cutoff;
            public Vector3 Bearing;
        }

        private RoomResponse _room, _roomTarget;
        private Vector3 _roomOrigin;
        private bool _hasRoom;
        private int _previousSlap = -1;
        private float _nextRemoteSlap;
        private readonly System.Random _roomRandom = new System.Random();

        private static RoomResponse MeasureRoom(Vector3 origin, int mask, float ceilingLimit, float wallLimit)
        {
            float roof = 0f, height = ceilingLimit, radius = 0f, coverage = 0f;
            float nearest = wallLimit, energy = 0f;
            Vector3 bearing = Vector3.zero;
            for (int i = 0; i < OverheadProbeDirs.Length; ++i)
            {
                if (!Physics.Raycast(origin, OverheadProbeDirs[i], out var hit, ceilingLimit,
                                     mask, QueryTriggerInteraction.Ignore)) continue;
                // A vertical building facade caught by a diagonal ray is not a roof.
                float facing = Mathf.InverseLerp(.12f, .68f, -hit.normal.y);
                roof += facing * (i == 0 ? .44f : .14f);
                if (facing > .2f) height = Mathf.Min(height, hit.point.y - origin.y);
            }

            foreach (Vector3 ray in LateralProbeDirs)
            {
                if (!Physics.Raycast(origin, ray, out var hit, wallLimit, mask, QueryTriggerInteraction.Ignore))
                {
                    radius += wallLimit;
                    continue;
                }
                float incidence = Mathf.Clamp01(-Vector3.Dot(hit.normal, ray));
                float distance = Mathf.Max(.18f, hit.distance);
                float weight = incidence * incidence / (distance + .6f);
                coverage += Mathf.Lerp(.35f, 1f, incidence);
                radius += distance;
                nearest = Mathf.Min(nearest, distance);
                // At a corner the physics engine may choose either face. The
                // listener-to-hit direction stays symmetric for both choices.
                bearing += ray * weight;
                energy += weight;
            }
            coverage /= LateralProbeDirs.Length;
            radius /= LateralProbeDirs.Length;
            float size = Mathf.InverseLerp(1.3f, 9.5f, .74f * radius + .26f * height);
            float nearWall = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.6f, 7f, nearest));
            float indoor = Mathf.Clamp01(roof * (.36f + .66f * coverage) + .14f * coverage);
            float first = roof > .22f ? Mathf.Min(height, nearest) : nearest;
            return new RoomResponse
            {
                Enclosure = indoor,
                Size = size,
                Delay = Mathf.Clamp(2f * first / 343f, .002f, .057f),
                // Allow a crisp one-sided reflection alongside an outdoor wall.
                Return = Mathf.Max(.40f * nearWall, indoor * Mathf.Lerp(1f, .80f, size)),
                Bearing = Vector3.ClampMagnitude(bearing / Mathf.Max(.06f, energy) * 1.65f, 1f),
                Cutoff = Mathf.Lerp(15500f, 5650f, Mathf.InverseLerp(.5f, 9f, first))
            };
        }

        private void UpdateIndoorAcousticProbe(float dt)
        {
            if (!enableSpatialAcoustics || !TryGetListenerPosition(out var position))
            {
                _hasRoom = false;
                _room = _roomTarget = default;
                _indoorFactor = 0f;
                return;
            }
            if (_isPaused) return;
            float now = Time.unscaledTime;
            bool relocated = !_hasRoom || (position - _roomOrigin).sqrMagnitude > 16f;
            if (relocated || now >= _nextIndoorProbeUnscaledTime)
            {
                _roomTarget = MeasureRoom(position, ResolveAcousticMask(), Mathf.Max(2.5f, indoorCeilingCheckDistance),
                    Mathf.Max(2.5f, indoorLateralCheckDistance));
                _hasRoom = true;
                _roomOrigin = position;
                _nextIndoorProbeUnscaledTime = now + Mathf.Max(.08f, indoorProbeIntervalSeconds);
            }

            // Smooth doorway transitions, but never carry a previous life into a respawn.
            float blend = relocated || dt <= 0f ? 1f : 1f - Mathf.Exp(-dt * indoorBlendSpeed);
            float fast = 1f - (1f - blend) * (1f - blend);
            _room.Enclosure = Mathf.Lerp(_room.Enclosure, _roomTarget.Enclosure, blend);
            _room.Size = Mathf.Lerp(_room.Size, _roomTarget.Size, blend);
            _room.Delay = Mathf.Lerp(_room.Delay, _roomTarget.Delay, fast);
            _room.Return = Mathf.Lerp(_room.Return, _roomTarget.Return, fast);
            _room.Bearing = Vector3.Lerp(_room.Bearing, _roomTarget.Bearing, fast);
            _room.Cutoff = Mathf.Lerp(_room.Cutoff, _roomTarget.Cutoff, fast);
            _indoorFactor = _room.Enclosure;
        }

        private AudioClip PickSlap(SoundEventEntry entry, out float pitch)
        {
            // Keep room-dependent choices out of both the simulation and weapon shuffle RNG.
            pitch = Mathf.Lerp(entry.PitchMin, entry.PitchMax, (float)_roomRandom.NextDouble());
            int count = entry.Clips.Length;
            int start = _roomRandom.Next(count);
            if (count > 1 && start == _previousSlap) start = (start + 1) % count;
            for (int i = 0; i < count; ++i)
            {
                int index = (start + i) % count;
                if (!entry.Clips[index]) continue;
                _previousSlap = index;
                return entry.Clips[index];
            }
            return null;
        }

        // At a doorway, a single line through the jamb used to muffle a shot as
        // much as a full concrete wall. Only blocked nearby shots pay for two more lines.
        private static float ShotCoverage(Vector3 start, Vector3 end, int mask)
        {
            if (!Physics.Linecast(start, end, mask, QueryTriggerInteraction.Ignore)) return 0f;
            Vector3 delta = end - start;
            if (delta.sqrMagnitude > 48f * 48f) return 1f;
            Vector3 side = Vector3.Cross(Vector3.up, delta).normalized * .31f;
            if (side.sqrMagnitude < .001f) side = Vector3.right * .31f;
            float coverage = .34f;
            if (Physics.Linecast(start + side, end + side, mask, QueryTriggerInteraction.Ignore)) coverage += .33f;
            if (Physics.Linecast(start - side, end - side, mask, QueryTriggerInteraction.Ignore)) coverage += .33f;
            return coverage;
        }

        private void PlayRemoteRoomReturn(Vector3 point, float distance, bool blocked, float gain)
        {
            // A bot must never steal or damp one of the player's two reflection voices.
            if (!_hasRoom || blocked || distance >= 18f || _indoorFactor < .23f ||
                Time.unscaledTime < _nextRemoteSlap || !library) return;
            SoundEventEntry entry = library.IndoorTailSlapV13;
            if (entry == null || !entry.HasClips) return;
            var clip = PickSlap(entry, out float pitch);
            if (!clip) return;
            _nextRemoteSlap = Time.unscaledTime + .10f;
            float amount = gain * entry.Volume * _room.Return * indoorTailSlapMaxScale *
                           Mathf.Lerp(.38f, .10f, distance / 18f);
            PlayClipOnSpatialPoolOccluded(clip, AudioBusGroup.SFX, point, amount, pitch, .93f,
                4f, 34f, 105, 1f, _room.Cutoff, _room.Delay);
        }
    }
}
