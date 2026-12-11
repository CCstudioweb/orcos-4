using UnityEngine;

namespace Orcos4.Environment
{
    // Moored vessels only. The boarding gangway and dry-dock craft stay fixed.
    [DisallowMultipleComponent]
    public sealed class MooredVessel : MonoBehaviour
    {
        private Vector3 origin;
        private Quaternion orientation;
        private bool initialized;

        private void OnEnable()
        {
            origin = transform.position;
            orientation = transform.rotation;
            initialized = true;
        }

        private void OnDisable()
        {
            if (initialized) transform.SetPositionAndRotation(origin, orientation);
        }

        private void LateUpdate()
        {
            // Derivatives of the three wave components in SalouCartoonWater.
            // Damping keeps the moored hull from following every small ripple.
            float t = Time.time * .62f;
            float a = origin.x * .19f + origin.z * .14f + t * 1.9f;
            float b = origin.x * .11f - origin.z * .23f + t * 1.4f;
            float c = (origin.x - origin.z) * .31f + t * 2.3f;
            float h = .039f * (Mathf.Sin(a) + Mathf.Cos(b) + .35f * Mathf.Sin(c));
            float dx = .032f * (.19f * Mathf.Cos(a) - .11f * Mathf.Sin(b) + .1085f * Mathf.Cos(c));
            float dz = .032f * (.14f * Mathf.Cos(a) + .23f * Mathf.Sin(b) - .1085f * Mathf.Cos(c));
            var tilt = Quaternion.FromToRotation(Vector3.up, new Vector3(-dx, 1, -dz));
            transform.SetPositionAndRotation(origin + Vector3.up * h, tilt * orientation);
        }
    }
}
