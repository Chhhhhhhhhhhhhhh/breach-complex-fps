using UnityEngine;
using TacOps.Audio;
using TacOps.Contracts;
using TacOps.VFX;
using TacOps.Weapons;

namespace TacOps.Player
{
    /// <summary>
    /// CharacterController-driven tactical FPS motor (NEVER uses Rigidbody on Player).
    /// Handles walk, ADS, crouch, sprint, 2.5s tactical sprint, EaseOutCubic tactical slide
    /// (auto-stands with overhead clearance safety; jump/sprint-cancelable), coyote+buffered jump,
    /// spherecast-guarded Q/E lean, strafe roll, stride-synced surface footsteps, [F] interaction
    /// raycast, IDamageable vitals with Body/Helmet armor & spawn invulnerability via TacOpsPlayerHealth,
    /// and 4.5s/18HP-s auto-regen health.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(-100)]
    public sealed partial class TacOpsPlayerMotor : MonoBehaviour, IDamageable
    {
        [Header("Scene Wiring")]
        [SerializeField] private CharacterController controller;
        [SerializeField] private TacOpsPlayerInput playerInput;
        [SerializeField] private TacOpsCameraRig cameraRig;
        [SerializeField] private TacOpsPlayerHealth playerHealth;

        [Header("Movement Speeds (m/s)")]
        [SerializeField] private float walkSpeed = 4.8f;
        [SerializeField] private float adsSpeed = 2.7f;
        [SerializeField] private float crouchSpeed = 2.6f;
        [SerializeField] private float sprintSpeed = 7.2f;
        [SerializeField] private float tacSprintSpeed = 8.8f;
        [SerializeField] private float groundAcceleration = 22f;
        [SerializeField] private float groundDeceleration = 26f;
        [SerializeField] private float airAcceleration = 6.5f;

        [Header("Tactical Sprint Stamina")]
        [SerializeField] private float tacSprintMaxDuration = 2.5f;
        [SerializeField] private float tacSprintRegenDelay = 1.15f;
        [SerializeField] private float tacSprintRegenRate = 0.45f;
        [SerializeField] private float tacSprintEngageThreshold = 0.28f;
        [SerializeField] private float sprintCombatSuppressDuration = 0.22f;

        [Header("Tactical Slide")]
        [SerializeField] private float slideDuration = 0.92f;
        [SerializeField] private float slideInitialSpeed = 12.3f;
        [SerializeField] private float slideTacSprintInitialSpeed = 13.4f;
        [SerializeField] private float slideEndSpeed = 2.6f;
        [SerializeField] private float slideMinTriggerSpeed = 4.6f;
        [SerializeField] private float slideCooldown = 0.32f;
        [SerializeField] private float slideRollDegrees = 4.2f;
        [SerializeField] private float slideScuffInterval = 0.11f;

        [Header("Capsule & Eye Heights")]
        [SerializeField] private float standCapsuleHeight = 1.82f;
        [SerializeField] private float standEyeHeight = 1.65f;
        [SerializeField] private float crouchCapsuleHeight = 1.22f;
        [SerializeField] private float crouchEyeHeight = 1.05f;
        [SerializeField] private float slideCapsuleHeight = 0.96f;
        [SerializeField] private float slideEyeHeight = 0.78f;
        [SerializeField] private float capsuleTransitionSpeed = 14f;

        [Header("Jump & Gravity")]
        [SerializeField] private float jumpHeight = 1.25f;
        [SerializeField] private float gravity = -24.5f;
        [SerializeField] private float groundedStickVelocity = -3.0f;
        [SerializeField] private float coyoteTimeSeconds = 0.10f;
        [SerializeField] private float jumpBufferSeconds = 0.12f;

        [Header("Tactical Vault / Mantle")]
        [SerializeField] private float vaultDuration = 0.34f;
        [SerializeField] private float vaultMinHeight = 0.55f;
        [SerializeField] private float vaultMaxHeight = 1.35f;
        [SerializeField] private float vaultProbeDistance = 1.12f;
        [SerializeField] private float vaultMinExitSpeed = 4.85f;
        [SerializeField] private float vaultCooldown = 0.28f;
        [SerializeField] private float vaultOverExtraDistance = 0.92f;
        [SerializeField] private float vaultCameraRollDegrees = 2.8f;
        [SerializeField] private float vaultCameraDipMeters = 0.14f;

        [Header("Lean, Strafe Roll & Headbob")]
        [SerializeField] private float maxLeanOffset = 0.35f;
        [SerializeField] private float maxLeanRollDegrees = 10f;
        [SerializeField] private float leanSphereCastRadius = 0.20f;
        [SerializeField] private float leanSmoothSpeed = 11f;
        [SerializeField] private float maxStrafeRollDegrees = 1.5f;
        [SerializeField] private float headbobAmplitudeX = 0.022f;
        [SerializeField] private float headbobAmplitudeY = 0.032f;
        [SerializeField] private float headbobAdsAttenuation = 0.15f; // 85% attenuation in ADS
        [SerializeField] private float strideCyclesPerMeter = 0.44f;

        [Header("Interaction")]
        [SerializeField] private float interactRange = 2.6f;
        [SerializeField] private float resupplyHealAmount = 35f;

        [Header("Health & Auto-Regen")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float regenDelaySeconds = 4.5f;
        [SerializeField] private float regenPerSecond = 18f;

        private GameState _currentGameState = GameState.Playing;

        // Movement kinematics
        private Vector3 _planarVelocity;
        private float _verticalVelocity;
        private bool _isGrounded;
        private bool _wasGrounded;
        private float _timeSinceGrounded;
        private float _jumpBufferTimer;
        private float _peakFallSpeed;

        // Stances & tactical states
        private bool _isCrouching;
        private bool _slideConsumedCrouchHold;
        private bool _isSprinting;
        private bool _isTacSprinting;
        private bool _isSliding;
        private bool _isVaulting;
        private float _vaultTimer;
        private float _vaultCooldownTimer;
        private float _vaultObstacleHeight;
        private float _vaultExitSpeed;
        private float _vaultRollSign = 1f;
        private bool _vaultIsOverMantle;
        private Vector3 _vaultStartPos;
        private Vector3 _vaultApexPos;
        private Vector3 _vaultEndPos;
        private Vector3 _vaultDirection;
        private bool _pendingAutoStandAfterSlide;
        private float _slideTimer;
        private float _slideCooldownTimer;
        private float _activeSlideStartSpeed = 12.3f;
        private float _slideRollSign = -1f;
        private float _slideScuffTimer;
        private bool _slideJumpMomentumActive;
        private Vector3 _slideStartPosition;
        private float _lastSlideDistanceMeters;
        private Vector3 _slideDirection;
        private float _tacSprintStamina = 1f;
        private float _tacSprintRegenDelayTimer;
        private float _sprintSuppressTimer;
        private bool _tacSprintExhausted;
        private float _lastSprintTapTime = -10f;

        // Weapon-driven stance info
        private bool _isAiming;
        private float _adsBlend;
        private float _adsMoveSpeedMultiplier = 0.5625f;
        private bool _isTacStance;
        private float _tacStanceBlend;
        private float _tacStanceMoveSpeedMultiplier = 0.90f;

        // Lean & Headbob
        private float _leanCurrent;
        private float _bobPhase;
        private GroundStride _groundStride;

        // Interaction
        private IInteractable _currentInteractable;
        private string _currentInteractPrompt = string.Empty;

        // Vitals
        private float _currentHealth;
        private bool _isAlive = true;
        private float _timeSinceLastDamage = 99f;
        private bool _isRegenerating;
        private int _lastDirectHealFrame = -1;

        public bool IsAlive => _isAlive;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;
        public TacOpsPlayerHealth PlayerHealth => playerHealth;
        public bool IsInvulnerable => playerHealth != null && playerHealth.IsInvulnerable;

        public bool IsGrounded => _isGrounded;
        public bool IsCrouching => _isCrouching;
        public bool IsSprinting => _isSprinting;
        public bool IsTacticalSprinting => _isTacSprinting;
        public bool IsSliding => _isSliding;
        public bool IsVaulting => _isVaulting;
        public float VaultNormalizedTime => _isVaulting ? Mathf.Clamp01(_vaultTimer / Mathf.Max(0.05f, vaultDuration)) : 0f;
        public float VaultDurationSeconds => vaultDuration;
        public float VaultHeightMeters => _vaultObstacleHeight;
        public bool VaultClearsOverObstacle => _vaultIsOverMantle;
        public float SlideNormalizedTime => _isSliding ? Mathf.Clamp01(_slideTimer / Mathf.Max(0.1f, slideDuration)) : 0f;
        public float SlideSpeedRatio => _isSliding ? EvaluateSlideSpeedFactor(SlideNormalizedTime) : 0f;
        public float SlideDurationSeconds => slideDuration;
        public float LastSlideDistanceMeters => _lastSlideDistanceMeters;
        public float SlideRollSign => _slideRollSign;
        public bool IsAiming => _isAiming;
        public bool IsTacStance => _isTacStance;
        public float TacStanceBlend => _tacStanceBlend;
        public bool HasReadyInteractable => _currentInteractable != null;
        public float LeanNormalized => _leanCurrent;
        public Vector3 PeekOffset => transform.right * (_leanCurrent * maxLeanOffset);
        public float StaminaNormalized => _tacSprintStamina;
        public float BobPhase => _bobPhase;
        public float PlanarSpeed => _planarVelocity.magnitude;
        public float PlanarSpeedNormalized => Mathf.Clamp01(_planarVelocity.magnitude / Mathf.Max(0.1f, tacSprintSpeed));
        public Vector3 Velocity => new Vector3(_planarVelocity.x, _verticalVelocity, _planarVelocity.z);
        public CharacterController Controller => controller;

        public void ConfigureReferences(TacOpsPlayerInput input, TacOpsCameraRig rig)
        {
            playerInput = input;
            cameraRig = rig;
        }

        private void Awake()
        {
            if (controller == null)
            {
                controller = GetComponent<CharacterController>();
            }

            if (playerInput == null)
            {
                playerInput = GetComponent<TacOpsPlayerInput>();
            }

            if (cameraRig == null)
            {
                cameraRig = GetComponent<TacOpsCameraRig>();
            }

            if (playerHealth == null)
            {
                playerHealth = GetComponent<TacOpsPlayerHealth>();
                if (playerHealth == null)
                {
                    playerHealth = gameObject.AddComponent<TacOpsPlayerHealth>();
                }
            }

            // Auto-upgrade legacy short slide parameters serialized in existing prefabs/scenes (~2.93m -> ~7.72-8.32m)
            if (slideDuration < 0.82f) slideDuration = 0.92f;
            if (slideInitialSpeed < 11.8f) slideInitialSpeed = 12.3f;
            if (slideTacSprintInitialSpeed < 12.8f) slideTacSprintInitialSpeed = 13.4f;
            if (slideEndSpeed < 2.2f || slideEndSpeed > 4.0f) slideEndSpeed = 2.6f;
            if (slideMinTriggerSpeed > 4.7f) slideMinTriggerSpeed = 4.6f;
            if (slideCooldown > 0.33f && slideCooldown < 0.37f) slideCooldown = 0.32f;
            if (Mathf.Abs(Mathf.Abs(slideRollDegrees) - 6.0f) < 0.08f) slideRollDegrees = 4.2f;
            if (slideScuffInterval < 0.05f) slideScuffInterval = 0.11f;

            _currentHealth = maxHealth;
            _isAlive = true;
            _tacSprintStamina = 1f;

            ConfigureCapsuleImmediate(standCapsuleHeight);
            gameObject.layer = TacOpsLayers.Player;
            gameObject.tag = TacOpsLayers.TagPlayer;
            EnsureFirstPersonShadowBodyProxy();
        }

        private GameObject _shadowBodyProxyRoot;

        private void EnsureFirstPersonShadowBodyProxy()
        {
            if (_shadowBodyProxyRoot != null)
            {
                return;
            }

            Transform existing = transform.Find("PlayerShadowBodyProxy");
            if (existing != null)
            {
                _shadowBodyProxyRoot = existing.gameObject;
                // Enforce ShadowsOnly on all proxy parts (including legacy FP_BootL/FP_BootR) so zero floating cube feet appear when looking down.
                Renderer[] existingRenderers = _shadowBodyProxyRoot.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < existingRenderers.Length; i++)
                {
                    if (existingRenderers[i] != null)
                    {
                        existingRenderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                        existingRenderers[i].receiveShadows = false;
                    }
                }
                return;
            }

            _shadowBodyProxyRoot = new GameObject("PlayerShadowBodyProxy");
            _shadowBodyProxyRoot.transform.SetParent(transform, false);
            _shadowBodyProxyRoot.transform.localPosition = Vector3.zero;
            _shadowBodyProxyRoot.transform.localRotation = Quaternion.identity;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material bootMat = new Material(lit) { name = "TacOps_PlayerBootMat" };
            Color bootCol = new Color(0.14f, 0.13f, 0.12f, 1f);
            bootMat.color = bootCol;
            if (bootMat.HasProperty("_BaseColor")) bootMat.SetColor("_BaseColor", bootCol);
            if (bootMat.HasProperty("_Smoothness")) bootMat.SetFloat("_Smoothness", 0.25f);

            void AddShadowPart(string partName, PrimitiveType type, Vector3 localPos, Vector3 localScale, bool shadowOnly)
            {
                GameObject part = GameObject.CreatePrimitive(type);
                part.name = partName;
                Destroy(part.GetComponent<Collider>());
                part.transform.SetParent(_shadowBodyProxyRoot.transform, false);
                part.transform.localPosition = localPos;
                part.transform.localScale = localScale;
                part.layer = TacOpsLayers.Default;
                Renderer r = part.GetComponent<Renderer>();
                r.sharedMaterial = bootMat;
                r.shadowCastingMode = shadowOnly
                    ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly
                    : UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = !shadowOnly;
            }

            // Full tactical operator shadow silhouette (ShadowsOnly so it never occludes camera view!)
            AddShadowPart("Shadow_Torso", PrimitiveType.Capsule, new Vector3(0f, 1.12f, -0.04f), new Vector3(0.42f, 0.34f, 0.28f), shadowOnly: true);
            AddShadowPart("Shadow_Head",  PrimitiveType.Sphere,  new Vector3(0f, 1.66f, -0.04f), new Vector3(0.24f, 0.26f, 0.26f), shadowOnly: true);
            AddShadowPart("Shadow_LegL",  PrimitiveType.Capsule, new Vector3(-0.12f, 0.48f, -0.04f), new Vector3(0.15f, 0.42f, 0.16f), shadowOnly: true);
            AddShadowPart("Shadow_LegR",  PrimitiveType.Capsule, new Vector3( 0.12f, 0.48f, -0.04f), new Vector3(0.15f, 0.42f, 0.16f), shadowOnly: true);

            // Grounded tactical boots cast crisp shadows only (never visible cube meshes when looking down)
            AddShadowPart("FP_BootL", PrimitiveType.Cube, new Vector3(-0.13f, 0.06f, 0.02f), new Vector3(0.11f, 0.11f, 0.24f), shadowOnly: true);
            AddShadowPart("FP_BootR", PrimitiveType.Cube, new Vector3( 0.13f, 0.06f, 0.02f), new Vector3(0.11f, 0.11f, 0.24f), shadowOnly: true);
        }

        private void OnEnable()
        {
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
            TacOpsEvents.OnResupplyCompleted += HandleResupplyCompleted;

            if (TacOpsServices.GameLoop != null)
            {
                _currentGameState = TacOpsServices.GameLoop.CurrentState;
            }
            else
            {
                _currentGameState = GameState.Playing;
            }
        }

        private void OnDisable()
        {
            TacOpsEvents.OnGameStateChanged -= HandleGameStateChanged;
            TacOpsEvents.OnResupplyCompleted -= HandleResupplyCompleted;
        }

        private void Update()
        {
            if (TacOpsServices.GameLoop != null)
            {
                _currentGameState = TacOpsServices.GameLoop.CurrentState;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (_currentGameState != GameState.Playing)
            {
                _planarVelocity = Vector3.zero;
                _isSprinting = false;
                _isTacSprinting = false;
                if (_isSliding)
                {
                    ExitSlideToStand(stopAudioEarly: true, isJumpCancel: false);
                }
                if (_isVaulting)
                {
                    _isVaulting = false;
                    _vaultTimer = 0f;
                }
                return;
            }

            if (!_isAlive)
            {
                PublishHudState();
                return;
            }

            UpdateTimers(dt);
            UpdateStanceAndMovement(dt);
            UpdateCapsuleHeight(dt);
            UpdateLeanAndCameraFeedback(dt);
            UpdateInteractQuery();
            if (!LanRoom.Playing) UpdateHealthRegen(dt);
            PublishHudState();
        }

        /// <summary>
        /// Called by TacOpsWeaponController when the player fires or aims during sprint so
        /// sprint-to-fire snaps open immediately and never hard-blocks combat.
        /// </summary>
        public void CancelSprintForCombat()
        {
            _isSprinting = false;
            _isTacSprinting = false;
            _sprintSuppressTimer = Mathf.Max(_sprintSuppressTimer, sprintCombatSuppressDuration);
        }

        /// <summary>
        /// Clears any lingering post-shot sprint lockout when reload starts so players can
        /// immediately sprint or maintain full tactical sprint while reloading.
        /// </summary>
        public void AllowSprintDuringReload()
        {
            _sprintSuppressTimer = 0f;
        }

        /// <summary>
        /// Syncs ADS blend and active weapon ADS move speed multiplier from TacOpsWeaponController.
        /// </summary>
        public void SetCombatStance(bool isAiming, float adsBlend, float weaponAdsMoveSpeedMultiplier)
        {
            SetCombatStance(isAiming, adsBlend, weaponAdsMoveSpeedMultiplier, false, 0f, 1f);
        }

        /// <summary>
        /// Syncs full ADS and canted Tactical Stance blends + move speed multipliers from TacOpsWeaponController.
        /// Tac-Stance retains fast CQB walk speed (~0.88-0.92x) and never blocks breaking into sprint.
        /// </summary>
        public void SetCombatStance(
            bool isAiming,
            float adsBlend,
            float weaponAdsMoveSpeedMultiplier,
            bool isTacStance,
            float tacStanceBlend,
            float weaponTacStanceMoveSpeedMultiplier)
        {
            _isAiming = isAiming;
            _adsBlend = Mathf.Clamp01(adsBlend);
            _adsMoveSpeedMultiplier = Mathf.Clamp(weaponAdsMoveSpeedMultiplier, 0.3f, 1f);
            _isTacStance = isTacStance && !isAiming;
            _tacStanceBlend = Mathf.Clamp01(tacStanceBlend);
            _tacStanceMoveSpeedMultiplier = Mathf.Clamp(weaponTacStanceMoveSpeedMultiplier, 0.5f, 1f);
            if (_isAiming)
            {
                _isSprinting = false;
                _isTacSprinting = false;
            }
        }

        /// <summary>
        /// Adds a crisp forward melee lunge burst.
        /// </summary>
        public void ApplyMeleeLunge(Vector3 worldForward, float lungeSpeed)
        {
            Vector3 flatDir = worldForward;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude < 0.001f)
            {
                flatDir = transform.forward;
            }
            flatDir.Normalize();

            CancelSprintForCombat();
            _planarVelocity = flatDir * Mathf.Max(_planarVelocity.magnitude, lungeSpeed);
        }

        /// <summary>
        /// Restores player health (e.g., +35 HP tactical stim from Resupply Station).
        /// </summary>
        public void Heal(float amount)
        {
            if (!_isAlive || amount <= 0f)
            {
                return;
            }

            _lastDirectHealFrame = Time.frameCount;
            _currentHealth = Mathf.Min(maxHealth, _currentHealth + amount);
            UpdateLowHealthAudioFactor();
            PublishHudState();
        }

        /// <summary>
        /// Cleanly resets player position, rotation, vitals, armor, stamina, and stances for fresh match start.
        /// </summary>
        public void ResetForMatch(Vector3 spawnPosition, Quaternion spawnRotation)
        {
            TeleportAndResetVitalsInternal(spawnPosition, spawnRotation, isRespawn: false);
        }

        /// <summary>
        /// Cleanly teleports the player to a safe FFA respawn point, restores 100 HP, preserves surviving armor,
        /// and grants fresh spawn invulnerability.
        /// </summary>
        public void RespawnAt(Vector3 spawnPosition, Quaternion spawnRotation)
        {
            TeleportAndResetVitalsInternal(spawnPosition, spawnRotation, isRespawn: true);
        }

        private void TeleportAndResetVitalsInternal(Vector3 spawnPosition, Quaternion spawnRotation, bool isRespawn)
        {
            SpawnSerial++;
            if (controller != null)
            {
                controller.enabled = false;
            }

            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            ConfigureCapsuleImmediate(standCapsuleHeight);

            if (controller != null)
            {
                controller.enabled = true;
            }

            ResetTraversal();
            _planarVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _isGrounded = true;
            _wasGrounded = true;
            _timeSinceGrounded = 0f;
            _jumpBufferTimer = 0f;
            _peakFallSpeed = 0f;

            _isCrouching = false;
            _slideConsumedCrouchHold = false;
            _isSprinting = false;
            _isTacSprinting = false;
            _isSliding = false;
            _isVaulting = false;
            _vaultTimer = 0f;
            _vaultCooldownTimer = 0f;
            _vaultObstacleHeight = 0f;
            _vaultIsOverMantle = false;
            _pendingAutoStandAfterSlide = false;
            playerInput?.ResetToggles();
            _slideTimer = 0f;
            _slideCooldownTimer = 0f;
            _slideScuffTimer = 0f;
            _slideJumpMomentumActive = false;
            _activeSlideStartSpeed = slideInitialSpeed;
            _slideRollSign = -1f;
            _tacSprintStamina = 1f;
            _tacSprintRegenDelayTimer = 0f;
            _tacSprintExhausted = false;
            _sprintSuppressTimer = 0f;
            _leanCurrent = 0f;
            _isAiming = false;
            _adsBlend = 0f;
            _isTacStance = false;
            _tacStanceBlend = 0f;
            _bobPhase = 0f;
            _groundStride = default;

            _currentHealth = maxHealth;
            _isAlive = true;
            _timeSinceLastDamage = 99f;
            _isRegenerating = false;

            if (playerHealth != null)
            {
                if (isRespawn)
                {
                    playerHealth.OnPlayerRespawned();
                }
                else
                {
                    playerHealth.ResetForMatch();
                }
            }

            if (cameraRig != null)
            {
                cameraRig.ResetOrientation(spawnRotation.eulerAngles.y, 0f, standEyeHeight);
            }

            TacOpsServices.Audio?.SetLowHealthFactor(0f);
            PublishHudState();
        }

        internal void LanHealth(float hp)
        {
            if (!_isAlive || hp<=0 || Mathf.Abs(_currentHealth-hp)<.01f) return;
            _currentHealth=hp;
            UpdateLowHealthAudioFactor();
            PublishHudState();
        }

        public HitResult ApplyDamage(in DamageInfo info)
        {
            if (LanRoom.Playing && !LanRoom.Current.Applying)
                return LanRoom.Current.Hurt(LanRoom.Current.Local, info);
            if (!_isAlive || _currentGameState != GameState.Playing || info.Amount <= 0f)
            {
                return new HitResult { Accepted = false };
            }

            bool blockedByInvuln = false;
            bool absorbedByHelmet = false;
            bool absorbedByBodyArmor = false;
            float armorDamageAbsorbed = 0f;
            float hpIncoming = info.Amount;

            if (!LanRoom.Playing && playerHealth != null)
            {
                hpIncoming = playerHealth.ProcessIncomingDamage(
                    in info,
                    out blockedByInvuln,
                    out absorbedByHelmet,
                    out absorbedByBodyArmor,
                    out armorDamageAbsorbed);
            }

            if (blockedByInvuln)
            {
                return new HitResult
                {
                    Accepted = false,
                    DamageDealt = 0f,
                    Killed = false,
                    IsHeadshot = info.HitZone == HitZone.Head,
                    HitZone = info.HitZone,
                    SurfaceType = SurfaceType.Metal,
                    TargetName = "OPERATOR",
                    HitPoint = info.Point != Vector3.zero ? info.Point : transform.position + Vector3.up * 1.2f
                };
            }

            float previousHp = _currentHealth;
            _currentHealth = Mathf.Max(0f, _currentHealth - hpIncoming);
            float dealt = previousHp - _currentHealth;
            float perceivedImpact = dealt + armorDamageAbsorbed * 0.35f;

            _timeSinceLastDamage = 0f;
            _isRegenerating = false;

            Vector3 damageSource = info.SourcePosition != Vector3.zero
                ? info.SourcePosition
                : (info.Attacker != null ? info.Attacker.transform.position : transform.position - info.Direction * 5f);

            if (cameraRig != null)
            {
                cameraRig.TriggerDamagePunch(damageSource, Mathf.Max(4f, perceivedImpact));
            }

            TacOpsAudioManager audioMgr = (TacOpsServices.Audio as TacOpsAudioManager) ?? TacOpsAudioManager.Instance;
            if (absorbedByHelmet)
            {
                if (audioMgr != null)
                {
                    audioMgr.PlayPlayerHelmetAbsorb();
                }
                else
                {
                    TacOpsServices.Audio?.PlayOneShot(SoundEventId.PlayerHurt, transform.position, 0.72f, Random.Range(1.06f, 1.15f));
                }

                if (dealt > 0.5f)
                {
                    TacOpsServices.Audio?.PlayOneShot(SoundEventId.PlayerHurt, transform.position, 0.32f, Random.Range(0.95f, 1.05f));
                }
            }
            else if (absorbedByBodyArmor)
            {
                if (audioMgr != null)
                {
                    audioMgr.PlayPlayerBodyArmorHit();
                }
                else
                {
                    TacOpsServices.Audio?.PlayOneShot(SoundEventId.PropImpact, transform.position, 0.68f, Random.Range(1.12f, 1.26f));
                }

                if (dealt > 0.5f)
                {
                    TacOpsServices.Audio?.PlayOneShot(SoundEventId.PlayerHurt, transform.position, 0.36f, Random.Range(0.95f, 1.05f));
                }
            }
            else
            {
                TacOpsServices.Audio?.PlayOneShot(
                    SoundEventId.PlayerHurt,
                    transform.position,
                    Mathf.Clamp01(0.65f + (dealt / 45f) * 0.35f),
                    Random.Range(0.95f, 1.05f));
            }

            float healthNorm = maxHealth > 0.001f ? Mathf.Clamp01(_currentHealth / maxHealth) : 0f;
            TacOpsEvents.RaisePlayerDamaged(Mathf.Max(0.1f, perceivedImpact), damageSource, healthNorm);
            UpdateLowHealthAudioFactor();

            bool killed = _currentHealth <= 0f;
            if (killed)
            {
                _isAlive = false;
                ResetTraversal();
                _isSprinting = false;
                _isTacSprinting = false;
                _isSliding = false;
                _isVaulting = false;
                _vaultTimer = 0f;
                _pendingAutoStandAfterSlide = false;
                _slideConsumedCrouchHold = false;
                _slideJumpMomentumActive = false;
                StopSlideAudioEarly(0.10f);
                TacOpsServices.Audio?.SetLowHealthFactor(0f);
                if (LanRoom.Playing)
                {
                    TacOps.Combat.TacOpsGameLoop.Instance.NotifyPlayerDied(new PlayerDeathEvent {
                        KillerName=info.AttackerCallsign, KillerSlotId=info.AttackerSlotId,
                        KillerWorldPosition=info.SourcePosition, HasKillerPosition=true, LethalHitDirection=info.Direction,
                        KilledByHeadshot=info.HitZone==HitZone.Head,KilledByExplosion=info.IsExplosive,KillerWeaponId=info.WeaponId });
                }
                TacOpsEvents.RaisePlayerDied();
                if (!LanRoom.Playing) TacOpsServices.GameLoop?.NotifyPlayerDied();
            }

            PublishHudState();

            return new HitResult
            {
                Accepted = true,
                DamageDealt = dealt + armorDamageAbsorbed,
                Killed = killed,
                IsHeadshot = info.HitZone == HitZone.Head,
                HitZone = info.HitZone,
                SurfaceType = (absorbedByHelmet || absorbedByBodyArmor) ? SurfaceType.Metal : SurfaceType.Flesh,
                TargetName = "OPERATOR",
                ScoreAwarded = 0,
                HitPoint = info.Point != Vector3.zero ? info.Point : transform.position + Vector3.up * 1.2f
            };
        }

        private void UpdateTimers(float dt)
        {
            TickTraversalInput(dt);
            if (_slideCooldownTimer > 0f) _slideCooldownTimer = Mathf.Max(0f, _slideCooldownTimer - dt);
            if (_vaultCooldownTimer > 0f) _vaultCooldownTimer = Mathf.Max(0f, _vaultCooldownTimer - dt);
            if (_sprintSuppressTimer > 0f) _sprintSuppressTimer = Mathf.Max(0f, _sprintSuppressTimer - dt);
            if (_jumpBufferTimer > 0f) _jumpBufferTimer = Mathf.Max(0f, _jumpBufferTimer - dt);

            if (playerInput != null && playerInput.JumpPressedThisFrame)
            {
                _jumpBufferTimer = jumpBufferSeconds;
            }
        }

        private void UpdateStanceAndMovement(float dt)
        {
            if (_isVaulting)
            {
                TickActiveVault(dt);
                return;
            }

            Vector2 moveInput = playerInput != null ? playerInput.Move : Vector2.zero;
            bool sprintHeld = playerInput != null && playerInput.SprintHeld;
            bool sprintPressed = playerInput != null && playerInput.SprintPressedThisFrame;
            bool crouchPressed = playerInput != null && playerInput.CrouchPressedThisFrame;
            bool rawCrouchHeld = playerInput != null && playerInput.RawCrouchHeld;
            bool useToggleCrouch = playerInput != null && playerInput.IsToggleCrouchEnabled;

            if (!rawCrouchHeld)
            {
                _slideConsumedCrouchHold = false;
            }

            if (sprintPressed && TrySideStep(moveInput)) sprintPressed = false;
            if (sprintPressed)
            {
                bool isDoubleTap = (Time.time - _lastSprintTapTime) <= 0.32f;
                _lastSprintTapTime = Time.time;
                if (isDoubleTap && _tacSprintStamina > 0.15f)
                {
                    _tacSprintExhausted = false;
                }
            }

            Vector3 wishDir = transform.right * moveInput.x + transform.forward * moveInput.y;
            wishDir.y = 0f;
            if (wishDir.sqrMagnitude > 1f)
            {
                wishDir.Normalize();
            }

            bool movingForward = moveInput.y > 0.55f;
            CheckCounterStep(moveInput, wishDir);

            // Automatically stand back up the instant overhead headroom clears after an obstructed slide or crouch release
            if (_pendingAutoStandAfterSlide && !_isSliding)
            {
                if (!_isCrouching)
                {
                    _pendingAutoStandAfterSlide = false;
                }
                else if (HasStandingCeilingClearance())
                {
                    _isCrouching = false;
                    _pendingAutoStandAfterSlide = false;
                    playerInput?.SetCrouchToggleState(false);
                }
            }

            // --- Crouch (Hold by default, optional Toggle) & Tactical Slide ---
            bool landingSlide = crouchPressed && _isGrounded && _groundGrace > 0f && BeginLandingSlide(moveInput.x);
            if (crouchPressed && _isGrounded && !landingSlide)
            {
                if (_isSliding)
                {
                    // Pressing Ctrl/Crouch mid-slide (past brief trigger guard) cancels cleanly back to standing
                    if (_slideTimer >= 0.14f)
                    {
                        _slideConsumedCrouchHold = true;
                        ExitSlideToStand(stopAudioEarly: true, isJumpCancel: false);
                    }
                }
                else if ((_isSprinting || _isTacSprinting || (sprintHeld && movingForward))
                    && _planarVelocity.magnitude >= slideMinTriggerSpeed
                    && _slideCooldownTimer <= 0f && _brakeTime <= 0f)
                {
                    // Consumes the Ctrl/Crouch press exclusively to launch Slide (never latches _isCrouching)
                    _slideConsumedCrouchHold = true;
                    playerInput?.ClearCrouchToggle();
                    StartTacticalSlide(moveInput.x);
                }
                else if (useToggleCrouch)
                {
                    if (_isCrouching)
                    {
                        if (HasStandingCeilingClearance())
                        {
                            _isCrouching = false;
                            _pendingAutoStandAfterSlide = false;
                            playerInput?.SetCrouchToggleState(false);
                        }
                        else
                        {
                            _pendingAutoStandAfterSlide = true;
                            playerInput?.SetCrouchToggleState(true);
                        }
                    }
                    else
                    {
                        _isCrouching = true;
                        _pendingAutoStandAfterSlide = false;
                        _isSprinting = false;
                        _isTacSprinting = false;
                        playerInput?.SetCrouchToggleState(true);
                    }
                }
            }

            if (!useToggleCrouch && !_isSliding)
            {
                bool wantsHoldCrouch = rawCrouchHeld && !_slideConsumedCrouchHold;
                if (wantsHoldCrouch && _isGrounded)
                {
                    _isCrouching = true;
                    _pendingAutoStandAfterSlide = false;
                    _isSprinting = false;
                    _isTacSprinting = false;
                }
                else if (!wantsHoldCrouch && _isCrouching)
                {
                    if (HasStandingCeilingClearance())
                    {
                        _isCrouching = false;
                        _pendingAutoStandAfterSlide = false;
                    }
                    else
                    {
                        _pendingAutoStandAfterSlide = true;
                    }
                }
            }

            // Tapping Sprint mid-slide cancels cleanly into standing (and resumes sprint immediately if headroom permits)
            if (_isSliding && sprintPressed && movingForward && _slideTimer >= 0.16f)
            {
                ExitSlideToStand(stopAudioEarly: true, isJumpCancel: false);
            }

            // Pressing Sprint while crouched stands up if headroom permits
            if (sprintHeld && movingForward && _isCrouching && !_isSliding && _isGrounded && HasStandingCeilingClearance() && (useToggleCrouch || !rawCrouchHeld))
            {
                _isCrouching = false;
                _pendingAutoStandAfterSlide = false;
                playerInput?.SetCrouchToggleState(false);
            }

            // --- Sprint & Tactical Sprint State ---
            if (_isSliding)
            {
                _isSprinting = false;
                _isTacSprinting = false;
            }
            else
            {
                bool canSprint = sprintHeld && !IsSideStepping
                    && movingForward
                    && _isGrounded
                    && !_isCrouching
                    && !_isAiming
                    && _sprintSuppressTimer <= 0f;

                if (canSprint)
                {
                    if (!_isSprinting && !_isTacSprinting && _tacSprintStamina >= tacSprintEngageThreshold)
                    {
                        _tacSprintExhausted = false;
                    }

                    if (!_tacSprintExhausted && _tacSprintStamina > 0.001f)
                    {
                        _isTacSprinting = true;
                        _isSprinting = true;
                        _tacSprintStamina = Mathf.Max(0f, _tacSprintStamina - (dt / Mathf.Max(0.25f, tacSprintMaxDuration)));
                        _tacSprintRegenDelayTimer = tacSprintRegenDelay;

                        if (_tacSprintStamina <= 0.001f)
                        {
                            _tacSprintExhausted = true;
                            _isTacSprinting = false;
                        }
                    }
                    else
                    {
                        _isTacSprinting = false;
                        _isSprinting = true;
                        _tacSprintRegenDelayTimer = Mathf.Max(_tacSprintRegenDelayTimer, tacSprintRegenDelay * 0.4f);
                    }
                }
                else
                {
                    _isSprinting = false;
                    _isTacSprinting = false;
                }
            }

            // Regenerate tactical sprint stamina when not tac-sprinting
            if (!_isTacSprinting)
            {
                if (_tacSprintRegenDelayTimer > 0f)
                {
                    _tacSprintRegenDelayTimer = Mathf.Max(0f, _tacSprintRegenDelayTimer - dt);
                }
                else if (_tacSprintStamina < 1f)
                {
                    _tacSprintStamina = Mathf.Min(1f, _tacSprintStamina + tacSprintRegenRate * dt);
                    if (_tacSprintStamina >= tacSprintEngageThreshold)
                    {
                        _tacSprintExhausted = false;
                    }
                }
            }

            // A jump near a tall face redirects a slide or a jump. Low ledges keep the vault action.
            if (_jumpBufferTimer > 0f && !_pushSpent) TryWallPush(wishDir);
            if (_jumpBufferTimer > 0f && !_pushSpent && _vaultCooldownTimer <= 0f && (_isGrounded || _timeSinceGrounded <= 0.35f))
            {
                if (TryStartVault(wishDir, moveInput))
                {
                    return;
                }
            }

            // --- Coyote Time & Jump (including Jump-Cancel from Tactical Slide!) ---
            bool canJumpFromGround = _isGrounded || _timeSinceGrounded <= coyoteTimeSeconds;
            if (_jumpBufferTimer > 0f && canJumpFromGround)
            {
                bool launchedFromSlide = false;
                if (_isSliding)
                {
                    launchedFromSlide = true;
                    float speed = Mathf.Min(_planarVelocity.magnitude * .96f, tacSprintSpeed * 1.18f);
                    ExitSlideToStand(stopAudioEarly: true, isJumpCancel: true);
                    _planarVelocity = _slideDirection * speed;
                }
                else if (_isCrouching && HasStandingCeilingClearance())
                {
                    _isCrouching = false;
                    _pendingAutoStandAfterSlide = false;
                    playerInput?.SetCrouchToggleState(false);
                }

                if (!_isCrouching || HasStandingCeilingClearance())
                {
                    _brakeTime = _groundGrace = _plantGrace = 0f;
                    _isSprinting = _isTacSprinting = false;
                    _verticalVelocity = Mathf.Sqrt(2f * Mathf.Abs(gravity) * jumpHeight);
                    _isGrounded = false;
                    _slideJumpMomentumActive = launchedFromSlide;
                    _timeSinceGrounded = coyoteTimeSeconds + 0.1f;
                    _jumpBufferTimer = 0f;

                    TacOpsServices.Audio?.PlayOneShot(
                        SoundEventId.Jump,
                        transform.position,
                        launchedFromSlide ? 0.86f : 0.75f,
                        launchedFromSlide ? Random.Range(1.03f, 1.11f) : Random.Range(0.96f, 1.05f));
                }
            }

            // --- Planar Velocity Computation ---
            if (_isSliding)
            {
                _slideTimer += dt;
                float t = Mathf.Clamp01(_slideTimer / Mathf.Max(0.1f, slideDuration));
                // Two-phase C1 ease-out friction curve: holds high speed through first 55%, then smoothly
                // decelerates into crouch/stand (~7.72m Sprint / ~8.32m TacSprint flat glide distance).
                float speedFactor = EvaluateSlideSpeedFactor(t);
                float currentSlideSpeed = Mathf.Lerp(slideEndSpeed, _activeSlideStartSpeed, speedFactor);

                _planarVelocity = CarveSlide(moveInput, currentSlideSpeed, speedFactor, dt);

                // Periodic low ground dust / spark scuff bursts while gliding fast
                _slideScuffTimer -= dt;
                if (_slideScuffTimer <= 0f && currentSlideSpeed >= 4.6f && _isGrounded)
                {
                    _slideScuffTimer = slideScuffInterval;
                    EmitSlideGroundScuff(currentSlideSpeed);
                }

                if (t >= 1f || !_isGrounded)
                {
                    ExitSlideToStand(stopAudioEarly: !_isGrounded, isJumpCancel: false);
                }
            }
            else if (!DriveSideStep(dt))
            {
                IntegrateLocomotion(wishDir, dt);
            }

            // --- Vertical Velocity & CharacterController Move ---
            if (_isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = groundedStickVelocity;
            }
            else
            {
                _verticalVelocity += gravity * dt;
                if (_verticalVelocity < -_peakFallSpeed)
                {
                    _peakFallSpeed = -_verticalVelocity;
                }
            }

            Vector3 prevPosition = transform.position;
            Vector3 motion = new Vector3(_planarVelocity.x, _verticalVelocity, _planarVelocity.z) * dt;
            CollisionFlags flags = controller.Move(motion);

            if ((flags & CollisionFlags.Above) != 0 && _verticalVelocity > 0f)
            {
                _verticalVelocity = 0f;
            }

            _wasGrounded = _isGrounded;
            _isGrounded = controller.isGrounded || (flags & CollisionFlags.Below) != 0;
            if ((flags & CollisionFlags.Sides) != 0 && !_isSliding && (!_wasGrounded || IsSideStepping))
            {
                _stepRemaining = 0f;
                // Do not store velocity into a wall and convert it to free speed at touchdown.
                Vector3 actual = Vector3.ProjectOnPlane(transform.position - prevPosition, Vector3.up) / dt;
                _planarVelocity = Vector3.ClampMagnitude(actual, _planarVelocity.magnitude);
            }

            if (_isSliding)
            {
                Vector3 actualPlanarDelta = transform.position - prevPosition;
                actualPlanarDelta.y = 0f;
                float actualPlanarSpeed = actualPlanarDelta.magnitude / dt;
                if (!_isGrounded || (_slideTimer >= 0.16f && actualPlanarSpeed < slideEndSpeed * 0.50f))
                {
                    ExitSlideToStand(stopAudioEarly: true, isJumpCancel: false);
                }
            }

            if (_isGrounded)
            {
                if (!_wasGrounded) ResolveLanding(moveInput);
                if (!_wasGrounded && _peakFallSpeed > 2.2f)
                {
                    float cushion = _isSliding ? .32f : HasSoftLanding ? .48f : 1f;
                    cameraRig?.TriggerLandingDip(_peakFallSpeed, cushion);
                    float force = Mathf.Lerp(.53f, 1f, Mathf.InverseLerp(2.2f, 11f, _peakFallSpeed));
                    // Briefly losing the ground on stairs is still part of a stride.
                    if (!_isSliding && _timeSinceGrounded >= .09f)
                        _groundStride.Land(this, true, force * Mathf.Lerp(.35f, 1f, cushion));
                }

                _timeSinceGrounded = 0f;
                _peakFallSpeed = 0f;
            }
            else
            {
                _timeSinceGrounded += dt;
            }

            // --- Stride-Synced Footsteps & Headbob Phase ---
            UpdateFootstepsAndBobPhase(dt, transform.position - prevPosition, wishDir.sqrMagnitude < .001f && !IsSideStepping);
        }

        private bool TryStartVault(Vector3 wishDir, Vector2 moveInput)
        {
            if (controller == null)
            {
                return false;
            }

            // Require player to be pushing into the obstacle (never trigger vault while standing still or backing up)
            Vector3 probeDir = wishDir;
            probeDir.y = 0f;
            if (probeDir.sqrMagnitude < 0.08f)
            {
                if (moveInput.y <= 0.25f)
                {
                    return false;
                }
                probeDir = transform.forward;
                probeDir.y = 0f;
            }
            if (probeDir.sqrMagnitude < 0.01f)
            {
                return false;
            }
            probeDir.Normalize();

            int envMask = TacOpsLayers.WorldGeometryMask & ~TacOpsLayers.PlayerMask;
            float feetY = transform.position.y;
            float probeDist = Mathf.Max(0.85f, vaultProbeDistance);

            // Low-to-mid horizontal obstacle probe (catches barriers, crates, Hesco walls, sandbags, and windowsills)
            RaycastHit wallHit = default;
            bool hitObstacle = false;
            float[] probeHeights = { 0.56f, 0.88f, 0.38f };
            for (int i = 0; i < probeHeights.Length; i++)
            {
                Vector3 origin = transform.position + Vector3.up * probeHeights[i];
                if (Physics.SphereCast(origin, 0.22f, probeDir, out RaycastHit h, probeDist, envMask, QueryTriggerInteraction.Ignore))
                {
                    if (h.collider != null && h.normal.y <= 0.52f)
                    {
                        wallHit = h;
                        hitObstacle = true;
                        break;
                    }
                }
            }

            if (!hitObstacle)
            {
                return false;
            }

            Vector3 wallNormalFlat = new Vector3(wallHit.normal.x, 0f, wallHit.normal.z);
            if (wallNormalFlat.sqrMagnitude < 0.01f)
            {
                return false;
            }
            wallNormalFlat.Normalize();

            Vector3 intoWall = -wallNormalFlat;
            if (Vector3.Dot(probeDir, intoWall) < 0.42f)
            {
                return false;
            }

            // Downward ledge-top discovery slightly inside the struck obstacle face
            float topCastStartY = feetY + vaultMaxHeight + 0.28f;
            float topCastLen = (vaultMaxHeight - vaultMinHeight) + 0.42f;
            float baseHorizDist = Mathf.Max(0.28f, wallHit.distance + 0.30f);

            RaycastHit topHit = default;
            bool foundLedgeTop = false;
            float[] inwardOffsets = { 0.0f, 0.22f };
            for (int i = 0; i < inwardOffsets.Length; i++)
            {
                Vector3 topOrigin = new Vector3(
                    transform.position.x + intoWall.x * (baseHorizDist + inwardOffsets[i]),
                    topCastStartY,
                    transform.position.z + intoWall.z * (baseHorizDist + inwardOffsets[i]));

                if (Physics.Raycast(topOrigin, Vector3.down, out RaycastHit th, topCastLen, envMask, QueryTriggerInteraction.Ignore))
                {
                    float hDiff = th.point.y - feetY;
                    if (th.normal.y >= 0.65f && hDiff >= vaultMinHeight && hDiff <= vaultMaxHeight)
                    {
                        topHit = th;
                        foundLedgeTop = true;
                        break;
                    }
                }
            }

            if (!foundLedgeTop)
            {
                return false;
            }

            float obstacleHeight = topHit.point.y - feetY;
            float checkRadius = Mathf.Max(0.24f, controller.radius - 0.08f);
            Vector3 ledgeStandPos = new Vector3(topHit.point.x, topHit.point.y + 0.04f, topHit.point.z) + intoWall * 0.16f;

            // Check whether the obstacle is a thin waist-high barrier / 1F windowsill we can vault straight OVER
            bool canVaultOver = false;
            Vector3 overEndPos = ledgeStandPos;
            bool passThroughClear = HasCapsuleClearanceAt(ledgeStandPos, crouchCapsuleHeight - 0.04f, checkRadius, envMask);
            if (passThroughClear)
            {
                Vector3 farProbeTop = new Vector3(
                    topHit.point.x + intoWall.x * vaultOverExtraDistance,
                    topHit.point.y + 0.45f,
                    topHit.point.z + intoWall.z * vaultOverExtraDistance);

                if (Physics.Raycast(farProbeTop, Vector3.down, out RaycastHit farFloorHit, obstacleHeight + 1.25f, envMask, QueryTriggerInteraction.Ignore))
                {
                    float dropBelowLedge = topHit.point.y - farFloorHit.point.y;
                    if (dropBelowLedge >= 0.38f && farFloorHit.normal.y >= 0.62f)
                    {
                        Vector3 farStandCandidate = new Vector3(farFloorHit.point.x, Mathf.Max(farFloorHit.point.y + 0.04f, topHit.point.y - 0.15f), farFloorHit.point.z);
                        if (HasCapsuleClearanceAt(farFloorHit.point + Vector3.up * 0.04f, standCapsuleHeight - 0.06f, checkRadius, envMask))
                        {
                            canVaultOver = true;
                            overEndPos = farStandCandidate;
                        }
                    }
                }
            }

            bool canMantleOnto = HasCapsuleClearanceAt(ledgeStandPos, standCapsuleHeight - 0.06f, checkRadius, envMask);
            if (!canVaultOver && !canMantleOnto)
            {
                return false;
            }

            // Ensure upward lift right above the player is clear of low overhangs
            if (!HasCapsuleClearanceAt(transform.position + Vector3.up * Mathf.Min(0.45f, obstacleHeight * 0.65f), crouchCapsuleHeight, checkRadius, envMask))
            {
                return false;
            }

            if (_isSliding)
            {
                ExitSlideToStand(stopAudioEarly: true, isJumpCancel: true);
            }

            _brakeTime = _plantGrace = _landBuffer = _groundGrace = 0f;
            _groundStride.Stop();
            _isVaulting = true;
            _isCrouching = false;
            _pendingAutoStandAfterSlide = false;
            _slideConsumedCrouchHold = false;
            _isSprinting = false;
            _isTacSprinting = false;
            _isGrounded = false;
            _slideJumpMomentumActive = false;
            _jumpBufferTimer = 0f;
            _timeSinceGrounded = coyoteTimeSeconds + 0.1f;
            playerInput?.ClearCrouchToggle();

            _vaultTimer = 0f;
            _vaultObstacleHeight = obstacleHeight;
            _vaultIsOverMantle = canVaultOver;
            _vaultDirection = Vector3.Slerp(intoWall, probeDir, 0.25f);
            _vaultDirection.y = 0f;
            _vaultDirection = _vaultDirection.sqrMagnitude > 0.001f ? _vaultDirection.normalized : intoWall;
            _vaultStartPos = transform.position;
            _vaultApexPos = new Vector3(
                Mathf.Lerp(_vaultStartPos.x, ledgeStandPos.x, 0.72f),
                topHit.point.y + 0.07f,
                Mathf.Lerp(_vaultStartPos.z, ledgeStandPos.z, 0.72f));
            _vaultEndPos = canVaultOver ? overEndPos : ledgeStandPos;

            float carriedSpeed = Mathf.Max(_planarVelocity.magnitude, vaultMinExitSpeed, 4.65f);
            _vaultExitSpeed = Mathf.Clamp(carriedSpeed, 4.65f, tacSprintSpeed * 0.96f);
            _vaultRollSign = Mathf.Abs(moveInput.x) > 0.12f ? (moveInput.x > 0f ? -1f : 1f) : -1f;
            _verticalVelocity = 0f;

            TacOpsAudioManager audioMgr = (TacOpsServices.Audio as TacOpsAudioManager) ?? TacOpsAudioManager.Instance;
            if (audioMgr != null)
            {
                audioMgr.PlayVaultFoley(topHit.point);
            }
            else
            {
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.Jump, topHit.point, 0.85f, Random.Range(0.92f, 1.02f));
            }

            return true;
        }

        private void TickActiveVault(float dt)
        {
            float dur = Mathf.Max(0.18f, vaultDuration);
            _vaultTimer += dt;
            float t = Mathf.Clamp01(_vaultTimer / dur);

            // Smooth C1 cubic Hermite lift + carry (avoids any GLSL-order SmoothStep ambiguity)
            Vector3 desiredPos;
            const float apexSplit = 0.54f;
            if (t <= apexSplit)
            {
                float u = t / apexSplit;
                float uY = 1f - (1f - u) * (1f - u);
                float uH = u * u * (3f - 2f * u);
                desiredPos = new Vector3(
                    Mathf.Lerp(_vaultStartPos.x, _vaultApexPos.x, uH),
                    Mathf.Lerp(_vaultStartPos.y, _vaultApexPos.y, uY),
                    Mathf.Lerp(_vaultStartPos.z, _vaultApexPos.z, uH));
            }
            else
            {
                float u = (t - apexSplit) / (1f - apexSplit);
                float uSmooth = u * u * (3f - 2f * u);
                desiredPos = new Vector3(
                    Mathf.Lerp(_vaultApexPos.x, _vaultEndPos.x, uSmooth),
                    Mathf.Lerp(_vaultApexPos.y, _vaultEndPos.y, u * u),
                    Mathf.Lerp(_vaultApexPos.z, _vaultEndPos.z, uSmooth));
            }

            Vector3 prevPos = transform.position;
            Vector3 step = desiredPos - prevPos;
            controller.Move(step);

            _planarVelocity = _vaultDirection * _vaultExitSpeed;
            _verticalVelocity = _vaultIsOverMantle && t > apexSplit ? -1.8f : 0f;

            // Abort safely if unexpected dynamic geometry completely stops the mantle mid-arc
            if (t >= 0.25f && step.sqrMagnitude > 0.01f && (transform.position - prevPos).sqrMagnitude < 0.0001f)
            {
                FinishVault(aborted: true);
                return;
            }

            if (TryVaultPush(t)) return;
            if (t >= 1f) _jumpBufferTimer = 0f;
            if (t >= 1f)
            {
                FinishVault(aborted: false);
            }
        }

        private void FinishVault(bool aborted)
        {
            _isVaulting = false;
            _vaultTimer = 0f;
            _vaultCooldownTimer = vaultCooldown;
            _peakFallSpeed = 0f;
            _planarVelocity = _vaultDirection * (aborted ? Mathf.Max(3.2f, _vaultExitSpeed * 0.72f) : Mathf.Max(4.65f, _vaultExitSpeed));
            _verticalVelocity = _vaultIsOverMantle ? -2.2f : groundedStickVelocity;
            _isGrounded = !_vaultIsOverMantle && !aborted;
            _wasGrounded = _isGrounded;
            _timeSinceGrounded = _isGrounded ? 0f : 0.04f;
            if (_isGrounded) _groundStride.Land(this, true, .60f);
        }

        private static bool HasCapsuleClearanceAt(Vector3 feetPos, float height, float radius, int mask)
        {
            float safeRadius = Mathf.Max(0.16f, radius);
            float bottomY = safeRadius + 0.05f;
            float topY = Mathf.Max(bottomY + 0.02f, height - safeRadius);
            return !Physics.CheckCapsule(
                feetPos + Vector3.up * bottomY,
                feetPos + Vector3.up * topY,
                safeRadius,
                mask,
                QueryTriggerInteraction.Ignore);
        }

        private void StartTacticalSlide(float strafeInputX = 0f, float carriedSpeed = 0f)
        {
            bool wasTacSprinting = _isTacSprinting;
            _isSliding = true;
            _isCrouching = false;
            _pendingAutoStandAfterSlide = false;
            _isSprinting = false;
            _isTacSprinting = false;
            _slideJumpMomentumActive = false;
            _slideTimer = 0f;
            _slideScuffTimer = slideScuffInterval * 0.7f;
            _slideStartPosition = transform.position;

            // Bias slide camera roll (+/-4.2 deg) cleanly toward strafe direction (default right-knee drop = -1)
            if (Mathf.Abs(strafeInputX) > 0.12f)
            {
                _slideRollSign = strafeInputX > 0f ? -1f : 1f;
            }
            else
            {
                _slideRollSign = -1f;
            }

            Vector3 dir = _planarVelocity;
            dir.y = 0f;
            _slideDirection = dir.sqrMagnitude > 0.01f ? dir.normalized : transform.forward;
            _activeSlideStartSpeed = carriedSpeed > 0f ? carriedSpeed :
                (wasTacSprinting ? slideTacSprintInitialSpeed : slideInitialSpeed);
            _planarVelocity = _slideDirection * _activeSlideStartSpeed;

            // Crisp opening knee-pad ground scuff / spark burst
            EmitSlideGroundScuff(_activeSlideStartSpeed);

            // Extended ~0.95s V10 tactical slide scrape + cloth whoosh (with clean legacy fallback)
            TacOpsAudioManager audioMgr = (TacOpsServices.Audio as TacOpsAudioManager) ?? TacOpsAudioManager.Instance;
            if (audioMgr != null)
            {
                audioMgr.PlaySlideWhooshV10(transform.position);
            }
            else
            {
                TacOpsServices.Audio?.PlayOneShot(
                    SoundEventId.Slide,
                    transform.position,
                    0.92f,
                    Random.Range(0.95f, 1.05f));
            }
        }

        private void ExitSlideToStand(bool stopAudioEarly = false, bool isJumpCancel = false)
        {
            if (_isSliding)
            {
                Vector3 glideDelta = transform.position - _slideStartPosition;
                glideDelta.y = 0f;
                _lastSlideDistanceMeters = glideDelta.magnitude;
            }

            _isSliding = false;
            _slideCooldownTimer = isJumpCancel ? slideCooldown * 0.85f : slideCooldown;

            if (stopAudioEarly)
            {
                StopSlideAudioEarly(isJumpCancel ? 0.10f : 0.14f);
            }

            if (HasStandingCeilingClearance())
            {
                _isCrouching = false;
                _pendingAutoStandAfterSlide = false;
                playerInput?.SetCrouchToggleState(false);
            }
            else
            {
                // Low obstacle overhead: stay crouched ONLY while obstructed, then auto-stand once headroom clears
                _isCrouching = true;
                _pendingAutoStandAfterSlide = true;
                playerInput?.SetCrouchToggleState(true);
            }
        }

        private static void StopSlideAudioEarly(float fadeSeconds)
        {
            TacOpsAudioManager audioMgr = (TacOpsServices.Audio as TacOpsAudioManager) ?? TacOpsAudioManager.Instance;
            if (audioMgr != null)
            {
                audioMgr.StopSlideWhooshV10(fadeSeconds);
            }
        }

        /// <summary>
        /// C1-continuous two-phase slide friction curve:
        /// - [0.00..0.55]: holds 100% -> 62% of velocity boost for thrilling extended glide momentum
        /// - [0.55..1.00]: smooth cubic Hermite deceleration down to 0% with zero jerk at stand-up
        /// Normalized integral = 0.5965 -> Sprint (12.3->2.6 m/s, 0.92s) = 7.72m; TacSprint (13.4->2.6 m/s, 0.92s) = 8.32m.
        /// </summary>
        public static float EvaluateSlideSpeedFactor(float normalizedTime)
        {
            const float holdSplit = 0.55f;
            const float splitFactor = 0.62f;

            float t = Mathf.Clamp01(normalizedTime);
            if (t <= holdSplit)
            {
                float u = t / holdSplit;
                return 1f - (1f - splitFactor) * (u * u);
            }

            float u2 = Mathf.InverseLerp(holdSplit, 1f, t);
            float m0 = (-2f * (1f - splitFactor) / holdSplit) * (1f - holdSplit);
            float sq = u2 * u2;
            float cu = sq * u2;
            float val = (2f * cu - 3f * sq + 1f) * splitFactor + (cu - 2f * sq + u2) * m0;
            return Mathf.Clamp01(val);
        }

        private void EmitSlideGroundScuff(float slideSpeed)
        {
            if (TacOpsServices.Vfx is TacOpsVfxManager vfxMgr)
            {
                SurfaceType surf = ResolveFootstepSurfaceType();
                float intensity = Mathf.InverseLerp(3.5f, slideTacSprintInitialSpeed, slideSpeed);
                Vector3 scuffPos = transform.position + _slideDirection * 0.24f + Vector3.up * 0.04f;
                vfxMgr.SpawnSlideScuff(scuffPos, _slideDirection, surf, Mathf.Clamp(intensity, 0.35f, 1.0f));
            }
        }

        private float ComputeTargetMoveSpeed()
        {
            if (_isCrouching)
            {
                if (_isAiming)
                {
                    return Mathf.Min(crouchSpeed, adsSpeed * 0.85f);
                }
                return _tacStanceBlend > 0.01f
                    ? crouchSpeed * Mathf.Lerp(1f, Mathf.Clamp(_tacStanceMoveSpeedMultiplier, 0.84f, 1f), _tacStanceBlend)
                    : crouchSpeed;
            }

            if (_isAiming)
            {
                float weaponDrivenAds = walkSpeed * _adsMoveSpeedMultiplier;
                return Mathf.Min(adsSpeed, weaponDrivenAds > 0.5f ? weaponDrivenAds : adsSpeed);
            }

            if (_isTacSprinting)
            {
                return tacSprintSpeed;
            }

            if (_isSprinting)
            {
                return sprintSpeed;
            }

            return _tacStanceBlend > 0.01f
                ? walkSpeed * Mathf.Lerp(1f, _tacStanceMoveSpeedMultiplier, _tacStanceBlend)
                : walkSpeed;
        }

        private void UpdateCapsuleHeight(float dt)
        {
            float targetHeight = _isVaulting
                ? crouchCapsuleHeight
                : (_isSliding
                    ? slideCapsuleHeight
                    : (_isCrouching ? crouchCapsuleHeight : standCapsuleHeight));

            float heightSpeed = _isVaulting ? capsuleTransitionSpeed * 2.4f : capsuleTransitionSpeed;
            float lerp = 1f - Mathf.Exp(-heightSpeed * dt);
            float newHeight = Mathf.Lerp(controller.height, targetHeight, lerp);
            controller.height = newHeight;
            controller.center = new Vector3(0f, newHeight * 0.5f, 0f);
        }

        private void ConfigureCapsuleImmediate(float height)
        {
            if (controller == null) return;
            controller.height = height;
            controller.center = new Vector3(0f, height * 0.5f, 0f);
            controller.radius = 0.38f;
            controller.stepOffset = 0.42f;
            controller.slopeLimit = 45f;
            controller.skinWidth = 0.04f;
        }

        private bool HasStandingCeilingClearance()
        {
            float currentHeight = controller != null ? controller.height : crouchCapsuleHeight;
            float delta = standCapsuleHeight - currentHeight;
            if (delta <= 0.02f)
            {
                return true;
            }

            float baseRadius = controller != null ? controller.radius : 0.38f;
            float checkRadius = Mathf.Max(0.20f, baseRadius - 0.06f);
            float topY = standCapsuleHeight - checkRadius + 0.03f;
            float bottomY = Mathf.Min(topY, Mathf.Max(checkRadius + 0.20f, currentHeight - checkRadius * 0.25f));

            Vector3 bottom = transform.position + Vector3.up * bottomY;
            Vector3 top = transform.position + Vector3.up * topY;
            int overheadMask = TacOpsLayers.WorldGeometryMask & ~TacOpsLayers.PlayerMask;

            return !Physics.CheckCapsule(
                bottom,
                top,
                checkRadius,
                overheadMask,
                QueryTriggerInteraction.Ignore);
        }

        private void UpdateFootstepsAndBobPhase(float dt, Vector3 actualTravel, bool released)
        {
            if (!_isGrounded || _isSliding)
            {
                if (_isSliding || _timeSinceGrounded >= .09f) _groundStride.Stop();
                return;
            }
            float planarSpeed = _planarVelocity.magnitude;
            if (planarSpeed >= .35f)
                _bobPhase += planarSpeed * strideCyclesPerMeter * Mathf.PI * 2f * dt;

            _groundStride.Advance(this, actualTravel, dt, true, _isCrouching, _isSprinting || _isTacSprinting,
                braking: IsBraking, released: released, bob: _bobPhase);
        }

        private SurfaceType ResolveFootstepSurfaceType() => GroundStride.Surface(transform.position);

        private void UpdateLeanAndCameraFeedback(float dt)
        {
            if (cameraRig == null)
            {
                return;
            }

            float targetEye = _isSliding
                ? slideEyeHeight
                : (_isCrouching ? crouchEyeHeight : standEyeHeight);

            // Q/E Tactical Lean (auto-neutralized during sprint/tac-sprint/slide/vault)
            float rawLeanInput = 0f;
            if (playerInput != null && !_isSprinting && !_isTacSprinting && !_isSliding && !_isVaulting && !IsSideStepping)
            {
                if (playerInput.LeanLeftHeld) rawLeanInput -= 1f;
                if (playerInput.LeanRightHeld) rawLeanInput += 1f;
            }

            float response = leanSmoothSpeed * (Mathf.Abs(rawLeanInput) < .01f ? 2.65f : 1.78f);
            _leanCurrent = Mathf.Lerp(_leanCurrent, rawLeanInput, 1f - Mathf.Exp(-response * dt));
            // Clamp after interpolation, even while moving back into cover.
            if (Mathf.Abs(_leanCurrent) > .001f)
            {
                float eye = cameraRig.CurrentEyeLocalY;
                Vector3 eyeCenter = transform.position + Vector3.up * (eye > .25f ? eye : targetEye);
                float side = Mathf.Sign(_leanCurrent);
                if (Physics.SphereCast(eyeCenter, leanSphereCastRadius, transform.right * side,
                    out RaycastHit wallHit, maxLeanOffset + .08f, TraverseMask, QueryTriggerInteraction.Ignore))
                {
                    float limit = Mathf.Max(0f, wallHit.distance - .055f) / Mathf.Max(.01f, maxLeanOffset);
                    _leanCurrent = side * Mathf.Min(Mathf.Abs(_leanCurrent), limit);
                }
            }
            else _leanCurrent = 0f;

            // Camera roll composition: lean roll + strafe roll + slide roll
            float lateralLocalSpeed = Vector3.Dot(_planarVelocity, transform.right);
            float strafeNorm = Mathf.Clamp(lateralLocalSpeed / Mathf.Max(1f, walkSpeed), -1f, 1f);
            float strafeRoll = -strafeNorm * maxStrafeRollDegrees * (1f - _adsBlend * 0.65f);
            float leanRoll = -_leanCurrent * maxLeanRollDegrees * (1f - .32f * _adsBlend);
            float slideRoll = 0f;
            float slideFovWeight = 0f;
            if (_isSliding)
            {
                float st = SlideNormalizedTime;
                float entryRamp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.11f, st));
                float exitEase = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 1.0f, st));
                float rollMag = Mathf.Abs(slideRollDegrees);
                float adsLeveling = 1f - _adsBlend * 0.85f;
                slideRoll = _slideRollSign * rollMag * entryRamp * exitEase * adsLeveling;
                slideFovWeight = Mathf.Lerp(0.28f, 1.0f, EvaluateSlideSpeedFactor(st)) * entryRamp;
            }
            float vaultRoll = 0f;
            float vaultEyeOffset = 0f;
            if (_isVaulting)
            {
                float vt = VaultNormalizedTime;
                float arch = Mathf.Sin(vt * Mathf.PI);
                vaultRoll = _vaultRollSign * vaultCameraRollDegrees * arch;
                vaultEyeOffset = -vaultCameraDipMeters * arch;
            }
            float totalRoll = leanRoll + strafeRoll + slideRoll + vaultRoll + TakeoffRoll() + SideStepRoll();

            // Movement headbob attenuated 85% while ADS
            Vector3 bobOffset = Vector3.zero;
            if (_isGrounded && !_isSliding && !_isVaulting && _planarVelocity.magnitude > 0.35f)
            {
                float speedWeight = Mathf.Clamp01(_planarVelocity.magnitude / sprintSpeed);
                float baseStanceBob = Mathf.Lerp(1f, 0.58f, _tacStanceBlend);
                float adsScale = Mathf.Lerp(baseStanceBob, headbobAdsAttenuation, _adsBlend);
                float sprintBoost = _isTacSprinting ? 1.35f : (_isSprinting ? 1.15f : 1f);
                float amp = speedWeight * adsScale * sprintBoost;

                bobOffset.x = Mathf.Cos(_bobPhase) * headbobAmplitudeX * amp;
                bobOffset.y = Mathf.Sin(_bobPhase * 2f) * headbobAmplitudeY * amp;
            }

            cameraRig.SetMotorCameraState(
                targetEye + vaultEyeOffset,
                _leanCurrent * maxLeanOffset,
                totalRoll,
                bobOffset,
                _isSprinting,
                _isTacSprinting,
                _isSliding,
                slideFovWeight);
        }

        private void UpdateInteractQuery()
        {
            _currentInteractable = null;
            _currentInteractPrompt = string.Empty;

            if (TacOpsServices.ArmoryShop != null && TacOpsServices.ArmoryShop.IsShopOpen)
            {
                return;
            }

            Transform eye = cameraRig != null && cameraRig.MainCamera != null
                ? cameraRig.MainCamera.transform
                : transform;

            float queryRange = Mathf.Max(interactRange, 3.1f);
            bool hitFound = Physics.Raycast(
                eye.position,
                eye.forward,
                out RaycastHit hit,
                queryRange,
                TacOpsLayers.InteractQueryMask,
                QueryTriggerInteraction.Collide);

            if (!hitFound)
            {
                hitFound = Physics.SphereCast(
                    eye.position,
                    0.26f,
                    eye.forward,
                    out hit,
                    queryRange,
                    TacOpsLayers.InteractQueryMask,
                    QueryTriggerInteraction.Collide);
            }

            if (hitFound)
            {
                IInteractable candidate = hit.collider.GetComponent<IInteractable>()
                    ?? hit.collider.GetComponentInParent<IInteractable>();

                if (candidate != null && candidate.CanInteract(gameObject))
                {
                    _currentInteractable = candidate;
                    _currentInteractPrompt = candidate.InteractionPrompt ?? string.Empty;

                    if (playerInput != null && playerInput.InteractPressedThisFrame)
                    {
                        // Cancel any active reload cleanly so pressing [F] at an Armory terminal or interactable NEVER gets blocked mid-reload.
                        TacOpsWeaponController weaponCtrl = TacOpsWeaponController.Instance ?? GetComponent<TacOpsWeaponController>();
                        weaponCtrl?.CancelReloadForInteraction();
                        candidate.Interact(gameObject);
                    }
                }
            }
        }

        private void UpdateHealthRegen(float dt)
        {
            _timeSinceLastDamage += dt;

            if (_currentHealth < maxHealth && _timeSinceLastDamage >= regenDelaySeconds)
            {
                if (!_isRegenerating)
                {
                    _isRegenerating = true;
                    TacOpsServices.Audio?.PlayOneShot(SoundEventId.HealthRegen, transform.position, 0.55f, 1f);
                }

                _currentHealth = Mathf.Min(maxHealth, _currentHealth + regenPerSecond * dt);
                UpdateLowHealthAudioFactor();

                if (_currentHealth >= maxHealth)
                {
                    _isRegenerating = false;
                }
            }
        }

        private void UpdateLowHealthAudioFactor()
        {
            float hpNorm = maxHealth > 0.001f ? Mathf.Clamp01(_currentHealth / maxHealth) : 0f;
            // Smooth ramp: 0 above 45% HP, 1 at or below 10% HP
            float lowHealthFactor = Mathf.Clamp01(Mathf.InverseLerp(0.45f, 0.10f, hpNorm));
            TacOpsServices.Audio?.SetLowHealthFactor(lowHealthFactor);
        }

        private void PublishHudState()
        {
            float heading = Mathf.Repeat(transform.eulerAngles.y, 360f);
            PlayerHudState hud = new PlayerHudState
            {
                Health = _currentHealth,
                MaxHealth = maxHealth,
                IsSprinting = _isSprinting,
                IsTacticalSprinting = _isTacSprinting,
                IsCrouching = _isCrouching,
                IsSliding = _isSliding,
                IsVaulting = _isVaulting,
                VaultNormalizedTime = VaultNormalizedTime,
                IsGrounded = _isGrounded,
                IsAiming = _isAiming,
                LeanAmount = _leanCurrent,
                SpeedNormalized = PlanarSpeedNormalized,
                StaminaNormalized = _tacSprintStamina,
                HeadingDegrees = heading,
                Position = transform.position,
                InteractPrompt = _currentInteractPrompt,
                CanInteract = _currentInteractable != null
            };

            TacOpsEvents.RaisePlayerHudUpdated(hud);
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            _currentGameState = next;
            if (next != GameState.Playing)
            {
                _jumpBufferTimer = _plantGrace = _landBuffer = _groundGrace = _brakeTime = 0f;
                _groundStride.Stop();
                if (next != GameState.Paused) ResetTraversal();
            }
        }

        private void HandleResupplyCompleted()
        {
            // Fallback stim heal if TacOpsResupplyStation fired the event without directly invoking Heal()
            if (_lastDirectHealFrame != Time.frameCount && _isAlive && _currentHealth < maxHealth)
            {
                Heal(resupplyHealAmount);
            }
        }
    }

    // Audio uses its own phase. Camera/weapon bob includes deliberate animation intent
    // even when a wall stops the controller. Only measured travel counts as a footfall.
    internal struct GroundStride
    {
        private float phase, speed, idle, nextContact, travel, approachSpeed;
        private Vector3 heading;
        private bool moving, left, first;

        internal void Stop()
        {
            moving = first = false;
            phase = speed = idle = travel = approachSpeed = 0f;
            heading = Vector3.zero;
        }

        internal void Advance(Component actor, Vector3 delta, float dt, bool local, bool crouched, bool sprinting,
            bool heavy = false, bool braking = false, bool released = false, float bob = 0f)
        {
            if (dt <= .0001f) return;
            delta.y = 0f;
            float distance = delta.magnitude;
            // Reject snaps. Small network updates can be unevenly spaced within a stride.
            if (dt > .24f || distance > 12f * dt + .2f) { Stop(); return; }
            // The local counter-step is explicit. Do not mistake turning the camera
            // or pushing into a wall for a heel plant. Proxies only expose travel.
            if (braking || released)
            {
                if (moving && !crouched) Brace(actor, local, heavy, braking ? StepKind.Pivot : StepKind.Plant);
                Stop();
                return;
            }
            if (distance < dt * .33f)
            {
                idle += dt;
                if (!local && !crouched && idle >= .065f && moving)
                    Brace(actor, false, heavy, StepKind.Plant);
                if (idle > .145f) Stop();
                return;
            }
            idle = 0f;
            // Leave headroom for brief 30 Hz proxy catch-up before smoothing.
            float rate = Mathf.Min(distance / dt, 16f);
            Vector3 course = delta / distance;
            if (!local && !crouched && rate >= 1.6f && Vector3.Dot(heading, course) < -.58f)
                Brace(actor, false, heavy, StepKind.Pivot);
            if (rate >= 1.6f) heading = course;
            if (!moving)
            {
                first = true;
                speed = rate;
                moving = true;
            }
            speed = Mathf.Lerp(speed, rate, 1f - Mathf.Exp(-dt * 14f));
            approachSpeed = Mathf.Max(speed, approachSpeed - dt * 12f);
            travel += distance;
            float length = Mathf.Min(2.37f, .81f + .184f * speed);
            if (crouched) length *= .92f;
            if (first)
            {
                // First weight transfer is a short push, not a full walking stride.
                float push = crouched ? .32f : .36f + .015f * speed;
                if (travel < push) return;
                phase = 1f + (travel - push) / length;
                first = false;
            }
            else phase += distance / (length * (left ? 1.018f : .982f));

            // Soft alignment to the nearest weapon/camera dip. The visual cycle is
            // faster than foot cadence, so keep residual phase and bound the nudge.
            float bias = 0f;
            if (local && phase > .93f)
                bias = .035f * Mathf.Sin(2f * (bob - .625f * Mathf.PI));
            if (phase + bias < 1f || Time.time < nextContact) return;
            phase = Mathf.Min(phase - 1f, .25f);
            float force = crouched ? Mathf.Lerp(.07f, .15f, speed / 3.8f)
                : Mathf.Lerp(.20f, .59f, speed / 5.7f) + Mathf.InverseLerp(4.8f, 8.8f, speed) * .37f;
            if (sprinting && !crouched) force += .08f * Mathf.InverseLerp(3.5f, 6f, speed);
            Play(actor, local, Mathf.Min(1f, force * (heavy ? 1.13f : 1f)), StepKind.Stride);
        }

        private void Brace(Component actor, bool local, bool heavy, StepKind kind)
        {
            // A genuine approach is required. This also rejects aim jitter, tiny
            // strafe taps and delayed snapshots between two consecutive contacts.
            if (travel < .72f || approachSpeed < 2.35f) return;
            float weight = Mathf.InverseLerp(2.35f, 8.8f, approachSpeed);
            float force = kind == StepKind.Pivot ? .41f + .48f * weight : .25f + .39f * weight;
            if (Time.time >= nextContact - .045f)
                Play(actor, local, force * (heavy ? 1.1f : 1f), kind);
            Stop();
        }

        internal void Land(Component actor, bool local, float force)
        {
            Stop();
            if (Time.time < nextContact - .10f) return;
            moving = true;
            // Keep a full stride after the impact instead of replaying a first step.
            Play(actor, local, force, StepKind.Land);
        }

        private void Play(Component actor, bool local, float force, StepKind kind)
        {
            nextContact = Time.time + .18f;
            left = !left;
            var body = actor.transform;
            Vector3 feet = body.position;
            Vector3 sole = feet + body.right * (left ? -.11f : .11f);
            var material = TrySurface(sole, .72f, out var surface) ? surface : Surface(feet);
            BootSteps.Play(sole + Vector3.up * .10f, material, force, local, left, actor.GetHashCode(), kind);
        }

        internal static SurfaceType Surface(Vector3 feet) =>
            TrySurface(feet, 1.35f, out var surface) ? surface : SurfaceType.Concrete;

        private static bool TrySurface(Vector3 feet, float depth, out SurfaceType surface)
        {
            surface = SurfaceType.Concrete;
            if (!Physics.Raycast(feet + Vector3.up * .28f, Vector3.down, out RaycastHit hit,
                    depth, TacOpsLayers.WorldGeometryMask, QueryTriggerInteraction.Ignore))
                return false;

            // Mountain shelf and uncovered asphalt need a per-hit check for snow or water.
            if (TacOps.Core.EncoreGround.TryRead(in hit, out surface)) return true;
            var floor = hit.collider;
            if (ReadName(floor.name, out surface)) return true;
            if (floor.TryGetComponent<Renderer>(out var visual) && visual.sharedMaterial &&
                ReadName(visual.sharedMaterial.name, out surface)) return true;
            var parent = floor.transform.parent;
            if (parent) ReadName(parent.name, out surface);
            return true;
        }

        private static bool ReadName(string name, out SurfaceType surface)
        {
            bool Has(string key) => name.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0;
            surface = SurfaceType.Concrete;
            if (Has("snow")) surface = SurfaceType.Snow;
            else if (Has("wetroad") || Has("wet asphalt")) surface = SurfaceType.WetRoad;
            // Harbor collision proxies do not carry the visual's material. Match
            // the cable reels, steel linkspan and hazard-painted stair landings.
            else if (Has("wood") || Has("plank") || Has("pallet") || Has("spool") || Has("Col_Reel")) surface = SurfaceType.Wood;
            else if (Has("metal") || Has("steel") || Has("catwalk") || Has("container") ||
                     Has("grate") || Has("grating") || Has("stair") || Has("Tread_") || Has("Linkspan") ||
                     Has("TopLandingBridge") || Has("BottomEntryPad") || Has("Col_Cab") || Has("Col_Flatbed") ||
                     name.StartsWith("iron", System.StringComparison.OrdinalIgnoreCase) || Has("gantry") || Has("deck"))
                surface = SurfaceType.Metal;
            else if (Has("dirt") || Has("sand") || Has("gravel") || Has("earth") || Has("mud")) surface = SurfaceType.Dirt;
            else if (Has("crate")) surface = SurfaceType.Wood;
            else if (!Has("concrete") && !Has("asphalt")) return false;
            return true;
        }
    }
}
