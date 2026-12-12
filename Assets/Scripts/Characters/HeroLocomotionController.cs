using Orcos4.Gameplay;
using Orcos4.Environment;
using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Orcos4.Characters
{
    [RequireComponent(typeof(CharacterController))]
    public class HeroLocomotionController : MonoBehaviour
    {
        [Header("Hero Profile")]
        public string heroName = "Hero";
        public float realHeightMeters = 1.80f;

        [Header("Movement (OMD3 Arcade Feel)")]
        public float moveSpeed = 6.6f;
        public float sprintMultiplier = 1.48f;
        public float airControlMultiplier = 0.85f;
        public float rotationSpeed = 14f;
        public float aimRotationSpeed = 24f;

        [Header("Jump & Gravity")]
        public float jumpHeight = 1.65f;
        public float gravity = -24f;
        public float fallGravityMultiplier = 1.8f;
        public float jumpCutMultiplier = 1.35f;
        public float coyoteTime = 0.12f;
        public float jumpBufferTime = 0.12f;

        [Header("Dodge / Dash")]
        public float dashSpeed = 16.5f;
        public float dashDuration = 0.18f;
        public float dashCooldown = 1.15f;

        [Header("Visual Juice (Feet-Safe, Visual Root Only)")]
        public float maxAccelPitchDegrees = 5.5f;
        public float maxTurnBankDegrees = 7.0f;
        public float dashLeanDegrees = 9.5f;
        public float leanResponseSpeed = 11.5f;
        public float landingSquashMax = 0.10f;
        public float jumpStretchAmount = 0.06f;

        [Header("Harbor Safety")]
        public float waterRescueY = .08f;

        [Header("Control")]
        public bool isLocallyControlled = false;

        private CharacterController _cc;
        private Animator _animator;
        private SalouCoopManager _coop;
        private Vector3 _velocity;
        private Vector3 _lastHorizontalMove;
        private Vector3 _prevHorizontalVelocity;
        private Vector3 _lastSafeGroundPos;
        private bool _hasSafeGround;

        private float _coyoteTimer;
        private float _jumpBufferTimer;
        private float _dashTimer;
        private float _dashCooldownTimer;
        private Vector3 _dashDirection;

        private float _aimOverrideTimer;
        private Vector3 _aimOverrideDir;

        // Visual-only juice state applied exclusively to the child rig root in LateUpdate
        // (never tilts CharacterController and keeps visual root localPosition pinned at feet Y=0)
        private Transform _visualRoot;
        private Transform _leftSole, _rightSole;
        private Vector3[] _leftContact, _rightContact;
        private Vector3 _restRigPosition;
        private float _soleLift;
        private Quaternion _visualBaseRot = Quaternion.identity;
        private Vector3 _visualBaseScale = Vector3.one;
        private Vector3 _visualUpMask = Vector3.up;
        private bool _visualRootReady;
        private float _currentVisualPitch;
        private float _currentVisualRoll;
        private float _targetVisualPitch;
        private float _targetVisualRoll;
        private float _squashOffset;
        private float _squashVelocity;
        private bool _wasGrounded = true;
        private float _airborneDuration;
        private float _minAirborneVerticalVel;
        private float _prevYawDegrees;
        private bool _hasPrevYaw;

        // Instance-level Animator hashes & availability flags (avoids static field warnings & missing-param spam)
        private int _speedHash;
        private int _isGroundedHash;
        private int _verticalVelHash;
        private int _triggerJumpHash;
        private int _triggerDashHash;
        private int _triggerMeleeHash;
        private int _triggerAttackHash;
        private int _triggerThrustHash;
        private int _triggerMeleeBHash;
        private int _attackMeleeBStateHash;
        private bool _hasMeleeBTrigger;
        private int _secondSwingFrame = -1;
        private int _triggerRangedHash;
        private int _isChannelingHash;
        private int _attackMeleeStateHash;
        private int _attackThrustStateHash;
        private int _attackRangedStateHash;
        private bool _hasSpeedParam;
        private bool _hasGroundedParam;
        private bool _hasVerticalVelParam;
        private bool _hasJumpTrigger;
        private bool _hasDashTrigger;
        private bool _hasMeleeTrigger;
        private bool _hasAttackTrigger;
        private bool _hasThrustTrigger;
        private bool _hasRangedTrigger;
        private bool _hasChannelingParam;
        private static readonly int IsAimingRifleHash = Animator.StringToHash("IsAimingRifle");
        private static readonly int TriggerReloadHash = Animator.StringToHash("TriggerReload");
        private bool _hasRifleAimParam;
        private bool _hasReloadTrigger;
        private float _smoothedAnimSpeed;
        private int _overrideNextThrustAsMeleeFrame = -1;
        private int _overrideNextMeleeAsThrustFrame = -1;

        // Virtual touch input state (fed each frame by MobileTouchControls when active)
        private Vector2 _virtualMoveInput;
        private bool _virtualSprintHeld;
        private bool _virtualJumpQueued;
        private bool _virtualJumpHeld;
        private bool _virtualDashQueued;

        public bool IsGrounded => _cc != null && _cc.isGrounded;
        public bool IsDashing => _dashTimer > 0f;
        public float DashCooldownRemaining => Mathf.Max(0f, _dashCooldownTimer);
        public float DashCooldownNormalized => dashCooldown > 0.001f ? Mathf.Clamp01(_dashCooldownTimer / dashCooldown) : 0f;

        public void SetVirtualMoveInput(Vector2 move, bool sprint)
        {
            _virtualMoveInput = Vector2.ClampMagnitude(move, 1f);
            _virtualSprintHeld = sprint;
        }

        public void QueueVirtualJump(bool held)
        {
            _virtualJumpQueued = true;
            _virtualJumpHeld = held;
        }

        public void SetVirtualJumpHeld(bool held)
        {
            _virtualJumpHeld = held;
        }

        public void QueueVirtualDash()
        {
            _virtualDashQueued = true;
        }

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _animator = GetComponentInChildren<Animator>();
            CacheAnimatorParameters();
            ResolveVisualRoot();
            if (_visualRoot && _animator && _animator.isHuman)
            {
                _restRigPosition = _visualRoot.localPosition;
                _leftSole = _animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                _rightSole = _animator.GetBoneTransform(HumanBodyBones.RightFoot);
                CacheBootContacts();
            }
            _lastSafeGroundPos = transform.position;
            _hasSafeGround = true;
            _prevYawDegrees = transform.eulerAngles.y;
            _hasPrevYaw = true;
        }

        private void ResolveVisualRoot()
        {
            _visualRoot = null;
            _visualRootReady = false;

            // Prefer the direct child of this hero that owns the SkinnedMeshRenderer skeleton root
            // (e.g. "<HeroId>_Rig" at localPosition = (0,0,0), exact feet pivot).
            var smr = GetComponentInChildren<SkinnedMeshRenderer>();
            if (smr != null && smr.rootBone != null)
            {
                Transform cursor = smr.rootBone;
                while (cursor != null && cursor.parent != transform)
                {
                    cursor = cursor.parent;
                }
                if (cursor != null && cursor != transform)
                {
                    _visualRoot = cursor;
                }
            }

            if (_visualRoot == null)
            {
                for (int i = 0; i < transform.childCount; i++)
                {
                    Transform child = transform.GetChild(i);
                    string n = child.name;
                    if (n.EndsWith("_Rig") || n.Contains("Rig") || n.Contains("Armature"))
                    {
                        _visualRoot = child;
                        break;
                    }
                }
            }

            if (_visualRoot != null && _visualRoot != transform)
            {
                _visualBaseRot = _visualRoot.localRotation;
                _visualBaseScale = _visualRoot.localScale;
                // Compute which local axis of the rig corresponds to Hero +Y so squash/stretch
                // always compresses strictly vertically even on Blender-baked 90deg rigs.
                Vector3 upInRigLocal = Quaternion.Inverse(_visualBaseRot) * Vector3.up;
                _visualUpMask = new Vector3(
                    Mathf.Abs(upInRigLocal.x),
                    Mathf.Abs(upInRigLocal.y),
                    Mathf.Abs(upInRigLocal.z));
                _visualRootReady = true;
            }
        }

        private void CacheAnimatorParameters()
        {
            _speedHash = Animator.StringToHash("Speed");
            _isGroundedHash = Animator.StringToHash("IsGrounded");
            _verticalVelHash = Animator.StringToHash("VerticalVel");
            _triggerJumpHash = Animator.StringToHash("TriggerJump");
            _triggerDashHash = Animator.StringToHash("TriggerDash");
            _triggerMeleeHash = Animator.StringToHash("TriggerMelee");
            _triggerAttackHash = Animator.StringToHash("TriggerAttack");
            _triggerThrustHash = Animator.StringToHash("TriggerThrust");
            _triggerMeleeBHash = Animator.StringToHash("TriggerMeleeB");
            _attackMeleeBStateHash = Animator.StringToHash("Attack_Melee_B");
            _hasMeleeBTrigger = false;
            _triggerRangedHash = Animator.StringToHash("TriggerRanged");
            _isChannelingHash = Animator.StringToHash("IsChanneling");
            _attackMeleeStateHash = Animator.StringToHash("Attack_Melee");
            _attackThrustStateHash = Animator.StringToHash("Attack_Thrust");
            _attackRangedStateHash = Animator.StringToHash("Attack_Ranged");

            _hasSpeedParam = false;
            _hasGroundedParam = false;
            _hasVerticalVelParam = false;
            _hasJumpTrigger = false;
            _hasDashTrigger = false;
            _hasMeleeTrigger = false;
            _hasAttackTrigger = false;
            _hasThrustTrigger = false;
            _hasRangedTrigger = false;
            _hasChannelingParam = false;
            _hasRifleAimParam = false;
            _hasReloadTrigger = false;

            if (_animator == null || _animator.runtimeAnimatorController == null) return;

            AnimatorControllerParameter[] parameters = _animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                var p = parameters[i];
                if (p.nameHash == _speedHash && p.type == AnimatorControllerParameterType.Float) _hasSpeedParam = true;
                else if (p.nameHash == _isGroundedHash && p.type == AnimatorControllerParameterType.Bool) _hasGroundedParam = true;
                else if (p.nameHash == _verticalVelHash && p.type == AnimatorControllerParameterType.Float) _hasVerticalVelParam = true;
                else if (p.nameHash == _triggerJumpHash && p.type == AnimatorControllerParameterType.Trigger) _hasJumpTrigger = true;
                else if (p.nameHash == _triggerDashHash && p.type == AnimatorControllerParameterType.Trigger) _hasDashTrigger = true;
                else if (p.nameHash == _triggerMeleeHash && p.type == AnimatorControllerParameterType.Trigger) _hasMeleeTrigger = true;
                else if (p.nameHash == _triggerAttackHash && p.type == AnimatorControllerParameterType.Trigger) _hasAttackTrigger = true;
                else if (p.nameHash == _triggerThrustHash && p.type == AnimatorControllerParameterType.Trigger) _hasThrustTrigger = true;
                else if (p.nameHash == _triggerMeleeBHash && p.type == AnimatorControllerParameterType.Trigger) _hasMeleeBTrigger = true;
                else if (p.nameHash == _triggerRangedHash && p.type == AnimatorControllerParameterType.Trigger) _hasRangedTrigger = true;
                else if (p.nameHash == _isChannelingHash && p.type == AnimatorControllerParameterType.Bool) _hasChannelingParam = true;
                else if (p.nameHash == IsAimingRifleHash && p.type == AnimatorControllerParameterType.Bool) _hasRifleAimParam = true;
                else if (p.nameHash == TriggerReloadHash && p.type == AnimatorControllerParameterType.Trigger) _hasReloadTrigger = true;
            }
        }

        public void RequestAimFacing(Vector3 worldDirection, float duration = 0.35f)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude < 0.0001f) return;
            _aimOverrideDir = worldDirection.normalized;
            _aimOverrideTimer = Mathf.Max(_aimOverrideTimer, duration);
        }

        /// <summary>
        /// Signals that the immediately-following TriggerThrustAnim() call on this same frame should play a wide
        /// melee swing instead of a thrust (used by alternating Swing/Thrust combo weapons like GiantCigaretteWeapon).
        /// </summary>
        public void RequestMeleeSwingForCurrentFrame()
        {
            _overrideNextThrustAsMeleeFrame = Time.frameCount;
            _overrideNextMeleeAsThrustFrame = -1;
        }

        /// <summary>
        /// Signals that the immediately-following TriggerMeleeAnim() call on this same frame should play a forward
        /// cleave/thrust animation instead of a horizontal swing (used by alternating 2-hit MeleeWeapon combos).
        /// </summary>
        /// <summary>Body animator, so weapons can land their damage on the clip's real contact frame.</summary>
        public Animator BodyAnimator => _animator;

        /// <summary>The next TriggerMeleeAnim() this frame plays the return sword swing (Attack_Melee_B).</summary>
        public void RequestSecondSwingForCurrentFrame() => _secondSwingFrame = Time.frameCount;

        /// <summary>True when the controller has the two-swing sword combo (TriggerMeleeB).</summary>
        public bool HasSwordCombo => _hasMeleeBTrigger;

        public void RequestThrustForCurrentFrame()
        {
            _overrideNextMeleeAsThrustFrame = Time.frameCount;
            _overrideNextThrustAsMeleeFrame = -1;
        }

        public void TriggerAttackAnim()
        {
            if (_animator == null) return;
            if (_hasThrustTrigger) _animator.ResetTrigger(_triggerThrustHash);
            if (_hasAttackTrigger)
            {
                _animator.SetTrigger(_triggerAttackHash);
            }
            else if (_hasMeleeTrigger)
            {
                _animator.SetTrigger(_triggerMeleeHash);
            }
        }

        public void TriggerMeleeAnim()
        {
            if (_overrideNextMeleeAsThrustFrame == Time.frameCount)
            {
                _overrideNextMeleeAsThrustFrame = -1;
                _overrideNextThrustAsMeleeFrame = -1;
                TriggerThrustAnim();
                return;
            }

            if (_animator == null) return;
            if (_hasThrustTrigger) _animator.ResetTrigger(_triggerThrustHash);
            if (_secondSwingFrame == Time.frameCount && _hasMeleeBTrigger)
            {
                _secondSwingFrame = -1;
                if (_hasMeleeTrigger) _animator.ResetTrigger(_triggerMeleeHash);
                _animator.SetTrigger(_triggerMeleeBHash);
                return;
            }
            if (_hasMeleeBTrigger) _animator.ResetTrigger(_triggerMeleeBHash);
            if (_hasMeleeTrigger)
            {
                if (_animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null)
                {
                    int combatLayer = _animator.layerCount > 1 ? 1 : 0;
                    var state = _animator.GetCurrentAnimatorStateInfo(combatLayer);
                    if (state.shortNameHash == _attackMeleeStateHash && state.normalizedTime > 0.22f && !_animator.IsInTransition(combatLayer))
                    {
                        _animator.CrossFadeInFixedTime(_attackMeleeStateHash, 0.05f, combatLayer, 0f);
                        return;
                    }
                }
                _animator.SetTrigger(_triggerMeleeHash);
            }
            else if (_hasAttackTrigger)
            {
                _animator.SetTrigger(_triggerAttackHash);
            }
        }

        public void TriggerThrustAnim()
        {
            if (_overrideNextThrustAsMeleeFrame == Time.frameCount)
            {
                _overrideNextThrustAsMeleeFrame = -1;
                _overrideNextMeleeAsThrustFrame = -1;
                TriggerMeleeAnim();
                return;
            }

            if (_animator != null && _hasThrustTrigger)
            {
                if (_hasMeleeTrigger) _animator.ResetTrigger(_triggerMeleeHash);
                if (_hasAttackTrigger) _animator.ResetTrigger(_triggerAttackHash);
                if (_animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null)
                {
                    int combatLayer = _animator.layerCount > 1 ? 1 : 0;
                    var state = _animator.GetCurrentAnimatorStateInfo(combatLayer);
                    if (state.shortNameHash == _attackThrustStateHash && state.normalizedTime > 0.22f && !_animator.IsInTransition(combatLayer))
                    {
                        _animator.CrossFadeInFixedTime(_attackThrustStateHash, 0.05f, combatLayer, 0f);
                        return;
                    }
                }
                _animator.SetTrigger(_triggerThrustHash);
            }
            else
            {
                TriggerMeleeAnim();
            }
        }

        public void SetChannelingAnim(bool channeling)
        {
            if (_animator != null && _hasChannelingParam)
            {
                _animator.SetBool(_isChannelingHash, channeling);
            }
        }

        /// <summary>Rifle: hold the two-handed aiming pose (falls back to the channel pose on older controllers).</summary>
        public void SetRifleAimAnim(bool aiming)
        {
            if (_animator == null) return;
            if (_hasRifleAimParam) _animator.SetBool(IsAimingRifleHash, aiming);
            else SetChannelingAnim(aiming);
        }

        /// <summary>Rifle reload: Pistol_Reload on the upper-body layer when available, else the ranged gesture.</summary>
        public void TriggerReloadAnim()
        {
            if (_animator != null && _hasReloadTrigger)
            {
                if (_hasRifleAimParam) _animator.SetBool(IsAimingRifleHash, false);
                _animator.SetTrigger(TriggerReloadHash);
                return;
            }
            if (_animator == null || !_hasRangedTrigger) return;
            if (_hasMeleeTrigger) _animator.ResetTrigger(_triggerMeleeHash);
            if (_hasThrustTrigger) _animator.ResetTrigger(_triggerThrustHash);
            _animator.SetTrigger(_triggerRangedHash);
        }

        public void TriggerRangedAnim()
        {
            if (_animator != null && _hasRangedTrigger)
            {
                if (_animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null)
                {
                    int combatLayer = _animator.layerCount > 1 ? 1 : 0;
                    var state = _animator.GetCurrentAnimatorStateInfo(combatLayer);
                    if (state.shortNameHash == _attackRangedStateHash && state.normalizedTime > 0.20f && !_animator.IsInTransition(combatLayer))
                    {
                        _animator.CrossFadeInFixedTime(_attackRangedStateHash, 0.05f, combatLayer, 0f);
                        return;
                    }
                }
                _animator.SetTrigger(_triggerRangedHash);
            }
        }

        private void Update()
        {
            if (!isLocallyControlled || _cc == null || !_cc.enabled) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_coop == null) _coop = FindAnyObjectByType<SalouCoopManager>();
            bool lobbyOpen = _coop != null && _coop.GameplayInputBlocked;

            var kb = Keyboard.current;
            Vector2 moveInput = lobbyOpen ? Vector2.zero : ReadMoveInput(kb);
            if (!lobbyOpen && _virtualMoveInput.sqrMagnitude > 0.0025f)
            {
                moveInput = Vector2.ClampMagnitude(moveInput + _virtualMoveInput, 1f);
            }
            bool sprintHeld = !lobbyOpen && ((kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)) || _virtualSprintHeld);
            bool jumpPressed = !lobbyOpen && ((kb != null && kb.spaceKey.wasPressedThisFrame) || _virtualJumpQueued);
            bool jumpHeld = !lobbyOpen && ((kb != null && kb.spaceKey.isPressed) || _virtualJumpHeld);
            bool dashPressed = !lobbyOpen && ((kb != null && (kb.leftCtrlKey.wasPressedThisFrame || kb.rightCtrlKey.wasPressedThisFrame || kb.cKey.wasPressedThisFrame)) || _virtualDashQueued);
            _virtualJumpQueued = false;
            _virtualDashQueued = false;

            Camera main = Camera.main;
            Transform cam = main != null ? main.transform : null;
            Vector3 camForward = cam != null ? Vector3.ProjectOnPlane(cam.forward, Vector3.up) : Vector3.forward;
            if (camForward.sqrMagnitude < 0.001f) camForward = Vector3.forward;
            camForward.Normalize();

            Vector3 camRight = cam != null ? Vector3.ProjectOnPlane(cam.right, Vector3.up) : Vector3.right;
            if (camRight.sqrMagnitude < 0.001f) camRight = Vector3.right;
            camRight.Normalize();

            Vector3 moveDir = camForward * moveInput.y + camRight * moveInput.x;
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

            // Timers
            if (_dashCooldownTimer > 0f) _dashCooldownTimer = Mathf.Max(0f, _dashCooldownTimer - dt);
            if (_aimOverrideTimer > 0f) _aimOverrideTimer = Mathf.Max(0f, _aimOverrideTimer - dt);

            bool grounded = _cc.isGrounded;
            if (grounded)
            {
                _coyoteTimer = coyoteTime;
                if (transform.position.y > 1.33f && transform.position.y < 1.95f && !TerrassaPools.InWater(transform.position))
                {
                    _lastSafeGroundPos = transform.position;
                    _hasSafeGround = true;
                }
            }
            else
            {
                _coyoteTimer = Mathf.Max(0f, _coyoteTimer - dt);
            }

            if (jumpPressed)
            {
                _jumpBufferTimer = jumpBufferTime;
            }
            else
            {
                _jumpBufferTimer = Mathf.Max(0f, _jumpBufferTimer - dt);
            }

            // Trigger Dodge / Dash
            if (dashPressed && _dashCooldownTimer <= 0f && _dashTimer <= 0f)
            {
                _dashDirection = moveDir.sqrMagnitude > 0.04f ? moveDir.normalized : transform.forward;
                _dashDirection.y = 0f;
                if (_dashDirection.sqrMagnitude < 0.001f) _dashDirection = Vector3.forward;
                _dashDirection.Normalize();

                // Clear the pre-roll momentum so a sideways dodge never snaps back to the old direction.
                _lastHorizontalMove = Vector3.zero;
                _dashTimer = dashDuration;
                _dashCooldownTimer = dashCooldown;
                if (_velocity.y < 0f) _velocity.y = 0f;
                // Crisp dash launch visual tuck
                _squashOffset = Mathf.Min(_squashOffset, -0.055f);
                _squashVelocity = -0.35f;
                if (_animator != null && _hasDashTrigger)
                {
                    _animator.SetTrigger(_triggerDashHash);
                }
            }

            // Integrate the roll profile over just the part of the frame spent dodging.
            // This keeps travel consistent when the last frame crosses the end of the roll.
            float dashDt = Mathf.Min(dt, _dashTimer);
            Vector3 displacement = Vector3.zero;
            if (dashDt > 0f)
            {
                float start = _dashTimer / dashDuration;
                _dashTimer -= dashDt;
                float end = _dashTimer / dashDuration;
                float boost = (2f / 3f) * dashDuration * (start * Mathf.Sqrt(start) - end * Mathf.Sqrt(end));
                displacement = _dashDirection * (moveSpeed * dashDt + (dashSpeed - moveSpeed) * boost);
                if (_dashTimer <= 0f)
                    _lastHorizontalMove = _dashDirection * (moveSpeed * Mathf.Max(0f, Vector3.Dot(moveDir, _dashDirection)));
            }

            float moveDt = dt - dashDt;
            if (moveDt > 0f)
            {
                float targetSpeed = moveSpeed * (sprintHeld ? sprintMultiplier : 1f);
                Vector3 desiredHorizontal = moveDir * targetSpeed;
                bool braking = moveDir.sqrMagnitude < 0.01f || Vector3.Dot(moveDir, _lastHorizontalMove) < 0f;
                float control = grounded ? (braking ? 32f : 20f) : 18f * airControlMultiplier;
                _lastHorizontalMove = Vector3.Lerp(_lastHorizontalMove, desiredHorizontal, 1f - Mathf.Exp(-control * moveDt));
                if (_lastHorizontalMove.sqrMagnitude < 0.0004f) _lastHorizontalMove = Vector3.zero;
                displacement += _lastHorizontalMove * moveDt;
            }

            // Jump Execution (Coyote Time + Jump Buffer)
            if (grounded && _velocity.y < 0f)
            {
                _velocity.y = -3.5f;
            }

            if (_jumpBufferTimer > 0f && _coyoteTimer > 0f)
            {
                _velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
                _jumpBufferTimer = 0f;
                _coyoteTimer = 0f;
                // Crisp takeoff stretch pulse (visual-only, feet stay pinned at local Y=0)
                _squashOffset = Mathf.Clamp(jumpStretchAmount, 0f, 0.09f);
                _squashVelocity = 0.25f;

                if (_animator != null && _hasJumpTrigger)
                {
                    _animator.SetTrigger(_triggerJumpHash);
                }
            }

            // Snappy Arcade Gravity (heavier fall + variable jump height)
            float gravMult = 1f;
            if (_velocity.y < 0f)
            {
                gravMult = fallGravityMultiplier;
            }
            else if (_velocity.y > 0f && !jumpHeld)
            {
                gravMult = jumpCutMultiplier;
            }

            float previousY = _velocity.y;
            _velocity.y += gravity * (gravMult * moveDt + 0.35f * dashDt);
            displacement.y = 0.5f * (previousY + _velocity.y) * dt;
            Vector3 oldPosition = transform.position;
            CollisionFlags flags = _cc.Move(displacement);
            if ((flags & CollisionFlags.Above) != 0 && _velocity.y > 0f) _velocity.y = 0f;
            Vector3 actualTravel = transform.position - oldPosition;
            actualTravel.y = 0f;

            // Roll toward the dodge, even when a previous attack is still holding the aim pose.
            if (dashDt > 0f)
            {
                Quaternion dashRot = Quaternion.LookRotation(_dashDirection, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, dashRot, 1f - Mathf.Exp(-aimRotationSpeed * dt));
            }
            else if (_aimOverrideTimer > 0f && _aimOverrideDir.sqrMagnitude > 0.001f)
            {
                Quaternion aimRot = Quaternion.LookRotation(_aimOverrideDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, aimRot, 1f - Mathf.Exp(-aimRotationSpeed * dt));
            }
            else if (moveDir.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-rotationSpeed * dt));
            }

            // Rescue hero to the NEAREST DRY LAND point if they fall into the Mediterranean Sea!
            bool pool = TerrassaPools.InWater(transform.position);
            if ((pool || transform.position.y <= Mathf.Max(.08f, waterRescueY)) && _velocity.y <= 0f)
            {
                Vector3 waterPos = transform.position;
                Vector3 rescuePos = FindNearestDryLandPosition(waterPos);
                GameplayVfx.SpawnWaterSplash(new Vector3(waterPos.x, pool ? TerrassaPools.SurfaceY : .15f, waterPos.z));

                _cc.enabled = false;
                transform.position = rescuePos;
                _lastSafeGroundPos = rescuePos;
                var footing = FindAnyObjectByType<HeroSquadSwitcher>()?.GetComponent<SalouFooting>();
                if (footing) footing.Splash();
                _wasGrounded = true;
                _velocity = Vector3.zero;
                _lastHorizontalMove = Vector3.zero;
                _prevHorizontalVelocity = Vector3.zero;
                actualTravel = Vector3.zero;
                _dashTimer = _jumpBufferTimer = _coyoteTimer = _smoothedAnimSpeed = 0f;
                _currentVisualPitch = _currentVisualRoll = _targetVisualPitch = _targetVisualRoll = 0f;
                _squashOffset = _squashVelocity = 0f;
                _airborneDuration = 0f;
                _minAirborneVerticalVel = 0f;
                _cc.enabled = true;

                var hud = FindAnyObjectByType<PlaytestHUD>();
                if (hud != null)
                {
                    hud.ShowToast("¡Al agua! Reapareces en tierra firme", new Color(0.00f, 0.78f, 0.94f, 1f), 1.8f);
                }
            }

            // Track landing impact & compute visual-only acceleration lean, turn banking, and squash spring
            bool nowGrounded = _cc.isGrounded;
            if (!nowGrounded)
            {
                _airborneDuration += dt;
                if (_velocity.y < _minAirborneVerticalVel)
                {
                    _minAirborneVerticalVel = _velocity.y;
                }
            }
            else
            {
                if (!_wasGrounded && (_airborneDuration > 0.08f || _minAirborneVerticalVel < -3.2f))
                {
                    float impact = Mathf.Clamp01((-_minAirborneVerticalVel - 2.4f) / 14.0f);
                    float maxSquash = Mathf.Clamp(landingSquashMax, 0.03f, 0.13f);
                    _squashOffset = -Mathf.Lerp(maxSquash * 0.48f, maxSquash, impact);
                    _squashVelocity = -0.45f * impact;
                }
                _airborneDuration = 0f;
                _minAirborneVerticalVel = 0f;
            }
            _wasGrounded = nowGrounded;

            UpdateVisualJuiceTargets(actualTravel, dt, sprintHeld, dashDt > 0f, nowGrounded);

            // Drive Animator cleanly with smooth damped 0..1 locomotion blend (Idle -> Walk -> Jog -> Sprint) + 3-stage Jump + Roll
            if (_animator != null)
            {
                if (_hasSpeedParam)
                {
                    // Drive footsteps from real displacement, including wall slides and blocked movement.
                    float horizSpeed = actualTravel.magnitude / dt;
                    float maxSprintSpeed = Mathf.Max(0.1f, moveSpeed * sprintMultiplier);
                    float targetNorm = Mathf.Clamp01(horizSpeed / maxSprintSpeed);
                    float blendRate = targetNorm < _smoothedAnimSpeed ? 24f : (sprintHeld ? 20f : 16f);
                    _smoothedAnimSpeed = Mathf.Lerp(_smoothedAnimSpeed, targetNorm, 1f - Mathf.Exp(-blendRate * dt));
                    if (_smoothedAnimSpeed < 0.015f && targetNorm < 0.01f) _smoothedAnimSpeed = 0f;
                    _animator.SetFloat(_speedHash, _smoothedAnimSpeed);
                }

                if (_hasGroundedParam)
                {
                    _animator.SetBool(_isGroundedHash, nowGrounded);
                }

                if (_hasVerticalVelParam)
                {
                    _animator.SetFloat(_verticalVelHash, _velocity.y);
                }
            }
        }

        private void UpdateVisualJuiceTargets(Vector3 actualTravel, float dt, bool sprintHeld, bool isDashingFrame, bool grounded)
        {
            Vector3 horizVel = actualTravel / dt;
            Vector3 horizAccel = (horizVel - _prevHorizontalVelocity) / dt;
            _prevHorizontalVelocity = horizVel;

            float maxSprintSpeed = Mathf.Max(0.1f, moveSpeed * sprintMultiplier);
            float speedNorm = Mathf.Clamp01(horizVel.magnitude / maxSprintSpeed);

            Vector3 localVel = transform.InverseTransformDirection(horizVel);
            Vector3 localAccel = transform.InverseTransformDirection(horizAccel);

            float currentYaw = transform.eulerAngles.y;
            float yawRate = _hasPrevYaw ? Mathf.DeltaAngle(_prevYawDegrees, currentYaw) / dt : 0f;
            _prevYawDegrees = currentYaw;
            _hasPrevYaw = true;

            if (isDashingFrame)
            {
                _targetVisualPitch = Mathf.Clamp(dashLeanDegrees, 0f, 12f);
                _targetVisualRoll = 0f;
            }
            else
            {
                // Forward lean from sustained sprint/jog speed + crisp acceleration burst
                float forwardSpeedNorm = Mathf.Clamp(localVel.z / maxSprintSpeed, -0.65f, 1.0f);
                float accelForwardNorm = Mathf.Clamp(localAccel.z / 26f, -0.55f, 0.75f);
                float sprintBonus = sprintHeld && forwardSpeedNorm > 0.55f ? 0.35f : 0f;
                float airPitchBias = !grounded ? Mathf.Clamp(_velocity.y * 0.22f, -1.6f, 2.2f) : 0f;

                float pitchRaw = (forwardSpeedNorm * 0.62f + accelForwardNorm * 0.38f + sprintBonus) * maxAccelPitchDegrees + airPitchBias;
                _targetVisualPitch = Mathf.Clamp(pitchRaw, -maxAccelPitchDegrees * 0.55f, maxAccelPitchDegrees * 1.25f);

                // Smooth banking into turns (turning right -> yawRate > 0 -> bank right = negative Z roll)
                float turnBank = -Mathf.Clamp(yawRate / 260f, -1f, 1f) * maxTurnBankDegrees * Mathf.Clamp01(speedNorm * 1.35f);
                float strafeBank = -Mathf.Clamp(localAccel.x / 24f, -0.6f, 0.6f) * (maxTurnBankDegrees * 0.45f);
                _targetVisualRoll = Mathf.Clamp(turnBank + strafeBank, -maxTurnBankDegrees, maxTurnBankDegrees);
            }

            float leanAlpha = 1f - Mathf.Exp(-Mathf.Max(4f, leanResponseSpeed) * dt);
            _currentVisualPitch = Mathf.Lerp(_currentVisualPitch, _targetVisualPitch, leanAlpha);
            _currentVisualRoll = Mathf.Lerp(_currentVisualRoll, _targetVisualRoll, leanAlpha);

            // Critically damped spring for landing squash & jump stretch recovery (dt-clamped for WebGL hitch stability)
            const float springStiffness = 230f;
            const float springDamping = 24f;
            float springDt = Mathf.Min(dt, 0.033f);
            float springForce = -springStiffness * _squashOffset - springDamping * _squashVelocity;
            _squashVelocity = Mathf.Clamp(_squashVelocity + springForce * springDt, -4.5f, 4.5f);
            _squashOffset = Mathf.Clamp(_squashOffset + _squashVelocity * springDt, -0.14f, 0.10f);
            if (Mathf.Abs(_squashOffset) < 0.0008f && Mathf.Abs(_squashVelocity) < 0.005f)
            {
                _squashOffset = 0f;
                _squashVelocity = 0f;
            }
        }

        // Each outfit has a different ankle pivot and heel. Sample the boot once,
        // in the spawn pose, then follow a small set of support points per foot.
        private void CacheBootContacts()
        {
            var skin = GetComponentInChildren<SkinnedMeshRenderer>();
            if (!skin || !skin.sharedMesh || !_leftSole || !_rightSole) return;
            var baked = new Mesh();
            skin.BakeMesh(baked);
            var vertices = baked.vertices;
            Destroy(baked);
            var localToWorld = skin.transform.localToWorldMatrix;
            var left = new System.Collections.Generic.List<Vector3>(384);
            var right = new System.Collections.Generic.List<Vector3>(384);
            Vector3 a = _leftSole.position, b = _rightSole.position;
            foreach (var vertex in vertices)
            {
                var point = localToWorld.MultiplyPoint3x4(vertex);
                if (point.y > Mathf.Max(a.y,b.y) + .025f) continue;
                float dl = (point-a).sqrMagnitude, dr = (point-b).sqrMagnitude;
                if (Mathf.Min(dl,dr) < .12f) (dl < dr ? left : right).Add(point);
            }

            Vector3[] Hull(Transform bone, System.Collections.Generic.List<Vector3> samples)
            {
                if (samples.Count == 0) return null;
                var hull = new System.Collections.Generic.List<Vector3>(18);
                for (int i = -4; i <= 4; ++i)
                {
                    float angle = i * 15 * Mathf.Deg2Rad;
                    for (int j = -1; j <= 1; ++j)
                    {
                        Vector3 dir = transform.TransformDirection(j*.29f, Mathf.Cos(angle), Mathf.Sin(angle));
                        float min = float.MaxValue;
                        Vector3 support = default;
                        foreach (var v in samples)
                        {
                            float d = Vector3.Dot(v, dir);
                            if (d >= min) continue;
                            min = d;
                            support = v;
                        }
                        var local = bone.InverseTransformPoint(support);
                        if (!hull.Contains(local)) hull.Add(local);
                    }
                }
                return hull.ToArray();
            }
            _leftContact = Hull(_leftSole,left);
            _rightContact = Hull(_rightSole,right);
        }

        private static float SoleY(Transform bone, Vector3[] points)
        {
            var mat = bone.localToWorldMatrix;
            float lowest = float.MaxValue;
            foreach (var p in points)
                lowest = Mathf.Min(lowest, mat.m10*p.x + mat.m11*p.y + mat.m12*p.z + mat.m13);
            return lowest;
        }

        private void AlignSoles()
        {
            if (_leftContact == null || _rightContact == null || !_leftSole || !_rightSole) return;
            _visualRoot.localPosition = _restRigPosition;
            float lift = 0;
            if (IsGrounded)
            {
                float lowest = Mathf.Min(SoleY(_leftSole,_leftContact),SoleY(_rightSole,_rightContact));
                lift = Mathf.Clamp(transform.position.y-lowest,0f,.112f);
            }
            // Resolve penetration now and settle the rig as the other foot lands.
            _soleLift = Mathf.Max(lift,_soleLift-1.6f*Time.deltaTime);
            if (_soleLift>.0001f) _visualRoot.position+=Vector3.up*_soleLift;
        }

        private void LateUpdate()
        {
            if (!isLocallyControlled || !_visualRootReady || _visualRoot == null) return;

            // Left-multiply Hero-space pitch/roll onto the rig's base rotation so axis-baked FBX rigs
            // lean cleanly forward and bank into turns around the feet pivot (0,0,0) without ever tilting CharacterController!
            Quaternion leanHeroSpace = Quaternion.Euler(_currentVisualPitch, 0f, _currentVisualRoll);
            _visualRoot.localRotation = leanHeroSpace * _visualBaseRot;

            // Volume-preserving vertical squash/stretch mapped onto the rig's true vertical local axis
            float vertScale = Mathf.Clamp(1f + _squashOffset, 0.86f, 1.10f);
            float horizScale = 1f / Mathf.Sqrt(vertScale);
            Vector3 squashFactors = new Vector3(
                Mathf.Lerp(horizScale, vertScale, _visualUpMask.x),
                Mathf.Lerp(horizScale, vertScale, _visualUpMask.y),
                Mathf.Lerp(horizScale, vertScale, _visualUpMask.z));
            _visualRoot.localScale = Vector3.Scale(_visualBaseScale, squashFactors);
            AlignSoles();
        }

        // The sea has a solid collider at y = 0. Search the actual quay mesh, not
        // just the highest object under a ray (a mooring post can be above the water).
        private Vector3 FindNearestDryLandPosition(Vector3 waterPos)
        {
            var quay = GameObject.Find("Port_De_Salou_Land_And_Quay")?.GetComponent<Collider>();
            float margin = _cc.radius + .32f;
            Vector3 best = _hasSafeGround ? _lastSafeGroundPos + Vector3.up * .05f : new Vector3(24.5f, 1.55f, -55f);
            if (!quay) return best;

            float top = quay.bounds.max.y + .2f;
            bool IsQuay(Vector3 p) => !TerrassaPools.Contains(p.x,p.z,.23f) && quay.Raycast(new Ray(new Vector3(p.x, top, p.z), Vector3.down), out var h, .55f)
                && h.normal.y > .83f;
            bool Fits(Vector3 p, out Vector3 standing)
            {
                standing = default;
                if (!IsQuay(p) || !IsQuay(p + Vector3.right * margin) || !IsQuay(p - Vector3.right * margin)
                    || !IsQuay(p + Vector3.forward * margin) || !IsQuay(p - Vector3.forward * margin)) return false;
                p.y = top + .43f;
                if (!Physics.Raycast(p, Vector3.down, out var surface, 1.1f, ~0, QueryTriggerInteraction.Ignore)
                    || surface.normal.y < .82f || surface.point.y < top - .38f || surface.point.y > top + .3f) return false;
                standing = surface.point + Vector3.up * .045f;
                float r = _cc.radius + .04f;
                return !Physics.CheckCapsule(standing + Vector3.up * (r + .055f),
                    standing + Vector3.up * (_cc.height - r), r, ~0, QueryTriggerInteraction.Ignore);
            }

            // Refinement along each valid direction keeps near-edge falls local.
            float previous = 0f, distance = float.PositiveInfinity;
            const int directions = 32;
            for (float ring = 1f; ring <= 145f; ring += Mathf.Clamp(ring * .24f, .8f, 5f))
            {
                for (int i = 0; i < directions; i++)
                {
                    float angle = 2f * Mathf.PI * i / directions;
                    var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    if (!Fits(waterPos + dir * ring, out var candidate)) continue;
                    float low = previous, high = ring;
                    for (int step = 0; step < 5; step++)
                    {
                        float mid = (low + high) * .5f;
                        if (Fits(waterPos + dir * mid, out var closer)) { candidate = closer; high = mid; }
                        else low = mid;
                    }
                    if (high < distance) { best = candidate; distance = high; }
                }
                if (!float.IsPositiveInfinity(distance)) return best;
                previous = ring;
            }
            return best;
        }

        private static Vector2 ReadMoveInput(Keyboard kb)
        {
            if (kb == null) return Vector2.zero;
            float x = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
            float y = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);
            return new Vector2(x, y);
        }
    }
}
