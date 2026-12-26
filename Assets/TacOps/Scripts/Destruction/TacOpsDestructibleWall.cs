using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TacOps.Contracts;
using TacOps.VFX;

namespace TacOps.Destruction
{
    public enum SoftWallKind
    {
        Drywall = 0,
        Wood = 1
    }

    /// <summary>
    /// Composite 3x4 modular soft wall (Frame_Outer + Stud_0/1 + Cell_R0C0..Cell_R3C2).
    /// - Rifle/SMG rounds punch peephole cells (~2-3 hits/cell) and penetrate intact cells at 0.65x damage.
    /// - M870 shotgun blasts (3.2x breach bonus + 0.95m splash) and explosives (2.5m splash) shatter
    ///   adjacent cells + structural studs into pooled Layer 15 flying debris shards.
    /// - Auto-clears ankle-high R0 slivers whenever R1+R2 open above them.
    /// - Disables the wall's single carving NavMeshObstacle the instant >= 2 adjacent lower/mid columns
    ///   clear, enabling AI squads to flank dynamically through player-made breach holes with zero stutter.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsDestructibleWall : MonoBehaviour, ITacOpsPenetrable, ITacOpsKickable
    {
        private static readonly List<TacOpsDestructibleWall> ActiveWalls = new List<TacOpsDestructibleWall>(32);

        private const int Rows = 4;
        private const int Cols = 3;

        [Header("Wall Material & Tuning")]
        [SerializeField] private SoftWallKind wallKind = SoftWallKind.Drywall;
        [SerializeField] private bool autoDetectKindFromName = true;
        [Min(10f)] [SerializeField] private float drywallCellHp = 75f;
        [Min(10f)] [SerializeField] private float woodCellHp = 90f;
        [Min(20f)] [SerializeField] private float studHp = 140f;
        [Range(0.2f, 0.95f)] [SerializeField] private float penetrationDamageMultiplier = 0.65f;

        [Header("Breach Splash Radii")]
        [SerializeField] private float shotgunCloseRangeMeters = 7.5f;
        [SerializeField] private float shotgunSplashRadius = 1.05f;
        [SerializeField] private float explosionSplashRadius = 2.55f;
        [SerializeField] private float kickSplashRadius = 0.85f;
        [SerializeField] private float meleeSplashRadius = 0.84f;

        [Header("Single NavMesh Obstacle (Auto-Un-Carved on Walk-Through Breach)")]
        [SerializeField] private NavMeshObstacle navObstacle;
        [SerializeField] private Vector3 obstacleCenter = new Vector3(0f, 1.48f, 0f);
        [SerializeField] private Vector3 obstacleSize = new Vector3(2.86f, 2.92f, 0.24f);

        private readonly TacOpsDestructibleCell[,] _grid = new TacOpsDestructibleCell[Rows, Cols];
        private readonly List<TacOpsDestructibleCell> _allPieces = new List<TacOpsDestructibleCell>(16);
        private bool _isBreachedWalkable;
        private float _lastBreakAudioTime = -10f;
        private int _lastShotgunSplashFrame = -10;
        private int _lastExplosionSplashFrame = -10;

        public SoftWallKind WallKind => wallKind;
        public SurfaceType WallSurfaceType => wallKind == SoftWallKind.Wood ? SurfaceType.Wood : SurfaceType.Drywall;
        public bool IsBreachedWalkable => _isBreachedWalkable;
        public float PenetrationDamageMultiplier => penetrationDamageMultiplier;
        public float MaxPenetrationThickness => 0.25f;

        public bool CanPenetrate(WeaponId weapon, float remainingDamage)
        {
            return remainingDamage > 0.15f && weapon != WeaponId.Melee;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            ActiveWalls.Clear();
        }

        public static void ResetAllWalls()
        {
            for (int i = 0; i < ActiveWalls.Count; i++)
            {
                if (ActiveWalls[i] != null)
                {
                    ActiveWalls[i].ResetWall();
                }
            }
        }

        public void ConfigureKind(SoftWallKind kind)
        {
            wallKind = kind;
            autoDetectKindFromName = false;
        }

        private void Awake()
        {
            if (autoDetectKindFromName && gameObject.name.IndexOf("Wood", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                wallKind = SoftWallKind.Wood;
            }

            DiscoverAndWireHierarchy();
            ConfigureNavObstacle();
        }

        private void OnEnable()
        {
            if (!ActiveWalls.Contains(this))
            {
                ActiveWalls.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveWalls.Remove(this);
        }

        public void OnKicked(Vector3 kickOrigin, Vector3 kickDirection, float impulse, GameObject kicker)
        {
            // Find closest intact cell to the kick ray/origin and breach it
            TacOpsDestructibleCell closest = null;
            float bestDistSq = float.MaxValue;
            Vector3 probe = kickOrigin + kickDirection.normalized * 1.4f;

            for (int i = 0; i < _allPieces.Count; i++)
            {
                TacOpsDestructibleCell piece = _allPieces[i];
                if (piece == null || piece.IsBroken) continue;
                float dSq = (piece.WorldCenter - probe).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    closest = piece;
                }
            }

            if (closest != null)
            {
                closest.OnKicked(kickOrigin, kickDirection, impulse, kicker);
            }
        }

        internal HitResult HandleCellDamage(TacOpsDestructibleCell hitCell, in DamageInfo info)
        {
            HitResult primaryResult = hitCell.ApplyDirectDamage(in info);
            bool anyBroken = primaryResult.Killed;

            float hitDist = Vector3.Distance(info.SourcePosition, info.Point);

            if (info.IsExplosive)
            {
                // Avoid re-running full sibling splash multiple times within the exact same explosion frame
                if (_lastExplosionSplashFrame != Time.frameCount)
                {
                    _lastExplosionSplashFrame = Time.frameCount;
                    anyBroken |= ApplySiblingSplash(hitCell, info.Point, explosionSplashRadius, info.Amount * 0.92f, info);
                }
            }
            else if ((info.WeaponId == WeaponId.M870 || info.WeaponId == WeaponId.Chigurh) && hitDist <= shotgunCloseRangeMeters)
            {
                // Spread close-range 12-gauge blast shockwave across neighboring cells + studs!
                if (_lastShotgunSplashFrame != Time.frameCount)
                {
                    _lastShotgunSplashFrame = Time.frameCount;
                    anyBroken |= ApplySiblingSplash(hitCell, info.Point, shotgunSplashRadius, info.Amount * 2.1f, info);
                }
                else
                {
                    // Additional pellets in the same shot still help punch through studs and adjacent cells
                    anyBroken |= ApplySiblingSplash(hitCell, info.Point, shotgunSplashRadius * 0.65f, info.Amount * 0.85f, info);
                }
            }

            else if (info.IsMelee)
            {
                // Melee bashing a soft wood/drywall panel punches a clean peek-hole with modest sibling splash
                // (and if the player strikes a stud, still shatters the immediately adjacent drywall/wood panel).
                float siblingBase = hitCell.IsStud ? Mathf.Max(info.Amount * 0.95f, 60f) : Mathf.Max(info.Amount * 0.72f, 44f);
                anyBroken |= ApplySiblingSplash(hitCell, info.Point, meleeSplashRadius, siblingBase, info);
            }

            if (anyBroken)
            {
                EnforceBottomLipForgiveness(info.Direction, info.Point);
                EvaluateWalkThroughBreach();
                PlayWallBreakFeedback(info.Point, info.Direction, info.IsExplosive || (info.WeaponId == WeaponId.M870 || info.WeaponId == WeaponId.Chigurh) || info.IsMelee);
            }

            return primaryResult;
        }

        internal void HandleCellKick(TacOpsDestructibleCell hitCell, in DamageInfo kickInfo)
        {
            HitResult res = hitCell.ApplyDirectDamage(in kickInfo);
            bool anyBroken = res.Killed;
            anyBroken |= ApplySiblingSplash(hitCell, kickInfo.Point, kickSplashRadius, 65f, kickInfo);

            if (anyBroken)
            {
                EnforceBottomLipForgiveness(kickInfo.Direction, kickInfo.Point);
                EvaluateWalkThroughBreach();
                PlayWallBreakFeedback(kickInfo.Point, kickInfo.Direction, heavy: true);
            }
        }

        public void ResetWall()
        {
            for (int i = 0; i < _allPieces.Count; i++)
            {
                if (_allPieces[i] != null)
                {
                    _allPieces[i].RestoreIntact();
                }
            }

            _isBreachedWalkable = false;
            if (navObstacle != null)
            {
                navObstacle.enabled = true;
                navObstacle.carving = true;
            }
        }

        private bool ApplySiblingSplash(
            TacOpsDestructibleCell originCell,
            Vector3 center,
            float radius,
            float baseDamage,
            in DamageInfo sourceInfo)
        {
            bool anyBroken = false;
            int secondaryDustSpawns = 0;
            float rSqr = radius * radius;

            for (int i = 0; i < _allPieces.Count; i++)
            {
                TacOpsDestructibleCell sibling = _allPieces[i];
                if (sibling == null || sibling == originCell || sibling.IsBroken)
                {
                    continue;
                }

                Vector3 delta = sibling.WorldCenter - center;
                float distSq = delta.sqrMagnitude;
                if (distSq > rSqr)
                {
                    continue;
                }

                float falloff = 1f - Mathf.Clamp01(Mathf.Sqrt(distSq) / Mathf.Max(0.1f, radius));
                DamageInfo splash = sourceInfo;
                splash.Amount = baseDamage * Mathf.Lerp(0.35f, 1.0f, falloff);
                splash.Point = sibling.WorldCenter;
                if (delta.sqrMagnitude > 0.001f)
                {
                    splash.Direction = (sourceInfo.Direction * 0.65f + delta.normalized * 0.35f).normalized;
                }

                HitResult subRes = sibling.ApplyDirectDamage(in splash);
                if (subRes.Killed)
                {
                    anyBroken = true;
                    if (secondaryDustSpawns < 2 && TacOpsServices.Vfx is TacOpsVfxManager splashVfx)
                    {
                        secondaryDustSpawns++;
                        splashVfx.SpawnBreachFractureDust(sibling.WorldCenter, splash.Direction, WallSurfaceType, heavy: false);
                    }
                }
            }

            return anyBroken;
        }

        /// <summary>
        /// Guarantees players and AI never snag ankles on a low R0 sliver once R1 and R2 above it are cleared.
        /// </summary>
        private void EnforceBottomLipForgiveness(Vector3 impulseDir, Vector3 hitPoint)
        {
            for (int c = 0; c < Cols; c++)
            {
                TacOpsDestructibleCell r0 = _grid[0, c];
                TacOpsDestructibleCell r1 = _grid[1, c];
                TacOpsDestructibleCell r2 = _grid[2, c];
                if (r0 != null && !r0.IsBroken && IsCellCleared(r1) && IsCellCleared(r2))
                {
                    r0.Shatter(impulseDir, hitPoint, 7.5f);
                }
            }
        }

        /// <summary>
        /// Disables the wall's single carving NavMeshObstacle once any 2 adjacent columns (C0+C1 or C1+C2)
        /// have R0+R1+R2 cleared (walk-through >= 1.84m W x 2.10m H), or >= 60% of cells are gone.
        /// </summary>
        private void EvaluateWalkThroughBreach()
        {
            if (_isBreachedWalkable)
            {
                return;
            }

            bool col0Open = IsColumnWalkable(0);
            bool col1Open = IsColumnWalkable(1);
            bool col2Open = IsColumnWalkable(2);

            bool twoAdjacentOpen = (col0Open && col1Open) || (col1Open && col2Open);
            if (!twoAdjacentOpen && _allPieces.Count > 0)
            {
                int brokenCount = 0;
                for (int i = 0; i < _allPieces.Count; i++)
                {
                    if (_allPieces[i] != null && _allPieces[i].IsBroken)
                    {
                        brokenCount++;
                    }
                }
                if (brokenCount >= Mathf.CeilToInt(_allPieces.Count * 0.65f))
                {
                    twoAdjacentOpen = true;
                }
            }

            if (twoAdjacentOpen)
            {
                _isBreachedWalkable = true;

                // Also clear intervening stud between the two open columns if still standing so NavMeshAgent never snags
                if (col0Open && col1Open) ClearStudByName("Stud_0");
                if (col1Open && col2Open) ClearStudByName("Stud_1");

                if (navObstacle != null)
                {
                    navObstacle.carving = false;
                    navObstacle.enabled = false;
                }
            }
        }

        private bool IsColumnWalkable(int col)
        {
            return IsCellCleared(_grid[0, col]) && IsCellCleared(_grid[1, col]) && IsCellCleared(_grid[2, col]);
        }

        private static bool IsCellCleared(TacOpsDestructibleCell cell)
        {
            return cell == null || cell.IsBroken;
        }

        private void ClearStudByName(string studName)
        {
            for (int i = 0; i < _allPieces.Count; i++)
            {
                TacOpsDestructibleCell p = _allPieces[i];
                if (p != null && p.IsStud && !p.IsBroken &&
                    p.name.IndexOf(studName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    p.Shatter(transform.forward, p.WorldCenter, 6.0f);
                }
            }
        }

        private void PlayWallBreakFeedback(Vector3 worldPos, Vector3 breakDirection, bool heavy)
        {
            Vector3 safeDir = breakDirection.sqrMagnitude > 0.001f ? breakDirection.normalized : transform.forward;
            if (TacOpsServices.Vfx is TacOpsVfxManager vfxMgr)
            {
                // Brief directional gypsum / wood-splinter fracture puff strictly on cell break (ZERO orphan bullet decal!)
                vfxMgr.SpawnBreachFractureDust(worldPos, safeDir, WallSurfaceType, heavy);
            }

            if (Time.time - _lastBreakAudioTime < 0.08f)
            {
                return;
            }
            _lastBreakAudioTime = Time.time;

            string key = wallKind == SoftWallKind.Wood
                ? TacOpsBreachAudio.WoodBreak
                : TacOpsBreachAudio.DrywallBreak;
            TacOpsBreachAudio.Play(key, worldPos, heavy ? 1.0f : 0.82f);

            if (heavy)
            {
                TacOpsEvents.RaiseCameraImpulseRequested(0.22f, worldPos);
            }
        }

        private void DiscoverAndWireHierarchy()
        {
            _allPieces.Clear();
            Array.Clear(_grid, 0, _grid.Length);

            float cellHp = wallKind == SoftWallKind.Wood ? woodCellHp : drywallCellHp;
            Transform[] children = GetComponentsInChildren<Transform>(true);

            for (int i = 0; i < children.Length; i++)
            {
                Transform child = children[i];
                if (child == null || child == transform) continue;

                string n = child.name;
                if (n.IndexOf("Frame_Outer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("FrameOuter", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    // Outer structural frame remains intact; remove any accidental full-wall blocking BoxCollider on it
                    BoxCollider frameBox = child.GetComponent<BoxCollider>();
                    if (frameBox != null)
                    {
                        Destroy(frameBox);
                    }
                    child.gameObject.layer = TacOpsLayers.Environment;
                    continue;
                }

                if (n.StartsWith("Stud", StringComparison.OrdinalIgnoreCase))
                {
                    TacOpsDestructibleCell studCell = child.GetComponent<TacOpsDestructibleCell>()
                        ?? child.gameObject.AddComponent<TacOpsDestructibleCell>();
                    studCell.Initialize(this, -1, -1, isStud: true, maxHp: studHp);
                    _allPieces.Add(studCell);
                    continue;
                }

                if (TryParseCellCoords(n, out int r, out int c))
                {
                    TacOpsDestructibleCell cell = child.GetComponent<TacOpsDestructibleCell>()
                        ?? child.gameObject.AddComponent<TacOpsDestructibleCell>();
                    cell.Initialize(this, r, c, isStud: false, maxHp: cellHp);
                    if (r >= 0 && r < Rows && c >= 0 && c < Cols)
                    {
                        _grid[r, c] = cell;
                    }
                    _allPieces.Add(cell);
                }
            }
        }

        private static bool TryParseCellCoords(string name, out int row, out int col)
        {
            row = -1;
            col = -1;
            if (string.IsNullOrEmpty(name)) return false;

            int rIdx = name.IndexOf("_R", StringComparison.OrdinalIgnoreCase);
            if (rIdx < 0 || rIdx + 4 >= name.Length) return false;

            char rCh = name[rIdx + 2];
            char cTag = name[rIdx + 3];
            char cCh = name[rIdx + 4];
            if ((cTag == 'C' || cTag == 'c') && char.IsDigit(rCh) && char.IsDigit(cCh))
            {
                row = rCh - '0';
                col = cCh - '0';
                return true;
            }
            return false;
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
            navObstacle.center = obstacleCenter;
            navObstacle.size = obstacleSize;
            navObstacle.carving = true;
            navObstacle.carveOnlyStationary = true;
            navObstacle.carvingMoveThreshold = 0.1f;
            navObstacle.carvingTimeToStationary = 0.1f;
        }
    }
}
