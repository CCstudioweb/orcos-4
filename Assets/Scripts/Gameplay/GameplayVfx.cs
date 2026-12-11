using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Self-cleaning animated procedural VFX piece (zero static mutable fields, URP-ready).
    /// </summary>
    public class GameplayVfxPiece : MonoBehaviour
    {
        public Vector3 velocity;
        public Vector3 angularVelocity;
        public float gravityScale = 0f;
        public float lifetime = 0.35f;
        public Vector3 startScale = Vector3.one;
        public Vector3 endScale = Vector3.zero;
        public Color baseColor = Color.cyan;
        public Material ownedMaterial;

        private float _age;
        private Renderer _renderer;

        private void Awake()
        {
            _renderer = GetComponent<Renderer>();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            if (_age >= lifetime)
            {
                Destroy(gameObject);
                return;
            }

            float t = Mathf.Clamp01(_age / lifetime);
            velocity.y -= 18f * gravityScale * dt;
            transform.position += velocity * dt;
            transform.Rotate(angularVelocity * dt, Space.Self);
            transform.localScale = Vector3.Lerp(startScale, endScale, t);

            if (ownedMaterial != null)
            {
                Color c = baseColor;
                c.a = Mathf.Clamp01(1f - t);
                if (ownedMaterial.HasProperty("_BaseColor")) ownedMaterial.SetColor("_BaseColor", c);
                if (ownedMaterial.HasProperty("_Color")) ownedMaterial.SetColor("_Color", c);
                if (ownedMaterial.HasProperty("_EmissionColor")) ownedMaterial.SetColor("_EmissionColor", c * (2.2f * (1f - t)));
            }
        }

        private void OnDestroy()
        {
            if (ownedMaterial != null)
            {
                Destroy(ownedMaterial);
            }
        }
    }

    /// <summary>
    /// Procedural stylized cartoon VFX spawner for melee slashes, magic impacts, AoE rings, and Salou harbor splashes.
    /// </summary>
    public static class GameplayVfx
    {
        private static Material CreateUnlitVfxMaterial(Color color, float emissionIntensity = 2.0f)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                            ?? Shader.Find("Universal Render Pipeline/Lit")
                            ?? Shader.Find("Sprites/Default");
            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * emissionIntensity);
            }
            return mat;
        }

        public static void SpawnImpactBurst(Vector3 position, Color primaryColor, Color secondaryColor, int count = 10, float speed = 6.5f)
        {
            for (int i = 0; i < count; i++)
            {
                var go = GameObject.CreatePrimitive(i % 2 == 0 ? PrimitiveType.Cube : PrimitiveType.Sphere);
                go.name = "Vfx_Spark";
                var col = go.GetComponent<Collider>();
                if (col != null) Object.Destroy(col);

                go.transform.position = position;
                Color c = (i % 3 == 0) ? secondaryColor : primaryColor;
                var mat = CreateUnlitVfxMaterial(c, 2.5f);
                go.GetComponent<Renderer>().sharedMaterial = mat;

                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.7f + 0.25f;
                dir.Normalize();

                var piece = go.AddComponent<GameplayVfxPiece>();
                piece.ownedMaterial = mat;
                piece.baseColor = c;
                piece.velocity = dir * Random.Range(speed * 0.55f, speed * 1.25f);
                piece.angularVelocity = Random.insideUnitSphere * 540f;
                piece.gravityScale = 0.65f;
                piece.lifetime = Random.Range(0.22f, 0.42f);
                float sz = Random.Range(0.10f, 0.22f);
                piece.startScale = new Vector3(sz, sz * 1.4f, sz);
                piece.endScale = Vector3.zero;
            }
        }

        public static void SpawnSlashArc(Vector3 origin, Vector3 forward, float radius, float arcDegrees, Color color, bool reverseSweep = false)
        {
            int segments = arcDegrees >= 300f ? 14 : 7;
            Vector3 flatFwd = Vector3.ProjectOnPlane(forward, Vector3.up);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            float startAngle = -arcDegrees * 0.5f;
            float step = arcDegrees / Mathf.Max(1, segments - 1);

            for (int i = 0; i < segments; i++)
            {
                float frac = i / (float)Mathf.Max(1, segments - 1);
                float angle = startAngle + step * (reverseSweep ? (segments - 1 - i) : i);
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * flatFwd;
                Vector3 pos = origin + dir * (radius * 0.72f);

                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Vfx_SlashSegment";
                var col = go.GetComponent<Collider>();
                if (col != null) Object.Destroy(col);

                go.transform.position = pos;
                go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

                Color segCol = Color.Lerp(color, Color.white, Mathf.Sin(frac * Mathf.PI) * 0.5f);
                var mat = CreateUnlitVfxMaterial(segCol, 2.8f);
                go.GetComponent<Renderer>().sharedMaterial = mat;

                var piece = go.AddComponent<GameplayVfxPiece>();
                piece.ownedMaterial = mat;
                piece.baseColor = segCol;
                piece.velocity = dir * (radius * 1.8f);
                piece.angularVelocity = Vector3.zero;
                piece.gravityScale = 0f;
                piece.lifetime = 0.16f + frac * 0.06f;
                float thickness = Mathf.Lerp(0.10f, 0.26f, Mathf.Sin(frac * Mathf.PI));
                piece.startScale = new Vector3(radius * 0.36f, 0.08f, thickness);
                piece.endScale = new Vector3(radius * 0.52f, 0.01f, 0.02f);
            }
        }

        public static void SpawnAoERing(Vector3 center, float radius, Color ringColor, Color sparkColor, float duration = 0.42f)
        {
            int ringSegments = 16;
            for (int i = 0; i < ringSegments; i++)
            {
                float angle = i * (360f / ringSegments);
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;

                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Vfx_AoERing";
                var col = go.GetComponent<Collider>();
                if (col != null) Object.Destroy(col);

                go.transform.position = center + dir * (radius * 0.18f) + Vector3.up * 0.15f;
                go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

                var mat = CreateUnlitVfxMaterial(ringColor, 3.0f);
                go.GetComponent<Renderer>().sharedMaterial = mat;

                var piece = go.AddComponent<GameplayVfxPiece>();
                piece.ownedMaterial = mat;
                piece.baseColor = ringColor;
                piece.velocity = dir * (radius / Mathf.Max(0.1f, duration) * 0.85f);
                piece.gravityScale = 0f;
                piece.lifetime = duration;
                piece.startScale = new Vector3(radius * 0.22f, 0.28f, 0.18f);
                piece.endScale = new Vector3(radius * 0.44f, 0.02f, 0.04f);
            }

            SpawnImpactBurst(center + Vector3.up * 0.4f, ringColor, sparkColor, 14, 9.5f);
        }

        public static void SpawnWaterSplash(Vector3 waterPosition)
        {
            Color foam = new Color(0.90f, 0.98f, 1.0f, 1f);
            Color sea = new Color(0.16f, 0.78f, 0.94f, 1f);

            // Expanding foam ring on Mediterranean Sea surface
            SpawnAoERing(waterPosition + Vector3.up * 0.08f, 3.4f, foam, sea, 0.55f);

            // High cartoon water plume droplets
            for (int i = 0; i < 16; i++)
            {
                var drop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                drop.name = "Vfx_WaterDrop";
                var col = drop.GetComponent<Collider>();
                if (col != null) Object.Destroy(col);

                drop.transform.position = waterPosition + Vector3.up * 0.2f;
                Color c = (i % 2 == 0) ? foam : sea;
                var mat = CreateUnlitVfxMaterial(c, 1.4f);
                drop.GetComponent<Renderer>().sharedMaterial = mat;

                Vector3 outDir = new Vector3(Random.Range(-1f, 1f), Random.Range(1.4f, 2.6f), Random.Range(-1f, 1f)).normalized;
                var piece = drop.AddComponent<GameplayVfxPiece>();
                piece.ownedMaterial = mat;
                piece.baseColor = c;
                piece.velocity = outDir * Random.Range(6.5f, 11.5f);
                piece.gravityScale = 1.15f;
                piece.lifetime = Random.Range(0.55f, 0.85f);
                float sz = Random.Range(0.24f, 0.48f);
                piece.startScale = Vector3.one * sz;
                piece.endScale = Vector3.zero;
            }
        }
    }
}
