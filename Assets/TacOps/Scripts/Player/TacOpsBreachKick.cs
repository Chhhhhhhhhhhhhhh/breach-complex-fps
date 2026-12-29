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
    /// <summary>Handles breach kicks, ground interactions and sprinting through glass.</summary>
    [DisallowMultipleComponent]
    public sealed class TacOpsBreachKick : MonoBehaviour
    {
        [Header("Scene Wiring (Auto-Discovered if Null)")]
        [SerializeField] private TacOpsPlayerInput playerInput;
        [SerializeField] private TacOpsPlayerMotor playerMotor;
        [SerializeField] private TacOpsCameraRig cameraRig;
        [SerializeField] private Transform aimOrigin;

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

        private readonly RaycastHit[] _kickCastBuffer = new RaycastHit[24];
        private readonly Collider[] _kickOverlapBuffer = new Collider[24];
        private readonly Collider[] _slideGlassBuffer = new Collider[8];
        private readonly HashSet<EntityId> _kickedTargetsScratch = new HashSet<EntityId>();

        private float _kickCooldownTimer;
        private GameState _currentGameState = GameState.Playing;

        public void ConfigureReferences(
            TacOpsPlayerInput input,
            TacOpsPlayerMotor motor,
            TacOpsCameraRig rig,
            Transform aimTransform)
        {
            playerInput = input;
            playerMotor = motor;
            cameraRig = rig;
            aimOrigin = aimTransform;
        }

        private void Awake()
        {
            if (playerInput == null) playerInput = GetComponent<TacOpsPlayerInput>();
            if (playerMotor == null) playerMotor = GetComponent<TacOpsPlayerMotor>();
            if (cameraRig == null) cameraRig = GetComponent<TacOpsCameraRig>();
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
                TacOpsHudController.Instance?.ClearPhysicsPrompt();
                return;
            }

            HandleSlideThroughGlass();
            UpdateContextPromptAndInputs();
        }

        private void UpdateContextPromptAndInputs()
        {
            if (playerInput == null) return;

            Transform eye = GetEyeTransform();
            bool atStation = IsAimingAtReadyInteractable(eye);
            TacOpsWeaponController weapons = TacOpsWeaponController.Instance;
            bool atWeapon = false;
            if (!atStation && weapons != null)
            {
                weapons.RefreshHoveredPickupQuery();
                atWeapon = weapons.HasHoveredPickup;
            }

            var hud = TacOpsHudController.Instance;
            TacOpsDestructibleDoor push = null;
            if (!atStation && !atWeapon && TryGetKickPrompt(eye, out LocKey prompt, out push))
                hud?.SetPhysicsPrompt(true, push
                    ? (TacOpsLoc.IsChinese ? "[F] 轻推门" : "[F] Push door")
                    : TacOpsLoc.Get(prompt));
            else
                hud?.ClearPhysicsPrompt();

            // F is shared with stations and weapon pickups. A pickup may already
            // have consumed this press earlier in the frame.
            if (push && weapons && playerInput.InteractPressedThisFrame)
            {
                if (_kickCooldownTimer <= 0f && !weapons.ShouldSuppressKickForPickup(true) &&
                    weapons.TryPushDoor(push)) _kickCooldownTimer = .64f;
                return;
            }
            if (!playerInput.KickPressedThisFrame || atStation || _kickCooldownTimer > 0f) return;
            if (weapons != null && weapons.ShouldSuppressKickForPickup(playerInput.InteractPressedThisFrame)) return;
            ExecuteBreachKick();
        }

        private bool TryGetKickPrompt(Transform eye, out LocKey prompt, out TacOpsDestructibleDoor push)
        {
            push = null;
            prompt = default;
            if (!Physics.Raycast(eye.position, eye.forward, out RaycastHit hit, kickRange,
                TacOpsLayers.WorldGeometryMask | TacOpsLayers.InteractableMask, QueryTriggerInteraction.Ignore))
                return false;

            var target = hit.collider.GetComponentInParent<ITacOpsKickable>();
            if (target == null || (target is IDamageable damageable && !damageable.IsAlive)) return false;
            if (target is TacOpsDestructibleDoor door)
            {
                prompt = LocKey.PromptKickDoor;
                if (playerMotor && playerMotor.IsCrouching && hit.distance <= TacOpsDestructibleDoor.PushDistance &&
                    door.CanPush(eye.position,eye.forward)) push = door;
            }
            else if (target is TacOpsBreakableGlass) prompt = LocKey.PromptKickGlass;
            else if (target is TacOpsPhysicsProp || target is TacOpsBreakableCrate ||
                     target is TacOpsFireExtinguisher || target is TacOpsPropaneTank || target is TacOpsExplosiveBarrel)
                prompt = LocKey.PromptKickProp;
            else return false;
            return true;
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
        }
    }
}
