using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// [9] Alquitran (125 Oro): Bubbling dark tar floor tile (2.6x2.6m) that slows all enemies crossing it by 55%.
    /// </summary>
    public class TarTrap : TrapBase
    {
        [Header("Tar Trap Stats")]
        public float slowMultiplier = 0.45f; // 55% slow!
        public Vector3 detectHalfExtents = new Vector3(1.30f, 0.85f, 1.30f);
        public Transform bubblesGroup;

        private float _checkTimer;
        private float _bubblePhase;

        private void Awake()
        {
            trapName = "Alquitrán";
            trapKind = TrapKind.Tar;
            goldCost = 125;
            cooldown = 0f;
            footprintRadius = 1.25f;

            if (bubblesGroup == null)
            {
                bubblesGroup = transform.Find("BubblesGroup");
            }
        }

        protected override void Update()
        {
            base.Update();
            float dt = Time.deltaTime;

            if (bubblesGroup != null)
            {
                _bubblePhase += dt * 3.2f;
                float s = 1f + Mathf.Sin(_bubblePhase) * 0.12f;
                bubblesGroup.localScale = new Vector3(1f, s, 1f);
            }

            _checkTimer -= dt;
            if (_checkTimer > 0f) return;
            _checkTimer = 0.12f;

            Vector3 center = transform.position + Vector3.up * 0.55f;
            Collider[] cols = Physics.OverlapBox(center, detectHalfExtents, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < cols.Length; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy != null && !enemy.IsDead)
                {
                    enemy.ApplyContinuousSlow(slowMultiplier, 0.35f);
                }
            }
        }
    }
}
