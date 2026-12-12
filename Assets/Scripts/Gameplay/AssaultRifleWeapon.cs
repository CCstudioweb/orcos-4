using System.Collections.Generic;
using Orcos4.Characters;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// 5th Swappable Weapon: "Rifle de Asalto" — full-auto assault rifle.
    /// - LMB ("Ráfaga"): ~545 RPM (0.11s CD) hitscan rifle with dynamic spread bloom,
    ///   30-round magazine + tactical reload ([R] or auto on empty), headshot detection (1.65x crit +
    ///   SFX_HeadshotDink + EnemyAgent headshot reaction + gold-crimson hitmarker), muzzle PointLight flash,
    ///   golden tracer streaks, brass casing sparks, procedural kickback, and tactile camera recoil.
    /// - RMB ("Granada Táctica"): 32 mana, 4.2s CD — fiery turquoise-gold concussive grenade blast
    ///   aimed at crosshair up to 38m (5.4m radius, 85 damage, radial knockback + 1.8s daze slow).
    /// </summary>
    public class AssaultRifleWeapon : WeaponBase
    {
        [Header("Magazine & Tactical Reload")]
        public int magazineSize = 30;
        public float reloadDuration = 1.6f;

        [Header("Primary: Fuego Automático")]
        public float maxRange = 85f;
        public float bulletDamage = 8f;
        public float headshotMultiplier = 1.65f;
        public float bulletKnockback = 1.6f;
        public float baseSpreadDegrees = 0.25f;
        public float spreadBloomPerShot = 0.32f;
        public float maxSpreadDegrees = 2.6f;
        public float spreadDecayRate = 7.5f;

        [Header("Secondary: Granada Táctica")]
        public float grenadeMaxRange = 38f;
        public float grenadeRadius = 5.4f;
        public float grenadeDamage = 85f;
        public float grenadeRadialKnockback = 13.5f;
        public float grenadeUpwardLaunch = 9.2f;
        public float grenadeDazeDuration = 1.8f;
        public float grenadeDazeSlowFactor = 0.42f;

        [Header("Sockets & Lighting")]
        public Transform muzzleSocket;
        public Transform ejectionPortSocket;
        public Light muzzleFlashLight;

        // Instance-only runtime state (zero mutable static fields!)
        private int _currentAmmo;
        private bool _isReloading;
        private float _reloadTimer;
        private float _currentSpreadDegrees;
        private float _lastShotTime;
        private float _muzzleFlashTimer;
        private float _muzzleFlashPeakIntensity = 4.6f;
        private float _forwardZSign = -1f;

        private AudioSource _sfxSource;
        private AudioSource _dinkSource;
        private readonly AudioClip[] _shotClips = new AudioClip[3];
        private AudioClip _reloadClip;
        private AudioClip _grenadeClip;
        private AudioClip _headshotDinkClip;
        private bool _clipsLoaded;
        private int _lastShotClipIndex = -1;

        private SalouAudioSettings _audioSettings;
        private PlaytestHUD _hud;
        private HeroLocomotionController _ownerLocomotion;

        protected override bool PrimaryAttackBarks => false;

        public int CurrentAmmo => _currentAmmo;
        public int MaxAmmo => magazineSize;
        public bool IsReloading => _isReloading;
        public float ReloadProgress => _isReloading
            ? Mathf.Clamp01(1f - (_reloadTimer / Mathf.Max(0.01f, reloadDuration)))
            : 1f;
        public float CurrentSpreadNormalized => Mathf.Clamp01(_currentSpreadDegrees / Mathf.Max(0.01f, maxSpreadDegrees));

        private void Awake()
        {
            if (string.IsNullOrEmpty(weaponDisplayName) || weaponDisplayName == "Starter Weapon" || weaponDisplayName == "Navajilla Gitana")
            {
                weaponDisplayName = "Rifle de Asalto";
            }
            category = WeaponCategory.Magic;
            if (string.IsNullOrEmpty(primaryAbilityName) || primaryAbilityName == "Attack")
            {
                primaryAbilityName = "Ráfaga";
            }
            if (string.IsNullOrEmpty(secondaryAbilityName) || secondaryAbilityName == "Special")
            {
                secondaryAbilityName = "Granada";
            }
            if (primaryCooldown <= 0f || Mathf.Approximately(primaryCooldown, 0.35f)) primaryCooldown = 0.11f;
            if (secondaryCooldown <= 0f || Mathf.Approximately(secondaryCooldown, 2.4f)) secondaryCooldown = 4.2f;
            if (secondaryManaCost <= 0f) secondaryManaCost = 32f;

            if (magazineSize <= 0) magazineSize = 30;
            _currentAmmo = magazineSize;

            if (muzzleSocket == null)
            {
                muzzleSocket = FindChildByName(transform, "MuzzleSocket");
            }
            if (ejectionPortSocket == null)
            {
                ejectionPortSocket = FindChildByName(transform, "EjectionPortSocket");
            }

            if (muzzleSocket != null && Mathf.Abs(muzzleSocket.localPosition.z) > 0.05f)
            {
                _forwardZSign = Mathf.Sign(muzzleSocket.localPosition.z);
            }

            EnsureMuzzleLight();
        }

        private void OnDisable()
        {
            _isReloading = false;
            _reloadTimer = 0f;
            _muzzleFlashTimer = 0f;
            if (muzzleFlashLight != null)
            {
                muzzleFlashLight.intensity = 0f;
                muzzleFlashLight.enabled = false;
            }
            CancelProceduralMotion();
        }

        protected override void Update()
        {
            base.Update();

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_isReloading)
            {
                _reloadTimer -= dt;
                if (_reloadTimer <= 0f)
                {
                    _isReloading = false;
                    _reloadTimer = 0f;
                    _currentAmmo = magazineSize;
                }
            }

            if (_currentSpreadDegrees > 0f && Time.time - _lastShotTime > 0.075f)
            {
                _currentSpreadDegrees = Mathf.Max(0f, _currentSpreadDegrees - spreadDecayRate * dt);
            }

            if (_muzzleFlashTimer > 0f)
            {
                _muzzleFlashTimer = Mathf.Max(0f, _muzzleFlashTimer - dt);
                if (muzzleFlashLight != null)
                {
                    float frac = Mathf.Clamp01(_muzzleFlashTimer / 0.055f);
                    muzzleFlashLight.intensity = _muzzleFlashPeakIntensity * frac;
                    if (_muzzleFlashTimer <= 0f)
                    {
                        muzzleFlashLight.enabled = false;
                    }
                }
            }
        }

        public void StartManualReload()
        {
            if (_isReloading || _currentAmmo >= magazineSize) return;

            _isReloading = true;
            _reloadTimer = Mathf.Max(0.25f, reloadDuration);
            _currentSpreadDegrees = 0f;

            EnsureAudioReady();
            PlayClip(_sfxSource, _reloadClip, 0.90f, Random.Range(0.98f, 1.03f));

            if (_ownerLocomotion == null)
            {
                _ownerLocomotion = GetComponentInParent<HeroLocomotionController>();
            }
            if (_ownerLocomotion != null)
            {
                _ownerLocomotion.TriggerReloadAnim();
            }

            // Crisp tactical reload rifle tilt: cant inward to swap banana mag -> snappy mag slap -> bolt settle
            PlayProceduralThreePhase(
                windupPos: new Vector3(-0.06f, 0.06f, 0.04f * -_forwardZSign),
                windupEuler: new Vector3(18f, -32f, 36f),
                strikePos: new Vector3(-0.04f, 0.11f, 0.02f * -_forwardZSign),
                strikeEuler: new Vector3(24f, -24f, 22f),
                followThroughPos: new Vector3(0f, 0.03f, 0.05f * -_forwardZSign),
                followThroughEuler: new Vector3(9f, -6f, 6f),
                duration: Mathf.Max(0.25f, reloadDuration),
                windupEnd: 0.36f,
                strikeEnd: 0.70f);
        }

        protected override void OnPrimaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null || _isReloading) return;

            if (_currentAmmo <= 0)
            {
                StartManualReload();
                return;
            }

            _currentAmmo = Mathf.Max(0, _currentAmmo - 1);
            _lastShotTime = Time.time;

            if (_ownerLocomotion == null)
            {
                _ownerLocomotion = owner.GetComponent<HeroLocomotionController>();
            }

            Vector3 muzzlePos = GetMuzzlePosition(owner);

            // Center-screen crosshair hitscan ray with dynamic spread bloom (muzzle fallback if no camera)
            Camera cam = orbitCam != null ? orbitCam.GetComponent<Camera>() : null;
            if (cam == null) cam = Camera.main;

            Vector3 rayOrigin;
            Vector3 baseDir;
            if (cam != null)
            {
                Ray centerRay = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                rayOrigin = centerRay.origin;
                baseDir = centerRay.direction.normalized;
            }
            else
            {
                rayOrigin = muzzlePos;
                Vector3 toAim = aimPoint - muzzlePos;
                baseDir = toAim.sqrMagnitude > 0.01f ? toAim.normalized : owner.forward;
            }

            float totalSpreadDeg = Mathf.Clamp(baseSpreadDegrees + _currentSpreadDegrees, 0f, maxSpreadDegrees + baseSpreadDegrees);
            Vector3 shotDir = ApplySpread(baseDir, totalSpreadDeg);
            _currentSpreadDegrees = Mathf.Min(maxSpreadDegrees, _currentSpreadDegrees + spreadBloomPerShot);

            bool hitAnything = Query.Cast(owner, rayOrigin, shotDir, maxRange, 0f, sceneryOnly: false, out RaycastHit hit);
            Vector3 impactPoint = hitAnything ? hit.point : (rayOrigin + shotDir * maxRange);

            // Visceral muzzle flash PointLight + golden tracer streak + brass casing spark
            TriggerMuzzleLight();

            Color muzzleGold = new Color(1.00f, 0.90f, 0.38f, 1f);
            Color muzzleOrange = new Color(1.00f, 0.52f, 0.12f, 1f);
            Color brassGold = new Color(1.00f, 0.78f, 0.24f, 1f);
            GameplayVfx.SpawnImpactBurst(muzzlePos, muzzleGold, muzzleOrange, 5, 5.4f);

            Vector3 tracerVec = impactPoint - muzzlePos;
            float tracerDist = tracerVec.magnitude;
            if (tracerDist > 4.5f)
            {
                // Mid-flight golden tracer gleam for unmistakable full-auto ballistics
                Vector3 midPoint = muzzlePos + tracerVec * 0.48f;
                GameplayVfx.SpawnImpactBurst(midPoint, muzzleGold, Color.white, 2, 3.8f);
            }

            GameplayVfx.SpawnImpactBurst(GetEjectionPosition(), brassGold, muzzleOrange, 2, 4.4f);

            // Randomized punchy rifle gunshot audio
            EnsureAudioReady();
            PlayRandomShotSfx();

            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();

            // Hit resolution & Headshot detection (1.65x crit!)
            if (hitAnything)
            {
                var enemy = hit.collider.GetComponentInParent<IDamageableEnemy>();
                if (enemy != null && !enemy.IsDead)
                {
                    var enemyAgent = enemy as EnemyAgent;
                    float headThresholdY = enemy.EnemyTransform.position.y
                        + (enemyAgent != null ? enemyAgent.HealthBarHeight * 0.66f : 1.35f);
                    bool isHeadshot = hit.point.y >= headThresholdY;

                    var combat = owner.GetComponent<HeroCombatAndLoadout>();
                    float nachoMult = combat != null ? combat.ConsumeNachoThirdHitMultiplier() : 1f;
                    float finalDamage = bulletDamage * (isHeadshot ? headshotMultiplier : 1f) * nachoMult;

                    Vector3 impulse = shotDir * bulletKnockback + Vector3.up * (isHeadshot ? 0.9f : 0.35f);
                    if (!isHeadshot) enemyAgent?.SuppressNextStagger();
                    enemy.TakeHit(finalDamage, impulse, localAttack: true);

                    bool isKill = enemy.IsDead;
                    if (isKill)
                    {
                        SalouHitStop.Resolve().Request(isHeadshot ? 0.05f : 0.035f);
                        if (orbitCam != null) orbitCam.AddShake(0.12f);
                    }
                    if (isHeadshot)
                    {
                        PlayClip(_dinkSource, _headshotDinkClip, 0.94f, Random.Range(0.99f, 1.07f));
                        enemyAgent?.NotifyHeadshotReaction();
                        _hud?.NotifyHeadshotMarker(isKill);

                        // Bright golden-crimson headshot crit sparks!
                        Color critGold = new Color(1.00f, 0.84f, 0.20f, 1f);
                        Color critCrimson = new Color(1.00f, 0.16f, 0.22f, 1f);
                        GameplayVfx.SpawnImpactBurst(hit.point, critGold, critCrimson, 14, 9.6f);
                    }
                    else
                    {
                        GameplayVfx.SpawnImpactBurst(hit.point, muzzleGold, Color.white, 7, 6.8f);
                    }
                }
                else
                {
                    // World surface ricochet sparks
                    GameplayVfx.SpawnImpactBurst(
                        hit.point + hit.normal * 0.05f,
                        muzzleGold,
                        new Color(0.86f, 0.92f, 0.98f, 1f),
                        6,
                        5.8f);
                }
            }

            // Snappy procedural kickback along local Z + upward muzzle climb
            float kickBackZ = -_forwardZSign * 0.068f;
            float muzzleClimbX = -_forwardZSign * Random.Range(5.0f, 7.8f);
            float yawJitter = Random.Range(-1.8f, 1.8f);
            float rollJitter = Random.Range(-1.6f, 1.6f);
            PlayProceduralSwing(
                new Vector3(0f, 0.014f, kickBackZ),
                new Vector3(muzzleClimbX, yawJitter, rollJitter),
                0.085f);

            if (orbitCam != null)
            {
                orbitCam.AddRecoilKick(0.85f, 0.95f);
                orbitCam.AddShake(0.06f);
            }

            _hud?.NotifyCrosshairBloom(0.28f);

            // Smooth auto-reload when the magazine runs dry!
            if (_currentAmmo <= 0)
            {
                StartManualReload();
            }
        }

        protected override void OnSecondaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            if (_isReloading)
            {
                _isReloading = false;
                _reloadTimer = 0f;
            }

            if (_ownerLocomotion == null)
            {
                _ownerLocomotion = owner.GetComponent<HeroLocomotionController>();
            }

            Vector3 liveAim = orbitCam != null ? orbitCam.GetAimPoint(grenadeMaxRange, owner) : aimPoint;
            Vector3 toAim = liveAim - owner.position;
            Vector3 blastCenter = toAim.magnitude > grenadeMaxRange
                ? owner.position + toAim.normalized * grenadeMaxRange
                : liveAim;

            // Snap tactical grenade detonation onto ground/pier surface
            if (Physics.Raycast(blastCenter + Vector3.up * 3.5f, Vector3.down, out RaycastHit groundHit, 12.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!groundHit.collider.transform.IsChildOf(owner))
                {
                    blastCenter = groundHit.point;
                }
            }

            // Procedural tactical throw / grenade launcher follow-through
            PlayProceduralThreePhase(
                windupPos: new Vector3(0.06f, 0.08f, -_forwardZSign * 0.06f),
                windupEuler: new Vector3(-_forwardZSign * 14f, -12f, 12f),
                strikePos: new Vector3(-0.02f, 0.02f, _forwardZSign * 0.14f),
                strikeEuler: new Vector3(_forwardZSign * 18f, 6f, -6f),
                followThroughPos: new Vector3(0f, 0.01f, -_forwardZSign * 0.09f),
                followThroughEuler: new Vector3(-_forwardZSign * 12f, 0f, 0f),
                duration: 0.36f,
                windupEnd: 0.28f,
                strikeEnd: 0.58f);

            EnsureAudioReady();
            PlayClip(_sfxSource, _grenadeClip, 0.96f, Random.Range(0.96f, 1.04f));

            Color turquoise = new Color(0.04f, 0.88f, 1.00f, 1f);
            Color gold = new Color(1.00f, 0.82f, 0.24f, 1f);

            GameplayVfx.SpawnImpactBurst(GetMuzzlePosition(owner), turquoise, gold, 8, 6.8f);
            GameplayVfx.SpawnAoERing(blastCenter, grenadeRadius, turquoise, gold, 0.50f);
            GameplayVfx.SpawnFireImpactBurst(blastCenter + Vector3.up * 0.45f, flameCount: 12, sparkCount: 20);
            GameplayVfx.SpawnImpactBurst(blastCenter + Vector3.up * 0.55f, gold, turquoise, 16, 11.2f);

            // Massive fiery turquoise-gold concussive blast: 85 dmg + radial knockback + 1.8s daze slow
            int count = Query.Gather(blastCenter + Vector3.up * 0.8f, grenadeRadius, out var cols);
            var hitEnemies = new HashSet<IDamageableEnemy>();
            bool multResolved = false;
            float dmgMult = 1f;

            for (int i = 0; i < count; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || !Query.Visible(owner, blastCenter + Vector3.up * 0.74f, enemy) || !hitEnemies.Add(enemy))
                {
                    continue;
                }

                if (!multResolved)
                {
                    multResolved = true;
                    var combat = owner.GetComponent<HeroCombatAndLoadout>();
                    dmgMult = combat != null ? combat.ConsumeNachoThirdHitMultiplier() : 1f;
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

                Vector3 impulse = radial * grenadeRadialKnockback + Vector3.up * grenadeUpwardLaunch;
                enemy.TakeFireHit(grenadeDamage * dmgMult, impulse, grenadeDazeDuration, grenadeDazeSlowFactor, localAttack: true);
                GameplayVfx.SpawnImpactBurst(enemy.EnemyTransform.position + Vector3.up * 1.15f, gold, turquoise, 10, 9.0f);
            }

            if (orbitCam != null)
            {
                orbitCam.AddShake(0.36f);
                orbitCam.AddRecoilKick(2.8f, 3.2f);
            }

            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            _hud?.NotifyCrosshairBloom(0.65f);
        }

        private Vector3 GetMuzzlePosition(Transform owner)
        {
            if (muzzleSocket != null) return muzzleSocket.position;
            return transform.position + transform.forward * (_forwardZSign * 0.78f);
        }

        private Vector3 GetEjectionPosition()
        {
            if (ejectionPortSocket != null) return ejectionPortSocket.position;
            return transform.position + transform.right * (_forwardZSign * 0.05f) + transform.up * 0.06f;
        }

        private static Vector3 ApplySpread(Vector3 forward, float maxAngleDegrees)
        {
            if (maxAngleDegrees <= 0.001f) return forward;

            float radius = Mathf.Sqrt(Random.value) * maxAngleDegrees;
            float azimuth = Random.Range(0f, Mathf.PI * 2f);

            Vector3 upRef = Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > 0.96f ? Vector3.right : Vector3.up;
            Vector3 right = Vector3.Cross(upRef, forward).normalized;
            Vector3 up = Vector3.Cross(forward, right).normalized;

            float tanAngle = Mathf.Tan(radius * Mathf.Deg2Rad);
            Vector3 offset = (right * Mathf.Cos(azimuth) + up * Mathf.Sin(azimuth)) * tanAngle;
            return (forward + offset).normalized;
        }

        private void EnsureMuzzleLight()
        {
            if (muzzleFlashLight != null)
            {
                muzzleFlashLight.shadows = LightShadows.None;
                muzzleFlashLight.intensity = 0f;
                muzzleFlashLight.enabled = false;
                return;
            }

            Transform host = muzzleSocket != null ? muzzleSocket : transform;
            var lightGo = new GameObject("Light_MuzzleFlash");
            lightGo.transform.SetParent(host, false);
            lightGo.transform.localPosition = Vector3.zero;

            muzzleFlashLight = lightGo.AddComponent<Light>();
            muzzleFlashLight.type = LightType.Point;
            muzzleFlashLight.color = new Color(1.00f, 0.76f, 0.28f, 1f);
            muzzleFlashLight.range = 4.6f;
            muzzleFlashLight.intensity = 0f;
            muzzleFlashLight.shadows = LightShadows.None;
            muzzleFlashLight.enabled = false;
        }

        private void TriggerMuzzleLight()
        {
            EnsureMuzzleLight();
            if (muzzleFlashLight == null) return;

            _muzzleFlashPeakIntensity = Random.Range(4.0f, 5.2f);
            _muzzleFlashTimer = 0.055f;
            muzzleFlashLight.intensity = _muzzleFlashPeakIntensity;
            muzzleFlashLight.enabled = true;
        }

        private void EnsureAudioReady()
        {
            if (!_clipsLoaded)
            {
                _clipsLoaded = true;
                _shotClips[0] = Resources.Load<AudioClip>("Audio/SFX_RifleShot_1");
                _shotClips[1] = Resources.Load<AudioClip>("Audio/SFX_RifleShot_2");
                _shotClips[2] = Resources.Load<AudioClip>("Audio/SFX_RifleShot_3");
                _reloadClip = Resources.Load<AudioClip>("Audio/SFX_RifleReload");
                _grenadeClip = Resources.Load<AudioClip>("Audio/SFX_RifleGrenade");
                _headshotDinkClip = Resources.Load<AudioClip>("Audio/SFX_HeadshotDink");
            }

            if (_sfxSource == null)
            {
                _sfxSource = GetComponent<AudioSource>();
                if (_sfxSource == null)
                {
                    _sfxSource = gameObject.AddComponent<AudioSource>();
                }
                _sfxSource.playOnAwake = false;
                _sfxSource.loop = false;
                _sfxSource.spatialBlend = 0.06f;
            }

            if (_dinkSource == null)
            {
                var dinkGo = new GameObject("RifleAudio_Headshot");
                dinkGo.transform.SetParent(transform, false);
                _dinkSource = dinkGo.AddComponent<AudioSource>();
                _dinkSource.playOnAwake = false;
                _dinkSource.loop = false;
                _dinkSource.spatialBlend = 0f;
            }

            if (_audioSettings == null)
            {
                _audioSettings = FindAnyObjectByType<SalouAudioSettings>();
            }
        }

        private void PlayRandomShotSfx()
        {
            int start = Random.Range(0, _shotClips.Length);
            AudioClip chosen = null;
            for (int i = 0; i < _shotClips.Length; i++)
            {
                int idx = (start + i) % _shotClips.Length;
                if (_shotClips[idx] != null && (idx != _lastShotClipIndex || i == _shotClips.Length - 1))
                {
                    chosen = _shotClips[idx];
                    _lastShotClipIndex = idx;
                    break;
                }
            }
            PlayClip(_sfxSource, chosen, 0.86f, Random.Range(0.95f, 1.06f));
        }

        private void PlayClip(AudioSource src, AudioClip clip, float gain, float pitch)
        {
            if (src == null || clip == null) return;
            float sfxVol = _audioSettings != null ? _audioSettings.EffectiveSfxVolume : 0.95f;
            src.pitch = pitch;
            src.PlayOneShot(clip, sfxVol * gain);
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
