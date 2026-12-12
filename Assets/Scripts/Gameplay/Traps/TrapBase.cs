using UnityEngine;

namespace Orcos4.Gameplay
{
    public enum TrapKind
    {
        Barricade,
        FloorSpikes,
        SpringFlip,
        Tar
    }

    /// <summary>
    /// Base class for all placeable Orcs Must Die! traps in Port de Salou.
    /// Supports gold cost, phase-aware sell refund (100% Prep / 50% x HP WaveActive),
    /// between-wave repairs, cooldown tracking, and player-placed vs pre-placed sample tracking.
    /// </summary>
    public abstract class TrapBase : MonoBehaviour
    {
        [Header("Trap Identity & Economy")]
        public string trapName = "Trampa";
        public TrapKind trapKind = TrapKind.FloorSpikes;
        public int goldCost = 150;
        public float cooldown = 3.0f;
        public float footprintRadius = 1.15f;
        public bool isSampleTrap = false;

        protected float CooldownTimer;
        private SalouWaveManager _cachedWaveManager;

        public virtual float HealthNormalized => 1f;

        public virtual void RepairBetweenWaves() { }

        public int SellRefundAmount
        {
            get
            {
                if (_cachedWaveManager == null)
                {
                    _cachedWaveManager = FindAnyObjectByType<SalouWaveManager>();
                }
                if (_cachedWaveManager == null || _cachedWaveManager.State == MatchState.Prep)
                {
                    return goldCost;
                }
                return Mathf.RoundToInt(goldCost * 0.50f * Mathf.Clamp01(HealthNormalized));
            }
        }
        public float CooldownRemaining => Mathf.Max(0f, CooldownTimer);
        public float CooldownNormalized => cooldown > 0.001f ? Mathf.Clamp01(CooldownTimer / cooldown) : 0f;
        public bool IsReady => CooldownTimer <= 0f;

        protected virtual void Update()
        {
            if (CooldownTimer > 0f)
            {
                CooldownTimer = Mathf.Max(0f, CooldownTimer - Time.deltaTime);
            }
        }

        public virtual void OnPlaced()
        {
            GameplayVfx.SpawnAoERing(transform.position, 1.5f, new Color(0.95f, 0.80f, 0.25f), Color.white, 0.28f);
        }

        public virtual int Sell()
        {
            int refund = SellRefundAmount;
            GameplayVfx.SpawnImpactBurst(transform.position + Vector3.up * 0.5f, new Color(1.0f, 0.84f, 0.22f), Color.white, 10, 6.0f);
            Destroy(gameObject);
            return refund;
        }
    }
}
