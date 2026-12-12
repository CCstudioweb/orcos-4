using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Orcos4.Characters;
using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Unified Mobile Touch Controls bridge for Orcs Must Die! in Salou:
    /// - On WebGL mobile browsers, receives true multi-touch input directly from the native HTML/CSS
    ///   overlay (Joystick + Camera Look Drag + ATACAR / SALTAR / FUEGO / DASH / ARMA / TRAMPA / OLEADA / SALA)
    ///   with zero DPR scaling bugs and notifies the HTML overlay whenever the Co-Op Lobby opens/closes.
    /// - In Unity Editor / native builds, also supports InputSystem Touchscreen or toggling with [M].
    /// Strictly uses UnityEngine.InputSystem with zero mutable static fields.
    /// </summary>
    public class MobileTouchControls : MonoBehaviour
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void Orcos4_SetLobbyVisible(int isOpen);
#endif

        [Header("References (Auto-Resolved)")]
        public HeroSquadSwitcher squadSwitcher;
        public ThirdPersonOrbitCamera orbitCamera;
        public SalouWaveManager waveManager;
        public TrapPlacerController trapPlacer;
        public SalouCoopManager coopManager;

        [Header("Visibility")]
        public bool forceShowOnDesktop = false;

        // Web HTML overlay state (driven by SendMessage from index.html)
        private bool _webOverlayActive;
        private Vector2 _webMoveValue;
        private bool _webAttackHeld;
        private bool _webSpecialHeld;
        private bool _webSpecialJustPressed;
        private bool _webJumpHeld;
        private bool _webJumpJustPressed;
        private bool _webDashJustPressed;
        private bool _lastNotifiedLobbyOpen = true;
        private bool _hasNotifiedLobbyState;

        // Native InputSystem touchscreen fallback state (Editor / non-WebGL)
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

        public bool IsTouchModeActive => _webOverlayActive || _touchModeActive || forceShowOnDesktop;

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

        private SalouCoopLobbyUI _lobby;
        private bool Captured => (coopManager && coopManager.GameplayInputBlocked) || (waveManager && waveManager.MatchOver);
        private bool Building => trapPlacer && trapPlacer.IsInPlacementMode;

        private void ResolveRefs()
        {
            if (squadSwitcher == null) squadSwitcher = FindAnyObjectByType<HeroSquadSwitcher>();
            if (orbitCamera == null && Camera.main != null) orbitCamera = Camera.main.GetComponent<ThirdPersonOrbitCamera>();
            if (waveManager == null) waveManager = FindAnyObjectByType<SalouWaveManager>();
            if (trapPlacer == null) trapPlacer = FindAnyObjectByType<TrapPlacerController>();
            if (coopManager == null) coopManager = FindAnyObjectByType<SalouCoopManager>();
            if (!_lobby) _lobby = FindAnyObjectByType<SalouCoopLobbyUI>();
        }

        // =====================================================================
        //  WEBGL HTML MULTI-TOUCH OVERLAY CALLBACKS (SendMessage from index.html)
        // =====================================================================

        public void OnWebTouchEnabled(string state)
        {
            _webOverlayActive = state == "1" || string.Equals(state, "true", StringComparison.OrdinalIgnoreCase);
            if (!_webOverlayActive)
            {
                ResetWebInputs();
            }
        }

        public void OnWebTouchMove(string csv)
        {
            _webOverlayActive = true;
            if (string.IsNullOrEmpty(csv))
            {
                _webMoveValue = Vector2.zero;
                return;
            }
            string[] parts = csv.Split(',');
            if (parts.Length >= 2 &&
                float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
            {
                _webMoveValue = Vector2.ClampMagnitude(new Vector2(x, y), 1f);
            }
        }

        public void OnWebTouchLook(string csv)
        {
            _webOverlayActive = true;
            ResolveRefs();
            if (orbitCamera == null || string.IsNullOrEmpty(csv)) return;
            if (Captured) return;

            string[] parts = csv.Split(',');
            if (parts.Length >= 2 &&
                float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float dx) &&
                float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float dy))
            {
                orbitCamera.AddTouchLookDelta(new Vector2(dx, dy));
            }
        }

        public void OnWebTouchAttack(string state)
        {
            _webOverlayActive = true;
            bool down = state == "1";
            if (Captured) { _webAttackHeld = false; return; }
            if (down && !_webAttackHeld)
            {
                ResolveRefs();
                if (trapPlacer != null && trapPlacer.IsInPlacementMode)
                {
                    trapPlacer.TryPlaceFromExternalInput();
                    return;
                }
            }
            _webAttackHeld = down;
        }

        public void OnWebTouchSpecial(string state)
        {
            _webOverlayActive = true;
            bool down = state == "1";
            if (Captured) { _webSpecialHeld = false; return; }
            if (Building)
            {
                if (down && !_webSpecialHeld) trapPlacer.RotateFromExternalInput();
                _webSpecialHeld=down;
                return;
            }
            if (down && !_webSpecialHeld)
            {
                _webSpecialJustPressed = true;
            }
            _webSpecialHeld = down;
        }

        public void OnWebTouchJump(string state)
        {
            _webOverlayActive = true;
            bool down = state == "1";
            if (down && !_webJumpHeld)
            {
                _webJumpJustPressed = true;
            }
            _webJumpHeld = down;
        }

        public void OnWebTouchDash(string unused)
        {
            _webOverlayActive = true;
            _webDashJustPressed = true;
        }

        public void OnWebTouchAction(string cmd)
        {
            _webOverlayActive = true;
            HandleTouchAction(cmd);
        }

        // Native buttons must not opt into the HTML overlay and hide themselves.
        private void HandleTouchAction(string cmd)
        {
            ResolveRefs();
            if (string.IsNullOrEmpty(cmd) || Captured) return;

            switch (cmd)
            {
                case "sell":
                    if (trapPlacer && trapPlacer.AimedSellTrap) trapPlacer.SellAimedTrap();
                    break;
                case "weapon":
                    if (Building) { trapPlacer.ExitPlacementMode(); break; }
                    var combat = squadSwitcher != null ? squadSwitcher.ActiveCombat : null;
                    if (combat != null) combat.SwapWeapon(1);
                    break;
                case "trap":
                    if (trapPlacer != null)
                    {
                        if (!trapPlacer.IsInPlacementMode) trapPlacer.SelectTrapSlot(0);
                        else
                        {
                            int next = trapPlacer.SelectedSlot + 1;
                            if (next >= 4) trapPlacer.ExitPlacementMode();
                            else trapPlacer.SelectTrapSlot(next);
                        }
                    }
                    break;
                case "rotate":
                    if (trapPlacer != null && trapPlacer.IsInPlacementMode)
                    {
                        trapPlacer.RotateFromExternalInput();
                    }
                    break;
                case "wave":
                    if (waveManager != null && waveManager.State == MatchState.Prep)
                    {
                        waveManager.LaunchNextWaveNow();
                    }
                    break;
                case "lobby":
                    if (_lobby) _lobby.SetLobbyOpen(true);
                    break;
            }
        }

        private void ResetWebInputs()
        {
            _webMoveValue = Vector2.zero;
            _webAttackHeld = false;
            _webSpecialHeld = false;
            _webSpecialJustPressed = false;
            _webJumpHeld = false;
            _webJumpJustPressed = false;
            _webDashJustPressed = false;
        }

        private void Update()
        {
            ResolveRefs();

            bool lobbyOpen = Captured;
            if (!_hasNotifiedLobbyState || lobbyOpen != _lastNotifiedLobbyOpen)
            {
                _hasNotifiedLobbyState = true;
                _lastNotifiedLobbyOpen = lobbyOpen;
#if UNITY_WEBGL && !UNITY_EDITOR
                try { Orcos4_SetLobbyVisible(lobbyOpen ? 1 : 0); } catch (Exception) {}
#endif
            }

            var kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame && !lobbyOpen)
            {
                forceShowOnDesktop = !forceShowOnDesktop;
            }

            var ts = Touchscreen.current;
            if (!_webOverlayActive && ts != null)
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

            if (lobbyOpen)
            {
                _joyTouchId = -1;
                _lookTouchId = -1;
                _joyValue = Vector2.zero;
                ResetWebInputs();
                ClearVirtualOutputs();
                return;
            }

            if (_webOverlayActive)
            {
                PushCombinedInputsToHero(
                    _webMoveValue,
                    _webAttackHeld,
                    _webSpecialHeld,
                    _webSpecialJustPressed,
                    _webJumpHeld,
                    _webJumpJustPressed,
                    _webDashJustPressed);
                _webSpecialJustPressed = false;
                _webJumpJustPressed = false;
                _webDashJustPressed = false;
                return;
            }

            if (!IsTouchModeActive)
            {
                ClearVirtualOutputs();
                return;
            }

            ProcessNativeTouches(ts);
            PushCombinedInputsToHero(
                _joyValue,
                _btnAttackHeld,
                _btnSpecialHeld,
                _btnSpecialJustPressed,
                _btnJumpHeld,
                _btnJumpJustPressed,
                _btnDashJustPressed);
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

        private void PushCombinedInputsToHero(
            Vector2 move,
            bool attackHeld,
            bool specialHeld,
            bool specialJustPressed,
            bool jumpHeld,
            bool jumpJustPressed,
            bool dashJustPressed)
        {
            if (squadSwitcher == null) return;
            var loco = squadSwitcher.ActiveLocomotion;
            if (loco != null)
            {
                bool autoSprint = move.magnitude > 0.78f;
                loco.SetVirtualMoveInput(move, autoSprint);
                if (jumpJustPressed) loco.QueueVirtualJump(jumpHeld);
                else loco.SetVirtualJumpHeld(jumpHeld);
                if (dashJustPressed) loco.QueueVirtualDash();
            }

            var combat = squadSwitcher.ActiveCombat;
            if (combat != null)
            {
                combat.SetVirtualCombatInput(attackHeld && !Building, specialHeld && !Building, specialJustPressed && !Building);
            }
        }

        private Rect GetJoyCenterRect(out Vector2 center, out float radius)
        {
            float scale = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) / 720f, 0.75f, 1.25f);
            radius = 70f * scale;
            var safe=Screen.safeArea;
            center = new Vector2(safe.xMin+24f*scale+radius, Screen.height-safe.yMin-44f*scale-radius);
            return new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f);
        }

        private void GetActionButtonRects(out Rect attackR, out Rect specialR, out Rect jumpR, out Rect dashR,
                                          out Rect swapR, out Rect trapR, out Rect waveR, out Rect lobbyR)
        {
            float s = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) / 720f, 0.72f, 1.25f);
            float rBig = 82f * s;
            float rMed = 64f * s;
            float pad = 18f * s;
            float rightX = Screen.safeArea.xMax - pad;
            float botY = Screen.height - Screen.safeArea.yMin - pad - 12f;

            attackR = new Rect(rightX - rBig, botY - rBig, rBig, rBig);
            specialR = new Rect(attackR.x - rMed - 12f * s, botY - rMed - 6f * s, rMed, rMed);
            jumpR = new Rect(rightX - rMed - 6f * s, attackR.y - rMed - 14f * s, rMed, rMed);
            dashR = new Rect(specialR.x - rMed * 0.15f, jumpR.y + 8f * s, rMed * 0.88f, rMed * 0.88f);

            float pillW = 72f * s;
            float pillH = 32f * s;
            float topY = jumpR.y - pillH - 12f * s;
            swapR = new Rect(rightX - pillW, topY, pillW, pillH);
            trapR = new Rect(swapR.x - pillW - 6f, topY, pillW, pillH);
            waveR = new Rect(rightX - pillW, topY - pillH - 6f, pillW, pillH);
            lobbyR = new Rect(waveR.x - pillW - 6f, topY - pillH - 6f, pillW, pillH);
        }

        private void ProcessNativeTouches(Touchscreen ts)
        {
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
                Vector2 guiPos = new Vector2(rawPos.x, Screen.height - rawPos.y);
                bool justPressed = tc.press.wasPressedThisFrame;

                if (attackR.Contains(guiPos))
                {
                    if (Building) { if (justPressed) trapPlacer.TryPlaceFromExternalInput(); }
                    else _btnAttackHeld=true;
                    continue;
                }
                if (specialR.Contains(guiPos))
                {
                    if (Building) { if (justPressed) trapPlacer.RotateFromExternalInput(); continue; }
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
                if (swapR.Contains(guiPos))
                {
                    if (justPressed) HandleTouchAction(Building && trapPlacer.AimedSellTrap ? "sell" : "weapon");
                    continue;
                }
                if (trapR.Contains(guiPos)) { if (justPressed) HandleTouchAction("trap"); continue; }
                if (waveR.Contains(guiPos)) { if (justPressed) HandleTouchAction("wave"); continue; }
                if (lobbyR.Contains(guiPos)) { if (justPressed) HandleTouchAction("lobby"); continue; }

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
                    _joyValue = new Vector2(clamped.x, -clamped.y);
                    continue;
                }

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

            if (!joyStillDown) { _joyTouchId = -1; _joyValue = Vector2.zero; }
            if (!lookStillDown) { _lookTouchId = -1; }
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            var font=Resources.Load<Font>("Type/BarlowCondensed-Bold");
            _btnLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                font=font, fontStyle=FontStyle.Normal, padding=new RectOffset(),
                alignment = TextAnchor.MiddleCenter
            };
            _btnLabelStyle.normal.textColor = _colWhite;

            _miniLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                font=font, fontStyle=FontStyle.Normal, padding=new RectOffset(),
                alignment = TextAnchor.MiddleCenter
            };
            _miniLabelStyle.normal.textColor = _colWhite;
        }

        private void OnGUI()
        {
            // When HTML WebGL multi-touch overlay is driving mobile controls, don't duplicate IMGUI buttons!
            if (_webOverlayActive) return;
            if (!IsTouchModeActive || _circleTex == null) return;
            if (Captured) return;

            GUI.depth = -20;
            EnsureStyles();

            GetJoyCenterRect(out Vector2 defaultCenter, out float radius);
            Vector2 center = _joyTouchId != -1 ? _joyOriginScreen : defaultCenter;
            Rect baseRect = new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f);
            DrawCircle(baseRect, _colNavy);
            DrawRing(baseRect, _colTurquoise);

            float knobR = radius * 0.40f;
            Vector2 knobCenter = center + new Vector2(_joyValue.x, -_joyValue.y) * (radius * 0.62f);
            Rect knobRect = new Rect(knobCenter.x - knobR, knobCenter.y - knobR, knobR * 2f, knobR * 2f);
            DrawCircle(knobRect, _joyValue.magnitude > 0.78f ? _colGold : _colTurquoise);

            GetActionButtonRects(out Rect attackR, out Rect specialR, out Rect jumpR, out Rect dashR,
                                 out Rect swapR, out Rect trapR, out Rect waveR, out Rect lobbyR);

            _btnLabelStyle.fontSize=Mathf.Clamp(Mathf.RoundToInt(specialR.width*.24f),10,18);
            _miniLabelStyle.fontSize=Mathf.Clamp(Mathf.RoundToInt(swapR.height*.46f),10,18);
            DrawRoundButton(attackR, Building ? "PONER" : "ATACAR", _btnAttackHeld ? _colGold : _colCoral, _colWhite);
            DrawRoundButton(specialR, Building ? "GIRAR" : "ESPECIAL", _btnSpecialHeld ? _colGold : _colTurquoise, _colWhite);
            DrawRoundButton(jumpR, "SALTAR", _btnJumpHeld ? _colWhite : _colGold, _colWhite);
            DrawRoundButton(dashR, "ESQUIVA", _colEmerald, _colWhite);

            DrawMiniPill(swapR, Building ? (trapPlacer.AimedSellTrap ? "VENDER" : "SALIR") : "ARMA", _colTurquoise);
            DrawMiniPill(trapR, Building ? (trapPlacer.SelectedSlot==3 ? "SALIR" : "OTRA") : "TRAMPAS", _colGold);
            if (waveManager && waveManager.State==MatchState.Prep) DrawMiniPill(waveR, waveManager.HasLocalVotedReady ? "LISTO" : "EMPEZAR", _colEmerald);
            DrawMiniPill(lobbyR, "MENÚ", _colCoral);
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
