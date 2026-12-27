using System;
using System.Collections.Generic;
using UnityEngine;
using TacOps.Contracts;
using TacOps.UI;

namespace TacOps.Destruction
{
    /// <summary>
    /// Breakable wooden supply crate (Prop_WoodCrate.fbx: Crate_Intact + Crate_Plank_00..05 / PlankShard_0..5).
    /// Implements IDamageable, ITacOpsGrabbable, and ITacOpsKickable.
    /// Shatters cleanly into 6 pooled Layer 15 wood planks on heavy shots, shotgun blast, explosion,
    /// heavy kick, or high-speed thrown impact!
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsBreakableCrate : MonoBehaviour, IDamageable, ITacOpsGrabbable, ITacOpsKickable
    {
        private static readonly List<TacOpsBreakableCrate> ActiveCrates = new List<TacOpsBreakableCrate>(24);

        [Header("Crate Vitals & Physics")]
        [SerializeField] private float massKg = 14f;
        [Min(10f)] [SerializeField] private float maxHealth = 58f;
        [SerializeField] private float shatterImpactSpeed = 10.5f;

        [Header("Scene Wiring (Auto-Discovered if Null)")]
        [SerializeField] private Rigidbody body;
        [SerializeField] private Transform intactMeshRoot;
        [SerializeField] private Transform[] plankShards = Array.Empty<Transform>();

        private float _currentHealth;
        private bool _isBroken;
        private bool _isHeld;
        private float _thrownUntilTime = -10f;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private Collider _crateCollider;
        private Renderer[] _intactRenderers = Array.Empty<Renderer>();

        // IDamageable
        public bool IsAlive => !_isBroken && _currentHealth > 0f;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;

        // ITacOpsGrabbable
        public bool CanGrab => !_isBroken && !_isHeld;
        public float MassKg => massKg;
        public string GrabPromptLabel => TacOpsLoc.Get(LocKey.PropNameCrate);
        public Rigidbody Body => body;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            ActiveCrates.Clear();
        }

        public static void ResetAllCrates()
        {
            for (int i = 0; i < ActiveCrates.Count; i++)
            {
                if (ActiveCrates[i] != null)
                {
                    ActiveCrates[i].ResetCrate();
                }
            }
        }

        private void Awake()
        {
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
            DiscoverAndConfigure();
            _currentHealth = maxHealth;
            _isBroken = false;
        }

        private void OnEnable()
        {
            if (!ActiveCrates.Contains(this))
            {
                ActiveCrates.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveCrates.Remove(this);
        }

        public void OnGrabbed(GameObject holder)
        {
            _isHeld = true;
            _thrownUntilTime = -10f;
        }

        public void OnReleased(Vector3 releaseVelocity, bool wasThrown)
        {
            _isHeld = false;
            if (wasThrown)
            {
                _thrownUntilTime = Time.time + 2.5f;
            }
        }

        public void OnKicked(Vector3 kickOrigin, Vector3 kickDirection, float impulse, GameObject kicker)
        {
            if (_isBroken) return;

            Vector3 dir = kickDirection.sqrMagnitude > 0.001f ? kickDirection.normalized : transform.forward;
            _currentHealth -= 35f;

            if (_currentHealth <= 0.001f)
            {
                Shatter(dir, GetWorldCenter(), 12.5f);
            }
            else if (body != null)
            {
                body.isKinematic = false;
                body.WakeUp();
                body.linearVelocity = dir * 15.5f + Vector3.up * 2.4f;
                body.angularVelocity = Vector3.Cross(Vector3.up, dir) * 6.5f;
                _thrownUntilTime = Time.time + 2.2f;
            }
        }

        public HitResult ApplyDamage(in DamageInfo info)
        {
            if (_isBroken)
            {
                return new HitResult
                {
                    Accepted = false,
                    SurfaceType = SurfaceType.Wood,
                    TargetName = "WOOD CRATE",
                    HitPoint = info.Point
                };
            }

            float mult = (info.WeaponId == WeaponId.M870 || info.WeaponId == WeaponId.Chigurh) ? 2.8f : (info.IsExplosive ? 2.5f : 1.0f);
            float dmg = Mathf.Max(0f, info.Amount) * mult;
            _currentHealth = Mathf.Max(0f, _currentHealth - dmg);
            bool killed = _currentHealth <= 0.001f;

            if (killed)
            {
                Shatter(info.Direction, info.Point, info.IsExplosive ? 14f : 9.5f);
            }
            else if (body != null && !body.isKinematic)
            {
                body.WakeUp();
                body.AddForceAtPosition(info.Direction * Mathf.Min(info.Impulse * 0.45f, 8f), info.Point, ForceMode.Impulse);
            }

            return new HitResult
            {
                Accepted = true,
                DamageDealt = dmg,
                Killed = killed,
                IsHeadshot = false,
                HitZone = HitZone.Torso,
                SurfaceType = SurfaceType.Wood,
                TargetName = "WOOD CRATE",
                ScoreAwarded = 0,
                HitPoint = info.Point
            };
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (LanRoom.InRound && !LanRoom.Current.Host) return;
            if (_isBroken || _isHeld || collision == null) return;
            if (Time.time <= _thrownUntilTime && collision.relativeVelocity.magnitude >= shatterImpactSpeed)
            {
                Vector3 hitPt = collision.contactCount > 0 ? collision.GetContact(0).point : GetWorldCenter();
                Shatter(-collision.relativeVelocity.normalized, hitPt, Mathf.Clamp(collision.relativeVelocity.magnitude * 0.85f, 8f, 15f));
            }
        }

        public void Shatter(Vector3 impulseDir, Vector3 impactPoint, float baseImpulse = 10f)
        {
            if (_isBroken)
            {
                return;
            }

            if (LanRoom.Playing) LanRoom.Current.Prop(this, impulseDir, baseImpulse);
            _isBroken = true;
            _isHeld = false;
            _currentHealth = 0f;

            Vector3 dir = impulseDir.sqrMagnitude > 0.001f ? impulseDir.normalized : transform.forward;
            Vector3 center = impactPoint != Vector3.zero ? impactPoint : GetWorldCenter();

            if (plankShards != null && plankShards.Length > 0)
            {
                for (int i = 0; i < plankShards.Length; i++)
                {
                    Transform shard = plankShards[i];
                    if (shard == null) continue;
                    Vector3 outDir = shard.position - center;
                    Vector3 imp = (dir * 0.65f + (outDir.sqrMagnitude > 0.001f ? outDir.normalized * 0.35f : Vector3.zero)) * baseImpulse
                        + Vector3.up * UnityEngine.Random.Range(1.2f, 3.0f)
                        + UnityEngine.Random.insideUnitSphere * 1.8f;
                    TacOpsDebrisPool.SpawnDebrisFromTransform(shard, imp, center, 6.5f);
                }
            }
            else if (intactMeshRoot != null)
            {
                TacOpsDebrisPool.SpawnDebrisFromTransform(intactMeshRoot, dir * baseImpulse + Vector3.up * 2.0f, center, 6.0f);
            }

            SetIntactActive(false);
            TacOpsBreachAudio.Play(TacOpsBreachAudio.WoodBreak, center, 0.95f);
            TacOpsServices.Vfx?.SpawnImpact(center, -dir, SurfaceType.Wood);
        }

        public void ResetCrate()
        {
            _isBroken = false;
            _isHeld = false;
            _thrownUntilTime = -10f;
            _currentHealth = maxHealth;

            TacOpsLayers.SetLayerRecursively(gameObject, TacOpsLayers.Destructible);
            transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);
            SetIntactActive(true);
            HidePlankTemplates();

            if (body != null)
            {
                body.isKinematic = false;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        private Vector3 GetWorldCenter()
        {
            if (_crateCollider != null) return _crateCollider.bounds.center;
            return transform.position + Vector3.up * 0.38f;
        }

        private void SetIntactActive(bool active)
        {
            if (_intactRenderers != null)
            {
                for (int i = 0; i < _intactRenderers.Length; i++)
                {
                    if (_intactRenderers[i] != null) _intactRenderers[i].enabled = active;
                }
            }
            if (_crateCollider != null)
            {
                _crateCollider.enabled = active;
            }
            if (body != null)
            {
                if (!active)
                {
                    if (!body.isKinematic)
                    {
                        body.linearVelocity = Vector3.zero;
                        body.angularVelocity = Vector3.zero;
                    }
                    body.isKinematic = true;
                }
                else
                {
                    body.isKinematic = false;
                }
            }
        }

        private void DiscoverAndConfigure()
        {
            TacOpsLayers.SetLayerRecursively(gameObject, TacOpsLayers.Destructible);
            gameObject.tag = TacOpsLayers.TagDestructible;

            List<Transform> discoveredPlanks = new List<Transform>(6);
            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == null || t == transform) continue;
                string n = t.name;

                if (intactMeshRoot == null &&
                    (n.Equals("Crate_Intact", StringComparison.OrdinalIgnoreCase) ||
                     n.Equals("CrateIntact", StringComparison.OrdinalIgnoreCase)))
                {
                    intactMeshRoot = t;
                    continue;
                }

                if (n.IndexOf("Plank", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Shard", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    discoveredPlanks.Add(t);
                }
            }

            if ((plankShards == null || plankShards.Length == 0) && discoveredPlanks.Count > 0)
            {
                plankShards = discoveredPlanks.ToArray();
            }

            HidePlankTemplates();

            if (intactMeshRoot != null)
            {
                _intactRenderers = intactMeshRoot.GetComponentsInChildren<Renderer>(true);
            }
            else
            {
                _intactRenderers = GetComponentsInChildren<Renderer>(false);
            }

            if (body == null)
            {
                body = GetComponent<Rigidbody>() ?? gameObject.AddComponent<Rigidbody>();
            }
            body.mass = massKg;
            body.linearDamping = 0.35f;
            body.angularDamping = 0.55f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.useGravity = true;
            body.isKinematic = false;

            _crateCollider = GetComponent<Collider>();
            if (_crateCollider == null)
            {
                BoxCollider box = gameObject.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.375f, 0f);
                box.size = new Vector3(0.75f, 0.75f, 0.75f);
                _crateCollider = box;
            }
        }

        private void HidePlankTemplates()
        {
            if (plankShards == null) return;
            for (int i = 0; i < plankShards.Length; i++)
            {
                Transform p = plankShards[i];
                if (p == null) continue;
                Collider c = p.GetComponent<Collider>();
                if (c != null) c.enabled = false;
                p.gameObject.SetActive(false);
            }
        }
    }
}
