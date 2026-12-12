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
        /// <summary>Mana spent by each primary attack (the staff bolts); 0 = free.</summary>
        public float primaryManaCost = 0f;

        [Header("Socket Alignment")]
        public Vector3 gripPositionOffset = Vector3.zero;
        public Vector3 gripEulerOffset = Vector3.zero;

        private float _primaryAt, _secondaryAt;
        internal readonly CombatQuery Query = new CombatQuery();
        internal HeroCombatAudio Feedback { get; set; }
        internal virtual bool AwaitingContact => false;
        protected virtual float SpecialRecovery => .28f;

        internal void RestoreCooldowns(float primaryAt, float secondaryAt)
        {
            _primaryAt = primaryAt;
            _secondaryAt = secondaryAt;
        }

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

        public float PrimaryCooldownRemaining => Mathf.Max(0f, _primaryAt - Time.time);
        public float SecondaryCooldownRemaining => Mathf.Max(0f, _secondaryAt - Time.time);
        public float PrimaryCooldownNormalized => Mathf.Clamp01(PrimaryCooldownRemaining / Mathf.Max(.001f, primaryCooldown));
        public float SecondaryCooldownNormalized => Mathf.Clamp01(SecondaryCooldownRemaining / Mathf.Max(.001f, secondaryCooldown));
        public bool CanPrimary => Time.time >= _primaryAt && !AwaitingContact && !IsSecondaryChanneling;
        public bool CanSecondary => Time.time >= _secondaryAt && !AwaitingContact;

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
            UpdateProceduralMotion(Time.deltaTime);
        }

        /// <summary>Full-auto weapons fire too often for the hero's attack barks.</summary>
        protected virtual bool PrimaryAttackBarks => true;

        public bool TryPrimaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (!owner || !CanPrimary) return false;
            // Keep the cadence steady when the next frame arrives slightly late.
            float late = Mathf.Clamp(Time.time - _primaryAt, 0, Mathf.Min(Time.deltaTime, .033f));
            _primaryAt = Time.time + primaryCooldown - (Time.time - _primaryAt < .04f ? late : 0f);
            if (Feedback && PrimaryAttackBarks) Feedback.Attack(IncludePitiAttackVoices);
            OnPrimaryAttack(owner, aimPoint, orbitCam);
            return true;
        }

        public bool TrySecondaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (!owner || !CanSecondary) return false;
            _secondaryAt = Time.time + secondaryCooldown;
            _primaryAt = Mathf.Max(_primaryAt, Time.time + SpecialRecovery);
            if (Feedback) Feedback.Attack(IncludePitiAttackVoices);
            OnSecondaryAttack(owner, aimPoint, orbitCam);
            return true;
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
