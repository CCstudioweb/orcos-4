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
        public SalouWaveManager waveManager;
        public SalouAudioSettings audioSettings;

        [Header("Behavior")]
        public bool openLobbyOnStart = true;
        public float autoRefreshInterval = 8f;

        // Hero display names & arcade role tags matching Orcos 4 roster indices 0..4
        private readonly string[] _heroLabels =
        {
            "Javier",
            "David",
            "Nacho",
            "Mihail",
            "Vadillo"
        };
        private readonly string[] _heroRoles =
        {
            "Capitán",
            "Guardián",
            "Las 3 N",
            "Piti Fuego",
            "Arcano"
        };
        private readonly string[] _heroPassives =
        {
            "Capitán del Puerto (+15% oro por bajas)",
            "Muralla del Nàutic (+Empuje Espada y daño a Brutos)",
            "Combo de las 3 N (+Velocidad y ritmo de combate)",
            "Calada Winston (-Maná Llamarada y +Quemadura)",
            "Maestro de la Grieta (+Maná máx. y regeneración)"
        };
        // Display order in Lobby Character Selector: Nacho FIRST by default!
        private readonly int[] _heroDisplayOrder = { 2, 0, 1, 3, 4 };
        private readonly Texture2D[] _heroPortraits = new Texture2D[5];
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
        private Texture2D _circleRingTex;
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
        private GUIStyle _heroRoleStyle;
        private GUIStyle _passiveStyle;
        private GUIStyle _summaryStyle;
        private bool _stylesReady;

        private void Awake()
        {
            _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();
            _circleRingTex = CreateCircleRingTex(64);
        }

        private void OnDestroy()
        {
            if (_whiteTex != null)
            {
                Destroy(_whiteTex);
                _whiteTex = null;
            }
            if (_circleRingTex != null)
            {
                Destroy(_circleRingTex);
                _circleRingTex = null;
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
            for (int i = 0; i < 5; i++)
            {
                _heroPortraits[i] = Resources.Load<Texture2D>($"Portraits/Portrait_{i}_Open");
            }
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
            if (waveManager == null) waveManager = FindAnyObjectByType<SalouWaveManager>();
            if (audioSettings == null) audioSettings = FindAnyObjectByType<SalouAudioSettings>();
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
                // Don't accidentally close the pre-match waiting lobby via keyboard before picking a hero/clicking start
                bool canClose = waveManager == null || waveManager.MatchStarted;
                if (!coopManager.IsLobbyOpen || canClose)
                {
                    SetLobbyOpen(!coopManager.IsLobbyOpen);
                }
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

        public void SetLobbyOpen(bool open)
        {
            if (coopManager == null) return;
            coopManager.IsLobbyOpen = open;
            _wasLobbyOpenLastFrame = open;
            _isTypingInTextField = false;
            ApplyCursorStateForLobby(open);
            if (!open)
            {
                if (_heroIntroSource != null && _heroIntroSource.isPlaying)
                {
                    _heroIntroSource.Stop();
                }
                if (waveManager != null && !waveManager.MatchStarted)
                {
                    waveManager.BeginMatchFromLobby();
                }
            }
            else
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
            _heroIntroSource.volume = audioSettings != null ? audioSettings.EffectiveSfxVolume : 0.96f;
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

            _heroRoleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };
            _heroRoleStyle.normal.textColor = _colMuted;

            _passiveStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip
            };
            _passiveStyle.normal.textColor = _colGold;

            _summaryStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Clip
            };
            _summaryStyle.normal.textColor = _colSunWhite;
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
                // In-game SALA & Audio quick pills are rendered by PlaytestHUD (Propuesta 1: Costa Dorada Arcade).
            }
        }

        private void DrawLobbyModal()
        {
            // Fullscreen marine-navy translucent scrim
            DrawSolidRect(new Rect(0f, 0f, Screen.width, Screen.height), _colScrim);

            float modalW = Mathf.Min(900f, Screen.width - 32f);
            float modalH = Mathf.Min(656f, Screen.height - 28f);
            Rect modal = new Rect((Screen.width - modalW) * 0.5f, (Screen.height - modalH) * 0.5f, modalW, modalH);

            DrawBorderedBox(modal, _colCardBg, _colGold, 2f);
            DrawSolidRect(new Rect(modal.x, modal.y, modal.width * 0.38f, 4f), _colCoral);
            DrawSolidRect(new Rect(modal.x + modal.width * 0.38f, modal.y, modal.width * 0.62f, 4f), _colTurquoise);

            bool compact = modalW < 760f;
            bool compactH = modalH < 580f;
            float pad = compact ? 12f : 16f;
            float innerW = modal.width - pad * 2f;
            float curY = modal.y + (compactH ? 8f : 10f);

            // Header Title + Server Status Badge (Costa Dorada Arcade Main Menu!)
            float badgeW = compact ? 186f : 254f;
            Rect titleRect = new Rect(modal.x + pad, curY, Mathf.Max(160f, innerW - badgeW - 10f), compactH ? 22f : 25f);
            _titleStyle.fontSize = compact || compactH ? 15 : 20;
            GUI.Label(titleRect, compact ? "ORCOS 4 · PORT DE SALOU" : "ORCS MUST DIE! IN SALOU", _titleStyle);
            GUI.Label(new Rect(modal.x + pad, curY + (compactH ? 20f : 23f), titleRect.width, 16f), "Defiende La Terrassa del Nàutic · Solo o Co-Op hasta 4 jugadores", _mutedStyle);

            Rect badgeRect = new Rect(modal.xMax - pad - badgeW, curY + 5f, badgeW, compactH ? 24f : 26f);
            DrawBorderedBox(badgeRect, _colPanelBg, _colEmerald, 1f);
            GUI.Label(badgeRect, compact ? "● CC Studio LIVE" : "● Servidor CC Studio (LIVE)", _statusBadgeStyle);

            curY += compactH ? 39f : 43f;
            DrawSolidRect(new Rect(modal.x + pad, curY, innerW, 1f), new Color(0f, 0.71f, 0.85f, 0.35f));
            curY += compactH ? 6f : 8f;

            // Identity & 3D Portrait Hero Selector Strip + Selected Hero Passive Banner
            float passiveStripH = 19f;
            float identityH = (compact || compactH) ? 104f : 122f;
            Rect identityBox = new Rect(modal.x + pad, curY, innerW, identityH);
            DrawBorderedBox(identityBox, _colPanelBg, new Color(0f, 0.71f, 0.85f, 0.45f), 1f);

            float nameFieldW = compact ? Mathf.Clamp(innerW * 0.22f, 112f, 166f) : 186f;
            GUI.Label(new Rect(identityBox.x + 12f, identityBox.y + 5f, nameFieldW, 16f), "TU NOMBRE", _sectionHeaderStyle);
            GUI.SetNextControlName("CoopPlayerName");
            float inputH = (compact || compactH) ? 28f : 32f;
            _playerNameInput = GUI.TextField(new Rect(identityBox.x + 12f, identityBox.y + 23f, nameFieldW, inputH), _playerNameInput, 18, _inputStyle);
            GUI.Label(new Rect(identityBox.x + 12f, identityBox.y + 25f + inputH, nameFieldW, 24f), "Pulsa un héroe para oír su intro", _mutedStyle);
            if (coopManager != null)
            {
                coopManager.LocalPlayerName = _playerNameInput;
            }

            float heroAreaX = identityBox.x + 22f + nameFieldW;
            float heroAreaW = Mathf.Max(200f, identityBox.width - (heroAreaX - identityBox.x) - 12f);
            GUI.Label(new Rect(heroAreaX, identityBox.y + 5f, heroAreaW, 16f), "ELIGE TU HÉROE", _sectionHeaderStyle);

            float btnGap = compact ? 5f : 8f;
            float heroCardW = (heroAreaW - btnGap * (_heroDisplayOrder.Length - 1)) / _heroDisplayOrder.Length;
            float heroCardTop = identityBox.y + 23f;
            float heroCardH = identityH - 23f - passiveStripH - 7f;
            _buttonTextStyle.fontSize = compact ? 11 : 12;
            _buttonGoldTextStyle.fontSize = compact ? 11 : 12;
            for (int slot = 0; slot < _heroDisplayOrder.Length; slot++)
            {
                int heroIdx = _heroDisplayOrder[slot];
                Rect hRect = new Rect(heroAreaX + slot * (heroCardW + btnGap), heroCardTop, heroCardW, heroCardH);
                if (DrawHeroPortraitCard(hRect, heroIdx, heroIdx == _selectedHeroIndex, compact || compactH))
                {
                    SelectHero(heroIdx, true);
                }
            }

            // Selected Hero Unique Passive Strip cleanly tucked at the bottom of the Hero card panel
            int safeHeroIdx = Mathf.Clamp(_selectedHeroIndex, 0, _heroPassives.Length - 1);
            Rect passiveRect = new Rect(identityBox.x + 10f, identityBox.yMax - passiveStripH - 4f, identityBox.width - 20f, passiveStripH);
            DrawSolidRect(passiveRect, new Color(0.01f, 0.06f, 0.13f, 0.88f));
            DrawSolidRect(new Rect(passiveRect.x, passiveRect.y, 3f, passiveRect.height), _colGold);
            _passiveStyle.fontSize = compact ? 10 : 11;
            GUI.Label(
                new Rect(passiveRect.x + 8f, passiveRect.y, passiveRect.width - 12f, passiveRect.height),
                $"PASIVA · {_heroLabels[safeHeroIdx].ToUpperInvariant()}: {_heroPassives[safeHeroIdx]}",
                _passiveStyle);

            curY += identityH + (compactH ? 6f : 8f);

            // Sleek Compact DIFICULTAD 3-Button Selector Bar
            float diffBarH = compactH ? 32f : 36f;
            Rect diffRect = new Rect(modal.x + pad, curY, innerW, diffBarH);
            DrawDifficultySelectorBar(diffRect, compact, compactH);
            curY += diffBarH + (compactH ? 6f : 8f);

            // Main Two-Column Body + Compact Audio Options Bar
            float audioBarH = compactH ? 32f : 36f;
            float footerH = compactH ? 22f : 24f;
            float bottomChrome = audioBarH + footerH + (compactH ? 14f : 18f);
            float bodyH = Mathf.Max(140f, modal.yMax - curY - bottomChrome);
            float colGap = compact ? 10f : 14f;
            float leftW = innerW * 0.46f;
            float rightW = innerW - leftW - colGap;

            Rect leftCol = new Rect(modal.x + pad, curY, leftW, bodyH);
            Rect rightCol = new Rect(leftCol.xMax + colGap, curY, rightW, bodyH);

            DrawLeftColumn(leftCol, compactH);
            DrawRightColumn(rightCol, compactH);

            // Audio Options Strip (Live Music Volume + Voices/SFX Volume + Mute)
            Rect audioRect = new Rect(modal.x + pad, leftCol.yMax + (compactH ? 5f : 7f), innerW, audioBarH);
            DrawAudioOptionsBar(audioRect, compact);

            // Footer Status Strip
            Rect footerRect = new Rect(modal.x + pad, modal.yMax - footerH - 4f, innerW, footerH);
            DrawSolidRect(footerRect, new Color(0.01f, 0.06f, 0.12f, 0.85f));
            string statusLine = !string.IsNullOrEmpty(_feedbackText) ? _feedbackText : coopManager.LastStatusMessage;
            _footerStyle.normal.textColor = !string.IsNullOrEmpty(_feedbackText) ? _feedbackColor : _colMuted;
            GUI.Label(new Rect(footerRect.x + 10f, footerRect.y, footerRect.width - 216f, footerRect.height), statusLine, _footerStyle);
            GUI.Label(new Rect(footerRect.xMax - 204f, footerRect.y, 198f, footerRect.height), "[L] Sala Co-Op · [O] Audio", _mutedStyle);
        }

        private void DrawDifficultySelectorBar(Rect area, bool compact, bool compactH)
        {
            DrawBorderedBox(area, _colPanelBg, new Color(1.00f, 0.84f, 0.36f, 0.42f), 1f);

            SalouDifficulty activeDiff = waveManager != null
                ? waveManager.CurrentDifficulty
                : SalouDifficulty.TemporadaAlta;
            bool matchStarted = waveManager != null && waveManager.MatchStarted;
            bool isRemoteClient = coopManager != null && coopManager.IsRemoteClient;
            bool canChange = waveManager != null && !matchStarted && !isRemoteClient;

            float pad = compact ? 8f : 10f;
            float labelW = compact ? 80f : 96f;
            float summaryW = compact ? 168f : 210f;
            float gap = compact ? 5f : 7f;

            GUI.Label(new Rect(area.x + pad, area.y, labelW, area.height), "DIFICULTAD", _sectionHeaderStyle);

            float btnStartX = area.x + pad + labelW + gap;
            float btnsTotalW = Mathf.Max(180f, area.width - pad * 2f - labelW - summaryW - gap * 2f);
            float btnW = (btnsTotalW - gap * 2f) / 3f;
            float btnH = area.height - (compactH ? 6f : 8f);
            float btnY = area.y + (area.height - btnH) * 0.5f;

            SalouDifficulty hoveredOrActive = activeDiff;
            int prevBtnFont = _buttonTextStyle.fontSize;
            int prevGoldFont = _buttonGoldTextStyle.fontSize;
            _buttonTextStyle.fontSize = compact || compactH ? 10 : 11;
            _buttonGoldTextStyle.fontSize = compact || compactH ? 10 : 11;

            for (int i = 0; i < 3; i++)
            {
                SalouDifficulty tier = (SalouDifficulty)i;
                SalouDifficultyProfile prof = SalouDifficultyRules.GetProfile(tier);
                Rect bRect = new Rect(btnStartX + i * (btnW + gap), btnY, btnW, btnH);
                bool isSelected = tier == activeDiff;
                bool isHover = bRect.Contains(Event.current.mousePosition);
                if (isHover)
                {
                    hoveredOrActive = tier;
                }

                Color accent = GetDifficultyAccentColor(tier);
                Color bg;
                Color border;
                bool darkText = false;

                if (isSelected)
                {
                    if (tier == SalouDifficulty.TemporadaAlta)
                    {
                        bg = canChange ? _colGold : new Color(0.70f, 0.58f, 0.25f, 0.92f);
                        border = _colSunWhite;
                        darkText = true;
                    }
                    else
                    {
                        bg = canChange
                            ? Color.Lerp(new Color(0.05f, 0.14f, 0.22f, 0.96f), accent, 0.42f)
                            : Color.Lerp(new Color(0.05f, 0.10f, 0.16f, 0.90f), accent, 0.26f);
                        border = accent;
                    }
                }
                else
                {
                    bg = canChange
                        ? new Color(0.03f, 0.11f, 0.20f, 0.92f)
                        : new Color(0.02f, 0.07f, 0.13f, 0.72f);
                    border = canChange
                        ? new Color(accent.r, accent.g, accent.b, 0.48f)
                        : new Color(0.35f, 0.45f, 0.55f, 0.35f);
                }

                string btnText = compact && tier == SalouDifficulty.AgostoSalou ? "AGOSTO SALOU" : prof.DisplayName;
                if (DrawActionButton(bRect, btnText, bg, border, darkText))
                {
                    if (canChange)
                    {
                        waveManager.SetDifficulty(tier);
                        SetFeedback($"Dificultad: {prof.DisplayName} ({prof.ShortSummary})", accent);
                    }
                    else if (matchStarted)
                    {
                        SetFeedback("Dificultad bloqueada en partida (reinicia con [R] para cambiar).", _colMuted);
                    }
                    else if (isRemoteClient)
                    {
                        SetFeedback("Solo el Host puede cambiar la dificultad de la sala.", _colMuted);
                    }
                }
            }

            _buttonTextStyle.fontSize = prevBtnFont;
            _buttonGoldTextStyle.fontSize = prevGoldFont;

            // Live Summary Tooltip Pill (updates live when hovering any difficulty tier!)
            SalouDifficultyProfile shownProf = SalouDifficultyRules.GetProfile(hoveredOrActive);
            Color shownAccent = GetDifficultyAccentColor(hoveredOrActive);
            Rect sumRect = new Rect(area.xMax - pad - summaryW, btnY, summaryW, btnH);
            DrawBorderedBox(sumRect, new Color(0.01f, 0.06f, 0.12f, 0.90f), new Color(shownAccent.r, shownAccent.g, shownAccent.b, 0.65f), 1f);
            _summaryStyle.fontSize = compact || compactH ? 10 : 11;
            _summaryStyle.normal.textColor = shownAccent;
            GUI.Label(sumRect, shownProf.ShortSummary, _summaryStyle);
        }

        private Color GetDifficultyAccentColor(SalouDifficulty diff)
        {
            switch (diff)
            {
                case SalouDifficulty.Turista:
                    return _colEmerald;
                case SalouDifficulty.AgostoSalou:
                    return _colCoral;
                case SalouDifficulty.TemporadaAlta:
                default:
                    return _colGold;
            }
        }

        private void DrawAudioOptionsBar(Rect area, bool compact)
        {
            DrawBorderedBox(area, _colPanelBg, new Color(0.00f, 0.71f, 0.85f, 0.42f), 1f);
            if (audioSettings == null) audioSettings = FindAnyObjectByType<SalouAudioSettings>();
            if (audioSettings == null) return;

            float pad = 10f;
            float muteW = compact ? 86f : 112f;
            float usableW = area.width - pad * 3f - muteW;
            float halfW = (usableW - 14f) * 0.5f;
            float labelW = compact ? 74f : 96f;
            float pctW = 36f;

            // Left: Music Volume Slider
            float x1 = area.x + pad;
            float y = area.y + (area.height - 20f) * 0.5f;
            GUI.Label(new Rect(x1, y, labelW, 20f), compact ? "MÚSICA" : "VOL. MÚSICA", _sectionHeaderStyle);
            float slider1W = Mathf.Max(48f, halfW - labelW - pctW - 8f);
            float newMusic = GUI.HorizontalSlider(new Rect(x1 + labelW, y + 4f, slider1W, 16f), audioSettings.musicVolume, 0f, 1f);
            if (!Mathf.Approximately(newMusic, audioSettings.musicVolume))
            {
                audioSettings.SetMusicVolume(newMusic);
            }
            GUI.Label(new Rect(x1 + labelW + slider1W + 4f, y, pctW, 20f), $"{Mathf.RoundToInt(audioSettings.musicVolume * 100f)}%", _mutedStyle);

            // Middle: Voices & SFX Volume Slider
            float x2 = x1 + halfW + 14f;
            GUI.Label(new Rect(x2, y, labelW, 20f), compact ? "VOCES" : "VOCES / SFX", _sectionHeaderStyle);
            float slider2W = Mathf.Max(48f, halfW - labelW - pctW - 8f);
            float newSfx = GUI.HorizontalSlider(new Rect(x2 + labelW, y + 4f, slider2W, 16f), audioSettings.sfxVolume, 0f, 1f);
            if (!Mathf.Approximately(newSfx, audioSettings.sfxVolume))
            {
                audioSettings.SetSfxVolume(newSfx);
            }
            GUI.Label(new Rect(x2 + labelW + slider2W + 4f, y, pctW, 20f), $"{Mathf.RoundToInt(audioSettings.sfxVolume * 100f)}%", _mutedStyle);

            // Right: Mute All toggle button
            Rect muteBtn = new Rect(area.xMax - pad - muteW, area.y + 4f, muteW, area.height - 8f);
            bool muted = audioSettings.allMuted;
            string muteTxt = muted ? "AUDIO: OFF" : "AUDIO: ON";
            Color mBg = muted ? new Color(0.50f, 0.12f, 0.14f, 0.95f) : new Color(0.08f, 0.30f, 0.22f, 0.95f);
            Color mBdr = muted ? _colCoral : _colEmerald;
            if (DrawActionButton(muteBtn, muteTxt, mBg, mBdr, false))
            {
                audioSettings.SetAllMuted(!muted);
            }
        }

        private void DrawLeftColumn(Rect area, bool compactH)
        {
            DrawBorderedBox(area, _colPanelBg, new Color(1.00f, 0.84f, 0.36f, 0.45f), 1f);
            float pad = compactH ? 10f : 14f;
            float w = area.width - pad * 2f;
            float y = area.y + (compactH ? 8f : 10f);

            if (!coopManager.IsInRoom)
            {
                GUI.Label(new Rect(area.x + pad, y, w, 18f), "CREAR NUEVA SALA CO-OP", _sectionHeaderStyle);
                y += 20f;

                GUI.Label(new Rect(area.x + pad, y, w, 16f), "Nombre de la sala:", _mutedStyle);
                y += 17f;

                float fieldH = compactH ? 28f : 32f;
                GUI.SetNextControlName("CoopRoomName");
                _roomNameInput = GUI.TextField(new Rect(area.x + pad, y, w, fieldH), _roomNameInput, 26, _inputStyle);
                y += fieldH + (compactH ? 7f : 9f);

                float createH = compactH ? 34f : 38f;
                string createLabel = coopManager.IsBusy ? "CONECTANDO..." : "CREAR SALA (HOST)";
                if (DrawActionButton(new Rect(area.x + pad, y, w, createH), createLabel, _colGold, _colSunWhite, true))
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
                y += createH + (compactH ? 7f : 9f);

                float soloH = compactH ? 32f : 36f;
                string soloLabel = (waveManager != null && waveManager.MatchStarted)
                    ? "VOLVER A LA PARTIDA [L]"
                    : $"EMPEZAR SOLO ({_heroLabels[_selectedHeroIndex].ToUpperInvariant()})";
                if (DrawActionButton(new Rect(area.x + pad, y, w, soloH), soloLabel, new Color(0.08f, 0.24f, 0.38f, 0.95f), _colTurquoise, false))
                {
                    SetLobbyOpen(false);
                }
                y += soloH + (compactH ? 6f : 8f);

                float remH = area.yMax - y - 6f;
                if (remH >= 28f)
                {
                    GUI.Label(
                        new Rect(area.x + pad, y, w, remH),
                        "• La partida no empieza hasta elegir héroe, dificultad y pulsar Empezar.\n" +
                        "• En Co-Op los enemigos escalan cantidad y vida de forma equilibrada (1–4 jug.).",
                        _mutedStyle);
                }
            }
            else
            {
                bool tight = area.height < 305f;
                GUI.Label(new Rect(area.x + pad, y, w, 18f), "CÓDIGO DE SALA ACTIVA", _sectionHeaderStyle);
                y += 20f;

                // Giant Coastal Gold Room Code Banner
                float codeH = tight ? 40f : 50f;
                _giantCodeStyle.fontSize = tight ? 26 : 32;
                Rect codeBox = new Rect(area.x + pad, y, w, codeH);
                DrawBorderedBox(codeBox, new Color(0.05f, 0.16f, 0.28f, 0.95f), _colGold, 2f);
                GUI.Label(codeBox, coopManager.RoomCode, _giantCodeStyle);
                y += codeH + (tight ? 5f : 8f);

                // Connected players list (1/4 .. 4/4)
                GUI.Label(
                    new Rect(area.x + pad, y, w, 18f),
                    $"JUGADORES CONECTADOS ({coopManager.ConnectedPlayerCount}/4)",
                    _sectionHeaderStyle);
                y += 19f;

                float btnH1 = tight ? 28f : 34f;
                float btnH2 = tight ? 30f : 36f;
                float btnH3 = tight ? 26f : 30f;
                float btnGapY = tight ? 4f : 6f;
                float buttonsBlockH = btnH1 + btnH2 + btnH3 + btnGapY * 2f + 8f;
                float btnY = area.yMax - buttonsBlockH;

                IReadOnlyList<CoopPlayerState> players = coopManager.RoomPlayers;
                float listH = Mathf.Max(46f, btnY - y - 6f);
                Rect listBox = new Rect(area.x + pad, y, w, listH);
                DrawSolidRect(listBox, new Color(0.01f, 0.05f, 0.11f, 0.72f));

                float rowStep = Mathf.Clamp((listH - 8f) / 4f, 15f, 21f);
                float rowY = listBox.y + 4f;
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

                    GUI.Label(new Rect(listBox.x + 10f, rowY, listBox.width - 20f, rowStep), $"{i + 1}. {p.name} — {heroShort}{tags}", _labelStyle);
                    rowY += rowStep;
                }

                // Action buttons anchored neatly at bottom of left column
                if (DrawActionButton(new Rect(area.x + pad, btnY, w, btnH1), "COPIAR ENLACE DE INVITACIÓN", _colTurquoise, _colSunWhite, true))
                {
                    coopManager.CopyInviteLink();
                    SetFeedback($"Enlace copiado: ?room={coopManager.RoomCode}", _colGold);
                }

                btnY += btnH1 + btnGapY;
                string roomStartLabel = (waveManager != null && waveManager.MatchStarted)
                    ? "VOLVER AL JUEGO [L]"
                    : "¡EMPEZAR PARTIDA!";
                if (DrawActionButton(new Rect(area.x + pad, btnY, w, btnH2), roomStartLabel, _colGold, _colSunWhite, true))
                {
                    SetLobbyOpen(false);
                }

                btnY += btnH2 + btnGapY;
                if (DrawActionButton(new Rect(area.x + pad, btnY, w, btnH3), "SALIR DE SALA", new Color(0.45f, 0.12f, 0.14f, 0.95f), _colCoral, false))
                {
                    coopManager.LeaveRoom();
                    SetFeedback("Saliste de la sala.", _colMuted);
                    TriggerRefreshRooms();
                }
            }
        }

        private void DrawRightColumn(Rect area, bool compactH)
        {
            DrawBorderedBox(area, _colPanelBg, new Color(0.00f, 0.71f, 0.85f, 0.45f), 1f);
            float pad = compactH ? 10f : 14f;
            float w = area.width - pad * 2f;
            float y = area.y + (compactH ? 8f : 10f);

            // Join by Code Row
            GUI.Label(new Rect(area.x + pad, y, w, 18f), "UNIRSE POR CÓDIGO", _sectionHeaderStyle);
            y += 20f;

            float joinBtnW = 110f;
            float joinH = compactH ? 30f : 34f;
            GUI.SetNextControlName("CoopJoinCode");
            _joinCodeInput = GUI.TextField(new Rect(area.x + pad, y, w - joinBtnW - 8f, joinH), _joinCodeInput, 8, _inputStyle).ToUpperInvariant();

            if (DrawActionButton(new Rect(area.x + pad + w - joinBtnW, y, joinBtnW, joinH), "UNIRSE", _colTurquoise, _colSunWhite, true))
            {
                TryJoinCode(_joinCodeInput);
            }

            y += joinH + (compactH ? 8f : 10f);
            DrawSolidRect(new Rect(area.x + pad, y, w, 1f), new Color(0f, 0.71f, 0.85f, 0.30f));
            y += compactH ? 6f : 8f;

            // Live Open Rooms Header + Refresh button
            GUI.Label(new Rect(area.x + pad, y + 2f, w - 118f, 22f), "SALAS ABIERTAS EN VIVO", _sectionHeaderStyle);
            string refreshLabel = _isLoadingRooms ? "..." : "ACTUALIZAR";
            if (DrawActionButton(new Rect(area.x + pad + w - 110f, y, 110f, 26f), refreshLabel, new Color(0.07f, 0.22f, 0.35f, 0.95f), _colTurquoise, false))
            {
                TriggerRefreshRooms();
            }

            y += 32f;

            Rect scrollViewRect = new Rect(area.x + pad, y, w, Mathf.Max(60f, area.yMax - y - 10f));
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

        private bool DrawHeroPortraitCard(Rect rect, int heroIdx, bool selected, bool compact)
        {
            bool hover = rect.Contains(Event.current.mousePosition);
            Color bg = selected
                ? new Color(0.24f, 0.16f, 0.04f, 0.96f)
                : (hover ? new Color(0.08f, 0.22f, 0.36f, 0.96f) : new Color(0.04f, 0.13f, 0.23f, 0.95f));
            Color border = selected ? _colGold : (hover ? _colSunWhite : _colTurquoise);

            DrawBorderedBox(rect, bg, border, selected ? 2f : 1.2f);
            if (selected)
            {
                DrawSolidRect(new Rect(rect.x, rect.y, rect.width, 3f), _colGold);
            }

            float imgSz = compact
                ? Mathf.Clamp(rect.height - 24f, 22f, 28f)
                : Mathf.Clamp(rect.height - 34f, 28f, 36f);
            Rect avaRect = new Rect(rect.x + (rect.width - imgSz) * 0.5f, rect.y + 4f, imgSz, imgSz);
            Texture2D tex = heroIdx >= 0 && heroIdx < _heroPortraits.Length ? _heroPortraits[heroIdx] : null;
            if (tex != null)
            {
                Color prev = GUI.color;
                GUI.color = Color.white;
                GUI.DrawTexture(avaRect, tex, ScaleMode.ScaleToFit, true);
                if (_circleRingTex != null)
                {
                    GUI.color = selected ? _colGold : _colTurquoise;
                    GUI.DrawTexture(avaRect, _circleRingTex);
                }
                GUI.color = prev;
            }

            Color prevName = _buttonTextStyle.normal.textColor;
            _buttonTextStyle.normal.textColor = selected ? _colGold : _colSunWhite;
            GUI.Label(new Rect(rect.x + 2f, avaRect.yMax + 1f, rect.width - 4f, 15f), _heroLabels[heroIdx], _buttonTextStyle);
            _buttonTextStyle.normal.textColor = prevName;

            if (!compact && rect.height >= 64f && heroIdx >= 0 && heroIdx < _heroRoles.Length)
            {
                _heroRoleStyle.normal.textColor = selected ? _colSunWhite : _colMuted;
                GUI.Label(new Rect(rect.x + 2f, rect.yMax - 14f, rect.width - 4f, 13f), _heroRoles[heroIdx], _heroRoleStyle);
            }

            return GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        private static Texture2D CreateCircleRingTex(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            float radius = half - 1.5f;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) - radius;
                    float outer = Mathf.Clamp01(0.5f - dist);
                    float inner = Mathf.Clamp01(0.5f - (dist + 3.2f));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(outer - inner));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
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
