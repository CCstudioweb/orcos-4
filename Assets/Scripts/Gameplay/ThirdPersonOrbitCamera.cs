using Orcos4.Characters;
using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Orcs Must Die! 3-style over-the-shoulder 3rd-person orbit camera with smooth shoulder offset,
    /// spherecast wall avoidance, Tab cursor lock toggle, Alt+Scroll zoom, and hit trauma shake.
    /// </summary>
    public class ThirdPersonOrbitCamera : MonoBehaviour
    {
        [Header("Target")]
        public Transform target;
        public float defaultPivotHeight = 1.48f;

        [Header("Over-the-Shoulder Framing")]
        public Vector3 shoulderOffset = new Vector3(0.62f, 0.14f, 0f);
        public float distance = 4.35f;
        public float minDistance = 2.4f;
        public float maxDistance = 7.5f;
        public float zoomSpeed = 0.65f;

        [Header("Look Controls")]
        public float mouseSensitivity = 0.16f;
        public float minPitch = -35f;
        public float maxPitch = 68f;
        public float followSmooth = 18f;

        [Header("Collision Avoidance")]
        public float collisionRadius = 0.28f;
        public float collisionBuffer = 0.14f;
        public LayerMask collisionMask = ~0;

        [Header("Cursor Lock")]
        public bool lockCursorOnStart = true;

        private float _yaw;
        private float _pitch = 14f;
        private float _currentDistance;
        private Vector3 _smoothedPivot;
        private bool _pivotInitialized;
        private bool _cursorLocked;
        private float _shakeTrauma;
        private float _recoilPitchOffset;
        private float _recoilFovOffset;
        private float _baseFov = 62f;
        private float _clearFraction = 1f;
        private readonly RaycastHit[] _hits = new RaycastHit[32];
        private Camera _camera;
        private HeroLocomotionController _locomotion;
        private SalouCoopManager _coop;

        public bool IsCursorLocked => _cursorLocked;

        private void Start()
        {
            _camera = GetComponent<Camera>();
            if (_camera != null) _baseFov = _camera.fieldOfView;
            _coop = FindAnyObjectByType<SalouCoopManager>();
            _currentDistance = distance;
            TryAutoFindTarget();

#if UNITY_WEBGL && !UNITY_EDITOR
            // Guarantee direct WebGL 2 backbuffer rendering (no stripped UberPost / SMAA / HDR offscreen blit failure)
            if (_camera != null)
            {
                _camera.allowHDR = false;
                _camera.allowMSAA = false;
                var ucd = _camera.GetComponent<UniversalAdditionalCameraData>();
                if (ucd != null)
                {
                    ucd.renderPostProcessing = false;
                    ucd.antialiasing = AntialiasingMode.None;
                }
            }
#endif

            if (target != null)
            {
                _yaw = target.eulerAngles.y;
                _smoothedPivot = ComputePivotPosition();
                _pivotInitialized = true;
            }
            else
            {
                Vector3 e = transform.eulerAngles;
                _yaw = e.y;
                _pitch = Mathf.Clamp(e.x > 180f ? e.x - 360f : e.x, minPitch, maxPitch);
            }

            bool startLocked = lockCursorOnStart && (_coop == null || !_coop.IsLobbyOpen);
#if UNITY_WEBGL && !UNITY_EDITOR
            // Browsers require a user click gesture before Pointer Lock succeeds.
            startLocked = false;
#endif
            SetCursorLocked(startLocked);
        }

        public void SetTarget(Transform newTarget, bool snapYawToTarget = false)
        {
            target = newTarget;
            _locomotion = target != null ? target.GetComponent<HeroLocomotionController>() : null;
            if (target == null) return;

            if (snapYawToTarget || !_pivotInitialized)
            {
                _yaw = target.eulerAngles.y;
                _smoothedPivot = ComputePivotPosition();
                _pivotInitialized = true;
            }
        }

        public void AddShake(float amount)
        {
            _shakeTrauma = Mathf.Clamp01(_shakeTrauma + amount);
        }

        public void AddRecoilKick(float kickDegrees = 1.6f, float fovPunch = 1.8f)
        {
            _recoilPitchOffset = Mathf.Clamp(_recoilPitchOffset + kickDegrees, -10f, 10f);
            _recoilFovOffset = Mathf.Clamp(_recoilFovOffset + fovPunch, -6f, 8f);
        }

        public void AddTouchLookDelta(Vector2 delta)
        {
            _yaw += delta.x * mouseSensitivity * 1.55f;
            _pitch = Mathf.Clamp(_pitch - delta.y * mouseSensitivity * 1.55f, minPitch, maxPitch);
        }

        public void SetCursorLocked(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        public Vector3 GetAimPoint(float maxRange, Transform ignoreRoot)
        {
            Ray ray = _camera != null
                ? _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
                : new Ray(transform.position, transform.forward);

            int count = Physics.RaycastNonAlloc(ray, _hits, maxRange, ~0, QueryTriggerInteraction.Ignore);
            // A saturated non-alloc buffer may omit the nearest hit in a crowded wave.
            var hits = _hits;
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(ray, maxRange, ~0, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            float bestDist = maxRange;
            Vector3 bestPoint = ray.origin + ray.direction * maxRange;

            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.collider == null) continue;
                if (ignoreRoot != null && h.collider.transform.IsChildOf(ignoreRoot)) continue;
                if (h.distance < 0.35f) continue;

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestPoint = h.point;
                }
            }

            return bestPoint;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private MobileTouchControls _touch;
#endif
        private void Update()
        {
            if (_coop == null) _coop = FindAnyObjectByType<SalouCoopManager>();
            if (_coop != null && _coop.GameplayInputBlocked)
            {
                if (_cursorLocked || Cursor.lockState == CursorLockMode.Locked)
                {
                    SetCursorLocked(false);
                }
                return;
            }

            // Sync with browser Pointer Lock state if Esc unlocked it outside Unity
            if (_cursorLocked && Cursor.lockState != CursorLockMode.Locked)
            {
                _cursorLocked = false;
                Cursor.visible = true;
            }

            var kb = Keyboard.current;
            var mouse = Mouse.current;

#if UNITY_WEBGL && !UNITY_EDITOR
            // In WebGL on desktop (non-touch), lock cursor on user canvas click when lobby is closed
            if (!_touch) _touch = FindAnyObjectByType<MobileTouchControls>();
            bool touchOverlay = _touch && _touch.IsTouchModeActive;
            bool hasTouch = touchOverlay || (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed);
            if (!_cursorLocked && !hasTouch && mouse != null && mouse.leftButton.wasPressedThisFrame
                && !PlaytestHUD.OverMenuButton(mouse.position.ReadValue()))
            {
                SetCursorLocked(true);
            }
#endif

            if (kb != null && kb.tabKey.wasPressedThisFrame)
            {
                SetCursorLocked(!_cursorLocked);
            }
            else if (kb != null && kb.escapeKey.wasPressedThisFrame && _cursorLocked)
            {
                SetCursorLocked(false);
            }

            // Zoom with Alt + Scroll (keeps plain Scroll free for Weapon Swap!) or [ / ] keys
            if (mouse != null && kb != null && kb.leftAltKey.isPressed)
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    distance = Mathf.Clamp(distance - Mathf.Sign(scrollY) * zoomSpeed, minDistance, maxDistance);
                }
            }
            if (kb != null)
            {
                if (kb.leftBracketKey.isPressed) distance = Mathf.Clamp(distance - 3.5f * Time.deltaTime, minDistance, maxDistance);
                if (kb.rightBracketKey.isPressed) distance = Mathf.Clamp(distance + 3.5f * Time.deltaTime, minDistance, maxDistance);
            }

            bool allowLook = _cursorLocked || (mouse != null && mouse.middleButton.isPressed);
            if (allowLook && mouse != null)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _yaw += delta.x * mouseSensitivity;
                _pitch = Mathf.Clamp(_pitch - delta.y * mouseSensitivity, minPitch, maxPitch);
            }

            if (_shakeTrauma > 0f)
            {
                _shakeTrauma = Mathf.Max(0f, _shakeTrauma - Time.deltaTime * 2.4f);
            }
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                TryAutoFindTarget();
                if (target == null) return;
            }

            float dt = Time.deltaTime;
            Vector3 desiredPivot = ComputePivotPosition();
            if (!_pivotInitialized || (desiredPivot - _smoothedPivot).sqrMagnitude > 9f)
            {
                _smoothedPivot = desiredPivot;
                _pivotInitialized = true;
            }
            else
            {
                _smoothedPivot = Vector3.Lerp(_smoothedPivot, desiredPivot, 1f - Mathf.Exp(-followSmooth * dt));
            }

            // Smooth exponential decay of tactile weapon recoil kick & FOV punch
            if (Mathf.Abs(_recoilPitchOffset) > 0.001f)
            {
                _recoilPitchOffset = Mathf.Lerp(_recoilPitchOffset, 0f, 1f - Mathf.Exp(-14f * dt));
                if (Mathf.Abs(_recoilPitchOffset) < 0.005f) _recoilPitchOffset = 0f;
            }
            if (Mathf.Abs(_recoilFovOffset) > 0.001f)
            {
                _recoilFovOffset = Mathf.Lerp(_recoilFovOffset, 0f, 1f - Mathf.Exp(-12f * dt));
                if (Mathf.Abs(_recoilFovOffset) < 0.005f) _recoilFovOffset = 0f;
            }
            if (_camera != null)
            {
                float targetFov = _baseFov + _recoilFovOffset;
                if (Mathf.Abs(_camera.fieldOfView - targetFov) > 0.005f)
                {
                    _camera.fieldOfView = targetFov;
                }
            }

            float effectivePitch = Mathf.Clamp(_pitch - _recoilPitchOffset, minPitch - 8f, maxPitch + 8f);
            Quaternion orbitRot = Quaternion.Euler(effectivePitch, _yaw, 0f);
            _currentDistance = Mathf.Lerp(_currentDistance, distance, 1f - Mathf.Exp(-15f * dt));
            Vector3 end = _smoothedPivot + orbitRot * (shoulderOffset - Vector3.forward * _currentDistance);

            // Include the shake in the sweep so a hit can't push the camera through a wall.
            if (_shakeTrauma > 0.001f)
            {
                float shake = _shakeTrauma * _shakeTrauma * 0.22f;
                end += orbitRot * new Vector3(
                    (Mathf.PerlinNoise(Time.time * 42f, 1.3f) - 0.5f) * 2f * shake,
                    (Mathf.PerlinNoise(2.7f, Time.time * 42f) - 0.5f) * 2f * shake,
                    0f
                );
            }

            // Sweep from the hero, not the offset shoulder. The shoulder itself can be behind a wall.
            Vector3 arm = end - desiredPivot;
            float length = arm.magnitude;
            float clear = length > 0.001f ? ClearArmFraction(desiredPivot, arm / length, length) : 1f;
            // Retract immediately and ease back out when leaving cover.
            _clearFraction = Mathf.Min(clear, Mathf.Lerp(_clearFraction, clear, 1f - Mathf.Exp(-10f * dt)));
            transform.SetPositionAndRotation(desiredPivot + arm * _clearFraction, orbitRot);
        }

        private float ClearArmFraction(Vector3 origin, Vector3 direction, float length)
        {
            int count = Physics.SphereCastNonAlloc(origin, collisionRadius, direction, _hits, length, collisionMask,
                QueryTriggerInteraction.Ignore);
            var hits = _hits;
            if (count == hits.Length)
            {
                hits = Physics.SphereCastAll(origin, collisionRadius, direction, length, collisionMask,
                    QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            float available = length;
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                var collider = h.collider;
                if (collider == null || collider.transform.IsChildOf(target)) continue;
                if (collider.GetComponentInParent<IDamageableEnemy>() != null) continue;
                if (collider.GetComponentInParent<MagicBoltProjectile>() != null) continue;
                available = Mathf.Min(available, Mathf.Max(0f, h.distance - collisionBuffer));
            }
            return available / length;
        }

        private Vector3 ComputePivotPosition()
        {
            float height = defaultPivotHeight;
            if (target != null)
            {
                if (_locomotion == null || _locomotion.transform != target)
                    _locomotion = target.GetComponent<HeroLocomotionController>();
                if (_locomotion != null && _locomotion.realHeightMeters > 0.5f)
                    height = _locomotion.realHeightMeters * 0.82f;
            }
            return target.position + Vector3.up * height;
        }

        private void TryAutoFindTarget()
        {
            HeroLocomotionController[] heroes = FindObjectsByType<HeroLocomotionController>();
            for (int i = 0; i < heroes.Length; i++)
            {
                if (heroes[i].isLocallyControlled)
                {
                    SetTarget(heroes[i].transform, !_pivotInitialized);
                    return;
                }
            }
        }
    }
}
