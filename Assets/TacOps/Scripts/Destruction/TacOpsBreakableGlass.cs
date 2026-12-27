using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TacOps.Contracts;

namespace TacOps.Destruction
{
    /// <summary>
    /// Tempered architectural window / interior glass partition (Glass_Frame/WindowFrame + Glass_Pane_Intact/GlassPane
    /// + Glass_Shard_00..07/GlassShard_0..7).
    /// 1 bullet (with 0.85x penetration pass-through!), kick, thrown prop impact, or sprint/slide-through shatters
    /// GlassPane into 8 sparkling Layer 15 flying shards with GlassShatter SFX.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsBreakableGlass : MonoBehaviour, IDamageable, ITacOpsPenetrable, ITacOpsKickable
    {
        private static readonly List<TacOpsBreakableGlass> ActiveGlass = new List<TacOpsBreakableGlass>(24);

        [Header("Glass Vitals")]
        [Min(1f)] [SerializeField] private float maxHealth = 15f;
        [SerializeField] private float minPropImpactSpeedToShatter = 3.2f;

        [Header("Scene Wiring (Auto-Discovered if Null)")]
        [SerializeField] private Transform windowFrame;
        [SerializeField] private Transform glassPane;
        [SerializeField] private Transform[] glassShards = Array.Empty<Transform>();

        private float _currentHealth;
        private bool _isShattered;
        private Collider _paneCollider;
        private NavMeshObstacle _paneObstacle;
        private MeshRenderer _paneRenderer;
        private MeshFilter _paneMeshFilter;

        public bool IsAlive => !_isShattered && _currentHealth > 0f;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;
        public bool IsShattered => _isShattered;

        // ITacOpsPenetrable: Bullets punch cleanly through tempered glass at 0.85x damage
        public bool CanPenetrate(WeaponId weapon, float remainingDamage) => true;
        public float PenetrationDamageMultiplier => 0.85f;
        public float MaxPenetrationThickness => 0.08f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            ActiveGlass.Clear();
        }

        public static void ResetAllGlass()
        {
            for (int i = 0; i < ActiveGlass.Count; i++)
            {
                if (ActiveGlass[i] != null)
                {
                    ActiveGlass[i].ResetGlass();
                }
            }
        }

        private void Awake()
        {
            DiscoverHierarchy();
            // Low transoms at the station and store can be vaulted after a
            // breach. Steer bots and the circuit guide through open doors
            // while the panel is intact, without blocking routes upstairs.
            if (TacOpsMapCatalog.IsDistrict(gameObject.scene.name) && _paneCollider is BoxCollider pane)
            {
                var bounds = pane.bounds;
                var foot = bounds.center - Vector3.up * bounds.extents.y;
                if (NavMesh.SamplePosition(foot, out var at, .58f, NavMesh.AllAreas)
                    && Mathf.Abs(at.position.y-foot.y) < .53f)
                {
                    _paneObstacle = pane.gameObject.GetComponent<NavMeshObstacle>();
                    if (!_paneObstacle) _paneObstacle = pane.gameObject.AddComponent<NavMeshObstacle>();
                    _paneObstacle.shape = NavMeshObstacleShape.Box;
                    _paneObstacle.size = new Vector3(pane.size.x,pane.size.y,.115f);
                    _paneObstacle.center = pane.center;
                    _paneObstacle.carving = true;
                    _paneObstacle.carveOnlyStationary = false;
                }
            }
            _currentHealth = maxHealth;
            _isShattered = false;
        }

        private void OnEnable()
        {
            if (!ActiveGlass.Contains(this))
            {
                ActiveGlass.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveGlass.Remove(this);
        }

        public HitResult ApplyDamage(in DamageInfo info)
        {
            if (_isShattered)
            {
                return new HitResult
                {
                    Accepted = false,
                    SurfaceType = SurfaceType.Glass,
                    TargetName = "GLASS",
                    HitPoint = info.Point
                };
            }

            float dmg = Mathf.Max(0f, info.Amount);
            _currentHealth = Mathf.Max(0f, _currentHealth - dmg);
            bool killed = _currentHealth <= 0.001f || dmg >= 10f || info.IsExplosive || info.IsMelee;

            if (killed)
            {
                Shatter(info.Direction, info.Point, info.IsExplosive ? 13f : 8.5f);
            }

            return new HitResult
            {
                Accepted = true,
                DamageDealt = dmg,
                Killed = killed,
                IsHeadshot = false,
                HitZone = HitZone.Torso,
                SurfaceType = SurfaceType.Glass,
                TargetName = "TEMPERED GLASS",
                ScoreAwarded = 0,
                HitPoint = info.Point
            };
        }

        public void OnKicked(Vector3 kickOrigin, Vector3 kickDirection, float impulse, GameObject kicker)
        {
            if (_isShattered) return;
            Shatter(kickDirection, GetPaneWorldCenter(), Mathf.Clamp(impulse * 0.45f, 7f, 14f));
        }

        public void Shatter(Vector3 impulseDir, Vector3 impactPoint, float baseImpulse = 8.5f)
        {
            if (_isShattered)
            {
                return;
            }

            if (LanRoom.Playing) LanRoom.Current.Prop(this, impulseDir, baseImpulse);
            _isShattered = true;
            _currentHealth = 0f;

            Vector3 dir = impulseDir.sqrMagnitude > 0.001f ? impulseDir.normalized : transform.forward;
            Vector3 center = impactPoint != Vector3.zero ? impactPoint : GetPaneWorldCenter();

            if (_paneCollider != null) _paneCollider.enabled = false;
            if (_paneObstacle) _paneObstacle.enabled = false;
            if (_paneRenderer != null) _paneRenderer.enabled = false;
            if (glassPane != null) glassPane.gameObject.SetActive(false);

            if (glassShards != null && glassShards.Length > 0)
            {
                for (int i = 0; i < glassShards.Length; i++)
                {
                    Transform shard = glassShards[i];
                    if (shard == null) continue;
                    Vector3 outDir = shard.position - center;
                    Vector3 imp = (dir * 0.72f + (outDir.sqrMagnitude > 0.001f ? outDir.normalized * 0.28f : Vector3.zero)) * baseImpulse
                        + Vector3.up * UnityEngine.Random.Range(0.6f, 2.2f)
                        + UnityEngine.Random.insideUnitSphere * 1.6f;
                    TacOpsDebrisPool.SpawnDebrisFromTransform(shard, imp, center, 5.5f);
                }
            }
            else if (_paneMeshFilter != null || _paneRenderer != null)
            {
                TacOpsDebrisPool.SpawnDebrisShard(_paneMeshFilter, _paneRenderer, dir * baseImpulse, center, 5.0f);
            }

            TacOpsBreachAudio.Play(TacOpsBreachAudio.GlassShatter, center, 1.0f);
            TacOpsServices.Vfx?.SpawnImpact(center, -dir, SurfaceType.Glass);
        }

        public void ResetGlass()
        {
            _isShattered = false;
            _currentHealth = maxHealth;

            if (glassPane != null) glassPane.gameObject.SetActive(true);
            if (_paneRenderer != null) _paneRenderer.enabled = true;
            if (_paneCollider != null) _paneCollider.enabled = true;
            if (_paneObstacle) _paneObstacle.enabled = true;
            HideShardTemplates();
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (LanRoom.InRound && !LanRoom.Current.Host) return;
            if (_isShattered || collision == null) return;
            if (collision.relativeVelocity.magnitude >= minPropImpactSpeedToShatter)
            {
                Vector3 hitPt = collision.contactCount > 0 ? collision.GetContact(0).point : GetPaneWorldCenter();
                Shatter(-collision.relativeVelocity.normalized, hitPt, Mathf.Clamp(collision.relativeVelocity.magnitude, 6f, 14f));
            }
        }

        private Vector3 GetPaneWorldCenter()
        {
            if (_paneCollider != null) return _paneCollider.bounds.center;
            if (glassPane != null) return glassPane.position;
            return transform.position + Vector3.up * 0.9f;
        }

        private void DiscoverHierarchy()
        {
            List<Transform> discoveredShards = new List<Transform>(8);
            Transform[] all = GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == null || t == transform) continue;
                string n = t.name;

                if (windowFrame == null &&
                    (n.Equals("Glass_Frame", StringComparison.OrdinalIgnoreCase) ||
                     n.Equals("WindowFrame", StringComparison.OrdinalIgnoreCase)))
                {
                    windowFrame = t;
                    BoxCollider frameBox = t.GetComponent<BoxCollider>();
                    if (frameBox != null) Destroy(frameBox);
                    t.gameObject.layer = TacOpsLayers.Environment;
                    continue;
                }

                if (glassPane == null &&
                    (n.Equals("Glass_Pane_Intact", StringComparison.OrdinalIgnoreCase) ||
                     n.Equals("GlassPane", StringComparison.OrdinalIgnoreCase)))
                {
                    glassPane = t;
                    continue;
                }

                if (n.IndexOf("Glass_Shard", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("GlassShard", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    discoveredShards.Add(t);
                }
            }

            if ((glassShards == null || glassShards.Length == 0) && discoveredShards.Count > 0)
            {
                glassShards = discoveredShards.ToArray();
            }

            HideShardTemplates();

            if (glassPane != null)
            {
                glassPane.gameObject.layer = TacOpsLayers.Destructible;
                glassPane.gameObject.tag = TacOpsLayers.TagDestructible;
                _paneMeshFilter = glassPane.GetComponent<MeshFilter>() ?? glassPane.GetComponentInChildren<MeshFilter>(true);
                _paneRenderer = glassPane.GetComponent<MeshRenderer>() ?? glassPane.GetComponentInChildren<MeshRenderer>(true);
                _paneCollider = glassPane.GetComponent<Collider>();

                if (_paneCollider == null)
                {
                    BoxCollider box = glassPane.gameObject.AddComponent<BoxCollider>();
                    if (_paneMeshFilter != null && _paneMeshFilter.sharedMesh != null)
                    {
                        Bounds b = _paneMeshFilter.sharedMesh.bounds;
                        box.center = b.center;
                        box.size = new Vector3(
                            Mathf.Max(0.10f, b.size.x),
                            Mathf.Max(0.10f, b.size.y),
                            Mathf.Max(0.06f, b.size.z));
                    }
                    else
                    {
                        box.center = new Vector3(0f, 0.90f, 0f);
                        box.size = new Vector3(2.26f, 1.66f, 0.08f);
                    }
                    _paneCollider = box;
                }
            }
            else
            {
                gameObject.layer = TacOpsLayers.Destructible;
                _paneCollider = GetComponent<Collider>();
                if (_paneCollider == null)
                {
                    BoxCollider box = gameObject.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 0.90f, 0f);
                    box.size = new Vector3(2.26f, 1.66f, 0.08f);
                    _paneCollider = box;
                }
            }
        }

        private void HideShardTemplates()
        {
            if (glassShards == null) return;
            for (int i = 0; i < glassShards.Length; i++)
            {
                Transform s = glassShards[i];
                if (s == null) continue;
                Collider c = s.GetComponent<Collider>();
                if (c != null) c.enabled = false;
                s.gameObject.SetActive(false);
            }
        }
    }
}
