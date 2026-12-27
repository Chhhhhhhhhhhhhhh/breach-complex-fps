using UnityEngine;
using TacOps.Contracts;

namespace TacOps.Destruction
{
    /// <summary>
    /// Individual breakable cell (Cell_R0C0..Cell_R3C2) or structural stud (Stud_0/Stud_1)
    /// owned by a composite <see cref="TacOpsDestructibleWall"/>.
    /// Implements IDamageable, ITacOpsPenetrable, and ITacOpsKickable.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsDestructibleCell : MonoBehaviour, IDamageable, ITacOpsPenetrable, ITacOpsKickable
    {
        private TacOpsDestructibleWall _parentWall;
        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private Collider _collider;

        private int _row = -1;
        private int _col = -1;
        private bool _isStud;
        private float _maxHealth = 75f;
        private float _currentHealth = 75f;
        private bool _isBroken;

        public TacOpsDestructibleWall ParentWall => _parentWall;
        public int Row => _row;
        public int Col => _col;
        public bool IsStud => _isStud;
        public bool IsBroken => _isBroken;

        // IDamageable
        public bool IsAlive => !_isBroken && _currentHealth > 0f;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => _maxHealth;

        // ITacOpsPenetrable — intact drywall/wood cells allow rifle/SMG/pistol penetration at 0.65x damage;
        // solid structural timber studs stop non-breaching small arms until shattered.
        public bool CanPenetrate(WeaponId weapon, float remainingDamage)
        {
            if (_isBroken)
            {
                return true;
            }
            if (_isStud)
            {
                return false;
            }
            return remainingDamage > 0.15f && weapon != WeaponId.Melee;
        }

        public float PenetrationDamageMultiplier => _parentWall != null ? _parentWall.PenetrationDamageMultiplier : 0.65f;
        public float MaxPenetrationThickness => 0.25f;

        public Vector3 WorldCenter => _collider != null ? _collider.bounds.center : transform.position;

        public void Initialize(TacOpsDestructibleWall owner, int row, int col, bool isStud, float maxHp)
        {
            _parentWall = owner;
            _row = row;
            _col = col;
            _isStud = isStud;
            _maxHealth = Mathf.Max(10f, maxHp);
            _currentHealth = _maxHealth;
            _isBroken = false;

            _meshFilter = GetComponent<MeshFilter>() ?? GetComponentInChildren<MeshFilter>(true);
            _meshRenderer = GetComponent<MeshRenderer>() ?? GetComponentInChildren<MeshRenderer>(true);
            _collider = GetComponent<Collider>();

            gameObject.layer = TacOpsLayers.Destructible;
            gameObject.tag = TacOpsLayers.TagDestructible;

            if (_collider == null)
            {
                BoxCollider box = gameObject.AddComponent<BoxCollider>();
                if (_meshFilter != null && _meshFilter.sharedMesh != null)
                {
                    Bounds b = _meshFilter.sharedMesh.bounds;
                    box.center = b.center;
                    box.size = new Vector3(
                        Mathf.Max(0.06f, b.size.x),
                        Mathf.Max(0.06f, b.size.y),
                        Mathf.Max(0.06f, b.size.z));
                }
                else
                {
                    box.size = isStud ? new Vector3(0.09f, 2.84f, 0.14f) : new Vector3(0.92f, 0.70f, 0.16f);
                }
                _collider = box;
            }
        }

        public HitResult ApplyDamage(in DamageInfo info)
        {
            if (_parentWall != null)
            {
                return _parentWall.HandleCellDamage(this, in info);
            }

            return ApplyDirectDamage(in info);
        }

        public void OnKicked(Vector3 kickOrigin, Vector3 kickDirection, float impulse, GameObject kicker)
        {
            DamageInfo kickDmg = new DamageInfo
            {
                Amount = _isStud ? 85f : 110f,
                Point = WorldCenter,
                Normal = -kickDirection,
                Direction = kickDirection,
                Impulse = Mathf.Max(18f, impulse),
                HitZone = HitZone.Torso,
                WeaponId = WeaponId.Melee,
                SourcePosition = kickOrigin,
                Attacker = kicker,
                IsPlayerSource = true,
                IsExplosive = false,
                IsMelee = true
            };

            if (_parentWall != null)
            {
                _parentWall.HandleCellKick(this, in kickDmg);
            }
            else
            {
                ApplyDirectDamage(in kickDmg);
            }
        }

        internal HitResult ApplyDirectDamage(in DamageInfo info)
        {
            SurfaceType surface = _parentWall != null ? _parentWall.WallSurfaceType : SurfaceType.Drywall;
            if (_isBroken)
            {
                return new HitResult
                {
                    Accepted = false,
                    SurfaceType = surface,
                    TargetName = _isStud ? "STUD" : "SOFT WALL",
                    HitPoint = info.Point
                };
            }

            float mult = 1.0f;
            if ((info.WeaponId == WeaponId.M870 || info.WeaponId == WeaponId.Chigurh))
            {
                mult = _isStud ? 2.6f : 3.2f;
            }
            else if (info.IsExplosive)
            {
                mult = _isStud ? 2.4f : 2.8f;
            }
            else if (info.IsMelee)
            {
                mult = _isStud ? 1.85f : 2.15f;
            }
            else if (_isStud)
            {
                // Studs resist small-arms rifle/SMG/pistol fire until shotgunned or blasted
                mult = 0.25f;
            }

            float dmg = Mathf.Max(0f, info.Amount) * mult;
            // Guaranteed crisp 1-hit shatter on directly melee-bashed soft drywall/wood panels
            if (info.IsMelee && !_isStud && info.Amount >= 50f)
            {
                dmg = Mathf.Max(dmg, _maxHealth + 1f);
            }
            _currentHealth = Mathf.Max(0f, _currentHealth - dmg);
            bool brokenNow = _currentHealth <= 0.001f;

            if (brokenNow)
            {
                Shatter(info.Direction, info.Point, Mathf.Max(4.5f, info.Impulse * 0.42f));
            }

            return new HitResult
            {
                Accepted = true,
                DamageDealt = dmg,
                Killed = brokenNow,
                IsHeadshot = false,
                HitZone = HitZone.Torso,
                SurfaceType = surface,
                TargetName = _isStud ? "WALL STUD" : "SOFT WALL",
                ScoreAwarded = 0,
                HitPoint = info.Point
            };
        }

        internal void Shatter(Vector3 impulseDir, Vector3 hitPoint, float impulseMagnitude)
        {
            if (_isBroken)
            {
                return;
            }

            if (LanRoom.Playing && LanRoom.Current.Host) LanRoom.Current.Wall(WorldCenter, impulseDir, impulseMagnitude);
            _isBroken = true;
            _currentHealth = 0f;

            Vector3 safeDir = impulseDir.sqrMagnitude > 0.001f ? impulseDir.normalized : transform.forward;
            Vector3 launchImpulse = safeDir * Mathf.Clamp(impulseMagnitude, 3.5f, 16f)
                + Vector3.up * Random.Range(0.9f, 2.4f)
                + Random.insideUnitSphere * 1.4f;

            if (_meshFilter != null || _meshRenderer != null)
            {
                TacOpsDebrisPool.SpawnDebrisShard(_meshFilter, _meshRenderer, launchImpulse, hitPoint, 6.5f);
            }

            if (_meshRenderer != null)
            {
                _meshRenderer.enabled = false;
            }
            if (_collider != null)
            {
                _collider.enabled = false;
            }
        }

        internal void RestoreIntact()
        {
            _isBroken = false;
            _currentHealth = _maxHealth;
            if (_meshRenderer != null)
            {
                _meshRenderer.enabled = true;
            }
            if (_collider != null)
            {
                _collider.enabled = true;
            }
        }
    }
}
