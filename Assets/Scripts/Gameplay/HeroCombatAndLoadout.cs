using Orcos4.Characters;
using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Equips modular 3-weapon arsenal (Runic Broadsword, Arcane Staff, Giant Cigarette) into WeaponSocketManager,
    /// manages the hero's regenerating Mana pool for channeled RMB abilities (like Mihail's Smoke/Fire Flamethrower),
    /// handles E / Q / Mouse Scroll cycling, and drives LMB primary & RMB secondary / hold-channel attacks.
    /// </summary>
    [RequireComponent(typeof(WeaponSocketManager))]
    public class HeroCombatAndLoadout : MonoBehaviour
    {
        [Header("Modular Loadout Prefabs (0=Melee, 1=Magic, 2=Giant Cigarette)")]
        public GameObject meleeWeaponPrefab;
        public GameObject magicWeaponPrefab;
        public GameObject giantCigaretteWeaponPrefab;

        [Header("Hero Mana Pool")]
        public float maxMana = 100f;
        public float manaRegenPerSecond = 18f;
        public float manaRegenDelay = 0.6f;

        [Header("Settings")]
        public float aimMaxRange = 80f;
        public float swapCooldown = 0.18f;

        private WeaponSocketManager _sockets;
        private HeroLocomotionController _locomotion;
        private ThirdPersonOrbitCamera _orbitCam;
        private TrapPlacerController _trapPlacer;
        private SalouCoopManager _coop;
        private float _remoteChannelFxTimer;

        private int _activeWeaponIndex;
        private WeaponBase _activeWeapon;
        private float _swapTimer;

        private float _currentMana;
        private float _manaRegenPauseTimer;
        private float _channelFacingAnimTimer;

        // Virtual touch combat controls (fed by MobileTouchControls when active)
        private bool _virtualPrimaryHeld;
        private bool _virtualSecondaryHeld;
        private bool _virtualSecondaryPressed;

        public int ActiveWeaponIndex => _activeWeaponIndex;
        public WeaponBase ActiveWeapon => _activeWeapon;
        public float CurrentMana => _currentMana;
        public float MaxMana => maxMana;
        public float ManaNormalized => maxMana > 0.001f ? Mathf.Clamp01(_currentMana / maxMana) : 0f;

        public void SetVirtualCombatInput(bool primaryHeld, bool secondaryHeld, bool secondaryPressed)
        {
            _virtualPrimaryHeld = primaryHeld;
            _virtualSecondaryHeld = secondaryHeld;
            if (secondaryPressed) _virtualSecondaryPressed = true;
        }

        private void Awake()
        {
            _sockets = GetComponent<WeaponSocketManager>();
            _locomotion = GetComponent<HeroLocomotionController>();
            _currentMana = maxMana;
        }

        private void Start()
        {
            if (_orbitCam == null && Camera.main != null)
            {
                _orbitCam = Camera.main.GetComponent<ThirdPersonOrbitCamera>();
            }
            if (_trapPlacer == null)
            {
                _trapPlacer = FindAnyObjectByType<TrapPlacerController>();
            }

            if (_activeWeapon == null)
            {
                EquipWeaponIndex(_activeWeaponIndex);
            }
        }

        public bool HasMana(float amount)
        {
            return _currentMana >= amount;
        }

        public bool TryConsumeMana(float amount)
        {
            if (amount <= 0f) return true;
            if (_currentMana <= 0.01f) return false;
            _currentMana = Mathf.Max(0f, _currentMana - amount);
            _manaRegenPauseTimer = manaRegenDelay;
            return true;
        }

        public void ConfigureLoadout(
            GameObject meleePrefab,
            GameObject magicPrefab,
            ThirdPersonOrbitCamera orbitCam,
            int initialIndex = 0,
            GameObject giantCigarettePrefab = null)
        {
            meleeWeaponPrefab = meleePrefab;
            magicWeaponPrefab = magicPrefab;
            if (giantCigarettePrefab != null)
            {
                giantCigaretteWeaponPrefab = giantCigarettePrefab;
            }
            _orbitCam = orbitCam;
            EquipWeaponIndex(initialIndex);
        }

        private GameObject GetPrefabForSlot(int slot)
        {
            return slot switch
            {
                0 => meleeWeaponPrefab,
                1 => magicWeaponPrefab,
                2 => giantCigaretteWeaponPrefab,
                _ => null
            };
        }

        public void EquipWeaponIndex(int index)
        {
            if (_activeWeapon != null)
            {
                _activeWeapon.StopSecondaryChannel();
            }

            int targetSlot = ((index % 3) + 3) % 3;
            GameObject prefab = GetPrefabForSlot(targetSlot);

            if (prefab == null)
            {
                for (int i = 0; i < 3; i++)
                {
                    int probe = (targetSlot + i) % 3;
                    prefab = GetPrefabForSlot(probe);
                    if (prefab != null)
                    {
                        targetSlot = probe;
                        break;
                    }
                }
            }

            _activeWeaponIndex = targetSlot;

            if (_sockets == null) _sockets = GetComponent<WeaponSocketManager>();
            if (prefab == null || _sockets == null)
            {
                _activeWeapon = null;
                return;
            }

            Vector3 posOffset = Vector3.zero;
            Vector3 eulerOffset = Vector3.zero;
            var prefabWeapon = prefab.GetComponent<WeaponBase>();
            if (prefabWeapon != null)
            {
                posOffset = prefabWeapon.gripPositionOffset;
                eulerOffset = prefabWeapon.gripEulerOffset;
            }

            GameObject instance = _sockets.EquipRightHand(prefab, posOffset, eulerOffset);
            if (instance != null)
            {
                _activeWeapon = instance.GetComponent<WeaponBase>();
                if (_activeWeapon != null)
                {
                    _activeWeapon.CaptureBasePose();
                }
            }
            else
            {
                _activeWeapon = null;
            }
        }

        public void SwapWeapon(int step = 1)
        {
            if (_swapTimer > 0f) return;
            _swapTimer = swapCooldown;

            int dir = step >= 0 ? 1 : -1;
            for (int offset = 1; offset <= 3; offset++)
            {
                int candidate = ((_activeWeaponIndex + dir * offset) % 3 + 3) % 3;
                if (GetPrefabForSlot(candidate) != null)
                {
                    EquipWeaponIndex(candidate);
                    return;
                }
            }
        }

        private void Update()
        {
            if (_locomotion != null && !_locomotion.isLocallyControlled) return;
            if (_coop == null) _coop = FindAnyObjectByType<SalouCoopManager>();
            if (_coop != null && _coop.IsLobbyOpen)
            {
                if (_activeWeapon != null && _activeWeapon.IsSecondaryChanneling)
                {
                    _activeWeapon.StopSecondaryChannel();
                }
                if (_locomotion != null) _locomotion.SetChannelingAnim(false);
                return;
            }

            float dt = Time.deltaTime;
            if (_swapTimer > 0f) _swapTimer = Mathf.Max(0f, _swapTimer - dt);
            if (_channelFacingAnimTimer > 0f) _channelFacingAnimTimer = Mathf.Max(0f, _channelFacingAnimTimer - dt);
            if (_remoteChannelFxTimer > 0f) _remoteChannelFxTimer = Mathf.Max(0f, _remoteChannelFxTimer - dt);

            // Smooth Mana regeneration after brief pause when not channeling
            if (_manaRegenPauseTimer > 0f)
            {
                _manaRegenPauseTimer = Mathf.Max(0f, _manaRegenPauseTimer - dt);
            }
            else if (_currentMana < maxMana)
            {
                _currentMana = Mathf.Min(maxMana, _currentMana + manaRegenPerSecond * dt);
            }

            if (_orbitCam == null && Camera.main != null)
            {
                _orbitCam = Camera.main.GetComponent<ThirdPersonOrbitCamera>();
            }

            var kb = Keyboard.current;
            var mouse = Mouse.current;

            // Weapon cycle via E (next), Q (previous), or Mouse Scroll (when Alt is NOT held for camera zoom)
            int swapDir = 0;
            if (kb != null)
            {
                if (kb.eKey.wasPressedThisFrame) swapDir = 1;
                else if (kb.qKey.wasPressedThisFrame) swapDir = -1;
            }

            if (swapDir == 0 && mouse != null && (kb == null || !kb.leftAltKey.isPressed))
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (scrollY > 0.05f) swapDir = 1;
                else if (scrollY < -0.05f) swapDir = -1;
            }

            if (swapDir != 0)
            {
                if (_trapPlacer != null && _trapPlacer.IsInPlacementMode)
                {
                    _trapPlacer.ExitPlacementMode();
                }
                SwapWeapon(swapDir);
            }

            if (_trapPlacer == null) _trapPlacer = FindAnyObjectByType<TrapPlacerController>();
            if (_trapPlacer != null && _trapPlacer.IsInPlacementMode)
            {
                if (_activeWeapon != null && _activeWeapon.IsSecondaryChanneling)
                {
                    _activeWeapon.StopSecondaryChannel();
                }
                return;
            }

            if (_activeWeapon == null) return;

            bool primaryHeld = _virtualPrimaryHeld || (mouse != null && mouse.leftButton.isPressed);
            bool secondaryHeld = _virtualSecondaryHeld || (mouse != null && mouse.rightButton.isPressed);
            bool secondaryPressed = _virtualSecondaryPressed || (mouse != null && mouse.rightButton.wasPressedThisFrame);
            _virtualSecondaryPressed = false;

            // RMB Secondary: supports BOTH Hold-to-Channel Mana Flamethrower AND Classic One-Shot Specials!
            bool isChannelingNow = false;
            if (_activeWeapon.SupportsSecondaryChannel)
            {
                if (secondaryHeld)
                {
                    Vector3 aimPoint = ResolveAimPoint();
                    isChannelingNow = _activeWeapon.TrySecondaryChannel(transform, aimPoint, _orbitCam, dt, this);
                    if (isChannelingNow)
                    {
                        FaceAimOnly(aimPoint);
                        if (_locomotion != null) _locomotion.SetChannelingAnim(true);
                        if (_coop != null && _coop.IsInRoom && _remoteChannelFxTimer <= 0f)
                        {
                            _remoteChannelFxTimer = 0.22f;
                            _coop.QueueAttackFxEvent(_activeWeaponIndex, true, aimPoint);
                        }
                    }
                    else if (_locomotion != null)
                    {
                        _locomotion.SetChannelingAnim(false);
                    }
                }
                else
                {
                    if (_activeWeapon.IsSecondaryChanneling)
                    {
                        _activeWeapon.StopSecondaryChannel();
                    }
                    if (_locomotion != null) _locomotion.SetChannelingAnim(false);
                }
            }
            else if (secondaryPressed && _activeWeapon.CanSecondary)
            {
                Vector3 aimPoint = ResolveAimPoint();
                if (_activeWeapon.TrySecondaryAttack(transform, aimPoint, _orbitCam))
                {
                    FaceAimAndTriggerAnim(aimPoint);
                    if (_coop != null && _coop.IsInRoom) _coop.QueueAttackFxEvent(_activeWeaponIndex, true, aimPoint);
                }
            }

            // LMB Primary Attack (hold-friendly for fluid melee thrust/combo & rapid magic bolts)
            if (!isChannelingNow && primaryHeld && _activeWeapon.CanPrimary)
            {
                Vector3 aimPoint = ResolveAimPoint();
                if (_activeWeapon.TryPrimaryAttack(transform, aimPoint, _orbitCam))
                {
                    FaceAimAndTriggerAnim(aimPoint);
                    if (_coop != null && _coop.IsInRoom) _coop.QueueAttackFxEvent(_activeWeaponIndex, false, aimPoint);
                }
            }
        }

        private Vector3 ResolveAimPoint()
        {
            if (_orbitCam != null)
            {
                return _orbitCam.GetAimPoint(aimMaxRange, transform);
            }

            Camera cam = Camera.main;
            if (cam != null)
            {
                return cam.transform.position + cam.transform.forward * 25f;
            }
            return transform.position + transform.forward * 15f;
        }

        private void FaceAimOnly(Vector3 aimPoint)
        {
            if (_locomotion == null) return;
            Vector3 aimDir = aimPoint - transform.position;
            aimDir.y = 0f;
            if (aimDir.sqrMagnitude > 0.01f)
            {
                _locomotion.RequestAimFacing(aimDir.normalized, 0.20f);
            }
        }

        private void FaceAimAndTriggerAnim(Vector3 aimPoint)
        {
            if (_locomotion == null) return;

            Vector3 aimDir = aimPoint - transform.position;
            aimDir.y = 0f;
            if (aimDir.sqrMagnitude > 0.01f)
            {
                _locomotion.RequestAimFacing(aimDir.normalized, 0.36f);
            }

            if (_activeWeapon != null && _activeWeapon.category == WeaponCategory.Magic)
            {
                _locomotion.TriggerRangedAnim();
            }
            else if (_activeWeapon is GiantCigaretteWeapon)
            {
                _locomotion.TriggerThrustAnim();
            }
            else
            {
                _locomotion.TriggerMeleeAnim();
            }
        }
    }
}
