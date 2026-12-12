using System.Collections.Generic;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Stylized War Mage Arcane Staff:
    /// - LMB: Rapid glowing arcane energy bolts synchronized to a crisp 3-phase cast thrust & recoil
    ///   so bolts visibly launch from the crystal tip at cast apex (~0.08s wind-up).
    /// - RMB: Charged AoE Arcane-Frost Nova Blast synchronized to a high-channel raise & forward cast thrust
    ///   that damages, slows, and launches enemies skyward!
    /// </summary>
    public class MagicWeapon : WeaponBase
    {
        internal override bool AwaitingContact => _pendingBoltActive || _pendingBlastActive;
        protected override float SpecialRecovery => Mathf.Max(.26f, blastAnimDuration * .82f);

        [Header("Primary: Arcane Energy Bolt")]
        public float boltSpeed = 38f;
        public float boltDamage = 24f;
        public float boltKnockback = 7.2f;
        public float boltAnimDuration = 0.24f;
        [Range(0.04f, 0.14f)] public float boltCastWindupSeconds = 0.08f;

        [Header("Secondary: AoE Arcane-Frost Blast")]
        public float blastMaxRange = 24f;
        public float blastRadius = 5.4f;
        public float blastDamage = 52f;
        public float blastRadialKnockback = 10.5f;
        public float blastUpwardLaunch = 11.2f;
        public float frostSlowDuration = 3.5f;
        public float frostSlowMultiplier = 0.42f;
        public float blastAnimDuration = 0.44f;
        [Range(0.08f, 0.22f)] public float blastCastWindupSeconds = 0.14f;

        [Header("Sockets")]
        public Transform muzzleSocket;

        // Pending synchronized cast state (launches bolt / nova at exact visual staff apex)
        private bool _pendingBoltActive;
        private float _pendingBoltTimer;
        private Transform _pendingBoltOwner;
        private ThirdPersonOrbitCamera _pendingBoltOrbitCam;
        private Vector3 _pendingBoltAimPoint;

        private bool _pendingBlastActive;
        private float _pendingBlastTimer;
        private Transform _pendingBlastOwner;
        private ThirdPersonOrbitCamera _pendingBlastOrbitCam;
        private Vector3 _pendingBlastAimPoint;

        private void Awake()
        {
            if (string.IsNullOrEmpty(weaponDisplayName) || weaponDisplayName == "Starter Weapon")
            {
                weaponDisplayName = "Arcane Staff";
            }
            category = WeaponCategory.Magic;
            if (string.IsNullOrEmpty(primaryAbilityName) || primaryAbilityName == "Attack")
            {
                primaryAbilityName = "Arcane Bolt";
            }
            if (string.IsNullOrEmpty(secondaryAbilityName) || secondaryAbilityName == "Special")
            {
                secondaryAbilityName = "Frost Nova Blast";
            }
            if (primaryCooldown <= 0f || Mathf.Approximately(primaryCooldown, 0.35f)) primaryCooldown = 0.26f;
            if (secondaryCooldown <= 0f || secondaryCooldown < 4.5f) secondaryCooldown = 5.0f;
            if (secondaryManaCost <= 0f) secondaryManaCost = 35f;
            // Bolts cost mana so the staff can't be spammed forever: ~12 shots from full, then a short breather.
            if (primaryManaCost <= 0f) primaryManaCost = 8f;

            if (muzzleSocket == null)
            {
                muzzleSocket = FindChildByName(transform, "MuzzleSocket");
            }
        }

        private void OnDisable()
        {
            CancelPendingCasts();
            CancelProceduralMotion();
        }

        private void CancelPendingCasts()
        {
            _pendingBoltActive = false;
            _pendingBoltOwner = null;
            _pendingBoltOrbitCam = null;

            _pendingBlastActive = false;
            _pendingBlastOwner = null;
            _pendingBlastOrbitCam = null;
        }

        private Vector3 GetMuzzlePosition(Transform owner)
        {
            if (muzzleSocket != null) return muzzleSocket.position;
            return transform.position + transform.up * 1.05f;
        }

        protected override void Update()
        {
            base.Update();

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_pendingBoltActive)
            {
                _pendingBoltTimer -= dt;
                if (_pendingBoltTimer <= 0f)
                {
                    _pendingBoltActive = false;
                    Transform owner = _pendingBoltOwner;
                    ThirdPersonOrbitCamera cam = _pendingBoltOrbitCam;
                    Vector3 fallbackAim = _pendingBoltAimPoint;
                    _pendingBoltOwner = null;
                    _pendingBoltOrbitCam = null;
                    FireScheduledBolt(owner, fallbackAim, cam);
                }
            }

            if (_pendingBlastActive)
            {
                _pendingBlastTimer -= dt;
                if (_pendingBlastTimer <= 0f)
                {
                    _pendingBlastActive = false;
                    Transform owner = _pendingBlastOwner;
                    ThirdPersonOrbitCamera cam = _pendingBlastOrbitCam;
                    Vector3 fallbackAim = _pendingBlastAimPoint;
                    _pendingBlastOwner = null;
                    _pendingBlastOrbitCam = null;
                    ReleaseScheduledFrostBlast(owner, fallbackAim, cam);
                }
            }
        }

        protected override void OnPrimaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            _pendingBlastActive = false;
            _pendingBlastOwner = null;
            _pendingBlastOrbitCam = null;

            float animDuration = Mathf.Max(0.18f, boltAnimDuration);
            float castDelay = Mathf.Clamp(boltCastWindupSeconds, 0.04f, animDuration * 0.48f);
            float windupEnd = Mathf.Clamp(castDelay / animDuration, 0.20f, 0.45f);
            float strikeEnd = Mathf.Clamp(windupEnd + 0.25f, windupEnd + 0.14f, 0.78f);

            // Crisp 3-phase arcane bolt cast: brief charge pullback -> snappy forward thrust -> arcane recoil kick
            PlayProceduralThreePhase(
                windupPos: new Vector3(0.02f, -0.09f, -0.08f),
                windupEuler: new Vector3(-16f, 6f, -5f),
                strikePos: new Vector3(0f, 0.18f, 0.22f),
                strikeEuler: new Vector3(28f, -4f, 4f),
                followThroughPos: new Vector3(0f, 0.06f, -0.10f),
                followThroughEuler: new Vector3(-18f, 0f, 0f),
                duration: animDuration,
                windupEnd: windupEnd,
                strikeEnd: strikeEnd);

            _pendingBoltActive = true;
            _pendingBoltTimer = castDelay;
            _pendingBoltOwner = owner;
            _pendingBoltOrbitCam = orbitCam;
            _pendingBoltAimPoint = aimPoint;
        }

        private void FireScheduledBolt(Transform owner, Vector3 fallbackAimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            if (Feedback) Feedback.Release(this, false);
            Vector3 spawnPos = GetMuzzlePosition(owner);
            Vector3 liveAim = orbitCam != null ? orbitCam.GetAimPoint(80f, owner) : fallbackAimPoint;

            Vector3 shotDir = liveAim - spawnPos;
            if (shotDir.sqrMagnitude < 0.01f) shotDir = owner.forward;
            shotDir.Normalize();

            var combat = owner.GetComponent<HeroCombatAndLoadout>();
            float damageMult = combat != null
                ? combat.GetMagicDamageMultiplier() * combat.ConsumeNachoThirdHitMultiplier()
                : 1f;

            var bolt = GameplayVfx.RentArcaneBolt();
            bolt.transform.position = spawnPos;
            bolt.speed = boltSpeed;
            bolt.damage = boltDamage * damageMult;
            bolt.knockback = boltKnockback;
            bolt.Initialize(owner, shotDir, pooled: true);

            // Crisp crystal tip flash synchronized to projectile release
            GameplayVfx.SpawnImpactBurst(spawnPos, new Color(0.25f, 0.94f, 1.0f), new Color(1.0f, 0.85f, 0.30f), 6, 4.4f);

            if (orbitCam != null)
            {
                orbitCam.AddShake(0.08f);
                orbitCam.AddRecoilKick(1.35f, 1.45f);
            }
        }

        protected override void OnSecondaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            CancelPendingCasts();

            float animDuration = Mathf.Max(0.32f, blastAnimDuration);
            float castDelay = Mathf.Clamp(blastCastWindupSeconds, 0.08f, animDuration * 0.48f);
            float windupEnd = Mathf.Clamp(castDelay / animDuration, 0.22f, 0.45f);
            float strikeEnd = Mathf.Clamp(windupEnd + 0.26f, windupEnd + 0.14f, 0.78f);

            // High arcane raise -> decisive forward thrust/slam -> controlled recoil settle
            PlayProceduralThreePhase(
                windupPos: new Vector3(0.06f, 0.24f, -0.14f),
                windupEuler: new Vector3(-46f, 14f, -10f),
                strikePos: new Vector3(-0.02f, 0.34f, 0.30f),
                strikeEuler: new Vector3(44f, -10f, 8f),
                followThroughPos: new Vector3(0f, 0.14f, 0.08f),
                followThroughEuler: new Vector3(20f, -4f, 4f),
                duration: animDuration,
                windupEnd: windupEnd,
                strikeEnd: strikeEnd);

            // Subtle charge spark at the raised crystal tip during wind-up
            Color frost = new Color(0.32f, 0.92f, 1.0f);
            Color arcaneGold = new Color(0.85f, 0.68f, 1.0f);
            GameplayVfx.SpawnImpactBurst(GetMuzzlePosition(owner), frost, arcaneGold, 5, 3.8f);
            if (orbitCam != null) orbitCam.AddShake(0.06f);

            _pendingBlastActive = true;
            _pendingBlastTimer = castDelay;
            _pendingBlastOwner = owner;
            _pendingBlastOrbitCam = orbitCam;
            _pendingBlastAimPoint = aimPoint;
        }

        private void ReleaseScheduledFrostBlast(Transform owner, Vector3 fallbackAimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            if (Feedback) Feedback.Release(this, true);
            Vector3 muzzle = GetMuzzlePosition(owner);
            Vector3 liveAim = orbitCam != null ? orbitCam.GetAimPoint(80f, owner) : fallbackAimPoint;

            Vector3 toAim = liveAim - owner.position;
            Vector3 blastCenter = toAim.magnitude > blastMaxRange
                ? owner.position + toAim.normalized * blastMaxRange
                : liveAim;

            // Snap blast center down to pier/ground surface if aimed slightly in mid-air
            if (Physics.Raycast(blastCenter + Vector3.up * 3.0f, Vector3.down, out RaycastHit groundHit, 10.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!groundHit.collider.transform.IsChildOf(owner))
                {
                    blastCenter = groundHit.point;
                }
            }

            Color frost = new Color(0.32f, 0.92f, 1.0f);
            Color arcaneGold = new Color(0.85f, 0.68f, 1.0f);

            Vector3 waveDir = blastCenter - owner.position;
            waveDir.y = 0f;
            if (waveDir.sqrMagnitude < 0.01f) waveDir = owner.forward;
            waveDir.Normalize();

            // Muzzle discharge flash + arcane cast wave + dramatic AoE frost ring at target point
            GameplayVfx.SpawnImpactBurst(muzzle, frost, arcaneGold, 9, 5.5f);
            GameplayVfx.SpawnSlashArc(muzzle, waveDir, 2.4f, 100f, frost, reverseSweep: false);
            GameplayVfx.SpawnAoERing(blastCenter, blastRadius, frost, arcaneGold, 0.48f);

            int count = Query.Gather(blastCenter + Vector3.up * 0.8f, blastRadius, out var cols);
            var hitEnemies = new HashSet<IDamageableEnemy>();
            bool multResolved = false;
            float damageMult = 1f;
            for (int i = 0; i < count; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || !Query.Visible(owner, blastCenter + Vector3.up * .74f, enemy) || !hitEnemies.Add(enemy)) continue;

                if (!multResolved)
                {
                    multResolved = true;
                    var combat = owner.GetComponent<HeroCombatAndLoadout>();
                    if (combat != null)
                    {
                        damageMult = combat.GetMagicDamageMultiplier() * combat.ConsumeNachoThirdHitMultiplier();
                    }
                }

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
                enemy.TakeHit(blastDamage * damageMult, impulse, frostSlowDuration, frostSlowMultiplier, localAttack: true);
                GameplayVfx.SpawnImpactBurst(enemy.EnemyTransform.position + Vector3.up * 1.1f, frost, Color.white, 10, 8.5f);
            }

            if (orbitCam != null)
            {
                orbitCam.AddShake(hitEnemies.Count > 0 ? 0.44f : 0.22f);
                orbitCam.AddRecoilKick(hitEnemies.Count > 0 ? 2.4f : 1.7f, hitEnemies.Count > 0 ? 2.8f : 1.9f);
            }
        }

        private static Transform FindChildByName(Transform root, string targetName)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child.name == targetName) return child;
                Transform nested = FindChildByName(child, targetName);
                if (nested != null) return nested;
            }
            return null;
        }
    }
}
