using System.Collections.Generic;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Stylized War Mage Arcane Staff:
    /// - LMB: Rapid glowing arcane energy bolts fired straight toward the screen-center crosshair aim point.
    /// - RMB: Charged AoE Arcane-Frost Blast at the crosshair aim point that damages, slows, and launches enemies skyward!
    /// </summary>
    public class MagicWeapon : WeaponBase
    {
        [Header("Primary: Arcane Energy Bolt")]
        public float boltSpeed = 38f;
        public float boltDamage = 24f;
        public float boltKnockback = 7.2f;

        [Header("Secondary: AoE Arcane-Frost Blast")]
        public float blastMaxRange = 24f;
        public float blastRadius = 5.4f;
        public float blastDamage = 52f;
        public float blastRadialKnockback = 10.5f;
        public float blastUpwardLaunch = 11.2f;
        public float frostSlowDuration = 3.5f;
        public float frostSlowMultiplier = 0.42f;

        [Header("Sockets")]
        public Transform muzzleSocket;

        private void Awake()
        {
            weaponDisplayName = "Arcane Staff";
            category = WeaponCategory.Magic;
            primaryAbilityName = "Arcane Bolt";
            secondaryAbilityName = "Frost Nova Blast";
            primaryCooldown = 0.26f;
            secondaryCooldown = 3.2f;

            if (muzzleSocket == null)
            {
                muzzleSocket = transform.Find("MuzzleSocket");
            }
        }

        private Vector3 GetMuzzlePosition(Transform owner)
        {
            if (muzzleSocket != null) return muzzleSocket.position;
            return transform.position + transform.up * 1.05f;
        }

        protected override void OnPrimaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            Vector3 spawnPos = GetMuzzlePosition(owner);
            Vector3 shotDir = aimPoint - spawnPos;
            if (shotDir.sqrMagnitude < 0.01f) shotDir = owner.forward;
            shotDir.Normalize();

            var boltGo = new GameObject("ArcaneBolt_Projectile");
            boltGo.transform.position = spawnPos;
            var bolt = boltGo.AddComponent<MagicBoltProjectile>();
            bolt.speed = boltSpeed;
            bolt.damage = boltDamage;
            bolt.knockback = boltKnockback;
            bolt.Initialize(owner, shotDir);

            // Crisp staff recoil + muzzle spark
            PlayProceduralSwing(new Vector3(0f, 0.05f, -0.14f), new Vector3(-24f, 0f, 0f), 0.16f, false);
            GameplayVfx.SpawnImpactBurst(spawnPos, new Color(0.25f, 0.94f, 1.0f), new Color(1.0f, 0.85f, 0.30f), 5, 4.0f);

            if (orbitCam != null) orbitCam.AddShake(0.07f);
        }

        protected override void OnSecondaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            Vector3 muzzle = GetMuzzlePosition(owner);
            Vector3 toAim = aimPoint - owner.position;
            Vector3 blastCenter = toAim.magnitude > blastMaxRange
                ? owner.position + toAim.normalized * blastMaxRange
                : aimPoint;

            // Snap blast center down to pier/ground surface if aimed slightly in mid-air
            if (Physics.Raycast(blastCenter + Vector3.up * 3.0f, Vector3.down, out RaycastHit groundHit, 10.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!groundHit.collider.transform.IsChildOf(owner))
                {
                    blastCenter = groundHit.point;
                }
            }

            PlayProceduralSwing(new Vector3(0f, 0.24f, 0.16f), new Vector3(-42f, 0f, 0f), 0.34f, false);

            Color frost = new Color(0.32f, 0.92f, 1.0f);
            Color arcaneGold = new Color(0.85f, 0.68f, 1.0f);

            // Muzzle cast flash + dramatic AoE ring at target point
            GameplayVfx.SpawnImpactBurst(muzzle, frost, arcaneGold, 8, 5.0f);
            GameplayVfx.SpawnAoERing(blastCenter, blastRadius, frost, arcaneGold, 0.48f);

            Collider[] cols = Physics.OverlapSphere(blastCenter + Vector3.up * 0.8f, blastRadius, ~0, QueryTriggerInteraction.Ignore);
            var hitEnemies = new HashSet<IDamageableEnemy>();
            for (int i = 0; i < cols.Length; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || !hitEnemies.Add(enemy)) continue;

                Vector3 radial = enemy.EnemyTransform.position - blastCenter;
                radial.y = 0f;
                if (radial.sqrMagnitude < 0.01f)
                {
                    radial = enemy.EnemyTransform.position - owner.position;
                    radial.y = 0f;
                }
                if (radial.sqrMagnitude < 0.01f) radial = owner.forward;
                radial.Normalize();

                Vector3 impulse = radial * blastRadialKnockback + Vector3.up * blastUpwardLaunch;
                enemy.TakeHit(blastDamage, impulse, frostSlowDuration, frostSlowMultiplier);
                GameplayVfx.SpawnImpactBurst(enemy.EnemyTransform.position + Vector3.up * 1.1f, frost, Color.white, 10, 8.5f);
            }

            if (orbitCam != null)
            {
                orbitCam.AddShake(hitEnemies.Count > 0 ? 0.44f : 0.22f);
            }
        }
    }
}
