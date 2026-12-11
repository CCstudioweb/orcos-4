using Orcos4.Characters;
using UnityEngine;
using UnityEngine.InputSystem;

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

        public bool IsCursorLocked => _cursorLocked;

        private void Start()
        {
            _currentDistance = distance;
            TryAutoFindTarget();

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

            SetCursorLocked(lockCursorOnStart);
        }

        public void SetTarget(Transform newTarget, bool snapYawToTarget = false)
        {
            target = newTarget;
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

        public void SetCursorLocked(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        public Vector3 GetAimPoint(float maxRange, Transform ignoreRoot)
        {
            var cam = GetComponent<Camera>();
            Ray ray = cam != null
                ? cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
                : new Ray(transform.position, transform.forward);

            RaycastHit[] hits = Physics.RaycastAll(ray, maxRange, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = maxRange;
            Vector3 bestPoint = ray.origin + ray.direction * maxRange;

            for (int i = 0; i < hits.Length; i++)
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

        private void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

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
            if (!_pivotInitialized)
            {
                _smoothedPivot = desiredPivot;
                _pivotInitialized = true;
            }
            else
            {
                _smoothedPivot = Vector3.Lerp(_smoothedPivot, desiredPivot, 1f - Mathf.Exp(-followSmooth * dt));
            }

            Quaternion orbitRot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 shoulderWorldOffset = orbitRot * shoulderOffset;
            Vector3 anchor = _smoothedPivot + shoulderWorldOffset;
            Vector3 desiredDir = -(orbitRot * Vector3.forward);

            float resolvedDist = distance;
            RaycastHit[] hits = Physics.SphereCastAll(anchor, collisionRadius, desiredDir, distance, collisionMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                var h = hits[i];
                if (h.collider == null) continue;
                if (h.collider.transform.IsChildOf(target)) continue;
                if (h.collider.GetComponentInParent<IDamageableEnemy>() != null) continue;
                if (h.collider.GetComponentInParent<MagicBoltProjectile>() != null) continue;

                float hitDist = Mathf.Max(0.75f, h.distance - collisionBuffer);
                if (hitDist < resolvedDist) resolvedDist = hitDist;
            }

            _currentDistance = Mathf.Lerp(_currentDistance, resolvedDist, 1f - Mathf.Exp(-20f * dt));
            Vector3 finalPos = anchor + desiredDir * _currentDistance;

            // Trauma shake
            if (_shakeTrauma > 0.001f)
            {
                float shake = _shakeTrauma * _shakeTrauma * 0.22f;
                finalPos += new Vector3(
                    (Mathf.PerlinNoise(Time.time * 42f, 1.3f) - 0.5f) * 2f * shake,
                    (Mathf.PerlinNoise(2.7f, Time.time * 42f) - 0.5f) * 2f * shake,
                    0f
                );
            }

            transform.position = finalPos;
            transform.rotation = orbitRot;
        }

        private Vector3 ComputePivotPosition()
        {
            float height = defaultPivotHeight;
            if (target != null)
            {
                var loco = target.GetComponent<HeroLocomotionController>();
                if (loco != null && loco.realHeightMeters > 0.5f)
                {
                    height = loco.realHeightMeters * 0.82f;
                }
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
