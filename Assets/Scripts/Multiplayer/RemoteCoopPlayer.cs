using Orcos4.Characters;
using Orcos4.Gameplay;
using UnityEngine;

namespace Orcos4.Multiplayer
{
    /// <summary>
    /// Represents a remote co-op teammate in Port Esportiu de Salou.
    /// Instantiates the friend's actual 3D Hero Prefab from HeroSquadSwitcher.roster,
    /// equips their active weapon in WeaponSocketManager, interpolates movement & yaw smoothly,
    /// drives Animator parameters, renders remote combat VFX, and displays a floating marine-gold nameplate.
    /// </summary>
    public class RemoteCoopPlayer : MonoBehaviour
    {
        private const float InterpRate = 14f;
        private const float SnapDistanceSq = 144f; // 12m teleport threshold
        private const float MaxRunSpeedMetersPerSec = 9.76f;
        private const float MaxNameplateDistance = 68f;

        private string _playerId = "";
        private string _displayName = "Amigo";
        private int _heroIndex = -1;
        private int _slotIndex;
        private bool _isHost;
        private int _weaponIndex = -1;
        private bool _isChanneling;

        private HeroSquadSwitcher _squadSwitcher;
        private GameObject _heroVisual;
        private Animator _animator;
        private WeaponSocketManager _sockets;
        private float _heroHeight = 1.82f;

        // Target networked state
        private Vector3 _targetPos;
        private float _targetYaw;
        private float _targetSpeed;
        private bool _targetGrounded = true;
        private float _smoothedAnimSpeed;
        private float _channelVfxTimer;

        // Cached Animator parameter hashes & flags (zero missing-param warnings, zero mutable statics)
        private int _speedHash;
        private int _isGroundedHash;
        private int _groundedHash;
        private int _triggerAttackHash;
        private int _triggerMeleeHash;
        private int _triggerThrustHash;
        private int _triggerRangedHash;
        private int _isChannelingHash;

        private bool _hasSpeedParam;
        private bool _hasIsGroundedParam;
        private bool _hasGroundedParam;
        private bool _hasTriggerAttack;
        private bool _hasTriggerMelee;
        private bool _hasTriggerThrust;
        private bool _hasTriggerRanged;
        private bool _hasIsChanneling;

        // Instance-owned IMGUI nameplate resources (cleaned up in OnDestroy)
        private Texture2D _whiteTex;
        private GUIStyle _nameStyle;
        private GUIStyle _hostBadgeStyle;
        private bool _stylesReady;

        private readonly Color _colNavyPill = new Color(0.03f, 0.11f, 0.20f, 0.86f);
        private readonly Color _colGoldBorder = new Color(1.00f, 0.82f, 0.34f, 0.96f);
        private readonly Color _colTurquoise = new Color(0.00f, 0.78f, 0.92f, 1.00f);
        private readonly Color _colSunWhite = new Color(0.98f, 0.99f, 1.00f, 1.00f);
        private readonly Color _colHostText = new Color(0.05f, 0.10f, 0.16f, 1.00f);

        public string PlayerId => _playerId;
        public string DisplayName => _displayName;
        public int HeroIndex => _heroIndex;
        public int SlotIndex => _slotIndex;
        public bool IsHost => _isHost;
        public int WeaponIndex => _weaponIndex;
        public bool IsChanneling => _isChanneling;

        private void Awake()
        {
            _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();
        }

        private void OnDestroy()
        {
            if (_heroVisual != null)
            {
                Destroy(_heroVisual);
                _heroVisual = null;
            }
            if (_whiteTex != null)
            {
                Destroy(_whiteTex);
                _whiteTex = null;
            }
        }

        public void Initialize(
            string playerId,
            string displayName,
            int heroIndex,
            int slotIndex,
            bool isHost,
            HeroSquadSwitcher squadSwitcher)
        {
            _playerId = playerId ?? "";
            _displayName = string.IsNullOrWhiteSpace(displayName) ? "Jugador" : displayName.Trim();
            _slotIndex = slotIndex;
            _isHost = isHost;
            _squadSwitcher = squadSwitcher != null ? squadSwitcher : FindAnyObjectByType<HeroSquadSwitcher>();

            name = $"RemoteCoop_{_displayName}_{_slotIndex}";
            _targetPos = transform.position;
            _targetYaw = transform.eulerAngles.y;

            EnsureHeroVisual(heroIndex);
        }

        public void ApplyNetworkState(CoopPlayerState state, bool isHost, bool snapImmediate = false)
        {
            if (state == null) return;

            if (!string.IsNullOrWhiteSpace(state.name))
            {
                _displayName = state.name.Trim();
            }
            _slotIndex = state.slotIndex;
            _isHost = isHost;

            if (state.heroIndex != _heroIndex || _heroVisual == null)
            {
                EnsureHeroVisual(state.heroIndex);
            }

            if (state.weaponIndex != _weaponIndex)
            {
                EquipRemoteWeapon(state.weaponIndex);
            }

            _targetPos = new Vector3(state.x, state.y, state.z);
            _targetYaw = state.yaw;
            _targetSpeed = Mathf.Max(0f, state.speed);
            _targetGrounded = state.grounded;
            _isChanneling = state.channeling;

            if (snapImmediate || (transform.position - _targetPos).sqrMagnitude > SnapDistanceSq)
            {
                transform.position = _targetPos;
                transform.rotation = Quaternion.Euler(0f, _targetYaw, 0f);
            }
        }

        public void PlayRemoteAttackFx(CoopAttackFxPayload fx)
        {
            if (fx.weaponIndex != _weaponIndex)
            {
                EquipRemoteWeapon(fx.weaponIndex);
            }

            Vector3 aimPoint = new Vector3(fx.ax, fx.ay, fx.az);
            Vector3 origin = transform.position + Vector3.up * (_heroHeight * 0.65f);
            Vector3 flatDir = aimPoint - transform.position;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude > 0.01f)
            {
                _targetYaw = Mathf.Atan2(flatDir.x, flatDir.z) * Mathf.Rad2Deg;
            }
            Vector3 forward = flatDir.sqrMagnitude > 0.01f ? flatDir.normalized : transform.forward;

            // Trigger matching Animator attack state
            if (_animator != null)
            {
                if (fx.weaponIndex == 2 || fx.weaponIndex == 3)
                {
                    if (_hasTriggerThrust) _animator.SetTrigger(_triggerThrustHash);
                    else if (_hasTriggerAttack) _animator.SetTrigger(_triggerAttackHash);
                    else if (_hasTriggerMelee) _animator.SetTrigger(_triggerMeleeHash);
                }
                else if (fx.weaponIndex == 1 || fx.weaponIndex == 4)
                {
                    if (_hasTriggerRanged) _animator.SetTrigger(_triggerRangedHash);
                    else if (_hasTriggerAttack) _animator.SetTrigger(_triggerAttackHash);
                }
                else
                {
                    if (_hasTriggerAttack) _animator.SetTrigger(_triggerAttackHash);
                    else if (_hasTriggerMelee) _animator.SetTrigger(_triggerMeleeHash);
                }
            }

            // Spawn weapon-themed VFX via GameplayVfx
            Vector3 burstPos = (aimPoint - origin).sqrMagnitude > 0.25f && (aimPoint - origin).sqrMagnitude < 4900f
                ? aimPoint
                : origin + forward * 2.4f;

            if (fx.weaponIndex == 4)
            {
                // Navajilla Gitana rifle: muzzle flash + tracer burst, or the grenade blast
                Color muzzleGold = new Color(1.00f, 0.90f, 0.38f, 1f);
                Color muzzleOrange = new Color(1.00f, 0.52f, 0.12f, 1f);
                Color turquoise = new Color(0.04f, 0.88f, 1.00f, 1f);
                GameplayVfx.SpawnImpactBurst(origin + forward * 0.9f, muzzleGold, muzzleOrange, 5, 5.4f);
                if (fx.isSecondary)
                {
                    GameplayVfx.SpawnAoERing(burstPos, 5.4f, turquoise, muzzleGold, 0.5f);
                    GameplayVfx.SpawnFireImpactBurst(burstPos + Vector3.up * 0.45f, flameCount: 12, sparkCount: 20);
                }
                else
                {
                    GameplayVfx.SpawnImpactBurst(burstPos, muzzleGold, Color.white, 6, 6.2f);
                }
            }
            else if (fx.weaponIndex == 3)
            {
                // Navajilla Salou: razor silver thrust or golden-turquoise shockwave cone
                Color silver = new Color(0.92f, 0.96f, 1.00f, 1f);
                Color gold = new Color(1.00f, 0.84f, 0.22f, 1f);
                Color turquoise = new Color(0.00f, 0.84f, 0.96f, 1f);
                if (fx.isSecondary)
                {
                    GameplayVfx.SpawnSlashArc(origin, forward, 4.6f, 140f, gold);
                    GameplayVfx.SpawnImpactBurst(origin + forward * 2.0f, gold, turquoise, 12, 8.2f);
                }
                else
                {
                    GameplayVfx.SpawnSlashArc(origin, forward, 2.5f, 38f, silver);
                    GameplayVfx.SpawnImpactBurst(origin + forward * 1.8f, silver, Color.white, 7, 6.8f);
                }
            }
            else if (fx.weaponIndex == 2)
            {
                // Mihail's Giant Cigarette: fiery ember thrust / smoke blast
                Color ember = new Color(1.00f, 0.44f, 0.10f, 1f);
                Color gold = new Color(1.00f, 0.85f, 0.35f, 1f);
                GameplayVfx.SpawnImpactBurst(origin + forward * 1.9f, ember, gold, fx.isSecondary ? 10 : 8, 7.2f);
                if (fx.isSecondary)
                {
                    GameplayVfx.SpawnAoERing(origin + forward * 2.8f, 2.2f, ember, gold, 0.28f);
                }
            }
            else if (fx.weaponIndex == 1)
            {
                // Arcane Staff: electric turquoise / violet bolt burst
                Color arcane = new Color(0.16f, 0.82f, 1.00f, 1f);
                Color violet = new Color(0.68f, 0.42f, 1.00f, 1f);
                GameplayVfx.SpawnImpactBurst(origin + forward * 1.1f, arcane, violet, 6, 5.5f);
                GameplayVfx.SpawnImpactBurst(burstPos, arcane, violet, fx.isSecondary ? 14 : 9, fx.isSecondary ? 8.5f : 6.5f);
                if (fx.isSecondary)
                {
                    GameplayVfx.SpawnAoERing(burstPos, 3.0f, arcane, violet, 0.36f);
                }
            }
            else
            {
                // Runic Broadsword: coastal turquoise/gold slash arc + sparks
                Color slashCol = fx.isSecondary
                    ? new Color(1.00f, 0.78f, 0.28f, 1f)
                    : new Color(0.00f, 0.78f, 0.94f, 1f);
                float arc = fx.isSecondary ? 330f : 125f;
                GameplayVfx.SpawnSlashArc(origin, forward, fx.isSecondary ? 3.2f : 2.5f, arc, slashCol);
                GameplayVfx.SpawnImpactBurst(origin + forward * 1.8f, slashCol, Color.white, 8, 6.2f);
            }
        }

        private void EnsureHeroVisual(int requestedHeroIndex)
        {
            if (_squadSwitcher == null)
            {
                _squadSwitcher = FindAnyObjectByType<HeroSquadSwitcher>();
            }

            if (_heroVisual != null)
            {
                Destroy(_heroVisual);
                _heroVisual = null;
                _animator = null;
                _sockets = null;
            }

            if (_squadSwitcher == null || _squadSwitcher.roster == null || _squadSwitcher.roster.Length == 0)
            {
                _heroIndex = requestedHeroIndex;
                return;
            }

            int clamped = Mathf.Clamp(requestedHeroIndex, 0, _squadSwitcher.roster.Length - 1);
            HeroSquadSwitcher.HeroRosterEntry entry = _squadSwitcher.roster[clamped];
            _heroIndex = clamped;
            _heroHeight = entry.heightMeters > 0.5f ? entry.heightMeters : 1.82f;

            if (entry.prefab == null) return;

            _heroVisual = Instantiate(entry.prefab, transform);
            _heroVisual.name = $"Visual_{entry.displayName.Replace(" ", "")}";
            _heroVisual.transform.localPosition = Vector3.zero;
            _heroVisual.transform.localRotation = Quaternion.identity;

            // Ensure remote prefab NEVER reads local controls or fights networked positioning
            var loco = _heroVisual.GetComponent<HeroLocomotionController>();
            if (loco != null)
            {
                loco.isLocallyControlled = false;
                loco.enabled = false;
            }

            var cc = _heroVisual.GetComponent<CharacterController>();
            if (cc != null)
            {
                cc.enabled = false;
            }

            var combat = _heroVisual.GetComponent<HeroCombatAndLoadout>();
            if (combat != null)
            {
                Destroy(combat);
            }

            // Keep WeaponSocketManager & Animator active!
            _sockets = _heroVisual.GetComponent<WeaponSocketManager>();
            if (_sockets == null)
            {
                _sockets = _heroVisual.AddComponent<WeaponSocketManager>();
            }
            _sockets.AutoBindSockets();

            _animator = _heroVisual.GetComponentInChildren<Animator>();
            CacheAnimatorParameters();

            // Re-equip weapon into the newly spawned hero's right hand
            int weaponToEquip = _weaponIndex >= 0 ? _weaponIndex : entry.defaultWeaponIndex;
            _weaponIndex = -1;
            EquipRemoteWeapon(weaponToEquip);
        }

        private void EquipRemoteWeapon(int slot)
        {
            if (_sockets == null || _squadSwitcher == null)
            {
                _weaponIndex = slot;
                return;
            }

            int clampedSlot = ((slot % 5) + 5) % 5;
            GameObject prefab = clampedSlot switch
            {
                0 => _squadSwitcher.meleeWeaponPrefab,
                1 => _squadSwitcher.magicWeaponPrefab,
                2 => _squadSwitcher.giantCigaretteWeaponPrefab,
                3 => _squadSwitcher.navajillaWeaponPrefab,
                4 => _squadSwitcher.ResolveRiflePrefab(),
                _ => _squadSwitcher.meleeWeaponPrefab
            };

            if (prefab == null)
            {
                prefab = _squadSwitcher.meleeWeaponPrefab
                         ?? _squadSwitcher.magicWeaponPrefab
                         ?? _squadSwitcher.giantCigaretteWeaponPrefab
                         ?? _squadSwitcher.navajillaWeaponPrefab;
            }

            _weaponIndex = clampedSlot;
            if (prefab == null) return;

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
                var wb = instance.GetComponent<WeaponBase>();
                if (wb != null)
                {
                    wb.CaptureBasePose();
                }
            }
        }

        private void CacheAnimatorParameters()
        {
            _speedHash = Animator.StringToHash("Speed");
            _isGroundedHash = Animator.StringToHash("IsGrounded");
            _groundedHash = Animator.StringToHash("Grounded");
            _triggerAttackHash = Animator.StringToHash("TriggerAttack");
            _triggerMeleeHash = Animator.StringToHash("TriggerMelee");
            _triggerThrustHash = Animator.StringToHash("TriggerThrust");
            _triggerRangedHash = Animator.StringToHash("TriggerRanged");
            _isChannelingHash = Animator.StringToHash("IsChanneling");

            _hasSpeedParam = false;
            _hasIsGroundedParam = false;
            _hasGroundedParam = false;
            _hasTriggerAttack = false;
            _hasTriggerMelee = false;
            _hasTriggerThrust = false;
            _hasTriggerRanged = false;
            _hasIsChanneling = false;

            if (_animator == null || _animator.runtimeAnimatorController == null) return;

            AnimatorControllerParameter[] parameters = _animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                var p = parameters[i];
                if (p.nameHash == _speedHash && p.type == AnimatorControllerParameterType.Float) _hasSpeedParam = true;
                else if (p.nameHash == _isGroundedHash && p.type == AnimatorControllerParameterType.Bool) _hasIsGroundedParam = true;
                else if (p.nameHash == _groundedHash && p.type == AnimatorControllerParameterType.Bool) _hasGroundedParam = true;
                else if (p.nameHash == _triggerAttackHash && p.type == AnimatorControllerParameterType.Trigger) _hasTriggerAttack = true;
                else if (p.nameHash == _triggerMeleeHash && p.type == AnimatorControllerParameterType.Trigger) _hasTriggerMelee = true;
                else if (p.nameHash == _triggerThrustHash && p.type == AnimatorControllerParameterType.Trigger) _hasTriggerThrust = true;
                else if (p.nameHash == _triggerRangedHash && p.type == AnimatorControllerParameterType.Trigger) _hasTriggerRanged = true;
                else if (p.nameHash == _isChannelingHash && p.type == AnimatorControllerParameterType.Bool) _hasIsChanneling = true;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            float blend = Mathf.Clamp01(InterpRate * dt);
            Vector3 prevPos = transform.position;
            transform.position = Vector3.Lerp(transform.position, _targetPos, blend);

            float currentYaw = transform.eulerAngles.y;
            float nextYaw = Mathf.LerpAngle(currentYaw, _targetYaw, blend);
            transform.rotation = Quaternion.Euler(0f, nextYaw, 0f);

            // Compute visual movement speed (fallback to actual lerped velocity if network speed is 0 during interpolation)
            Vector3 frameDelta = transform.position - prevPos;
            frameDelta.y = 0f;
            float visualSpeed = Mathf.Max(_targetSpeed, frameDelta.magnitude / dt);
            float targetNormSpeed = Mathf.Clamp01(visualSpeed / MaxRunSpeedMetersPerSec);
            _smoothedAnimSpeed = Mathf.Lerp(_smoothedAnimSpeed, targetNormSpeed, Mathf.Clamp01(14f * dt));
            if (_smoothedAnimSpeed < 0.015f && targetNormSpeed < 0.01f) _smoothedAnimSpeed = 0f;

            if (_animator != null)
            {
                if (_hasSpeedParam) _animator.SetFloat(_speedHash, _smoothedAnimSpeed);
                if (_hasIsGroundedParam) _animator.SetBool(_isGroundedHash, _targetGrounded);
                if (_hasGroundedParam) _animator.SetBool(_groundedHash, _targetGrounded);
                if (_hasIsChanneling) _animator.SetBool(_isChannelingHash, _isChanneling);
            }

            // Visual flame/smoke stream when a remote teammate channels Mihail's Giant Cigarette
            if (_isChanneling)
            {
                _channelVfxTimer -= dt;
                if (_channelVfxTimer <= 0f)
                {
                    _channelVfxTimer = 0.14f;
                    Vector3 jetOrigin = transform.position + Vector3.up * (_heroHeight * 0.68f) + transform.forward * 1.55f;
                    Color ember = new Color(1.00f, 0.48f, 0.14f, 1f);
                    Color smoke = new Color(0.82f, 0.85f, 0.90f, 1f);
                    GameplayVfx.SpawnImpactBurst(jetOrigin, ember, smoke, 4, 5.2f);
                }
            }
            else
            {
                _channelVfxTimer = 0f;
            }
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            _nameStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Overflow
            };
            _nameStyle.normal.textColor = _colSunWhite;

            _hostBadgeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Overflow
            };
            _hostBadgeStyle.normal.textColor = _colHostText;
        }

        private void OnGUI()
        {
            if (_whiteTex == null) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 worldHead = transform.position + Vector3.up * (_heroHeight + 0.42f);
            float dist = Vector3.Distance(cam.transform.position, worldHead);
            if (dist > MaxNameplateDistance) return;

            Vector3 screenPos = cam.WorldToScreenPoint(worldHead);
            if (screenPos.z <= 0.2f) return;

            EnsureStyles();

            float guiX = screenPos.x;
            float guiY = Screen.height - screenPos.y;
            if (guiX < -140f || guiX > Screen.width + 140f || guiY < -40f || guiY > Screen.height + 40f) return;

            GUIContent nameContent = new GUIContent(_displayName);
            Vector2 nameSize = _nameStyle.CalcSize(nameContent);
            float badgeW = _isHost ? 48f : 0f;
            float pillW = Mathf.Max(66f, nameSize.x + 22f + badgeW);
            float pillH = 24f;
            Rect pillRect = new Rect(guiX - pillW * 0.5f, guiY - pillH * 0.5f, pillW, pillH);

            Color prevColor = GUI.color;

            // Marine-navy glass pill + gold border
            GUI.color = _colGoldBorder;
            GUI.DrawTexture(new Rect(pillRect.x - 1.5f, pillRect.y - 1.5f, pillRect.width + 3f, pillRect.height + 3f), _whiteTex);

            GUI.color = _colNavyPill;
            GUI.DrawTexture(pillRect, _whiteTex);

            // Top turquoise accent hairline
            GUI.color = _colTurquoise;
            GUI.DrawTexture(new Rect(pillRect.x, pillRect.y, pillRect.width, 2f), _whiteTex);

            GUI.color = Color.white;
            if (_isHost)
            {
                Rect textRect = new Rect(pillRect.x + 8f, pillRect.y, nameSize.x + 6f, pillRect.height);
                GUI.Label(textRect, nameContent, _nameStyle);

                Rect badgeRect = new Rect(pillRect.xMax - badgeW - 4f, pillRect.y + 4f, badgeW - 2f, pillRect.height - 8f);
                GUI.color = _colGoldBorder;
                GUI.DrawTexture(badgeRect, _whiteTex);
                GUI.color = Color.white;
                GUI.Label(badgeRect, "HOST", _hostBadgeStyle);
            }
            else
            {
                GUI.Label(pillRect, nameContent, _nameStyle);
            }

            GUI.color = prevColor;
        }
    }
}
