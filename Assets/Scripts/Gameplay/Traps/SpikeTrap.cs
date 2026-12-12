using System.Collections.Generic;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// [7] Trampa de Pinchos (150 Oro): Steel floor grate (2.4x2.4m) with 16 animated metallic spikes
    /// that shoot upward on trigger (75 AoE damage + spark burst, 2.0s cooldown).
    /// </summary>
    public class SpikeTrap : TrapBase
    {
        [Header("Spike Trap Stats")]
        public float damage = 75f;
        public Vector3 detectHalfExtents = new Vector3(1.15f, 0.95f, 1.15f);
        public Transform spikesGroup;
        public float retractedY = -0.32f;
        public float extendedY = 0.24f;

        private float _animTimer;

        private void Awake()
        {
            trapName = "Pinchos";
            trapKind = TrapKind.FloorSpikes;
            if (goldCost <= 0) goldCost = 150;
            // Upgrade legacy prefab defaults (cooldown 3.0s / damage 60) without clobbering custom Inspector values
            if (cooldown <= 0f || Mathf.Approximately(cooldown, 3.0f)) cooldown = 2.0f;
            if (damage <= 0f || Mathf.Approximately(damage, 60f)) damage = 75f;
            footprintRadius = 1.2f;

            if (spikesGroup == null)
            {
                spikesGroup = transform.Find("SpikesGroup");
            }
            SetSpikesHeight(retractedY);
        }

        protected override void Update()
        {
            base.Update();

            float dt = Time.deltaTime;
            if (_animTimer > 0f)
            {
                _animTimer = Mathf.Max(0f, _animTimer - dt);
                float y = _animTimer > 0.22f
                    ? extendedY
                    : Mathf.Lerp(retractedY, extendedY, _animTimer / 0.22f);
                SetSpikesHeight(y);
            }

            if (!IsReady) return;

            Vector3 center = transform.position + Vector3.up * 0.65f;
            Collider[] cols = Physics.OverlapBox(center, detectHalfExtents, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            var enemies = new HashSet<IDamageableEnemy>();
            for (int i = 0; i < cols.Length; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy != null && !enemy.IsDead)
                {
                    enemies.Add(enemy);
                }
            }

            if (enemies.Count > 0)
            {
                TriggerSpikes(enemies);
            }
        }

        private void TriggerSpikes(HashSet<IDamageableEnemy> enemies)
        {
            CooldownTimer = cooldown;
            _animTimer = 0.55f;
            SetSpikesHeight(extendedY);

            foreach (var enemy in enemies)
            {
                enemy.TakeHit(damage, Vector3.up * 1.5f);
            }

            GameplayVfx.SpawnImpactBurst(
                transform.position + Vector3.up * 0.45f,
                new Color(0.92f, 0.96f, 1.0f),
                new Color(1.0f, 0.68f, 0.22f),
                12,
                6.5f);
        }

        private void SetSpikesHeight(float localY)
        {
            if (spikesGroup == null) return;
            Vector3 p = spikesGroup.localPosition;
            p.y = localY;
            spikesGroup.localPosition = p;
        }
    }
}
