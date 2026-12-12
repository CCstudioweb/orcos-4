using System;
using System.Collections.Generic;
using Orcos4.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Orcos4.Multiplayer
{
    /// <summary>
    /// Orcs Must Die! 3 × Jet Ski Tours Salou marine-blue &amp; gold glass Co-Op Lobby overlay.
    /// Opens on launch (and toggles anytime with [L]), supports Create Room / Join by Code /
    /// Live Room Browser / Solo Mode, hero selection (1-5), invite link copy, and draws an
    /// unobtrusive Top-Center-Right Co-Op Pill while playing inside a room.
    /// Zero mutable static fields &amp; strictly uses UnityEngine.InputSystem.
    /// </summary>
    public class SalouCoopLobbyUI : MonoBehaviour
    {
        [Header("References (Auto-Resolved if Empty)")]
        public SalouCoopManager coopManager;
        public HeroSquadSwitcher squadSwitcher;
        public ThirdPersonOrbitCamera orbitCamera;

        [Header("Behavior")]
        public bool openLobbyOnStart = true;
        public float autoRefreshInterval = 8f;

        // Hero display names matching Orcos 4 roster indices 0..4
        private readonly string[] _heroLabels =
        {
            "Javier",
            "David",
            "Nacho",
            "Mihail",
            "Vadillo"
        };
        // Display order in Lobby Character Selector: Nacho FIRST by default!
        private readonly int[] _heroDisplayOrder = { 2, 0, 1, 3, 4 };
        private readonly AudioClip[] _heroIntroClips = new AudioClip[5];
        private AudioSource _heroIntroSource;
        private bool _heroIntrosLoaded;
        private bool _pendingInitialHeroIntro = true;

        // Marine-blue & Coastal Gold glass theme (matches PlaytestHUD)
        private readonly Color _colScrim = new Color(0.01f, 0.05f, 0.11f, 0.78f);
        private readonly Color _colCardBg = new Color(0.03f, 0.11f, 0.21f, 0.94f);
        private readonly Color _colPanelBg = new Color(0.02f, 0.08f, 0.16f, 0.90f);
        private readonly Color _colTurquoise = new Color(0.00f, 0.71f, 0.85f, 1.00f);
        private readonly Color _colGold = new Color(1.00f, 0.84f, 0.36f, 1.00f);
        private readonly Color _colCoral = new Color(0.93f, 0.29f, 0.23f, 1.00f);
        private readonly Color _colEmerald = new Color(0.20f, 0.88f, 0.50f, 1.00f);
        private readonly Color _colSunWhite = new Color(0.97f, 0.99f, 1.00f, 1.00f);
        private readonly Color _colMuted = new Color(0.70f, 0.82f, 0.92f, 1.00f);
        private readonly Color _colDarkText = new Color(0.04f, 0.09f, 0.16f, 1.00f);

        // UI state
        private string _playerNameInput = "Javier";
        private string _roomNameInput = "Port de Salou";
        private string _joinCodeInput = "";
        private int _selectedHeroIndex;
        private bool _appliedPendingInviteCode;
        private bool _wasLobbyOpenLastFrame;
        private bool _isTypingInTextField;

        private CoopRoomSummary[] _liveRooms = Array.Empty<CoopRoomSummary>();
        private bool _isLoadingRooms;
        private float _autoRefreshTimer;
        private Vector2 _roomScrollPos;
        private string _feedbackText = "";
        private Color _feedbackColor = new Color(0.00f, 0.71f, 0.85f, 1.00f);

        // Instance-owned IMGUI textures & styles
        private Texture2D _whiteTex;
        private GUIStyle _titleStyle;
        private GUIStyle _sectionHeaderStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _mutedStyle;
        private GUIStyle _statusBadgeStyle;
        private GUIStyle _giantCodeStyle;
        private GUIStyle _buttonTextStyle;
        private GUIStyle _buttonGoldTextStyle;
        private GUIStyle _inputStyle;
        private GUIStyle _pillStyle;
        private GUIStyle _footerStyle;
        private bool _stylesReady;

        private void Awake()
        {
            _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();
        }

        private void OnDestroy()
        {
            if (_whiteTex != null)
            {
                Destroy(_whiteTex);
                _whiteTex = null;
            }
        }

        private void Start()
        {
            ResolveRefs();

            if (coopManager != null)
            {
                if (!string.IsNullOrWhiteSpace(coopManager.LocalPlayerName))
                {
                    _playerNameInput = coopManager.LocalPlayerName;
                }
                coopManager.IsLobbyOpen = openLobbyOnStart;
            }

            // Default to Nacho (first in display order!) and queue his intro voice line
            _selectedHeroIndex = _heroDisplayOrder[0];
            if (squadSwitcher != null)
            {
                squadSwitcher.TrySwitchToIndex(_selectedHeroIndex);
            }
            EnsureHeroIntroAudio();
            if (coopManager != null && coopManager.IsLobbyOpen)
            {
                PlayHeroIntroVoice(_selectedHeroIndex);
            }

            SyncPendingInviteCode();

            if (coopManager != null && coopManager.IsLobbyOpen)
            {
                ApplyCursorStateForLobby(true);
                TriggerRefreshRooms();
            }

            _wasLobbyOpenLastFrame = coopManager != null && coopManager.IsLobbyOpen;
        }

        private void ResolveRefs()
        {
            if (coopManager == null) coopManager = FindAnyObjectByType<SalouCoopManager>();
            if (squadSwitcher == null) squadSwitcher = FindAnyObjectByType<HeroSquadSwitcher>();
            if (orbitCamera == null && Camera.main != null)
            {
                orbitCamera = Camera.main.GetComponent<ThirdPersonOrbitCamera>();
            }
        }

        private void SyncPendingInviteCode()
        {
            if (_appliedPendingInviteCode || coopManager == null) return;
            if (!string.IsNullOrEmpty(coopManager.PendingInviteRoomCode))
            {
                _joinCodeInput = coopManager.PendingInviteRoomCode;
                _appliedPendingInviteCode = true;
                SetFeedback($"¡Invitación recibida! Código {_joinCodeInput} listo — pulsa UNIRSE.", _colGold);
            }
        }

        private void Update()
        {
            ResolveRefs();
            if (coopManager == null) return;

            SyncPendingInviteCode();

            var kb = Keyboard.current;
            if (kb != null && kb.lKey.wasPressedThisFrame && !_isTypingInTextField)
            {
                SetLobbyOpen(!coopManager.IsLobbyOpen);
            }

            bool isOpenNow = coopManager.IsLobbyOpen;
            if (isOpenNow != _wasLobbyOpenLastFrame)
            {
                ApplyCursorStateForLobby(isOpenNow);
                if (isOpenNow)
                {
                    TriggerRefreshRooms();
                }
                _wasLobbyOpenLastFrame = isOpenNow;
            }

            // Keep cursor unlocked every frame while lobby is visible (prevents orbit camera lock fight)
            if (isOpenNow)
            {
                if (orbitCamera != null && orbitCamera.IsCursorLocked)
                {
                    orbitCamera.SetCursorLocked(false);
                }

                // WebGL autoplay unlock: if default Nacho intro was blocked on frame 0 before first user tap, play on first gesture!
                if (_pendingInitialHeroIntro && _heroIntroSource != null && !_heroIntroSource.isPlaying && DetectAnyGestureThisFrame())
                {
                    _pendingInitialHeroIntro = false;
                    PlayHeroIntroVoice(_selectedHeroIndex);
                }

                _autoRefreshTimer -= Time.unscaledDeltaTime;
                if (_autoRefreshTimer <= 0f && !_isLoadingRooms)
                {
                    TriggerRefreshRooms();
                }
            }
            else if (squadSwitcher != null && squadSwitcher.ActiveHeroIndex >= 0)
            {
                _selectedHeroIndex = Mathf.Clamp(squadSwitcher.ActiveHeroIndex, 0, _heroLabels.Length - 1);
            }
        }

        private void SetLobbyOpen(bool open)
        {
            if (coopManager == null) return;
            coopManager.IsLobbyOpen = open;
            _wasLobbyOpenLastFrame = open;
            _isTypingInTextField = false;
            ApplyCursorStateForLobby(open);
            if (open)
            {
                TriggerRefreshRooms();
            }
        }

        private void ApplyCursorStateForLobby(bool lobbyOpen)
        {
            ResolveRefs();
            if (orbitCamera != null)
            {
                orbitCamera.SetCursorLocked(!lobbyOpen);
            }
            else
            {
                Cursor.lockState = lobbyOpen ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = lobbyOpen;
            }
        }

        private void TriggerRefreshRooms()
        {
            if (coopManager == null || _isLoadingRooms) return;
            _isLoadingRooms = true;
            _autoRefreshTimer = autoRefreshInterval;

            coopManager.RequestListRooms((rooms, err) =>
            {
                _isLoadingRooms = false;
                if (!string.IsNullOrEmpty(err))
                {
                    SetFeedback(err, _colCoral);
                    return;
                }
                _liveRooms = rooms ?? Array.Empty<CoopRoomSummary>();
            });
        }

        private void SelectHero(int heroIndex, bool playIntroVoice = true)
        {
            _selectedHeroIndex = Mathf.Clamp(heroIndex, 0, _heroLabels.Length - 1);
            _pendingInitialHeroIntro = false;
            ResolveRefs();
            if (squadSwitcher != null)
            {
                squadSwitcher.TrySwitchToIndex(_selectedHeroIndex);
            }
            if (playIntroVoice)
            {
                PlayHeroIntroVoice(_selectedHeroIndex);
            }
        }

        private void EnsureHeroIntroAudio()
        {
            if (!_heroIntrosLoaded)
            {
                _heroIntrosLoaded = true;
                for (int i = 0; i < 5; i++)
                {
                    _heroIntroClips[i] = Resources.Load<AudioClip>($"Audio/SFX_HeroIntro_{i}");
                }
            }
            if (_heroIntroSource == null)
            {
                _heroIntroSource = gameObject.AddComponent<AudioSource>();
                _heroIntroSource.playOnAwake = false;
                _heroIntroSource.loop = false;
                _heroIntroSource.spatialBlend = 0f;
                _heroIntroSource.volume = 0.96f;
            }
        }

        private void PlayHeroIntroVoice(int heroIndex)
        {
            EnsureHeroIntroAudio();
            if (_heroIntroSource == null || heroIndex < 0 || heroIndex >= _heroIntroClips.Length) return;
            AudioClip clip = _heroIntroClips[heroIndex];
            if (clip == null) return;
            _heroIntroSource.Stop();
            _heroIntroSource.clip = clip;
            _heroIntroSource.Play();
            if (_heroIntroSource.isPlaying)
            {
                _pendingInitialHeroIntro = false;
            }
        }

        private static bool DetectAnyGestureThisFrame()
        {
            var m = Mouse.current;
            if (m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame)) return true;
            var t = Touchscreen.current;
            if (t != null && t.primaryTouch.press.wasPressedThisFrame) return true;
            var p = Pointer.current;
            if (p != null && p.press.wasPressedThisFrame) return true;
            var kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame) return true;
            return false;
        }

        private void SetFeedback(string message, Color color)
        {
            _feedbackText = message ?? "";
            _feedbackColor = color;
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _titleStyle.normal.textColor = _colGold;

            _sectionHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _sectionHeaderStyle.normal.textColor = _colTurquoise;

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            _labelStyle.normal.textColor = _colSunWhite;

            _mutedStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            _mutedStyle.normal.textColor = _colMuted;

            _statusBadgeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _statusBadgeStyle.normal.textColor = _colEmerald;

            _giantCodeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 36,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _giantCodeStyle.normal.textColor = _colGold;

            _buttonTextStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _buttonTextStyle.normal.textColor = _colSunWhite;

            _buttonGoldTextStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _buttonGoldTextStyle.normal.textColor = _colDarkText;

            _inputStyle = new GUIStyle(GUI.skin.textField)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(10, 10, 6, 6)
            };
            _inputStyle.normal.textColor = _colSunWhite;
            _inputStyle.focused.textColor = _colGold;

            _pillStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _pillStyle.normal.textColor = _colSunWhite;

            _footerStyle = new GUIStyle(_mutedStyle);
        }

        private void OnGUI()
        {
            if (_whiteTex == null) return;
            ResolveRefs();
            if (coopManager == null) return;

            GUI.depth = -100;
            EnsureStyles();

            if (coopManager.IsLobbyOpen)
            {
                DrawLobbyModal();

                // Track whether a TextField currently owns keyboard focus so [L] never interrupts typing
                string focused = GUI.GetNameOfFocusedControl();
                _isTypingInTextField = !string.IsNullOrEmpty(focused) &&
                                       (focused == "CoopPlayerName" || focused == "CoopRoomName" || focused == "CoopJoinCode");
            }
            else
            {
                _isTypingInTextField = false;
                if (coopManager.IsInRoom)
                {
                    DrawInGameCoopPill();
                }
            }
        }

        private void DrawInGameCoopPill()
        {
            // Positioned Top-Center-Right so it stays clear of PlaytestHUD's Top-Center Rift Orb & Top-Right Wave Counter
            float pillW = Mathf.Min(264f, Screen.width * 0.28f);
            float pillH = 30f;
            float x = Mathf.Clamp(Screen.width * 0.64f - pillW * 0.5f, Screen.width * 0.5f + 86f, Screen.width - pillW - 196f);
            if (x < Screen.width * 0.5f + 74f)
            {
                x = Screen.width * 0.5f + 74f;
            }
            Rect rect = new Rect(x, 14f, pillW, pillH);

            DrawBorderedBox(rect, _colCardBg, _colGold, 1.5f);
            DrawSolidRect(new Rect(rect.x, rect.y, rect.width, 2f), _colTurquoise);

            string roleTag = coopManager.IsHost ? " ★" : "";
            string text = $"SALA: {coopManager.RoomCode}{roleTag} · {coopManager.ConnectedPlayerCount}/4 · [L]";
            GUI.Label(rect, text, _pillStyle);
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
            {
                SetLobbyOpen(true);
            }
        }

        private void DrawLobbyModal()
        {
            // Fullscreen marine-navy translucent scrim
            DrawSolidRect(new Rect(0f, 0f, Screen.width, Screen.height), _colScrim);

            float modalW = Mathf.Min(880f, Screen.width - 36f);
            float modalH = Mathf.Min(600f, Screen.height - 36f);
            Rect modal = new Rect((Screen.width - modalW) * 0.5f, (Screen.height - modalH) * 0.5f, modalW, modalH);

            DrawBorderedBox(modal, _colCardBg, _colGold, 2f);
            DrawSolidRect(new Rect(modal.x, modal.y, modal.width, 4f), _colTurquoise);

            float pad = 18f;
            float innerW = modal.width - pad * 2f;
            float curY = modal.y + 14f;

            // Header Title + Server Status Badge (responsive so nothing ever overflows!)
            bool compact = modalW < 760f;
            float badgeW = compact ? 196f : 262f;
            Rect titleRect = new Rect(modal.x + pad, curY, Mathf.Max(160f, innerW - badgeW - 10f), 30f);
            _titleStyle.fontSize = compact ? 14 : 18;
            GUI.Label(titleRect, compact ? "ORCOS 4 · SALOU CO-OP" : "ORCS MUST DIE! IN SALOU · CO-OP (4 JUG.)", _titleStyle);

            Rect badgeRect = new Rect(modal.xMax - pad - badgeW, curY + 3f, badgeW, 24f);
            DrawBorderedBox(badgeRect, _colPanelBg, _colEmerald, 1f);
            GUI.Label(badgeRect, compact ? "● CC Studio LIVE" : "● Servidor CC Studio (ccstudioweb.es)", _statusBadgeStyle);

            curY += 38f;
            DrawSolidRect(new Rect(modal.x + pad, curY, innerW, 1f), new Color(0f, 0.71f, 0.85f, 0.35f));
            curY += 12f;

            // Identity & Hero Selector Strip
            Rect identityBox = new Rect(modal.x + pad, curY, innerW, 74f);
            DrawBorderedBox(identityBox, _colPanelBg, new Color(0f, 0.71f, 0.85f, 0.45f), 1f);

            float nameFieldW = compact ? Mathf.Clamp(innerW * 0.25f, 120f, 180f) : 206f;
            GUI.Label(new Rect(identityBox.x + 12f, identityBox.y + 6f, nameFieldW, 20f), "TU NOMBRE", _sectionHeaderStyle);
            GUI.SetNextControlName("CoopPlayerName");
            _playerNameInput = GUI.TextField(new Rect(identityBox.x + 12f, identityBox.y + 28f, nameFieldW, 34f), _playerNameInput, 18, _inputStyle);
            if (coopManager != null)
            {
                coopManager.LocalPlayerName = _playerNameInput;
            }

            float heroAreaX = identityBox.x + 24f + nameFieldW;
            float heroAreaW = Mathf.Max(180f, identityBox.width - (heroAreaX - identityBox.x) - 12f);
            GUI.Label(new Rect(heroAreaX, identityBox.y + 6f, heroAreaW, 20f), "ELIGE TU HÉROE", _sectionHeaderStyle);

            float btnGap = compact ? 4f : 6f;
            float heroBtnW = (heroAreaW - btnGap * (_heroDisplayOrder.Length - 1)) / _heroDisplayOrder.Length;
            _buttonTextStyle.fontSize = compact ? 11 : 13;
            _buttonGoldTextStyle.fontSize = compact ? 11 : 13;
            for (int slot = 0; slot < _heroDisplayOrder.Length; slot++)
            {
                int heroIdx = _heroDisplayOrder[slot];
                Rect hRect = new Rect(heroAreaX + slot * (heroBtnW + btnGap), identityBox.y + 28f, heroBtnW, 34f);
                bool selected = heroIdx == _selectedHeroIndex;
                Color bg = selected ? _colGold : new Color(0.06f, 0.18f, 0.30f, 0.95f);
                Color border = selected ? _colSunWhite : _colTurquoise;
                if (DrawActionButton(hRect, _heroLabels[heroIdx], bg, border, selected))
                {
                    SelectHero(heroIdx, true);
                }
            }

            curY += 86f;

            // Main Two-Column Body
            float footerH = 34f;
            float bodyH = modal.yMax - curY - footerH - 12f;
            float colGap = 16f;
            float leftW = innerW * 0.46f;
            float rightW = innerW - leftW - colGap;

            Rect leftCol = new Rect(modal.x + pad, curY, leftW, bodyH);
            Rect rightCol = new Rect(leftCol.xMax + colGap, curY, rightW, bodyH);

            DrawLeftColumn(leftCol);
            DrawRightColumn(rightCol);

            // Footer Status Strip
            Rect footerRect = new Rect(modal.x + pad, modal.yMax - footerH - 4f, innerW, 26f);
            DrawSolidRect(footerRect, new Color(0.01f, 0.06f, 0.12f, 0.85f));
            string statusLine = !string.IsNullOrEmpty(_feedbackText) ? _feedbackText : coopManager.LastStatusMessage;
            _footerStyle.normal.textColor = !string.IsNullOrEmpty(_feedbackText) ? _feedbackColor : _colMuted;
            GUI.Label(new Rect(footerRect.x + 10f, footerRect.y, footerRect.width - 150f, footerRect.height), statusLine, _footerStyle);
            GUI.Label(new Rect(footerRect.xMax - 140f, footerRect.y, 132f, footerRect.height), "[L] Mostrar/Ocultar", _mutedStyle);
        }

        private void DrawLeftColumn(Rect area)
        {
            DrawBorderedBox(area, _colPanelBg, new Color(1.00f, 0.84f, 0.36f, 0.45f), 1f);
            float pad = 14f;
            float w = area.width - pad * 2f;
            float y = area.y + 12f;

            if (!coopManager.IsInRoom)
            {
                GUI.Label(new Rect(area.x + pad, y, w, 22f), "CREAR NUEVA SALA CO-OP", _sectionHeaderStyle);
                y += 28f;

                GUI.Label(new Rect(area.x + pad, y, w, 18f), "Nombre de la sala:", _mutedStyle);
                y += 22f;

                GUI.SetNextControlName("CoopRoomName");
                _roomNameInput = GUI.TextField(new Rect(area.x + pad, y, w, 34f), _roomNameInput, 26, _inputStyle);
                y += 46f;

                string createLabel = coopManager.IsBusy ? "CONECTANDO..." : "CREAR SALA (HOST)";
                if (DrawActionButton(new Rect(area.x + pad, y, w, 46f), createLabel, _colGold, _colSunWhite, true))
                {
                    if (!coopManager.IsBusy)
                    {
                        SetFeedback("Creando sala en CC Studio...", _colTurquoise);
                        coopManager.CreateRoom(_playerNameInput, _selectedHeroIndex, _roomNameInput, (ok, msg) =>
                        {
                            if (ok)
                            {
                                SetFeedback($"¡Sala {msg} creada! Comparte el código o enlace.", _colEmerald);
                                TriggerRefreshRooms();
                            }
                            else
                            {
                                SetFeedback(msg, _colCoral);
                            }
                        });
                    }
                }
                y += 58f;

                if (DrawActionButton(new Rect(area.x + pad, y, w, 40f), "JUGAR SOLO", new Color(0.08f, 0.24f, 0.38f, 0.95f), _colTurquoise, false))
                {
                    SetLobbyOpen(false);
                }
                y += 54f;

                GUI.Label(
                    new Rect(area.x + pad, y, w, 86f),
                    "• Defiende el Port Esportiu de Salou con hasta 4 amigos.\n" +
                    "• El Host sincroniza oleadas, orcos y trampas en tiempo real.\n" +
                    "• Pulsa [L] en cualquier momento para invitar o cambiar de sala.",
                    _mutedStyle);
            }
            else
            {
                GUI.Label(new Rect(area.x + pad, y, w, 20f), "CÓDIGO DE SALA ACTIVA", _sectionHeaderStyle);
                y += 22f;

                // Giant Coastal Gold Room Code Banner
                Rect codeBox = new Rect(area.x + pad, y, w, 58f);
                DrawBorderedBox(codeBox, new Color(0.05f, 0.16f, 0.28f, 0.95f), _colGold, 2f);
                GUI.Label(codeBox, coopManager.RoomCode, _giantCodeStyle);
                y += 66f;

                // Connected players list (1/4 .. 4/4)
                GUI.Label(
                    new Rect(area.x + pad, y, w, 20f),
                    $"JUGADORES CONECTADOS ({coopManager.ConnectedPlayerCount}/4)",
                    _sectionHeaderStyle);
                y += 22f;

                IReadOnlyList<CoopPlayerState> players = coopManager.RoomPlayers;
                float listH = Mathf.Max(82f, area.yMax - y - 142f);
                Rect listBox = new Rect(area.x + pad, y, w, listH);
                DrawSolidRect(listBox, new Color(0.01f, 0.05f, 0.11f, 0.72f));

                float rowY = listBox.y + 6f;
                for (int i = 0; i < players.Count && i < 4; i++)
                {
                    CoopPlayerState p = players[i];
                    if (p == null) continue;
                    string heroShort = (p.heroIndex >= 0 && p.heroIndex < _heroLabels.Length)
                        ? _heroLabels[p.heroIndex]
                        : $"Héroe {p.heroIndex + 1}";
                    string tags = "";
                    if (p.playerId == coopManager.HostId) tags += " [HOST]";
                    if (p.playerId == coopManager.PlayerId) tags += " [TÚ]";

                    GUI.Label(new Rect(listBox.x + 10f, rowY, listBox.width - 20f, 22f), $"{i + 1}. {p.name} — {heroShort}{tags}", _labelStyle);
                    rowY += 22f;
                }

                // Action buttons anchored neatly at bottom of left column
                float btnY = area.yMax - 134f;
                if (DrawActionButton(new Rect(area.x + pad, btnY, w, 38f), "COPIAR ENLACE DE INVITACIÓN", _colTurquoise, _colSunWhite, true))
                {
                    coopManager.CopyInviteLink();
                    SetFeedback($"Enlace copiado: ?room={coopManager.RoomCode}", _colGold);
                }

                btnY += 44f;
                if (DrawActionButton(new Rect(area.x + pad, btnY, w, 40f), "VOLVER AL JUEGO [L]", _colGold, _colSunWhite, true))
                {
                    SetLobbyOpen(false);
                }

                btnY += 46f;
                if (DrawActionButton(new Rect(area.x + pad, btnY, w, 34f), "SALIR DE SALA", new Color(0.45f, 0.12f, 0.14f, 0.95f), _colCoral, false))
                {
                    coopManager.LeaveRoom();
                    SetFeedback("Saliste de la sala.", _colMuted);
                    TriggerRefreshRooms();
                }
            }
        }

        private void DrawRightColumn(Rect area)
        {
            DrawBorderedBox(area, _colPanelBg, new Color(0.00f, 0.71f, 0.85f, 0.45f), 1f);
            float pad = 14f;
            float w = area.width - pad * 2f;
            float y = area.y + 12f;

            // Join by Code Row
            GUI.Label(new Rect(area.x + pad, y, w, 20f), "UNIRSE POR CÓDIGO", _sectionHeaderStyle);
            y += 24f;

            float joinBtnW = 114f;
            GUI.SetNextControlName("CoopJoinCode");
            _joinCodeInput = GUI.TextField(new Rect(area.x + pad, y, w - joinBtnW - 8f, 36f), _joinCodeInput, 8, _inputStyle).ToUpperInvariant();

            if (DrawActionButton(new Rect(area.x + pad + w - joinBtnW, y, joinBtnW, 36f), "UNIRSE", _colTurquoise, _colSunWhite, true))
            {
                TryJoinCode(_joinCodeInput);
            }

            y += 48f;
            DrawSolidRect(new Rect(area.x + pad, y, w, 1f), new Color(0f, 0.71f, 0.85f, 0.30f));
            y += 10f;

            // Live Open Rooms Header + Refresh button
            GUI.Label(new Rect(area.x + pad, y + 3f, w - 122f, 22f), "SALAS ABIERTAS EN VIVO", _sectionHeaderStyle);
            string refreshLabel = _isLoadingRooms ? "..." : "ACTUALIZAR";
            if (DrawActionButton(new Rect(area.x + pad + w - 114f, y, 114f, 28f), refreshLabel, new Color(0.07f, 0.22f, 0.35f, 0.95f), _colTurquoise, false))
            {
                TriggerRefreshRooms();
            }

            y += 36f;

            Rect scrollViewRect = new Rect(area.x + pad, y, w, area.yMax - y - 12f);
            DrawSolidRect(scrollViewRect, new Color(0.01f, 0.05f, 0.11f, 0.72f));

            if (_liveRooms == null || _liveRooms.Length == 0)
            {
                string emptyMsg = _isLoadingRooms
                    ? "Buscando salas en www.ccstudioweb.es..."
                    : "No hay salas abiertas ahora mismo.\n¡Crea una sala a la izquierda e invita a tus amigos!";
                GUI.Label(new Rect(scrollViewRect.x + 14f, scrollViewRect.y + 18f, scrollViewRect.width - 28f, 60f), emptyMsg, _mutedStyle);
                return;
            }

            float rowH = 54f;
            float contentH = Mathf.Max(scrollViewRect.height - 4f, _liveRooms.Length * (rowH + 6f) + 8f);
            Rect viewContent = new Rect(0f, 0f, scrollViewRect.width - 18f, contentH);

            _roomScrollPos = GUI.BeginScrollView(scrollViewRect, _roomScrollPos, viewContent);
            for (int i = 0; i < _liveRooms.Length; i++)
            {
                CoopRoomSummary room = _liveRooms[i];
                if (room == null) continue;

                Rect row = new Rect(6f, 6f + i * (rowH + 6f), viewContent.width - 12f, rowH);
                bool isCurrentRoom = coopManager.IsInRoom && string.Equals(coopManager.RoomCode, room.code, StringComparison.OrdinalIgnoreCase);
                Color rowBorder = isCurrentRoom ? _colGold : new Color(0f, 0.71f, 0.85f, 0.38f);
                DrawBorderedBox(row, new Color(0.04f, 0.14f, 0.24f, 0.92f), rowBorder, 1f);

                string roomTitle = string.IsNullOrWhiteSpace(room.roomName) ? $"Sala {room.code}" : room.roomName;
                GUI.Label(new Rect(row.x + 10f, row.y + 5f, row.width - 108f, 22f), $"[{room.code}]  {roomTitle}", _labelStyle);

                int maxP = room.maxPlayers > 0 ? room.maxPlayers : 4;
                string subLine = $"Host: {room.hostName}  ·  {room.playerCount}/{maxP} jug.  ·  Oleada {Mathf.Max(1, room.wave)} ({room.matchState})";
                GUI.Label(new Rect(row.x + 10f, row.y + 27f, row.width - 108f, 20f), subLine, _mutedStyle);

                Rect joinBtn = new Rect(row.xMax - 92f, row.y + 10f, 82f, 34f);
                bool full = room.playerCount >= maxP;
                if (isCurrentRoom)
                {
                    DrawActionButton(joinBtn, "ACTIVA", new Color(0.12f, 0.36f, 0.22f, 0.95f), _colEmerald, false);
                }
                else if (full)
                {
                    DrawActionButton(joinBtn, "LLENA", new Color(0.24f, 0.16f, 0.18f, 0.95f), _colCoral, false);
                }
                else if (DrawActionButton(joinBtn, "UNIRSE", _colGold, _colSunWhite, true))
                {
                    TryJoinCode(room.code);
                }
            }
            GUI.EndScrollView();
        }

        private void TryJoinCode(string code)
        {
            if (coopManager == null || coopManager.IsBusy) return;
            if (string.IsNullOrWhiteSpace(code))
            {
                SetFeedback("Escribe un código de sala (ej. ABCD).", _colCoral);
                return;
            }

            SetFeedback($"Uniéndose a sala {code.Trim().ToUpperInvariant()}...", _colTurquoise);
            coopManager.JoinRoom(code, _playerNameInput, _selectedHeroIndex, (ok, msg) =>
            {
                if (ok)
                {
                    _joinCodeInput = msg;
                    SetFeedback($"¡Conectado a sala {msg}! Pulsa VOLVER AL JUEGO [L].", _colEmerald);
                    TriggerRefreshRooms();
                }
                else
                {
                    SetFeedback(msg, _colCoral);
                }
            });
        }

        private void DrawSolidRect(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _whiteTex);
            GUI.color = prev;
        }

        private void DrawBorderedBox(Rect rect, Color fill, Color border, float thickness)
        {
            DrawSolidRect(new Rect(rect.x - thickness, rect.y - thickness, rect.width + thickness * 2f, rect.height + thickness * 2f), border);
            DrawSolidRect(rect, fill);
        }

        private bool DrawActionButton(Rect rect, string label, Color bgColor, Color borderColor, bool darkText)
        {
            bool hover = rect.Contains(Event.current.mousePosition);
            Color fill = hover ? Color.Lerp(bgColor, Color.white, 0.14f) : bgColor;
            DrawBorderedBox(rect, fill, borderColor, 1.5f);
            GUI.Label(rect, label, darkText ? _buttonGoldTextStyle : _buttonTextStyle);
            return GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }
    }
}
