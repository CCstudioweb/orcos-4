using System.Collections.Generic;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Fast stylized glowing arcane bolt fired by MagicWeapon toward the camera crosshair.
    /// Uses swept spherecast collision so bolts never tunnel through enemies or harbor geometry.
    /// </summary>
    public class MagicBoltProjectile : MonoBehaviour
    {
        public float speed = 38f;
        public float damage = 24f;
        public float splashRadius = 1.9f;
        public float knockback = 7.0f;
        public float upwardLift = 3.2f;
        public float maxLifetime = 3.0f;
        public float hitRadius = 0.24f;

        private Transform _ownerRoot;
        private Vector3 _direction;
        private float _age;
        private Material _coreMat;
        private Material _trailMat;

        public void Initialize(Transform ownerRoot, Vector3 direction)
        {
            _ownerRoot = ownerRoot;
            _direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
            transform.rotation = Quaternion.LookRotation(_direction, Vector3.up);
            BuildVisuals();
        }

        private void BuildVisuals()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit")
                           ?? Shader.Find("Universal Render Pipeline/Lit")
                           ?? Shader.Find("Sprites/Default");

            var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "BoltCore";
            var col = orb.GetComponent<Collider>();
            if (col != null) Destroy(col);
            orb.transform.SetParent(transform, false);
            orb.transform.localScale = new Vector3(0.24f, 0.24f, 0.42f);

            _coreMat = new Material(unlit);
            Color cyan = new Color(0.22f, 0.95f, 1.0f, 1f);
            if (_coreMat.HasProperty("_BaseColor")) _coreMat.SetColor("_BaseColor", cyan);
            if (_coreMat.HasProperty("_Color")) _coreMat.SetColor("_Color", cyan);
            if (_coreMat.HasProperty("_EmissionColor"))
            {
                _coreMat.EnableKeyword("_EMISSION");
                _coreMat.SetColor("_EmissionColor", cyan * 3.5f);
            }
            orb.GetComponent<Renderer>().sharedMaterial = _coreMat;

            var trail = gameObject.AddComponent<TrailRenderer>();
            trail.time = 0.16f;
            trail.startWidth = 0.22f;
            trail.endWidth = 0.01f;
            trail.minVertexDistance = 0.05f;
            _trailMat = new Material(unlit);
            if (_trailMat.HasProperty("_BaseColor")) _trailMat.SetColor("_BaseColor", new Color(0.35f, 0.85f, 1.0f, 0.85f));
            if (_trailMat.HasProperty("_Color")) _trailMat.SetColor("_Color", new Color(0.35f, 0.85f, 1.0f, 0.85f));
            trail.sharedMaterial = _trailMat;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            if (_age >= maxLifetime)
            {
                Destroy(gameObject);
                return;
            }

            float stepDist = speed * dt;
            Vector3 pos = transform.position;

            RaycastHit[] hits = Physics.SphereCastAll(pos, hitRadius, _direction, stepDist, ~0, QueryTriggerInteraction.Ignore);
            float nearestDist = float.MaxValue;
            RaycastHit nearestHit = default;
            bool foundHit = false;

            for (int i = 0; i < hits.Length; i++)
            {
                var h = hits[i];
                if (h.collider == null) continue;
                if (_ownerRoot != null && h.collider.transform.IsChildOf(_ownerRoot)) continue;
                if (h.collider.GetComponentInParent<MagicBoltProjectile>() != null) continue;

                if (h.distance < nearestDist)
                {
                    nearestDist = h.distance;
                    nearestHit = h;
                    foundHit = true;
                }
            }

            if (foundHit)
            {
                ExplodeAt(nearestHit.point, nearestHit.collider);
                return;
            }

            transform.position = pos + _direction * stepDist;
        }

        private void ExplodeAt(Vector3 point, Collider directCollider)
        {
            Color cyan = new Color(0.20f, 0.92f, 1.0f);
            Color gold = new Color(1.0f, 0.85f, 0.28f);
            GameplayVfx.SpawnImpactBurst(point, cyan, gold, 11, 7.5f);

            var hitEnemies = new HashSet<IDamageableEnemy>();

            var directEnemy = directCollider != null ? directCollider.GetComponentInParent<IDamageableEnemy>() : null;
            if (directEnemy != null && !directEnemy.IsDead && hitEnemies.Add(directEnemy))
            {
                Vector3 push = new Vector3(_direction.x, 0f, _direction.z).normalized;
                if (push.sqrMagnitude < 0.001f) push = Vector3.forward;
                directEnemy.TakeHit(damage, push * knockback + Vector3.up * upwardLift);
            }

            Collider[] splashCols = Physics.OverlapSphere(point, splashRadius, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < splashCols.Length; i++)
            {
                var enemy = splashCols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || !hitEnemies.Add(enemy)) continue;

                Vector3 outDir = enemy.EnemyTransform.position - point;
                outDir.y = 0f;
                if (outDir.sqrMagnitude < 0.001f) outDir = _direction;
                outDir.Normalize();
                enemy.TakeHit(damage * 0.65f, outDir * (knockback * 0.8f) + Vector3.up * (upwardLift * 0.8f));
            }

            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_coreMat != null) Destroy(_coreMat);
            if (_trailMat != null) Destroy(_trailMat);
        }
    }
}
