using UnityEngine;

namespace Orcos4.Gameplay
{
    public enum WeaponCategory
    {
        Melee,
        Magic
    }

    /// <summary>
    /// Modular base class for all swappable Orcos 4 weapons (Runic Sword, Arcane Staff, Giant Cigarette, and future hero weapons).
    /// Handles cooldowns, optional hold-to-channel secondary attacks (e.g. Mana Flamethrower), HUD status reporting,
    /// and crisp procedural swing, thrust (estocada), and channel-hold weapon animations.
    /// </summary>
    public abstract class WeaponBase : MonoBehaviour
    {
        [Header("Weapon Identity")]
        public string weaponDisplayName = "Starter Weapon";
        public WeaponCategory category = WeaponCategory.Melee;
        public string primaryAbilityName = "Attack";
        public string secondaryAbilityName = "Special";

        [Header("Cooldowns & Mana")]
        public float primaryCooldown = 0.35f;
        public float secondaryCooldown = 2.4f;
        public float secondaryManaCost = 0f;

        [Header("Socket Alignment")]
        public Vector3 gripPositionOffset = Vector3.zero;
        public Vector3 gripEulerOffset = Vector3.zero;

        protected float PrimaryTimer;
        protected float SecondaryTimer;

        // Procedural weapon swing / thrust / 3-phase / channel motion layered on localTransform
        private float _animTimer;
        private float _animDuration;
        private Vector3 _animPosImpulse;
        private Vector3 _animPullbackPos;
        private Vector3 _animEulerImpulse;
        private bool _animSpin360;
        private bool _animIsThrust;
        private bool _animIsThreePhase;
        private Vector3 _tpWindupPos;
        private Quaternion _tpWindupRot = Quaternion.identity;
        private Vector3 _tpStrikePos;
        private Quaternion _tpStrikeRot = Quaternion.identity;
        private Vector3 _tpFollowPos;
        private Quaternion _tpFollowRot = Quaternion.identity;
        private float _tpWindupEnd = 0.34f;
        private float _tpStrikeEnd = 0.58f;

        private bool _isChannelPoseActive;
        private Vector3 _channelPosOffset;
        private Vector3 _channelEulerOffset;
        private float _channelRumblePhase;

        private Vector3 _baseLocalPos;
        private Quaternion _baseLocalRot;
        private bool _basePoseCaptured;

        // Hero attack voice pool (Standard 1..4 on all weapons; Standard 1..4 + Piti 1..4 on Giant Cigarette!)
        // Fires every 3rd attack so voice lines feel punchy without spamming every swing.
        private readonly AudioClip[] _stdAttackVoices = new AudioClip[4];
        private readonly AudioClip[] _pitiAttackVoices = new AudioClip[4];
        private bool _attackVoicesLoaded;
        private int _lastAttackVoicePick = -1;
        private int _attackVoiceHitCounter;
        private float _attackVoiceCooldown;

        public float PrimaryCooldownRemaining => Mathf.Max(0f, PrimaryTimer);
        public float SecondaryCooldownRemaining => Mathf.Max(0f, SecondaryTimer);
        public float PrimaryCooldownNormalized => primaryCooldown > 0.001f ? Mathf.Clamp01(PrimaryTimer / primaryCooldown) : 0f;
        public float SecondaryCooldownNormalized => secondaryCooldown > 0.001f ? Mathf.Clamp01(SecondaryTimer / secondaryCooldown) : 0f;
        public bool CanPrimary => PrimaryTimer <= 0f;
        public bool CanSecondary => SecondaryTimer <= 0f;

        /// <summary>
        /// Override to true for hold-to-channel RMB weapons (like Mihail's Giant Cigarette Smoke/Fire Flamethrower).
        /// </summary>
        public virtual bool SupportsSecondaryChannel => false;
        public virtual bool IsSecondaryChanneling => _isChannelPoseActive;
        protected virtual bool IncludePitiAttackVoices => false;

        protected virtual void Start()
        {
            CaptureBasePose();
        }

        public void CaptureBasePose()
        {
            _baseLocalPos = transform.localPosition;
            _baseLocalRot = transform.localRotation;
            _basePoseCaptured = true;
        }

        protected virtual void Update()
        {
            float dt = Time.deltaTime;
            if (PrimaryTimer > 0f) PrimaryTimer = Mathf.Max(0f, PrimaryTimer - dt);
            if (SecondaryTimer > 0f) SecondaryTimer = Mathf.Max(0f, SecondaryTimer - dt);
            if (_attackVoiceCooldown > 0f) _attackVoiceCooldown = Mathf.Max(0f, _attackVoiceCooldown - dt);

            UpdateProceduralMotion(dt);
        }

        public bool TryPrimaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (!CanPrimary) return false;
            PrimaryTimer = primaryCooldown;
            TryPlayHeroAttackVoice(owner, IncludePitiAttackVoices);
            OnPrimaryAttack(owner, aimPoint, orbitCam);
            return true;
        }

        public bool TrySecondaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (!CanSecondary) return false;
            SecondaryTimer = secondaryCooldown;
            TryPlayHeroAttackVoice(owner, IncludePitiAttackVoices);
            OnSecondaryAttack(owner, aimPoint, orbitCam);
            return true;
        }

        protected void TryPlayHeroAttackVoice(Transform owner, bool includePiti)
        {
            _attackVoiceHitCounter++;
            if (_attackVoiceHitCounter % 3 != 0) return;

            if (!_attackVoicesLoaded)
            {
                _attackVoicesLoaded = true;
                for (int i = 0; i < 4; i++)
                {
                    _stdAttackVoices[i] = Resources.Load<AudioClip>($"Audio/SFX_AttackStd_{i + 1}");
                    _pitiAttackVoices[i] = Resources.Load<AudioClip>($"Audio/SFX_Piti_{i + 1}");
                }
            }

            if (_attackVoiceCooldown > 0f) return;

            GameObject host = owner != null ? owner.gameObject : gameObject;
            var src = host.GetComponent<AudioSource>();
            if (src == null)
            {
                src = host.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0.12f;
                src.volume = 0.95f;
            }
            if (src.isPlaying) return;

            // Build candidate pool: indices 0..3 = Standard, indices 4..7 = Piti (only when includePiti == true)
            int maxSlot = includePiti ? 8 : 4;
            int validCount = 0;
            for (int i = 0; i < maxSlot; i++)
            {
                AudioClip c = i < 4 ? _stdAttackVoices[i] : _pitiAttackVoices[i - 4];
                if (c != null) validCount++;
            }
            if (validCount == 0) return;

            int chosen = -1;
            for (int attempt = 0; attempt < 16; attempt++)
            {
                int idx = UnityEngine.Random.Range(0, maxSlot);
                AudioClip c = idx < 4 ? _stdAttackVoices[idx] : _pitiAttackVoices[idx - 4];
                if (c != null && (idx != _lastAttackVoicePick || validCount == 1))
                {
                    chosen = idx;
                    break;
                }
            }
            if (chosen < 0)
            {
                for (int i = 0; i < maxSlot; i++)
                {
                    AudioClip c = i < 4 ? _stdAttackVoices[i] : _pitiAttackVoices[i - 4];
                    if (c != null) { chosen = i; break; }
                }
            }
            if (chosen < 0) return;

            AudioClip clip = chosen < 4 ? _stdAttackVoices[chosen] : _pitiAttackVoices[chosen - 4];
            var audioSettings = FindAnyObjectByType<SalouAudioSettings>();
            _lastAttackVoicePick = chosen;
            src.clip = clip;
            src.volume = audioSettings != null ? audioSettings.EffectiveSfxVolume : 0.95f;
            src.pitch = UnityEngine.Random.Range(0.97f, 1.03f);
            src.Play();
            _attackVoiceCooldown = 0.45f;
        }

        /// <summary>
        /// Called every frame while RMB is held on weapons where SupportsSecondaryChannel == true.
        /// Returns true while actively channeling & consuming mana.
        /// </summary>
        public virtual bool TrySecondaryChannel(
            Transform owner,
            Vector3 aimPoint,
            ThirdPersonOrbitCamera orbitCam,
            float dt,
            HeroCombatAndLoadout combat)
        {
            return false;
        }

        public virtual void StopSecondaryChannel()
        {
            _isChannelPoseActive = false;
        }

        protected abstract void OnPrimaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam);
        protected abstract void OnSecondaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam);

        protected void PlayProceduralSwing(Vector3 posImpulse, Vector3 eulerImpulse, float duration, bool spin360 = false)
        {
            if (!_basePoseCaptured) CaptureBasePose();
            _animPosImpulse = posImpulse;
            _animPullbackPos = Vector3.zero;
            _animEulerImpulse = eulerImpulse;
            _animDuration = Mathf.Max(0.08f, duration);
            _animTimer = _animDuration;
            _animSpin360 = spin360;
            _animIsThrust = false;
            _animIsThreePhase = false;
        }

        /// <summary>
        /// Crisp two-phase thrust ("estocada"): brief wind-up pullback followed by a razor-sharp forward lunge!
        /// </summary>
        protected void PlayProceduralThrust(Vector3 pullbackPos, Vector3 lungePos, Vector3 eulerPose, float duration)
        {
            if (!_basePoseCaptured) CaptureBasePose();
            _animPullbackPos = pullbackPos;
            _animPosImpulse = lungePos;
            _animEulerImpulse = eulerPose;
            _animDuration = Mathf.Max(0.10f, duration);
            _animTimer = _animDuration;
            _animSpin360 = false;
            _animIsThrust = true;
            _animIsThreePhase = false;
        }

        /// <summary>
        /// Synchronized 3-phase weapon motion:
        /// 0.0 -> windupEnd: deliberate anticipation wind-up/pull-back;
        /// windupEnd -> strikeEnd: explosive whip/jab across the strike apex into follow-through;
        /// strikeEnd -> 1.0: brief settle & smooth recovery back to the base socket pose.
        /// </summary>
        protected void PlayProceduralThreePhase(
            Vector3 windupPos,
            Vector3 windupEuler,
            Vector3 strikePos,
            Vector3 strikeEuler,
            Vector3 followThroughPos,
            Vector3 followThroughEuler,
            float duration,
            float windupEnd = 0.34f,
            float strikeEnd = 0.58f)
        {
            if (!_basePoseCaptured) CaptureBasePose();
            _tpWindupPos = windupPos;
            _tpWindupRot = Quaternion.Euler(windupEuler);
            _tpStrikePos = strikePos;
            _tpStrikeRot = Quaternion.Euler(strikeEuler);
            _tpFollowPos = followThroughPos;
            _tpFollowRot = Quaternion.Euler(followThroughEuler);
            _tpWindupEnd = Mathf.Clamp(windupEnd, 0.12f, 0.55f);
            _tpStrikeEnd = Mathf.Clamp(strikeEnd, _tpWindupEnd + 0.12f, 0.85f);
            _animDuration = Mathf.Max(0.12f, duration);
            _animTimer = _animDuration;
            _animSpin360 = false;
            _animIsThrust = false;
            _animIsThreePhase = true;
        }

        protected void CancelProceduralMotion()
        {
            _animTimer = 0f;
            _animIsThrust = false;
            _animSpin360 = false;
            _animIsThreePhase = false;
        }

        protected void SetChannelPose(bool active, Vector3 posOffset, Vector3 eulerOffset)
        {
            if (!_basePoseCaptured) CaptureBasePose();
            _isChannelPoseActive = active;
            _channelPosOffset = posOffset;
            _channelEulerOffset = eulerOffset;
        }

        private void UpdateProceduralMotion(float dt)
        {
            if (!_basePoseCaptured) return;

            if (_animTimer > 0f)
            {
                _animTimer = Mathf.Max(0f, _animTimer - dt);
                float progress = 1f - (_animTimer / _animDuration);

                if (_animIsThreePhase)
                {
                    Vector3 offset;
                    Quaternion rotOffset;
                    if (progress < _tpWindupEnd)
                    {
                        float u = progress / _tpWindupEnd;
                        float ease = u * u * (3f - 2f * u);
                        offset = Vector3.Lerp(Vector3.zero, _tpWindupPos, ease);
                        rotOffset = Quaternion.Slerp(Quaternion.identity, _tpWindupRot, ease);
                    }
                    else if (progress < _tpStrikeEnd)
                    {
                        float u = (progress - _tpWindupEnd) / (_tpStrikeEnd - _tpWindupEnd);
                        if (u < 0.50f)
                        {
                            // Explosive acceleration from wind-up into the strike apex
                            float k = u / 0.50f;
                            float snap = 1f - (1f - k) * (1f - k) * (1f - k);
                            offset = Vector3.Lerp(_tpWindupPos, _tpStrikePos, snap);
                            rotOffset = Quaternion.Slerp(_tpWindupRot, _tpStrikeRot, snap);
                        }
                        else
                        {
                            // Carry kinetic whip momentum from apex through follow-through
                            float k = (u - 0.50f) / 0.50f;
                            float ease = 1f - (1f - k) * (1f - k);
                            offset = Vector3.Lerp(_tpStrikePos, _tpFollowPos, ease);
                            rotOffset = Quaternion.Slerp(_tpStrikeRot, _tpFollowRot, ease);
                        }
                    }
                    else
                    {
                        float u = (progress - _tpStrikeEnd) / (1f - _tpStrikeEnd);
                        if (u < 0.18f)
                        {
                            // Brief follow-through settle so the strike silhouette reads clearly
                            offset = _tpFollowPos;
                            rotOffset = _tpFollowRot;
                        }
                        else
                        {
                            float k = (u - 0.18f) / 0.82f;
                            float ease = k * k * (3f - 2f * k);
                            offset = Vector3.Lerp(_tpFollowPos, Vector3.zero, ease);
                            rotOffset = Quaternion.Slerp(_tpFollowRot, Quaternion.identity, ease);
                        }
                    }

                    transform.localPosition = _baseLocalPos + offset;
                    transform.localRotation = _baseLocalRot * rotOffset;
                }
                else if (_animIsThrust)
                {
                    // 0.00 -> 0.22: sharp wind-up pullback; 0.22 -> 0.52: explosive forward lunge; 0.52 -> 1.00: smooth snap back
                    Vector3 offset;
                    float rotWeight;
                    if (progress < 0.22f)
                    {
                        float t = progress / 0.22f;
                        offset = Vector3.Lerp(Vector3.zero, _animPullbackPos, t * t);
                        rotWeight = t * 0.45f;
                    }
                    else if (progress < 0.52f)
                    {
                        float t = (progress - 0.22f) / 0.30f;
                        float snap = 1f - (1f - t) * (1f - t);
                        offset = Vector3.Lerp(_animPullbackPos, _animPosImpulse, snap);
                        rotWeight = Mathf.Lerp(0.45f, 1.0f, snap);
                    }
                    else
                    {
                        float t = (progress - 0.52f) / 0.48f;
                        offset = Vector3.Lerp(_animPosImpulse, Vector3.zero, t);
                        rotWeight = 1f - t;
                    }

                    transform.localPosition = _baseLocalPos + offset;
                    transform.localRotation = _baseLocalRot * Quaternion.Euler(_animEulerImpulse * rotWeight);
                }
                else if (_animSpin360)
                {
                    float wave = Mathf.Sin(progress * Mathf.PI);
                    float spinAngle = progress * 360f;
                    transform.localPosition = _baseLocalPos + _animPosImpulse * wave;
                    transform.localRotation = _baseLocalRot * Quaternion.Euler(70f * wave, spinAngle, 0f);
                }
                else
                {
                    float wave = Mathf.Sin(progress * Mathf.PI);
                    transform.localPosition = _baseLocalPos + _animPosImpulse * wave;
                    transform.localRotation = _baseLocalRot * Quaternion.Euler(_animEulerImpulse * wave);
                }
            }
            else if (_isChannelPoseActive)
            {
                // Smooth forward flamethrower blow pose with lively pressure rumble!
                _channelRumblePhase += dt * 36f;
                Vector3 rumble = new Vector3(
                    Mathf.Sin(_channelRumblePhase) * 0.012f,
                    Mathf.Cos(_channelRumblePhase * 1.3f) * 0.015f,
                    Mathf.Sin(_channelRumblePhase * 0.9f) * 0.010f);

                Vector3 targetPos = _baseLocalPos + _channelPosOffset + rumble;
                Quaternion targetRot = _baseLocalRot * Quaternion.Euler(_channelEulerOffset + new Vector3(Mathf.Sin(_channelRumblePhase) * 2.2f, 0f, 0f));

                transform.localPosition = Vector3.Lerp(transform.localPosition, targetPos, 1f - Mathf.Exp(-18f * dt));
                transform.localRotation = Quaternion.Slerp(transform.localRotation, targetRot, 1f - Mathf.Exp(-18f * dt));
            }
            else
            {
                transform.localPosition = Vector3.Lerp(transform.localPosition, _baseLocalPos, 1f - Mathf.Exp(-18f * dt));
                transform.localRotation = Quaternion.Slerp(transform.localRotation, _baseLocalRot, 1f - Mathf.Exp(-18f * dt));
            }
        }
    }
}
