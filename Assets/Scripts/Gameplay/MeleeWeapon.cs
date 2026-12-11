using System.Collections.Generic;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Stylized Runic Broadsword melee weapon:
    /// - LMB: Fast 3-hit wide-arc combo slash with forward knockback and cyan-gold spark bursts.
    /// - RMB: Heavy 360-degree Whirlwind Cleave with massive radial knockback to launch enemies into Port de Salou harbor!
    /// </summary>
    public class MeleeWeapon : WeaponBase
    {
        [Header("Primary: Wide-Arc Combo Slash")]
        public float slashRange = 3.7f;
        public float slashArcDegrees = 120f;
        public float slashDamage = 28f;
        public float slashKnockback = 9.5f;
        public float slashUpwardLift = 3.4f;

        [Header("Secondary: 360 Whirlwind Cleave")]
        public float whirlwindRadius = 4.6f;
        public float whirlwindDamage = 48f;
        public float whirlwindKnockback = 16.5f;
        public float whirlwindUpwardLift = 7.2f;

        [Header("Sockets")]
        public Transform tipSocket;

        private int _comboStep;
        private float _comboResetTimer;

        private void Awake()
        {
            weaponDisplayName = "Runic Broadsword";
            category = WeaponCategory.Melee;
            primaryAbilityName = "Runic Slash";
            secondaryAbilityName = "Whirlwind Cleave";
            primaryCooldown = 0.36f;
            secondaryCooldown = 2.4f;

            if (tipSocket == null)
            {
                tipSocket = transform.Find("TipSocket");
            }
        }

        protected override void Update()
        {
            base.Update();
            if (_comboResetTimer > 0f)
            {
                _comboResetTimer -= Time.deltaTime;
                if (_comboResetTimer <= 0f) _comboStep = 0;
            }
        }

        protected override void OnPrimaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            bool isFinisher = (_comboStep == 2);
            bool reverseSweep = (_comboStep == 1);
            _comboStep = (_comboStep + 1) % 3;
            _comboResetTimer = 1.1f;

            Vector3 origin = owner.position + Vector3.up * 1.15f;
            Vector3 attackDir = aimPoint - origin;
            attackDir.y = 0f;
            if (attackDir.sqrMagnitude < 0.001f) attackDir = owner.forward;
            attackDir.Normalize();

            // Snappy alternating weapon swing motion
            Vector3 swingEuler = isFinisher
                ? new Vector3(115f, 0f, 0f)
                : (reverseSweep ? new Vector3(55f, 95f, -45f) : new Vector3(55f, -95f, 45f));
            PlayProceduralSwing(new Vector3(0f, 0.06f, 0.24f), swingEuler, 0.24f, false);

            Color slashColor = isFinisher ? new Color(1.0f, 0.80f, 0.22f) : new Color(0.22f, 0.90f, 1.0f);
            GameplayVfx.SpawnSlashArc(origin, attackDir, slashRange, slashArcDegrees, slashColor, reverseSweep);

            float dmg = isFinisher ? slashDamage * 1.4f : slashDamage;
            float kb = isFinisher ? slashKnockback * 1.38f : slashKnockback;
            float lift = isFinisher ? slashUpwardLift * 1.45f : slashUpwardLift;

            int hits = ApplyConeHit(owner, origin, attackDir, slashRange, slashArcDegrees, dmg, kb, lift);
            if (orbitCam != null)
            {
                orbitCam.AddShake(hits > 0 ? (isFinisher ? 0.34f : 0.20f) : 0.06f);
            }
        }

        protected override void OnSecondaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            Vector3 origin = owner.position + Vector3.up * 1.05f;
            PlayProceduralSwing(new Vector3(0f, 0.12f, 0.28f), Vector3.zero, 0.38f, true);

            Color gold = new Color(1.0f, 0.82f, 0.22f);
            Color cyan = new Color(0.20f, 0.92f, 1.0f);
            GameplayVfx.SpawnSlashArc(origin, owner.forward, whirlwindRadius, 360f, gold, false);
            GameplayVfx.SpawnAoERing(owner.position, whirlwindRadius, cyan, gold, 0.40f);

            Collider[] cols = Physics.OverlapSphere(origin, whirlwindRadius, ~0, QueryTriggerInteraction.Ignore);
            var hitEnemies = new HashSet<IDamageableEnemy>();
            for (int i = 0; i < cols.Length; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || !hitEnemies.Add(enemy)) continue;

                Vector3 outward = enemy.EnemyTransform.position - owner.position;
                outward.y = 0f;
                if (outward.sqrMagnitude < 0.001f) outward = owner.forward;
                outward.Normalize();

                Vector3 impulse = outward * whirlwindKnockback + Vector3.up * whirlwindUpwardLift;
                enemy.TakeHit(whirlwindDamage, impulse);
                GameplayVfx.SpawnImpactBurst(enemy.EnemyTransform.position + Vector3.up * 1.0f, gold, cyan, 12, 8.5f);
            }

            if (orbitCam != null)
            {
                orbitCam.AddShake(hitEnemies.Count > 0 ? 0.48f : 0.24f);
            }
        }

        private int ApplyConeHit(Transform owner, Vector3 origin, Vector3 forward, float range, float arcDegrees, float damage, float knockback, float upwardLift)
        {
            Collider[] cols = Physics.OverlapSphere(origin, range, ~0, QueryTriggerInteraction.Ignore);
            var hitEnemies = new HashSet<IDamageableEnemy>();
            float minDot = Mathf.Cos(arcDegrees * 0.5f * Mathf.Deg2Rad);

            for (int i = 0; i < cols.Length; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || !hitEnemies.Add(enemy)) continue;

                Vector3 toEnemy = enemy.EnemyTransform.position - owner.position;
                toEnemy.y = 0f;
                float dist = toEnemy.magnitude;

                if (dist > 0.75f)
                {
                    Vector3 dirToEnemy = toEnemy / dist;
                    if (Vector3.Dot(forward, dirToEnemy) < minDot) continue;
                }

                Vector3 pushDir = toEnemy.sqrMagnitude > 0.01f ? Vector3.Slerp(forward, toEnemy.normalized, 0.4f).normalized : forward;
                Vector3 impulse = pushDir * knockback + Vector3.up * upwardLift;
                enemy.TakeHit(damage, impulse);

                Vector3 hitPoint = enemy.EnemyTransform.position + Vector3.up * 1.0f;
                GameplayVfx.SpawnImpactBurst(hitPoint, new Color(0.25f, 0.92f, 1.0f), new Color(1.0f, 0.85f, 0.25f), 10, 7.5f);
            }

            return hitEnemies.Count;
        }
    }
}
