using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TacOps.Contracts;

namespace TacOps.AI
{
    public enum CoverType
    {
        Crouch = 0,
        Standing = 1
    }

    public enum CoverPeekSide
    {
        Top = 0,
        Left = 1,
        Right = 2
    }

    /// <summary>
    /// Tactical cover node placed behind barriers, shipping containers, sandbags, or catwalk pillars.
    /// Tracks single-occupant reservation by Unity 6000.6 EntityId so two bots never stack on one spot,
    /// and evaluates both concealment and clear peek line-of-sight against a threat position.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsCoverPoint : MonoBehaviour
    {
        private static readonly List<TacOpsCoverPoint> ActiveRegistry = new List<TacOpsCoverPoint>(48);
        public static IReadOnlyList<TacOpsCoverPoint> All => ActiveRegistry;

        [Header("Cover Geometry")]
        [Tooltip("Crouch cover (e.g. 1.15m jersey barrier/sandbag) or Standing cover (container/wall/pillar).")]
        [SerializeField] private CoverType coverType = CoverType.Crouch;

        [Tooltip("Local direction pointing FROM this cover spot TOWARD the barrier/threat it protects against.")]
        [SerializeField] private Vector3 localCoverNormal = Vector3.forward;

        [Tooltip("Marks nodes on flank lanes (e.g. South CQB Alley, side containers, catwalk flanks) for Rushers/Flankers.")]
        [SerializeField] private bool isFlankNode;

        [Header("Eye Heights & Peek Offsets")]
        [Min(0.4f)] [SerializeField] private float crouchEyeHeight = 0.92f;
        [Min(1.0f)] [SerializeField] private float standEyeHeight = 1.62f;
        [SerializeField] private Vector3 peekOffsetLeft = new Vector3(-0.78f, 0f, 0.12f);
        [SerializeField] private Vector3 peekOffsetRight = new Vector3(0.78f, 0f, 0.12f);
        [SerializeField] private Vector3 peekOffsetTop = new Vector3(0f, 0f, 0.15f);

        [SerializeField] private bool allowPeekLeft = true;
        [SerializeField] private bool allowPeekRight = true;
        [SerializeField] private bool allowPeekTop = true;

        [Header("Protection Threshold")]
        [Range(-0.2f, 0.9f)] [SerializeField] private float threatProtectionCosThreshold = 0.25f;

        private EntityId _reservedBy = EntityId.None;
        private float _reservationTimestamp;

        public CoverType Type => coverType;
        public bool IsFlankNode => isFlankNode;
        public bool AllowPeekLeft => allowPeekLeft;
        public bool AllowPeekRight => allowPeekRight;
        public bool AllowPeekTop => allowPeekTop && coverType == CoverType.Crouch;
        public Vector3 CoverPosition => transform.position;
        public float CrouchEyeHeight => crouchEyeHeight;
        public float StandEyeHeight => standEyeHeight;

        /// <summary>
        /// World-space normalized direction pointing from this cover node into the barrier/threat direction.
        /// </summary>
        public Vector3 CoverNormal
        {
            get
            {
                Vector3 local = localCoverNormal.sqrMagnitude > 0.0001f ? localCoverNormal.normalized : Vector3.forward;
                Vector3 world = transform.TransformDirection(local);
                world.y = 0f;
                return world.sqrMagnitude > 0.0001f ? world.normalized : transform.forward;
            }
        }

        public bool IsOccupied => _reservedBy != EntityId.None;
        public EntityId OccupantId => _reservedBy;
        public float ReservationTimestamp => _reservationTimestamp;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            ActiveRegistry.Clear();
        }

        private void OnEnable()
        {
            if (!ActiveRegistry.Contains(this))
            {
                ActiveRegistry.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveRegistry.Remove(this);
            _reservedBy = EntityId.None;
        }

        /// <summary>
        /// Deterministic configuration helper callable by scene builders.
        /// </summary>
        public void Configure(
            CoverType type,
            bool flankNode = false,
            bool peekLeft = true,
            bool peekRight = true,
            bool peekTop = true)
        {
            coverType = type;
            isFlankNode = flankNode;
            allowPeekLeft = peekLeft;
            allowPeekRight = peekRight;
            allowPeekTop = peekTop && type == CoverType.Crouch;
            localCoverNormal = Vector3.forward;
        }

        public bool IsReservedBy(EntityId entityId)
        {
            return entityId != EntityId.None && _reservedBy == entityId;
        }

        public bool IsAvailableFor(EntityId entityId)
        {
            return _reservedBy == EntityId.None || _reservedBy == entityId;
        }

        public bool TryReserve(EntityId entityId)
        {
            if (entityId == EntityId.None)
            {
                return false;
            }

            if (_reservedBy != EntityId.None && _reservedBy != entityId)
            {
                return false;
            }

            _reservedBy = entityId;
            _reservationTimestamp = Time.time;
            return true;
        }

        public void Release(EntityId entityId)
        {
            if (entityId != EntityId.None && _reservedBy == entityId)
            {
                _reservedBy = EntityId.None;
            }
        }

        public void ForceRelease()
        {
            _reservedBy = EntityId.None;
        }

        public Vector3 GetNavMeshCoverPosition(float maxSampleDistance = 1.5f)
        {
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, maxSampleDistance, NavMesh.AllAreas))
            {
                return hit.position;
            }
            return transform.position;
        }

        public Vector3 GetPeekWorldPosition(CoverPeekSide side)
        {
            Vector3 localOffset;
            switch (side)
            {
                case CoverPeekSide.Left:
                    localOffset = peekOffsetLeft;
                    break;
                case CoverPeekSide.Right:
                    localOffset = peekOffsetRight;
                    break;
                case CoverPeekSide.Top:
                default:
                    localOffset = peekOffsetTop;
                    break;
            }

            Vector3 world = transform.TransformPoint(localOffset);
            if (NavMesh.SamplePosition(world, out NavMeshHit hit, 1.25f, NavMesh.AllAreas))
            {
                return hit.position;
            }
            return world;
        }

        /// <summary>
        /// Evaluates whether hiding at this cover node physically blocks or shields against a threat position.
        /// </summary>
        public bool ProvidesProtectionFrom(Vector3 threatEyeWorldPos)
        {
            Vector3 toThreat = threatEyeWorldPos - transform.position;
            Vector3 toThreatFlat = new Vector3(toThreat.x, 0f, toThreat.z);
            if (toThreatFlat.sqrMagnitude < 0.25f)
            {
                return false;
            }

            float facingDot = Vector3.Dot(toThreatFlat.normalized, CoverNormal);
            if (facingDot < threatProtectionCosThreshold)
            {
                return false;
            }

            float hideHeight = coverType == CoverType.Crouch ? crouchEyeHeight : standEyeHeight * 0.85f;
            Vector3 hideOrigin = transform.position + Vector3.up * hideHeight;
            return Physics.Linecast(hideOrigin, threatEyeWorldPos, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// Checks whether an enemy standing/peeking from the given position has unobstructed line of sight to threat.
        /// </summary>
        public bool HasLineOfSightFrom(Vector3 groundPosition, Vector3 threatEyeWorldPos, float eyeHeightOverride = -1f)
        {
            float eyeH = eyeHeightOverride > 0f ? eyeHeightOverride : standEyeHeight;
            Vector3 eyeOrigin = groundPosition + Vector3.up * eyeH;
            return !Physics.Linecast(eyeOrigin, threatEyeWorldPos, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// Evaluates allowed peek offsets and returns the first peek position with clear sightline to threat.
        /// </summary>
        public bool TryGetBestPeekPosition(
            Vector3 threatEyeWorldPos,
            out Vector3 bestPeekWorldPos,
            out CoverPeekSide chosenSide)
        {
            return TryGetBestPeekPosition(threatEyeWorldPos, out bestPeekWorldPos, out chosenSide, needFallback: true);
        }

        private bool TryGetBestPeekPosition(
            Vector3 threatEyeWorldPos, out Vector3 bestPeekWorldPos, out CoverPeekSide chosenSide, bool needFallback)
        {
            // Prioritize Top peek for Crouch barriers (classic tactical pop-up over jersey/sandbag),
            // otherwise evaluate Left/Right depending on which side opens better toward the threat.
            Vector3 toThreat = threatEyeWorldPos - transform.position;
            float sideDot = Vector3.Dot(transform.right, toThreat);
            CoverPeekSide firstLateral = sideDot >= 0f ? CoverPeekSide.Right : CoverPeekSide.Left;
            CoverPeekSide secondLateral = firstLateral == CoverPeekSide.Right ? CoverPeekSide.Left : CoverPeekSide.Right;

            if (AllowPeekTop)
            {
                Vector3 topPos = GetPeekWorldPosition(CoverPeekSide.Top);
                if (HasLineOfSightFrom(topPos, threatEyeWorldPos, standEyeHeight))
                {
                    bestPeekWorldPos = topPos;
                    chosenSide = CoverPeekSide.Top;
                    return true;
                }
            }

            if (TryEvaluateLateralPeek(firstLateral, threatEyeWorldPos, out bestPeekWorldPos))
            {
                chosenSide = firstLateral;
                return true;
            }

            if (TryEvaluateLateralPeek(secondLateral, threatEyeWorldPos, out bestPeekWorldPos))
            {
                chosenSide = secondLateral;
                return true;
            }

            // Fallback: return top or center position even if threat is currently behind deep cover.
            chosenSide = AllowPeekTop ? CoverPeekSide.Top : firstLateral;
            bestPeekWorldPos = needFallback ? GetPeekWorldPosition(chosenSide) : default;
            return false;
        }

        private bool TryEvaluateLateralPeek(CoverPeekSide side, Vector3 threatEyeWorldPos, out Vector3 worldPos)
        {
            worldPos = transform.position;
            bool allowed = side == CoverPeekSide.Left ? allowPeekLeft : allowPeekRight;
            if (!allowed)
            {
                return false;
            }

            Vector3 candidate = GetPeekWorldPosition(side);
            if (!HasLineOfSightFrom(candidate, threatEyeWorldPos, standEyeHeight))
            {
                return false;
            }

            worldPos = candidate;
            return true;
        }

        /// <summary>
        /// Computes tactical utility score for assigning this node to a unit. Higher is better.
        /// </summary>
        public float EvaluateTacticalScore(
            Vector3 unitPosition,
            Vector3 threatEyeWorldPos,
            float preferredEngageDistance,
            float minEngageDistance,
            float maxAttackRange,
            bool preferFlank,
            Vector3? hazardPosition = null,
            float hazardRadius = 0f,
            bool preferElevated = false)
        {
            return RankForSelection(unitPosition, threatEyeWorldPos, preferredEngageDistance, minEngageDistance,
                maxAttackRange, preferFlank, hazardPosition, hazardRadius, preferElevated, 0f, false, float.NegativeInfinity);
        }

        // Includes assignment and retention bonuses. Losing nodes may short-circuit.
        internal float RankForSelection(
            Vector3 unitPosition, Vector3 threatEyeWorldPos, float preferredEngageDistance, float minEngageDistance,
            float maxAttackRange, bool preferFlank, Vector3? hazardPosition, float hazardRadius, bool preferElevated,
            float duty, bool isCurrent, float bestScore)
        {
            Vector3 pos = transform.position;

            // Strongly reject cover inside an active grenade/barrel blast zone.
            if (hazardPosition.HasValue && hazardRadius > 0.1f)
            {
                float hazardDist = Vector3.Distance(pos, hazardPosition.Value);
                if (hazardDist < hazardRadius * 1.15f)
                {
                    float avoidScore = -1000f + hazardDist;
                    avoidScore += duty;
                    if (isCurrent) avoidScore += 6f;
                    return avoidScore;
                }
            }

            float distToThreat = Vector3.Distance(pos, threatEyeWorldPos);
            float distFromUnit = Vector3.Distance(pos, unitPosition);

            float score = 0f;

            // Engagement range suitability.
            float rangeError = Mathf.Abs(distToThreat - preferredEngageDistance);
            score += Mathf.Clamp(30f - rangeError * 1.4f, -35f, 30f);

            if (distToThreat < minEngageDistance)
            {
                score -= (minEngageDistance - distToThreat) * 6f;
            }
            else if (distToThreat > maxAttackRange)
            {
                score -= (distToThreat - maxAttackRange) * 3f;
            }

            // Keep the original order of the floating-point additions. Only the
            // two visibility terms are unknown, with maxima of +36 and +22.
            const float shieldBonus = 36f;
            const float peekBonus = 22f;
            float travelCost = distFromUnit * 0.85f;
            float flankBonus = 0f;
            if (preferFlank)
            {
                Vector3 unitToThreat = threatEyeWorldPos - unitPosition;
                unitToThreat.y = 0f;
                Vector3 coverToThreat = threatEyeWorldPos - pos;
                coverToThreat.y = 0f;
                if (unitToThreat.sqrMagnitude > 1f && coverToThreat.sqrMagnitude > 1f)
                {
                    float flankAngleFactor = 1f - Mathf.Abs(Vector3.Dot(unitToThreat.normalized, coverToThreat.normalized));
                    flankBonus = flankAngleFactor * 18f;
                }
            }

            float Complete(float value)
            {
                value -= travelCost;
                if (preferFlank)
                {
                    if (isFlankNode) value += 24f;
                    value += flankBonus;
                }
                else
                {
                    if (isFlankNode && !(preferElevated && pos.y > 1.8f)) value -= 5f;
                    if (pos.y > 1.8f) value += preferElevated ? 18f : 8f;
                }

                value += duty;
                if (isCurrent) value += 6f;
                return value;
            }

            // The coordinator only replaces the current winner on strict improvement.
            // Recheck surviving candidates against live geometry, including breakables.
            if (Complete(score + shieldBonus + peekBonus) <= bestScore)
                return float.NegativeInfinity;
            bool shielded = ProvidesProtectionFrom(threatEyeWorldPos);
            score += shielded ? shieldBonus : -28f;
            if (!shielded && Complete(score + peekBonus) <= bestScore)
                return float.NegativeInfinity;
            bool canPeek = TryGetBestPeekPosition(threatEyeWorldPos, out _, out _, needFallback: false);
            score += canPeek ? peekBonus : -12f;
            return Complete(score);
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Vector3 pos = transform.position;
            Gizmos.color = IsOccupied ? TacOpsPalette.ThreatCrimson : TacOpsPalette.FriendlyCyan;
            Gizmos.DrawWireSphere(pos + Vector3.up * 0.25f, 0.35f);

            Gizmos.color = TacOpsPalette.AccentAmber;
            Gizmos.DrawRay(pos + Vector3.up * 0.6f, CoverNormal * 1.1f);

            Gizmos.color = Color.green;
            if (AllowPeekTop)
            {
                Gizmos.DrawWireCube(transform.TransformPoint(peekOffsetTop) + Vector3.up * standEyeHeight, Vector3.one * 0.16f);
            }
            if (allowPeekLeft)
            {
                Gizmos.DrawWireCube(transform.TransformPoint(peekOffsetLeft) + Vector3.up * standEyeHeight, Vector3.one * 0.16f);
            }
            if (allowPeekRight)
            {
                Gizmos.DrawWireCube(transform.TransformPoint(peekOffsetRight) + Vector3.up * standEyeHeight, Vector3.one * 0.16f);
            }
        }
#endif
    }
}
