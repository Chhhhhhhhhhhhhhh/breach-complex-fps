using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TacOps.AI;
using TacOps.Contracts;

namespace TacOps.Destruction
{
    /// <summary>
    /// Hinged wooden tactical breach door (Door_Frame / DoorFrame + Door_Slab / DoorSlab + Door_Splinter_00..05 / Splinter_0..5).
    /// - Kick [F]: Tears Door_Slab violently off its hinges as a flying physical slab, plays DoorKick SFX,
    ///   disables its single NavMeshObstacle, and smashes any enemy behind the door (55 dmg + heavy stagger/knockback!).
    /// - Rifle/SMG: Penetrates intact wood slab at 0.65x damage and splinters the door at 120 HP.
    /// - Close M870 Shotgun or Explosions: Instantly shatters slab into pooled Layer 15 Splinter_0..5 shards!
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsDestructibleDoor : MonoBehaviour, IDamageable, ITacOpsPenetrable, ITacOpsKickable
    {
        private static readonly List<TacOpsDestructibleDoor> ActiveDoors = new List<TacOpsDestructibleDoor>(16);

        [Header("Door Vitals & Kick Smash")]
        [Min(20f)] [SerializeField] private float maxHealth = 120f;
        [SerializeField] private float kickEnemyDamage = 55f;
        [SerializeField] private float kickEnemyImpulse = 28f;
        [SerializeField] private float kickSlabLaunchSpeed = 18.5f;
        [SerializeField] private float shotgunInstantBreachRange = 6.5f;

        [Header("Scene Wiring (Auto-Discovered if Null)")]
        [SerializeField] private Transform doorFrame;
        [SerializeField] private Transform doorSlab;
        [SerializeField] private Transform[] splinterShards = Array.Empty<Transform>();
        [SerializeField] private NavMeshObstacle navObstacle;

        private readonly Collider[] _smashOverlapBuffer = new Collider[24];
        private readonly HashSet<EntityId> _smashedEnemiesScratch = new HashSet<EntityId>();

        private float _currentHealth;
        private bool _isBreached;
        private Transform _hinge;
        private Quaternion _closed;
        private Coroutine _opening;
        internal const float PushDistance = 1.36f;
        private Collider _slabCollider;
        private MeshFilter _slabMeshFilter;
        private MeshRenderer _slabMeshRenderer;

        public bool IsAlive => !_isBreached && _currentHealth > 0f;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;
        public bool IsBreached => _isBreached;

        // ITacOpsPenetrable
        public bool CanPenetrate(WeaponId weapon, float remainingDamage) => !_isBreached && remainingDamage > 0.15f;
        public float PenetrationDamageMultiplier => 0.65f;
        public float MaxPenetrationThickness => 0.14f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            ActiveDoors.Clear();
        }

        public static void ResetAllDoors()
        {
            for (int i = 0; i < ActiveDoors.Count; i++)
            {
                if (ActiveDoors[i] != null)
                {
                    ActiveDoors[i].ResetDoor();
                }
            }
        }

        private void Awake()
        {
            DiscoverHierarchy();
            if (doorSlab && doorSlab.parent && doorSlab.parent != transform &&
                doorSlab.parent.name == "Door_HingePivot")
            {
                _hinge = doorSlab.parent;
                _closed = _hinge.localRotation;
            }
            ConfigureNavObstacle();
            _currentHealth = maxHealth;
            _isBreached = false;
        }

        private void OnEnable()
        {
            if (!ActiveDoors.Contains(this))
            {
                ActiveDoors.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveDoors.Remove(this);
        }

        public HitResult ApplyDamage(in DamageInfo info)
        {
            if (_isBreached)
            {
                return new HitResult
                {
                    Accepted = false,
                    SurfaceType = SurfaceType.Wood,
                    TargetName = "WOOD DOOR",
                    HitPoint = info.Point
                };
            }

            float hitDist = Vector3.Distance(info.SourcePosition, info.Point);
            float mult = 1.0f;
            bool instantBreach = false;

            if (info.IsExplosive)
            {
                mult = 3.0f;
                instantBreach = true;
            }
            else if ((info.WeaponId == WeaponId.M870 || info.WeaponId == WeaponId.Chigurh))
            {
                mult = 3.2f;
                if (hitDist <= shotgunInstantBreachRange)
                {
                    instantBreach = true;
                }
            }
            else if (info.IsMelee)
            {
                mult = 2.2f;
            }

            float dmg = Mathf.Max(0f, info.Amount) * mult;
            _currentHealth = instantBreach ? 0f : Mathf.Max(0f, _currentHealth - dmg);
            bool killed = _currentHealth <= 0.001f;

            if (killed)
            {
                BreachSplinter(info.Direction, info.Point, info.IsExplosive ? 16f : 11f, info.Attacker, info.IsPlayerSource);
            }

            return new HitResult
            {
                Accepted = true,
                DamageDealt = dmg,
                Killed = killed,
                IsHeadshot = false,
                HitZone = HitZone.Torso,
                SurfaceType = SurfaceType.Wood,
                TargetName = "WOOD DOOR",
                ScoreAwarded = 0,
                HitPoint = info.Point
            };
        }

        /// <summary>
        /// Kicking [F] tears the hinged slab clean off its frame, launches it forward as a heavy physical projectile,
        /// disables NavMesh carving, and smashes any enemy standing behind the door (55 dmg + stun + knockback)!
        /// </summary>
        public void OnKicked(Vector3 kickOrigin, Vector3 kickDirection, float impulse, GameObject kicker)
        {
            if (_isBreached)
            {
                return;
            }

            Vector3 dir = kickDirection;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f)
            {
                dir = transform.forward;
            }
            dir.Normalize();

            if (LanRoom.Playing) LanRoom.Current.Prop(this, dir, 12);
            _isBreached = true;
            _currentHealth = 0f;
            DisableNavObstacleAndSlab();

            Vector3 doorCenter = GetSlabWorldCenter();

            // 1. Launch the full detached Door_Slab flying violently across the room + 2 splinter accents
            if (_slabMeshFilter != null || _slabMeshRenderer != null)
            {
                Vector3 slabImpulse = dir * kickSlabLaunchSpeed + Vector3.up * 2.4f;
                TacOpsDebrisPool.SpawnDebrisShard(_slabMeshFilter, _slabMeshRenderer, slabImpulse, doorCenter, 6.5f);
            }

            int accentCount = Mathf.Min(2, splinterShards.Length);
            for (int i = 0; i < accentCount; i++)
            {
                Transform s = splinterShards[i];
                if (s == null) continue;
                Vector3 spImp = dir * UnityEngine.Random.Range(8f, 13f)
                    + Vector3.up * UnityEngine.Random.Range(1.2f, 2.8f)
                    + UnityEngine.Random.insideUnitSphere * 2.0f;
                TacOpsDebrisPool.SpawnDebrisFromTransform(s, spImp, doorCenter, 5.5f);
            }

            // 2. Smash any enemies standing directly behind the kicked door (preserving true kicker attribution!)
            bool kickerIsPlayer = kicker != null
                && (kicker.CompareTag(TacOpsLayers.TagPlayer)
                    || kicker.GetComponent<TacOps.Player.TacOpsPlayerMotor>() != null);
            SmashEnemiesBehindDoor(doorCenter, dir, kicker, isPlayerSource: kickerIsPlayer);

            // 3. Visceral DoorKick SFX, wood impact sparks, and camera punch
            TacOpsBreachAudio.Play(TacOpsBreachAudio.DoorKick, doorCenter, 1.0f);
            TacOpsServices.Vfx?.SpawnImpact(doorCenter, -dir, SurfaceType.Wood);
            TacOpsEvents.RaiseCameraImpulseRequested(0.38f, doorCenter);
        }

        internal bool CanPush(Vector3 eye, Vector3 direction)
        {
            return _hinge && IsAlive && Physics.Raycast(eye, direction, out var hit, PushDistance,
                TacOpsLayers.WorldGeometryMask | TacOpsLayers.InteractableMask,
                QueryTriggerInteraction.Ignore) && hit.collider == _slabCollider;
        }

        internal void PushOpen(Vector3 direction)
        {
            if (!_hinge || !IsAlive) return;
            if (LanRoom.Playing && LanRoom.Current.Host) LanRoom.Current.OpenDoor(this, direction);
            // Keep the intact moving slab and its real collider. Only the obstacle
            // at the old location must disappear. A push never deals kick damage.
            _isBreached = true;
            _currentHealth = 0f;
            if (navObstacle) navObstacle.enabled = false;
            float side = Vector3.Dot(direction, _hinge.forward) >= 0f ? -1f : 1f;
            _opening = StartCoroutine(SwingOpen(side));
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.PropGrab, doorSlab.position, .31f, .84f);
        }

        private System.Collections.IEnumerator SwingOpen(float side)
        {
            const float seconds = .38f;
            for (float t=0f; t < 1f; t += Time.deltaTime / seconds)
            {
                float angle = 90f * Mathf.SmoothStep(0f, 1f, t);
                _hinge.localRotation = _closed * Quaternion.Euler(0f, side * angle, 0f);
                yield return null;
            }
            _hinge.localRotation = _closed * Quaternion.Euler(0f, side * 90f, 0f);
            _opening = null;
        }

        public void ResetDoor()
        {
            if (_opening != null) StopCoroutine(_opening);
            _opening = null;
            if (_hinge) _hinge.localRotation = _closed;
            _isBreached = false;
            _currentHealth = maxHealth;

            if (doorSlab != null)
            {
                doorSlab.gameObject.SetActive(true);
            }
            if (_slabCollider != null)
            {
                _slabCollider.enabled = true;
            }
            if (_slabMeshRenderer != null)
            {
                _slabMeshRenderer.enabled = true;
            }

            HideSplinterTemplates();

            if (navObstacle != null)
            {
                navObstacle.enabled = true;
                navObstacle.carving = true;
            }
        }

        internal void BreachSplinter(Vector3 shotDir, Vector3 hitPoint, float baseImpulse, GameObject attacker, bool isPlayerSource)
        {
            if (_isBreached)
            {
                return;
            }

            if (LanRoom.Playing) LanRoom.Current.Prop(this, shotDir, baseImpulse);
            _isBreached = true;
            _currentHealth = 0f;
            DisableNavObstacleAndSlab();

            Vector3 dir = shotDir.sqrMagnitude > 0.001f ? shotDir.normalized : transform.forward;
            Vector3 center = GetSlabWorldCenter();

            if (splinterShards != null && splinterShards.Length > 0)
            {
                for (int i = 0; i < splinterShards.Length; i++)
                {
                    Transform shard = splinterShards[i];
                    if (shard == null) continue;
                    Vector3 radial = (shard.position - hitPoint);
                    Vector3 imp = (dir * 0.72f + (radial.sqrMagnitude > 0.001f ? radial.normalized * 0.28f : Vector3.zero)) * baseImpulse
                        + Vector3.up * UnityEngine.Random.Range(1.0f, 3.0f)
                        + UnityEngine.Random.insideUnitSphere * 1.8f;
                    TacOpsDebrisPool.SpawnDebrisFromTransform(shard, imp, hitPoint, 6.5f);
                }
            }
            else if (_slabMeshFilter != null || _slabMeshRenderer != null)
            {
                TacOpsDebrisPool.SpawnDebrisShard(_slabMeshFilter, _slabMeshRenderer, dir * baseImpulse + Vector3.up * 2.0f, hitPoint, 6.5f);
            }

            if ((!LanRoom.Playing || LanRoom.Current.Host) && baseImpulse >= 12f)
            {
                SmashEnemiesBehindDoor(center, dir, attacker, isPlayerSource);
            }

            TacOpsBreachAudio.Play(TacOpsBreachAudio.WoodBreak, center, 1.0f);
            // The slab is gone. Its splinters must not leave a floating bullet hole.
            if (TacOpsServices.Vfx is VFX.TacOpsVfxManager effects)
                effects.SpawnImpact(hitPoint, -dir, SurfaceType.Wood, isPlayerShot: false, spawnDecal: false);
            TacOpsEvents.RaiseCameraImpulseRequested(0.24f, center);
        }

        private void SmashEnemiesBehindDoor(Vector3 doorCenter, Vector3 pushDir, GameObject attacker, bool isPlayerSource)
        {
            _smashedEnemiesScratch.Clear();
            Vector3 boxCenter = doorCenter + pushDir * 1.45f;
            Quaternion boxRot = Quaternion.LookRotation(pushDir, Vector3.up);
            Vector3 halfExtents = new Vector3(0.85f, 1.15f, 1.35f);

            int count = Physics.OverlapBoxNonAlloc(
                boxCenter,
                halfExtents,
                _smashOverlapBuffer,
                boxRot,
                TacOpsLayers.EnemyBodyMask | TacOpsLayers.EnemyHitboxMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider col = _smashOverlapBuffer[i];
                if (col == null) continue;

                TacOpsHitbox hb = col.GetComponent<TacOpsHitbox>();
                TacOpsEnemyAI enemy = hb != null ? hb.Owner : col.GetComponentInParent<TacOpsEnemyAI>();
                if (enemy == null || !enemy.IsAlive || enemy.gameObject == attacker || !_smashedEnemiesScratch.Add(enemy.EntityKey))
                {
                    continue;
                }

                HitResult res = enemy.ApplyKineticKnockback(
                    pushDir,
                    kickEnemyDamage,
                    Mathf.Clamp(kickEnemyImpulse * 0.45f, 9f, 16f),
                    3.2f,
                    0.95f,
                    attacker != null ? attacker : gameObject,
                    isPlayerSource,
                    WeaponId.Melee,
                    isMelee: true);

                if (res.Accepted && isPlayerSource)
                {
                    TacOpsEvents.RaiseHitConfirmed(in res);
                }
            }
        }

        private void DisableNavObstacleAndSlab()
        {
            if (navObstacle != null)
            {
                navObstacle.carving = false;
                navObstacle.enabled = false;
            }

            if (_slabCollider != null)
            {
                _slabCollider.enabled = false;
            }
            if (_slabMeshRenderer != null)
            {
                _slabMeshRenderer.enabled = false;
            }
            if (doorSlab != null)
            {
                doorSlab.gameObject.SetActive(false);
            }
        }

        private Vector3 GetSlabWorldCenter()
        {
            if (_slabCollider != null)
            {
                return _slabCollider.bounds.center;
            }
            if (doorSlab != null)
            {
                return doorSlab.position + Vector3.up * 1.12f;
            }
            return transform.position + Vector3.up * 1.12f;
        }

        private void DiscoverHierarchy()
        {
            List<Transform> discoveredSplinters = new List<Transform>(6);
            Transform[] all = GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == null || t == transform) continue;
                string n = t.name;

                if (doorFrame == null &&
                    (n.Equals("Door_Frame", StringComparison.OrdinalIgnoreCase) ||
                     n.Equals("DoorFrame", StringComparison.OrdinalIgnoreCase)))
                {
                    doorFrame = t;
                    BoxCollider frameBox = t.GetComponent<BoxCollider>();
                    if (frameBox != null) Destroy(frameBox);
                    t.gameObject.layer = TacOpsLayers.Environment;
                    continue;
                }

                if (doorSlab == null &&
                    (n.Equals("Door_Slab", StringComparison.OrdinalIgnoreCase) ||
                     n.Equals("DoorSlab", StringComparison.OrdinalIgnoreCase)))
                {
                    doorSlab = t;
                    continue;
                }

                if (n.IndexOf("Splinter", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    discoveredSplinters.Add(t);
                }
            }

            if ((splinterShards == null || splinterShards.Length == 0) && discoveredSplinters.Count > 0)
            {
                splinterShards = discoveredSplinters.ToArray();
            }

            HideSplinterTemplates();

            if (doorSlab != null)
            {
                doorSlab.gameObject.layer = TacOpsLayers.Destructible;
                doorSlab.gameObject.tag = TacOpsLayers.TagDestructible;
                _slabMeshFilter = doorSlab.GetComponent<MeshFilter>() ?? doorSlab.GetComponentInChildren<MeshFilter>(true);
                _slabMeshRenderer = doorSlab.GetComponent<MeshRenderer>() ?? doorSlab.GetComponentInChildren<MeshRenderer>(true);
                _slabCollider = doorSlab.GetComponent<Collider>();

                if (_slabCollider == null)
                {
                    BoxCollider box = doorSlab.gameObject.AddComponent<BoxCollider>();
                    if (_slabMeshFilter != null && _slabMeshFilter.sharedMesh != null)
                    {
                        Bounds b = _slabMeshFilter.sharedMesh.bounds;
                        box.center = b.center;
                        box.size = new Vector3(
                            Mathf.Max(0.10f, b.size.x),
                            Mathf.Max(0.50f, b.size.y),
                            Mathf.Max(0.08f, b.size.z));
                    }
                    else
                    {
                        box.center = new Vector3(0f, 1.14f, 0f);
                        box.size = new Vector3(1.22f, 2.28f, 0.10f);
                    }
                    _slabCollider = box;
                }
            }
            else
            {
                gameObject.layer = TacOpsLayers.Destructible;
                _slabCollider = GetComponent<Collider>();
                if (_slabCollider == null)
                {
                    BoxCollider box = gameObject.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 1.15f, 0f);
                    box.size = new Vector3(1.24f, 2.30f, 0.14f);
                    _slabCollider = box;
                }
            }
        }

        private void HideSplinterTemplates()
        {
            if (splinterShards == null) return;
            for (int i = 0; i < splinterShards.Length; i++)
            {
                Transform s = splinterShards[i];
                if (s == null) continue;
                Collider c = s.GetComponent<Collider>();
                if (c != null) c.enabled = false;
                s.gameObject.SetActive(false);
            }
        }

        private void ConfigureNavObstacle()
        {
            if (navObstacle == null)
            {
                navObstacle = GetComponent<NavMeshObstacle>();
                if (navObstacle == null)
                {
                    navObstacle = gameObject.AddComponent<NavMeshObstacle>();
                }
            }

            navObstacle.shape = NavMeshObstacleShape.Box;
            navObstacle.center = new Vector3(0f, 1.15f, 0f);
            navObstacle.size = new Vector3(1.26f, 2.30f, 0.20f);
            navObstacle.carving = true;
            navObstacle.carveOnlyStationary = true;
            navObstacle.carvingMoveThreshold = 0.1f;
            navObstacle.carvingTimeToStationary = 0.1f;
        }
    }
}
