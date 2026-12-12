using System;
using Orcos4.Characters;
using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Equips modular 4-weapon arsenal (Runic Broadsword, Arcane Staff, Giant Cigarette, Navajilla Salou, Navajilla Gitana rifle) into WeaponSocketManager,
    /// manages the hero's regenerating Mana pool for channeled RMB abilities (like Mihail's Smoke/Fire Flamethrower),
    /// handles E / Q / Mouse Scroll cycling, and drives LMB primary & RMB secondary / hold-channel attacks.
    /// </summary>
    [RequireComponent(typeof(WeaponSocketManager))]
    public class HeroCombatAndLoadout : MonoBehaviour
    {
        private const int WeaponSlotCount = 5;

        [Header("Modular Loadout Prefabs (0=Melee, 1=Magic, 2=Giant Cigarette, 3=Navajilla, 4=Navajilla Gitana rifle)")]
        public GameObject meleeWeaponPrefab;
        public GameObject magicWeaponPrefab;
        public GameObject giantCigaretteWeaponPrefab;
        public GameObject navajillaWeaponPrefab;
        public GameObject assaultRifleWeaponPrefab;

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
        private HeroSquadSwitcher _squadSwitcher;
        private PlaytestHUD _hud;
        private SalouCoopManager _coop;
        private float _remoteChannelFxTimer;

        private int _activeWeaponIndex;
        private WeaponBase _activeWeapon;
        private float _swapTimer;

        private float _currentMana;
        private float _manaRegenPauseTimer;
        private float _channelFacingAnimTimer;
        private float _secondaryChannelLatchTimer;
        private float _noManaToastCooldown;
        private float _rifleAimTimer;
        private float _rifleFxReadyAt;

        // Cached base stats & hero passive state (zero mutable static fields!)
        private float _baseMaxMana;
        private float _baseManaRegen;
        private float _baseMoveSpeed;
        private bool _baseStatsCaptured;
        private int _appliedPassiveHeroIndex = -1;
        private int _nachoAttackCounter;
        private float _nachoCritToastCooldown;

        // Virtual touch combat controls (fed by MobileTouchControls when active)
        private bool _virtualPrimaryHeld;
        private bool _virtualPrimaryPressed;
        private float _primaryBufferedUntil = -1f, _secondaryBufferedUntil = -1f;
        private int _queuedSwap;
        private readonly float[] _primaryReadyAt = new float[WeaponSlotCount];
        private readonly float[] _secondaryReadyAt = new float[WeaponSlotCount];
        private HeroCombatAudio _attackAudio;

        private void ClearIntent()
        {
            _primaryBufferedUntil = _secondaryBufferedUntil = -1f;
            _virtualPrimaryPressed = _virtualSecondaryPressed = false;
            _secondaryChannelLatchTimer = 0f;
            _queuedSwap = 0;
        }
        private bool _virtualSecondaryHeld;
        private bool _virtualSecondaryPressed;

        public int ActiveWeaponIndex => _activeWeaponIndex;
        /// <summary>Set by HeroVitals while the hero is knocked out.</summary>
        public bool Downed { get; set; }
        public WeaponBase ActiveWeapon => _activeWeapon;
        public float CurrentMana => _currentMana;
        public float MaxMana => maxMana;
        public float ManaNormalized => maxMana > 0.001f ? Mathf.Clamp01(_currentMana / maxMana) : 0f;
        public string ActiveHeroPassiveName => GetPassiveNameForHero(ResolveHeroIndex());
        public string ActiveHeroPassiveShortDesc => GetPassiveShortDescForHero(ResolveHeroIndex());

        public float GetBarricadeHealthMultiplier()
        {
            return ResolveHeroIndex() == 1 ? 1.25f : 1.0f;
        }

        public float GetGoldBonusMultiplier()
        {
            return ResolveHeroIndex() == 0 ? 1.15f : 1.0f;
        }

        public float GetMeleeDamageMultiplier()
        {
            return ResolveHeroIndex() == 1 ? 1.15f : 1.0f;
        }

        public float GetFireDamageMultiplier()
        {
            return ResolveHeroIndex() == 3 ? 1.20f : 1.0f;
        }

        public float GetMagicDamageMultiplier()
        {
            return ResolveHeroIndex() == 4 ? 1.25f : 1.0f;
        }

        public float ConsumeNachoThirdHitMultiplier()
        {
            if (ResolveHeroIndex() != 2) return 1.0f;

            _nachoAttackCounter++;
            if (_nachoAttackCounter % 3 != 0) return 1.0f;

            GameplayVfx.SpawnImpactBurst(
                transform.position + Vector3.up * 1.45f,
                new Color(1.0f, 0.84f, 0.22f, 1f),
                new Color(1.0f, 0.96f, 0.72f, 1f),
                8,
                6.2f);

            if (_nachoCritToastCooldown <= 0f)
            {
                _nachoCritToastCooldown = 1.0f;
                if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                if (_hud != null)
                {
                    _hud.ShowToast("¡TERCER GOLPE! +45 %", new Color(1.0f, 0.84f, 0.24f, 1f), 1.15f);
                }
            }

            return 1.45f;
        }

        private int ResolveHeroIndex()
        {
            if (_locomotion != null && TryMatchHeroIndex(_locomotion.heroName, out int byHeroName))
            {
                return byHeroName;
            }
            if (TryMatchHeroIndex(gameObject.name, out int byObjectName))
            {
                return byObjectName;
            }

            if (_squadSwitcher == null) _squadSwitcher = FindAnyObjectByType<HeroSquadSwitcher>();
            if (_squadSwitcher != null && _squadSwitcher.ActiveHeroObject == gameObject && _squadSwitcher.ActiveHeroIndex >= 0)
            {
                return _squadSwitcher.ActiveHeroIndex;
            }

            return 0;
        }

        private static bool TryMatchHeroIndex(string label, out int heroIndex)
        {
            heroIndex = 0;
            if (string.IsNullOrEmpty(label)) return false;
            if (label.IndexOf("David", StringComparison.OrdinalIgnoreCase) >= 0) { heroIndex = 1; return true; }
            if (label.IndexOf("Nacho", StringComparison.OrdinalIgnoreCase) >= 0) { heroIndex = 2; return true; }
            if (label.IndexOf("Mihail", StringComparison.OrdinalIgnoreCase) >= 0) { heroIndex = 3; return true; }
            if (label.IndexOf("Vadillo", StringComparison.OrdinalIgnoreCase) >= 0) { heroIndex = 4; return true; }
            if (label.IndexOf("Javier", StringComparison.OrdinalIgnoreCase) >= 0) { heroIndex = 0; return true; }
            return false;
        }

        public static string GetPassiveNameForHero(int heroIndex)
        {
            return heroIndex switch
            {
                0 => "Capitán del Puerto",
                1 => "Muralla del Nàutic",
                2 => "Combo de las 3 N",
                3 => "Calada Winston",
                4 => "Maestro de la Grieta",
                _ => "Capitán del Puerto"
            };
        }

        public static string GetPassiveShortDescForHero(int heroIndex)
        {
            return heroIndex switch
            {
                0 => "+15 % de oro y +10 % de velocidad",
                1 => "+25 % de vida para barricadas y +15 % de daño cuerpo a cuerpo",
                2 => "Cada tercer golpe inflige un 45 % más de daño",
                3 => "125 de maná y +20 % de daño de fuego",
                4 => "+45 % de regeneración de maná y +25 % de daño mágico",
                _ => "+15 % de oro y +10 % de velocidad"
            };
        }

        private void CaptureBaseStats()
        {
            if (_baseStatsCaptured) return;
            _baseMaxMana = maxMana;
            _baseManaRegen = manaRegenPerSecond;
            if (_locomotion == null) _locomotion = GetComponent<HeroLocomotionController>();
            _baseMoveSpeed = _locomotion != null ? _locomotion.moveSpeed : 6.6f;
            _baseStatsCaptured = true;
        }

        private void ApplyHeroPassiveStats()
        {
            CaptureBaseStats();
            int heroIdx = ResolveHeroIndex();
            if (_appliedPassiveHeroIndex == heroIdx) return;

            bool firstApply = _appliedPassiveHeroIndex < 0;
            _appliedPassiveHeroIndex = heroIdx;

            maxMana = heroIdx == 3 ? 125f : _baseMaxMana;
            manaRegenPerSecond = heroIdx == 4 ? _baseManaRegen * 1.45f : _baseManaRegen;

            if (_locomotion == null) _locomotion = GetComponent<HeroLocomotionController>();
            if (_locomotion != null)
            {
                _locomotion.moveSpeed = heroIdx == 0 ? _baseMoveSpeed * 1.10f : _baseMoveSpeed;
            }

            if (firstApply || _currentMana > maxMana || heroIdx == 3)
            {
                _currentMana = maxMana;
            }
        }

        public void SetVirtualCombatInput(bool primaryHeld, bool secondaryHeld, bool secondaryPressed)
        {
            if (primaryHeld && !_virtualPrimaryHeld) _virtualPrimaryPressed = true;
            _virtualPrimaryHeld = primaryHeld;
            _virtualSecondaryHeld = secondaryHeld;
            if (secondaryPressed) _virtualSecondaryPressed = true;
        }

        private void Awake()
        {
            _sockets = GetComponent<WeaponSocketManager>();
            _attackAudio = GetComponent<HeroCombatAudio>();
            if (!_attackAudio) _attackAudio = gameObject.AddComponent<HeroCombatAudio>();
            _locomotion = GetComponent<HeroLocomotionController>();
            CaptureBaseStats();
            ApplyHeroPassiveStats();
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
            if (_hud == null)
            {
                _hud = FindAnyObjectByType<PlaytestHUD>();
            }

            ApplyHeroPassiveStats();

            if (_activeWeapon == null)
            {
                EquipWeaponIndex(_activeWeaponIndex);
            }
        }

        public void ConfirmHit(bool lethal)
        {
            if (_attackAudio) _attackAudio.Contact(lethal);
        }

        public bool HasMana(float amount)
        {
            return _currentMana + 0.001f >= amount;
        }

        public void RestoreMana(float amount)
        {
            if (amount <= 0f) return;
            _currentMana = Mathf.Min(maxMana, _currentMana + amount);
        }

        public bool TryConsumeMana(float amount)
        {
            if (amount <= 0f) return true;
            if (_currentMana + 0.001f < amount) return false;
            _currentMana = Mathf.Max(0f, _currentMana - amount);
            _manaRegenPauseTimer = manaRegenDelay;
            return true;
        }

        public void ConfigureLoadout(
            GameObject meleePrefab,
            GameObject magicPrefab,
            ThirdPersonOrbitCamera orbitCam,
            int initialIndex = 0,
            GameObject giantCigarettePrefab = null,
            GameObject navajillaPrefab = null,
            GameObject assaultRiflePrefab = null)
        {
            meleeWeaponPrefab = meleePrefab;
            magicWeaponPrefab = magicPrefab;
            if (giantCigarettePrefab != null)
            {
                giantCigaretteWeaponPrefab = giantCigarettePrefab;
            }
            if (navajillaPrefab != null)
            {
                navajillaWeaponPrefab = navajillaPrefab;
            }
            if (assaultRiflePrefab != null)
            {
                assaultRifleWeaponPrefab = assaultRiflePrefab;
            }
            _orbitCam = orbitCam;
            ApplyHeroPassiveStats();
            EquipWeaponIndex(initialIndex);
        }

        private GameObject GetPrefabForSlot(int slot)
        {
            return slot switch
            {
                0 => meleeWeaponPrefab,
                1 => magicWeaponPrefab,
                2 => giantCigaretteWeaponPrefab,
                3 => navajillaWeaponPrefab,
                4 => assaultRifleWeaponPrefab,
                _ => null
            };
        }

        public void EquipWeaponIndex(int index)
        {
            ClearIntent();
            _rifleAimTimer = 0f;
            if (_locomotion != null) { _locomotion.SetChannelingAnim(false); _locomotion.SetRifleAimAnim(false); }
            if (_activeWeapon != null)
            {
                _primaryReadyAt[_activeWeaponIndex] = Time.time + _activeWeapon.PrimaryCooldownRemaining;
                _secondaryReadyAt[_activeWeaponIndex] = Time.time + _activeWeapon.SecondaryCooldownRemaining;
                _activeWeapon.StopSecondaryChannel();
            }

            int targetSlot = ((index % WeaponSlotCount) + WeaponSlotCount) % WeaponSlotCount;
            GameObject prefab = GetPrefabForSlot(targetSlot);

            if (prefab == null)
            {
                for (int i = 0; i < WeaponSlotCount; i++)
                {
                    int probe = (targetSlot + i) % WeaponSlotCount;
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
                    _activeWeapon.Feedback = _attackAudio;
                    _activeWeapon.RestoreCooldowns(_primaryReadyAt[targetSlot], _secondaryReadyAt[targetSlot]);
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
            if (_activeWeapon && _activeWeapon.AwaitingContact)
            {
                _queuedSwap = step;
                return;
            }
            if (_swapTimer > 0f) return;
            _swapTimer = swapCooldown;

            int dir = step >= 0 ? 1 : -1;
            for (int offset = 1; offset <= WeaponSlotCount; offset++)
            {
                int candidate = ((_activeWeaponIndex + dir * offset) % WeaponSlotCount + WeaponSlotCount) % WeaponSlotCount;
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
            if (Downed || (_coop != null && _coop.GameplayInputBlocked))
            {
                ClearIntent();
                _virtualPrimaryHeld = _virtualSecondaryHeld = _virtualSecondaryPressed = false;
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
            if (_secondaryChannelLatchTimer > 0f) _secondaryChannelLatchTimer = Mathf.Max(0f, _secondaryChannelLatchTimer - dt);
            if (_noManaToastCooldown > 0f) _noManaToastCooldown = Mathf.Max(0f, _noManaToastCooldown - dt);
            if (_remoteChannelFxTimer > 0f) _remoteChannelFxTimer = Mathf.Max(0f, _remoteChannelFxTimer - dt);
            if (_nachoCritToastCooldown > 0f) _nachoCritToastCooldown = Mathf.Max(0f, _nachoCritToastCooldown - dt);
            if (_rifleAimTimer > 0f)
            {
                _rifleAimTimer -= dt;
                if (_rifleAimTimer <= 0f && _locomotion != null) _locomotion.SetRifleAimAnim(false);
            }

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
            var mouse = _orbitCam && !_orbitCam.IsCursorLocked ? null : Mouse.current;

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

            if (swapDir == 0 && _queuedSwap != 0 && _swapTimer <= 0f) swapDir = _queuedSwap;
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
                ClearIntent();
                if (_locomotion != null) _locomotion.SetChannelingAnim(false);
                if (_activeWeapon != null && _activeWeapon.IsSecondaryChanneling)
                {
                    _activeWeapon.StopSecondaryChannel();
                }
                return;
            }

            if (_activeWeapon == null) return;

            if (_activeWeapon is AssaultRifleWeapon rifle && kb != null && kb.rKey.wasPressedThisFrame)
            {
                rifle.StartManualReload();
            }

            bool primaryHeld = _virtualPrimaryHeld || (mouse != null && mouse.leftButton.isPressed);
            bool secondaryHeld = _virtualSecondaryHeld || (mouse != null && mouse.rightButton.isPressed);
            bool secondaryPressed = _virtualSecondaryPressed || (mouse != null && mouse.rightButton.wasPressedThisFrame);
            if (_virtualPrimaryPressed || (mouse != null && mouse.leftButton.wasPressedThisFrame))
                _primaryBufferedUntil = Time.time + .145f;
            if (secondaryPressed) _secondaryBufferedUntil = Time.time + .215f;
            _virtualPrimaryPressed = _virtualSecondaryPressed = false;

            // A special has priority over held fire. A short tap during wind-up
            // should still land after the current strike has made contact.
            bool isChannelingNow = false;
            if (_activeWeapon.SupportsSecondaryChannel)
            {
                if (_activeWeapon.AwaitingContact && (secondaryHeld || Time.time <= _secondaryBufferedUntil)) return;
                if (Time.time <= _secondaryBufferedUntil)
                {
                    _secondaryBufferedUntil = -1f;
                    _secondaryChannelLatchTimer = .34f;
                    secondaryPressed = true;
                }
                bool wantChannel = secondaryHeld || _secondaryChannelLatchTimer > 0f;
                if (wantChannel)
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
                    else
                    {
                        _secondaryChannelLatchTimer = 0f;
                        if (_locomotion != null) _locomotion.SetChannelingAnim(false);
                        if (secondaryPressed && _noManaToastCooldown <= 0f)
                        {
                            _noManaToastCooldown = 1.2f;
                            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                            if (_hud != null) _hud.ShowToast("Sin maná para llamarada", new Color(0.22f, 0.90f, 1.0f, 1f), 1.2f);
                        }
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
            else if (Time.time <= _secondaryBufferedUntil && _activeWeapon.CanSecondary)
            {
                _secondaryBufferedUntil = -1f;
                float manaCost = _activeWeapon.secondaryManaCost;
                if (manaCost > 0f && !HasMana(manaCost))
                {
                    if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                    if (_hud != null)
                    {
                        _hud.ShowToast("Sin maná", new Color(0.22f, 0.90f, 1.0f, 1f), 1.25f);
                    }
                }
                else
                {
                    Vector3 aimPoint = ResolveAimPoint();
                    if (_activeWeapon.TrySecondaryAttack(transform, aimPoint, _orbitCam))
                    {
                        TryConsumeMana(manaCost);
                        _primaryBufferedUntil = -1f;
                        FaceAimAndTriggerAnim(aimPoint);
                        if (_coop != null && _coop.IsInRoom) _coop.QueueAttackFxEvent(_activeWeaponIndex, true, aimPoint);
                    }
                }
            }

            // LMB Primary Attack (hold-friendly for fluid melee thrust/combo & rapid magic bolts)
            float primaryCost = _activeWeapon.primaryManaCost;
            if (!isChannelingNow && (primaryHeld || Time.time <= _primaryBufferedUntil) && _activeWeapon.CanPrimary &&
                primaryCost > 0f && !HasMana(primaryCost))
            {
                _primaryBufferedUntil = -1f;
                if (_noManaToastCooldown <= 0f)
                {
                    _noManaToastCooldown = 1.4f;
                    if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                    if (_hud != null) _hud.ShowToast("Sin maná: espera a que se recargue", new Color(0.22f, 0.90f, 1.0f, 1f), 1.1f);
                }
            }
            else if (!isChannelingNow && (primaryHeld || Time.time <= _primaryBufferedUntil) && _activeWeapon.CanPrimary)
            {
                Vector3 aimPoint = ResolveAimPoint();
                if (_activeWeapon.TryPrimaryAttack(transform, aimPoint, _orbitCam))
                {
                    TryConsumeMana(primaryCost);
                    _primaryBufferedUntil = -1f;
                    FaceAimAndTriggerAnim(aimPoint);
                    bool rifleBurst = _activeWeapon is AssaultRifleWeapon;
                    if (_coop != null && _coop.IsInRoom && (!rifleBurst || Time.time >= _rifleFxReadyAt))
                    {
                        _rifleFxReadyAt = Time.time + 0.3f;
                        _coop.QueueAttackFxEvent(_activeWeaponIndex, false, aimPoint);
                    }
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

            if (_activeWeapon is AssaultRifleWeapon)
            {
                // Full-auto: hold the extended aiming pose instead of re-triggering a cast every shot.
                _locomotion.SetRifleAimAnim(true);
                _rifleAimTimer = 0.45f;
            }
            else if (_activeWeapon != null && _activeWeapon.category == WeaponCategory.Magic)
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
