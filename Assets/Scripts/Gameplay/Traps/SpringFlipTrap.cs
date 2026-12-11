using System.Collections.Generic;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// [8] Trampa de Muelle (200 Oro): Glowing cyan floor flip-pad (2.4x2.4m) with animated spring plate
    /// that flings enemies upward & along the pad's forward arrow (rotate with V to launch straight into the Salou Sea!).
    /// </summary>
    public class SpringFlipTrap : TrapBase
    {
        [Header("Spring Flip Stats")]
        public float launchForwardSpeed = 18.0f;
        public float launchUpwardSpeed = 10.5f;
        public float launchDamage = 15f;
        public Vector3 detectHalfExtents = new Vector3(1.15f, 0.95f, 1.15f);
        public Transform flipPlatePivot;

        private float _flipAnimTimer;

        private void Awake()
        {
            trapName = "Muelle";
            trapKind = TrapKind.SpringFlip;
            goldCost = 200;
            cooldown = 4.2f;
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
            foreach (var enemy in enemies)
            {
                enemy.TakeHit(launchDamage, launchImpulse);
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
