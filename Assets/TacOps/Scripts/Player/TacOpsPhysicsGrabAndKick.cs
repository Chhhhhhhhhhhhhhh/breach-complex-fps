using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TacOps.AI;
using TacOps.Combat;
using TacOps.Contracts;
using TacOps.Destruction;
using TacOps.UI;
using TacOps.Weapons;

namespace TacOps.Player
{
    /// <summary>
    /// Phase 9B Tactical Physics Sandbox interaction controller attached to TacOps_Player:
    /// - Grab &amp; Throw ([E] grab/drop; [LMB] launch throw at 18 m/s; [RMB] gentle drop):
    ///   Dual collision immunity (Layer 16 HeldProp + explicit Physics.IgnoreCollision(playerCC) with 0.18s
    ///   post-throw grace), smooth FixedUpdate proportional PD rb.linearVelocity hold (ZERO self-catapulting!),
    ///   SphereCast camera-to-hold-point wall pullback, snag auto-drop &gt; 1.8m, and MarkThrown() on release so
    ///   shooting a thrown propane tank / explosive barrel mid-air triggers instant mega shockwave detonation!
    /// - Kinetic Breach Kick ([F] or Middle Mouse Button, 0.48s cooldown):
    ///   Defers cleanly to Resupply Station when aiming directly at IInteractable; otherwise executes snappy
    ///   camera kick tilt + 2.2m forward sphere sweep tearing doors off hinges, booting enemies backward / over
    ///   2F balconies, shattering glass, breaching soft wall cells, and punting propane tanks/barrels/crates at 16 m/s!
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsPhysicsGrabAndKick : MonoBehaviour
    {
        private struct SavedColliderState
        {
            public Collider Collider;
            public int OriginalLayer;
        }

        [Header("Scene Wiring (Auto-Discovered if Null)")]
        [SerializeField] private TacOpsPlayerInput playerInput;
        [SerializeField] private TacOpsPlayerMotor playerMotor;
        [SerializeField] private TacOpsCameraRig cameraRig;
        [SerializeField] private CharacterController playerController;
        [SerializeField] private Transform aimOrigin;

        [Header("Physics Grab & Throw ([E] / [LMB])")]
        [SerializeField] private float grabRange = 2.85f;
        [SerializeField] private float holdDistance = 1.48f;
        [SerializeField] private float holdVerticalOffset = -0.15f;
        [SerializeField] private float holdProbeRadius = 0.24f;
        [SerializeField] private float holdFollowGain = 14.0f;
        [SerializeField] private float holdMaxSpeed = 14.0f;
        [SerializeField] private float holdSnagAutoDropDistance = 1.80f;
        [SerializeField] private float throwSpeed = 18.5f;
        [SerializeField] private float throwUpwardBoost = 2.4f;
        [SerializeField] private float gentleDropSpeed = 2.2f;
        [SerializeField] private float postReleaseCollisionGraceSeconds = 0.18f;

        [Header("Kinetic Breach Kick ([F] / MMB)")]
        [SerializeField] private float kickCooldown = 0.48f;
        [SerializeField] private float kickRange = 2.25f;
        [SerializeField] private float kickSphereRadius = 0.46f;
        [SerializeField] private float kickImpulse = 28f;
        [SerializeField] private float kickEnemyDamage = 75f;
        [SerializeField] private float kickEnemyPushSpeed = 15.5f;
        [SerializeField] private float kickEnemyUpwardSpeed = 4.5f;
        [SerializeField] private float kickEnemyStaggerSeconds = 0.85f;
        [SerializeField] private float kickPropLaunchSpeed = 16.0f;

        private readonly List<SavedColliderState> _heldColliders = new List<SavedColliderState>(8);
        private readonly RaycastHit[] _kickCastBuffer = new RaycastHit[24];
        private readonly Collider[] _kickOverlapBuffer = new Collider[24];
        private readonly Collider[] _slideGlassBuffer = new Collider[8];
        private readonly HashSet<EntityId> _kickedTargetsScratch = new HashSet<EntityId>();

        private ITacOpsGrabbable _heldProp;
        private Component _heldPropComponent;
        private Rigidbody _heldBody;
        private bool _heldOriginalGravity;
        private float _heldOriginalLinearDamping;
        private float _heldOriginalAngularDamping;

        private float _kickCooldownTimer;
        private int _suppressWeaponFireUntilFrame = -10;
        private GameState _currentGameState = GameState.Playing;

        public bool IsHoldingProp => _heldProp != null && _heldBody != null;
        public bool SuppressWeaponFireThisFrame => IsHoldingProp || Time.frameCount <= _suppressWeaponFireUntilFrame;

        public void ConfigureReferences(
            TacOpsPlayerInput input,
            TacOpsPlayerMotor motor,
            TacOpsCameraRig rig,
            CharacterController cc,
            Transform aimTransform)
        {
            playerInput = input;
            playerMotor = motor;
            cameraRig = rig;
            playerController = cc;
            aimOrigin = aimTransform;
        }

        private void Awake()
        {
            if (playerInput == null) playerInput = GetComponent<TacOpsPlayerInput>();
            if (playerMotor == null) playerMotor = GetComponent<TacOpsPlayerMotor>();
            if (cameraRig == null) cameraRig = GetComponent<TacOpsCameraRig>();
            if (playerController == null) playerController = GetComponent<CharacterController>();
            if (aimOrigin == null && cameraRig != null && cameraRig.MainCamera != null)
            {
                aimOrigin = cameraRig.MainCamera.transform;
            }
        }

        private void OnEnable()
        {
            TacOpsEvents.OnGameStateChanged += HandleGameStateChanged;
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
            if (IsHoldingProp)
            {
                ReleaseHeldProp(throwProp: false);
            }
            playerInput?.SetGrabPromptSuppressesLeanRight(false);
            TacOpsHudController.Instance?.ClearPhysicsPrompt();
        }

        private void Update()
        {
            if (TacOpsServices.GameLoop != null)
            {
                _currentGameState = TacOpsServices.GameLoop.CurrentState;
            }

            if (aimOrigin == null && cameraRig != null && cameraRig.MainCamera != null)
            {
                aimOrigin = cameraRig.MainCamera.transform;
            }

            float dt = Time.deltaTime;
            if (_kickCooldownTimer > 0f)
            {
                _kickCooldownTimer = Mathf.Max(0f, _kickCooldownTimer - dt);
            }

            if (_currentGameState != GameState.Playing || (playerMotor != null && !playerMotor.IsAlive))
            {
                if (IsHoldingProp)
                {
                    ReleaseHeldProp(throwProp: false);
                }
                playerInput?.SetGrabPromptSuppressesLeanRight(false);
                TacOpsHudController.Instance?.ClearPhysicsPrompt();
                return;
            }

            ValidateHeldPropAlive();
            HandleSlideThroughGlass();
            UpdateContextPromptAndInputs();
        }

        private void FixedUpdate()
        {
            if (!IsHoldingProp || _currentGameState != GameState.Playing)
            {
                return;
            }

            if (_heldBody == null || _heldBody.isKinematic || !_heldBody.gameObject.activeInHierarchy)
            {
                ReleaseHeldProp(throwProp: false);
                return;
            }

            Vector3 targetPos = ComputeSafeHoldPoint();
            Vector3 toTarget = targetPos - _heldBody.position;
            float snagDist = toTarget.magnitude;

            // Snag protection: auto-release if prop gets wedged behind a pillar/frame > 1.8m away
            if (snagDist > holdSnagAutoDropDistance)
            {
                ReleaseHeldProp(throwProp: false);
                return;
            }

            // Proportional PD linear velocity hold (NO SpringJoint/FixedJoint -> zero CharacterController catapulting!)
            _heldBody.WakeUp();
            _heldBody.linearVelocity = Vector3.ClampMagnitude(toTarget * holdFollowGain, holdMaxSpeed);

            // Damp spin and keep cylinders/crates gently upright facing camera yaw
            Transform eye = GetEyeTransform();
            Vector3 flatFwd = eye.forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = transform.forward;
            Quaternion desiredRot = Quaternion.LookRotation(flatFwd.normalized, Vector3.up);
            Quaternion rotDelta = desiredRot * Quaternion.Inverse(_heldBody.rotation);
            rotDelta.ToAngleAxis(out float angleDeg, out Vector3 axis);
            if (angleDeg > 180f) angleDeg -= 360f;

            if (Mathf.Abs(angleDeg) > 1.5f && axis.sqrMagnitude > 0.001f && !float.IsNaN(axis.x))
            {
                Vector3 desiredAngVel = axis.normalized * (angleDeg * Mathf.Deg2Rad * 8.5f);
                _heldBody.angularVelocity = Vector3.Lerp(_heldBody.angularVelocity, Vector3.ClampMagnitude(desiredAngVel, 8f), 0.35f);
            }
            else
            {
                _heldBody.angularVelocity *= 0.65f;
            }
        }

        private void UpdateContextPromptAndInputs()
        {
            if (playerInput == null)
            {
                return;
            }

            Transform eye = GetEyeTransform();

            // 1. If currently holding a prop: LMB throws at 18.5 m/s, E or RMB drops gently
            if (IsHoldingProp)
            {
                playerInput.SetGrabPromptSuppressesLeanRight(true);
                string label = !string.IsNullOrEmpty(_heldProp.GrabPromptLabel)
                    ? _heldProp.GrabPromptLabel
                    : TacOpsLoc.Get(LocKey.PropNameGeneric);
                TacOpsHudController.Instance?.SetPhysicsPrompt(true, TacOpsLoc.Format(LocKey.PromptHoldingFormat, label));

                if (playerInput.FirePressedThisFrame)
                {
                    _suppressWeaponFireUntilFrame = Time.frameCount + 2;
                    ReleaseHeldProp(throwProp: true);
                    return;
                }

                if (playerInput.GrabPressedThisFrame || playerInput.AimPressedThisFrame)
                {
                    playerInput.SuppressLeanRightForGrab(0.24f);
                    ReleaseHeldProp(throwProp: false);
                    return;
                }

                if (playerInput.KickPressedThisFrame && _kickCooldownTimer <= 0f)
                {
                    // Kicking while holding a prop punts it straight forward!
                    ReleaseHeldProp(throwProp: true);
                    ExecuteBreachKick();
                }

                return;
            }

            // 2. Check [F] priority chain:
            //    (a) Armory Resupply Station (IInteractable) -> defer cleanly to TacOpsPlayerMotor
            //    (b) Ground Weapon Pickup (<= 2.8m) -> defer cleanly to TacOpsWeaponController
            //    (c) Kickable door / glass / grabbable prop
            bool aimingAtInteractable = IsAimingAtReadyInteractable(eye);
            TacOpsWeaponController weaponController = TacOpsWeaponController.Instance;
            bool aimingAtWeaponPickup = false;
            if (!aimingAtInteractable && weaponController != null)
            {
                weaponController.RefreshHoveredPickupQuery();
                aimingAtWeaponPickup = weaponController.HasHoveredPickup;
            }

            // 3. Query contextual Grabbable or Kickable target under crosshair.
            // While actively ADSing or leaning/jiggle-peeking, never let a nearby prop hijack [E] LeanRight!
            bool allowPropGrab = !LanRoom.Playing && (playerMotor == null || (!playerMotor.IsAiming && Mathf.Abs(playerMotor.LeanNormalized) <= 0.12f))
                && !playerInput.LeanLeftHeld;

            ITacOpsGrabbable hoveredGrabbable = null;
            bool hoveredDoor = false;
            bool hoveredGlass = false;

            if (!aimingAtInteractable &&
                !aimingAtWeaponPickup &&
                Physics.Raycast(eye.position, eye.forward, out RaycastHit lookHit, grabRange, TacOpsLayers.GrabQueryMask, QueryTriggerInteraction.Ignore))
            {
                ITacOpsGrabbable candidate = allowPropGrab
                    ? (lookHit.collider.GetComponent<ITacOpsGrabbable>() ?? lookHit.collider.GetComponentInParent<ITacOpsGrabbable>())
                    : null;

                if (candidate != null && candidate.CanGrab && candidate.Body != null)
                {
                    hoveredGrabbable = candidate;
                }
                else if (lookHit.distance <= kickRange)
                {
                    TacOpsDestructibleDoor door = lookHit.collider.GetComponent<TacOpsDestructibleDoor>()
                        ?? lookHit.collider.GetComponentInParent<TacOpsDestructibleDoor>();
                    if (door != null && door.IsAlive)
                    {
                        hoveredDoor = true;
                    }
                    else
                    {
                        TacOpsBreakableGlass glass = lookHit.collider.GetComponent<TacOpsBreakableGlass>()
                            ?? lookHit.collider.GetComponentInParent<TacOpsBreakableGlass>();
                        if (glass != null && glass.IsAlive)
                        {
                            hoveredGlass = true;
                        }
                    }
                }
            }

            // Suppress LeanRight ONLY when deliberately targeting a grabbable prop in neutral stance so tapping [E]
            // grabs with zero camera twitch while preserving 100% instant Q/E leaning everywhere else.
            playerInput.SetGrabPromptSuppressesLeanRight(hoveredGrabbable != null);

            if (aimingAtInteractable || aimingAtWeaponPickup)
            {
                TacOpsHudController.Instance?.ClearPhysicsPrompt();
            }
            else if (hoveredGrabbable != null)
            {
                string label = !string.IsNullOrEmpty(hoveredGrabbable.GrabPromptLabel)
                    ? hoveredGrabbable.GrabPromptLabel
                    : TacOpsLoc.Get(LocKey.PropNameGeneric);
                TacOpsHudController.Instance?.SetPhysicsPrompt(true, TacOpsLoc.Format(LocKey.PromptKickPropFormat, label));
            }
            else if (hoveredDoor)
            {
                TacOpsHudController.Instance?.SetPhysicsPrompt(true, TacOpsLoc.Get(LocKey.PromptKickDoor));
            }
            else if (hoveredGlass)
            {
                TacOpsHudController.Instance?.SetPhysicsPrompt(true, TacOpsLoc.Get(LocKey.PromptKickGlass));
            }
            else
            {
                TacOpsHudController.Instance?.ClearPhysicsPrompt();
            }

            // 4. [E] Grab hovered physics prop
            if (playerInput.GrabPressedThisFrame && hoveredGrabbable != null)
            {
                playerInput.SuppressLeanRightForGrab(0.24f);
                BeginGrab(hoveredGrabbable);
                return;
            }

            // 5. [F] (or MMB) Kinetic Breach Kick (deferred when aiming at ready Resupply Station or Weapon Pickup)
            bool deferKickToPickup = weaponController != null
                && weaponController.ShouldSuppressKickForPickup(playerInput.InteractPressedThisFrame);
            if (playerInput.KickPressedThisFrame && !aimingAtInteractable && !deferKickToPickup && _kickCooldownTimer <= 0f)
            {
                ExecuteBreachKick();
            }
        }

        private void BeginGrab(ITacOpsGrabbable target)
        {
            if (target == null || !target.CanGrab)
            {
                return;
            }

            Rigidbody rb = target.Body;
            if (rb == null)
            {
                return;
            }

            _heldProp = target;
            _heldPropComponent = target as Component;
            _heldBody = rb;

            _heldOriginalGravity = rb.useGravity;
            _heldOriginalLinearDamping = rb.linearDamping;
            _heldOriginalAngularDamping = rb.angularDamping;

            rb.isKinematic = false;
            rb.useGravity = false;
            rb.linearDamping = 4.0f;
            rb.angularDamping = 5.0f;
            rb.WakeUp();

            // Dual collision immunity: swap all prop colliders to Layer 16 (HeldProp) + explicit IgnoreCollision(playerCC)
            _heldColliders.Clear();
            Collider[] propCols = rb.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < propCols.Length; i++)
            {
                Collider col = propCols[i];
                if (col == null) continue;

                _heldColliders.Add(new SavedColliderState
                {
                    Collider = col,
                    OriginalLayer = col.gameObject.layer
                });

                col.gameObject.layer = TacOpsLayers.HeldProp;
                if (playerController != null)
                {
                    Physics.IgnoreCollision(playerController, col, true);
                }
            }

            target.OnGrabbed(gameObject);
            TacOpsBreachAudio.Play(TacOpsBreachAudio.PropGrab, rb.position, 0.90f);
        }

        private void ReleaseHeldProp(bool throwProp)
        {
            if (_heldProp == null && _heldBody == null)
            {
                return;
            }

            ITacOpsGrabbable releasingProp = _heldProp;
            Rigidbody releasingBody = _heldBody;
            List<Collider> graceColliders = new List<Collider>(_heldColliders.Count);

            for (int i = 0; i < _heldColliders.Count; i++)
            {
                SavedColliderState saved = _heldColliders[i];
                if (saved.Collider != null)
                {
                    saved.Collider.gameObject.layer = saved.OriginalLayer;
                    if (playerController != null)
                    {
                        graceColliders.Add(saved.Collider);
                    }
                }
            }
            _heldColliders.Clear();

            Vector3 releaseVelocity = Vector3.zero;
            if (releasingBody != null)
            {
                releasingBody.useGravity = _heldOriginalGravity;
                releasingBody.linearDamping = _heldOriginalLinearDamping;
                releasingBody.angularDamping = _heldOriginalAngularDamping;

                if (!releasingBody.isKinematic)
                {
                    Transform eye = GetEyeTransform();
                    Vector3 playerVel = playerMotor != null ? playerMotor.Velocity : Vector3.zero;

                    if (throwProp)
                    {
                        releaseVelocity = eye.forward * throwSpeed
                            + Vector3.up * throwUpwardBoost
                            + playerVel * 0.30f;
                        releasingBody.WakeUp();
                        releasingBody.linearVelocity = releaseVelocity;
                        releasingBody.angularVelocity = eye.right * 6.5f + eye.up * 2.5f;
                    }
                    else
                    {
                        releaseVelocity = eye.forward * gentleDropSpeed + playerVel * 0.35f;
                        releasingBody.WakeUp();
                        releasingBody.linearVelocity = releaseVelocity;
                    }
                }
            }

            _heldProp = null;
            _heldPropComponent = null;
            _heldBody = null;

            if (releasingProp != null)
            {
                releasingProp.OnReleased(releaseVelocity, throwProp);
            }

            // Explicit MarkThrown() safety hook for mid-air propane / barrel instant detonation!
            if (throwProp && releasingProp != null)
            {
                if (releasingProp is TacOpsPropaneTank propane)
                {
                    propane.MarkThrown();
                }
                else if (releasingProp is TacOpsExplosiveBarrel barrel)
                {
                    barrel.MarkThrown();
                }
            }

            if (graceColliders.Count > 0 && playerController != null && isActiveAndEnabled)
            {
                StartCoroutine(RestorePlayerCollisionAfterGrace(graceColliders, postReleaseCollisionGraceSeconds));
            }
            else if (graceColliders.Count > 0 && playerController != null)
            {
                for (int i = 0; i < graceColliders.Count; i++)
                {
                    if (graceColliders[i] != null)
                    {
                        Physics.IgnoreCollision(playerController, graceColliders[i], false);
                    }
                }
            }

            Vector3 sfxPos = releasingBody != null ? releasingBody.position : transform.position;
            TacOpsBreachAudio.Play(throwProp ? TacOpsBreachAudio.PropThrow : TacOpsBreachAudio.PropGrab, sfxPos, throwProp ? 0.96f : 0.72f);

            if (throwProp)
            {
                cameraRig?.AddRecoil(-1.4f, 0.5f, 22f, 14f);
            }
        }

        private IEnumerator RestorePlayerCollisionAfterGrace(List<Collider> colliders, float delaySeconds)
        {
            yield return new WaitForSeconds(delaySeconds);
            if (playerController == null)
            {
                yield break;
            }

            for (int i = 0; i < colliders.Count; i++)
            {
                if (colliders[i] != null)
                {
                    Physics.IgnoreCollision(playerController, colliders[i], false);
                }
            }
        }

        private Vector3 ComputeSafeHoldPoint()
        {
            Transform eye = GetEyeTransform();
            Vector3 origin = eye.position;
            Vector3 dir = eye.forward;
            float desiredDist = holdDistance;

            // Pull held prop back smoothly via SphereCast so it can NEVER be shoved through concrete walls or doors
            int mask = TacOpsLayers.WorldGeometryMask; // Excludes HeldProp (Layer 16) automatically!
            if (Physics.SphereCast(origin, holdProbeRadius, dir, out RaycastHit hit, desiredDist, mask, QueryTriggerInteraction.Ignore))
            {
                desiredDist = Mathf.Clamp(hit.distance - 0.14f, 0.62f, holdDistance);
            }

            return origin + dir * desiredDist + eye.up * holdVerticalOffset;
        }

        private void ExecuteBreachKick()
        {
            _kickCooldownTimer = kickCooldown;
            Transform eye = GetEyeTransform();
            Vector3 kickDir = eye.forward;
            Vector3 flatForward = kickDir;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude < 0.001f) flatForward = transform.forward;
            flatForward.Normalize();

            // Snappy kinetic kick camera tilt + forward lunge feel + PlayerKick SFX
            playerMotor?.ApplyMeleeLunge(flatForward, 6.2f);
            cameraRig?.AddRecoil(-3.4f, 1.8f, 26f, 16f);
            cameraRig?.TriggerLandingDip(4.6f);
            cameraRig?.AddTrauma(0.24f);
            TacOpsBreachAudio.Play(TacOpsBreachAudio.PlayerKick, eye.position + flatForward * 0.6f, 0.95f);

            if (LanRoom.Playing)
            {
                LanRoom.Current.Shoot(eye.position, kickDir, WeaponId.Melee, 0, true);
                return;
            }
            _kickedTargetsScratch.Clear();
            bool connected = false;

            // 1. Point-blank overlap check directly in front of player (catches enemies/doors < 0.8m away)
            int nearCount = Physics.OverlapSphereNonAlloc(
                eye.position + flatForward * 0.90f - Vector3.up * 0.25f,
                0.72f,
                _kickOverlapBuffer,
                TacOpsLayers.KickQueryMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < nearCount; i++)
            {
                connected |= TryProcessKickCollider(_kickOverlapBuffer[i], eye.position, kickDir);
            }

            // 2. Forward 2.25m sphere sweep for crisp ranged breach kick
            int sweepCount = Physics.SphereCastNonAlloc(
                eye.position,
                kickSphereRadius,
                kickDir,
                _kickCastBuffer,
                kickRange,
                TacOpsLayers.KickQueryMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < sweepCount; i++)
            {
                connected |= TryProcessKickCollider(_kickCastBuffer[i].collider, eye.position, kickDir);
            }

            if (connected)
            {
                cameraRig?.AddTrauma(0.22f);
            }
        }

        private bool TryProcessKickCollider(Collider col, Vector3 kickOrigin, Vector3 kickDir)
        {
            if (col == null || col.transform.IsChildOf(transform))
            {
                return false;
            }

            // A. Enemy AI kick: boots backward into heavy stagger OR launches over 2F balcony railing!
            TacOpsHitbox hitbox = col.GetComponent<TacOpsHitbox>();
            TacOpsEnemyAI enemy = hitbox != null ? hitbox.Owner : col.GetComponentInParent<TacOpsEnemyAI>();
            if (enemy != null && enemy.IsAlive)
            {
                if (!_kickedTargetsScratch.Add(enemy.EntityKey))
                {
                    return false;
                }

                HitResult res = enemy.ApplyKineticKnockback(
                    kickDir,
                    kickEnemyDamage,
                    kickEnemyPushSpeed,
                    kickEnemyUpwardSpeed,
                    kickEnemyStaggerSeconds,
                    gameObject,
                    isPlayerSource: true,
                    WeaponId.Melee,
                    isMelee: true);

                if (res.Accepted)
                {
                    TacOpsHudController.Instance?.ShowHitmarker(false, enemy.HasHeavyArmor, res.Killed, res.ScoreAwarded);
                    TacOpsEvents.RaiseHitConfirmed(in res);
                }

                TacOpsServices.Audio?.PlayOneShot(SoundEventId.MeleeHit, enemy.transform.position + Vector3.up * 1.1f, 0.95f, 0.92f);
                return true;
            }

            // B. Dedicated ITacOpsKickable targets (Doors, Propane Tanks, Fire Extinguishers, Barrels, Crates, Glass, Soft Walls, Desks)
            ITacOpsKickable kickable = col.GetComponent<ITacOpsKickable>() ?? col.GetComponentInParent<ITacOpsKickable>();
            if (kickable is Component kickComp)
            {
                if (!_kickedTargetsScratch.Add(kickComp.GetEntityId()))
                {
                    return false;
                }

                kickable.OnKicked(kickOrigin, kickDir, kickImpulse, gameObject);
                return true;
            }

            // C. Generic loose Rigidbodies (ragdolls, debris-free loose props)
            Rigidbody rb = col.attachedRigidbody;
            if (rb != null && !rb.isKinematic && _kickedTargetsScratch.Add(rb.GetEntityId()))
            {
                rb.WakeUp();
                rb.linearVelocity = kickDir.normalized * kickPropLaunchSpeed + Vector3.up * 2.6f;
                return true;
            }

            return false;
        }

        private void HandleSlideThroughGlass()
        {
            if (playerMotor == null || (!playerMotor.IsSliding && !playerMotor.IsTacticalSprinting))
            {
                return;
            }

            Vector3 probeCenter = transform.position + Vector3.up * 1.0f + transform.forward * 0.65f;
            int hits = Physics.OverlapSphereNonAlloc(
                probeCenter,
                0.62f,
                _slideGlassBuffer,
                TacOpsLayers.DestructibleMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hits; i++)
            {
                Collider col = _slideGlassBuffer[i];
                if (col == null) continue;
                TacOpsBreakableGlass glass = col.GetComponent<TacOpsBreakableGlass>() ?? col.GetComponentInParent<TacOpsBreakableGlass>();
                if (glass != null && glass.IsAlive)
                {
                    if (LanRoom.Playing && !LanRoom.Current.Host) LanRoom.Current.SlideGlass(glass, transform.forward);
                    else glass.Shatter(transform.forward, probeCenter, 10.5f);
                }
            }
        }

        private void ValidateHeldPropAlive()
        {
            if (!IsHoldingProp)
            {
                return;
            }

            if (_heldPropComponent == null || !_heldPropComponent.gameObject.activeInHierarchy)
            {
                ReleaseHeldProp(throwProp: false);
                return;
            }

            if (_heldProp is IDamageable dmg && !dmg.IsAlive)
            {
                ReleaseHeldProp(throwProp: false);
            }
        }

        private bool IsAimingAtReadyInteractable(Transform eye)
        {
            if (playerMotor != null && playerMotor.HasReadyInteractable)
            {
                return true;
            }
            if (Physics.Raycast(eye.position, eye.forward, out RaycastHit hit, 3.0f, TacOpsLayers.InteractQueryMask, QueryTriggerInteraction.Collide))
            {
                IInteractable interactable = hit.collider.GetComponent<IInteractable>()
                    ?? hit.collider.GetComponentInParent<IInteractable>();
                return interactable != null && interactable.CanInteract(gameObject);
            }
            return false;
        }

        private Transform GetEyeTransform()
        {
            if (aimOrigin != null) return aimOrigin;
            if (cameraRig != null && cameraRig.MainCamera != null) return cameraRig.MainCamera.transform;
            return transform;
        }

        private void HandleGameStateChanged(GameState previous, GameState next)
        {
            _currentGameState = next;
            if (next != GameState.Playing && IsHoldingProp)
            {
                ReleaseHeldProp(throwProp: false);
            }
        }
    }
}
