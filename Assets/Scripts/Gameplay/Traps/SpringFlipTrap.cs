using System.Collections.Generic;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// [8] Trampa de Muelle (325 Oro): Glowing cyan floor flip-pad (2.4x2.4m) with animated spring plate
    /// that flings light/medium enemies upward & along the pad's forward arrow into the Salou Sea,
    /// while dealing 45 heavy-impact damage + horizontal stagger to Heavy Brutes & Bosses (no insta-drown!).
    /// </summary>
    public class SpringFlipTrap : TrapBase
    {
        [Header("Spring Flip Stats")]
        public float launchForwardSpeed = 18.0f;
        public float launchUpwardSpeed = 10.5f;
        public float launchDamage = 15f;
        public float heavyImpactDamage = 45f;
        public float heavyHorizontalStagger = 2.2f;
        public Vector3 detectHalfExtents = new Vector3(1.15f, 0.95f, 1.15f);
        public Transform flipPlatePivot;

        private float _flipAnimTimer;

        private void Awake()
        {
            trapName = "Muelle";
            trapKind = TrapKind.SpringFlip;
            // Upgrade legacy prefab defaults (goldCost 200 / cooldown 3.0 or 4.2) without clobbering custom values
            if (goldCost <= 0 || goldCost == 200) goldCost = 325;
            if (cooldown <= 0f || Mathf.Approximately(cooldown, 3.0f) || Mathf.Approximately(cooldown, 4.2f)) cooldown = 6.5f;
            if (heavyImpactDamage <= 0f) heavyImpactDamage = 45f;
            footprintRadius = 1.2f;

            if (flipPlatePivot == null)
            {
                flipPlatePivot = transform.Find("FlipPlatePivot");
            }
        }

        protected override void Update()
        {
            base.Update();

            float dt = Time.deltaTime;
            if (_flipAnimTimer > 0f && flipPlatePivot != null)
            {
                _flipAnimTimer = Mathf.Max(0f, _flipAnimTimer - dt);
                float pitch;
                if (_flipAnimTimer > 0.35f)
                {
                    pitch = -68f;
                }
                else
                {
                    pitch = Mathf.Lerp(0f, -68f, _flipAnimTimer / 0.35f);
                }
                flipPlatePivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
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
                TriggerSpring(enemies);
            }
        }

        private void TriggerSpring(HashSet<IDamageableEnemy> enemies)
        {
            CooldownTimer = cooldown;
            _flipAnimTimer = 0.65f;
            if (flipPlatePivot != null)
            {
                flipPlatePivot.localRotation = Quaternion.Euler(-68f, 0f, 0f);
            }

            Vector3 launchDir = transform.forward;
            launchDir.y = 0f;
            if (launchDir.sqrMagnitude < 0.001f) launchDir = Vector3.forward;
            launchDir.Normalize();

            Vector3 launchImpulse = launchDir * launchForwardSpeed + Vector3.up * launchUpwardSpeed;
            Vector3 heavyStaggerImpulse = launchDir * heavyHorizontalStagger;
            bool hitHeavyOrBoss = false;

            foreach (var enemy in enemies)
            {
                if (enemy.IsHeavy || enemy.IsBoss)
                {
                    // Brutes and Bosses are too heavy to launch into the sea — deal heavy impact damage + small horizontal stagger!
                    enemy.TakeHit(heavyImpactDamage, heavyStaggerImpulse);
                    hitHeavyOrBoss = true;
                }
                else
                {
                    enemy.TakeHit(launchDamage, launchImpulse);
                }
            }

            if (hitHeavyOrBoss)
            {
                GameplayVfx.SpawnImpactBurst(
                    transform.position + Vector3.up * 0.65f,
                    new Color(1.0f, 0.66f, 0.18f),
                    new Color(0.95f, 0.98f, 1.0f),
                    10,
                    5.5f);
            }

            GameplayVfx.SpawnAoERing(
                transform.position + Vector3.up * 0.15f,
                2.5f,
                new Color(0.18f, 0.94f, 1.0f),
                Color.white,
                0.35f);
        }
    }
}
