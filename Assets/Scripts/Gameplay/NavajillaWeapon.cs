using System.Collections.Generic;
using Orcos4.Characters;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// 4th Swappable Weapon: "Navajilla Gitana" — ultra-fast stylized silver folding stiletto pocket-knife!
    /// - LMB ("Estocada Rápida"): Razor-fast violent forward stabbing thrust (0.065s wind-up),
    ///   narrow 3.2m piercing cone, 36 base damage (+ David melee passive & Nacho 3rd-hit crit),
    ///   silver-white glint thrust VFX, and tactile camera recoil kick.
    /// - RMB ("¡Dame el móvil!"): Golden-turquoise shockwave cone (6.5m, 75 deg half-angle) that deals
    ///   42 damage + heavy slow/stun (0.25x speed for 2.6s), steals +15 gold per enemy hit (capped at +90),
    ///   plays SFX_DameElMovil, triggers golden coin/whoosh VFX, and pops the iconic Salou arcade toast!
    /// </summary>
    public class NavajillaWeapon : WeaponBase
    {
        internal override bool AwaitingContact => _strikeActive && !_strikeVfxSpawned;

        [Header("Primary: Estocada Violenta")]
        public float stabRange = 3.2f;
        public float stabHalfAngleDegrees = 28f;
        public float stabDamage = 36f;
        public float stabKnockback = 7.4f;
        public float stabUpwardLift = 2.4f;
        public float stabWindupSeconds = 0.065f;
        public float stabAnimDuration = 0.22f;

        [Header("Secondary: ¡Dame el móvil!")]
        public float specialRange = 6.5f;
        public float specialHalfAngleDegrees = 75f;
        public float specialDamage = 42f;
        public float specialKnockback = 10.5f;
        public float specialUpwardLift = 3.6f;
        public float specialSlowMultiplier = 0.25f;
        public float specialSlowDuration = 2.6f;
        public int goldStealPerEnemy = 15;
        public int maxGoldStealPerCast = 90;

        [Header("Sockets")]
        public Transform tipSocket;

        // Instance-only combat & animation state (zero mutable static fields)
        private int _stabAltSign = 1;
        private bool _strikeActive;
        private float _strikeElapsed;
        private float _strikeDuration;
        private float _strikeWindupEnd;
        private float _strikeEnd;
        private bool _strikeVfxSpawned;
        private bool _strikeHitFeedbackPlayed;
        private bool _strikeMissFeedbackPlayed;
        private Transform _strikeOwner;
        private ThirdPersonOrbitCamera _strikeOrbitCam;
        private Vector3 _strikeAimDir = Vector3.forward;
        private bool _strikeMultiplierResolved;
        private float _strikeDamageMultiplier = 1f;
        private readonly HashSet<IDamageableEnemy> _strikeHitEnemies = new HashSet<IDamageableEnemy>();

        private AudioClip _dameElMovilClip;
        private bool _specialClipLoaded;
        private AudioSource _specialAudioSource;

        private void Awake()
        {
            if (string.IsNullOrEmpty(weaponDisplayName) || weaponDisplayName == "Starter Weapon")
            {
                weaponDisplayName = "Navajilla Gitana";
            }
            category = WeaponCategory.Melee;
            if (string.IsNullOrEmpty(primaryAbilityName) || primaryAbilityName == "Attack")
            {
                primaryAbilityName = "Estocada Rápida";
            }
            if (string.IsNullOrEmpty(secondaryAbilityName) || secondaryAbilityName == "Special")
            {
                secondaryAbilityName = "¡Dame el móvil!";
            }
            if (primaryCooldown <= 0f || Mathf.Approximately(primaryCooldown, 0.35f)) primaryCooldown = 0.24f;
            if (secondaryCooldown <= 0f || Mathf.Approximately(secondaryCooldown, 2.4f)) secondaryCooldown = 4.5f;
            if (secondaryManaCost <= 0f) secondaryManaCost = 28f;

            if (tipSocket == null)
            {
                tipSocket = FindChildByName(transform, "TipSocket");
            }
        }

        private void OnDisable()
        {
            CancelPendingStrike();
            CancelProceduralMotion();
        }

        private Vector3 GetBladeTipPosition()
        {
            if (tipSocket != null) return tipSocket.position;
            return transform.position - transform.forward * 0.56f;
        }

        protected override void Update()
        {
            base.Update();

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            UpdateActiveStab(dt);
        }

        protected override void OnPrimaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            CancelPendingStrike();

            Vector3 origin = owner.position + Vector3.up * 1.15f;
            Vector3 attackDir = aimPoint - origin;
            attackDir.y = 0f;
            if (attackDir.sqrMagnitude < 0.001f) attackDir = owner.forward;
            attackDir.Normalize();

            var loco = owner.GetComponent<HeroLocomotionController>();
            if (loco != null)
            {
                loco.RequestThrustForCurrentFrame();
            }

            float animDur = Mathf.Max(0.18f, stabAnimDuration);
            float windupSec = Mathf.Clamp(stabWindupSeconds, 0.045f, animDur * 0.45f);
            float windupNorm = Mathf.Clamp(windupSec / animDur, 0.20f, 0.45f);
            float strikeEndNorm = Mathf.Clamp(windupNorm + 0.30f, windupNorm + 0.16f, 0.78f);

            float alt = _stabAltSign;
            _stabAltSign = -_stabAltSign;

            // Razor-fast violent forward stab with alternating wrist twist
            PlayProceduralThreePhase(
                windupPos: new Vector3(0.04f * alt, -0.14f, 0.14f),
                windupEuler: new Vector3(-12f, 8f * alt, -16f * alt),
                strikePos: new Vector3(-0.02f * alt, 0.42f, -0.34f),
                strikeEuler: new Vector3(26f, -6f * alt, 24f * alt),
                followThroughPos: new Vector3(-0.04f * alt, 0.34f, -0.26f),
                followThroughEuler: new Vector3(32f, -10f * alt, 30f * alt),
                duration: animDur,
                windupEnd: windupNorm,
                strikeEnd: strikeEndNorm);

            _strikeActive = true;
            _strikeElapsed = 0f;
            _strikeDuration = animDur;
            _strikeWindupEnd = windupNorm;
            _strikeEnd = strikeEndNorm;
            _strikeVfxSpawned = false;
            _strikeHitFeedbackPlayed = false;
            _strikeMissFeedbackPlayed = false;
            _strikeOwner = owner;
            _strikeOrbitCam = orbitCam;
            _strikeAimDir = attackDir;
            _strikeMultiplierResolved = false;
            _strikeDamageMultiplier = 1f;
            _strikeHitEnemies.Clear();
        }

        private void CancelPendingStrike()
        {
            _strikeActive = false;
            _strikeVfxSpawned = false;
            _strikeHitFeedbackPlayed = false;
            _strikeMissFeedbackPlayed = false;
            _strikeOwner = null;
            _strikeOrbitCam = null;
            _strikeHitEnemies.Clear();
        }

        private void UpdateActiveStab(float dt)
        {
            if (!_strikeActive) return;

            if (_strikeOwner == null)
            {
                CancelPendingStrike();
                return;
            }

            _strikeElapsed += dt;
            float t = Mathf.Clamp01(_strikeElapsed / Mathf.Max(0.08f, _strikeDuration));

            if (t < _strikeWindupEnd) return;

            Vector3 origin = _strikeOwner.position + Vector3.up * 1.15f;
            Vector3 attackDir = _strikeAimDir;
            attackDir.y = 0f;
            if (attackDir.sqrMagnitude < 0.001f) attackDir = _strikeOwner.forward;
            attackDir.Normalize();

            Color silver = new Color(0.92f, 0.96f, 1.00f, 1f);
            Color steelIce = new Color(0.68f, 0.88f, 1.00f, 1f);

            if (!_strikeVfxSpawned)
            {
                _strikeVfxSpawned = true;
                if (Feedback) Feedback.Release(this, false);
                Vector3 tipPos = GetBladeTipPosition();
                SpawnSilverThrustVfx(origin, tipPos, attackDir, silver, steelIce);
            }

            int newHits = ApplyPiercingConeSweep(_strikeOwner, origin, attackDir, silver, steelIce);
            if (newHits > 0 && !_strikeHitFeedbackPlayed)
            {
                _strikeHitFeedbackPlayed = true;
                if (_strikeOrbitCam != null)
                {
                    _strikeOrbitCam.AddShake(0.22f);
                    _strikeOrbitCam.AddRecoilKick(1.65f, 1.85f);
                }
            }

            if (t >= _strikeEnd)
            {
                if (!_strikeHitFeedbackPlayed && !_strikeMissFeedbackPlayed)
                {
                    _strikeMissFeedbackPlayed = true;
                    if (_strikeOrbitCam != null)
                    {
                        _strikeOrbitCam.AddShake(0.07f);
                        _strikeOrbitCam.AddRecoilKick(0.85f, 0.90f);
                    }
                }
                _strikeActive = false;
            }
        }

        private int ApplyPiercingConeSweep(Transform owner, Vector3 origin, Vector3 forward, Color silver, Color steelIce)
        {
            Vector3 probeCenter = origin + forward * (stabRange * 0.50f);
            int count = Query.Gather(probeCenter, stabRange * 0.62f, out var cols);
            float minDot = Mathf.Cos(stabHalfAngleDegrees * Mathf.Deg2Rad);
            int newlyHit = 0;

            for (int i = 0; i < count; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || _strikeHitEnemies.Contains(enemy)) continue;

                Vector3 toEnemy = enemy.EnemyTransform.position - owner.position;
                toEnemy.y = 0f;
                float dist = toEnemy.magnitude;
                if (dist > stabRange + 0.35f) continue;

                if (dist > 0.65f)
                {
                    Vector3 dirToEnemy = toEnemy / dist;
                    if (Vector3.Dot(forward, dirToEnemy) < minDot) continue;
                }

                if (!Query.Visible(owner, origin, enemy) || !_strikeHitEnemies.Add(enemy)) continue;

                if (!_strikeMultiplierResolved)
                {
                    _strikeMultiplierResolved = true;
                    var combat = owner.GetComponent<HeroCombatAndLoadout>();
                    _strikeDamageMultiplier = combat != null
                        ? combat.GetMeleeDamageMultiplier() * combat.ConsumeNachoThirdHitMultiplier()
                        : 1f;
                }

                Vector3 pushDir = dist > 0.1f
                    ? Vector3.Slerp(forward, toEnemy / dist, 0.25f).normalized
                    : forward;
                Vector3 impulse = pushDir * stabKnockback + Vector3.up * stabUpwardLift;
                enemy.TakeHit(stabDamage * _strikeDamageMultiplier, impulse, localAttack: true);

                Vector3 hitPoint = enemy.EnemyTransform.position + Vector3.up * 1.05f;
                GameplayVfx.SpawnImpactBurst(hitPoint, silver, steelIce, 9, 8.2f);
                newlyHit++;
            }

            return newlyHit;
        }

        protected override void OnSecondaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            CancelPendingStrike();

            Vector3 origin = owner.position + Vector3.up * 1.10f;
            Vector3 forward = aimPoint - origin;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = owner.forward;
            forward.Normalize();

            var loco = owner.GetComponent<HeroLocomotionController>();
            if (loco != null)
            {
                loco.RequestThrustForCurrentFrame();
            }

            // Dramatic intimidatory slash-flourish + shockwave cast motion
            PlayProceduralThreePhase(
                windupPos: new Vector3(-0.14f, -0.10f, 0.14f),
                windupEuler: new Vector3(-28f, -40f, 24f),
                strikePos: new Vector3(0.16f, 0.44f, -0.36f),
                strikeEuler: new Vector3(44f, 68f, -38f),
                followThroughPos: new Vector3(0.20f, 0.28f, -0.18f),
                followThroughEuler: new Vector3(52f, 92f, -44f),
                duration: 0.34f,
                windupEnd: 0.24f,
                strikeEnd: 0.62f);

            Color gold = new Color(1.00f, 0.84f, 0.22f, 1f);
            Color turquoise = new Color(0.00f, 0.84f, 0.96f, 1f);

            // Arcade taunt toast!
            var hud = FindAnyObjectByType<PlaytestHUD>();
            if (hud != null)
            {
                hud.ShowToast("¡DAME EL MÓVIL! ¡DÁMELO, DÁMELO, DÁMELO!", gold, 2.2f);
            }

            // Play SFX_DameElMovil respecting SalouAudioSettings.EffectiveSfxVolume
            if (Feedback) Feedback.Release(this, true);
            PlayDameElMovilSfx();

            // Crisp golden-turquoise shockwave cone + shimmering coin/whoosh VFX burst
            SpawnDameElMovilVfx(origin, forward, gold, turquoise);

            // Cone damage + heavy slow/stun + gold steal (+15 per enemy, capped at +90 per cast)
            int count = Query.Gather(origin, specialRange + 0.5f, out var cols);
            float minDot = Mathf.Cos(specialHalfAngleDegrees * Mathf.Deg2Rad);
            var hitEnemies = new HashSet<IDamageableEnemy>();
            bool multResolved = false;
            float dmgMult = 1f;

            for (int i = 0; i < count; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || hitEnemies.Contains(enemy)) continue;

                Vector3 toEnemy = enemy.EnemyTransform.position - owner.position;
                toEnemy.y = 0f;
                float dist = toEnemy.magnitude;
                if (dist > specialRange + 0.45f) continue;

                if (dist > 0.85f)
                {
                    Vector3 dirToEnemy = toEnemy / dist;
                    if (Vector3.Dot(forward, dirToEnemy) < minDot) continue;
                }

                if (!Query.Visible(owner, origin, enemy) || !hitEnemies.Add(enemy)) continue;

                if (!multResolved)
                {
                    multResolved = true;
                    var combat = owner.GetComponent<HeroCombatAndLoadout>();
                    dmgMult = combat != null
                        ? combat.GetMeleeDamageMultiplier() * combat.ConsumeNachoThirdHitMultiplier()
                        : 1f;
                }

                Vector3 pushDir = dist > 0.1f
                    ? Vector3.Slerp(forward, toEnemy / dist, 0.45f).normalized
                    : forward;
                Vector3 impulse = pushDir * specialKnockback + Vector3.up * specialUpwardLift;

                enemy.TakeHit(specialDamage * dmgMult, impulse, specialSlowDuration, specialSlowMultiplier, localAttack: true);

                Vector3 hitPos = enemy.EnemyTransform.position + Vector3.up * 1.15f;
                GameplayVfx.SpawnImpactBurst(hitPos, gold, turquoise, 10, 8.6f);
            }

            if (hitEnemies.Count > 0)
            {
                int stolenGold = Mathf.Min(maxGoldStealPerCast, hitEnemies.Count * goldStealPerEnemy);
                if (stolenGold > 0)
                {
                    var waveMgr = FindAnyObjectByType<SalouWaveManager>();
                    if (waveMgr != null)
                    {
                        waveMgr.AddGold(stolenGold);
                    }
                }
            }

            if (orbitCam != null)
            {
                orbitCam.AddShake(hitEnemies.Count > 0 ? 0.38f : 0.20f);
                orbitCam.AddRecoilKick(hitEnemies.Count > 0 ? 2.4f : 1.7f, hitEnemies.Count > 0 ? 2.8f : 2.0f);
            }
        }

        private void PlayDameElMovilSfx()
        {
            if (!_specialClipLoaded)
            {
                _specialClipLoaded = true;
                _dameElMovilClip = Resources.Load<AudioClip>("Audio/SFX_DameElMovil");
            }
            if (_dameElMovilClip == null) return;

            if (_specialAudioSource == null)
            {
                _specialAudioSource = GetComponent<AudioSource>();
                if (_specialAudioSource == null)
                {
                    _specialAudioSource = gameObject.AddComponent<AudioSource>();
                }
                _specialAudioSource.playOnAwake = false;
                _specialAudioSource.loop = false;
                _specialAudioSource.spatialBlend = 0.08f;
            }

            var audioSettings = FindAnyObjectByType<SalouAudioSettings>();
            float vol = audioSettings != null ? audioSettings.EffectiveSfxVolume : 0.95f;
            if (!SalouVoiceDirector.Resolve().Play(_dameElMovilClip, SalouVoiceDirector.Kind.Hero, vol, Random.Range(0.98f, 1.03f)))
            {
                // A story line is on air: keep the shout as a quiet layer instead of talking over it.
                _specialAudioSource.pitch = Random.Range(0.98f, 1.03f);
                _specialAudioSource.PlayOneShot(_dameElMovilClip, vol * .25f);
            }
        }

        private static void SpawnSilverThrustVfx(Vector3 origin, Vector3 tipPos, Vector3 forward, Color silver, Color steelIce)
        {
            // Focused narrow razor-silver glint streak + tip flash sparks
            GameplayVfx.SpawnSlashArc(origin, forward, 2.75f, 38f, silver, reverseSweep: false);
            GameplayVfx.SpawnImpactBurst(tipPos, silver, steelIce, 6, 6.4f);
            GameplayVfx.SpawnImpactBurst(origin + forward * 1.95f, Color.white, silver, 5, 7.6f);
        }

        private static void SpawnDameElMovilVfx(Vector3 origin, Vector3 forward, Color gold, Color turquoise)
        {
            // Wide layered golden-turquoise shockwave cone + coin-shimmer burst!
            GameplayVfx.SpawnSlashArc(origin, forward, 3.6f, 140f, gold, reverseSweep: false);
            GameplayVfx.SpawnSlashArc(origin + Vector3.up * 0.12f, forward, 5.8f, 146f, turquoise, reverseSweep: true);
            GameplayVfx.SpawnImpactBurst(origin + forward * 1.5f, gold, Color.white, 14, 9.2f);
            GameplayVfx.SpawnImpactBurst(origin + forward * 3.4f, turquoise, gold, 12, 8.4f);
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
