using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// [6] Barricada (100 Oro): Chunky wood-and-iron spiked barrier (2.4m wide, 1.5m tall, 550 HP base; 688 HP with David).
    /// Funnels enemies smoothly around it into trap killboxes; enemies attack it if completely blocked!
    /// Automatically repairs to full HP between waves.
    /// </summary>
    public class BarricadeTrap : TrapBase
    {
        [Header("Barricade Stats")]
        public float maxHealth = 550f;

        private float _health;
        private bool _isDestroyed;
        private bool _passiveBonusApplied;
        private float _hitFlashTimer;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;

        public float Health => _health;
        public override float HealthNormalized => maxHealth > 0f ? Mathf.Clamp01(_health / maxHealth) : 0f;
        public bool IsDestroyed => _isDestroyed;

        private void Awake()
        {
            trapName = "Barricada";
            trapKind = TrapKind.Barricade;
            if (goldCost <= 0) goldCost = 100;
            cooldown = 0f;
            footprintRadius = 1.15f;

            // Upgrade legacy prefab default (300 HP) to 550 HP without overwriting higher custom values
            if (maxHealth < 550f)
            {
                maxHealth = 550f;
            }

            _health = maxHealth;
            _renderers = GetComponentsInChildren<Renderer>();
            _mpb = new MaterialPropertyBlock();
        }

        private void Start()
        {
            ApplyActiveHeroBarricadeBonus();
        }

        public override void OnPlaced()
        {
            ApplyActiveHeroBarricadeBonus();
            base.OnPlaced();
        }

        public override int Sell()
        {
            _isDestroyed = true;
            return base.Sell();
        }

        internal override void SetRemoteState(Orcos4.Multiplayer.CoopTrapSnapshot snapshot)
        {
            if (snapshot.maxHp <= 0f) return;
            _passiveBonusApplied = true;
            if (snapshot.hp < _health) _hitFlashTimer = .12f;
            maxHealth = snapshot.maxHp;
            _health = Mathf.Clamp(snapshot.hp, 0f, maxHealth);
        }

        public override void RepairBetweenWaves()
        {
            if (_isDestroyed) return;

            bool wasDamaged = _health < maxHealth - 0.5f;
            _health = maxHealth;
            _hitFlashTimer = 0f;
            UpdateFlash();

            if (wasDamaged)
            {
                GameplayVfx.SpawnImpactBurst(
                    transform.position + Vector3.up * 0.95f,
                    new Color(0.24f, 0.96f, 0.62f),
                    new Color(1.0f, 0.90f, 0.42f),
                    10,
                    5.2f);
                GameplayVfx.SpawnAoERing(
                    transform.position + Vector3.up * 0.08f,
                    1.6f,
                    new Color(0.24f, 0.96f, 0.62f),
                    new Color(1.0f, 0.90f, 0.42f),
                    0.32f);
            }
        }

        private void ApplyActiveHeroBarricadeBonus()
        {
            if (_passiveBonusApplied || isSampleTrap) return;

            HeroSquadSwitcher switcher = FindAnyObjectByType<HeroSquadSwitcher>();
            HeroCombatAndLoadout combat = switcher != null
                ? switcher.ActiveCombat
                : FindAnyObjectByType<HeroCombatAndLoadout>();
            if (combat == null) return;

            _passiveBonusApplied = true;
            float mult = combat.GetBarricadeHealthMultiplier();
            if (mult > 1.001f)
            {
                float ratio = maxHealth > 0.001f ? Mathf.Clamp01(_health / maxHealth) : 1f;
                maxHealth = Mathf.Round(maxHealth * mult);
                _health = maxHealth * ratio;
            }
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
