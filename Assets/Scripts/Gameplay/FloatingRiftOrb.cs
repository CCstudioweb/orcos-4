using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Gently levitates and rotates the glowing blue arcane Rift orb high above
    /// La Terrassa del Nautic so it never obstructs terrace tables or chairs.
    /// </summary>
    public class FloatingRiftOrb : MonoBehaviour
    {
        public float hoverAmplitude = 0.22f;
        public float hoverFrequency = 1.65f;
        public float spinSpeedDeg = 38f;
        public Transform outerRing;
        public Transform innerRing;

        private Vector3 _baseLocalPos;
        private bool _initialized;

        private void OnEnable()
        {
            if (!_initialized)
            {
                _baseLocalPos = transform.localPosition;
                _initialized = true;
            }
        }

        private void Update()
        {
            if (!_initialized)
            {
                _baseLocalPos = transform.localPosition;
                _initialized = true;
            }

            float t = Time.time;
            float bob = Mathf.Sin(t * hoverFrequency) * hoverAmplitude;
            transform.localPosition = _baseLocalPos + new Vector3(0f, bob, 0f);
            transform.Rotate(Vector3.up, spinSpeedDeg * Time.deltaTime, Space.Self);

            if (outerRing != null)
            {
                outerRing.Rotate(new Vector3(18f, -44f, 12f) * Time.deltaTime, Space.Self);
            }
            if (innerRing != null)
            {
                innerRing.Rotate(new Vector3(-28f, 62f, -20f) * Time.deltaTime, Space.Self);
            }
        }
    }
}
