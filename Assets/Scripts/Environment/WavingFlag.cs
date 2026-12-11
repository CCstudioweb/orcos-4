using UnityEngine;

namespace Orcos4.Environment
{
    /// <summary>
    /// Animates a subdivided flag cloth mesh so it waves smoothly in the Mediterranean wind.
    /// Pinned at local X == 0 (the flagpole hoist edge) and ripples outward along negative X.
    /// </summary>
    [RequireComponent(typeof(MeshFilter))]
    public class WavingFlag : MonoBehaviour
    {
        [Header("Wind Wave Settings")]
        [SerializeField] private float waveSpeed = 5.4f;
        [SerializeField] private float waveFrequency = 4.2f;
        [SerializeField] private float waveAmplitude = 0.24f;
        [SerializeField] private float secondaryAmplitude = 0.085f;
        [SerializeField] private float phaseOffset = 0f;

        private Mesh runtimeMesh;
        private Vector3[] baseVertices;
        private Vector3[] displacedVertices;
        private float maxSpan = 1.9f;

        public void Configure(float phase, float speed = 4.2f, float amplitude = 0.16f)
        {
            phaseOffset = phase;
            waveSpeed = speed;
            waveAmplitude = amplitude;
        }

        private void Start()
        {
            var mf = GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;

            runtimeMesh = Instantiate(mf.sharedMesh);
            runtimeMesh.name = mf.sharedMesh.name + "_Runtime";
            mf.sharedMesh = runtimeMesh;

            baseVertices = runtimeMesh.vertices;
            displacedVertices = new Vector3[baseVertices.Length];

            float maxAbsX = 0.001f;
            for (int i = 0; i < baseVertices.Length; i++)
            {
                float ax = Mathf.Abs(baseVertices[i].x);
                if (ax > maxAbsX) maxAbsX = ax;
            }
            maxSpan = maxAbsX;
        }

        private void Update()
        {
            if (runtimeMesh == null || baseVertices == null) return;

            float t = Time.time * waveSpeed + phaseOffset;
            for (int i = 0; i < baseVertices.Length; i++)
            {
                Vector3 v = baseVertices[i];
                float distRatio = Mathf.Clamp01(Mathf.Abs(v.x) / maxSpan);
                // Smooth quadratic pin so hoist edge (distRatio == 0) stays anchored to the pole
                float pinWeight = distRatio * distRatio;

                float primary = Mathf.Sin(distRatio * waveFrequency - t + v.y * 0.75f) * waveAmplitude;
                float secondary = Mathf.Cos(distRatio * (waveFrequency * 2.1f) - t * 1.45f - v.y * 1.1f) * secondaryAmplitude;

                v.z = (primary + secondary) * pinWeight;
                v.y += Mathf.Sin(distRatio * 2.8f - t * 0.9f) * (waveAmplitude * 0.22f) * pinWeight;
                displacedVertices[i] = v;
            }

            runtimeMesh.vertices = displacedVertices;
            runtimeMesh.RecalculateNormals();
        }

        private void OnDestroy()
        {
            if (runtimeMesh != null)
            {
                Destroy(runtimeMesh);
                runtimeMesh = null;
            }
        }
    }
}
