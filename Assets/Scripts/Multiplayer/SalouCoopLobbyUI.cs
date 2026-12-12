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
        // Display order in Lobby Character Selector: Nacho FIRST by default!
        private readonly int[] _heroDisplayOrder = { 2, 0, 1, 3, 4 };
        private readonly Texture2D[] _heroPortraits = new Texture2D[5];
        private readonly AudioClip[] _heroIntroClips = new AudioClip[5];
        private AudioSource _heroIntroSource;
        private bool _heroIntrosLoaded;
        private bool _pendingInitialHeroIntro = true;

        // Marine-blue & Coastal Gold glass theme (matches PlaytestHUD)
        private readonly Color _colCardBg = new Color(0.03f, 0.11f, 0.21f, 0.94f);
        private readonly Color _colPanelBg = new Color(0.02f, 0.08f, 0.16f, 0.90f);
        private readonly Color _colTurquoise = new Color(0.00f, 0.71f, 0.85f, 1.00f);
        private readonly Color _colGold = new Color(1.00f, 0.84f, 0.36f, 1.00f);
        private readonly Color _colCoral = new Color(0.93f, 0.29f, 0.23f, 1.00f);
        private readonly Color _colEmerald = new Color(0.20f, 0.88f, 0.50f, 1.00f);
        private readonly Color _colSunWhite = new Color(0.97f, 0.99f, 1.00f, 1.00f);
        private readonly Color _colMuted = new Color(0.70f, 0.82f, 0.92f, 1.00f);
        private readonly Color _colDarkText = new Color(0.04f, 0.09f, 0.16f, 1.00f);

        // Front-end flow: title splash -> main menu -> hero roster (match start)
        private enum MenuScreen { Splash, Main, Roster }
        private MenuScreen _screen = MenuScreen.Splash;
        private float _screenAt;
        private SalouMapIntroCinematic _intro;
        private SalouTutorialDirector _tutorial;
        public const string BuildLabel = "v18";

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
        private GUIStyle _sectionHeaderStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _mutedStyle;
        private GUIStyle _giantCodeStyle;
        private GUIStyle _buttonTextStyle;
        private GUIStyle _buttonGoldTextStyle;
        private GUIStyle _inputStyle;
        private GUIStyle _footerStyle;
        private bool _stylesReady;

        private void Awake()
        {
            _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();
            _circleRingTex = CreateCircleRingTex(128);
            CreateMenuArt();
            _showcase=gameObject.AddComponent<SalouLobbyShowcase>();
        }

        private void OnDestroy()
        {
            if (_veil) Destroy(_veil);
            if (_fade) Destroy(_fade);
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
            bool invited = coopManager != null && !string.IsNullOrEmpty(coopManager.PendingInviteRoomCode);
            _screen = openLobbyOnStart && !invited ? MenuScreen.Splash : MenuScreen.Roster;
            _screenAt = Time.unscaledTime;
            if (coopManager != null && coopManager.IsLobbyOpen && _screen == MenuScreen.Roster)
            {
                PlayHeroIntroVoice(_selectedHeroIndex);
            }

            SyncPendingInviteCode();

            if (coopManager != null && coopManager.IsLobbyOpen)
            {
                ApplyCursorStateForLobby(true);
            }

            _wasLobbyOpenLastFrame = coopManager != null && coopManager.IsLobbyOpen;
        }

        private void ResolveRefs()
        {
            if (coopManager == null) coopManager = FindAnyObjectByType<SalouCoopManager>();
            if (squadSwitcher == null) squadSwitcher = FindAnyObjectByType<HeroSquadSwitcher>();
            if (waveManager == null) waveManager = FindAnyObjectByType<SalouWaveManager>();
            if (audioSettings == null) audioSettings = FindAnyObjectByType<SalouAudioSettings>();
            if (waveManager != null && _intro == null) _intro = waveManager.GetComponent<SalouMapIntroCinematic>();
            if (waveManager != null && _tutorial == null) _tutorial = waveManager.GetComponent<SalouTutorialDirector>();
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
                _showRooms = _joinTab = true;
                SetFeedback($"¡Invitación recibida! Código {_joinCodeInput} listo — pulsa UNIRSE.", _colGold);
            }
        }

        private void Update()
        {
            ResolveRefs();
            if (coopManager == null) return;

            SyncPendingInviteCode();

            var kb = Keyboard.current;
            bool onTitle = OnTitle;
            if (_intro) _intro.AttractMode = onTitle && !_intro.IsPlaying;
            if (_intro && _intro.IsPlaying && coopManager.IsLobbyOpen) return; // menu preview owns input
            if (coopManager.IsInRoom && _screen != MenuScreen.Roster) GoTo(MenuScreen.Roster);
            if (onTitle && !_showRooms && !_showOptions && !_isTypingInTextField)
            {
                bool pressed = (kb != null && kb.anyKey.wasPressedThisFrame) ||
                               (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) ||
                               (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame);
                if (_screen == MenuScreen.Splash && pressed && Time.unscaledTime - _screenAt > .4f) { GoTo(MenuScreen.Main); return; }
                if (_screen == MenuScreen.Main && kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) { GoTo(MenuScreen.Roster); return; }
            }
            if (coopManager.IsLobbyOpen && _screen == MenuScreen.Roster && kb != null && kb.escapeKey.wasPressedThisFrame &&
                !_showOptions && !_showRooms && waveManager && !waveManager.MatchStarted)
            {
                GoTo(MenuScreen.Main);
                return;
            }
            if (!coopManager.GameplayInputBlocked && kb != null && kb.oKey.wasPressedThisFrame)
            {
                OpenOptionsFromGame();
                return;
            }
            if (kb != null && kb.pKey.wasPressedThisFrame && !_isTypingInTextField && waveManager && waveManager.MatchStarted && !waveManager.MatchOver)
            {
                if (!coopManager.IsLobbyOpen && !coopManager.GameplayInputBlocked) { OpenPause(); return; }
                if (coopManager.IsLobbyOpen && _showPause && !_showOptions) { SetLobbyOpen(false); return; }
            }
            if (coopManager.IsLobbyOpen && _showPause && !_showOptions && !_showRooms && kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                SetLobbyOpen(false);
                return;
            }
            if (coopManager.IsLobbyOpen && kb != null && kb.escapeKey.wasPressedThisFrame && _showRanking)
            {
                _showRanking = false;
                _clearFocus = true;
                return;
            }
            if (coopManager.IsLobbyOpen && kb != null && kb.escapeKey.wasPressedThisFrame && (_showOptions || _showRooms))
            {
                if (_showOptions) CloseOptions();
                _showRooms = _isTypingInTextField = false;
                _clearFocus = true;
                return;
            }
            if (coopManager.IsLobbyOpen && kb != null && !_isTypingInTextField)
            {
                if (!_showRooms && kb.oKey.wasPressedThisFrame)
                {
                    if (_showOptions) CloseOptions(); else _showOptions=true;
                    return;
                }
                if (!_showRooms && !_showOptions && _screen == MenuScreen.Roster)
                {
                    if (kb.leftArrowKey.wasPressedThisFrame) SelectHero(_heroDisplayOrder[(_heroSlot+4)%5]);
                    if (kb.rightArrowKey.wasPressedThisFrame) SelectHero(_heroDisplayOrder[(_heroSlot+1)%5]);
                    if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) SetLobbyOpen(false);
                }
            }
            if (kb != null && kb.lKey.wasPressedThisFrame && !_isTypingInTextField && !coopManager.HudCapturesInput)
            {
                // Don't accidentally close the pre-match waiting lobby via keyboard before picking a hero/clicking start
                bool canClose = waveManager == null || waveManager.MatchStarted;
                if (!coopManager.IsLobbyOpen && waveManager && waveManager.MatchStarted)
                {
                    OpenPause();
                }
                else if (!coopManager.IsLobbyOpen || canClose)
                {
                    SetLobbyOpen(!coopManager.IsLobbyOpen);
                }
            }

            bool isOpenNow = coopManager.IsLobbyOpen;
            UpdatePause(isOpenNow);
            if (isOpenNow != _wasLobbyOpenLastFrame)
            {
                ApplyCursorStateForLobby(isOpenNow);
                if (isOpenNow && _showRooms)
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
                if (_screen == MenuScreen.Roster && _pendingInitialHeroIntro && _heroIntroSource != null && !_heroIntroSource.isPlaying && DetectAnyGestureThisFrame())
                {
                    _pendingInitialHeroIntro = false;
                    PlayHeroIntroVoice(_selectedHeroIndex);
                }

                if (!_showRooms) return;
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

        private bool _pausedSolo;
        private float _gameSpeed;

        private void UpdatePause(bool open)
        {
            bool pause = open && waveManager && waveManager.MatchStarted && coopManager && !coopManager.IsInRoom;
            if (pause == _pausedSolo) return;
            if (pause)
            {
                _gameSpeed = Time.timeScale;
                Time.timeScale = 0f;
            }
            else Time.timeScale = _gameSpeed;
            _pausedSolo = pause;
        }

        private void OnDisable() => UpdatePause(false);

        public void ReturnToSelection()
        {
            if (!waveManager || !coopManager || coopManager.IsInRoom) return;
            SetLobbyOpen(true);
            waveManager.RestartMatch();
            UpdatePause(true);
            _pendingInitialHeroIntro = false;
            PlayHeroIntroVoice(_selectedHeroIndex);
        }

        private void DrawRunSummary(float center, float mid)
        {
            if (!waveManager) return;
            float x=center-172f,y=mid-125f;
            Panel(new Rect(x-22,y-24,388,298),_ink,16);
            Type(new Rect(x,y,344,52),_pausedSolo ? "EN PAUSA" : "EN PARTIDA",42,_colSunWhite,TextAnchor.MiddleCenter,2);
            y+=60;
            Type(new Rect(x,y,344,30),$"OLEADA {waveManager.CurrentWave} / {waveManager.TotalWaves}",23,_teal,TextAnchor.MiddleCenter);
            y+=43;
            void Stat(string label, int amount)
            {
                Type(new Rect(x+10,y,310,28),label,17,_colMuted,weight:0);
                Type(new Rect(x,y,334,28),amount.ToString(),22,_colGold,TextAnchor.MiddleRight);
                y+=30;
            }
            Stat("Puntos de fisura", waveManager.RiftHealth);
            Stat("Enemigos derrotados", waveManager.TotalKills);
            Stat("Oro disponible", waveManager.Gold);
            y+=12;
            Type(new Rect(x,y,344,34),_pausedSolo ? "Pulsa L para continuar" : "El equipo sigue jugando",16,_colMuted,TextAnchor.MiddleCenter,0);
        }

        private bool _returnToGame;

        /// <summary>Pause screen (solo freezes the match; in co-op the team keeps playing).</summary>
        public void OpenPause()
        {
            if (!waveManager || !waveManager.MatchStarted) return;
            SetLobbyOpen(true);
            _showRooms = _showOptions = false;
            _showPause = true;
        }

        public void OpenOptionsFromGame()
        {
            SetLobbyOpen(true);
            _showRooms = false;
            _showOptions = _returnToGame = true;
        }

        private void CloseOptions()
        {
            _showOptions = false;
            _clearFocus = true;
            if (_returnToGame) SetLobbyOpen(false);
        }

        public void SetLobbyOpen(bool open)
        {
            if (coopManager == null) return;
            if (!open && squadSwitcher != null && squadSwitcher.ActiveHeroIndex != _selectedHeroIndex)
                squadSwitcher.TrySwitchToIndex(_selectedHeroIndex);
            _showRooms = open && coopManager.IsInRoom;
            _showOptions = _returnToGame = false;
            if (!open) _showPause = false;
            coopManager.IsLobbyOpen = open;
            _wasLobbyOpenLastFrame = open;
            _isTypingInTextField = false;
            UpdatePause(open);
            _clearFocus = true;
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
            else if (_showRooms)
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
            float heroVol = audioSettings != null ? audioSettings.EffectiveSfxVolume : 0.96f;
            var director = SalouVoiceDirector.Resolve();
            if (director.IsSpeaking && director.PlayingKind == SalouVoiceDirector.Kind.Hero) director.StopAll(); // a new pick replaces the old line
            if (director.Play(clip, SalouVoiceDirector.Kind.Hero, heroVol))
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

            _footerStyle = new GUIStyle(_mutedStyle);
        }

        private void OnGUI()
        {
            if (_whiteTex == null) return;
            ResolveRefs();
            if (coopManager == null) return;

            GUI.depth = -100;
            EnsureStyles();

            if (coopManager.IsLobbyOpen && _intro && _intro.IsPlaying)
            {
                _isTypingInTextField = false;
            }
            else if (coopManager.IsLobbyOpen)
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

        internal bool OnTitle => coopManager && coopManager.IsLobbyOpen && _screen != MenuScreen.Roster &&
            (!waveManager || !waveManager.MatchStarted);
        internal bool ShowPreview => _screen == MenuScreen.Roster && coopManager && coopManager.IsLobbyOpen && squadSwitcher &&
            (!waveManager || !waveManager.MatchStarted) && Screen.width > 1.18f * Screen.height;
        internal float PreviewViewportX => .745f;
        private SalouLobbyShowcase _showcase;
        private bool _showRooms, _showOptions, _clearFocus, _showPause;
        private Texture2D _veil, _fade;
        private GUIStyle _display, _caption, _body;
        private Font _heavyFont, _boldFont, _bodyFont;
        private readonly Color _ink = new(.023f,.067f,.124f);
        private readonly Color _teal = new(.29f,.92f,.93f);
        private readonly Color _deck = new(.063f,.15f,.236f,.96f);
        private readonly Color _line = new(.33f,.58f,.72f,.42f);

        private void CreateMenuArt()
        {
            _heavyFont=Resources.Load<Font>("Type/BarlowCondensed-BlackItalic");
            _boldFont=Resources.Load<Font>("Type/BarlowCondensed-Bold");
            _bodyFont=Resources.Load<Font>("Type/Barlow-SemiBold");
            _veil=new Texture2D(256,1,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            _fade=new Texture2D(1,128,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            for(int i=0;i<256;i++)
            {
                float t=i/255f;
                float a=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.36f,.706f,t));
                _veil.SetPixel(i,0,new Color(.016f,.06f,.116f,.976f*a));
            }
            for(int i=0;i<128;i++)_fade.SetPixel(0,i,new Color(.01f,.041f,.097f,Mathf.Pow(1-i/127f,1.5f)*.96f));
            _veil.Apply(false,true); _fade.Apply(false,true);
        }

        private GUIStyle TextStyle(Font font) => new GUIStyle(GUI.skin.label)
        {
            font=font, fontStyle=FontStyle.Normal, padding=new RectOffset(),
            clipping=TextClipping.Clip, alignment=TextAnchor.MiddleLeft, wordWrap=false
        };

        private void Type(Rect rect, string label, int size, Color color,
            TextAnchor align=TextAnchor.MiddleLeft, int weight=1)
        {
            var style=weight==2?_display:weight==1?_caption:_body;
            style.fontSize=size;
            style.alignment=align;
            style.normal.textColor=color;
            GUI.Label(rect,label,style);
        }

        private void Panel(Rect r, Color c, float radius=8f)
        {
            GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,c,0,radius);
        }

        private bool MenuButton(Rect r,string label,bool primary=false,bool active=false,int size=20)
        {
            bool over=r.Contains(Event.current.mousePosition);
            var border=active?_teal:over?_colSunWhite:_line;
            var fill=primary?Color.Lerp(_colGold,Color.white,over?.19f:0):active?
                new Color(.05f,.28f,.36f):Color.Lerp(_deck,Color.white,over?.08f:0);
            Panel(r,primary?_colGold:border,9);
            Panel(new Rect(r.x+1.5f,r.y+1.5f,r.width-3,r.height-3),fill,8);
            Type(r,label,size,primary?_ink:active?_teal:_colSunWhite,TextAnchor.MiddleCenter);
            return GUI.Button(r,GUIContent.none,GUIStyle.none);
        }

        private void DrawLobbyModal()
        {
            if (_display==null)
            {
                _display=TextStyle(_heavyFont); _caption=TextStyle(_boldFont); _body=TextStyle(_bodyFont);
                _inputStyle.font=_bodyFont;
                _inputStyle.fontStyle=FontStyle.Normal;
                _inputStyle.fontSize=16;
                _labelStyle.font=_bodyFont; _mutedStyle.font=_bodyFont;
                _sectionHeaderStyle.font=_boldFont; _sectionHeaderStyle.fontSize=17;
                _buttonGoldTextStyle.font=_boldFont; _buttonTextStyle.font=_boldFont;
                _buttonGoldTextStyle.fontSize=_buttonTextStyle.fontSize=17;
                _buttonGoldTextStyle.fontStyle=_buttonTextStyle.fontStyle=_sectionHeaderStyle.fontStyle=FontStyle.Normal;
                _labelStyle.fontStyle=FontStyle.Normal;
            }
            var prev=GUI.matrix;
            Rect safe=Screen.safeArea;
            if (safe.width < 1 || safe.height < 1) safe=new Rect(0,0,Screen.width,Screen.height);
            bool narrow=safe.width<=safe.height*1.18f;
            float scale=narrow ? Mathf.Min(safe.width/558f,safe.height/770f) : Mathf.Min(safe.width/1000f,safe.height/670f);
            float w=safe.width/scale,h=safe.height/scale;
            bool splash = OnTitle && _screen == MenuScreen.Splash && !_showRooms && !_showOptions;
            if (!splash) GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),_veil);
            GUI.DrawTexture(new Rect(0,Screen.height*.72f,Screen.width,Screen.height*.28f),_fade);
            if (splash) DrawSolidRect(new Rect(0,0,Screen.width,Screen.height),new Color(.01f,.04f,.09f,.3f));
            else if (OnTitle && !narrow && !_showRooms && !_showOptions && !_showRanking) { }
            else if(narrow || _showRooms || _showOptions || _showRanking || !ShowPreview)
                DrawSolidRect(new Rect(0,0,Screen.width,Screen.height),new Color(.01f,.052f,.10f,narrow?.96f:.65f));
            GUI.matrix=Matrix4x4.TRS(new Vector3(safe.x,Screen.height-safe.yMax),Quaternion.identity,new Vector3(scale,scale,1));
            try
            {
                if (_clearFocus) { GUI.FocusControl(null); _clearFocus=false; }
                if(_showRooms) DrawRooms(w,h,narrow);
                else if(_showOptions) DrawSettings(w,h);
                else if(_showRanking) DrawRanking(w,h,narrow);
                else if(OnTitle) DrawTitle(w,h,narrow);
                else if(_showPause && waveManager && waveManager.MatchStarted) DrawPause(w,h,narrow);
                else DrawRoster(w,h,narrow);
            }
            finally { GUI.matrix=prev; }
        }

        private void DrawRoster(float w,float h,bool narrow)
        {
            float width=narrow ? 506f:Mathf.Min(575,w*.47f);
            float x=narrow?(w-width)*.5f:Mathf.Clamp(w*.053f,38f,130f);
            float y=(h-(narrow?736f:640f))*.5f;
            if(MenuButton(new Rect(w-144f,narrow?12f:22f,118f,42f),audioSettings && audioSettings.allMuted?"SIN AUDIO":"OPCIONES",size:18))
                _showOptions=true;
            if(waveManager && !waveManager.MatchStarted && !coopManager.IsInRoom &&
               MenuButton(new Rect(w-272f,narrow?12f:22f,118f,42f),"MENÚ",size:18))
                GoTo(MenuScreen.Main);

            // Hand-set title block in the same gold and marine blue as the match HUD.
            Type(new Rect(x+3,y,width-110,24),"PORT DE SALOU    /    COSTA DAURADA",17,_teal);
            Type(new Rect(x-3,y+12,323,101),"ORCOS",91,_colSunWhite,weight:2);
            float titleWidth=_display.CalcSize(new GUIContent("ORCOS")).x;
            Type(new Rect(x+titleWidth+6,y+12,84,101),"4",91,_colGold,weight:2);
            DrawSolidRect(new Rect(x+2,y+112,50,4),_colCoral);
            Type(new Rect(x+66,y+100,width-64,28),"Defiende la fisura del Nàutic",18,_colMuted,weight:0);

            y+=155;
            Type(new Rect(x,y,width,25),"ELIGE A TU HÉROE",21,_colSunWhite);
            Type(new Rect(x,y,width,25),($"{_heroSlot+1:00}   /   05"),16,_teal,TextAnchor.MiddleRight);
            float gap=9f;float cardW=(width-4*gap)/5f;
            y+=34;
            for(int i=0;i<5;i++)
            {
                int id=_heroDisplayOrder[i];
                Rect r=new Rect(x+i*(cardW+gap),y,cardW,114);
                bool selected=_selectedHeroIndex==id;
                if(DrawHeroPortraitCard(r,id,selected,false)) SelectHero(id,true);
            }
            y+=130;
            int idx=_selectedHeroIndex;
            Type(new Rect(x,y,width,27),HeroCombatAndLoadout.GetPassiveNameForHero(idx).ToUpperInvariant(),20,_colGold);
            Type(new Rect(x,y+26,width,26),HeroCombatAndLoadout.GetPassiveShortDescForHero(idx),15,_colMuted,weight:0);
            y+=73;
            SalouDifficulty tier=waveManager?waveManager.CurrentDifficulty:SalouDifficulty.TemporadaAlta;
            bool canChange=waveManager && !waveManager.MatchStarted && !coopManager.IsRemoteClient;
            Type(new Rect(x,y,width,25),"DIFICULTAD",21,_colSunWhite);
            Type(new Rect(x,y,width,25),canChange?"":coopManager.IsRemoteClient?"La elige el anfitrión":"En partida",14,_colMuted,TextAnchor.MiddleRight,0);
            y+=33;
            for(int i=0;i<3;i++)
            {
                var t=(SalouDifficulty)i;
                Rect b=new Rect(x+i*(width+8)/3,y,(width-16)/3,43);
                if(MenuButton(b,SalouDifficultyRules.GetProfile(t).DisplayName,false,tier==t,17)&&canChange)
                    waveManager.SetDifficulty(t);
            }
            var prof=SalouDifficultyRules.GetProfile(tier);
            string difficulty=tier==SalouDifficulty.Turista?"Fácil":tier==SalouDifficulty.AgostoSalou?"Difícil":"Normal";
            Type(new Rect(x,y+49,width,26),$"{difficulty}    /    {prof.RiftHealth} puntos de fisura    /    {prof.StartingGold} de oro",15,_colMuted,weight:0);
            y+=99;
            bool started=waveManager && waveManager.MatchStarted;
            string start=started?"CONTINUAR":coopManager.IsInRoom?"EMPEZAR EN EQUIPO":"JUGAR EN SOLITARIO";
            if(MenuButton(new Rect(x,y,width,56),start,true,size:24))SetLobbyOpen(false);
            y+=67;
            string room=coopManager.IsInRoom?$"SALA {coopManager.RoomCode}    ·    {coopManager.ConnectedPlayerCount} / 4":"COOPERATIVO    ·    2 – 4 JUGADORES";
            if(MenuButton(new Rect(x,y,width,49),room)) { _showRooms=true; TriggerRefreshRooms(); }
            if(narrow)
            {
                Type(new Rect(x,y+72,width,28),"TU NOMBRE",17,_teal);
                NameField(new Rect(x,y+99,width,42));
            }
            else
            {
                float center=w*PreviewViewportX;
                if(ShowPreview)
                {
                    var dragZone=new Rect(x+width+20,75,w-width-x-20,h-148);
                    var e=Event.current;
                    if(e.type==EventType.MouseDrag && dragZone.Contains(e.mousePosition)) _showcase.Turn(e.delta.x);
                    Type(new Rect(center-240,h-90,480,53),_heroLabels[idx].ToUpperInvariant(),43,_colSunWhite,TextAnchor.MiddleCenter,2);
                    Type(new Rect(center-240,h-38,480,25),"ARRASTRA PARA GIRAR",15,_teal,TextAnchor.MiddleCenter);
                }
                else if(started) DrawRunSummary(center,h*.5f);
            }
        }

        private int _heroSlot => Array.IndexOf(_heroDisplayOrder,_selectedHeroIndex);

        private void GoTo(MenuScreen screen)
        {
            if (_screen == screen) return;
            _screen = screen;
            _screenAt = Time.unscaledTime;
            _clearFocus = true;
            if (screen == MenuScreen.Roster && coopManager && coopManager.IsLobbyOpen && _pendingInitialHeroIntro)
                PlayHeroIntroVoice(_selectedHeroIndex);
        }

        private void DrawPause(float w,float h,bool narrow)
        {
            bool solo=!coopManager.IsInRoom;
            float pw=narrow?w-40f:440f, ph=solo?478f:424f;
            float px=(w-pw)*.5f, py=(h-ph)*.5f;
            Panel(new Rect(px,py,pw,ph),new Color(.02f,.07f,.14f,.97f),16);
            Panel(new Rect(px,py,pw,5),_colGold,3);
            Type(new Rect(px,py+22,pw,56),solo?"PAUSA":"MENÚ",52,_colSunWhite,TextAnchor.MiddleCenter,2);
            Type(new Rect(px,py+76,pw,24),solo?"La partida está detenida":"El equipo sigue jugando mientras miras el menú",15,_colMuted,TextAnchor.MiddleCenter,0);
            float y=py+112, x=px+30, bw=pw-60;
            if (waveManager)
            {
                Type(new Rect(x,y,bw,22),$"OLEADA {waveManager.CurrentWave} / {waveManager.TotalWaves}",18,_teal);
                Type(new Rect(x,y,bw,22),$"FISURA {waveManager.RiftHealth}    ·    ORO {waveManager.Gold}    ·    BAJAS {waveManager.TotalKills}",15,_colMuted,TextAnchor.MiddleRight,0);
            }
            y+=40;
            if (MenuButton(new Rect(x,y,bw,54),"CONTINUAR",true,size:24)) { SetLobbyOpen(false); return; }
            y+=64;
            if (MenuButton(new Rect(x,y,bw,46),"CAMBIAR DE HÉROE",size:19)) { _showPause=false; GoTo(MenuScreen.Roster); }
            y+=54;
            if (MenuButton(new Rect(x,y,bw,46),"OPCIONES",size:19)) _showOptions=true;
            y+=54;
            if (MenuButton(new Rect(x,y,bw,46),"PRESENTACIÓN DEL MAPA",size:19) && _intro) _intro.Play(true);
            y+=54;
            if (solo)
            {
                if (MenuButton(new Rect(x,y,bw,46),"SALIR AL MENÚ PRINCIPAL",size:19))
                {
                    _showPause=false;
                    if (_tutorial) _tutorial.Cancel();
                    ReturnToSelection();
                    GoTo(MenuScreen.Main);
                    return;
                }
                y+=54;
            }
            Type(new Rect(px,py+ph-34,pw,22),Application.isMobilePlatform?"":"[P] o [Esc] para continuar",14,_colMuted,TextAnchor.MiddleCenter,0);
        }

        private void DrawLogo(float x, float y, int size, bool centered, float centerX = 0f)
        {
            Type(new Rect(0,0,1,1),"",size,_colSunWhite,weight:2); // primes the display font size
            _display.fontSize=size;
            float ow=_display.CalcSize(new GUIContent("ORCOS")).x;
            float fw=_display.CalcSize(new GUIContent("4")).x;
            if (centered) x=centerX-(ow+8+fw)*.5f;
            Type(new Rect(x,y,ow+24,size*1.12f),"ORCOS",size,_colSunWhite,weight:2);
            Type(new Rect(x+ow+8,y,fw+24,size*1.12f),"4",size,_colGold,weight:2);
        }

        private void DrawTitle(float w,float h,bool narrow)
        {
            bool armed=Time.unscaledTime-_screenAt>.3f;
            bool touch=Application.isMobilePlatform;
            if (_screen==MenuScreen.Splash)
            {
                float cx=w*.5f;
                int logo=narrow?118:150;
                float y=h*(narrow?.28f:.25f);
                // Soft cinematic band so the logo reads over the bright harbour.
                for (int i=0;i<24;i++)
                {
                    float t=i/23f, a=.42f*Mathf.Sin(t*Mathf.PI);
                    DrawSolidRect(new Rect(0,y-70+i*((logo*1.25f+150)/24f),w,(logo*1.25f+150)/24f+1),new Color(.01f,.035f,.08f,a));
                }
                Type(new Rect(cx-300,y-30,600,26),"PORT DE SALOU    /    COSTA DAURADA",narrow?16:19,_teal,TextAnchor.MiddleCenter);
                DrawLogo(0,y,logo,true,cx);
                float by=y+logo*1.24f;
                DrawSolidRect(new Rect(cx-32,by,64,5),_colCoral);
                Type(new Rect(cx-300,by+14,600,30),"Defiende la fisura del Nàutic",narrow?18:22,_colMuted,TextAnchor.MiddleCenter,0);
                var pc=_colSunWhite; pc.a=.5f+.5f*Mathf.Abs(Mathf.Sin(Time.unscaledTime*2.2f));
                Type(new Rect(cx-300,h*.76f,600,36),touch?"TOCA PARA EMPEZAR":"PULSA CUALQUIER TECLA",narrow?22:27,pc,TextAnchor.MiddleCenter);
                Type(new Rect(cx-340,h-46,680,22),"1 – 4 JUGADORES    ·    COOPERATIVO ONLINE    ·    PC Y MÓVIL",14,_colMuted,TextAnchor.MiddleCenter);
                Type(new Rect(w-130,h-46,104,22),BuildLabel,14,_colMuted,TextAnchor.MiddleRight,0);
                return;
            }

            float width=narrow?506f:Mathf.Min(470f,w*.42f);
            float x=narrow?(w-width)*.5f:Mathf.Clamp(w*.053f,38f,130f);
            float top=(h-(narrow?700f:660f))*.5f, yy=top;
            Type(new Rect(x+3,yy,width,24),"PORT DE SALOU    /    COSTA DAURADA",17,_teal);
            DrawLogo(x-3,yy+12,91,false);
            DrawSolidRect(new Rect(x+2,yy+112,50,4),_colCoral);
            Type(new Rect(x+66,yy+100,width-64,28),"Defiende la fisura del Nàutic",18,_colMuted,weight:0);
            yy+=160;
            bool inRoom=coopManager.IsInRoom;
            if (MenuButton(new Rect(x,yy,width,58),"JUGAR",true,size:26) && armed) GoTo(MenuScreen.Roster);
            yy+=70;
            var tr=new Rect(x,yy,width,50);
            if (MenuButton(tr,"TUTORIAL",size:20) && armed && _tutorial && !inRoom)
            {
                _tutorial.Begin();
                SetLobbyOpen(false);
                return;
            }
            bool done=SalouTutorialDirector.HasCompleted;
            if (!done)
            {
                Panel(new Rect(tr.xMax-132,tr.y+13,116,24),_colGold,6);
                Type(new Rect(tr.xMax-132,tr.y+13,116,24),"RECOMENDADO",14,_ink,TextAnchor.MiddleCenter);
            }
            else Type(new Rect(tr.xMax-150,tr.y,134,tr.height),"COMPLETADO",14,_colEmerald,TextAnchor.MiddleRight);
            yy+=60;
            if (MenuButton(new Rect(x,yy,width,50),"COOPERATIVO    ·    2 – 4 JUGADORES",size:20) && armed)
            { _showRooms=true; TriggerRefreshRooms(); }
            yy+=60;
            if (MenuButton(new Rect(x,yy,width,50),"RANKING ONLINE",size:20) && armed) OpenRanking();
            yy+=60;
            if (MenuButton(new Rect(x,yy,width,50),"PRESENTACIÓN DEL MAPA",size:20) && armed && _intro) _intro.Play(true);
            yy+=60;
            if (MenuButton(new Rect(x,yy,width,50),"OPCIONES",size:20) && armed) _showOptions=true;
            yy+=68;
            Type(new Rect(x,yy,width,22),touch?"Joystick para moverte  ·  botones para atacar y poner trampas"
                :"WASD moverse  ·  Clic atacar  ·  B trampas  ·  G empezar oleada",14,_colMuted,weight:0);

            if (!narrow)
            {
                float cw=336,ch=132,cx=w-cw-34,cy=h-ch-40;
                Panel(new Rect(cx,cy,cw,ch),new Color(.02f,.07f,.14f,.84f),12);
                Panel(new Rect(cx,cy,4,ch),_colGold,2);
                Type(new Rect(cx+20,cy+14,cw-30,20),"MAPA 1",15,_teal);
                Type(new Rect(cx+20,cy+34,cw-30,38),"PORT ESPORTIU DE SALOU",28,_colSunWhite,weight:2);
                Type(new Rect(cx+20,cy+76,cw-30,20),$"{(waveManager?waveManager.TotalWaves:5)} oleadas    ·    2 entradas enemigas",15,_colMuted,weight:0);
                Type(new Rect(cx+20,cy+98,cw-30,20),"Jefe final: Jordi Uget, Gerente del Náutico",15,_colCoral,weight:0);
            }
            Type(new Rect(w-130,h-30,104,20),BuildLabel,13,_colMuted,TextAnchor.MiddleRight,0);
        }

        // ------------------------------------------------------------------ online ranking

        private bool _showRanking;
        private int _rankingTab = -1;
#if !UNITY_WEBGL || UNITY_EDITOR
        private string _rankingNameEdit;
#endif
        private SalouLeaderboard _leaderboard;

        private void OpenRanking()
        {
            if (!_leaderboard) _leaderboard = FindAnyObjectByType<SalouLeaderboard>();
            _showRanking = true;
#if !UNITY_WEBGL || UNITY_EDITOR
            _rankingNameEdit = null;
#endif
            _clearFocus = true;
            if (_leaderboard) _leaderboard.Fetch(_rankingTab, true);
        }

        private void DrawRanking(float w,float h,bool narrow)
        {
            if (!_leaderboard) _leaderboard = FindAnyObjectByType<SalouLeaderboard>();
            float width=narrow?w-28f:Mathf.Min(860f,w-60f);
            float x=(w-width)*.5f, y=Mathf.Max(12f,(h-620f)*.5f);
            Type(new Rect(x,y,width-195,54),"RANKING ONLINE",44,_colSunWhite,weight:2);
            if(MenuButton(new Rect(x+width-172,y+6,172,42),"VOLVER",size:17)) { _showRanking=false; _clearFocus=true; return; }
            Type(new Rect(x,y+52,width,24),"La mejor partida de cada jugador. Gana quien más puntos saque defendiendo el Nàutic.",15,_colMuted,weight:0);
            y+=90;
            string[] tabs={"TODAS","TURISTA","TEMPORADA ALTA","AGOSTO"};
            float tw=(width-3*8f)/4f;
            for(int i=0;i<4;i++)
                if(MenuButton(new Rect(x+i*(tw+8f),y,tw,40),tabs[i],false,_rankingTab==i-1,narrow?14:17) && _rankingTab!=i-1)
                { _rankingTab=i-1; if(_leaderboard) _leaderboard.Fetch(_rankingTab); }
            y+=54;
            Panel(new Rect(x,y,width,384),new Color(.02f,.07f,.14f,.9f),12);
            if(!_leaderboard) return;
            _leaderboard.Fetch(_rankingTab);
            var board=_leaderboard.GetBoard(_rankingTab);
            bool all=_rankingTab<0;
            // Columns: # | name | hero | (difficulty) | wave | kills | points
            float cRank=x+18, cName=x+64, cHero=x+width*(narrow?.40f:.36f), cDiff=x+width*.52f;
            float cWave=x+width*(all?.68f:.56f), cKills=x+width*(all?.77f:.70f), cPts=x+width-150;
            float ry=y+12;
            Color head=_teal;
            Type(new Rect(cRank,ry,40,22),"#",14,head);
            Type(new Rect(cName,ry,200,22),"JUGADOR",14,head);
            if(!narrow) Type(new Rect(cHero,ry,120,22),"HÉROE",14,head);
            if(all && !narrow) Type(new Rect(cDiff,ry,120,22),"DIFICULTAD",14,head);
            Type(new Rect(cWave,ry,80,22),"OLEADA",14,head);
            if(!narrow) Type(new Rect(cKills,ry,80,22),"BAJAS",14,head);
            Type(new Rect(cPts,ry,132,22),"PUNTOS",14,head,TextAnchor.MiddleRight);
            ry+=30;
            var entries=board.Entries;
            if(entries==null || entries.Length==0)
            {
                string msg=board.Loading?"Cargando…":!string.IsNullOrEmpty(board.Error)?board.Error:"Todavía no hay puntuaciones. ¡Juega una partida y estrena el ranking!";
                Type(new Rect(x,ry+120,width,26),msg,17,_colMuted,TextAnchor.MiddleCenter,0);
            }
            else
            {
                string me=_leaderboard.PlayerName.ToLowerInvariant();
                for(int i=0;i<entries.Length && i<10;i++)
                {
                    var e=entries[i];
                    bool mine=me.Length>0 && e.name.ToLowerInvariant()==me;
                    if(mine) Panel(new Rect(x+8,ry-2,width-16,31),new Color(1f,.82f,.4f,.14f),6);
                    else if(i%2==1) Panel(new Rect(x+8,ry-2,width-16,31),new Color(1f,1f,1f,.03f),6);
                    Color c=mine?_colGold:i==0?new Color(1f,.55f,.72f):_colSunWhite;
                    Type(new Rect(cRank,ry,40,27),(i+1).ToString(),18,c);
                    Type(new Rect(cName,ry,cHero-cName-8,27),e.name+(e.players>1?$"  (equipo de {e.players})":""),18,c);
                    if(!narrow) Type(new Rect(cHero,ry,120,27),SalouLeaderboard.HeroName(e.hero),16,_colMuted,weight:0);
                    if(all && !narrow) Type(new Rect(cDiff,ry,140,27),SalouLeaderboard.DifficultyShort(e.difficulty),16,_colMuted,weight:0);
                    Type(new Rect(cWave,ry,80,27),e.victory?"VICTORIA":$"{e.wave} / 5",16,e.victory?_colEmerald:_colMuted,weight:e.victory?1:0);
                    if(!narrow) Type(new Rect(cKills,ry,80,27),e.kills.ToString(),16,_colMuted,weight:0);
                    Type(new Rect(cPts,ry,132,27),Thousands(e.score),19,c,TextAnchor.MiddleRight);
                    ry+=34;
                }
            }
            // Name used when saving a score at the end of a match.
            float ny=y+398;
            Type(new Rect(x,ny,140,40),"TU NOMBRE",17,_teal);
            string current=_leaderboard.PlayerName;
#if UNITY_WEBGL && !UNITY_EDITOR
            if(MenuButton(new Rect(x+140,ny,Mathf.Min(320f,width-160f),40),current.Length>0?current+"   ✎":"TOCA PARA ELEGIRLO",size:17))
                _leaderboard.PromptForName();
#else
            if(_rankingNameEdit==null) _rankingNameEdit=current;
            GUI.SetNextControlName("CoopPlayerName");
            _rankingNameEdit=GUI.TextField(new Rect(x+140,ny,Mathf.Min(320f,width-160f),40),_rankingNameEdit,18,_inputStyle);
            if(SalouLeaderboard.Clean(_rankingNameEdit)!=current && SalouLeaderboard.Clean(_rankingNameEdit).Length>=2) _leaderboard.PlayerName=_rankingNameEdit;
#endif
            if(!narrow) Type(new Rect(x+480,ny,width-480,40),"Se usa al guardar la puntuación al final de cada partida.",14,_colMuted,weight:0);
        }

        private static string Thousands(int v)
        {
            string s=Mathf.Abs(v).ToString();
            var sb=new System.Text.StringBuilder();
            for(int i=0;i<s.Length;i++){ if(i>0 && (s.Length-i)%3==0) sb.Append('.'); sb.Append(s[i]); }
            return (v<0?"-":"")+sb;
        }

        private void NameField(Rect rect)
        {
            GUI.SetNextControlName("CoopPlayerName");
            _playerNameInput=GUI.TextField(rect,_playerNameInput,18,_inputStyle);
            coopManager.LocalPlayerName=_playerNameInput;
        }

        private bool _joinTab;
        private void DrawRooms(float w,float h,bool narrow)
        {
            float width=narrow?520:918;
            float x=(w-width)/2,y=(h-566)/2;
            Type(new Rect(x,y,width-195,54),"COOPERATIVO",44,_colSunWhite,weight:2);
            if(MenuButton(new Rect(x+width-172,y+6,172,42),"VOLVER",size:17))
            { _showRooms=false; _isTypingInTextField=false;GUI.FocusControl(null); }
            y+=72;
            Type(new Rect(x,y,120,40),"TU NOMBRE",18,_teal);
            NameField(new Rect(x+110,y,Mathf.Min(width-126,270),40));
            if(!narrow)
                Type(new Rect(x+394,y,width-394,40),$"{_heroLabels[_selectedHeroIndex]}    /    {SalouDifficultyRules.GetProfile(waveManager.CurrentDifficulty).DisplayName}",17,_colGold,TextAnchor.MiddleRight);
            y+=58;
            if(narrow)
            {
                if(MenuButton(new Rect(x,y,254,45),coopManager.IsInRoom?"MI SALA":"CREAR SALA",false,!_joinTab))_joinTab=false;
                if(MenuButton(new Rect(x+266,y,254,45),"UNIRSE",false,_joinTab))_joinTab=true;
                y+=57;
                var column=new Rect(x,y,width,351);
                if(_joinTab)DrawRightColumn(column,false);else DrawLeftColumn(column,false);
            }
            else
            {
                DrawLeftColumn(new Rect(x,y,427,360),false);
                DrawRightColumn(new Rect(x+441,y,477,360),false);
            }
            y+=374;
            string feedback=string.IsNullOrEmpty(_feedbackText)?coopManager.LastStatusMessage:_feedbackText;
            _footerStyle.font=_bodyFont;
            _footerStyle.fontSize=15;
            _footerStyle.normal.textColor=string.IsNullOrEmpty(_feedbackText)?_colMuted:_feedbackColor;
            GUI.Label(new Rect(x,y,width,56),feedback,_footerStyle);
        }

        private void DrawSettings(float w,float h)
        {
            float width=Mathf.Min(610,w-60);
            float x=(w-width)*.5f,y=(h-410)*.5f;
            Panel(new Rect(x-22,y-18,width+44,455),_ink,18);
            Type(new Rect(x,y,width,52),"OPCIONES",42,_colSunWhite,weight:2);
            if(MenuButton(new Rect(x+width-122,y+5,122,44),"VOLVER")) CloseOptions();
            y+=76;
            Type(new Rect(x,y,120,42),"TU NOMBRE",17,_teal);
            NameField(new Rect(x+124,y,width-124,42));
            y+=66;
            if(!audioSettings)return;
            Slider("Volumen general",audioSettings.masterVolume,audioSettings.SetMasterVolume);
            Slider("Música",audioSettings.musicVolume,audioSettings.SetMusicVolume);
            Slider("Voces y efectos",audioSettings.sfxVolume,audioSettings.SetSfxVolume);
            if(MenuButton(new Rect(x,y+12,width,51),audioSettings.allMuted?"ACTIVAR SONIDO":"SILENCIAR TODO",false,audioSettings.allMuted))
                audioSettings.SetAllMuted(!audioSettings.allMuted);
            void Slider(string label,float value,Action<float> apply)
            {
                Type(new Rect(x,y,width,24),label,17,_colSunWhite,weight:0);
                Type(new Rect(x,y,width,24),Mathf.RoundToInt(value*100)+" %",18,_teal,TextAnchor.MiddleRight);
                Rect r=new Rect(x,y+28,width,26);
                var e=Event.current;
                int id=GUIUtility.GetControlID(FocusType.Passive,r);
                float next=value;
                if(e.type==EventType.MouseDown && e.button==0 && r.Contains(e.mousePosition))
                {
                    GUIUtility.hotControl=id;
                    GUI.FocusControl(null);
                }
                if(GUIUtility.hotControl==id && (e.type==EventType.MouseDown || e.type==EventType.MouseDrag || e.type==EventType.MouseUp))
                {
                    next=Mathf.Clamp01((e.mousePosition.x-r.x)/r.width);
                    if(e.type==EventType.MouseUp) GUIUtility.hotControl=0;
                    e.Use();
                }
                Panel(new Rect(x,y+37,width,7),_deck,3f);
                Panel(new Rect(x,y+37,Mathf.Max(1,width*value),7),_teal,3f);
                Panel(new Rect(x+width*value-9,y+31,18,18),_colSunWhite,9);
                if(!Mathf.Approximately(value,next))apply(next);
                y+=67;
            }
        }

        private bool DrawHeroPortraitCard(Rect r,int heroIdx,bool selected,bool compact)
        {
            bool over=r.Contains(Event.current.mousePosition);
            Panel(r,selected?_colGold:over?_teal:_line,9);
            float stroke=selected?2.5f:1f;
            Panel(new Rect(r.x+stroke,r.y+stroke,r.width-2*stroke,r.height-2*stroke),selected?
                new Color(.21f,.197f,.14f):_deck,8);
            float s=Mathf.Min(r.width-13,76);
            var portrait=new Rect(r.center.x-s*.5f,r.y+7,s,s);
            if(_heroPortraits[heroIdx])GUI.DrawTexture(portrait,_heroPortraits[heroIdx],ScaleMode.ScaleToFit,true);
            var color=GUI.color;
            GUI.color=selected?_colGold:_line;
            GUI.DrawTexture(portrait,_circleRingTex);
            GUI.color=color;
            Type(new Rect(r.x,r.yMax-31,r.width,25),_heroLabels[heroIdx],18,selected?_colGold:_colSunWhite,TextAnchor.MiddleCenter);
            return GUI.Button(r,GUIContent.none,GUIStyle.none);
        }

        private void DrawLeftColumn(Rect area, bool compactH)
        {
            DrawBorderedBox(area, _colPanelBg, new Color(1.00f, 0.84f, 0.36f, 0.45f), 1f);
            float pad = compactH ? 10f : 14f;
            float w = area.width - pad * 2f;
            float y = area.y + (compactH ? 8f : 10f);

            if (!coopManager.IsInRoom)
            {
                GUI.Label(new Rect(area.x + pad, y, w, 18f), "CREAR UNA SALA", _sectionHeaderStyle);
                y += 20f;

                GUI.Label(new Rect(area.x + pad, y, w, 16f), "Nombre de la sala:", _mutedStyle);
                y += 17f;

                float fieldH = compactH ? 28f : 32f;
                GUI.SetNextControlName("CoopRoomName");
                _roomNameInput = GUI.TextField(new Rect(area.x + pad, y, w, fieldH), _roomNameInput, 26, _inputStyle);
                y += fieldH + (compactH ? 7f : 9f);

                float createH = compactH ? 34f : 38f;
                string createLabel = coopManager.IsBusy ? "CONECTANDO..." : "CREAR SALA";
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
                        "Pasa el código de la sala a tus amigos. Cuando estéis dentro, elegid héroe y pulsad Empezar.\n\nCada jugador añade otra tanda de enemigos.",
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
            GUI.Label(new Rect(area.x + pad, y + 2f, w - 118f, 22f), "SALAS ABIERTAS", _sectionHeaderStyle);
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
                    _joinTab = false;
                    _joinCodeInput = msg;
                    SetFeedback($"Estás en la sala {msg}. Elige a tu héroe y pulsa Empezar.", _colEmerald);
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
