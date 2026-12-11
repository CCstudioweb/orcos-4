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

        [Header("Cooldowns")]
        public float primaryCooldown = 0.35f;
        public float secondaryCooldown = 2.4f;

        [Header("Socket Alignment")]
        public Vector3 gripPositionOffset = Vector3.zero;
        public Vector3 gripEulerOffset = Vector3.zero;

        protected float PrimaryTimer;
        protected float SecondaryTimer;

        // Procedural weapon swing / thrust / channel motion layered on localTransform
        private float _animTimer;
        private float _animDuration;
        private Vector3 _animPosImpulse;
        private Vector3 _animPullbackPos;
        private Vector3 _animEulerImpulse;
        private bool _animSpin360;
        private bool _animIsThrust;

        private bool _isChannelPoseActive;
        private Vector3 _channelPosOffset;
        private Vector3 _channelEulerOffset;
        private float _channelRumblePhase;

        private Vector3 _baseLocalPos;
        private Quaternion _baseLocalRot;
        private bool _basePoseCaptured;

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

            UpdateProceduralMotion(dt);
        }

        public bool TryPrimaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (!CanPrimary) return false;
            PrimaryTimer = primaryCooldown;
            OnPrimaryAttack(owner, aimPoint, orbitCam);
            return true;
        }

        public bool TrySecondaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (!CanSecondary) return false;
            SecondaryTimer = secondaryCooldown;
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

                if (_animIsThrust)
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
