using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// [6] Barricada (100 Oro): Chunky wood-and-iron spiked barrier (2.4m wide, 1.5m tall, 300 HP).
    /// Funnels enemies smoothly around it into trap killboxes; enemies attack it if completely blocked!
    /// </summary>
    public class BarricadeTrap : TrapBase
    {
        [Header("Barricade Stats")]
        public float maxHealth = 300f;

        private float _health;
        private bool _isDestroyed;
        private float _hitFlashTimer;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;

        public float Health => _health;
        public float HealthNormalized => maxHealth > 0.001f ? Mathf.Clamp01(_health / maxHealth) : 0f;
        public bool IsDestroyed => _isDestroyed;

        private void Awake()
        {
            trapName = "Barricada";
            trapKind = TrapKind.Barricade;
            goldCost = 100;
            cooldown = 0f;
            footprintRadius = 1.15f;

            _health = maxHealth;
            _renderers = GetComponentsInChildren<Renderer>();
            _mpb = new MaterialPropertyBlock();
        }

        public void TakeDamage(float damage)
        {
            if (_isDestroyed) return;

            _health = Mathf.Max(0f, _health - damage);
            _hitFlashTimer = 0.16f;
            UpdateFlash();

            GameplayVfx.SpawnImpactBurst(transform.position + Vector3.up * 0.85f, new Color(0.75f, 0.48f, 0.22f), new Color(1.0f, 0.72f, 0.24f), 6, 4.5f);

            if (_health <= 0f)
            {
                _isDestroyed = true;
                var pathfinder = FindAnyObjectByType<SalouPortPathfinder>();
                if (pathfinder != null)
                {
                    pathfinder.RefreshBarricadesAndRoutes(true, this);
                }
                GameplayVfx.SpawnImpactBurst(transform.position + Vector3.up * 0.8f, new Color(0.60f, 0.36f, 0.16f), new Color(0.85f, 0.85f, 0.90f), 16, 7.5f);
                Destroy(gameObject);
            }
        }

        protected override void Update()
        {
            base.Update();
            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer = Mathf.Max(0f, _hitFlashTimer - Time.deltaTime);
                if (_hitFlashTimer <= 0f) UpdateFlash();
            }
        }

        private void UpdateFlash()
        {
            if (_renderers == null || _mpb == null) return;
            bool flash = _hitFlashTimer > 0f;
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null) continue;
                if (!flash)
                {
                    r.SetPropertyBlock(null);
                }
                else
                {
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor("_BaseColor", new Color(1.0f, 0.36f, 0.28f, 1f));
                    _mpb.SetColor("_Color", new Color(1.0f, 0.36f, 0.28f, 1f));
                    r.SetPropertyBlock(_mpb);
                }
            }
        }
    }
}
