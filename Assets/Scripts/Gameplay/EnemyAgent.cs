using System;
using Orcos4.Multiplayer;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Animated Quaternius Humanoid enemy agent marching along Port de Salou's Gasolinera / Barco DORIMAR route
    /// toward La Terrassa del Nautic (Rift_Terraza_Nautic).
    /// Supports barricade funneling & attacking, frost/tar/smoke slows, fiery Burn DOT, strict concrete-only
    /// grounding (never walks on water; falls with real gravity into the sea for instant Splash KOs!),
    /// physics knockback, hit flash, and death cleanup.
    /// </summary>
    [RequireComponent(typeof(CapsuleCollider))]
    [RequireComponent(typeof(Rigidbody))]
    public class EnemyAgent : MonoBehaviour, IDamageableEnemy
    {
        [Header("Enemy Stats")]
        public string displayName = "Orc Warrior";
        public float maxHealth = 155f;
        public float moveSpeed = 3.5f;
        public int goldReward = 55;
        public int riftDamage = 1;
        public float knockbackMultiplier = 1.0f;
        public int waterSplashBonusGold = 15;
        public float waterSurfaceY = 0.0f;
        public bool isHeavy;
        public bool isBoss;

        [Header("Barricade Interaction")]
        public float barricadeAttackDamage = 28f;
        public float barricadeAttackCooldown = 1.15f;

        [Header("Co-Op Sync (Managed Automatically)")]
        public int netId;
        public int enemyTypeIndex;
        public bool isRemoteControlled;

        private Vector3 _remoteTargetPos;
        private float _remoteTargetYaw;
        private bool _hasRemotePose;
        private SalouCoopManager _coop;

        private const float MinSolidGroundY = 1.0f;
        private const float SeaFallGravity = 18.0f;
        private const float MaxSpawnJitterRadius = 0.8f;
        private const float TarFireSynergyMultiplier = 1.35f;
        private const float BossWarCryInterval = 9.0f;
        private const float BossWarCryRadius = 12.0f;
        private const float BossWarCrySpeedMultiplier = 1.22f;
        private const float BossWarCryDuration = 4.0f;

        private Rigidbody _rb;
        private CapsuleCollider _col;
        private Animator _animator;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;

        private Vector3[] _routeWaypoints;
        private int _currentWaypointIndex;
        private SalouWaveManager _waveManager;
        private PlaytestHUD _hud;
        private SalouAudioSettings _audioSettings;
        private AudioSource _hitSfxSource;
        private readonly AudioClip[] _hitImpactClips = new AudioClip[3];
        private AudioClip _hitFireClip;
        private bool _hitSfxLoaded;
        private float _hitSfxCooldown;

        private float _health;
        private bool _isDead;
        private bool _isRagdolled;
        private bool _drowned;
        private float _ragdollTimer;
        private float _stillTimer;
        private float _hitFlashTimer;
        private float _staggerTimer;
        private float _staggerCooldown = 0.45f;
        private bool _suppressStagger;
        private float _staggerCooldownTimer;
        private readonly RaycastHit[] _probeHits = new RaycastHit[16];
        private readonly float[] _detourAngles = { -28f, 28f, -55f, 55f, -85f, 85f };
        private float _laneOffset;

        public float HealthBarHeight => _col != null
            ? _col.bounds.max.y - transform.position.y + 0.19f
            : 2.1f;
        private float _slowTimer;
        private float _slowFactor = 1f;
        private float _tarTimer;
        private float _burnTimer;
        private float _burnDps;
        private float _burnTickAccum;
        private float _burnFlinchTimer;
        private float _burnPulsePhase;
        private BurningFireVfxRig _burnVfxRig;
        private float _warCryTimer;
        private float _warCryBoostTimer;
        private float _warCrySpeedMultiplier = 1f;
        private float _verticalFallVelocity;
        private float _barricadeAttackTimer;
        private float _deathCleanupTimer;
        private bool _reportedCompletion;

        // Cached prefab base stats so ApplyBalanceScaling is always clean & idempotent
        private float _baseMaxHealth;
        private float _baseMoveSpeed;
        private int _baseGoldReward;
        private Vector3 _baseLocalScale = Vector3.one;
        private bool _baseStatsCaptured;

        // Runtime Boss aura child visuals & owned resources (destroyed with enemy)
        private Transform _bossAuraRoot;
        private Transform _bossAuraOuterRing;
        private Transform _bossAuraInnerRing;
        private Light _bossAuraLight;
        private Mesh _bossOuterRingMesh;
        private Mesh _bossInnerRingMesh;
        private Material _bossOuterRingMat;
        private Material _bossInnerRingMat;
        private float _bossAuraPulsePhase;

        // Instance Animator parameter hashes (zero static mutable fields!)
        private int _speedHash;
        private int _triggerHitHash;
        private int _triggerDeathHash;
        private bool _hasSpeedParam;
        private bool _hasHitTrigger;
        private bool _hasDeathTrigger;

        public Transform EnemyTransform => transform;
        public string DisplayName => displayName;
        public float Health => _health;
        public float MaxHealth => maxHealth;
        public float HealthNormalized => maxHealth > 0.001f ? Mathf.Clamp01(_health / maxHealth) : 0f;
        public bool IsDead => _isDead;
        public bool IsSlowed => _slowTimer > 0f;
        public bool IsBurning => _burnTimer > 0f;
        public bool IsHeavy => isHeavy || isBoss;
        public bool IsBoss => isBoss;
        public bool IsTarred => _tarTimer > 0f;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _col = GetComponent<CapsuleCollider>();
            _animator = GetComponentInChildren<Animator>();
            _renderers = GetComponentsInChildren<Renderer>();
            _mpb = new MaterialPropertyBlock();

            CaptureBaseStats();
            ApplyArchetypeBalanceDefaults(useEnemyTypeIndex: false);

            CacheAnimatorParams();
            ConfigureRigidbodyKinematic();
            _health = maxHealth;
        }

        private void OnDestroy()
        {
            if (_bossOuterRingMesh != null) Destroy(_bossOuterRingMesh);
            if (_bossInnerRingMesh != null) Destroy(_bossInnerRingMesh);
            if (_bossOuterRingMat != null) Destroy(_bossOuterRingMat);
            if (_bossInnerRingMat != null) Destroy(_bossInnerRingMat);
        }

        private void CaptureBaseStats()
        {
            if (_baseStatsCaptured) return;
            _baseMaxHealth = maxHealth;
            _baseMoveSpeed = moveSpeed;
            _baseGoldReward = goldReward;
            _baseLocalScale = transform.localScale;
            _baseStatsCaptured = true;
        }

        private void ApplyArchetypeBalanceDefaults(bool useEnemyTypeIndex)
        {
            CaptureBaseStats();

            bool isBrute = (useEnemyTypeIndex && enemyTypeIndex == 3) || _baseMaxHealth >= 300f;
            bool isWarrior = !isBrute && ((useEnemyTypeIndex && enemyTypeIndex == 2) || _baseMaxHealth >= 120f);
            bool isGoblin = !isBrute && !isWarrior && ((useEnemyTypeIndex && enemyTypeIndex == 1) || _baseMaxHealth >= 70f);

            if (isBoss)
            {
                isHeavy = true;
                knockbackMultiplier = 0.05f;
                barricadeAttackDamage = 160f;
            }
            else if (isBrute)
            {
                isHeavy = true;
                knockbackMultiplier = 0.22f;
                barricadeAttackDamage = 75f;
            }
            else if (isWarrior)
            {
                isHeavy = false;
                knockbackMultiplier = 1.0f;
                barricadeAttackDamage = 32f;
            }
            else if (isGoblin)
            {
                isHeavy = false;
                knockbackMultiplier = 1.0f;
                barricadeAttackDamage = 22f;
            }
            else
            {
                // Imp Runner
                isHeavy = false;
                knockbackMultiplier = 1.0f;
                barricadeAttackDamage = 14f;
            }
        }

        public void ApplyBalanceScaling(
            float hpMultiplier,
            float speedMultiplier,
            float goldMultiplier,
            bool asBoss = false,
            string bossDisplayName = null)
        {
            CaptureBaseStats();

            float hpMult = Mathf.Max(0.1f, hpMultiplier);
            float spdMult = Mathf.Max(0.25f, speedMultiplier);
            float goldMult = Mathf.Max(0f, goldMultiplier);

            isBoss = asBoss;
            ApplyArchetypeBalanceDefaults(useEnemyTypeIndex: true);

            if (asBoss)
            {
                isBoss = true;
                isHeavy = true;
                displayName = string.IsNullOrWhiteSpace(bossDisplayName) ? SalouWaveManager.BossTitle : bossDisplayName;
                maxHealth = Mathf.Max(1f, 1800f * hpMult);
                _health = maxHealth;
                moveSpeed = Mathf.Max(2.6f, (_baseMoveSpeed * spdMult) * 0.88f);
                riftDamage = 10;
                goldReward = Mathf.Max(1, Mathf.RoundToInt(250f * goldMult));
                barricadeAttackDamage = 160f;
                knockbackMultiplier = 0.05f;
                transform.localScale = _baseLocalScale * 1.55f;
                _warCryTimer = 5.5f;
                EnsureBossAuraVfx();
            }
            else
            {
                maxHealth = Mathf.Max(1f, _baseMaxHealth * hpMult);
                _health = maxHealth;
                moveSpeed = Mathf.Max(0.8f, _baseMoveSpeed * spdMult);
                goldReward = Mathf.Max(1, Mathf.RoundToInt(_baseGoldReward * goldMult));
                transform.localScale = _baseLocalScale;
            }
        }

        public void ApplyWarCrySpeedBoost(float speedMultiplier, float duration)
        {
            if (_isDead || duration <= 0f) return;
            _warCryBoostTimer = Mathf.Max(_warCryBoostTimer, duration);
            _warCrySpeedMultiplier = Mathf.Max(_warCrySpeedMultiplier, Mathf.Max(1f, speedMultiplier));
            UpdateVisualTint();
        }

        private void Start()
        {
            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_waveManager == null) _waveManager = FindAnyObjectByType<SalouWaveManager>();
        }

        public void InitializeRoute(Vector3[] waypoints, SalouWaveManager waveManager, float laneOffset = 0f)
        {
            _routeWaypoints = waypoints;
            _laneOffset = Mathf.Clamp(laneOffset, -0.8f, 0.8f);
            _waveManager = waveManager;
            _currentWaypointIndex = (waypoints != null && waypoints.Length > 1) ? 1 : 0;

            if (waypoints != null && waypoints.Length > 0)
            {
                // Clamp spawn jitter to <= 0.8m so enemies never spawn past the narrow Espigon edge!
                Vector3 wp0 = waypoints[0];
                Vector3 flatOffset = new Vector3(transform.position.x - wp0.x, 0f, transform.position.z - wp0.z);
                if (flatOffset.magnitude > MaxSpawnJitterRadius)
                {
                    flatOffset = flatOffset.normalized * MaxSpawnJitterRadius;
                }

                Vector3 clampedSpawn = new Vector3(wp0.x + flatOffset.x, wp0.y, wp0.z + flatOffset.z);
                if (TrySampleSolidGround(clampedSpawn, out float spawnGroundY))
                {
                    clampedSpawn.y = spawnGroundY;
                }
                else if (TrySampleSolidGround(wp0, out float wp0GroundY))
                {
                    clampedSpawn = new Vector3(wp0.x, wp0GroundY, wp0.z);
                }
                else
                {
                    clampedSpawn = wp0;
                }

                transform.position = clampedSpawn;
            }

            if (waypoints != null && waypoints.Length >= 2)
            {
                Vector3 dir = waypoints[1] - waypoints[0];
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.001f)
                {
                    transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                }
            }
        }

        /// <summary>
        /// Smoothly updates a living enemy's route mid-march when the player places or removes barricades!
        /// </summary>
        public void UpdateDynamicRoute(Vector3[] newWaypoints)
        {
            if (_isDead || _isRagdolled || newWaypoints == null || newWaypoints.Length < 2) return;
            _routeWaypoints = newWaypoints;
            _currentWaypointIndex = 1;
            _stillTimer = 0f;
        }

        private void CacheAnimatorParams()
        {
            _speedHash = Animator.StringToHash("Speed");
            _triggerHitHash = Animator.StringToHash("TriggerHit");
            _triggerDeathHash = Animator.StringToHash("TriggerDeath");

            _hasSpeedParam = false;
            _hasHitTrigger = false;
            _hasDeathTrigger = false;

            if (_animator == null || _animator.runtimeAnimatorController == null) return;
            _animator.applyRootMotion = false;

            AnimatorControllerParameter[] parameters = _animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                var p = parameters[i];
                if (p.nameHash == _speedHash && p.type == AnimatorControllerParameterType.Float) _hasSpeedParam = true;
                else if (p.nameHash == _triggerHitHash && p.type == AnimatorControllerParameterType.Trigger) _hasHitTrigger = true;
                else if (p.nameHash == _triggerDeathHash && p.type == AnimatorControllerParameterType.Trigger) _hasDeathTrigger = true;
                else if (p.nameHash == TriggerAttackHash && p.type == AnimatorControllerParameterType.Trigger) _hasAttackAnim = true;
                else if (p.nameHash == TriggerKnockHash && p.type == AnimatorControllerParameterType.Trigger) _hasKnockAnim = true;
                else if (p.nameHash == AttackSpeedHash && p.type == AnimatorControllerParameterType.Float) _hasAttackSpeed = true;
            }
            if (_animator.transform != transform)
            {
                _visual = _animator.transform;
                _visualBaseRotation = _visual.localRotation;
            }
        }

        // ---- Hit reactions: knockback slide, lean-away flinch, white-hot flash ----
        private static readonly int TriggerAttackHash = Animator.StringToHash("TriggerAttack");
        private static readonly int TriggerKnockHash = Animator.StringToHash("TriggerKnock");
        private static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");
        private const float MeleeHookContactSeconds = .254f; // Melee_Hook peaks at 54 % of 0.47 s
        private const float HitFlashSeconds = .15f;
        private bool _hasAttackAnim, _hasKnockAnim, _hasAttackSpeed;
        private Transform _visual;
        private Quaternion _visualBaseRotation;
        private Vector3 _knockVelocity;
        private Vector3 _flinchAxis = Vector3.right;
        private float _flinch;
        private bool _heroStrikeInterrupted;

        /// <summary>True when a hit staggered this enemy during its wind-up: the blow never lands.</summary>
        public bool HeroStrikeInterrupted => _heroStrikeInterrupted;

        private void React(Vector3 impulse, bool staggered)
        {
            Vector3 flat = new Vector3(impulse.x, 0f, impulse.z);
            float weight = isBoss ? .08f : isHeavy ? .17f : .36f;
            if (staggered) _knockVelocity += flat * weight;
            if (flat.sqrMagnitude > .01f)
            {
                // Lean away from the blow around the horizontal axis perpendicular to it (model space).
                Vector3 local = transform.InverseTransformDirection(flat.normalized);
                Vector3 axis = Vector3.Cross(Vector3.up, local);
                if (axis.sqrMagnitude > .001f) _flinchAxis = axis.normalized;
            }
            _flinch = Mathf.Max(_flinch, staggered ? 1f : .45f);
            if (staggered && _heroStrikeHold > 0f && !isBoss)
            {
                _heroStrikeInterrupted = true;
                _heroStrikeHold = 0f;
            }
        }

        private void UpdateReactions(float dt)
        {
            if (_knockVelocity.sqrMagnitude > .0004f && !_isRagdolled && !_isDead)
            {
                transform.position += _knockVelocity * dt;
                _knockVelocity *= Mathf.Exp(-9f * dt);
            }
            else _knockVelocity = Vector3.zero;
            _flinch = Mathf.MoveTowards(_flinch * Mathf.Exp(-7f * dt), 0f, dt * .2f);
            if (_hitFlashTimer > 0f) UpdateVisualTint();
        }

        private void LateUpdate()
        {
            if (!_visual || _isRagdolled) return;
            float max = isBoss ? 5f : isHeavy ? 9f : 16f;
            _visual.localRotation = _flinch > .001f
                ? Quaternion.AngleAxis(-max * _flinch, _flinchAxis) * _visualBaseRotation
                : _visualBaseRotation;
        }

        // ---- Melee against the local hero (scheduled by HeroVitals) ----
        private float _heroStrikeHold, _heroStrikeHoldTotal, _heroStrikeCooldown;
        private Vector3 _heroStrikeTarget;

        public bool CanStrikeHero => !_isDead && !_isRagdolled && !_drowned && _heroStrikeCooldown <= 0f && _heroStrikeHold <= 0f;
        public float HeroStrikeReach => isBoss ? 2.7f : isHeavy ? 2.1f : 1.6f;
        public float HeroStrikeWindup => isBoss ? .45f : isHeavy ? .38f : .28f;
        public float HeroStrikeDamage => isBoss ? 28f : isHeavy ? 20f : barricadeAttackDamage >= 32f ? 11f : barricadeAttackDamage >= 22f ? 8f : 5f;

        /// <summary>Stops the march, turns to the hero and leans into a blow; damage lands after the wind-up.</summary>
        public void BeginHeroStrike(Vector3 heroPosition)
        {
            _heroStrikeTarget = heroPosition;
            _heroStrikeHoldTotal = _heroStrikeHold = HeroStrikeWindup + .32f;
            _heroStrikeCooldown = isBoss ? 1.8f : isHeavy ? 1.55f : 1.1f + UnityEngine.Random.Range(0f, .4f);
            _heroStrikeInterrupted = false;
            if (_animator != null && _hasAttackAnim)
            {
                // Real swing: the clip's contact frame meets the moment HeroVitals resolves the damage.
                if (_hasAttackSpeed)
                    _animator.SetFloat(AttackSpeedHash, Mathf.Clamp(MeleeHookContactSeconds / Mathf.Max(.12f, HeroStrikeWindup - .05f), .5f, 1.6f));
                _animator.SetTrigger(TriggerAttackHash);
            }
        }

        private void UpdateHeroStrike(float dt)
        {
            _heroStrikeHold -= dt;
            Vector3 to = _heroStrikeTarget - transform.position;
            to.y = 0f;
            Quaternion upright = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            Quaternion face = to.sqrMagnitude > .01f ? Quaternion.LookRotation(to) : upright;
            Quaternion yaw = Quaternion.Slerp(upright, face, 1f - Mathf.Exp(-dt * 16f));
            float p = 1f - Mathf.Clamp01(_heroStrikeHold / Mathf.Max(.01f, _heroStrikeHoldTotal));
            float lean = _heroStrikeHold > 0f ? Mathf.Sin(p * Mathf.PI) * (_hasAttackAnim ? 4f : isHeavy ? 11f : 17f) : 0f;
            transform.rotation = yaw * Quaternion.Euler(lean, 0f, 0f);
            SetAnimSpeed(0f, dt);
        }

        /// <summary>Headshot flinch: a short stagger on non-boss enemies.</summary>
        /// <summary>Next TakeHit flinches without the full stagger (rapid rifle body shots must not stun-lock).</summary>
        public void SuppressNextStagger() => _suppressStagger = true;

        public void NotifyHeadshotReaction()
        {
            if (_isDead || _isRagdolled || isBoss) return;
            if (_animator != null && _hasHitTrigger) _animator.SetTrigger(_triggerHitHash);
        }

        public void ApplyContinuousSlow(float slowMultiplier, float duration)
        {
            if (_isDead) return;
            _slowTimer = Mathf.Max(_slowTimer, duration);
            float minSlow = isBoss ? 0.65f : 0.2f;
            _slowFactor = Mathf.Min(_slowFactor, Mathf.Clamp(slowMultiplier, minSlow, 1f));
            UpdateVisualTint();
        }

        public void ApplyTar(float duration, float slowFactor)
        {
            if (_isDead || duration <= 0f) return;
            _tarTimer = Mathf.Max(_tarTimer, duration);
            ApplyContinuousSlow(slowFactor, duration);
            UpdateVisualTint();
        }

        public void ApplyBurn(float damagePerSecond, float duration)
        {
            if (_isDead || damagePerSecond <= 0f || duration <= 0f) return;

            bool freshIgnition = _burnTimer <= 0f;
            _burnTimer = Mathf.Max(_burnTimer, duration);
            _burnDps = Mathf.Max(_burnDps, damagePerSecond);

            EnsureBurnVfxRig();
            if (isRemoteControlled)
            {
                if (_coop == null) _coop = FindAnyObjectByType<SalouCoopManager>();
                if (_coop != null && _coop.IsInRoom)
                {
                    _coop.QueueEnemyHitEvent(netId, 0f, Vector3.zero, 1f, 0f, damagePerSecond, duration);
                }
            }

            if (_burnVfxRig != null)
            {
                _burnVfxRig.SetBurning(true);
            }

            if (freshIgnition)
            {
                _burnFlinchTimer = UnityEngine.Random.Range(0.75f, 1.15f);
                if (!_isRagdolled && _animator != null && _hasHitTrigger)
                {
                    _animator.SetTrigger(_triggerHitHash);
                    _staggerTimer = Mathf.Max(_staggerTimer, 0.14f);
                }
            }

            UpdateVisualTint();
        }

        private void EnsureBurnVfxRig()
        {
            if (_burnVfxRig != null) return;

            float height = _col != null ? Mathf.Clamp(_col.height, 0.9f, 3.0f) : 1.75f;
            float torsoY = height * 0.54f;
            float rigScale = Mathf.Clamp(height / 1.75f, 0.72f, 1.45f);
            _burnVfxRig = GameplayVfx.CreateBurningCharacterRig(transform, new Vector3(0f, torsoY, 0f), rigScale);
        }

        public void TakeFireHit(float damage, Vector3 knockbackImpulse, float slowDuration = 0f, float slowFactor = 1f, bool localAttack = false)
        {
            if (_isDead) return;
            PlayImpactSfx(isFire: true);
            bool tarSynergy = IsTarred;
            float finalDamage = tarSynergy ? damage * TarFireSynergyMultiplier : damage;
            if (tarSynergy)
            {
                GameplayVfx.SpawnFireImpactBurst(transform.position + Vector3.up * 1.15f, flameCount: 3, sparkCount: 5);
            }
            TakeHit(finalDamage, knockbackImpulse, slowDuration, slowDuration > 0f ? slowFactor : 1f, localAttack);
        }

        private void PlayImpactSfx(bool isFire)
        {
            if (_hitSfxCooldown > 0f) return;
            if (!_hitSfxLoaded)
            {
                _hitSfxLoaded = true;
                for (int i = 0; i < 3; i++)
                {
                    _hitImpactClips[i] = Resources.Load<AudioClip>($"Audio/SFX_HitImpact_{i + 1}");
                }
                _hitFireClip = Resources.Load<AudioClip>("Audio/SFX_HitFire");
            }

            AudioClip clip = isFire && _hitFireClip != null
                ? _hitFireClip
                : _hitImpactClips[UnityEngine.Random.Range(0, _hitImpactClips.Length)];
            if (clip == null) return;

            if (_hitSfxSource == null)
            {
                _hitSfxSource = gameObject.AddComponent<AudioSource>();
                _hitSfxSource.playOnAwake = false;
                _hitSfxSource.loop = false;
                _hitSfxSource.spatialBlend = 0.45f;
                _hitSfxSource.minDistance = 6f;
                _hitSfxSource.maxDistance = 42f;
            }

            if (_audioSettings == null) _audioSettings = FindAnyObjectByType<SalouAudioSettings>();
            float vol = (_audioSettings != null ? _audioSettings.EffectiveSfxVolume : 0.90f) * 0.78f;
            _hitSfxSource.pitch = UnityEngine.Random.Range(0.90f, 1.12f);
            _hitSfxSource.PlayOneShot(clip, vol);
            _hitSfxCooldown = 0.06f;
        }

        public void TakeHit(float damage, Vector3 knockbackImpulse, float slowDuration = 0f, float slowMultiplier = 0.45f, bool localAttack = false)
        {
            if (_isDead) return;
            bool lightHit = _suppressStagger;
            _suppressStagger = false;
            PlayImpactSfx(isFire: false);

            if (isRemoteControlled)
            {
                // Forward authoritative damage to Host while providing snappy local hit feedback!
                if (_coop == null) _coop = FindAnyObjectByType<SalouCoopManager>();
                if (_coop != null && _coop.IsInRoom)
                {
                    _coop.QueueEnemyHitEvent(netId, damage, knockbackImpulse, slowMultiplier, slowDuration, 0f, 0f);
                }
                _hitFlashTimer = HitFlashSeconds;
                React(knockbackImpulse * knockbackMultiplier, false);
                if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                if (_hud != null)
                {
                    if (localAttack) _hud.NotifyHitMarker(_health - damage <= 0f);
                    _hud.SpawnDamagePopup(transform.position + Vector3.up * HealthBarHeight, damage, _health - damage <= 0f, false, this);
                }
                GameplayVfx.SpawnImpactBurst(transform.position + Vector3.up * 1.15f, new Color(1.0f, 0.85f, 0.25f), new Color(1.0f, 0.36f, 0.12f), 6, 4.8f);
                if (_animator != null && _hasHitTrigger) _animator.SetTrigger(_triggerHitHash);
                UpdateVisualTint();
                return;
            }

            _health = Mathf.Max(0f, _health - damage);
            _hitFlashTimer = HitFlashSeconds;

            if (slowDuration > 0f)
            {
                ApplyContinuousSlow(slowMultiplier, slowDuration);
            }

            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                if (localAttack) _hud.NotifyHitMarker(_health <= 0f);
                _hud.SpawnDamagePopup(transform.position + Vector3.up * HealthBarHeight, damage, _health <= 0f, false, this);
            }

            // Crisp hit-impact spark burst & brief stagger flinch (gated by _staggerCooldown so rapid flamethrower ticks cannot perma-stagger!)
            GameplayVfx.SpawnImpactBurst(
                transform.position + Vector3.up * 1.15f,
                new Color(1.0f, 0.85f, 0.25f),
                new Color(1.0f, 0.36f, 0.12f),
                7,
                5.4f);

            bool canStagger = _staggerCooldownTimer <= 0f && !lightHit;
            if (canStagger)
            {
                // A short flinch must not inherit the entire duration of tar or frost.
                _staggerTimer = 0.20f;
                _staggerCooldownTimer = _staggerCooldown;
            }

            Vector3 scaledImpulse = knockbackImpulse * knockbackMultiplier;
            // Regular contacts interrupt the stride. Reserve a full tumble
            // for a finisher, launch trap or powerful area spell.
            bool launcher = scaledImpulse.y >= 4.7f || scaledImpulse.sqrMagnitude >= 144f;
            bool shouldLaunch = !isBoss && !_isRagdolled &&
                (isHeavy ? scaledImpulse.magnitude >= 5.5f && canStagger
                         : launcher && (canStagger || scaledImpulse.y >= 6f));

            if (_health <= 0f)
            {
                Die(isBoss ? Vector3.zero : scaledImpulse);
                return;
            }

            if (shouldLaunch)
            {
                _staggerCooldownTimer = _staggerCooldown;
                EnterRagdoll(scaledImpulse);
            }
            else if (!_isRagdolled && scaledImpulse.sqrMagnitude > 0.25f && canStagger)
            {
                // Slide back from the blow (no more 30 cm teleport) and play the matching reaction.
                React(scaledImpulse, true);
                _staggerTimer = Mathf.Max(_staggerTimer, isBoss ? .12f : .30f);
                bool big = !isBoss && !isHeavy && new Vector2(scaledImpulse.x, scaledImpulse.z).sqrMagnitude >= 100f;
                if (_animator != null && big && _hasKnockAnim) _animator.SetTrigger(TriggerKnockHash);
                else if (_animator != null && _hasHitTrigger) _animator.SetTrigger(_triggerHitHash);
            }
            else if (canStagger && _animator != null && _hasHitTrigger)
            {
                React(scaledImpulse, false);
                _animator.SetTrigger(_triggerHitHash);
            }
            else React(scaledImpulse, false);

            UpdateVisualTint();
        }

        private void Die(Vector3 finalImpulse)
        {
            if (_isDead) return;
            _isDead = true;
            _burnTimer = 0f;
            _tarTimer = 0f;
            _warCryBoostTimer = 0f;
            _warCrySpeedMultiplier = 1f;
            if (_burnVfxRig != null) _burnVfxRig.SetBurning(false);
            if (_bossAuraRoot != null) _bossAuraRoot.gameObject.SetActive(false);
            _deathCleanupTimer = 1.9f;

            if (_animator != null && _hasDeathTrigger)
            {
                _animator.SetTrigger(_triggerDeathHash);
            }

            if (finalImpulse.magnitude >= 4.0f)
            {
                EnterRagdoll(finalImpulse);
            }
            else if (_col != null)
            {
                _col.enabled = false;
            }

            GameplayVfx.SpawnImpactBurst(transform.position + Vector3.up * 1.0f, new Color(1.0f, 0.45f, 0.14f), new Color(1.0f, 0.88f, 0.25f), 12, 7.5f);

            if (!_reportedCompletion)
            {
                _reportedCompletion = true;
                if (_waveManager != null) _waveManager.OnEnemyKilled(this, false, goldReward);
                else if (_hud != null) _hud.RegisterEnemyKO(false);
            }
            UpdateVisualTint();
        }

        private void EnterRagdoll(Vector3 impulse)
        {
            _isRagdolled = true;
            _ragdollTimer = 0f;
            _stillTimer = 0f;
            _verticalFallVelocity = 0f;

            if (_rb != null)
            {
                _rb.isKinematic = false;
                _rb.useGravity = true;
                _rb.constraints = RigidbodyConstraints.None;
                _rb.linearDamping = 0.16f;
                _rb.angularDamping = 0.35f;
                _rb.AddForce(impulse, ForceMode.VelocityChange);
                _rb.AddTorque(UnityEngine.Random.onUnitSphere * Mathf.Clamp(impulse.magnitude * 0.7f, 2.5f, 14f), ForceMode.VelocityChange);
            }
        }

        private void ConfigureRigidbodyKinematic()
        {
            if (_rb == null) return;
            _rb.isKinematic = true;
            _rb.useGravity = false;
            _rb.constraints = RigidbodyConstraints.FreezeRotation;
            _rb.linearDamping = 0.2f;
            _rb.angularDamping = 0.4f;
        }

        public void ApplyRemoteSnapshot(Vector3 pos, float yaw, float hp, float maxHpVal, bool burning, bool slowed, bool dead)
        {
            isRemoteControlled = true;
            maxHealth = Mathf.Max(1f, maxHpVal);
            _health = Mathf.Clamp(hp, 0f, maxHealth);
            _remoteTargetPos = pos;
            _remoteTargetYaw = yaw;
            if (!_hasRemotePose)
            {
                transform.position = pos;
                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                _hasRemotePose = true;
            }

            if (burning)
            {
                EnsureBurnVfxRig();
                _burnTimer = Mathf.Max(_burnTimer, 0.6f);
                if (_burnVfxRig != null) _burnVfxRig.SetBurning(true);
            }
            else if (_burnVfxRig != null)
            {
                _burnTimer = 0f;
                _burnVfxRig.SetBurning(false);
            }

            if (slowed) _slowTimer = Mathf.Max(_slowTimer, 0.5f);
            else _slowTimer = 0f;

            if (dead && !_isDead)
            {
                Die(Vector3.up * 1.5f);
            }
            UpdateVisualTint();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (_hitSfxCooldown > 0f) _hitSfxCooldown = Mathf.Max(0f, _hitSfxCooldown - dt);

            if (isRemoteControlled)
            {
                UpdateReactions(dt);
                if (isBoss && !_isDead) UpdateBossAuraAndWarCry(dt);
                if (_hitFlashTimer > 0f)
                {
                    _hitFlashTimer = Mathf.Max(0f, _hitFlashTimer - dt);
                    if (_hitFlashTimer <= 0f) UpdateVisualTint();
                }
                if (_isDead)
                {
                    _deathCleanupTimer -= dt;
                    if (_deathCleanupTimer <= 0f) Destroy(gameObject);
                    return;
                }
                if (_hasRemotePose)
                {
                    Vector3 prev = transform.position;
                    float distSq = (_remoteTargetPos - prev).sqrMagnitude;
                    if (distSq > 64f)
                    {
                        transform.position = _remoteTargetPos;
                    }
                    else
                    {
                        transform.position = Vector3.Lerp(prev, _remoteTargetPos, 1f - Mathf.Exp(-12f * dt));
                    }
                    Quaternion targetRot = Quaternion.Euler(0f, _remoteTargetYaw, 0f);
                    transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-12f * dt));
                    float planarSpd = Vector3.Distance(new Vector3(prev.x, 0f, prev.z), new Vector3(transform.position.x, 0f, transform.position.z)) / Mathf.Max(0.001f, dt);
                    SetAnimSpeed(Mathf.Clamp(planarSpd / Mathf.Max(0.5f, moveSpeed), 0f, 1.35f), dt);
                }
                return;
            }

            _staggerTimer = Mathf.Max(0f, _staggerTimer - dt);
            _staggerCooldownTimer = Mathf.Max(0f, _staggerCooldownTimer - dt);
            UpdateReactions(dt);
            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer = Mathf.Max(0f, _hitFlashTimer - dt);
                if (_hitFlashTimer <= 0f) UpdateVisualTint();
            }

            if (_slowTimer > 0f)
            {
                _slowTimer = Mathf.Max(0f, _slowTimer - dt);
                if (_slowTimer <= 0f)
                {
                    _slowFactor = 1f;
                    UpdateVisualTint();
                }
            }

            if (_tarTimer > 0f)
            {
                _tarTimer = Mathf.Max(0f, _tarTimer - dt);
                if (_tarTimer <= 0f)
                {
                    UpdateVisualTint();
                }
            }

            if (_warCryBoostTimer > 0f)
            {
                _warCryBoostTimer = Mathf.Max(0f, _warCryBoostTimer - dt);
                if (_warCryBoostTimer <= 0f)
                {
                    _warCrySpeedMultiplier = 1f;
                    UpdateVisualTint();
                }
            }

            if (isBoss && !_isDead)
            {
                UpdateBossAuraAndWarCry(dt);
            }

            if (_barricadeAttackTimer > 0f)
            {
                _barricadeAttackTimer = Mathf.Max(0f, _barricadeAttackTimer - dt);
            }
            if (_heroStrikeCooldown > 0f) _heroStrikeCooldown -= dt;

            // Mediterranean Sea SPLASH KO Check!
            if (!_drowned && (transform.position.y <= waterSurfaceY + .35f || Orcos4.Environment.TerrassaPools.InWater(transform.position)))
            {
                TriggerHarborSplashKO();
                return;
            }

            if (_isDead)
            {
                _deathCleanupTimer -= dt;
                if (_deathCleanupTimer <= 0f)
                {
                    Destroy(gameObject);
                }
                return;
            }

            // Active Burn DOT ticks (with rising ember motes + full gold credit on lethal burn!)
            if (_burnTimer > 0f)
            {
                UpdateBurnDamageOverTime(dt);
                if (_isDead) return;
            }

            if (_isRagdolled)
            {
                _ragdollTimer += dt;
                float speed = _rb != null ? _rb.linearVelocity.magnitude : 0f;
                if (_ragdollTimer > 0.45f && speed < 0.75f)
                {
                    _stillTimer += dt;
                }
                else
                {
                    _stillTimer = 0f;
                }

                if (_stillTimer >= 0.70f || _ragdollTimer > 3.8f)
                {
                    RecoverToStanding();
                }
                SetAnimSpeed(0f, dt);
                return;
            }

            if (_heroStrikeHold > 0f)
            {
                UpdateHeroStrike(dt);
                return;
            }

            UpdateMarchAlongLane(dt);
        }

        private void UpdateBurnDamageOverTime(float dt)
        {
            float step = Mathf.Min(dt, _burnTimer);
            _burnTimer = Mathf.Max(0f, _burnTimer - dt);
            _burnTickAccum += step;
            _burnPulsePhase += dt * 11.5f;

            // Live flickering warm orange emissive pulse while engulfed in flames
            if (_hitFlashTimer <= 0f)
            {
                UpdateVisualTint();
            }

            // Frantic periodic burning panic flinch / stagger reaction while alive & standing
            if (!_isRagdolled && _burnTimer > 0f)
            {
                _burnFlinchTimer -= dt;
                if (_burnFlinchTimer <= 0f)
                {
                    _burnFlinchTimer = UnityEngine.Random.Range(1.05f, 1.50f);
                    _staggerTimer = Mathf.Max(_staggerTimer, 0.14f);
                    if (_animator != null && _hasHitTrigger)
                    {
                        _animator.SetTrigger(_triggerHitHash);
                    }
                }
            }

            if (_burnTickAccum >= 0.45f || _burnTimer <= 0f)
            {
                float dmg = _burnDps * _burnTickAccum;
                if (IsTarred)
                {
                    dmg *= TarFireSynergyMultiplier;
                }
                _burnTickAccum = 0f;

                if (dmg > 0f)
                {
                    _health = Mathf.Max(0f, _health - dmg);
                    if (_hud != null)
                        _hud.SpawnDamagePopup(transform.position + Vector3.up * HealthBarHeight, dmg, _health <= 0f, true, this);
                    if (_health <= 0f)
                    {
                        Die(Vector3.up * 2.2f);
                        return;
                    }
                }
            }

            if (_burnTimer <= 0f)
            {
                _burnDps = 0f;
                _burnTickAccum = 0f;
                if (_burnVfxRig != null) _burnVfxRig.SetBurning(false);
                UpdateVisualTint();
            }
        }

        // Keep separate tracks along the quay, converging only at the rift.
        private Vector3 LaneTarget(int index)
        {
            Vector3 point = _routeWaypoints[index];
            if (index == 0 || index == _routeWaypoints.Length - 1) return point;
            Vector3 tangent = _routeWaypoints[index + 1] - _routeWaypoints[index - 1];
            return point + Vector3.Cross(Vector3.up, tangent).normalized * _laneOffset;
        }

        private void UpdateMarchAlongLane(float dt)
        {
            Vector3 pos = transform.position;

            // 1. Strict solid-concrete check directly underneath!
            // If an orc is ever overhanging the Mediterranean Sea with NO concrete beneath (Y < 1.0m),
            // real downward gravity pulls it straight into the water for an instant SPLASH KO!
            bool hasGroundHere = TrySampleSolidGround(pos, out float curGroundY);
            if (!hasGroundHere)
            {
                _verticalFallVelocity -= SeaFallGravity * dt;
                pos.y += _verticalFallVelocity * dt;
                transform.position = pos;
                SetAnimSpeed(0f, dt);
                return;
            }

            _verticalFallVelocity = 0f;

            if (_routeWaypoints == null || _routeWaypoints.Length == 0)
            {
                pos.y = Mathf.Lerp(pos.y, curGroundY, 1f - Mathf.Exp(-14f * dt));
                transform.position = pos;
                SetAnimSpeed(0f, dt);
                return;
            }

            if (_currentWaypointIndex >= _routeWaypoints.Length)
            {
                ReachRift();
                return;
            }

            Vector3 targetPt = LaneTarget(_currentWaypointIndex);
            Vector3 toTarget = new Vector3(targetPt.x - pos.x, 0f, targetPt.z - pos.z);
            float dist = toTarget.magnitude;

            if (dist < 1.15f)
            {
                _currentWaypointIndex++;
                if (_currentWaypointIndex >= _routeWaypoints.Length)
                {
                    ReachRift();
                    return;
                }
                targetPt = LaneTarget(_currentWaypointIndex);
                toTarget = new Vector3(targetPt.x - pos.x, 0f, targetPt.z - pos.z);
                dist = toTarget.magnitude;
            }

            Vector3 desiredDir = dist > 0.001f ? toTarget / dist : transform.forward;

            // 2. Check for Barricades ahead: steer smoothly ONLY onto concrete, or attack if walled off!
            Vector3 moveDir = ResolveBarricadeSteering(pos, desiredDir, out BarricadeTrap blockingBarricade);
            if (blockingBarricade != null)
            {
                Vector3 toBarricade = blockingBarricade.transform.position - pos;
                toBarricade.y = 0f;
                if (toBarricade.sqrMagnitude > 0.001f)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toBarricade.normalized, Vector3.up), 1f - Mathf.Exp(-10f * dt));
                }

                if (_barricadeAttackTimer <= 0f)
                {
                    _barricadeAttackTimer = barricadeAttackCooldown;
                    blockingBarricade.TakeDamage(barricadeAttackDamage);
                    if (_animator != null && _hasHitTrigger) _animator.SetTrigger(_triggerHitHash);
                }

                pos.y = Mathf.Lerp(pos.y, curGroundY, 1f - Mathf.Exp(-14f * dt));
                transform.position = pos;
                SetAnimSpeed(0f, dt);
                return;
            }

            float speedFactor = _slowTimer > 0f ? _slowFactor : 1f;
            if (_warCryBoostTimer > 0f) speedFactor *= _warCrySpeedMultiplier;
            if (_staggerTimer > 0f) speedFactor = Mathf.Min(speedFactor, 0.12f);
            float actualSpeed = moveSpeed * speedFactor;
            float stepDist = actualSpeed * dt;
            Vector3 nextPos = pos + moveDir * stepDist;

            // 3. Verify solid concrete at the next step (and slightly ahead) so curved Espigon corners NEVER walk into water!
            Vector3 probeAheadPos = pos + moveDir * Mathf.Max(stepDist, 0.75f);
            bool hasConcreteNext = TrySampleSolidGround(nextPos, out float nextGroundY) && TrySampleSolidGround(probeAheadPos, out _);

            if (!hasConcreteNext)
            {
                // Probe fan angles along the pier to stay cleanly on solid concrete!
                bool foundSafeAngle = false;
                for (int i = 0; i < _detourAngles.Length; i++)
                {
                    Vector3 altDir = Quaternion.Euler(0f, _detourAngles[i], 0f) * moveDir;
                    Vector3 altNext = pos + altDir * stepDist;
                    Vector3 altProbe = pos + altDir * 0.95f;
                    if (TrySampleSolidGround(altNext, out float altGroundY) && TrySampleSolidGround(altProbe, out _))
                    {
                        moveDir = altDir;
                        nextPos = altNext;
                        nextGroundY = altGroundY;
                        foundSafeAngle = true;
                        break;
                    }
                }

                if (!foundSafeAngle)
                {
                    // Stay safely on current concrete rather than walking over open water!
                    nextPos = pos;
                    nextGroundY = curGroundY;
                }
            }

            nextPos.y = Mathf.Lerp(pos.y, nextGroundY, 1f - Mathf.Exp(-14f * dt));
            transform.position = nextPos;

            if (moveDir.sqrMagnitude > 0.001f)
            {
                Quaternion look = Quaternion.LookRotation(moveDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, 1f - Mathf.Exp(-10f * dt));
            }

            float animSpeedParam = (nextPos - pos).sqrMagnitude > 0.0000001f ? actualSpeed / 3.2f : 0f;
            SetAnimSpeed(animSpeedParam, dt);
        }

        private Vector3 ResolveBarricadeSteering(Vector3 pos, Vector3 desiredDir, out BarricadeTrap blockedBy)
        {
            blockedBy = null;
            Vector3 origin = pos + Vector3.up * 0.85f;
            BarricadeTrap ahead = CheckBarricadeInDirection(origin, desiredDir, 1.55f);
            if (ahead == null) return desiredDir;

            // Probe BOTH left and right detour paths with strict solid-concrete raycasts (>= 1.0m)
            // so enemies NEVER voluntarily steer off the pier into the sea!
            Vector3 leftDir = Quaternion.Euler(0f, -58f, 0f) * desiredDir;
            Vector3 rightDir = Quaternion.Euler(0f, 58f, 0f) * desiredDir;

            bool leftClear = CheckBarricadeInDirection(origin, leftDir, 2.2f) == null
                             && HasWalkablePierAhead(pos + leftDir * 1.25f)
                             && HasWalkablePierAhead(pos + leftDir * 2.25f);
            bool rightClear = CheckBarricadeInDirection(origin, rightDir, 2.2f) == null
                              && HasWalkablePierAhead(pos + rightDir * 1.25f)
                              && HasWalkablePierAhead(pos + rightDir * 2.25f);

            if (leftClear && !rightClear) return leftDir;
            if (rightClear && !leftClear) return rightDir;
            if (leftClear && rightClear)
            {
                Vector3 toBarricade = ahead.transform.position - pos;
                float crossY = Vector3.Cross(desiredDir, toBarricade).y;
                return crossY >= 0f ? leftDir : rightDir;
            }

            // Both sides blocked or drop into sea -> attack the barricade!
            blockedBy = ahead;
            return Vector3.zero;
        }

        private BarricadeTrap CheckBarricadeInDirection(Vector3 origin, Vector3 dir, float dist)
        {
            var hits = _probeHits;
            int count = Physics.SphereCastNonAlloc(origin, 0.35f, dir, hits, dist, ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.SphereCastAll(origin, 0.35f, dir, dist, ~0, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            BarricadeTrap nearest = null;
            float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.collider == null) continue;
                var trap = h.collider.GetComponentInParent<BarricadeTrap>();
                if (trap != null && !trap.IsDestroyed && h.distance < best)
                {
                    nearest = trap;
                    best = h.distance;
                }
            }
            return nearest;
        }

        private bool HasWalkablePierAhead(Vector3 testPos)
        {
            return TrySampleSolidGround(testPos, out _);
        }

        private bool TrySampleSolidGround(Vector3 xzPos, out float groundY)
        {
            groundY = 0f;
            float rayStartY = Mathf.Max(transform.position.y, 1.5f) + 2.5f;
            var origin = new Vector3(xzPos.x, rayStartY, xzPos.z);
            var hits = _probeHits;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 7f, ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(origin, Vector3.down, 7f, ~0, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            float bestY = float.MinValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.collider == null) continue;
                if (h.normal.y < 0.55f || h.collider is CharacterController) continue;
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.GetComponentInParent<IDamageableEnemy>() != null) continue;
                if (h.collider.GetComponentInParent<BarricadeTrap>() != null) continue;

                string colName = h.collider.gameObject.name;
                if (colName.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0
                    || colName.IndexOf("Sea", StringComparison.OrdinalIgnoreCase) >= 0
                    || colName.IndexOf("Ocean", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                // Require real pier / quay / terrace height (>= 1.0m above sea level!)
                if (h.point.y < MinSolidGroundY) continue;

                if (h.point.y > bestY)
                {
                    bestY = h.point.y;
                    found = true;
                }
            }

            if (found)
            {
                groundY = bestY;
            }
            return found;
        }

        private void RecoverToStanding()
        {
            _isRagdolled = false;
            Vector3 p = transform.position;
            if (TrySampleSolidGround(p, out float groundY))
            {
                p.y = groundY;
                ConfigureRigidbodyKinematic();
                transform.position = p;
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                _verticalFallVelocity = 0f;
            }
            else
            {
                // Still over the sea or mid-drop -> keep falling into the water!
                ConfigureRigidbodyKinematic();
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                _verticalFallVelocity = -3.5f;
            }
        }

        private void TriggerHarborSplashKO()
        {
            _drowned = true;
            bool wasAlreadyDead = _isDead;
            _isDead = true;
            _burnTimer = 0f;
            if (_burnVfxRig != null) _burnVfxRig.ExtinguishImmediate();
            _health = 0f;

            float surface = Orcos4.Environment.TerrassaPools.InWater(transform.position)
                ? Orcos4.Environment.TerrassaPools.SurfaceY : waterSurfaceY;
            Vector3 splashPos = new Vector3(transform.position.x, surface + .05f, transform.position.z);
            GameplayVfx.SpawnWaterSplash(splashPos);

            if (!_reportedCompletion)
            {
                _reportedCompletion = true;
                int totalGold = goldReward + waterSplashBonusGold;
                if (_waveManager != null) _waveManager.OnEnemyKilled(this, true, totalGold);
                else if (_hud != null) _hud.RegisterHarborSplash(!wasAlreadyDead);
            }
            else if (_waveManager != null)
            {
                // Already killed mid-air then splashed into the sea -> award splash bonus!
                _waveManager.AwardSplashBonus(waterSplashBonusGold);
            }

            Destroy(gameObject);
        }

        private void ReachRift()
        {
            if (_isDead || _reportedCompletion) return;
            _isDead = true;
            _burnTimer = 0f;
            if (_burnVfxRig != null) _burnVfxRig.ExtinguishImmediate();
            _reportedCompletion = true;

            GameplayVfx.SpawnAoERing(transform.position, 2.8f, new Color(0.95f, 0.20f, 0.35f), new Color(0.65f, 0.22f, 1.0f), 0.45f);
            if (_waveManager != null)
            {
                _waveManager.OnEnemyReachedRift(this, riftDamage);
            }
            Destroy(gameObject);
        }

        private void SetAnimSpeed(float speedVal, float dt)
        {
            if (_animator != null && _hasSpeedParam)
            {
                _animator.SetFloat(_speedHash, speedVal, 0.10f, dt);
            }
        }

        private void EnsureBossAuraVfx()
        {
            if (_bossAuraRoot != null)
            {
                _bossAuraRoot.gameObject.SetActive(true);
                return;
            }

            var rootGo = new GameObject("BossAura_CrimsonGold");
            rootGo.transform.SetParent(transform, false);
            rootGo.transform.localPosition = Vector3.zero;
            rootGo.transform.localRotation = Quaternion.identity;
            _bossAuraRoot = rootGo.transform;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                            ?? Shader.Find("Universal Render Pipeline/Lit")
                            ?? Shader.Find("Sprites/Default");

            // Outer glowing crimson halo ring hovering cleanly above pavement (no z-fighting, no colliders)
            var outerGo = new GameObject("BossAura_OuterRing");
            outerGo.transform.SetParent(_bossAuraRoot, false);
            outerGo.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            _bossOuterRingMesh = CreateFlatRingMesh(.81f, .872f, 96);
            outerGo.AddComponent<MeshFilter>().sharedMesh = _bossOuterRingMesh;
            var outerMr = outerGo.AddComponent<MeshRenderer>();
            outerMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            outerMr.receiveShadows = false;
            _bossOuterRingMat = CreateBossAuraMaterial(shader, new Color(0.96f, 0.14f, 0.18f, 0.92f), 2.8f);
            outerMr.sharedMaterial = _bossOuterRingMat;
            _bossAuraOuterRing = outerGo.transform;

            // Inner glowing coastal-gold crown ring
            var innerGo = new GameObject("BossAura_InnerGoldRing");
            innerGo.transform.SetParent(_bossAuraRoot, false);
            innerGo.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            _bossInnerRingMesh = CreateFlatRingMesh(.715f, .74f, 72);
            innerGo.AddComponent<MeshFilter>().sharedMesh = _bossInnerRingMesh;
            var innerMr = innerGo.AddComponent<MeshRenderer>();
            innerMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            innerMr.receiveShadows = false;
            _bossInnerRingMat = CreateBossAuraMaterial(shader, new Color(1.00f, 0.78f, 0.22f, 0.95f), 3.2f);
            innerMr.sharedMaterial = _bossInnerRingMat;
            _bossAuraInnerRing = innerGo.transform;

            // Warm crimson-gold boss PointLight (no shadows -> WebGL fast!)
            var lightGo = new GameObject("BossAura_Light");
            lightGo.transform.SetParent(_bossAuraRoot, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.35f, 0f);
            _bossAuraLight = lightGo.AddComponent<Light>();
            _bossAuraLight.type = LightType.Point;
            _bossAuraLight.color = new Color(1.0f, 0.36f, 0.18f, 1f);
            _bossAuraLight.range = 7.5f;
            _bossAuraLight.intensity = 3.2f;
            _bossAuraLight.shadows = LightShadows.None;
        }

        private static Material CreateBossAuraMaterial(Shader shader, Color color, float emissionIntensity)
        {
            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * emissionIntensity);
            }
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            return mat;
        }

        private static Mesh CreateFlatRingMesh(float innerRadius, float outerRadius, int segments)
        {
            int segs = Mathf.Max(8, segments);
            var mesh = new Mesh { name = "BossAuraRingMesh" };
            var verts = new Vector3[segs * 2];
            var uvs = new Vector2[segs * 2];
            var tris = new int[segs * 6];

            for (int i = 0; i < segs; i++)
            {
                float frac = i / (float)segs;
                float ang = frac * Mathf.PI * 2f;
                float c = Mathf.Cos(ang);
                float s = Mathf.Sin(ang);

                float inner = i % 12 == 0 ? innerRadius - .078f : innerRadius;
                verts[i * 2] = new Vector3(c * inner, 0f, s * inner);
                verts[i * 2 + 1] = new Vector3(c * outerRadius, 0f, s * outerRadius);
                uvs[i * 2] = new Vector2(frac, 0f);
                uvs[i * 2 + 1] = new Vector2(frac, 1f);

                if (i % 12 == 6) continue;
                int next = (i + 1) % segs;
                int t = i * 6;
                tris[t + 0] = i * 2;
                tris[t + 1] = next * 2 + 1;
                tris[t + 2] = i * 2 + 1;
                tris[t + 3] = i * 2;
                tris[t + 4] = next * 2;
                tris[t + 5] = next * 2 + 1;
            }

            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void UpdateBossAuraAndWarCry(float dt)
        {
            _bossAuraPulsePhase += dt * 4.2f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(_bossAuraPulsePhase);

            if (_bossAuraOuterRing != null)
            {
                _bossAuraOuterRing.Rotate(Vector3.up, 38f * dt, Space.Self);
                float s = Mathf.Lerp(0.96f, 1.08f, pulse);
                _bossAuraOuterRing.localScale = new Vector3(s, 1f, s);
            }
            if (_bossAuraInnerRing != null)
            {
                _bossAuraInnerRing.Rotate(Vector3.up, -62f * dt, Space.Self);
                float s = Mathf.Lerp(1.04f, 0.94f, pulse);
                _bossAuraInnerRing.localScale = new Vector3(s, 1f, s);
            }
            if (_bossAuraLight != null)
            {
                _bossAuraLight.intensity = Mathf.Lerp(2.4f, 4.2f, pulse);
            }

            if (isRemoteControlled) return;

            _warCryTimer -= dt;
            if (_warCryTimer <= 0f)
            {
                _warCryTimer = BossWarCryInterval;
                TriggerBossWarCry();
            }
        }

        private void TriggerBossWarCry()
        {
            Vector3 center = transform.position;
            Color crimson = new Color(0.96f, 0.14f, 0.18f, 1f);
            Color gold = new Color(1.00f, 0.80f, 0.22f, 1f);

            GameplayVfx.SpawnAoERing(center + Vector3.up * 0.22f, BossWarCryRadius, crimson, gold, 0.55f);
            GameplayVfx.SpawnImpactBurst(center + Vector3.up * 1.9f, crimson, gold, 14, 8.2f);

            float radiusSq = BossWarCryRadius * BossWarCryRadius;
            EnemyAgent[] allEnemies = FindObjectsByType<EnemyAgent>();
            for (int i = 0; i < allEnemies.Length; i++)
            {
                EnemyAgent other = allEnemies[i];
                if (other == null || other == this || other.IsDead) continue;
                Vector3 delta = other.transform.position - center;
                delta.y = 0f;
                if (delta.sqrMagnitude <= radiusSq)
                {
                    other.ApplyWarCrySpeedBoost(BossWarCrySpeedMultiplier, BossWarCryDuration);
                }
            }

            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                _hud.ShowToast($"¡{displayName}: GRITO DE GUERRA! (+22% vel.)", crimson, 2.0f);
            }
        }

        private void UpdateVisualTint()
        {
            if (_renderers == null || _mpb == null) return;

            bool hasTint = _hitFlashTimer > 0f || _burnTimer > 0f || _tarTimer > 0f || _slowTimer > 0f || _warCryBoostTimer > 0f;
            bool isBurningGlow = _hitFlashTimer <= 0f && _burnTimer > 0f;
            Color tint;
            Color emission = Color.black;

            if (_hitFlashTimer > 0f)
            {
                float f = Mathf.Clamp01(_hitFlashTimer / HitFlashSeconds);
                tint = Color.Lerp(new Color(1.0f, 0.62f, 0.55f, 1f), new Color(2.6f, 2.45f, 2.25f, 1f), f * f);
                emission = new Color(1f, .93f, .82f) * (1.6f * f * f);
            }
            else if (isBurningGlow)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(_burnPulsePhase);
                tint = IsTarred
                    ? Color.Lerp(new Color(1.0f, 0.32f, 0.06f, 1f), new Color(1.0f, 0.86f, 0.24f, 1f), pulse)
                    : Color.Lerp(new Color(1.0f, 0.44f, 0.14f, 1f), new Color(1.0f, 0.74f, 0.26f, 1f), pulse);
                emission = new Color(1.0f, 0.42f, 0.06f, 1f) * Mathf.Lerp(0.65f, IsTarred ? 2.35f : 1.85f, pulse);
            }
            else if (_tarTimer > 0f)
            {
                tint = new Color(0.20f, 0.18f, 0.24f, 1f);
            }
            else if (_slowTimer > 0f)
            {
                tint = new Color(0.50f, 0.85f, 1.0f, 1f);
            }
            else
            {
                tint = new Color(1.0f, 0.58f, 0.42f, 1f);
            }

            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null || r is ParticleSystemRenderer) continue;
                if (_bossAuraRoot != null && r.transform.IsChildOf(_bossAuraRoot)) continue;
                if (!hasTint)
                {
                    r.SetPropertyBlock(null);
                }
                else
                {
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor("_BaseColor", tint);
                    _mpb.SetColor("_Color", tint);
                    if (isBurningGlow || _hitFlashTimer > 0f)
                    {
                        _mpb.SetColor("_EmissionColor", emission);
                    }
                    else
                    {
                        _mpb.SetColor("_EmissionColor", Color.black);
                    }
                    r.SetPropertyBlock(_mpb);
                }
            }
        }
    }
}
