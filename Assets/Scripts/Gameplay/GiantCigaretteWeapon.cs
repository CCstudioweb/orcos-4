using System.Collections.Generic;
using Orcos4.Characters;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Mihail Yavorov's iconic Signature Weapon: EL CIGARRILLO GIGANTE ("WINSTON SELECTION").
    /// - Continuous real ParticleSystem rising smoke curls & tiny glowing ember sparks from the lit TipSocket!
    /// - LMB ("Swing / Estocada Fuego"): Punchy alternating 2-hit fiery melee combo!
    ///   * Hit 1 (Swing / Barrido de Fuego): Wide fiery horizontal sweep with burning particle arc trail + Sword_Attack hero motion!
    ///   * Hit 2 (Thrust / Estocada de Piti): Snappy forward fire-poke jab straight at the target with blazing lance + Punch_Cross motion!
    /// - RMB ("Soplar Humo / Llamarada"): Hold-to-channel real Unity ParticleSystem Mana Flamethrower!
    ///   Emits dense billowing yellow->orange->red flame tongues, thick warm/dark cigarette smoke plumes,
    ///   sizzling stretched ember sparks, and a dynamic flickering fire PointLight while scorching enemies in an 8.5m cone!
    /// </summary>
    public class GiantCigaretteWeapon : WeaponBase
    {
        internal override bool AwaitingContact => _strikeActive && !_strikeVfxSpawned;

        [Header("Primary Combo Hit 1: Fiery Horizontal Swing")]
        public float swingRange = 3.85f;
        public float swingArcDegrees = 128f;
        public float swingDamage = 44f;
        public float swingKnockback = 9.0f;
        public float swingUpwardLift = 3.0f;
        public float swingBurnDps = 12.0f;
        public float swingBurnDuration = 4.0f;

        [Header("Primary Combo Hit 2: Estocada Fuego (Forward Fire Thrust)")]
        public float thrustRange = 4.35f;
        public float thrustHalfAngleDegrees = 34f;
        public float thrustDamage = 58f;
        public float thrustKnockback = 12.0f;
        public float thrustUpwardLift = 3.8f;
        public float thrustBurnDps = 14.0f;
        public float thrustBurnDuration = 4.5f;

        [Header("Secondary: Soplar Humo / Llamarada (Hold-to-Channel Mana Flamethrower)")]
        public float flameConeRange = 8.5f;
        public float flameConeHalfAngleDegrees = 26f;
        public float flameTickInterval = 0.14f;
        public float flameDamagePerTick = 11f;
        public float flamePushback = 2.1f;
        public float flameSlowMultiplier = 0.55f; // 45% smoke choke slow!
        public float flameSlowDuration = 2.2f;
        public float flameBurnDps = 14.0f;
        public float flameBurnDuration = 3.5f;
        public float manaCostPerSecond = 26.0f;
        public float minManaToStartChannel = 6.0f;

        [Header("Lit Ember Tip VFX")]
        public Transform tipSocket;
        public float comboResetWindow = 1.25f;

        [Header("Animation & Impact Synchronization")]
        public float swingAnimDuration = 0.44f;
        public float thrustAnimDuration = 0.38f;
        [Range(0.15f, 0.50f)] public float windupEndNormalized = 0.34f;
        [Range(0.45f, 0.78f)] public float strikeEndNormalized = 0.58f;
        [Range(0.25f, 0.52f)] public float swingContactStartNormalized = 0.38f;
        [Range(0.25f, 0.52f)] public float thrustContactStartNormalized = 0.34f;
        public float tipContactRadius = 0.95f;

        private int _comboStep;
        private float _comboResetTimer;
        private float _channelDamageTimer;
        private bool _isActivelyBlowing;

        // Live scheduled strike window (synchronizes hit impacts, burn ignition & slash VFX with animation apex)
        private bool _strikeActive;
        private bool _strikeIsThrust;
        private float _strikeElapsed;
        private float _strikeDuration;
        private bool _strikeVfxSpawned;
        private bool _strikeHitShakePlayed;
        private bool _strikeMissShakePlayed;
        private Transform _strikeOwner;
        private ThirdPersonOrbitCamera _strikeOrbitCam;
        private Vector3 _strikeAimDir = Vector3.forward;
        private Vector3 _lastTipWorldPos;
        private bool _hasLastTipWorldPos;
        private bool _strikeMultipliersResolved;
        private float _strikeFireMultiplier = 1f;
        private float _strikeCritMultiplier = 1f;
        private readonly HashSet<IDamageableEnemy> _channelHits = new HashSet<IDamageableEnemy>();
        private readonly HashSet<IDamageableEnemy> _strikeHitEnemies = new HashSet<IDamageableEnemy>();

        // Real ParticleSystem rigs attached to the lit tip (zero primitive cubes/spheres!)
        private Transform _tipVfxRoot;
        private Transform _flamethrowerAimPivot;
        private ParticleSystem _ambientSmokePs;
        private ParticleSystem _ambientEmberPs;
        private ParticleSystem _flamethrowerAlphaPs;
        private ParticleSystem _flamethrowerAdditivePs;
        private ParticleSystem _flamethrowerSmokePs;
        private ParticleSystem _flamethrowerEmberPs;
        private Light _tipFireLight;
        private float _lightFlickerPhase;
        private float _attackLightFlash;
        private Vector3 _lastAimDirection = Vector3.forward;
        private bool _vfxInitialized;

        public override bool SupportsSecondaryChannel => true;
        public override bool IsSecondaryChanneling => _isActivelyBlowing;
        protected override bool IncludePitiAttackVoices => true;

        private void Awake()
        {
            if (string.IsNullOrEmpty(weaponDisplayName) || weaponDisplayName == "Starter Weapon")
            {
                weaponDisplayName = "Cigarrillo Gigante";
            }
            category = WeaponCategory.Melee;
            if (string.IsNullOrEmpty(primaryAbilityName) || primaryAbilityName == "Attack")
            {
                primaryAbilityName = "Swing / Estocada";
            }
            if (string.IsNullOrEmpty(secondaryAbilityName) || secondaryAbilityName == "Special")
            {
                secondaryAbilityName = "Llamarada (Maná)";
            }
            if (primaryCooldown <= 0f || Mathf.Approximately(primaryCooldown, 0.35f)) primaryCooldown = 0.44f;
            if (secondaryCooldown <= 0f || Mathf.Approximately(secondaryCooldown, 2.4f)) secondaryCooldown = 0.25f;
            if (flamePushback >= 3.5f) flamePushback = 2.1f;

            if (tipSocket == null)
            {
                tipSocket = FindChildByName(transform, "TipSocket");
            }
        }

        protected override void Start()
        {
            base.Start();
            EnsureParticleRigs();
        }

        private void OnDisable()
        {
            CancelPendingStrike();
            CancelProceduralMotion();
            StopSecondaryChannel();
            SetParticlePlaying(_ambientSmokePs, false);
            SetParticlePlaying(_ambientEmberPs, false);
        }

        private void OnEnable()
        {
            if (_vfxInitialized && !_isActivelyBlowing)
            {
                SetParticlePlaying(_ambientSmokePs, true);
                SetParticlePlaying(_ambientEmberPs, true);
            }
        }

        private Vector3 GetLitTipPosition()
        {
            if (tipSocket != null) return tipSocket.position;
            return transform.position + transform.up * 1.38f;
        }

        protected override void Update()
        {
            base.Update();

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_comboResetTimer > 0f)
            {
                _comboResetTimer -= dt;
                if (_comboResetTimer <= 0f)
                {
                    _comboStep = 0;
                }
            }

            if (_attackLightFlash > 0f)
            {
                _attackLightFlash = Mathf.Max(0f, _attackLightFlash - dt * 4.5f);
            }

            UpdateActiveStrike(dt);
            UpdateTipLightAndAim(dt);
        }

        // =====================================================================
        //  LMB PRIMARY: SYNCHRONIZED 3-PHASE FIERY SWING + FIRE-POKE THRUST
        // =====================================================================

        protected override void OnPrimaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            StopSecondaryChannel();
            CancelPendingStrike();
            EnsureParticleRigs();

            Vector3 origin = owner.position + Vector3.up * 1.15f;
            Vector3 attackDir = aimPoint - origin;
            attackDir.y = 0f;
            if (attackDir.sqrMagnitude < 0.001f) attackDir = owner.forward;
            attackDir.Normalize();
            _lastAimDirection = attackDir;

            bool isThrustHit = (_comboStep == 1);
            _comboStep = (_comboStep + 1) % 2;
            _comboResetTimer = comboResetWindow;

            var loco = owner.GetComponent<HeroLocomotionController>();
            float windupEnd = Mathf.Clamp(windupEndNormalized, 0.15f, 0.50f);
            float strikeEnd = Mathf.Clamp(strikeEndNormalized, windupEnd + 0.12f, 0.80f);
            float animDuration;

            if (!isThrustHit)
            {
                // HIT 1: WIDE FIERY HORIZONTAL SWING ("Barrido de Fuego")!
                // 0.00 -> 0.34: cock cigarette back-right; 0.34 -> 0.58: whip glowing tip across crosshair; 0.58 -> 1.00: follow-through & recover.
                if (loco != null)
                {
                    loco.RequestMeleeSwingForCurrentFrame();
                }

                animDuration = Mathf.Max(0.24f, swingAnimDuration);
                PlayProceduralThreePhase(
                    windupPos: new Vector3(0.10f, -0.10f, -0.10f),
                    windupEuler: new Vector3(-24f, 38f, -26f),
                    strikePos: new Vector3(-0.08f, 0.22f, 0.28f),
                    strikeEuler: new Vector3(64f, -86f, 44f),
                    followThroughPos: new Vector3(-0.18f, 0.14f, 0.20f),
                    followThroughEuler: new Vector3(76f, -118f, 58f),
                    duration: animDuration,
                    windupEnd: windupEnd,
                    strikeEnd: strikeEnd);
            }
            else
            {
                // HIT 2: SNAPPY FORWARD FIRE-POKE THRUST ("Estocada de Piti")!
                // Hero plays TriggerThrust (Punch_Cross) automatically via HeroCombatAndLoadout!
                // 0.00 -> 0.34: draw shaft straight back; 0.34 -> 0.58: explosive forward jab along aim vector; 0.58 -> 1.00: retract cleanly.
                animDuration = Mathf.Max(0.22f, thrustAnimDuration);
                PlayProceduralThreePhase(
                    windupPos: new Vector3(0.02f, -0.32f, -0.08f),
                    windupEuler: new Vector3(14f, 4f, -4f),
                    strikePos: new Vector3(0f, 0.72f, 0.18f),
                    strikeEuler: new Vector3(34f, -2f, -10f),
                    followThroughPos: new Vector3(0f, 0.78f, 0.20f),
                    followThroughEuler: new Vector3(38f, -4f, -12f),
                    duration: animDuration,
                    windupEnd: windupEnd,
                    strikeEnd: strikeEnd);
            }

            // Schedule live strike contact window (no frame-0 damage — hits land when the lit tip sweeps/jabs across enemies!)
            _strikeActive = true;
            _strikeIsThrust = isThrustHit;
            _strikeElapsed = 0f;
            _strikeDuration = animDuration;
            _strikeVfxSpawned = false;
            _strikeHitShakePlayed = false;
            _strikeMissShakePlayed = false;
            _strikeOwner = owner;
            _strikeOrbitCam = orbitCam;
            _strikeAimDir = attackDir;
            _strikeMultipliersResolved = false;
            _strikeFireMultiplier = 1f;
            _strikeCritMultiplier = 1f;
            _strikeHitEnemies.Clear();
            _lastTipWorldPos = GetLitTipPosition();
            _hasLastTipWorldPos = true;
        }

        private void CancelPendingStrike()
        {
            _strikeActive = false;
            _strikeVfxSpawned = false;
            _strikeHitShakePlayed = false;
            _strikeMissShakePlayed = false;
            _strikeOwner = null;
            _strikeOrbitCam = null;
            _hasLastTipWorldPos = false;
            _strikeHitEnemies.Clear();
        }

        private void UpdateActiveStrike(float dt)
        {
            if (!_strikeActive) return;

            if (_strikeOwner == null)
            {
                CancelPendingStrike();
                return;
            }

            _strikeElapsed += dt;
            float t = Mathf.Clamp01(_strikeElapsed / Mathf.Max(0.08f, _strikeDuration));

            float windupEnd = Mathf.Clamp(windupEndNormalized, 0.15f, 0.50f);
            float strikeEnd = Mathf.Clamp(strikeEndNormalized, windupEnd + 0.12f, 0.80f);
            float contactStart = _strikeIsThrust
                ? Mathf.Clamp(thrustContactStartNormalized, windupEnd * 0.85f, strikeEnd - 0.05f)
                : Mathf.Clamp(swingContactStartNormalized, windupEnd, strikeEnd - 0.05f);

            Vector3 tipPos = GetLitTipPosition();

            // Wind-up phase: build glowing ember anticipation without dealing premature damage
            if (t < contactStart)
            {
                float charge = contactStart > 0.001f ? Mathf.Clamp01(t / contactStart) : 1f;
                _attackLightFlash = Mathf.Max(_attackLightFlash, Mathf.Lerp(0.18f, 0.52f, charge));
                _lastTipWorldPos = tipPos;
                _hasLastTipWorldPos = true;
                return;
            }

            Vector3 origin = _strikeOwner.position + Vector3.up * 1.15f;
            Vector3 attackDir = _strikeAimDir;
            if (attackDir.sqrMagnitude < 0.001f) attackDir = _strikeOwner.forward;
            attackDir.y = 0f;
            if (attackDir.sqrMagnitude < 0.001f) attackDir = Vector3.forward;
            attackDir.Normalize();
            _lastAimDirection = attackDir;

            // Fire the arc slash / forward lance VFX & ember tip burst at the exact contact onset!
            if (!_strikeVfxSpawned)
            {
                _strikeVfxSpawned = true;
                if (Feedback) Feedback.Release(this, false);
                _attackLightFlash = 1.0f;

                if (!_strikeIsThrust)
                {
                    GameplayVfx.SpawnFireSlashArc(origin, attackDir, swingRange, swingArcDegrees, reverseSweep: false);
                    GameplayVfx.SpawnFireImpactBurst(tipPos + attackDir * 0.25f, flameCount: 6, sparkCount: 12);
                }
                else
                {
                    GameplayVfx.SpawnFireThrustBurst(tipPos, attackDir, thrustRange);
                    GameplayVfx.SpawnFireImpactBurst(tipPos + attackDir * 0.20f, flameCount: 5, sparkCount: 10);
                }
            }

            // Live multi-frame strike sweep through the active contact phase (guaranteed full sweep on completion frame)
            float sweepProgress = Mathf.Clamp01((t - contactStart) / Mathf.Max(0.01f, strikeEnd - contactStart));
            int newHits = !_strikeIsThrust
                ? ApplyFireSwingSweep(_strikeOwner, origin, attackDir, tipPos, sweepProgress)
                : ApplyFireThrustSweep(_strikeOwner, origin, attackDir, tipPos, sweepProgress);

            if (newHits > 0 && !_strikeHitShakePlayed)
            {
                _strikeHitShakePlayed = true;
                _attackLightFlash = 1.0f;
                if (_strikeOrbitCam != null)
                {
                    _strikeOrbitCam.AddShake(_strikeIsThrust ? 0.32f : 0.24f);
                    _strikeOrbitCam.AddRecoilKick(_strikeIsThrust ? 1.95f : 1.45f, _strikeIsThrust ? 2.2f : 1.6f);
                }
            }

            _lastTipWorldPos = tipPos;
            _hasLastTipWorldPos = true;

            if (t >= strikeEnd)
            {
                if (!_strikeHitShakePlayed && !_strikeMissShakePlayed)
                {
                    _strikeMissShakePlayed = true;
                    if (_strikeOrbitCam != null)
                    {
                        _strikeOrbitCam.AddShake(_strikeIsThrust ? 0.10f : 0.07f);
                        _strikeOrbitCam.AddRecoilKick(_strikeIsThrust ? 0.70f : 0.55f, _strikeIsThrust ? 0.85f : 0.65f);
                    }
                }
                _strikeActive = false;
            }
        }

        // Fallback single burst if ever triggered via non-channel TrySecondaryAttack
        protected override void OnSecondaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;
            EnsureParticleRigs();

            Vector3 origin = owner.position + Vector3.up * 1.12f;
            Vector3 forward = aimPoint - origin;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = owner.forward;
            forward.Normalize();

            _lastAimDirection = forward;
            _attackLightFlash = 1.0f;
            GameplayVfx.SpawnFireThrustBurst(GetLitTipPosition(), forward, flameConeRange * 0.65f);
            ApplyFlamethrowerConeTick(owner, origin, forward);
        }

        // =====================================================================
        //  RMB SECONDARY: REAL PARTICLE SYSTEM MANA FLAMETHROWER ("LLAMARADA")
        // =====================================================================

        public override bool TrySecondaryChannel(
            Transform owner,
            Vector3 aimPoint,
            ThirdPersonOrbitCamera orbitCam,
            float dt,
            HeroCombatAndLoadout combat)
        {
            if (owner == null || combat == null)
            {
                StopSecondaryChannel();
                return false;
            }

            EnsureParticleRigs();

            float requiredThisFrame = manaCostPerSecond * dt;
            if (!_isActivelyBlowing && !combat.HasMana(minManaToStartChannel))
            {
                return false;
            }

            if (!combat.TryConsumeMana(requiredThisFrame))
            {
                StopSecondaryChannel();
                return false;
            }

            Vector3 origin = owner.position + Vector3.up * 1.12f;
            Vector3 blowDir = aimPoint - origin;
            blowDir.y = 0f;
            if (blowDir.sqrMagnitude < 0.001f) blowDir = owner.forward;
            blowDir.Normalize();
            _lastAimDirection = blowDir;

            if (!_isActivelyBlowing)
            {
                CancelPendingStrike();
                CancelProceduralMotion();
                _isActivelyBlowing = true;
                _channelDamageTimer = 0f; // Instant first flame tick on press!

                // Pause gentle idle smoke wisps and ignite the roaring 4-layer ParticleSystem Flamethrower!
                SetParticlePlaying(_ambientSmokePs, false);
                SetParticlePlaying(_ambientEmberPs, false);
                OrientFlamethrowerPivot(blowDir);
                SetFlamethrowerEmission(true);
                if (Feedback)
                {
                    Feedback.Attack(true);
                    Feedback.Release(this, true);
                }
            }
            else
            {
                OrientFlamethrowerPivot(blowDir);
            }

            // Tilt and hold the Giant Cigarette forward with lively pressure rumble!
            SetChannelPose(true, new Vector3(0f, 0.20f, 0.08f), new Vector3(24f, 0f, -10f));

            // Rapid flamethrower damage & burn/choke ticks every 0.14s!
            _channelDamageTimer -= dt;
            if (_channelDamageTimer <= 0f)
            {
                _channelDamageTimer = Mathf.Max(0f, _channelDamageTimer + Mathf.Max(0.06f, flameTickInterval));
                int hits = ApplyFlamethrowerConeTick(owner, origin, blowDir);
                if (orbitCam != null)
                {
                    orbitCam.AddShake(hits > 0 ? 0.10f : 0.035f);
                    orbitCam.AddRecoilKick(hits > 0 ? 0.55f : 0.30f, hits > 0 ? 0.72f : 0.40f);
                }
            }

            return true;
        }

        public override void StopSecondaryChannel()
        {
            if (_isActivelyBlowing)
            {
                _isActivelyBlowing = false;
                SetFlamethrowerEmission(false);
                if (isActiveAndEnabled)
                {
                    SetParticlePlaying(_ambientSmokePs, true);
                    SetParticlePlaying(_ambientEmberPs, true);
                }
            }
            SetChannelPose(false, Vector3.zero, Vector3.zero);
            base.StopSecondaryChannel();
        }

        // =====================================================================
        //  COMBAT HIT DETECTION (LIVE SWING SWEEP, THRUST POKE, FLAMETHROWER)
        // =====================================================================

        private int ApplyFireSwingSweep(Transform owner, Vector3 origin, Vector3 forward, Vector3 tipPos, float sweepProgress)
        {
            int count = Query.Gather(origin, swingRange + 0.45f, out var cols);
            float halfArc = swingArcDegrees * 0.5f;
            float sweptEdgeAngle = Mathf.Lerp(halfArc, -halfArc, sweepProgress);
            float activeMinAngle = sweepProgress >= 0.98f ? -halfArc : Mathf.Max(-halfArc, sweptEdgeAngle - 18f);
            float tipRadiusSq = tipContactRadius * tipContactRadius;
            Vector3 segStart = _hasLastTipWorldPos ? _lastTipWorldPos : tipPos;
            int newlyHit = 0;

            for (int i = 0; i < count; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || _strikeHitEnemies.Contains(enemy)) continue;

                Vector3 enemyPos = enemy.EnemyTransform.position;
                Vector3 toEnemy = enemyPos - owner.position;
                toEnemy.y = 0f;
                float dist = toEnemy.magnitude;
                if (dist > swingRange + 0.45f) continue;

                Vector3 enemyTorso = enemyPos + Vector3.up * 1.05f;
                bool touchedByTip = DistancePointToSegmentSq(enemyTorso, segStart, tipPos) <= tipRadiusSq;

                bool inSweptArc;
                if (dist <= 0.85f)
                {
                    inSweptArc = touchedByTip || sweepProgress >= 0.25f;
                }
                else
                {
                    Vector3 dirToEnemy = toEnemy / dist;
                    float signedAngle = Vector3.SignedAngle(forward, dirToEnemy, Vector3.up);
                    inSweptArc = (signedAngle <= halfArc + 4f && signedAngle >= activeMinAngle);
                }

                if (!inSweptArc && !touchedByTip) continue;
                if (!Query.Visible(owner, origin, enemy) || !_strikeHitEnemies.Add(enemy)) continue;

                if (!_strikeMultipliersResolved)
                {
                    _strikeMultipliersResolved = true;
                    var combat = owner.GetComponent<HeroCombatAndLoadout>();
                    if (combat != null)
                    {
                        _strikeFireMultiplier = combat.GetFireDamageMultiplier();
                        _strikeCritMultiplier = combat.ConsumeNachoThirdHitMultiplier();
                    }
                }

                Vector3 pushDir = dist > 0.1f
                    ? Vector3.Slerp(forward, toEnemy / dist, 0.40f).normalized
                    : forward;
                Vector3 impulse = pushDir * swingKnockback + Vector3.up * swingUpwardLift;

                enemy.TakeFireHit(swingDamage * _strikeFireMultiplier * _strikeCritMultiplier, impulse, localAttack: true);
                enemy.ApplyBurn(swingBurnDps * _strikeFireMultiplier, swingBurnDuration);

                Vector3 hitPoint = Vector3.Lerp(enemyTorso, tipPos, 0.22f);
                GameplayVfx.SpawnFireImpactBurst(hitPoint, flameCount: 7, sparkCount: 12);
                newlyHit++;
            }

            return newlyHit;
        }

        private int ApplyFireThrustSweep(Transform owner, Vector3 origin, Vector3 forward, Vector3 tipPos, float sweepProgress)
        {
            Vector3 probeCenter = origin + forward * (thrustRange * 0.50f);
            int count = Query.Gather(probeCenter, thrustRange * 0.65f, out var cols);
            float minDot = Mathf.Cos(thrustHalfAngleDegrees * Mathf.Deg2Rad);
            float activeReach = Mathf.Lerp(thrustRange * 0.48f, thrustRange + 0.45f, Mathf.Clamp01(sweepProgress * 1.25f));
            float tipRadiusSq = tipContactRadius * tipContactRadius;
            Vector3 segStart = _hasLastTipWorldPos ? _lastTipWorldPos : tipPos;
            int newlyHit = 0;

            for (int i = 0; i < count; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || _strikeHitEnemies.Contains(enemy)) continue;

                Vector3 enemyPos = enemy.EnemyTransform.position;
                Vector3 toEnemy = enemyPos - owner.position;
                toEnemy.y = 0f;
                float dist = toEnemy.magnitude;
                if (dist > thrustRange + 0.45f) continue;

                Vector3 enemyTorso = enemyPos + Vector3.up * 1.05f;
                bool touchedByTip = DistancePointToSegmentSq(enemyTorso, segStart, tipPos) <= tipRadiusSq;

                bool inThrustCone = dist <= activeReach;
                if (inThrustCone && dist > 0.75f)
                {
                    Vector3 dirToEnemy = toEnemy / dist;
                    if (Vector3.Dot(forward, dirToEnemy) < minDot)
                    {
                        inThrustCone = false;
                    }
                }

                if (!inThrustCone && !touchedByTip) continue;
                if (!Query.Visible(owner, origin, enemy) || !_strikeHitEnemies.Add(enemy)) continue;

                if (!_strikeMultipliersResolved)
                {
                    _strikeMultipliersResolved = true;
                    var combat = owner.GetComponent<HeroCombatAndLoadout>();
                    if (combat != null)
                    {
                        _strikeFireMultiplier = combat.GetFireDamageMultiplier();
                        _strikeCritMultiplier = combat.ConsumeNachoThirdHitMultiplier();
                    }
                }

                Vector3 pushDir = dist > 0.1f
                    ? Vector3.Slerp(forward, toEnemy / dist, 0.25f).normalized
                    : forward;
                Vector3 impulse = pushDir * thrustKnockback + Vector3.up * thrustUpwardLift;

                enemy.TakeFireHit(thrustDamage * _strikeFireMultiplier * _strikeCritMultiplier, impulse, localAttack: true);
                enemy.ApplyBurn(thrustBurnDps * _strikeFireMultiplier, thrustBurnDuration);

                Vector3 hitPoint = Vector3.Lerp(enemyTorso, tipPos, 0.25f);
                GameplayVfx.SpawnFireImpactBurst(hitPoint, flameCount: 9, sparkCount: 16);
                newlyHit++;
            }

            return newlyHit;
        }

        private static float DistancePointToSegmentSq(Vector3 point, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 0.00001f) return (point - a).sqrMagnitude;
            float proj = Mathf.Clamp01(Vector3.Dot(point - a, ab) / lenSq);
            Vector3 closest = a + ab * proj;
            return (point - closest).sqrMagnitude;
        }

        private int ApplyFlamethrowerConeTick(Transform owner, Vector3 origin, Vector3 forward)
        {
            Vector3 probeCenter = origin + forward * (flameConeRange * 0.52f);
            int count = Query.Gather(probeCenter, flameConeRange * 0.58f, out var cols);
            var hitEnemies = _channelHits;
            hitEnemies.Clear();
            float minDot = Mathf.Cos(flameConeHalfAngleDegrees * Mathf.Deg2Rad);
            bool multResolved = false;
            float fireMult = 1f;
            float critMult = 1f;

            for (int i = 0; i < count; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || hitEnemies.Contains(enemy)) continue;

                Vector3 toEnemy = enemy.EnemyTransform.position - owner.position;
                toEnemy.y = 0f;
                float dist = toEnemy.magnitude;
                if (dist > flameConeRange + 0.5f) continue;

                if (dist > 0.95f)
                {
                    Vector3 dirToEnemy = toEnemy / dist;
                    if (Vector3.Dot(forward, dirToEnemy) < minDot) continue;
                }

                if (!Query.Visible(owner, origin, enemy)) continue;
                hitEnemies.Add(enemy);
                if (!multResolved)
                {
                    multResolved = true;
                    var combat = owner.GetComponent<HeroCombatAndLoadout>();
                    if (combat != null)
                    {
                        fireMult = combat.GetFireDamageMultiplier();
                        critMult = combat.ConsumeNachoThirdHitMultiplier();
                    }
                }

                Vector3 pushDir = dist > 0.2f
                    ? Vector3.Slerp(forward, toEnemy / dist, 0.25f).normalized
                    : forward;
                Vector3 impulse = pushDir * flamePushback + Vector3.up * 0.6f;

                enemy.TakeFireHit(flameDamagePerTick * fireMult * critMult, impulse, flameSlowDuration, flameSlowMultiplier, localAttack: true);
                enemy.ApplyBurn(flameBurnDps * fireMult, flameBurnDuration);

                if (Random.value < 0.45f)
                {
                    GameplayVfx.SpawnFireImpactBurst(
                        enemy.EnemyTransform.position + Vector3.up * 1.05f,
                        flameCount: 4,
                        sparkCount: 6);
                }
            }

            return hitEnemies.Count;
        }

        // =====================================================================
        //  REAL UNITY PARTICLE SYSTEM FLAMETHROWER + AMBIENT LIT TIP RIG
        // =====================================================================

        private void EnsureParticleRigs()
        {
            if (_vfxInitialized) return;
            _vfxInitialized = true;

            if (tipSocket == null)
            {
                tipSocket = FindChildByName(transform, "TipSocket");
            }

            var rootGo = new GameObject("Cigarette_TipParticleRig");
            if (tipSocket != null)
            {
                rootGo.transform.SetParent(tipSocket, false);
                rootGo.transform.localPosition = Vector3.zero;
                rootGo.transform.localRotation = Quaternion.identity;
            }
            else
            {
                rootGo.transform.SetParent(transform, false);
                rootGo.transform.localPosition = new Vector3(0f, 1.38f, 0f);
                rootGo.transform.localRotation = Quaternion.identity;
            }
            _tipVfxRoot = rootGo.transform;

            var pivotGo = new GameObject("FlamethrowerAimPivot");
            pivotGo.transform.SetParent(_tipVfxRoot, false);
            pivotGo.transform.localPosition = Vector3.zero;
            pivotGo.transform.localRotation = Quaternion.identity;
            _flamethrowerAimPivot = pivotGo.transform;

            Material fireAlphaMat = GameplayVfx.LoadFireFlameAlphaMaterial();
            Material fireAddMat = GameplayVfx.LoadFireFlameAdditiveMaterial();
            Material smokeMat = GameplayVfx.LoadSmokePlumeAlphaMaterial();
            Material emberMat = GameplayVfx.LoadEmberSparkAdditiveMaterial();

            BuildAmbientLitTipSystems(smokeMat, emberMat);
            BuildFlamethrowerSystems(fireAlphaMat, fireAddMat, smokeMat, emberMat);
            BuildTipFireLight();

            SetParticlePlaying(_ambientSmokePs, true);
            SetParticlePlaying(_ambientEmberPs, true);
            SetFlamethrowerEmission(false);
        }

        private void BuildAmbientLitTipSystems(Material smokeMat, Material emberMat)
        {
            // 1. Gentle rising cigarette smoke wisps from the lit tip
            var smokeGo = new GameObject("PS_TipAmbientSmoke");
            smokeGo.transform.SetParent(_tipVfxRoot, false);
            _ambientSmokePs = smokeGo.AddComponent<ParticleSystem>();
            _ambientSmokePs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            {
                var m = _ambientSmokePs.main;
                m.loop = true;
                m.playOnAwake = false;
                m.simulationSpace = ParticleSystemSimulationSpace.World;
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.35f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
                m.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.24f);
                m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                m.gravityModifier = -0.14f;
                m.maxParticles = 32;

                var em = _ambientSmokePs.emission;
                em.enabled = true;
                em.rateOverTime = 8f;

                var sh = _ambientSmokePs.shape;
                sh.enabled = true;
                sh.shapeType = ParticleSystemShapeType.Sphere;
                sh.radius = 0.05f;

                var col = _ambientSmokePs.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(0.86f, 0.85f, 0.84f), 0f),
                        new GradientColorKey(new Color(0.68f, 0.69f, 0.72f), 1f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(0f, 0f),
                        new GradientAlphaKey(0.46f, 0.18f),
                        new GradientAlphaKey(0f, 1f)
                    });
                col.color = new ParticleSystem.MinMaxGradient(g);

                var size = _ambientSmokePs.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0f, 0.45f),
                    new Keyframe(0.55f, 1.25f),
                    new Keyframe(1f, 2.0f)));

                var noise = _ambientSmokePs.noise;
                noise.enabled = true;
                noise.strength = 0.25f;
                noise.frequency = 1.5f;

                ConfigureParticleRenderer(_ambientSmokePs, smokeMat, stretched: false);
            }

            // 2. Tiny glowing ember cinders drifting off the lit cherry tip
            var emberGo = new GameObject("PS_TipAmbientEmbers");
            emberGo.transform.SetParent(_tipVfxRoot, false);
            _ambientEmberPs = emberGo.AddComponent<ParticleSystem>();
            _ambientEmberPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            {
                var m = _ambientEmberPs.main;
                m.loop = true;
                m.playOnAwake = false;
                m.simulationSpace = ParticleSystemSimulationSpace.World;
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 1.15f);
                m.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
                m.gravityModifier = -0.10f;
                m.maxParticles = 24;

                var em = _ambientEmberPs.emission;
                em.enabled = true;
                em.rateOverTime = 5f;

                var sh = _ambientEmberPs.shape;
                sh.enabled = true;
                sh.shapeType = ParticleSystemShapeType.Sphere;
                sh.radius = 0.06f;

                var col = _ambientEmberPs.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(1.0f, 0.92f, 0.45f), 0f),
                        new GradientColorKey(new Color(1.0f, 0.36f, 0.04f), 1f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(1f, 0f),
                        new GradientAlphaKey(0f, 1f)
                    });
                col.color = new ParticleSystem.MinMaxGradient(g);

                ConfigureParticleRenderer(_ambientEmberPs, emberMat, stretched: true, velocityScale: 0.03f, lengthScale: 1.4f);
            }
        }

        private void BuildFlamethrowerSystems(Material fireAlphaMat, Material fireAddMat, Material smokeMat, Material emberMat)
        {
            // 1. Saturated Alpha Flame Body (vivid deep orange -> crimson tongues that read clearly even in sunny Salou daylight!)
            var alphaGo = new GameObject("PS_Flamethrower_BodyAlpha");
            alphaGo.transform.SetParent(_flamethrowerAimPivot, false);
            _flamethrowerAlphaPs = alphaGo.AddComponent<ParticleSystem>();
            _flamethrowerAlphaPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            {
                var m = _flamethrowerAlphaPs.main;
                m.loop = true;
                m.playOnAwake = false;
                m.simulationSpace = ParticleSystemSimulationSpace.World;
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.46f, 0.68f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(11.5f, 15.8f);
                m.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.56f);
                m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                m.gravityModifier = -0.14f;
                m.maxParticles = 128;

                var em = _flamethrowerAlphaPs.emission;
                em.enabled = true;
                em.rateOverTime = 62f;

                var sh = _flamethrowerAlphaPs.shape;
                sh.enabled = true;
                sh.shapeType = ParticleSystemShapeType.Cone;
                sh.angle = 13f;
                sh.radius = 0.08f;

                var col = _flamethrowerAlphaPs.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(1.00f, 0.90f, 0.26f), 0.00f),
                        new GradientColorKey(new Color(1.00f, 0.45f, 0.04f), 0.34f),
                        new GradientColorKey(new Color(0.86f, 0.14f, 0.02f), 0.72f),
                        new GradientColorKey(new Color(0.28f, 0.04f, 0.02f), 1.00f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(0.00f, 0.00f),
                        new GradientAlphaKey(0.92f, 0.10f),
                        new GradientAlphaKey(0.74f, 0.62f),
                        new GradientAlphaKey(0.00f, 1.00f)
                    });
                col.color = new ParticleSystem.MinMaxGradient(g);

                var size = _flamethrowerAlphaPs.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0.00f, 0.45f),
                    new Keyframe(0.45f, 1.75f),
                    new Keyframe(1.00f, 2.35f)));

                var rot = _flamethrowerAlphaPs.rotationOverLifetime;
                rot.enabled = true;
                rot.z = new ParticleSystem.MinMaxCurve(-2.8f, 2.8f);

                var noise = _flamethrowerAlphaPs.noise;
                noise.enabled = true;
                noise.strength = 0.85f;
                noise.frequency = 1.9f;
                noise.scrollSpeed = 1.8f;

                ConfigureParticleRenderer(_flamethrowerAlphaPs, fireAlphaMat, stretched: false);
            }

            // 2. Blazing Bright Yellow-Orange Additive Inner Flame Core
            var addGo = new GameObject("PS_Flamethrower_CoreAdditive");
            addGo.transform.SetParent(_flamethrowerAimPivot, false);
            _flamethrowerAdditivePs = addGo.AddComponent<ParticleSystem>();
            _flamethrowerAdditivePs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            {
                var m = _flamethrowerAdditivePs.main;
                m.loop = true;
                m.playOnAwake = false;
                m.simulationSpace = ParticleSystemSimulationSpace.World;
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.50f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(12.5f, 16.8f);
                m.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.40f);
                m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                m.gravityModifier = -0.08f;
                m.maxParticles = 96;

                var em = _flamethrowerAdditivePs.emission;
                em.enabled = true;
                em.rateOverTime = 48f;

                var sh = _flamethrowerAdditivePs.shape;
                sh.enabled = true;
                sh.shapeType = ParticleSystemShapeType.Cone;
                sh.angle = 9f;
                sh.radius = 0.06f;

                var col = _flamethrowerAdditivePs.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(1.00f, 0.98f, 0.72f), 0.00f),
                        new GradientColorKey(new Color(1.00f, 0.72f, 0.14f), 0.35f),
                        new GradientColorKey(new Color(1.00f, 0.28f, 0.02f), 0.78f),
                        new GradientColorKey(new Color(0.40f, 0.04f, 0.00f), 1.00f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(0.00f, 0.00f),
                        new GradientAlphaKey(0.95f, 0.10f),
                        new GradientAlphaKey(0.55f, 0.62f),
                        new GradientAlphaKey(0.00f, 1.00f)
                    });
                col.color = new ParticleSystem.MinMaxGradient(g);

                var size = _flamethrowerAdditivePs.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0.00f, 0.45f),
                    new Keyframe(0.45f, 1.45f),
                    new Keyframe(1.00f, 0.35f)));

                ConfigureParticleRenderer(_flamethrowerAdditivePs, fireAddMat, stretched: false);
            }

            // 3. Thick Billowing Warm/Dark Cigarette Smoke Plumes surging across the 8.5m cone!
            var smokeGo = new GameObject("PS_Flamethrower_SmokePlume");
            smokeGo.transform.SetParent(_flamethrowerAimPivot, false);
            smokeGo.transform.localPosition = new Vector3(0f, 0f, 0.35f);
            _flamethrowerSmokePs = smokeGo.AddComponent<ParticleSystem>();
            _flamethrowerSmokePs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            {
                var m = _flamethrowerSmokePs.main;
                m.loop = true;
                m.playOnAwake = false;
                m.simulationSpace = ParticleSystemSimulationSpace.World;
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.75f, 1.15f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(8.5f, 13.0f);
                m.startSize = new ParticleSystem.MinMaxCurve(0.42f, 0.68f);
                m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                m.gravityModifier = -0.22f;
                m.maxParticles = 84;

                var em = _flamethrowerSmokePs.emission;
                em.enabled = true;
                em.rateOverTime = 30f;

                var sh = _flamethrowerSmokePs.shape;
                sh.enabled = true;
                sh.shapeType = ParticleSystemShapeType.Cone;
                sh.angle = 18f;
                sh.radius = 0.14f;

                var col = _flamethrowerSmokePs.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(0.84f, 0.66f, 0.48f), 0.00f),
                        new GradientColorKey(new Color(0.56f, 0.54f, 0.54f), 0.40f),
                        new GradientColorKey(new Color(0.24f, 0.24f, 0.26f), 1.00f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(0.00f, 0.00f),
                        new GradientAlphaKey(0.56f, 0.22f),
                        new GradientAlphaKey(0.42f, 0.68f),
                        new GradientAlphaKey(0.00f, 1.00f)
                    });
                col.color = new ParticleSystem.MinMaxGradient(g);

                var size = _flamethrowerSmokePs.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0.00f, 0.65f),
                    new Keyframe(0.45f, 1.85f),
                    new Keyframe(1.00f, 2.85f)));

                var noise = _flamethrowerSmokePs.noise;
                noise.enabled = true;
                noise.strength = 0.95f;
                noise.frequency = 1.2f;
                noise.scrollSpeed = 0.9f;

                ConfigureParticleRenderer(_flamethrowerSmokePs, smokeMat, stretched: false);
            }

            // 4. Crackling Sizzling Glowing Ember Sparks
            var emberGo = new GameObject("PS_Flamethrower_Embers");
            emberGo.transform.SetParent(_flamethrowerAimPivot, false);
            _flamethrowerEmberPs = emberGo.AddComponent<ParticleSystem>();
            _flamethrowerEmberPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            {
                var m = _flamethrowerEmberPs.main;
                m.loop = true;
                m.playOnAwake = false;
                m.simulationSpace = ParticleSystemSimulationSpace.World;
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.62f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(13.5f, 19.5f);
                m.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.13f);
                m.gravityModifier = 0.28f;
                m.maxParticles = 96;

                var em = _flamethrowerEmberPs.emission;
                em.enabled = true;
                em.rateOverTime = 40f;

                var sh = _flamethrowerEmberPs.shape;
                sh.enabled = true;
                sh.shapeType = ParticleSystemShapeType.Cone;
                sh.angle = 17f;
                sh.radius = 0.08f;

                var col = _flamethrowerEmberPs.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(1.00f, 0.98f, 0.72f), 0.00f),
                        new GradientColorKey(new Color(1.00f, 0.58f, 0.08f), 0.50f),
                        new GradientColorKey(new Color(0.92f, 0.18f, 0.02f), 1.00f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(1.00f, 0.00f),
                        new GradientAlphaKey(0.90f, 0.65f),
                        new GradientAlphaKey(0.00f, 1.00f)
                    });
                col.color = new ParticleSystem.MinMaxGradient(g);

                var noise = _flamethrowerEmberPs.noise;
                noise.enabled = true;
                noise.strength = 1.2f;
                noise.frequency = 3.2f;

                ConfigureParticleRenderer(_flamethrowerEmberPs, emberMat, stretched: true, velocityScale: 0.06f, lengthScale: 1.9f);
            }
        }

        private void BuildTipFireLight()
        {
            var lightGo = new GameObject("Light_CigaretteFireGlow");
            lightGo.transform.SetParent(_tipVfxRoot, false);
            lightGo.transform.localPosition = Vector3.zero;
            _tipFireLight = lightGo.AddComponent<Light>();
            _tipFireLight.type = LightType.Point;
            _tipFireLight.color = new Color(1.0f, 0.50f, 0.10f);
            _tipFireLight.range = 2.6f;
            _tipFireLight.intensity = 0.95f;
            _tipFireLight.shadows = LightShadows.None;
        }

        private void OrientFlamethrowerPivot(Vector3 worldAimDir)
        {
            if (_flamethrowerAimPivot == null) return;
            if (worldAimDir.sqrMagnitude > 0.0001f)
            {
                _flamethrowerAimPivot.rotation = Quaternion.LookRotation(worldAimDir.normalized, Vector3.up);
            }
        }

        private void UpdateTipLightAndAim(float dt)
        {
            if (_isActivelyBlowing)
            {
                OrientFlamethrowerPivot(_lastAimDirection);
            }

            if (_tipFireLight == null) return;

            _lightFlickerPhase += dt * (_isActivelyBlowing ? 28f : 11f);
            float flicker = 0.85f
                + Mathf.Sin(_lightFlickerPhase) * 0.12f
                + Mathf.Sin(_lightFlickerPhase * 2.1f + 0.8f) * 0.08f;

            float targetIntensity;
            float targetRange;
            if (_isActivelyBlowing)
            {
                targetIntensity = 5.8f * flicker;
                targetRange = 9.5f;
            }
            else if (_attackLightFlash > 0.01f)
            {
                targetIntensity = Mathf.Lerp(0.95f, 4.4f, _attackLightFlash) * flicker;
                targetRange = Mathf.Lerp(2.6f, 6.2f, _attackLightFlash);
            }
            else
            {
                targetIntensity = 0.95f * flicker;
                targetRange = 2.6f;
            }

            _tipFireLight.intensity = Mathf.Lerp(_tipFireLight.intensity, targetIntensity, 1f - Mathf.Exp(-18f * dt));
            _tipFireLight.range = Mathf.Lerp(_tipFireLight.range, targetRange, 1f - Mathf.Exp(-14f * dt));
        }

        private void SetFlamethrowerEmission(bool active)
        {
            SetParticlePlaying(_flamethrowerAlphaPs, active);
            SetParticlePlaying(_flamethrowerAdditivePs, active);
            SetParticlePlaying(_flamethrowerSmokePs, active);
            SetParticlePlaying(_flamethrowerEmberPs, active);
        }

        private static void SetParticlePlaying(ParticleSystem ps, bool active)
        {
            if (ps == null) return;
            if (active)
            {
                if (!ps.isPlaying) ps.Play(false);
            }
            else
            {
                if (ps.isPlaying) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private static void ConfigureParticleRenderer(
            ParticleSystem ps,
            Material mat,
            bool stretched,
            float velocityScale = 0.05f,
            float lengthScale = 1.6f)
        {
            var psr = ps.GetComponent<ParticleSystemRenderer>();
            if (psr == null) return;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            psr.alignment = ParticleSystemRenderSpace.View;
            if (stretched)
            {
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.velocityScale = velocityScale;
                psr.lengthScale = lengthScale;
            }
            else
            {
                psr.renderMode = ParticleSystemRenderMode.Billboard;
            }
        }

        private static Transform FindChildByName(Transform root, string targetName)
        {
            if (root == null) return null;
            foreach (Transform child in root)
            {
                if (child.name == targetName) return child;
                Transform nested = FindChildByName(child, targetName);
                if (nested != null) return nested;
            }
            return null;
        }
    }
}
