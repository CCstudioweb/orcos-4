using Orcos4.Characters;
using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Responsive touch controls overlay for mobile browsers / tablets in Orcs Must Die! in Salou.
    /// Automatically activates when touch input is detected (or on mobile platforms, or toggled with [M]).
    /// Provides left-thumb virtual joystick (auto-sprint at >78% push), right-half drag camera look,
    /// and crisp Mediterranean-glass action buttons (Attack, Fire/Special, Jump, Dash, Weapon, Traps, Wave, Lobby).
    /// Strictly uses UnityEngine.InputSystem with zero mutable static fields.
    /// </summary>
    public class MobileTouchControls : MonoBehaviour
    {
        [Header("References (Auto-Resolved)")]
        public HeroSquadSwitcher squadSwitcher;
        public ThirdPersonOrbitCamera orbitCamera;
        public SalouWaveManager waveManager;
        public TrapPlacerController trapPlacer;
        public SalouCoopManager coopManager;

        [Header("Visibility")]
        public bool forceShowOnDesktop = false;

        private bool _touchModeActive;
        private int _joyTouchId = -1;
        private Vector2 _joyOriginScreen;
        private Vector2 _joyValue;
        private int _lookTouchId = -1;
        private Vector2 _lastLookPos;

        private bool _btnAttackHeld;
        private bool _btnSpecialHeld;
        private bool _btnSpecialJustPressed;
        private bool _btnJumpHeld;
        private bool _btnJumpJustPressed;
        private bool _btnDashJustPressed;

        private Texture2D _circleTex;
        private Texture2D _ringTex;
        private GUIStyle _btnLabelStyle;
        private GUIStyle _miniLabelStyle;
        private bool _stylesReady;

        private readonly Color _colNavy = new Color(0.03f, 0.11f, 0.21f, 0.72f);
        private readonly Color _colTurquoise = new Color(0.00f, 0.71f, 0.85f, 0.92f);
        private readonly Color _colGold = new Color(1.00f, 0.84f, 0.36f, 0.95f);
        private readonly Color _colCoral = new Color(0.93f, 0.29f, 0.23f, 0.92f);
        private readonly Color _colEmerald = new Color(0.20f, 0.88f, 0.50f, 0.92f);
        private readonly Color _colWhite = new Color(0.97f, 0.99f, 1.00f, 1.00f);

        public bool IsTouchModeActive => _touchModeActive || forceShowOnDesktop;

        private void Awake()
        {
            _circleTex = CreateCircle(64, false);
            _ringTex = CreateCircle(64, true);
            _touchModeActive = Application.isMobilePlatform;
        }

        private void OnDestroy()
        {
            if (_circleTex != null) Destroy(_circleTex);
            if (_ringTex != null) Destroy(_ringTex);
        }

        private void ResolveRefs()
        {
            if (squadSwitcher == null) squadSwitcher = FindAnyObjectByType<HeroSquadSwitcher>();
            if (orbitCamera == null && Camera.main != null) orbitCamera = Camera.main.GetComponent<ThirdPersonOrbitCamera>();
            if (waveManager == null) waveManager = FindAnyObjectByType<SalouWaveManager>();
            if (trapPlacer == null) trapPlacer = FindAnyObjectByType<TrapPlacerController>();
            if (coopManager == null) coopManager = FindAnyObjectByType<SalouCoopManager>();
        }

        private void Update()
        {
            ResolveRefs();

            var kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame)
            {
                forceShowOnDesktop = !forceShowOnDesktop;
            }

            var ts = Touchscreen.current;
            if (ts != null)
            {
                var touches = ts.touches;
                for (int i = 0; i < touches.Count; i++)
                {
                    if (touches[i].press.isPressed)
                    {
                        _touchModeActive = true;
                        break;
                    }
                }
            }

            if (!IsTouchModeActive)
            {
                ClearVirtualOutputs();
                return;
            }

            bool lobbyOpen = coopManager != null && coopManager.IsLobbyOpen;
            if (lobbyOpen)
            {
                _joyTouchId = -1;
                _lookTouchId = -1;
                _joyValue = Vector2.zero;
                ClearVirtualOutputs();
                return;
            }

            ProcessTouches(ts);
            PushInputsToHero();
        }

        private void ClearVirtualOutputs()
        {
            if (squadSwitcher == null) return;
            var loco = squadSwitcher.ActiveLocomotion;
            if (loco != null)
            {
                loco.SetVirtualMoveInput(Vector2.zero, false);
                loco.SetVirtualJumpHeld(false);
            }
            var combat = squadSwitcher.ActiveCombat;
            if (combat != null)
            {
                combat.SetVirtualCombatInput(false, false, false);
            }
        }

        private Rect GetJoyCenterRect(out Vector2 center, out float radius)
        {
            float scale = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) / 720f, 0.72f, 1.15f);
            radius = 66f * scale;
            center = new Vector2(28f + radius, Screen.height - 118f - radius * 0.45f);
            return new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f);
        }

        private void GetActionButtonRects(out Rect attackR, out Rect specialR, out Rect jumpR, out Rect dashR,
                                          out Rect swapR, out Rect trapR, out Rect waveR, out Rect lobbyR)
        {
            float s = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) / 720f, 0.70f, 1.12f);
            float rBig = 74f * s;
            float rMed = 58f * s;
            float pad = 18f * s;
            float rightX = Screen.width - pad;
            float botY = Screen.height - pad - 20f;

            attackR = new Rect(rightX - rBig, botY - rBig, rBig, rBig);
            specialR = new Rect(attackR.x - rMed - 12f * s, botY - rMed - 6f * s, rMed, rMed);
            jumpR = new Rect(rightX - rMed - 6f * s, attackR.y - rMed - 14f * s, rMed, rMed);
            dashR = new Rect(specialR.x - rMed * 0.15f, jumpR.y + 8f * s, rMed * 0.88f, rMed * 0.88f);

            float pillW = 68f * s;
            float pillH = 30f * s;
            float topY = jumpR.y - pillH - 12f * s;
            swapR = new Rect(rightX - pillW, topY, pillW, pillH);
            trapR = new Rect(swapR.x - pillW - 6f, topY, pillW, pillH);
            waveR = new Rect(rightX - pillW, topY - pillH - 6f, pillW, pillH);
            lobbyR = new Rect(waveR.x - pillW - 6f, topY - pillH - 6f, pillW, pillH);
        }

        private void ProcessTouches(Touchscreen ts)
        {
            bool prevAttack = _btnAttackHeld;
            bool prevSpecial = _btnSpecialHeld;
            bool prevJump = _btnJumpHeld;

            _btnAttackHeld = false;
            _btnSpecialHeld = false;
            _btnSpecialJustPressed = false;
            _btnJumpHeld = false;
            _btnJumpJustPressed = false;
            _btnDashJustPressed = false;

            if (ts == null)
            {
                _joyValue = Vector2.zero;
                return;
            }

            GetJoyCenterRect(out Vector2 defaultJoyCenter, out float joyRadius);
            GetActionButtonRects(out Rect attackR, out Rect specialR, out Rect jumpR, out Rect dashR,
                                 out Rect swapR, out Rect trapR, out Rect waveR, out Rect lobbyR);

            bool joyStillDown = false;
            bool lookStillDown = false;

            var touches = ts.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                TouchControl tc = touches[i];
                if (!tc.press.isPressed) continue;

                int tid = tc.touchId.ReadValue();
                Vector2 rawPos = tc.position.ReadValue();
                // Convert InputSystem bottom-left screen coords to IMGUI top-left coords
                Vector2 guiPos = new Vector2(rawPos.x, Screen.height - rawPos.y);
                bool justPressed = tc.press.wasPressedThisFrame;

                // 1. Check action buttons first
                if (attackR.Contains(guiPos))
                {
                    _btnAttackHeld = true;
                    continue;
                }
                if (specialR.Contains(guiPos))
                {
                    _btnSpecialHeld = true;
                    if (!prevSpecial || justPressed) _btnSpecialJustPressed = true;
                    continue;
                }
                if (jumpR.Contains(guiPos))
                {
                    _btnJumpHeld = true;
                    if (!prevJump || justPressed) _btnJumpJustPressed = true;
                    continue;
                }
                if (dashR.Contains(guiPos))
                {
                    if (justPressed) _btnDashJustPressed = true;
                    continue;
                }
                if (justPressed && swapR.Contains(guiPos))
                {
                    var combat = squadSwitcher != null ? squadSwitcher.ActiveCombat : null;
                    if (combat != null) combat.SwapWeapon(1);
                    continue;
                }
                if (justPressed && trapR.Contains(guiPos))
                {
                    if (trapPlacer != null)
                    {
                        if (trapPlacer.IsInPlacementMode) trapPlacer.ExitPlacementMode();
                        else trapPlacer.SelectTrapSlot(0);
                    }
                    continue;
                }
                if (justPressed && waveR.Contains(guiPos))
                {
                    if (waveManager != null && waveManager.State == MatchState.Prep)
                    {
                        if (coopManager != null && coopManager.IsRemoteClient)
                            coopManager.QueueStartWaveEvent();
                        else
                            waveManager.LaunchNextWaveNow();
                    }
                    continue;
                }
                if (justPressed && lobbyR.Contains(guiPos))
                {
                    if (coopManager != null) coopManager.IsLobbyOpen = true;
                    continue;
                }

                // 2. Left half -> Virtual Joystick
                if (tid == _joyTouchId || (_joyTouchId == -1 && guiPos.x < Screen.width * 0.45f && guiPos.y > Screen.height * 0.30f))
                {
                    if (_joyTouchId == -1)
                    {
                        _joyTouchId = tid;
                        _joyOriginScreen = Vector2.Distance(guiPos, defaultJoyCenter) < joyRadius * 1.4f ? defaultJoyCenter : guiPos;
                    }
                    joyStillDown = true;
                    Vector2 deltaGui = guiPos - _joyOriginScreen;
                    Vector2 clamped = Vector2.ClampMagnitude(deltaGui / Mathf.Max(1f, joyRadius), 1f);
                    // Convert GUI +Y down -> move +Y forward
                    _joyValue = new Vector2(clamped.x, -clamped.y);
                    continue;
                }

                // 3. Right half open area -> Camera Look drag
                if (tid == _lookTouchId || (_lookTouchId == -1 && guiPos.x >= Screen.width * 0.42f))
                {
                    if (_lookTouchId == -1)
                    {
                        _lookTouchId = tid;
                        _lastLookPos = rawPos;
                    }
                    lookStillDown = true;
                    Vector2 delta = rawPos - _lastLookPos;
                    _lastLookPos = rawPos;
                    if (orbitCamera != null && delta.sqrMagnitude > 0.01f)
                    {
                        orbitCamera.AddTouchLookDelta(delta);
                    }
                }
            }

            if (!joyStillDown)
            {
                _joyTouchId = -1;
                _joyValue = Vector2.zero;
            }
            if (!lookStillDown)
            {
                _lookTouchId = -1;
            }
            // Suppress unused warning on prevAttack
            if (prevAttack && !_btnAttackHeld) { }
        }

        private void PushInputsToHero()
        {
            if (squadSwitcher == null) return;
            var loco = squadSwitcher.ActiveLocomotion;
            if (loco != null)
            {
                bool autoSprint = _joyValue.magnitude > 0.78f;
                loco.SetVirtualMoveInput(_joyValue, autoSprint);
                if (_btnJumpJustPressed) loco.QueueVirtualJump(_btnJumpHeld);
                else loco.SetVirtualJumpHeld(_btnJumpHeld);
                if (_btnDashJustPressed) loco.QueueVirtualDash();
            }

            var combat = squadSwitcher.ActiveCombat;
            if (combat != null)
            {
                combat.SetVirtualCombatInput(_btnAttackHeld, _btnSpecialHeld, _btnSpecialJustPressed);
            }
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            _btnLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _btnLabelStyle.normal.textColor = _colWhite;

            _miniLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _miniLabelStyle.normal.textColor = _colWhite;
        }

        private void OnGUI()
        {
            if (!IsTouchModeActive || _circleTex == null) return;
            if (coopManager != null && coopManager.IsLobbyOpen) return;

            GUI.depth = -20;
            EnsureStyles();

            // Draw Virtual Joystick
            GetJoyCenterRect(out Vector2 defaultCenter, out float radius);
            Vector2 center = _joyTouchId != -1 ? _joyOriginScreen : defaultCenter;
            Rect baseRect = new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f);
            DrawCircle(baseRect, _colNavy);
            DrawRing(baseRect, _colTurquoise);

            float knobR = radius * 0.40f;
            Vector2 knobCenter = center + new Vector2(_joyValue.x, -_joyValue.y) * (radius * 0.62f);
            Rect knobRect = new Rect(knobCenter.x - knobR, knobCenter.y - knobR, knobR * 2f, knobR * 2f);
            DrawCircle(knobRect, _joyValue.magnitude > 0.78f ? _colGold : _colTurquoise);

            // Draw Action Buttons
            GetActionButtonRects(out Rect attackR, out Rect specialR, out Rect jumpR, out Rect dashR,
                                 out Rect swapR, out Rect trapR, out Rect waveR, out Rect lobbyR);

            DrawRoundButton(attackR, "ATACAR", _btnAttackHeld ? _colGold : _colCoral, _colWhite);
            DrawRoundButton(specialR, "FUEGO", _btnSpecialHeld ? _colGold : _colTurquoise, _colWhite);
            DrawRoundButton(jumpR, "SALTO", _btnJumpHeld ? _colWhite : _colGold, _colWhite);
            DrawRoundButton(dashR, "DASH", _colEmerald, _colWhite);

            DrawMiniPill(swapR, "ARMA", _colTurquoise);
            DrawMiniPill(trapR, trapPlacer != null && trapPlacer.IsInPlacementMode ? "COMB." : "TRAMP.", _colGold);
            DrawMiniPill(waveR, "OLEADA", _colEmerald);
            DrawMiniPill(lobbyR, "SALA", _colCoral);
        }

        private void DrawRoundButton(Rect r, string label, Color bg, Color border)
        {
            DrawCircle(r, new Color(bg.r, bg.g, bg.b, 0.76f));
            DrawRing(r, border);
            GUI.Label(r, label, _btnLabelStyle);
        }

        private void DrawMiniPill(Rect r, string label, Color border)
        {
            Color prev = GUI.color;
            GUI.color = _colNavy;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = border;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 2f), Texture2D.whiteTexture);
            GUI.color = prev;
            GUI.Label(r, label, _miniLabelStyle);
        }

        private void DrawCircle(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _circleTex);
            GUI.color = prev;
        }

        private void DrawRing(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _ringTex);
            GUI.color = prev;
        }

        private static Texture2D CreateCircle(int size, bool ringOnly)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            float rad = half - 1.5f;
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) - rad;
                    float a = ringOnly
                        ? Mathf.Clamp01(Mathf.Clamp01(0.5f - d) - Mathf.Clamp01(0.5f - (d + 3f)))
                        : Mathf.Clamp01(0.5f - d);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }
    }
}
