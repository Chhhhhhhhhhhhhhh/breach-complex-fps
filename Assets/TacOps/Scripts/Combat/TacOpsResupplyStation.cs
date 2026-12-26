using System.Collections.Generic;
using UnityEngine;
using TacOps.Contracts;
using TacOps.UI;

namespace TacOps.Combat
{
    /// <summary>
    /// Tactical field Armory Resupply Station on Layer 14 (Interactable).
    /// Implements IInteractable and IRadarTrackable (cyan objective marker).
    /// Exposes ActiveStations so the HUD can project 3D world-space Armory waypoints with distance badges.
    /// Pressing [F] near any station opens the interactive TacOpsArmoryShop overlay
    /// where players spend kill Credits on weapons, ammo/grenades, Body Armor, and Helmet Armor.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsResupplyStation : MonoBehaviour, IInteractable, IRadarTrackable
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly List<TacOpsResupplyStation> s_ActiveStations = new List<TacOpsResupplyStation>(8);

        public static IReadOnlyList<TacOpsResupplyStation> ActiveStations => s_ActiveStations;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            s_ActiveStations.Clear();
        }

        [Header("Interaction Prompts")]
        [SerializeField] private bool useLocalizedPrompts = true;
        [SerializeField] private string readyPrompt = "[F] 打开军械补给站";

        [Header("Visual Pulse (Optional Auto-Discover)")]
        [SerializeField] private Light statusLight;
        [SerializeField] private Renderer[] emissiveLedRenderers;
        [SerializeField] private float readyLightMinIntensity = 1.6f;
        [SerializeField] private float readyLightMaxIntensity = 3.2f;
        [SerializeField] private float pulseSpeed = 3.0f;

        private EntityId _entityId;
        private MaterialPropertyBlock _propBlock;

        public bool IsReady => TacOpsServices.ArmoryShop == null || !TacOpsServices.ArmoryShop.IsShopOpen;
        public float CooldownRemaining => 0f;

        // IInteractable
        public string InteractionPrompt
        {
            get
            {
                if (useLocalizedPrompts)
                {
                    return TacOpsLoc.Get(LocKey.ArmoryPromptOpen);
                }
                return readyPrompt;
            }
        }

        // IRadarTrackable (Cyan objective blip in bottom-left tactical radar)
        public int TrackId => _entityId.GetHashCode();
        public Vector3 WorldPosition => transform.position;
        public Vector3 WorldForward => transform.forward;
        public bool IsActiveOnRadar => gameObject.activeInHierarchy;
        public bool IsHostile => false;
        public bool IsFiringRecently => false;
        public bool IsObjective => true;
        public EnemyRole Role => EnemyRole.Rifleman;

        private void Awake()
        {
            _entityId = GetEntityId();
            _propBlock = new MaterialPropertyBlock();

            gameObject.layer = TacOpsLayers.Interactable;
            Collider col = GetComponent<Collider>();
            if (col == null)
            {
                BoxCollider box = gameObject.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.75f, 0f);
                box.size = new Vector3(1.35f, 1.50f, 0.85f);
            }

            if (statusLight == null)
            {
                statusLight = GetComponentInChildren<Light>(true);
            }
        }

        private void OnEnable()
        {
            if (!s_ActiveStations.Contains(this))
            {
                s_ActiveStations.Add(this);
            }
            TacOpsServices.RegisterRadarTrackable(this);
            UpdateVisualPulse();
        }

        private void OnDisable()
        {
            s_ActiveStations.Remove(this);
            TacOpsServices.UnregisterRadarTrackable(this);
        }

        private void OnDestroy()
        {
            s_ActiveStations.Remove(this);
        }

        private void Update()
        {
            UpdateVisualPulse();
        }

        public bool CanInteract(GameObject interactor)
        {
            return interactor != null && IsReady;
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract(interactor))
            {
                return;
            }

            IArmoryShopController shop = TacOpsServices.ArmoryShop ?? TacOpsArmoryShop.Instance;
            if (shop != null)
            {
                shop.OpenShop();
                return;
            }

            // Isolated fallback if no ArmoryShop exists in a bare test scene
            TacOpsEvents.RaiseResupplyCompleted();
            interactor.BroadcastMessage("RefillAllAmmoAndEquipment", SendMessageOptions.DontRequireReceiver);
            TacOpsServices.Audio?.PlayOneShot(SoundEventId.ResupplyPickup, transform.position, 1.0f, 1.0f);
        }

        public void ResetStation()
        {
            UpdateVisualPulse();
        }

        private void UpdateVisualPulse()
        {
            float pulse01 = 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed);
            Color baseColor = TacOpsPalette.FriendlyCyan;
            float emissionIntensity = Mathf.Lerp(1.1f, 2.4f, pulse01);

            if (statusLight != null)
            {
                statusLight.color = baseColor;
                statusLight.intensity = Mathf.Lerp(readyLightMinIntensity, readyLightMaxIntensity, pulse01);
            }

            if (emissiveLedRenderers != null && emissiveLedRenderers.Length > 0)
            {
                Color hdrColor = baseColor * emissionIntensity;
                _propBlock.SetColor(EmissionColorId, hdrColor);
                for (int i = 0; i < emissiveLedRenderers.Length; i++)
                {
                    if (emissiveLedRenderers[i] != null)
                    {
                        emissiveLedRenderers[i].SetPropertyBlock(_propBlock);
                    }
                }
            }
        }
    }
}
