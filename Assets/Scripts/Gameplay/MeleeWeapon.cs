using System.Collections.Generic;
using Orcos4.Characters;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Stylized Runic Broadsword melee weapon:
    /// - LMB: Snappy alternating 2-hit combo (Hit 1: Left->Right Runic Slash, Hit 2: Diagonal Cleave/Thrust)
    ///   driven by 3-phase weapon animation with scheduled impact windows aligned to visual sword apex.
    /// - RMB: Heavy 360-degree Whirlwind Cleave with readable coiled wind-up and radial knockback spin impact
    ///   to launch enemies into Port de Salou harbor!
    /// </summary>
    public class MeleeWeapon : WeaponBase
    {
        internal override bool AwaitingContact => (_strikeActive && !_strikeVfxSpawned) || (_whirlwindActive && !_whirlwindSpinStarted);
        protected override float SpecialRecovery => whirlwindWindupDuration + whirlwindSpinDuration;

        [Header("Primary: Alternating 2-Hit Runic Combo")]
        public float slashRange = 3.7f;
        public float slashArcDegrees = 120f;
        public float slashDamage = 28f;
        public float slashKnockback = 9.5f;
        public float slashUpwardLift = 3.4f;
        public float comboResetWindow = 1.15f;

        [Header("Primary Timing & Impact Sync")]
        public float slashAnimDuration = 0.36f;
        public float cleaveAnimDuration = 0.38f;
        [Range(0.20f, 0.45f)] public float windupEndNormalized = 0.33f;
        [Range(0.48f, 0.78f)] public float strikeEndNormalized = 0.62f;

        [Header("Secondary: 360 Whirlwind Cleave")]
        public float whirlwindRadius = 4.6f;
        public float whirlwindDamage = 48f;
        public float whirlwindKnockback = 16.5f;
        public float whirlwindUpwardLift = 7.2f;
        public float whirlwindWindupDuration = 0.13f;
        public float whirlwindSpinDuration = 0.36f;

        [Header("Sockets")]
        public Transform tipSocket;

        private int _comboStep;
        private float _comboResetTimer;

        // Scheduled primary 2-hit strike window (lands damage & slash VFX at sword visual apex, not frame 0)
        private bool _strikeActive;
        private bool _strikeIsCleaveThrust;
        private float _strikeElapsed;
        private bool _strikeVfxSpawned;
        private bool _strikeHitShakePlayed;
        private bool _strikeMissShakePlayed;
        private Transform _strikeOwner;
        private ThirdPersonOrbitCamera _strikeOrbitCam;
        private Vector3 _strikeAimDir = Vector3.forward;
        private bool _strikeMultiplierResolved;
        private float _strikeDamageMultiplier = 1f;
        private readonly HashSet<IDamageableEnemy> _strikeHitEnemies = new HashSet<IDamageableEnemy>();

        // Contact sync: damage, whoosh and VFX land on the body clip's real contact frame (measured from the
        // Sword_Attack / Punch_Cross hand paths), not on a fixed timer that ran ~0.2 s ahead of the swing.
        // Sword_Regular_A peaks at 53 % of 0.43 s, Sword_Regular_B at 43 % of 0.53 s (+ ~0.04 s cross-fade).
        private const float SlashContactNormalized = .53f, ThrustContactNormalized = .43f;
        private const float SlashContactSeconds = .27f, ThrustContactSeconds = .27f;
        private const float ActiveWindowSeconds = .10f;
        private Animator _strikeAnimator;
        private int _strikeStateHash;
        private float _strikeContactN, _strikeMaxWait, _strikeFiredAt;
        private bool _strikeArmed, _strikeFired, _strikeKilled;
        private static readonly int AttackMeleeHash = Animator.StringToHash("Attack_Melee");
        private static readonly int AttackThrustHash = Animator.StringToHash("Attack_Melee_B");

        // Scheduled secondary Whirlwind wind-up -> 360 spin impact window
        private bool _whirlwindActive;
        private bool _whirlwindSpinStarted;
        private bool _whirlwindHitShakePlayed;
        private float _whirlwindElapsed;
        private Transform _whirlwindOwner;
        private ThirdPersonOrbitCamera _whirlwindOrbitCam;
        private bool _whirlwindMultiplierResolved;
        private float _whirlwindDamageMultiplier = 1f;
        private readonly HashSet<IDamageableEnemy> _whirlwindHitEnemies = new HashSet<IDamageableEnemy>();

        private void Awake()
        {
            if (string.IsNullOrEmpty(weaponDisplayName) || weaponDisplayName == "Starter Weapon")
            {
                weaponDisplayName = "Runic Broadsword";
            }
            category = WeaponCategory.Melee;
            if (string.IsNullOrEmpty(primaryAbilityName) || primaryAbilityName == "Attack")
            {
                primaryAbilityName = "Runic Slash";
            }
            if (string.IsNullOrEmpty(secondaryAbilityName) || secondaryAbilityName == "Special")
            {
                secondaryAbilityName = "Whirlwind Cleave";
            }
            if (primaryCooldown <= 0f) primaryCooldown = 0.36f;
            if (secondaryCooldown <= 0f) secondaryCooldown = 2.4f;
            if (secondaryManaCost <= 0f) secondaryManaCost = 30f;

            if (tipSocket == null)
            {
                tipSocket = FindChildByName(transform, "TipSocket");
            }
        }

        private void OnDisable()
        {
            CancelPendingPrimaryStrike();
            CancelPendingWhirlwind();
            CancelProceduralMotion();
        }

        private Vector3 GetSwordTipPosition()
        {
            if (tipSocket != null) return tipSocket.position;
            return transform.position + transform.up * 1.15f;
        }

        protected override void Update()
        {
            base.Update();

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_comboResetTimer > 0f)
            {
                _comboResetTimer -= dt;
                if (_comboResetTimer <= 0f) _comboStep = 0;
            }

            UpdateActivePrimaryStrike(dt);
            UpdateActiveWhirlwind(dt);
        }

        protected override void OnPrimaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            CancelPendingPrimaryStrike();
            CancelPendingWhirlwind();

            bool isCleaveThrust = (_comboStep == 1);
            _comboStep = (_comboStep + 1) % 2;
            _comboResetTimer = comboResetWindow;

            Vector3 origin = owner.position + Vector3.up * 1.15f;
            Vector3 attackDir = aimPoint - origin;
            attackDir.y = 0f;
            if (attackDir.sqrMagnitude < 0.001f) attackDir = owner.forward;
            attackDir.Normalize();

            var loco = owner.GetComponent<HeroLocomotionController>();
            float windupEnd = Mathf.Clamp(windupEndNormalized, 0.20f, 0.45f);
            float strikeEnd = Mathf.Clamp(strikeEndNormalized, windupEnd + 0.14f, 0.78f);
            float animDuration;
            // The procedural blade flourish peaks at windupEnd: stretch it so that peak meets the body contact.
            slashAnimDuration = SlashContactSeconds / windupEnd;
            cleaveAnimDuration = ThrustContactSeconds / windupEnd;
            _strikeAnimator = loco != null ? loco.BodyAnimator : null;
            _strikeStateHash = isCleaveThrust ? AttackThrustHash : AttackMeleeHash;
            _strikeContactN = isCleaveThrust ? ThrustContactNormalized : SlashContactNormalized;
            _strikeMaxWait = (isCleaveThrust ? ThrustContactSeconds : SlashContactSeconds) + .14f;
            _strikeArmed = _strikeFired = _strikeKilled = false;

            if (!isCleaveThrust)
            {
                // HIT 1: Snappy Horizontal Runic Slash (Left -> Right)
                // Hero plays TriggerMeleeAnim (Sword_Attack) automatically via HeroCombatAndLoadout.
                animDuration = slashAnimDuration;
                PlayProceduralThreePhase(
                    windupPos: new Vector3(-0.12f, -0.10f, -0.08f),
                    windupEuler: new Vector3(-26f, -46f, 28f),
                    strikePos: new Vector3(0.14f, 0.22f, 0.28f),
                    strikeEuler: new Vector3(62f, 84f, -42f),
                    followThroughPos: new Vector3(0.22f, 0.14f, 0.16f),
                    followThroughEuler: new Vector3(74f, 114f, -54f),
                    duration: animDuration,
                    windupEnd: windupEnd,
                    strikeEnd: strikeEnd);
            }
            else
            {
                // HIT 2: Diagonal Runic Cleave / Thrust Finisher
                // Request Attack_Thrust on HeroLocomotionController so Hit 1 <-> Hit 2 cleanly alternate Animator states!
                if (loco != null)
                {
                    if (loco.HasSwordCombo) loco.RequestSecondSwingForCurrentFrame();
                    else loco.RequestThrustForCurrentFrame();
                }

                animDuration = cleaveAnimDuration;
                PlayProceduralThreePhase(
                    windupPos: new Vector3(0.12f, -0.24f, -0.12f),
                    windupEuler: new Vector3(-16f, 26f, -20f),
                    strikePos: new Vector3(-0.08f, 0.56f, 0.26f),
                    strikeEuler: new Vector3(58f, -38f, 28f),
                    followThroughPos: new Vector3(-0.16f, 0.48f, 0.18f),
                    followThroughEuler: new Vector3(72f, -58f, 38f),
                    duration: animDuration,
                    windupEnd: windupEnd,
                    strikeEnd: strikeEnd);
            }

            _strikeActive = true;
            _strikeIsCleaveThrust = isCleaveThrust;
            _strikeElapsed = 0f;
            _strikeVfxSpawned = false;
            _strikeHitShakePlayed = false;
            _strikeMissShakePlayed = false;
            _strikeOwner = owner;
            _strikeOrbitCam = orbitCam;
            _strikeAimDir = attackDir;
            _strikeMultiplierResolved = false;
            _strikeDamageMultiplier = 1f;
            _strikeHitEnemies.Clear();
        }

        private bool StrikeContactReached()
        {
            if (_strikeElapsed >= _strikeMaxWait) return true; // never swallow a click
            var a = _strikeAnimator;
            if (a == null || !a.isActiveAndEnabled || a.runtimeAnimatorController == null)
                return _strikeElapsed >= _strikeMaxWait - .14f;
            int layer = a.layerCount > 1 ? 1 : 0;
            AnimatorStateInfo info = a.GetCurrentAnimatorStateInfo(layer);
            if (a.IsInTransition(layer))
            {
                var next = a.GetNextAnimatorStateInfo(layer);
                if (next.shortNameHash == _strikeStateHash) info = next;
            }
            if (info.shortNameHash != _strikeStateHash) return false;
            float n = info.normalizedTime;
            // Only a swing that (re)started after this click counts: a previous swing already past contact must not fire it.
            if (!_strikeArmed)
            {
                if (n >= _strikeContactN) return false;
                _strikeArmed = true;
            }
            return n >= _strikeContactN;
        }

        private void CancelPendingPrimaryStrike()
        {
            _strikeActive = false;
            _strikeFired = false;
            _strikeVfxSpawned = false;
            _strikeHitShakePlayed = false;
            _strikeMissShakePlayed = false;
            _strikeOwner = null;
            _strikeOrbitCam = null;
            _strikeHitEnemies.Clear();
        }

        private void UpdateActivePrimaryStrike(float dt)
        {
            if (!_strikeActive) return;

            if (_strikeOwner == null)
            {
                CancelPendingPrimaryStrike();
                return;
            }

            _strikeElapsed += dt;
            if (!_strikeFired)
            {
                if (!StrikeContactReached()) return;
                _strikeFired = true;
                _strikeFiredAt = _strikeElapsed;
            }

            Vector3 origin = _strikeOwner.position + Vector3.up * 1.15f;
            Vector3 attackDir = _strikeAimDir;
            attackDir.y = 0f;
            if (attackDir.sqrMagnitude < 0.001f) attackDir = _strikeOwner.forward;
            attackDir.Normalize();

            float range = _strikeIsCleaveThrust ? slashRange + 0.35f : slashRange;
            float arc = _strikeIsCleaveThrust ? Mathf.Max(85f, slashArcDegrees * 0.85f) : slashArcDegrees;
            float dmg = _strikeIsCleaveThrust ? slashDamage * 1.28f : slashDamage;
            float kb = _strikeIsCleaveThrust ? slashKnockback * 1.25f : slashKnockback;
            float lift = _strikeIsCleaveThrust ? slashUpwardLift * 1.22f : slashUpwardLift;

            Color cyan = new Color(0.22f, 0.92f, 1.0f);
            Color gold = new Color(1.0f, 0.82f, 0.24f);

            if (!_strikeVfxSpawned)
            {
                _strikeVfxSpawned = true;
                if (Feedback) Feedback.Release(this, false);
                Color slashColor = _strikeIsCleaveThrust ? gold : cyan;
                GameplayVfx.SpawnSlashArc(origin, attackDir, range, arc, slashColor, reverseSweep: _strikeIsCleaveThrust);
                GameplayVfx.SpawnImpactBurst(GetSwordTipPosition(), slashColor, _strikeIsCleaveThrust ? cyan : gold, 5, 4.8f);
            }

            int newHits = ApplyConeHitSweep(_strikeOwner, origin, attackDir, range, arc, dmg, kb, lift, _strikeHitEnemies);
            if (newHits > 0 && !_strikeHitShakePlayed)
            {
                _strikeHitShakePlayed = true;
                if (_strikeOrbitCam != null)
                {
                    _strikeOrbitCam.AddShake(_strikeIsCleaveThrust ? 0.38f : 0.30f);
                    _strikeOrbitCam.AddRecoilKick(_strikeIsCleaveThrust ? 2.2f : 1.7f, _strikeIsCleaveThrust ? 2.5f : 1.9f);
                }
                // The blow lands: a beat of hit-stop and a meaty thud on top of the enemy's own impact sound.
                SalouHitStop.Resolve().Request((_strikeIsCleaveThrust ? .075f : .055f) + (_strikeKilled ? .035f : 0f) + Mathf.Min(newHits - 1, 2) * .01f);
                if (Feedback) Feedback.Impact(_strikeIsCleaveThrust, _strikeKilled);
            }

            if (_strikeElapsed - _strikeFiredAt >= ActiveWindowSeconds)
            {
                if (!_strikeHitShakePlayed && !_strikeMissShakePlayed)
                {
                    _strikeMissShakePlayed = true;
                    if (_strikeOrbitCam != null)
                    {
                        _strikeOrbitCam.AddShake(_strikeIsCleaveThrust ? 0.08f : 0.06f);
                        _strikeOrbitCam.AddRecoilKick(_strikeIsCleaveThrust ? 0.65f : 0.50f, _strikeIsCleaveThrust ? 0.80f : 0.60f);
                    }
                }
                _strikeActive = false;
            }
        }

        protected override void OnSecondaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            CancelPendingPrimaryStrike();
            CancelPendingWhirlwind();

            float windup = Mathf.Clamp(whirlwindWindupDuration, 0.08f, 0.22f);

            // Phase 1: Readable coiled anticipation pose before unleashing the 360 spin cleave
            PlayProceduralThreePhase(
                windupPos: new Vector3(0.18f, -0.14f, -0.16f),
                windupEuler: new Vector3(-24f, 62f, -38f),
                strikePos: new Vector3(0.22f, -0.10f, -0.12f),
                strikeEuler: new Vector3(-20f, 76f, -44f),
                followThroughPos: new Vector3(0.10f, 0.06f, 0.14f),
                followThroughEuler: new Vector3(24f, 18f, -12f),
                duration: windup + 0.06f,
                windupEnd: 0.45f,
                strikeEnd: 0.78f);

            Color gold = new Color(1.0f, 0.82f, 0.22f);
            Color cyan = new Color(0.20f, 0.92f, 1.0f);
            GameplayVfx.SpawnImpactBurst(GetSwordTipPosition(), cyan, gold, 6, 4.2f);
            if (orbitCam != null) orbitCam.AddShake(0.08f);

            _whirlwindActive = true;
            _whirlwindSpinStarted = false;
            _whirlwindHitShakePlayed = false;
            _whirlwindElapsed = 0f;
            _whirlwindOwner = owner;
            _whirlwindOrbitCam = orbitCam;
            _whirlwindMultiplierResolved = false;
            _whirlwindDamageMultiplier = 1f;
            _whirlwindHitEnemies.Clear();
        }

        private void CancelPendingWhirlwind()
        {
            _whirlwindActive = false;
            _whirlwindSpinStarted = false;
            _whirlwindHitShakePlayed = false;
            _whirlwindOwner = null;
            _whirlwindOrbitCam = null;
            _whirlwindHitEnemies.Clear();
        }

        private void UpdateActiveWhirlwind(float dt)
        {
            if (!_whirlwindActive) return;

            if (_whirlwindOwner == null)
            {
                CancelPendingWhirlwind();
                return;
            }

            _whirlwindElapsed += dt;
            float windup = Mathf.Clamp(whirlwindWindupDuration, 0.08f, 0.22f);
            float spinDur = Mathf.Max(0.24f, whirlwindSpinDuration);

            if (_whirlwindElapsed < windup) return;

            Vector3 origin = _whirlwindOwner.position + Vector3.up * 1.05f;
            Color gold = new Color(1.0f, 0.82f, 0.22f);
            Color cyan = new Color(0.20f, 0.92f, 1.0f);

            // Phase 2 onset: explosive 360-degree sword spin + golden slash ring & cyan shockwave
            if (!_whirlwindSpinStarted)
            {
                _whirlwindSpinStarted = true;
                if (Feedback) Feedback.Release(this, true);
                PlayProceduralSwing(new Vector3(0f, 0.14f, 0.30f), Vector3.zero, spinDur, spin360: true);
                GameplayVfx.SpawnSlashArc(origin, _whirlwindOwner.forward, whirlwindRadius, 360f, gold, false);
                GameplayVfx.SpawnAoERing(_whirlwindOwner.position, whirlwindRadius, cyan, gold, 0.42f);
            }

            // Sweep radial knockback across the active spin window so every surrounding enemy is cleanly launched once
            int newHits = ApplyWhirlwindSweep(_whirlwindOwner, origin, gold, cyan);
            if (newHits > 0 && !_whirlwindHitShakePlayed)
            {
                _whirlwindHitShakePlayed = true;
                SalouHitStop.Resolve().Request(.07f);
                if (Feedback) Feedback.Impact(true, false);
                if (_whirlwindOrbitCam != null)
                {
                    _whirlwindOrbitCam.AddShake(0.46f);
                    _whirlwindOrbitCam.AddRecoilKick(2.4f, 2.7f);
                }
            }

            float spinProgress = (_whirlwindElapsed - windup) / spinDur;
            if (spinProgress >= 0.68f)
            {
                if (!_whirlwindHitShakePlayed && _whirlwindOrbitCam != null)
                {
                    _whirlwindOrbitCam.AddShake(0.22f);
                    _whirlwindOrbitCam.AddRecoilKick(1.1f, 1.35f);
                }
                _whirlwindActive = false;
            }
        }

        private int ApplyWhirlwindSweep(Transform owner, Vector3 origin, Color gold, Color cyan)
        {
            int count = Query.Gather(origin, whirlwindRadius, out var cols);
            int newlyHit = 0;

            for (int i = 0; i < count; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || _whirlwindHitEnemies.Contains(enemy) || !Query.Visible(owner, origin, enemy) || !_whirlwindHitEnemies.Add(enemy)) continue;

                Vector3 outward = enemy.EnemyTransform.position - owner.position;
                outward.y = 0f;
                if (outward.sqrMagnitude < 0.001f) outward = owner.forward;
                outward.Normalize();

                if (!_whirlwindMultiplierResolved)
                {
                    _whirlwindMultiplierResolved = true;
                    var combat = owner.GetComponent<HeroCombatAndLoadout>();
                    _whirlwindDamageMultiplier = combat != null
                        ? combat.GetMeleeDamageMultiplier() * combat.ConsumeNachoThirdHitMultiplier()
                        : 1f;
                }

                Vector3 impulse = outward * whirlwindKnockback + Vector3.up * whirlwindUpwardLift;
                enemy.TakeHit(whirlwindDamage * _whirlwindDamageMultiplier, impulse, localAttack: true);
                GameplayVfx.SpawnImpactBurst(enemy.EnemyTransform.position + Vector3.up * 1.0f, gold, cyan, 12, 8.5f);
                newlyHit++;
            }

            return newlyHit;
        }

        private int ApplyConeHitSweep(
            Transform owner,
            Vector3 origin,
            Vector3 forward,
            float range,
            float arcDegrees,
            float damage,
            float knockback,
            float upwardLift,
            HashSet<IDamageableEnemy> alreadyHit)
        {
            int count = Query.Gather(origin, range, out var cols);
            float minDot = Mathf.Cos(arcDegrees * 0.5f * Mathf.Deg2Rad);
            int newlyHit = 0;

            for (int i = 0; i < count; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || alreadyHit.Contains(enemy)) continue;

                Vector3 toEnemy = enemy.EnemyTransform.position - owner.position;
                toEnemy.y = 0f;
                float dist = toEnemy.magnitude;

                if (dist > 0.75f)
                {
                    Vector3 dirToEnemy = toEnemy / dist;
                    if (Vector3.Dot(forward, dirToEnemy) < minDot) continue;
                }

                if (!Query.Visible(owner, origin, enemy)) continue;
                alreadyHit.Add(enemy);
                if (!_strikeMultiplierResolved)
                {
                    _strikeMultiplierResolved = true;
                    var combat = owner.GetComponent<HeroCombatAndLoadout>();
                    _strikeDamageMultiplier = combat != null
                        ? combat.GetMeleeDamageMultiplier() * combat.ConsumeNachoThirdHitMultiplier()
                        : 1f;
                }

                Vector3 pushDir = toEnemy.sqrMagnitude > 0.01f ? Vector3.Slerp(forward, toEnemy.normalized, 0.4f).normalized : forward;
                Vector3 impulse = pushDir * knockback + Vector3.up * upwardLift;
                enemy.TakeHit(damage * _strikeDamageMultiplier, impulse, localAttack: true);
                if (enemy.IsDead) _strikeKilled = true;

                Vector3 hitPoint = enemy.EnemyTransform.position + Vector3.up * 1.0f;
                GameplayVfx.SpawnImpactBurst(hitPoint, new Color(0.25f, 0.92f, 1.0f), new Color(1.0f, 0.85f, 0.25f), 10, 7.5f);
                newlyHit++;
            }

            return newlyHit;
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
