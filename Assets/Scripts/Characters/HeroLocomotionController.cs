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

        [Header("Harbor Safety")]
        public float waterRescueY = -0.35f;

        [Header("Control")]
        public bool isLocallyControlled = false;

        private CharacterController _cc;
        private Animator _animator;
        private Vector3 _velocity;
        private Vector3 _lastHorizontalMove;
        private Vector3 _lastSafeGroundPos;
        private bool _hasSafeGround;

        private float _coyoteTimer;
        private float _jumpBufferTimer;
        private float _dashTimer;
        private float _dashCooldownTimer;
        private Vector3 _dashDirection;

        private float _aimOverrideTimer;
        private Vector3 _aimOverrideDir;

        // Instance-level Animator hashes & availability flags (avoids static field warnings & missing-param spam)
        private int _speedHash;
        private int _isGroundedHash;
        private int _verticalVelHash;
        private int _triggerJumpHash;
        private int _triggerDashHash;
        private int _triggerMeleeHash;
        private int _triggerAttackHash;
        private int _triggerThrustHash;
        private int _triggerRangedHash;
        private int _isChannelingHash;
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
        private float _smoothedAnimSpeed;
        private int _overrideNextThrustAsMeleeFrame = -1;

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
            _lastSafeGroundPos = transform.position;
            _hasSafeGround = true;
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
            _triggerRangedHash = Animator.StringToHash("TriggerRanged");
            _isChannelingHash = Animator.StringToHash("IsChanneling");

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
                else if (p.nameHash == _triggerRangedHash && p.type == AnimatorControllerParameterType.Trigger) _hasRangedTrigger = true;
                else if (p.nameHash == _isChannelingHash && p.type == AnimatorControllerParameterType.Bool) _hasChannelingParam = true;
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
            if (_animator == null) return;
            if (_hasThrustTrigger) _animator.ResetTrigger(_triggerThrustHash);
            if (_hasMeleeTrigger)
            {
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
                TriggerMeleeAnim();
                return;
            }

            if (_animator != null && _hasThrustTrigger)
            {
                if (_hasMeleeTrigger) _animator.ResetTrigger(_triggerMeleeHash);
                if (_hasAttackTrigger) _animator.ResetTrigger(_triggerAttackHash);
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

        public void TriggerRangedAnim()
        {
            if (_animator != null && _hasRangedTrigger)
            {
                _animator.SetTrigger(_triggerRangedHash);
            }
        }

        private void Update()
        {
            if (!isLocallyControlled || _cc == null || !_cc.enabled) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            var coop = FindAnyObjectByType<SalouCoopManager>();
            bool lobbyOpen = coop != null && coop.IsLobbyOpen;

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
                if (transform.position.y > 0.65f)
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

            // Rescue hero if they leap off the Salou pier into the Mediterranean Sea
            if (transform.position.y < waterRescueY && _hasSafeGround)
            {
                _cc.enabled = false;
                transform.position = _lastSafeGroundPos + Vector3.up * 0.5f;
                _velocity = Vector3.zero;
                _lastHorizontalMove = Vector3.zero;
                actualTravel = Vector3.zero;
                _dashTimer = _jumpBufferTimer = _coyoteTimer = _smoothedAnimSpeed = 0f;
                _cc.enabled = true;
            }

            // Drive Animator cleanly with smooth damped 0..1 locomotion blend (Idle -> Walk -> Jog -> Sprint) + 3-stage Jump + Roll
            if (_animator != null)
            {
                if (_hasSpeedParam)
                {
                    // Drive footsteps from real displacement, including wall slides and blocked movement.
                    float horizSpeed = actualTravel.magnitude / dt;
                    float maxSprintSpeed = Mathf.Max(0.1f, moveSpeed * sprintMultiplier);
                    float targetNorm = Mathf.Clamp01(horizSpeed / maxSprintSpeed);
                    _smoothedAnimSpeed = Mathf.Lerp(_smoothedAnimSpeed, targetNorm, 1f - Mathf.Exp(-(targetNorm < _smoothedAnimSpeed ? 23f : 16f) * dt));
                    if (_smoothedAnimSpeed < 0.015f && targetNorm < 0.01f) _smoothedAnimSpeed = 0f;
                    _animator.SetFloat(_speedHash, _smoothedAnimSpeed);
                }

                if (_hasGroundedParam)
                {
                    _animator.SetBool(_isGroundedHash, _cc.isGrounded);
                }

                if (_hasVerticalVelParam)
                {
                    _animator.SetFloat(_verticalVelHash, _velocity.y);
                }
            }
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
