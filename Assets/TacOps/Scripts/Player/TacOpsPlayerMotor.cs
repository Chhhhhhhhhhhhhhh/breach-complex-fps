using UnityEngine;
using TacOps.Contracts;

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
    public sealed class TacOpsPlayerMotor : MonoBehaviour, IDamageable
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
        [SerializeField] private float slideDuration = 0.65f;
        [SerializeField] private float slideInitialSpeed = 10.2f;
        [SerializeField] private float slideEndSpeed = 2.6f;
        [SerializeField] private float slideMinTriggerSpeed = 5.0f;
        [SerializeField] private float slideCooldown = 0.35f;
        [SerializeField] private float slideRollDegrees = -6.0f;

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
        private bool _isSprinting;
        private bool _isTacSprinting;
        private bool _isSliding;
        private bool _pendingAutoStandAfterSlide;
        private float _slideTimer;
        private float _slideCooldownTimer;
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

        // Lean & Headbob
        private float _leanCurrent;
        private float _bobPhase;
        private int _lastFootstepHalfCycle;
        private float _footstepMinIntervalTimer;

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
        public bool IsAiming => _isAiming;
        public float LeanNormalized => _leanCurrent;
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

            _currentHealth = maxHealth;
            _isAlive = true;
            _tacSprintStamina = 1f;

            ConfigureCapsuleImmediate(standCapsuleHeight);
            gameObject.layer = TacOpsLayers.Player;
            gameObject.tag = TacOpsLayers.TagPlayer;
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
                    ExitSlideToStand();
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
            UpdateHealthRegen(dt);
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
        /// Syncs ADS blend and active weapon ADS move speed multiplier from TacOpsWeaponController.
        /// </summary>
        public void SetCombatStance(bool isAiming, float adsBlend, float weaponAdsMoveSpeedMultiplier)
        {
            _isAiming = isAiming;
            _adsBlend = Mathf.Clamp01(adsBlend);
            _adsMoveSpeedMultiplier = Mathf.Clamp(weaponAdsMoveSpeedMultiplier, 0.3f, 1f);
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

            _planarVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _isGrounded = true;
            _wasGrounded = true;
            _timeSinceGrounded = 0f;
            _jumpBufferTimer = 0f;
            _peakFallSpeed = 0f;

            _isCrouching = false;
            _isSprinting = false;
            _isTacSprinting = false;
            _isSliding = false;
            _pendingAutoStandAfterSlide = false;
            _slideTimer = 0f;
            _slideCooldownTimer = 0f;
            _tacSprintStamina = 1f;
            _tacSprintRegenDelayTimer = 0f;
            _tacSprintExhausted = false;
            _sprintSuppressTimer = 0f;
            _leanCurrent = 0f;
            _bobPhase = 0f;
            _lastFootstepHalfCycle = 0;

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

        public HitResult ApplyDamage(in DamageInfo info)
        {
            if (!_isAlive || _currentGameState != GameState.Playing || info.Amount <= 0f)
            {
                return new HitResult { Accepted = false };
            }

            bool blockedByInvuln = false;
            bool absorbedByHelmet = false;
            bool absorbedByBodyArmor = false;
            float armorDamageAbsorbed = 0f;
            float hpIncoming = info.Amount;

            if (playerHealth != null)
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

            if (absorbedByHelmet)
            {
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.HitmarkerHeadshot, transform.position, 0.92f, Random.Range(1.12f, 1.24f));
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.PlayerHurt, transform.position, 0.42f, Random.Range(0.95f, 1.05f));
            }
            else if (absorbedByBodyArmor)
            {
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.PropImpact, transform.position, 0.72f, Random.Range(1.22f, 1.38f));
                TacOpsServices.Audio?.PlayOneShot(SoundEventId.PlayerHurt, transform.position, 0.48f, Random.Range(0.95f, 1.05f));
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
                _isSprinting = false;
                _isTacSprinting = false;
                _isSliding = false;
                _pendingAutoStandAfterSlide = false;
                TacOpsServices.Audio?.SetLowHealthFactor(0f);
                TacOpsEvents.RaisePlayerDied();
                TacOpsServices.GameLoop?.NotifyPlayerDied();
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
            if (_slideCooldownTimer > 0f) _slideCooldownTimer = Mathf.Max(0f, _slideCooldownTimer - dt);
            if (_sprintSuppressTimer > 0f) _sprintSuppressTimer = Mathf.Max(0f, _sprintSuppressTimer - dt);
            if (_jumpBufferTimer > 0f) _jumpBufferTimer = Mathf.Max(0f, _jumpBufferTimer - dt);
            if (_footstepMinIntervalTimer > 0f) _footstepMinIntervalTimer = Mathf.Max(0f, _footstepMinIntervalTimer - dt);

            if (playerInput != null && playerInput.JumpPressedThisFrame)
            {
                _jumpBufferTimer = jumpBufferSeconds;
            }
        }

        private void UpdateStanceAndMovement(float dt)
        {
            Vector2 moveInput = playerInput != null ? playerInput.Move : Vector2.zero;
            bool sprintHeld = playerInput != null && playerInput.SprintHeld;
            bool sprintPressed = playerInput != null && playerInput.SprintPressedThisFrame;
            bool crouchPressed = playerInput != null && playerInput.CrouchPressedThisFrame;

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

            // Automatically stand back up the instant overhead headroom clears after an obstructed slide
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
                }
            }

            // --- Crouch / Tactical Slide Toggle ---
            if (crouchPressed && _isGrounded)
            {
                if (_isSliding)
                {
                    // Pressing Ctrl/Crouch mid-slide (past brief trigger guard) cancels cleanly back to standing
                    if (_slideTimer >= 0.12f)
                    {
                        ExitSlideToStand();
                    }
                }
                else if ((_isSprinting || _isTacSprinting) && _planarVelocity.magnitude >= slideMinTriggerSpeed && _slideCooldownTimer <= 0f)
                {
                    // Consumes the Ctrl/Crouch press exclusively to launch Slide (never latches _isCrouching)
                    StartTacticalSlide();
                }
                else if (_isCrouching)
                {
                    if (HasStandingCeilingClearance())
                    {
                        _isCrouching = false;
                        _pendingAutoStandAfterSlide = false;
                    }
                }
                else
                {
                    _isCrouching = true;
                    _pendingAutoStandAfterSlide = false;
                    _isSprinting = false;
                    _isTacSprinting = false;
                }
            }

            // Tapping Sprint mid-slide cancels cleanly into standing (and resumes sprint immediately if headroom permits)
            if (_isSliding && sprintPressed && movingForward && _slideTimer >= 0.12f)
            {
                ExitSlideToStand();
            }

            // Pressing Sprint while crouched stands up if headroom permits
            if (sprintHeld && movingForward && _isCrouching && !_isSliding && _isGrounded && HasStandingCeilingClearance())
            {
                _isCrouching = false;
                _pendingAutoStandAfterSlide = false;
            }

            // --- Sprint & Tactical Sprint State ---
            if (_isSliding)
            {
                _isSprinting = false;
                _isTacSprinting = false;
            }
            else
            {
                bool canSprint = sprintHeld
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

            // --- Coyote Time & Jump (including Jump-Cancel from Tactical Slide!) ---
            bool canJumpFromGround = _isGrounded || _timeSinceGrounded <= coyoteTimeSeconds;
            if (_jumpBufferTimer > 0f && canJumpFromGround)
            {
                if (_isSliding)
                {
                    // Jump-cancelable Tactical Slide stands up cleanly (ceiling-safe) & preserves forward momentum burst
                    ExitSlideToStand();
                }
                else if (_isCrouching && HasStandingCeilingClearance())
                {
                    _isCrouching = false;
                    _pendingAutoStandAfterSlide = false;
                }

                if (!_isCrouching || HasStandingCeilingClearance())
                {
                    _verticalVelocity = Mathf.Sqrt(2f * Mathf.Abs(gravity) * jumpHeight);
                    _isGrounded = false;
                    _timeSinceGrounded = coyoteTimeSeconds + 0.1f;
                    _jumpBufferTimer = 0f;

                    TacOpsServices.Audio?.PlayOneShot(
                        SoundEventId.Jump,
                        transform.position,
                        0.75f,
                        Random.Range(0.96f, 1.05f));
                }
            }

            // --- Planar Velocity Computation ---
            if (_isSliding)
            {
                _slideTimer += dt;
                float t = Mathf.Clamp01(_slideTimer / Mathf.Max(0.1f, slideDuration));
                // EaseOutCubic decay: rapid responsive burst that smoothly decelerates before auto-standing
                float easeOutCubic = 1f - Mathf.Pow(1f - t, 3f);
                float currentSlideSpeed = Mathf.Lerp(slideInitialSpeed, slideEndSpeed, easeOutCubic);

                // Subtle lateral steer during slide without breaking slide direction
                Vector3 steer = transform.right * (moveInput.x * 1.4f);
                _planarVelocity = (_slideDirection * currentSlideSpeed) + steer * (1f - t);

                if (t >= 1f || !_isGrounded)
                {
                    ExitSlideToStand();
                }
            }
            else
            {
                float targetMaxSpeed = ComputeTargetMoveSpeed();
                Vector3 targetPlanar = wishDir * targetMaxSpeed;
                float accelRate;
                if (_isGrounded)
                {
                    accelRate = wishDir.sqrMagnitude > 0.001f ? groundAcceleration : groundDeceleration;
                }
                else
                {
                    accelRate = wishDir.sqrMagnitude > 0.001f ? airAcceleration : 1.5f;
                }

                float blend = 1f - Mathf.Exp(-accelRate * dt);
                _planarVelocity = Vector3.Lerp(_planarVelocity, targetPlanar, blend);
                if (wishDir.sqrMagnitude < 0.0001f && _planarVelocity.sqrMagnitude < 0.002f)
                {
                    _planarVelocity = Vector3.zero;
                }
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

            if (_isSliding)
            {
                Vector3 actualPlanarDelta = transform.position - prevPosition;
                actualPlanarDelta.y = 0f;
                float actualPlanarSpeed = actualPlanarDelta.magnitude / dt;
                if (!_isGrounded || (_slideTimer >= 0.14f && actualPlanarSpeed < slideEndSpeed * 0.55f))
                {
                    ExitSlideToStand();
                }
            }

            if (_isGrounded)
            {
                if (!_wasGrounded && _peakFallSpeed > 2.2f)
                {
                    cameraRig?.TriggerLandingDip(_peakFallSpeed);
                    float landVol = Mathf.Clamp01(0.45f + (_peakFallSpeed / 14f) * 0.55f);
                    TacOpsServices.Audio?.PlayOneShot(
                        SoundEventId.Land,
                        transform.position,
                        landVol,
                        Random.Range(0.92f, 1.06f));
                }

                _timeSinceGrounded = 0f;
                _peakFallSpeed = 0f;
            }
            else
            {
                _timeSinceGrounded += dt;
            }

            // --- Stride-Synced Footsteps & Headbob Phase ---
            UpdateFootstepsAndBobPhase(dt);
        }

        private void StartTacticalSlide()
        {
            _isSliding = true;
            _isCrouching = false;
            _pendingAutoStandAfterSlide = false;
            _isSprinting = false;
            _isTacSprinting = false;
            _slideTimer = 0f;

            Vector3 dir = _planarVelocity;
            dir.y = 0f;
            _slideDirection = dir.sqrMagnitude > 0.01f ? dir.normalized : transform.forward;
            _planarVelocity = _slideDirection * slideInitialSpeed;

            TacOpsServices.Audio?.PlayOneShot(
                SoundEventId.Slide,
                transform.position,
                0.9f,
                Random.Range(0.95f, 1.05f));
        }

        private void ExitSlideToStand()
        {
            _isSliding = false;
            _slideCooldownTimer = slideCooldown;

            if (HasStandingCeilingClearance())
            {
                _isCrouching = false;
                _pendingAutoStandAfterSlide = false;
            }
            else
            {
                // Low obstacle overhead: stay crouched ONLY while obstructed, then auto-stand once headroom clears
                _isCrouching = true;
                _pendingAutoStandAfterSlide = true;
            }
        }

        private float ComputeTargetMoveSpeed()
        {
            if (_isCrouching)
            {
                return _isAiming ? Mathf.Min(crouchSpeed, adsSpeed * 0.85f) : crouchSpeed;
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

            return walkSpeed;
        }

        private void UpdateCapsuleHeight(float dt)
        {
            float targetHeight = _isSliding
                ? slideCapsuleHeight
                : (_isCrouching ? crouchCapsuleHeight : standCapsuleHeight);

            float lerp = 1f - Mathf.Exp(-capsuleTransitionSpeed * dt);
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

        private void UpdateFootstepsAndBobPhase(float dt)
        {
            float planarSpeed = _planarVelocity.magnitude;
            if (!_isGrounded || _isSliding || planarSpeed < 0.35f)
            {
                return;
            }

            float prevPhase = _bobPhase;
            _bobPhase += planarSpeed * strideCyclesPerMeter * Mathf.PI * 2f * dt;

            int prevHalfCycle = Mathf.FloorToInt(prevPhase / Mathf.PI);
            int currHalfCycle = Mathf.FloorToInt(_bobPhase / Mathf.PI);

            if (currHalfCycle != prevHalfCycle && currHalfCycle != _lastFootstepHalfCycle && _footstepMinIntervalTimer <= 0f)
            {
                _lastFootstepHalfCycle = currHalfCycle;
                _footstepMinIntervalTimer = 0.16f;
                PlaySurfaceFootstep(planarSpeed);
            }
        }

        private void PlaySurfaceFootstep(float planarSpeed)
        {
            SoundEventId clipId = ResolveFootstepSurfaceEvent();
            float speedNorm = Mathf.Clamp01(planarSpeed / sprintSpeed);
            float volume = _isCrouching
                ? 0.28f
                : Mathf.Lerp(0.45f, 0.92f, speedNorm);
            if (_isTacSprinting)
            {
                volume = 1.0f;
            }

            TacOpsServices.Audio?.PlayOneShot(
                clipId,
                transform.position,
                volume,
                Random.Range(0.93f, 1.07f));
        }

        private SoundEventId ResolveFootstepSurfaceEvent()
        {
            Vector3 origin = transform.position + Vector3.up * 0.25f;
            if (Physics.Raycast(
                origin,
                Vector3.down,
                out RaycastHit hit,
                1.35f,
                TacOpsLayers.WorldGeometryMask,
                QueryTriggerInteraction.Ignore))
            {
                string surfaceName = hit.collider.name;
                Renderer rend = hit.collider.GetComponent<Renderer>();
                string matName = rend != null && rend.sharedMaterial != null ? rend.sharedMaterial.name : string.Empty;

                if (ContainsAnyIgnoreCase(surfaceName, matName, "metal", "steel", "catwalk", "container", "grate", "stair", "iron"))
                {
                    return SoundEventId.FootstepMetal;
                }

                if (ContainsAnyIgnoreCase(surfaceName, matName, "dirt", "sand", "gravel", "earth", "mud", "sandbag"))
                {
                    return SoundEventId.FootstepDirt;
                }
            }

            return SoundEventId.FootstepConcrete;
        }

        private void UpdateLeanAndCameraFeedback(float dt)
        {
            if (cameraRig == null)
            {
                return;
            }

            float targetEye = _isSliding
                ? slideEyeHeight
                : (_isCrouching ? crouchEyeHeight : standEyeHeight);

            // Q/E Tactical Lean (auto-neutralized during sprint/tac-sprint/slide)
            float rawLeanInput = 0f;
            if (playerInput != null && !_isSprinting && !_isTacSprinting && !_isSliding)
            {
                if (playerInput.LeanLeftHeld) rawLeanInput -= 1f;
                if (playerInput.LeanRightHeld) rawLeanInput += 1f;
            }

            float safeLeanTarget = rawLeanInput;
            if (Mathf.Abs(rawLeanInput) > 0.01f)
            {
                Vector3 eyeCenter = transform.position + Vector3.up * targetEye;
                Vector3 leanDir = transform.right * Mathf.Sign(rawLeanInput);
                float castDist = maxLeanOffset + 0.10f;

                if (Physics.SphereCast(
                    eyeCenter,
                    leanSphereCastRadius,
                    leanDir,
                    out RaycastHit wallHit,
                    castDist,
                    TacOpsLayers.WorldGeometryMask,
                    QueryTriggerInteraction.Ignore))
                {
                    float allowedOffset = Mathf.Max(0f, wallHit.distance - 0.08f);
                    safeLeanTarget = Mathf.Sign(rawLeanInput) * Mathf.Clamp01(allowedOffset / maxLeanOffset);
                }
            }

            float leanLerp = 1f - Mathf.Exp(-leanSmoothSpeed * dt);
            _leanCurrent = Mathf.Lerp(_leanCurrent, safeLeanTarget, leanLerp);

            // Camera roll composition: lean roll + strafe roll + slide roll
            float lateralLocalSpeed = Vector3.Dot(_planarVelocity, transform.right);
            float strafeNorm = Mathf.Clamp(lateralLocalSpeed / Mathf.Max(1f, walkSpeed), -1f, 1f);
            float strafeRoll = -strafeNorm * maxStrafeRollDegrees * (1f - _adsBlend * 0.65f);
            float leanRoll = -_leanCurrent * maxLeanRollDegrees;
            float slideRoll = _isSliding ? slideRollDegrees : 0f;
            float totalRoll = leanRoll + strafeRoll + slideRoll;

            // Movement headbob attenuated 85% while ADS
            Vector3 bobOffset = Vector3.zero;
            if (_isGrounded && !_isSliding && _planarVelocity.magnitude > 0.35f)
            {
                float speedWeight = Mathf.Clamp01(_planarVelocity.magnitude / sprintSpeed);
                float adsScale = Mathf.Lerp(1f, headbobAdsAttenuation, _adsBlend);
                float sprintBoost = _isTacSprinting ? 1.35f : (_isSprinting ? 1.15f : 1f);
                float amp = speedWeight * adsScale * sprintBoost;

                bobOffset.x = Mathf.Cos(_bobPhase) * headbobAmplitudeX * amp;
                bobOffset.y = Mathf.Sin(_bobPhase * 2f) * headbobAmplitudeY * amp;
            }

            cameraRig.SetMotorCameraState(
                targetEye,
                _leanCurrent * maxLeanOffset,
                totalRoll,
                bobOffset,
                _isSprinting,
                _isTacSprinting,
                _isSliding);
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

            if (Physics.Raycast(
                eye.position,
                eye.forward,
                out RaycastHit hit,
                Mathf.Max(interactRange, 3.0f),
                TacOpsLayers.InteractQueryMask,
                QueryTriggerInteraction.Collide))
            {
                IInteractable candidate = hit.collider.GetComponent<IInteractable>()
                    ?? hit.collider.GetComponentInParent<IInteractable>();

                if (candidate != null && candidate.CanInteract(gameObject))
                {
                    _currentInteractable = candidate;
                    _currentInteractPrompt = candidate.InteractionPrompt ?? string.Empty;

                    if (playerInput != null && playerInput.InteractPressedThisFrame)
                    {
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
        }

        private void HandleResupplyCompleted()
        {
            // Fallback stim heal if TacOpsResupplyStation fired the event without directly invoking Heal()
            if (_lastDirectHealFrame != Time.frameCount && _isAlive && _currentHealth < maxHealth)
            {
                Heal(resupplyHealAmount);
            }
        }

        private static bool ContainsAnyIgnoreCase(string a, string b, params string[] keywords)
        {
            for (int i = 0; i < keywords.Length; i++)
            {
                string kw = keywords[i];
                if (!string.IsNullOrEmpty(a) && a.IndexOf(kw, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                if (!string.IsNullOrEmpty(b) && b.IndexOf(kw, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
