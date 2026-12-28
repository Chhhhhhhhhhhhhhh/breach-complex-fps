using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using TacOps.Contracts;

namespace TacOps.Destruction
{
    public enum DynamicPropKind
    {
        Generic = 0,
        OfficeDesk = 1,
        SteelShelf = 2
    }

    /// <summary>
    /// Movable dynamic physics cover &amp; toppleable warehouse prop (Prop_OfficeDesk, Prop_SteelShelf).
    /// Disables navigation carving while moving and restores it after the prop settles.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsPhysicsProp : MonoBehaviour, ITacOpsKickable
    {
        private static readonly List<TacOpsPhysicsProp> ActiveProps = new List<TacOpsPhysicsProp>(24);

        [Header("Prop Identity & Physics")]
        [SerializeField] private DynamicPropKind propKind = DynamicPropKind.Generic;
        [SerializeField] private bool autoDetectKindFromName = true;
        [SerializeField] private float massKg = 24f;

        [Header("Scene Wiring (Auto-Discovered if Null)")]
        [SerializeField] private Rigidbody body;
        [SerializeField] private NavMeshObstacle navObstacle;

        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            ActiveProps.Clear();
        }

        public static void ResetAllProps()
        {
            for (int i = 0; i < ActiveProps.Count; i++)
            {
                if (ActiveProps[i] != null)
                {
                    ActiveProps[i].ResetProp();
                }
            }
        }

        private void Awake()
        {
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;

            if (autoDetectKindFromName)
            {
                if (gameObject.name.IndexOf("Desk", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    propKind = DynamicPropKind.OfficeDesk;
                }
                else if (gameObject.name.IndexOf("Shelf", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    propKind = DynamicPropKind.SteelShelf;
                }
            }

            SetupComponents();
        }

        private void OnEnable()
        {
            if (!ActiveProps.Contains(this))
            {
                ActiveProps.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveProps.Remove(this);
        }

        private void Update()
        {
            if (navObstacle == null || body == null)
            {
                return;
            }

            bool shouldCarve = !body.isKinematic && body.linearVelocity.sqrMagnitude < 0.06f && body.angularVelocity.sqrMagnitude < 0.15f;
            if (navObstacle.enabled != shouldCarve)
            {
                navObstacle.enabled = shouldCarve;
            }
        }

        public void OnKicked(Vector3 kickOrigin, Vector3 kickDirection, float impulse, GameObject kicker)
        {
            if (body == null) return;

            if (navObstacle != null)
            {
                navObstacle.enabled = false;
            }

            Vector3 dir = kickDirection.sqrMagnitude > 0.001f ? kickDirection.normalized : transform.forward;
            float kickSpeed = Mathf.Clamp(16f * (16f / Mathf.Max(10f, massKg)), 6.5f, 16f);

            body.isKinematic = false;
            body.WakeUp();
            body.linearVelocity = dir * kickSpeed + Vector3.up * 1.8f;
            body.angularVelocity = Vector3.Cross(Vector3.up, dir) * 4.2f;
        }

        public void ResetProp()
        {
            TacOpsLayers.SetLayerRecursively(gameObject, TacOpsLayers.Destructible);
            transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);

            if (body != null)
            {
                body.isKinematic = false;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            if (navObstacle != null)
            {
                navObstacle.enabled = true;
            }
        }

        private void SetupComponents()
        {
            TacOpsLayers.SetLayerRecursively(gameObject, TacOpsLayers.Destructible);
            gameObject.tag = TacOpsLayers.TagDestructible;

            if (body == null)
            {
                body = GetComponent<Rigidbody>() ?? gameObject.AddComponent<Rigidbody>();
            }
            body.mass = massKg;
            body.linearDamping = 0.65f;
            body.angularDamping = 0.75f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.useGravity = true;
            body.isKinematic = false;

            Collider[] cols = GetComponentsInChildren<Collider>(true);
            if (cols.Length == 0)
            {
                BoxCollider box = gameObject.AddComponent<BoxCollider>();
                if (propKind == DynamicPropKind.OfficeDesk)
                {
                    box.center = new Vector3(0f, 0.39f, 0f);
                    box.size = new Vector3(1.60f, 0.78f, 0.80f);
                }
                else if (propKind == DynamicPropKind.SteelShelf)
                {
                    box.center = new Vector3(0f, 1.00f, 0f);
                    box.size = new Vector3(1.40f, 2.00f, 0.50f);
                }
                else
                {
                    box.center = new Vector3(0f, 0.50f, 0f);
                    box.size = new Vector3(0.90f, 1.00f, 0.90f);
                }
            }
            else
            {
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] is MeshCollider mc) mc.convex = true;
                }
            }

            if (navObstacle == null)
            {
                navObstacle = GetComponent<NavMeshObstacle>();
            }
            if (navObstacle != null)
            {
                navObstacle.carving = true;
                navObstacle.carveOnlyStationary = true;
                navObstacle.carvingMoveThreshold = 0.15f;
                navObstacle.carvingTimeToStationary = 0.45f;
            }
        }
    }
}
