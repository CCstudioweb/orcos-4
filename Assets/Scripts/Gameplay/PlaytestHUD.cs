using System.Collections.Generic;
using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Orcos4.Gameplay
{
    /// <summary>Combat HUD, party status, placement feedback and match results.</summary>
    public class PlaytestHUD : MonoBehaviour
    {
        [Header("References")]
        public HeroSquadSwitcher squadSwitcher;
        public ThirdPersonOrbitCamera orbitCamera;
        public SalouWaveManager waveManager;
        public TrapPlacerController trapPlacer;
        public SalouCoopManager coopManager;
        public SalouCoopLobbyUI coopLobbyUI;
        public SalouAudioSettings audioSettings;

        // Animated 3D hero portraits (loaded from Assets/Resources/Portraits/)
        private readonly Texture2D[] _portraitsOpen = new Texture2D[5];
        private readonly Texture2D[] _portraitsBlink = new Texture2D[5];
        private float _blinkCycleTimer = 2.6f;
        private float _blinkClosedRemaining;

        private readonly Color _colTurquoise = new Color(0.00f, 0.71f, 0.85f, 1f);
        private readonly Color _colCyanPrice = new Color(0.28f, 0.79f, 0.89f, 1f);
        private readonly Color _colRiftBlue = new Color(0.18f, 0.66f, 1.00f, 1f);
        private readonly Color _colCoral = new Color(0.93f, 0.29f, 0.23f, 1f);
        private readonly Color _colEmber = new Color(1.00f, 0.48f, 0.20f, 1f);
        private readonly Color _colNavyGlass = new Color(0.02f, 0.08f, 0.14f, 0.85f);
        private readonly Color _colNavyDeep = new Color(0.02f, 0.07f, 0.13f, 0.94f);
        private readonly Color _colGold = new Color(1.00f, 0.82f, 0.40f, 1f);
        private readonly Color _colEmerald = new Color(0.20f, 0.88f, 0.50f, 1f);
        private readonly Color _colSunWhite = new Color(0.98f, 0.99f, 1.00f, 1f);
        private readonly Color _colSoftCyan = new Color(0.65f, 0.85f, 0.94f, 1f);

        // Procedural UI Textures (all created in Awake, destroyed in OnDestroy)
        private Texture2D _whiteTex;
        private Texture2D _roundedCardTex;
        private Texture2D _roundedBorderTex;
        private Texture2D _circleTex;
        private Texture2D _circleRingTex;
        private Texture2D _riftOrbTex;
        private Texture2D _chevronFillTex;
        private Texture2D _chevronFrameTex;

        private Texture2D _iconCigaretteTex;
        private Texture2D _iconSwordTex;
        private Texture2D _iconStaffTex;
        private Texture2D _iconNavajillaTex;
        private Texture2D _iconRifleTex;
        private Texture2D _iconBarricadeTex;
        private Texture2D _iconSpikesTex;
        private Texture2D _iconSpringTex;
        private Texture2D _iconTarTex;

        private GUIStyle _cardBoxStyle;
        private GUIStyle _borderBoxStyle;

        private GUIStyle _brandBoldStyle;
        private GUIStyle _brandItalicStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _bodyStyle;
        private GUIStyle _smallBoldStyle;
        private GUIStyle _microBoldStyle;
        private GUIStyle _centerBoldStyle;
        private GUIStyle _smallCenterStyle;
        private GUIStyle _microCenterStyle;
        private GUIStyle _bigOrbNumberStyle;
        private GUIStyle _waveHeaderStyle;
        private GUIStyle _waveBigNumberStyle;
        private GUIStyle _goldBigStyle;
        private GUIStyle _portraitInitialsStyle;
        private GUIStyle _bannerBigStyle;
        private bool _stylesReady;

        private bool _showControls;
        private int _practiceSplashes;
        private int _practiceKOs;
        private float _headshotMarkerTimer;
        private float _crosshairBloom;
        private float _hitMarkerTimer;
        private bool _hitMarkerKill;

        private string _toastMessage;
        private Color _toastColor = new Color(0.00f, 0.71f, 0.85f, 1f);
        private float _toastTimer;


        private void Awake()
        {
            _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();

            _roundedCardTex = CreateRoundedRectTexture(64, 10, true, false);
            _roundedBorderTex = CreateRoundedRectTexture(64, 10, false, true);
            _circleTex = CreateCircleTexture(64, false);
            _circleRingTex = CreateCircleTexture(64, true);
            _riftOrbTex = CreateRiftVortexOrbTexture(96);
            _chevronFillTex = CreateChevronBarTexture(192, 26, false);
            _chevronFrameTex = CreateChevronBarTexture(192, 26, true);

            _iconCigaretteTex = CreateCigaretteIconTexture(32);
            _iconSwordTex = CreateSwordIconTexture(32);
            _iconStaffTex = CreateStaffIconTexture(32);
            _iconNavajillaTex = CreateNavajillaIconTexture(32);
            _iconRifleTex = CreateRifleIconTexture(32);
            _iconBarricadeTex = CreateBarricadeIconTexture(32);
            _iconSpikesTex = CreateSpikesIconTexture(32);
            _iconSpringTex = CreateSpringIconTexture(32);
            _iconTarTex = CreateTarIconTexture(32);
        }

        private void Start()
        {
            if (squadSwitcher == null) squadSwitcher = FindAnyObjectByType<HeroSquadSwitcher>();
            if (orbitCamera == null && Camera.main != null) orbitCamera = Camera.main.GetComponent<ThirdPersonOrbitCamera>();
            if (waveManager == null) waveManager = FindAnyObjectByType<SalouWaveManager>();
            if (trapPlacer == null) trapPlacer = FindAnyObjectByType<TrapPlacerController>();
            if (coopManager == null) coopManager = FindAnyObjectByType<SalouCoopManager>();
            if (coopLobbyUI == null) coopLobbyUI = FindAnyObjectByType<SalouCoopLobbyUI>();
            if (audioSettings == null) audioSettings = FindAnyObjectByType<SalouAudioSettings>();

            for (int i = 0; i < 5; i++)
            {
                _portraitsOpen[i] = Resources.Load<Texture2D>($"Portraits/Portrait_{i}_Open");
                _portraitsBlink[i] = Resources.Load<Texture2D>($"Portraits/Portrait_{i}_Blink");
            }

            _showControls = false;

            InitFeedback();
        }

        private void OnDestroy()
        {
            if (_whiteTex != null) Destroy(_whiteTex);
            if (_roundedCardTex != null) Destroy(_roundedCardTex);
            if (_roundedBorderTex != null) Destroy(_roundedBorderTex);
            if (_circleTex != null) Destroy(_circleTex);
            if (_circleRingTex != null) Destroy(_circleRingTex);
            if (_riftOrbTex != null) Destroy(_riftOrbTex);
            if (_chevronFillTex != null) Destroy(_chevronFillTex);
            if (_chevronFrameTex != null) Destroy(_chevronFrameTex);
            if (_iconCigaretteTex != null) Destroy(_iconCigaretteTex);
            if (_iconSwordTex != null) Destroy(_iconSwordTex);
            if (_iconStaffTex != null) Destroy(_iconStaffTex);
            if (_iconNavajillaTex != null) Destroy(_iconNavajillaTex);
            if (_iconRifleTex != null) Destroy(_iconRifleTex);
            if (_iconBarricadeTex != null) Destroy(_iconBarricadeTex);
            if (_iconSpikesTex != null) Destroy(_iconSpikesTex);
            if (_iconSpringTex != null) Destroy(_iconSpringTex);
            if (_iconTarTex != null) Destroy(_iconTarTex);
        }

        private struct DamagePopup
        {
            public Vector3 WorldPos;
            public string Text;
            public Color Color;
            public float Age;
            public float Lifetime;
            public bool IsBig;
            public EnemyAgent Target;
            public float Damage;
            public bool IsBurn;
        }

        private readonly List<DamagePopup> _damagePopups = new List<DamagePopup>(32);

        public void NotifyHitMarker(bool isKill)
        {
            // A second target in the same area attack must not erase a KO marker.
            if (!isKill && _hitMarkerKill && _hitMarkerTimer > 0.10f) return;
            _hitMarkerTimer = isKill ? 0.28f : 0.16f;
            _hitMarkerKill = isKill;
            if (squadSwitcher && squadSwitcher.ActiveCombat) squadSwitcher.ActiveCombat.ConfirmHit(isKill);
        }

        public void NotifyHeadshotMarker(bool isKill)
        {
            NotifyHitMarker(isKill);
            _headshotMarkerTimer = isKill ? 0.34f : 0.22f;
        }

        /// <summary>Opens the reticle after a shot; decays back to rest in Update.</summary>
        public void NotifyCrosshairBloom(float amount)
        {
            _crosshairBloom = Mathf.Clamp01(_crosshairBloom + Mathf.Max(0f, amount));
        }

        public void SpawnDamagePopup(Vector3 worldPos, float damage, bool isKill, bool isBurn, EnemyAgent target = null)
        {
            if (damage < 0.5f && !isKill) return;
            // Group fast channel ticks per target, without pooling different enemies' hits.
            if (target != null)
            {
                for (int i = _damagePopups.Count - 1; i >= 0; i--)
                {
                    DamagePopup p = _damagePopups[i];
                    if (p.Target != target || p.IsBurn != isBurn || p.Age > 0.31f) continue;
                    p.Damage += damage;
                    p.Text = Mathf.RoundToInt(p.Damage).ToString() + (isKill ? "! KO" : "");
                    p.IsBig = isKill || p.Damage >= 45f;
                    if (isKill)
                    {
                        p.Color = _colCoral;
                        p.Lifetime = p.Age + 0.85f;
                    }
                    _damagePopups[i] = p;
                    return;
                }
            }
            string txt = isKill ? $"{Mathf.RoundToInt(damage)}! KO" : Mathf.RoundToInt(damage).ToString();
            Color col = isKill ? _colCoral : (isBurn ? _colEmber : _colGold);
            Vector3 jitter = new Vector3(UnityEngine.Random.Range(-0.28f, 0.28f), UnityEngine.Random.Range(0f, 0.22f), UnityEngine.Random.Range(-0.28f, 0.28f));
            _damagePopups.Add(new DamagePopup
            {
                WorldPos = worldPos + jitter,
                Target = target,
                Damage = damage,
                IsBurn = isBurn,
                Text = txt,
                Color = col,
                Age = 0f,
                Lifetime = isKill ? 0.95f : 0.68f,
                IsBig = isKill || damage >= 45f
            });
            if (_damagePopups.Count > 28) _damagePopups.RemoveAt(0);
        }

        public void RegisterEnemyKO(bool fromWater)
        {
            _practiceKOs++;
        }

        public void RegisterHarborSplash(bool countAsNewKO)
        {
            _practiceSplashes++;
            if (countAsNewKO) _practiceKOs++;
            ShowToast("¡AL MAR! SPLASH KO", _colTurquoise);
        }

        public void ShowToast(string message, Color color, float duration = 2.1f)
        {
            _toastMessage = message;
            _toastColor = color;
            _toastTimer = duration;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_hitMarkerTimer > 0f) _hitMarkerTimer = Mathf.Max(0f, _hitMarkerTimer - dt);
            if (_toastTimer > 0f) _toastTimer = Mathf.Max(0f, _toastTimer - dt);
            if (_headshotMarkerTimer > 0f) _headshotMarkerTimer = Mathf.Max(0f, _headshotMarkerTimer - dt);
            if (_crosshairBloom > 0f) _crosshairBloom = Mathf.Max(0f, _crosshairBloom - dt * 2.4f);

            // Living portrait blink cycle (~3.2 - 4.8s open, 0.13s blink closed)
            if (_blinkClosedRemaining > 0f)
            {
                _blinkClosedRemaining = Mathf.Max(0f, _blinkClosedRemaining - dt);
            }
            else
            {
                _blinkCycleTimer -= dt;
                if (_blinkCycleTimer <= 0f)
                {
                    _blinkClosedRemaining = 0.13f;
                    _blinkCycleTimer = UnityEngine.Random.Range(3.1f, 4.7f);
                }
            }

            for (int i = _damagePopups.Count - 1; i >= 0; i--)
            {
                var p = _damagePopups[i];
                p.Age += dt;
                p.WorldPos += Vector3.up * (1.35f * dt);
                if (p.Age >= p.Lifetime) _damagePopups.RemoveAt(i);
                else _damagePopups[i] = p;
            }

            MatchFeedback();
            if (coopManager && coopManager.IsLobbyOpen) return;
            var kb=Keyboard.current;
            if (kb==null) return;
            if (_endVisible)
            {
                if (kb.rKey.wasPressedThisFrame && !_rankTyping) Restart();
            }
            else if (kb.hKey.wasPressedThisFrame) _showControls=!_showControls;
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            _cardBoxStyle = new GUIStyle
            {
                normal = { background = _roundedCardTex },
                border = new RectOffset(12, 12, 12, 12)
            };

            _borderBoxStyle = new GUIStyle
            {
                normal = { background = _roundedBorderTex },
                border = new RectOffset(12, 12, 12, 12)
            };

            _brandBoldStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { textColor = _colSunWhite }
            };

            _brandItalicStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.BoldAndItalic,
                normal = { textColor = _colGold }
            };

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                normal = { textColor = _colSunWhite }
            };

            _bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Normal,
                normal = { textColor = new Color(0.92f, 0.96f, 1.0f) }
            };

            _smallBoldStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                normal = { textColor = _colSunWhite }
            };

            _microBoldStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                normal = { textColor = _colSunWhite }
            };

            _centerBoldStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = _colSunWhite }
            };

            _smallCenterStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = _colSunWhite }
            };

            _microCenterStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = _colSunWhite }
            };

            _bigOrbNumberStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 26,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = _colSunWhite }
            };

            _waveHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight,
                normal = { textColor = _colSunWhite }
            };

            _waveBigNumberStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 30,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight,
                normal = { textColor = _colSunWhite }
            };

            _goldBigStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 26,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = _colGold }
            };

            _portraitInitialsStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 21,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = _colSunWhite }
            };

            _bannerBigStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 30,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = _colSunWhite }
            };
            var bold=Resources.Load<Font>("Type/BarlowCondensed-Bold");
            var heavy=Resources.Load<Font>("Type/BarlowCondensed-BlackItalic");
            var body=Resources.Load<Font>("Type/Barlow-SemiBold");
            void SetType(GUIStyle style,Font font,int size)
            {
                style.font=font;
                style.fontSize=size;
                style.fontStyle=FontStyle.Normal;
                style.padding=new RectOffset();
                style.normal.textColor=Color.white;
            }
            SetType(_brandBoldStyle,bold,16);
            SetType(_smallBoldStyle,bold,16);
            SetType(_smallCenterStyle,bold,16);
            SetType(_microCenterStyle,bold,13);
            SetType(_microBoldStyle,bold,13);
            SetType(_bodyStyle,body,13);
            SetType(_centerBoldStyle,body,14);
            SetType(_waveHeaderStyle,bold,14);
            SetType(_bigOrbNumberStyle,heavy,32);
            SetType(_waveBigNumberStyle,heavy,29);
            SetType(_goldBigStyle,bold,24);
            SetType(_bannerBigStyle,heavy,44);
            _statStyle=new GUIStyle(_centerBoldStyle){alignment=TextAnchor.MiddleCenter};
            _phaseStyle=new GUIStyle(_smallCenterStyle){fontSize=17,alignment=TextAnchor.MiddleCenter,wordWrap=false};
        }

        private MobileTouchControls _mobile;
        private bool Touch => _mobile && _mobile.IsTouchModeActive;
        private HeroVitals _vitals;
        private bool _endVisible;
        private AudioSource _cues;
        private AudioClip _tick, _begin, _victory, _defeat;
        private int _lastCount;
        private int _lastRift;
        private float _damagedUntil;
        private MatchState _lastState;
        private float _width, _height;
        private PracticeEnemyDummy[] _dummies;
        private ThirdPersonOrbitCamera _aimCamera;
        private readonly List<Rect> _visibleHealthBars = new List<Rect>(32);
        private readonly string[] _trapKeys = { "6", "7", "8", "9" };
        private readonly string[] _trapNames = { "Barricada", "Pinchos", "Muelle", "Alquitrán" };
        private readonly int[] _prices = { 70, 100, 200, 80 };
        private Texture2D[] _trapIcons;
        private GUIStyle _phaseStyle, _statStyle;

        private void InitFeedback()
        {
            _mobile = FindAnyObjectByType<MobileTouchControls>();
            _dummies = FindObjectsByType<PracticeEnemyDummy>();
            _trapIcons = new[] { _iconBarricadeTex, _iconSpikesTex, _iconSpringTex, _iconTarTex };
            _cues = gameObject.AddComponent<AudioSource>();
            _cues.playOnAwake = false;
            _cues.spatialBlend = 0f;
            _tick = Resources.Load<AudioClip>("Audio/SFX_Countdown");
            _begin = Resources.Load<AudioClip>("Audio/SFX_Wave");
            _victory = Resources.Load<AudioClip>("Audio/SFX_Victory");
            _defeat = Resources.Load<AudioClip>("Audio/SFX_Defeat");
        }

        private void PlayCue(AudioClip clip, float gain)
        {
            if (clip && _cues) _cues.PlayOneShot(clip, gain * (audioSettings ? audioSettings.EffectiveSfxVolume : 1f));
        }

        private void SetEndVisible(bool value)
        {
            if (_endVisible==value) return;
            _endVisible=value;
            _rankNameReady=false;
            _endShowsRanking=false;
            _rankTyping=false;
            if (coopManager) coopManager.HudCapturesInput=value;
            bool lockPointer = !value && (!coopManager || !coopManager.IsLobbyOpen);
            if (orbitCamera) orbitCamera.SetCursorLocked(lockPointer);
            else { Cursor.visible=!lockPointer; Cursor.lockState=lockPointer ? CursorLockMode.Locked : CursorLockMode.None; }
            _damagePopups.Clear();
            _toastTimer=0;
            _showControls=false;
        }

        private void OnDisable() => SetEndVisible(false);

        private void MatchFeedback()
        {
            if (!waveManager) return;
            bool playing = waveManager.MatchStarted;
            var state=waveManager.State;
            int seconds=waveManager.IsPrepCountdownActive ? Mathf.CeilToInt(waveManager.PrepTimeRemaining) : 0;
            if (playing && (!coopManager || !coopManager.IsLobbyOpen))
            {
                if (state!=_lastState)
                {
                    if (state==MatchState.WaveActive) PlayCue(_begin,.21f);
                    if (state==MatchState.Defeat) PlayCue(_defeat,.29f);
                    if (state==MatchState.Victory) PlayCue(_victory,.29f);
                }
                if (seconds!=_lastCount && seconds is >=1 and <=3) PlayCue(_tick,.13f);
                if (waveManager.RiftHealth<_lastRift) _damagedUntil=Time.time+.72f;
            }
            _lastState=state;
            _lastCount=seconds;
            _lastRift=waveManager.RiftHealth;
            SetEndVisible(playing && waveManager.MatchOver && (!coopManager || !coopManager.IsLobbyOpen));
        }

        private void Restart()
        {
            if (!waveManager || (coopManager && coopManager.IsRemoteClient)) return;
            SetEndVisible(false);
            _practiceKOs=_practiceSplashes=0;
            waveManager.RestartMatch();
        }

        private void Menu()
        {
            if (!coopLobbyUI) return;
            if (coopManager && coopManager.IsInRoom) coopManager.LeaveRoom();
            coopLobbyUI.ReturnToSelection();
            SetEndVisible(false);
            _practiceKOs=_practiceSplashes=0;
        }

        private static float ScaleFor(Rect safe)
        {
            float scale = Mathf.Min(safe.width/1180f, safe.height/704f);
            return Mathf.Min(Mathf.Max(.87f,scale),Mathf.Min(safe.width/680f,safe.height/405f));
        }

        public static bool OverMenuButton(Vector2 pointer)
        {
            var safe=Screen.safeArea;
            float scale=ScaleFor(safe);
            float top=(safe.yMax-pointer.y)/scale;
            return (safe.xMax-pointer.x)/scale<332f && top>58 && top<99;
        }

        private void OnGUI()
        {
            if (coopManager && (coopManager.IsLobbyOpen || coopManager.CinematicCapturesInput)) return;
            GUI.depth=0;
            EnsureStyles();
            bool draw=Event.current.type==EventType.Repaint;
            if (draw && !_endVisible)
            {
                // Screen projections stay in physical pixels, including letterboxed views.
                if (!_aimCamera && Camera.main) _aimCamera = Camera.main.GetComponent<ThirdPersonOrbitCamera>();
                DrawEnemyHealthBars();
                DrawClosestEnemyIndicator();
                DrawCrosshair();
                DrawVitalsOverlay();
            }
            var prev=GUI.matrix;
            Rect safe=Screen.safeArea;
            if (safe.width<=0 || safe.height<=0) safe=new Rect(0,0,Screen.width,Screen.height);
            float scale=ScaleFor(safe);
            _width=safe.width/scale;
            _height=safe.height/scale;
            if (_endVisible && draw) DrawRect(new Rect(0,0,Screen.width,Screen.height),new Color(.008f,.035f,.074f,.79f));
            GUI.matrix=Matrix4x4.TRS(new Vector3(safe.x,Screen.height-safe.yMax),Quaternion.identity,new Vector3(scale,scale,1f));
            try
            {
                if (_endVisible) { DrawEndMatchOverlay(waveManager.State==MatchState.Victory); return; }
                if (draw)
                {
                    DrawTopLeftPortraitAndControls();
                    DrawTopCenterRiftOrb();
                    DrawBossHealthBar();
                    DrawTopRightWaveBox();
                    DrawBottomLeftGoldAndSkills();
                    DrawHotbar();
                    DrawSellPrompt();
                    DrawToast();
                }
                if (!Touch) DrawQuickBar();
                else if (DrawInteractivePill(new Rect(_width-14f-78f,63,78,30),"II  PAUSA",_colGold,false))
                    coopLobbyUI?.OpenPause();
            }
            finally { GUI.matrix=prev; }
        }

        private void DrawTopLeftPortraitAndControls()
        {
            var loco = squadSwitcher != null ? squadSwitcher.ActiveLocomotion : null;
            var combat = squadSwitcher != null ? squadSwitcher.ActiveCombat : null;
            var weapon = combat != null ? combat.ActiveWeapon : null;

            string heroName = loco != null ? loco.heroName : "Héroe";
            string shortHeroName = GetFirstNameUpper(heroName);
            string initials = GetHeroInitials(heroName);
            int heroIdx = squadSwitcher != null ? squadSwitcher.ActiveHeroIndex : 0;

            Color aura=heroIdx switch {
                0 => new Color(.18f,.52f,.85f), 1 => new Color(.18f,.62f,.34f),
                2 => new Color(.76f,.44f,.16f), 3 => new Color(.86f,.24f,.16f),
                _ => new Color(.92f,.48f,.10f)
            };

            Rect medallion = new Rect(14f, 12f, 68f, 68f);
            DrawCircleRing(new Rect(medallion.x - 2f, medallion.y - 2f, medallion.width + 4f, medallion.height + 4f), _colTurquoise);
            DrawCircle(medallion, _colNavyDeep);
            DrawCircle(new Rect(medallion.x + 3f, medallion.y + 3f, medallion.width - 6f, medallion.height - 6f), aura * 0.78f);

            int clampedIdx = Mathf.Clamp(heroIdx, 0, 4);
            Texture2D portraitTex = (_blinkClosedRemaining > 0f && _portraitsBlink[clampedIdx] != null)
                ? _portraitsBlink[clampedIdx]
                : _portraitsOpen[clampedIdx];

            if (portraitTex != null)
            {
                float breathe = Mathf.Sin(Time.time * 2.5f);
                float pad = 4.0f - breathe * 0.55f;
                float bobY = breathe * 1.0f;
                Rect pRect = new Rect(medallion.x + pad, medallion.y + pad + bobY, medallion.width - pad * 2f, medallion.height - pad * 2f);
                Color prevC = GUI.color;
                GUI.color = Color.white;
                GUI.DrawTexture(pRect, portraitTex, ScaleMode.ScaleToFit, true);
                GUI.color = prevC;
            }
            else
            {
                DrawShadowedLabel(new Rect(medallion.x, medallion.y + 12f, medallion.width, 32f), initials, _portraitInitialsStyle, _colSunWhite);
            }

            DrawCircleRing(medallion, _colGold);

            // Pointed Chevron HP Bar (Coral-Red, top) & Mana Bar (Electric Turquoise, below) extending right from portrait!
            float barX = medallion.xMax - 4f;
            float maxBarW = Mathf.Clamp(_width * 0.20f, 152f, 198f);
            Rect hpRect = new Rect(barX, 20f, maxBarW, 21f);
            if (!_vitals && squadSwitcher) _vitals = squadSwitcher.GetComponent<HeroVitals>();
            if (_vitals)
            {
                float hpFrac = _vitals.HealthNormalized;
                Color hpCol = hpFrac > .5f ? new Color(.30f,.86f,.42f) : hpFrac > .25f ? new Color(1f,.72f,.22f) : _colCoral;
                if (_vitals.DamageFlash > .55f) hpCol = Color.Lerp(hpCol, Color.white, (_vitals.DamageFlash - .55f) * 1.6f);
                string hpLabel = _vitals.IsDown ? $"{shortHeroName}  ·  K.O." : $"{shortHeroName}  {Mathf.CeilToInt(_vitals.Health)}/{Mathf.RoundToInt(_vitals.MaxHealth)}";
                DrawChevronBar(hpRect, hpFrac, hpCol, hpLabel);
            }
            else DrawChevronBar(hpRect, 1f, new Color(.06f,.19f,.29f), shortHeroName);

            float manaFrac = combat != null ? combat.ManaNormalized : 1f;
            int curMana = combat != null ? Mathf.RoundToInt(combat.CurrentMana) : 100;
            int maxMana = combat != null ? Mathf.RoundToInt(combat.MaxMana) : 100;
            bool blowing = weapon != null && weapon.IsSecondaryChanneling;
            Rect manaRect = new Rect(barX, 45f, maxBarW - 22f, 19f);
            Color manaCol = blowing ? new Color(0.28f, 0.94f, 1.0f, 1f) : _colTurquoise;
            DrawChevronBar(manaRect, manaFrac, manaCol, blowing ? $"MANÁ {curMana} · FUEGO" : $"MANÁ {curMana}/{maxMana}");

            // Active Hero Passive Badge neatly tucked below the chevron Mana bar (1 crisp line, never overlaps Co-Op pills)
            string passiveName = combat != null ? combat.ActiveHeroPassiveName : null;
            if (!string.IsNullOrWhiteSpace(passiveName))
            {
                string passiveLabel = $"{passiveName.Trim()}";
                float maxPassiveW = Mathf.Max(140f, _width * 0.40f - (barX + 4f));
                float passiveW = Mathf.Clamp(passiveLabel.Length * 6.5f + 18f, 140f, Mathf.Min(232f, maxPassiveW));
                Rect passiveRect = new Rect(barX + 4f, 67f, passiveW, 17f);
                DrawRoundedPanel(passiveRect, new Color(0.02f, 0.08f, 0.14f, 0.80f), new Color(_colGold.r, _colGold.g, _colGold.b, 0.65f));
                DrawShadowedLabel(new Rect(passiveRect.x + 7f, passiveRect.y, passiveRect.width - 12f, passiveRect.height), passiveLabel, _microBoldStyle, _colGold);
            }

            float nextY = 89f;
            bool drewCoopFriends = false;
            if (coopManager != null && coopManager.IsInRoom && coopManager.RoomPlayers != null && coopManager.RoomPlayers.Count > 1)
            {
                float px = 14f;
                for (int i = 0; i < coopManager.RoomPlayers.Count; i++)
                {
                    CoopPlayerState p = coopManager.RoomPlayers[i];
                    if (p == null || p.playerId == coopManager.PlayerId) continue;

                    string mateName = string.IsNullOrWhiteSpace(p.name) ? $"Jug.{p.slotIndex + 1}" : p.name.Trim();
                    if (mateName.Length > 10) mateName = mateName.Substring(0, 10);
                    float pillW = Mathf.Clamp(34f + mateName.Length * 7.2f, 76f, 114f);
                    if (px + pillW > _width * 0.42f) break;

                    Rect matePill = new Rect(px, nextY, pillW, 26f);
                    DrawRoundedPanel(matePill, _colNavyGlass, new Color(_colTurquoise.r, _colTurquoise.g, _colTurquoise.b, 0.72f));

                    Rect miniAva = new Rect(matePill.x + 3f, matePill.y + 3f, 20f, 20f);
                    DrawCircle(miniAva, _colNavyDeep);
                    int mHero = Mathf.Clamp(p.heroIndex, 0, 4);
                    Texture2D mTex = _portraitsOpen[mHero];
                    if (mTex != null)
                    {
                        Color prev = GUI.color;
                        GUI.color = Color.white;
                        GUI.DrawTexture(new Rect(miniAva.x + 1f, miniAva.y + 1f, miniAva.width - 2f, miniAva.height - 2f), mTex, ScaleMode.ScaleToFit, true);
                        GUI.color = prev;
                    }
                    DrawCircleRing(miniAva, _colGold);

                    DrawShadowedLabel(new Rect(miniAva.xMax + 5f, matePill.y + 4f, matePill.width - 28f, 18f), mateName, _microBoldStyle, _colSunWhite);
                    px += pillW + 6f;
                    drewCoopFriends = true;
                }
                if (drewCoopFriends) nextY += 31f;
            }

            // Compact Kills / Splashes badge cleanly tucked underneath (never clutters viewport!)
            int kills = (waveManager != null ? waveManager.TotalKills : 0) + _practiceKOs;
            int splashes = (waveManager != null ? waveManager.HarborSplashes : 0) + _practiceSplashes;
            if (kills > 0 || splashes > 0)
            {
                Rect scorePill = new Rect(14f, nextY, 168f, 20f);
                DrawRoundedPanel(scorePill, new Color(0.02f, 0.08f, 0.14f, 0.72f), new Color(_colGold.r, _colGold.g, _colGold.b, 0.50f));
                DrawShadowedLabel(scorePill, $"BAJAS  {kills}    /    AL MAR  {splashes}", _microCenterStyle, _colGold);
                nextY += 25f;
            }

            if (_showControls)
            {
                Rect panel = new Rect(14f, nextY + 2f, 284f, 215f);
                DrawRoundedPanel(panel, _colNavyGlass, _colTurquoise);
                DrawRect(new Rect(panel.x + 10f, panel.y + 1f, 84f, 3f), _colCoral);
                DrawRect(new Rect(panel.x + 94f, panel.y + 1f, panel.width - 104f, 3f), _colTurquoise);

                DrawShadowedLabel(new Rect(panel.x + 10f, panel.y + 6f, 96f, 18f), "ORCOS 4", _brandBoldStyle, _colCoral);
                DrawShadowedLabel(new Rect(panel.x + 114f, panel.y + 6f, 144f, 18f), "CONTROLES [H]", _brandBoldStyle, _colTurquoise);

                string lines =
                    "WASD    Mover     ·     Espacio    Saltar\n" +
                    "Mayús    Correr    ·    Ctrl / C    Esquivar\n" +
                    "Clic izquierdo    Ataque básico\n" +
                    "Clic derecho    Especial    ·    Mantén el piti\n" +
                    "E / Q / rueda    Cambiar de arma\n" +
                    "1 a 5    Cambiar de héroe\n" +
                    "6 a 9 / B    Trampas     ·     V    Girar\n" +
                    "X    Vender     ·     G    Iniciar oleada\n" +
                    "L    Menú     ·     O    Opciones\n" +
                    "Tab    Cursor     ·     M    Controles táctiles";
                DrawShadowedLabel(new Rect(panel.x + 10f, panel.y + 26f, panel.width - 18f, panel.height - 32f), lines, _bodyStyle, new Color(0.92f, 0.97f, 1.0f));
            }
        }


        private void DrawTopCenterRiftOrb()
        {
            int riftHp = waveManager != null ? waveManager.RiftHealth : 20;
            int maxRift = waveManager != null ? waveManager.MaxRiftHealth : 20;
            float frac = maxRift > 0 ? Mathf.Clamp01(riftHp / (float)maxRift) : 0f;

            float orbSize = 66f;
            Rect orbRect = new Rect((_width - orbSize) * 0.5f, 8f, orbSize, orbSize);

            float damage = Mathf.Clamp01((_damagedUntil-Time.time)/.72f);
            float pulse = .945f+Mathf.Sin(Time.time*(frac<.35f ? 8f : 3.6f))*.055f;
            Color orbTint = frac > .35f ? Color.Lerp(_colRiftBlue,_colCoral,damage) : _colCoral;
            Color prev = GUI.color;
            GUI.color = new Color(orbTint.r, orbTint.g, orbTint.b, pulse);
            if (_riftOrbTex != null) GUI.DrawTexture(orbRect, _riftOrbTex);
            GUI.color = prev;
            DrawCircleRing(new Rect(orbRect.x + 4f, orbRect.y + 4f, orbRect.width - 8f, orbRect.height - 8f), Color.Lerp(new Color(.88f,.97f,1f,.92f),_colCoral,damage));

            DrawShadowedLabel(new Rect(orbRect.x, orbRect.y + 11f, orbRect.width, 40f), riftHp.ToString(), _bigOrbNumberStyle, _colSunWhite);
            DrawShadowedLabel(new Rect(orbRect.x - 28f, orbRect.yMax - 4f, orbRect.width + 56f, 16f), "FISURA", _microCenterStyle, new Color(0.84f, 0.96f, 1.0f));

            if (!waveManager || waveManager.State != MatchState.Prep) return;
            int seconds=Mathf.CeilToInt(waveManager.PrepTimeRemaining);
            bool countdown=waveManager.IsPrepCountdownActive;
            bool fast=countdown && seconds<=3;
            string lane=waveManager.CurrentWave==1?"DORIMAR":"DORIMAR Y JET SKI";
            string hint=Touch ? "Toca Empezar" : "[G]   Empezar";
            if (waveManager.HasLocalVotedReady) hint="Listo";
            string title=countdown
                ? fast ? $"OLEADA {waveManager.CurrentWave}    /    {seconds} s"
                    : $"{waveManager.ReadyPlayersCount}/{waveManager.ActiveTeamSize} LISTOS    ·    {seconds} s    /    {hint}"
                : $"{(waveManager.CurrentWave==1?"ENTRADA":"ENTRADAS")}    ·    {lane}    /    {hint}";
            Color accent=fast?_colEmber:countdown?_colGold:_colSoftCyan;
            _phaseStyle.fontSize=fast?21:17;
            float w=Mathf.Min(_width-24, _phaseStyle.CalcSize(new GUIContent(title)).x+46);
            Rect r=new Rect((_width-w)*.5f,91,w,34);
            DrawRoundedPanel(r,_colNavyDeep,accent);
            DrawShadowedLabel(r,title,_phaseStyle,accent);
        }

        private bool HasActiveBoss()
        {
            return waveManager != null && waveManager.ActiveBoss != null && !waveManager.ActiveBoss.IsDead;
        }

        private void DrawBossHealthBar()
        {
            if (!HasActiveBoss()) return;

            EnemyAgent boss = waveManager.ActiveBoss;
            float barBoxW = Mathf.Min(432f, _width - 36f);
            float barBoxH = 44f;
            float boxX = (_width - barBoxW) * 0.5f;
            float boxY = 94f;
            Rect bossBox = new Rect(boxX, boxY, barBoxW, barBoxH);

            DrawRoundedPanel(bossBox, _colNavyDeep, _colGold);
            DrawRect(new Rect(bossBox.x + 12f, bossBox.y + 1f, bossBox.width - 24f, 2.5f), _colCoral);

            string bossTitle = SalouWaveManager.BossTitle.ToUpperInvariant();

            DrawShadowedLabel(new Rect(bossBox.x + 10f, bossBox.y + 4f, bossBox.width - 20f, 16f), bossTitle, _smallCenterStyle, _colGold);

            Rect track = new Rect(bossBox.x + 10f, bossBox.y + 22f, bossBox.width - 20f, 16f);
            DrawRect(track, new Color(0.16f, 0.03f, 0.05f, 0.96f));

            float frac = Mathf.Clamp01(boss.HealthNormalized);
            float fillW = Mathf.Max(0f, (track.width - 2f) * frac);
            if (fillW > 1f)
            {
                bool enraged = frac <= 0.50f;
                float pulse = enraged ? (0.88f + Mathf.Sin(Time.time * 7.5f) * 0.12f) : 1f;
                Color crimson = boss.IsBurning
                    ? Color.Lerp(new Color(0.86f, 0.16f, 0.14f, 1f), _colEmber, 0.45f)
                    : new Color(0.84f * pulse, 0.13f, 0.17f, 1f);
                DrawRect(new Rect(track.x + 1f, track.y + 1f, fillW, track.height - 2f), crimson);
                DrawRect(new Rect(track.x + 1f, track.y + 1f, fillW, 3f), new Color(1.0f, 0.78f, 0.34f, 0.55f));
            }

            // Crisp gold inner frame around the boss health bar track
            Color goldEdge = new Color(_colGold.r, _colGold.g, _colGold.b, 0.85f);
            DrawRect(new Rect(track.x, track.y, track.width, 1f), goldEdge);
            DrawRect(new Rect(track.x, track.yMax - 1f, track.width, 1f), goldEdge);
            DrawRect(new Rect(track.x, track.y, 1f, track.height), goldEdge);
            DrawRect(new Rect(track.xMax - 1f, track.y, 1f, track.height), goldEdge);

            int curHp = Mathf.CeilToInt(Mathf.Max(0f, boss.Health));
            int maxHp = Mathf.CeilToInt(Mathf.Max(1f, boss.MaxHealth));
            DrawShadowedLabel(track, $"{curHp:N0} / {maxHp:N0}", _microCenterStyle, _colSunWhite);
        }


        private void DrawTopRightWaveBox()
        {
            int wave = waveManager != null ? waveManager.CurrentWave : 1;
            int maxWaves = waveManager != null ? waveManager.TotalWaves : 5;
            int enemies = waveManager != null ? waveManager.EnemiesRemaining : 0;
            bool preparing=waveManager && waveManager.State==MatchState.Prep;

            float rightPad = 14f;
            float boxW = 182f;
            float boxH = 44f;
            Rect box = new Rect(_width - boxW - rightPad, 12f, boxW, boxH);

            DrawRoundedPanel(box, _colNavyGlass, _colGold);

            // Left stacked metadata: OLEADA / ENEMIGOS: N
            DrawShadowedLabel(new Rect(box.x + 8f, box.y + 6f, 96f, 15f), "OLEADA", _waveHeaderStyle, _colSoftCyan);
            DrawShadowedLabel(new Rect(box.x + 8f, box.y + 21f, 96f, 16f), preparing ? "PREPARACIÓN" : $"ENEMIGOS  {enemies}", _waveHeaderStyle, enemies > 0 ? _colCoral : _colSunWhite);

            // Right bold gold wave counter ("2/5")
            _waveBigNumberStyle.fontSize = 29;
            DrawShadowedLabel(new Rect(box.xMax - 74f, box.y + 4f, 64f, 36f), $"{wave}/{maxWaves}", _waveBigNumberStyle, _colGold);
        }

        private void DrawQuickBar()
        {
            float right=_width-14f;
            if (DrawInteractivePill(new Rect(right-314,63,72,26),"PAUSA  P",_colGold,false))
                coopLobbyUI?.OpenPause();
            if (DrawInteractivePill(new Rect(right-236,63,93,26),"OPCIONES  O",_colTurquoise,false))
                coopLobbyUI?.OpenOptionsFromGame();
            if (DrawInteractivePill(new Rect(right-137,63,71,26),"MENÚ  L",_colTurquoise,false))
                coopLobbyUI?.OpenPause();
            if (DrawInteractivePill(new Rect(right-60,63,60,26),"AYUDA  H",_colTurquoise,_showControls))
                _showControls=!_showControls;
        }

        private bool DrawInteractivePill(Rect rect, string label, Color borderColor, bool highlighted)
        {
            if (Event.current.type == EventType.Repaint)
            {
                Color bg = highlighted
                    ? new Color(borderColor.r * 0.28f + 0.03f, borderColor.g * 0.28f + 0.08f, borderColor.b * 0.28f + 0.14f, 0.94f)
                    : _colNavyGlass;
                DrawRoundedPanel(rect, bg, borderColor);
                DrawShadowedLabel(rect, label, _microCenterStyle, highlighted ? _colGold : _colSunWhite);
            }
            return GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }


        private void DrawBottomLeftGoldAndSkills()
        {
            int gold = waveManager != null ? waveManager.Gold : 700;
            var loco = squadSwitcher != null ? squadSwitcher.ActiveLocomotion : null;
            var combat = squadSwitcher != null ? squadSwitcher.ActiveCombat : null;
            var weapon = combat != null ? combat.ActiveWeapon : null;

            bool compact = _width < 900;

            if (Touch)
            {
                var badge=new Rect(_width-146,62,132,27);
                DrawRoundedPanel(badge,_colNavyDeep,_colGold);
                DrawShadowedLabel(badge,$"{gold}  ORO",_smallCenterStyle,_colGold);
                return;
            }

            float goldW = compact ? 114f : 138f;
            float goldH = compact ? 38f : 44f;
            Rect goldBox = new Rect(14f, _height - goldH - 12f, goldW, goldH);
            DrawRoundedPanel(goldBox, _colNavyGlass, _colGold);

            float coinSz = compact ? 24f : 28f;
            Rect coinRect = new Rect(goldBox.x + 9f, goldBox.y + (goldH - coinSz) * 0.5f, coinSz, coinSz);
            DrawCircle(coinRect, new Color(0.76f, 0.54f, 0.10f, 1f));
            DrawCircle(new Rect(coinRect.x + 3f, coinRect.y + 3f, coinRect.width - 6f, coinRect.height - 6f), _colGold);
            DrawCircleRing(coinRect, new Color(1f, 0.96f, 0.78f, 0.95f));
            DrawShadowedLabel(coinRect, "O", _smallCenterStyle, _colNavyDeep);

            _goldBigStyle.fontSize = compact ? 19 : 23;
            DrawShadowedLabel(new Rect(coinRect.xMax + 8f, goldBox.y + 2f, goldBox.width - coinSz - 20f, goldH - 4f), gold.ToString("N0"), _goldBigStyle, _colGold);

            // Compact Dash Gauge neatly stacked above the Gold Pill (hidden on tiny screens where joystick sits!)
            if (loco != null && !compact && !Touch)
            {
                Rect dashRect = new Rect(14f, goldBox.y - 24f, 166f, 18f);
                DrawRoundedPanel(dashRect, _colNavyDeep, new Color(_colEmerald.r, _colEmerald.g, _colEmerald.b, 0.80f));
                float ready = 1f - loco.DashCooldownNormalized;
                float fillW = Mathf.Max(0f, (dashRect.width - 4f) * ready);
                if (fillW > 2f)
                {
                    DrawRect(new Rect(dashRect.x + 2f, dashRect.y + 2f, fillW, dashRect.height - 4f), _colEmerald * (ready >= 0.99f ? 0.78f : 0.42f));
                }
                string dashTxt = loco.DashCooldownRemaining > 0.05f
                    ? $"Esquivar ({loco.DashCooldownRemaining:F1}s)"
                    : "ESQUIVA LISTA   /   Ctrl o C";
                DrawShadowedLabel(new Rect(dashRect.x + 6f, dashRect.y + 1f, dashRect.width - 10f, dashRect.height), dashTxt, _microBoldStyle, _colSunWhite);

                if (weapon != null)
                {
                    bool isCig = weapon is GiantCigaretteWeapon;
                    bool isNav = weapon is NavajillaWeapon;
                    bool isRifleSkill = weapon is AssaultRifleWeapon;
                    Color skillCol = isCig ? _colEmber : isRifleSkill ? _colGold : (isNav ? new Color(0.92f, 0.96f, 1.0f, 1f) : (weapon.category == WeaponCategory.Magic ? _colTurquoise : _colGold));
                    string skillStr = isCig ? "Golpe   /   Mantén para soplar" : isNav ? "Estocada   /   Dame el móvil"
                        : isRifleSkill ? (Touch ? "Ráfaga   /   Granada" : "Ráfaga   /   Granada      R  Recargar")
                        : weapon.category==WeaponCategory.Magic ? "Proyectil   /   Descarga arcana" : "Corte   /   Torbellino";
                    DrawShadowedLabel(new Rect(14f, dashRect.y - 18f, 340f, 16f), skillStr, _microBoldStyle, skillCol);
                }
            }
        }


        private void DrawHotbar()
        {
            bool inTrapMode = trapPlacer != null && trapPlacer.IsInPlacementMode;
            int selectedTrap = trapPlacer != null ? trapPlacer.SelectedSlot : -1;
            int gold = waveManager != null ? waveManager.Gold : 700;

            WeaponBase weapon = squadSwitcher != null && squadSwitcher.ActiveCombat != null
                ? squadSwitcher.ActiveCombat.ActiveWeapon
                : null;

            bool compact = _width < 900 || Touch;
            float tileW = compact ? 54f : 68f;
            float tileH = compact ? 62f : 71f;
            float gap = compact ? 6f : 9f;
            float totalW = tileW * 5f + gap * 4f;
            float startX = (_width - totalW) * 0.5f;
            float y = _height - tileH - 12f;

            if (inTrapMode)
            {
                string actions=Touch ? "Poner  /  Girar  /  Otra" : "Clic   Colocar      V   Girar      B   Salir";
                if (selectedTrap==0) actions+=$"      ·      {trapPlacer.ActiveBarricadeCount}/{trapPlacer.MaxBarricadeCount} barricadas";
                float hintW=Mathf.Min(_width-28,_smallCenterStyle.CalcSize(new GUIContent(actions)).x+32f);
                Rect hintRect=new Rect((_width-hintW)*.5f,y-35,hintW,28f);
                DrawRoundedPanel(hintRect,_colNavyDeep,_colGold);
                DrawShadowedLabel(hintRect,actions,_smallCenterStyle,_colSunWhite);
            }

            // Tile 0: Active Weapon [E]
            bool isCigarette = weapon is GiantCigaretteWeapon;
            bool isNavajilla = weapon is NavajillaWeapon;
            var rifle = weapon as AssaultRifleWeapon;
            bool isMagic = weapon != null && weapon.category == WeaponCategory.Magic && rifle == null;
            Color wAccent = rifle != null ? new Color(1.00f, 0.80f, 0.30f, 1f) : isCigarette ? _colEmber : (isNavajilla ? new Color(0.88f, 0.94f, 1.0f, 1f) : (isMagic ? _colTurquoise : _colGold));
            Texture2D wIcon = rifle != null ? _iconRifleTex : isCigarette ? _iconCigaretteTex : (isNavajilla ? _iconNavajillaTex : (isMagic ? _iconStaffTex : _iconSwordTex));
            string wName = rifle != null ? "Gitana" : isCigarette ? "Piti" : (isNavajilla ? "Navajilla" : (isMagic ? "Bastón" : "Espada"));
            string wFooter = weapon == null ? ""
                : rifle != null ? (rifle.IsReloading ? "RECARGA" : $"{rifle.CurrentAmmo}/{rifle.MaxAmmo}")
                : (weapon.IsSecondaryChanneling ? "FUEGO"
                    : (isCigarette ? "FUEGO"
                        : (isNavajilla ? (weapon.CanSecondary ? "MÓVIL" : $"{weapon.SecondaryCooldownRemaining:F1}s")
                            : (weapon.CanSecondary ? "LISTO" : $"{weapon.SecondaryCooldownRemaining:F1}s"))));

            Rect wRect = new Rect(startX, y, tileW, tileH);
            DrawHotbarTile(wRect, Touch ? "" : "E", wIcon, wName, wFooter, !inTrapMode, true, wAccent);
            if (!inTrapMode && rifle != null)
            {
                // Ammo / reload bar under the rifle tile
                Rect meter = new Rect(wRect.x + 7f, wRect.yMax - 4f, wRect.width - 14f, 2f);
                DrawRect(meter, _colNavyDeep);
                float frac = rifle.IsReloading ? rifle.ReloadProgress : rifle.CurrentAmmo / (float)Mathf.Max(1, rifle.MaxAmmo);
                meter.width *= frac;
                bool low = !rifle.IsReloading && rifle.CurrentAmmo <= rifle.MaxAmmo / 5;
                if (meter.width > 0f) DrawRect(meter, rifle.IsReloading ? _colSoftCyan : (low ? _colCoral : wAccent));
            }
            else if (!inTrapMode && weapon != null && !weapon.CanSecondary && weapon.SecondaryCooldownRemaining > 0)
            {
                Rect meter = new Rect(wRect.x + 7f, wRect.yMax - 4f, wRect.width - 14f, 2f);
                DrawRect(meter, _colNavyDeep);
                meter.width *= 1f - weapon.SecondaryCooldownNormalized;
                if (meter.width > 0f) DrawRect(meter, wAccent);
            }

            for (int i = 0; i < 4; i++)
            {
                int cost = trapPlacer != null ? trapPlacer.GetTrapCost(i) : _prices[i];
                bool selected = inTrapMode && selectedTrap == i;
                bool canAfford = gold >= cost;

                Rect r = new Rect(startX + (i + 1) * (tileW + gap), y, tileW, tileH);
                DrawHotbarTile(r, Touch ? "" : _trapKeys[i], _trapIcons[i], _trapNames[i], cost.ToString(), selected, canAfford, _colEmber);
            }
        }

        private void DrawHotbarTile(
            Rect rect,
            string keyLabel,
            Texture2D iconTex,
            string shortTitle,
            string footerText,
            bool isActive,
            bool canAfford,
            Color accent)
        {
            Color tileBg = isActive
                ? new Color(0.25f, 0.10f, 0.04f, 0.90f)
                : (canAfford ? _colNavyGlass : new Color(0.26f, 0.07f, 0.08f, 0.84f));
            Color borderCol = isActive
                ? accent
                : (canAfford ? new Color(0.62f, 0.76f, 0.86f, 0.58f) : _colCoral);

            DrawRoundedPanel(rect, tileBg, borderCol);
            if (isActive)
            {
                DrawRect(new Rect(rect.x + 8f, rect.y + 1f, rect.width - 16f, 2.5f), accent);
            }

            // Micro key badge top-left
            DrawShadowedLabel(new Rect(rect.x + 5f, rect.y + 2f, 18f, 14f), keyLabel, _microBoldStyle, isActive ? accent : _colSoftCyan);

            // Crisp centered procedural icon
            float icSz = Mathf.Min(rect.width, rect.height) * 0.42f;
            if (iconTex != null)
            {
                Rect icRect = new Rect(rect.x + (rect.width - icSz) * 0.5f, rect.y + 7f, icSz, icSz);
                Color prev = GUI.color;
                GUI.color = canAfford ? Color.white : new Color(1f, 0.55f, 0.55f, 0.72f);
                GUI.DrawTexture(icRect, iconTex, ScaleMode.ScaleToFit, true);
                GUI.color = prev;
            }

            // Item name + cyan price neatly inside bottom of tile (zero overflow!)
            DrawShadowedLabel(new Rect(rect.x + 1f, rect.yMax - 31f, rect.width - 2f, 14f), shortTitle, _microCenterStyle, _colSunWhite);
            Color footerCol = !canAfford ? _colCoral : (isActive ? _colEmber : _colCyanPrice);
            DrawShadowedLabel(new Rect(rect.x + 1f, rect.yMax - 18f, rect.width - 2f, 14f), footerText, _microCenterStyle, footerCol);
        }

        // =====================================================================
        //  SCREEN-EDGE ENEMY INDICATOR, SELL PROMPT, TOAST & END OVERLAY
        // =====================================================================

        private void DrawClosestEnemyIndicator()
        {
            if (waveManager == null || waveManager.State != MatchState.WaveActive) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            Transform heroTf = squadSwitcher != null && squadSwitcher.ActiveHeroObject != null
                ? squadSwitcher.ActiveHeroObject.transform
                : cam.transform;

            EnemyAgent closest = waveManager.GetClosestActiveEnemy(heroTf.position, out float dist);
            if (closest == null) return;

            Vector3 worldPos = closest.transform.position + Vector3.up * 1.4f;
            Vector3 screenPos = cam.WorldToScreenPoint(worldPos);
            bool behind = screenPos.z < 0f;
            if (behind)
            {
                screenPos.x = Screen.width - screenPos.x;
                screenPos.y = Screen.height - screenPos.y;
            }

            float sx = screenPos.x;
            float sy = Screen.height - screenPos.y;
            bool onScreen = !behind && sx > 60f && sx < Screen.width - 60f && sy > 70f && sy < Screen.height - 90f;

            float padX = 88f;
            float padY = Mathf.Min(142f,Screen.height*.28f);
            float bx = Mathf.Clamp(sx, padX, Screen.width - padX);
            float by = Mathf.Clamp(sy, padY, Screen.height - padY);
            if (behind) by = Screen.height - padY;

            // Keep the indicator above distant enemies and outside the crosshair.
            if (onScreen && dist < 44f) return;
            if (onScreen) by = Mathf.Max(padY, by - 42f);
            if (Mathf.Abs(bx - Screen.width * 0.5f) < 96f && Mathf.Abs(by - Screen.height * 0.5f) < 36f)
                by = Screen.height * 0.5f - 52f;

            string arrow = bx <= padX + 4f ? "◄ " : (bx >= Screen.width - padX - 4f ? " ►" : "");
            string label = arrow == "◄ "
                ? $"◄ Horda \u00B7 {Mathf.RoundToInt(dist)} m"
                : (arrow == " ►" ? $"Horda \u00B7 {Mathf.RoundToInt(dist)} m ►" : $"▼ Horda \u00B7 {Mathf.RoundToInt(dist)} m");

            Rect badge = new Rect(bx - 74f, by - 14f, 148f, 26f);
            DrawRoundedPanel(badge, new Color(0.58f, 0.12f, 0.11f, 0.92f), _colCoral);
            DrawShadowedLabel(badge, label, _smallCenterStyle, _colSunWhite);
        }

        private void DrawSellPrompt()
        {
            if (!trapPlacer) return;
            var trap = trapPlacer.AimedSellTrap;
            bool building = trapPlacer.IsInPlacementMode;
            if (!trap && !building) return;
            string label;
            Color color;
            if (trap)
            {
                label=(Touch?"Vender":"[X]   Vender")+" "+trap.trapName+"   +"+trap.SellRefundAmount+" oro";
                color=_colGold;
            }
            else
            {
                label=trapPlacer.PlacementHint;
                if (string.IsNullOrEmpty(label)) return;
                color=trapPlacer.ValidPlacement?_colEmerald:_colCoral;
            }
            _phaseStyle.fontSize=17;
            float w=Mathf.Clamp(_phaseStyle.CalcSize(new GUIContent(label)).x+34,108,360);
            var r=new Rect((_width-w)*.5f,_height*.5f+30f,w,30f);
            DrawRoundedPanel(r,_colNavyDeep,color);
            DrawShadowedLabel(r,label,_phaseStyle,_colSunWhite);
        }

        // Red edge flash when hit, and a knock-out curtain with the respawn countdown.
        private void DrawVitalsOverlay()
        {
            if (!_vitals && squadSwitcher) _vitals = squadSwitcher.GetComponent<HeroVitals>();
            if (!_vitals) return;
            float sw=Screen.width, sh=Screen.height;
            float lowHp = _vitals.IsDown ? 0f : Mathf.Clamp01((.3f - _vitals.HealthNormalized) / .3f) * (.55f + .45f * Mathf.Sin(Time.time * 4f));
            float edge = Mathf.Max(_vitals.DamageFlash * .55f, lowHp * .35f);
            if (edge > .01f)
            {
                float t = Mathf.Min(sw, sh) * .09f;
                for (int i = 0; i < 6; i++)
                {
                    float a = edge * (1f - i / 6f) * .5f;
                    var c = new Color(.85f, .05f, .04f, a);
                    float o = i * t / 6f;
                    DrawRect(new Rect(0, o, sw, t / 6f), c);
                    DrawRect(new Rect(0, sh - o - t / 6f, sw, t / 6f), c);
                    DrawRect(new Rect(o, 0, t / 6f, sh), c);
                    DrawRect(new Rect(sw - o - t / 6f, 0, t / 6f, sh), c);
                }
            }
            if (!_vitals.IsDown) return;
            DrawRect(new Rect(0, 0, sw, sh), new Color(.04f, .0f, .01f, .52f));
            float s = Mathf.Clamp(sh / 720f, .7f, 2f);
            var big = new GUIStyle(_centerBoldStyle) { fontSize = Mathf.RoundToInt(64 * s) };
            DrawShadowedLabel(new Rect(0, sh * .36f, sw, 80 * s), "K.O.", big, _colCoral);
            var sub = new GUIStyle(_centerBoldStyle) { fontSize = Mathf.RoundToInt(22 * s) };
            DrawShadowedLabel(new Rect(0, sh * .36f + 84 * s, sw, 34 * s), $"Vuelves al muelle en {Mathf.CeilToInt(_vitals.RespawnRemaining)}", sub, _colSunWhite);
        }

        private void DrawToast()
        {
            if (_toastTimer <= 0f || string.IsNullOrEmpty(_toastMessage)) return;
            float alpha = Mathf.Clamp01(_toastTimer / 0.45f);
            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);

            float toastY = HasActiveBoss() ? 151f : waveManager && waveManager.State==MatchState.Prep ? 132f : 95f;
            Rect r = new Rect((_width - 420f) * 0.5f, toastY, 420f, 34f);
            DrawRoundedPanel(r, _colNavyDeep, _toastColor);
            DrawShadowedLabel(r, _toastMessage, _centerBoldStyle, _colSunWhite);

            GUI.color = prev;
        }

        private SalouLeaderboard _leaderboard;
        private string _rankName = "";
        private bool _rankNameReady;
        private bool _rankTyping;
        private bool _endShowsRanking;

        private static string Thousands(int v)
        {
            string s = Mathf.Abs(v).ToString();
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0 && (s.Length - i) % 3 == 0) sb.Append('.');
                sb.Append(s[i]);
            }
            return (v < 0 ? "-" : "") + sb;
        }

        private bool EndButton(Rect r, string label, bool primary, int fontSize = 20)
        {
            if (Event.current.type==EventType.Repaint)
            {
                var color=primary?_colGold:_colSoftCyan;
                var hover=r.Contains(Event.current.mousePosition);
                DrawRoundedPanel(r,primary ? (hover?Color.white:color) : (hover?_colNavyGlass:_colNavyDeep),color);
                _phaseStyle.fontSize=fontSize;
                _phaseStyle.normal.textColor=primary?_colNavyDeep:_colSunWhite;
                GUI.Label(r,label,_phaseStyle);
                _phaseStyle.normal.textColor=Color.white;
            }
            return GUI.Button(r,GUIContent.none,GUIStyle.none);
        }

        private void DrawEndMatchOverlay(bool victory)
        {
            const float width=540f;
            const float height=344f;
            const float rankWidth=390f;
            const float gap=16f;
            bool wide=_width>=width+gap+rankWidth+40f;
            if (!_leaderboard && waveManager) _leaderboard=waveManager.GetComponent<SalouLeaderboard>();
            if (wide) _endShowsRanking=false;

            float left=wide ? (_width-(width+gap+rankWidth))*.5f : (_width-width)*.5f;
            Rect box=new Rect(left,(_height-height)*.5f,width,height);
            if (_endShowsRanking && !wide)
            {
                DrawRankingPanel(new Rect((_width-rankWidth)*.5f,box.y,rankWidth,height),victory);
                if (EndButton(new Rect((_width-rankWidth)*.5f,box.yMax+10,rankWidth,40),"VER RESULTADO",false,17)) _endShowsRanking=false;
                _phaseStyle.fontSize=17;
                return;
            }

            Color accent=victory?_colGold:_colCoral;
            bool guest=coopManager && coopManager.IsRemoteClient;
            bool room=coopManager && coopManager.IsInRoom;
            if (Event.current.type==EventType.Repaint)
            {
                DrawRoundedPanel(box,_colNavyDeep,accent);
                DrawRect(new Rect(box.x+22,box.y+1,width-44,4),accent);
                void Row(float dy,string text,float size,GUIStyle style,Color color)
                {
                    style.fontSize=(int)size;
                    DrawShadowedLabel(new Rect(box.x+12,box.y+dy,width-24,size+14),text,style,color);
                }
                Row(17,"PORT DE SALOU    /    "+SalouDifficultyRules.GetProfile(waveManager.CurrentDifficulty).DisplayName,16,_phaseStyle,_colSoftCyan);
                Row(50,victory?"¡PUERTO A SALVO!":"FISURA PERDIDA",45,_bannerBigStyle,accent);
                Row(110,victory?"El Náutico resiste las cinco oleadas.":$"La horda llegó a la terraza en la oleada {waveManager.CurrentWave}.",16,_statStyle,_colSunWhite);
                void Stat(float dx,int value,string name)
                {
                    _phaseStyle.fontSize=32;
                    DrawShadowedLabel(new Rect(box.x+dx,box.y+158,160,40),value.ToString(),_phaseStyle,_colSunWhite);
                    _phaseStyle.fontSize=16;
                    DrawShadowedLabel(new Rect(box.x+dx,box.y+199,160,24),name,_phaseStyle,_colSoftCyan);
                }
                Stat(20,waveManager.TotalKills+_practiceKOs,"BAJAS");
                Stat(190,waveManager.HarborSplashes+_practiceSplashes,"AL MAR");
                Stat(360,waveManager.RiftHealth,"FISURA");
                Row(227,guest?"El anfitrión puede iniciar otra partida.":Touch?"": "R   /   Jugar otra vez",14,_statStyle,_colGold);
            }
            if (!guest && EndButton(new Rect(box.x+26,box.yMax-73,235,48),"JUGAR OTRA VEZ", true)) Restart();
            if (EndButton(new Rect(box.x+(guest?152:279),box.yMax-73,235,48),room?"SALIR DE LA SALA":"VOLVER AL MENÚ",false)) Menu();
            if (wide) DrawRankingPanel(new Rect(box.xMax+gap,box.y,rankWidth,height),victory);
            else if (_leaderboard && EndButton(new Rect(box.x,box.yMax+10,width,40),"RANKING ONLINE  ·  "+Thousands(_leaderboard.CurrentScore)+" PUNTOS",false,17)) _endShowsRanking=true;
            _phaseStyle.fontSize=17;
        }

        private void DrawRankingPanel(Rect p, bool victory)
        {
            _rankTyping=false;
            if (!_leaderboard) return;
            int difficulty=(int)waveManager.CurrentDifficulty;
            _leaderboard.Fetch(difficulty);
            var board=_leaderboard.GetBoard(difficulty);
            var result=_leaderboard.LastResult;
            if (!_rankNameReady) { _rankName=_leaderboard.SuggestedName; _rankNameReady=true; }
            bool repaint=Event.current.type==EventType.Repaint;
            Color pink=new Color(1f,.48f,.68f);

            if (repaint)
            {
                DrawRoundedPanel(p,_colNavyDeep,_colTurquoise);
                DrawRect(new Rect(p.x+22,p.y+1,p.width-44,4),_colTurquoise);
                _phaseStyle.fontSize=16;
                DrawShadowedLabel(new Rect(p.x,p.y+14,p.width,24),"RANKING ONLINE   /   "+SalouDifficultyRules.GetProfile(waveManager.CurrentDifficulty).DisplayName,_phaseStyle,_colSoftCyan);
                _phaseStyle.fontSize=40;
                DrawShadowedLabel(new Rect(p.x,p.y+38,p.width,48),Thousands(result!=null?result.score:_leaderboard.CurrentScore),_phaseStyle,_colGold);
                _phaseStyle.fontSize=13;
                DrawShadowedLabel(new Rect(p.x,p.y+84,p.width,18),"PUNTOS   ·   "+SalouLeaderboard.FormatTime(_leaderboard.MatchSeconds)+" DE PARTIDA",_phaseStyle,_colSoftCyan);
            }

            float y=p.y+110;
            if (_leaderboard.Submitted && result!=null)
            {
                if (repaint)
                {
                    _phaseStyle.fontSize=22;
                    DrawShadowedLabel(new Rect(p.x,y,p.width,28),$"PUESTO #{result.rank} DE {result.players}",_phaseStyle,_colSunWhite);
                    _phaseStyle.fontSize=14;
                    DrawShadowedLabel(new Rect(p.x,y+27,p.width,20),result.newBest?"¡Nuevo récord personal!":"Tu récord: "+Thousands(result.personalBest),_phaseStyle,result.newBest?_colEmerald:_colSoftCyan);
                }
            }
            else
            {
                Rect nameRect=new Rect(p.x+20,y+2,p.width-40-126,40);
                Rect saveRect=new Rect(nameRect.xMax+8,y+2,118,40);
#if UNITY_WEBGL && !UNITY_EDITOR
                if (EndButton(nameRect,_rankName.Length>0?_rankName+"   ✎":"Toca para poner tu nombre",false,17))
                {
                    string typed=_leaderboard.PromptForName();
                    if (!string.IsNullOrEmpty(typed)) _rankName=typed;
                }
#else
                if (repaint) DrawRoundedPanel(nameRect,_colNavyGlass,_colSoftCyan);
                GUI.SetNextControlName("RankName");
                var field=new GUIStyle(_phaseStyle){fontSize=18,alignment=TextAnchor.MiddleCenter};
                field.normal.textColor=_colSunWhite;
                _rankName=GUI.TextField(new Rect(nameRect.x+8,nameRect.y+4,nameRect.width-16,nameRect.height-8),_rankName,18,field);
                _rankTyping=GUI.GetNameOfFocusedControl()=="RankName";
                if (_rankTyping && Event.current.type==EventType.KeyDown && (Event.current.keyCode==KeyCode.Return || Event.current.keyCode==KeyCode.KeypadEnter))
                    _leaderboard.Submit(_rankName);
#endif
                if (_leaderboard.Submitting)
                {
                    if (repaint) { _phaseStyle.fontSize=16; DrawRoundedPanel(saveRect,_colNavyGlass,_colGold); DrawShadowedLabel(saveRect,"…",_phaseStyle,_colGold); }
                }
                else if (EndButton(saveRect,"GUARDAR",true,19)) _leaderboard.Submit(_rankName);
                if (repaint && !string.IsNullOrEmpty(_leaderboard.LastError))
                {
                    _phaseStyle.fontSize=13;
                    DrawShadowedLabel(new Rect(p.x,y+44,p.width,18),_leaderboard.LastError,_phaseStyle,_colCoral);
                }
            }

            if (!repaint) return;
            y=p.y+178;
            DrawRect(new Rect(p.x+20,y-6,p.width-40,1),new Color(1f,1f,1f,.12f));
            var entries=board.Entries;
            if (entries==null || entries.Length==0)
            {
                _phaseStyle.fontSize=15;
                string msg=board.Loading?"Cargando ranking…":!string.IsNullOrEmpty(board.Error)?board.Error:"Todavía no hay nadie. ¡Estrénalo!";
                DrawShadowedLabel(new Rect(p.x,y+40,p.width,24),msg,_phaseStyle,_colSoftCyan);
                return;
            }
            string me=SalouLeaderboard.Clean(_leaderboard.Submitted?_leaderboard.PlayerName:_rankName).ToLowerInvariant();
            var left=new GUIStyle(_phaseStyle){alignment=TextAnchor.MiddleLeft,fontSize=16};
            var right=new GUIStyle(_phaseStyle){alignment=TextAnchor.MiddleRight,fontSize=16};
            int rows=Mathf.Min(5,entries.Length);
            for (int i=0;i<rows;i++)
            {
                var e=entries[i];
                float ry=y+i*31;
                bool mine=!string.IsNullOrEmpty(me) && e.name.ToLowerInvariant()==me;
                if (mine) DrawRect(new Rect(p.x+14,ry,p.width-28,28),new Color(1f,.82f,.4f,.14f));
                Color c=mine?_colGold:i==0?pink:_colSunWhite;
                DrawShadowedLabel(new Rect(p.x+22,ry,34,28),"#"+e.rank,left,c);
                DrawShadowedLabel(new Rect(p.x+62,ry,170,28),e.name,left,c);
                left.fontSize=13;
                DrawShadowedLabel(new Rect(p.x+200,ry,90,28),SalouLeaderboard.HeroName(e.hero)+(e.players>1?"  +"+(e.players-1):""),left,_colSoftCyan);
                left.fontSize=16;
                DrawShadowedLabel(new Rect(p.x+250,ry,p.width-272,28),Thousands(e.score),right,c);
            }
        }

        private void DrawReticle()
        {
            var combat = squadSwitcher ? squadSwitcher.ActiveCombat : null;
            var weapon = combat ? combat.ActiveWeapon : null;
            if (!weapon) return;
            Vector2 c = new Vector2(Screen.width * .5f, Screen.height * .5f);
            float scale = Mathf.Clamp(Screen.height / 780f, .86f, 1.65f);
            var original = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(scale, scale), c);
            var target = _aimCamera ? _aimCamera.AimTarget : null;
            bool linedUp = target is MonoBehaviour behaviour && behaviour && !target.IsDead;
            bool magic = weapon is MagicWeapon;
            float response = _aimCamera ? _aimCamera.Kick : 0f;
            float gap = (linedUp ? 4.5f : 7f) + response * 6f + _crosshairBloom * 14f;
            Color accent = weapon is GiantCigaretteWeapon ? _colEmber : magic ? _colTurquoise : _colGold;
            Color outline = new Color(.015f,.046f,.075f,.86f);
            Color line = linedUp ? new Color(.26f,1f,.88f) : new Color(1f,1f,1f,.95f);
            void Mark(float offset, float length, float thickness, Color color, bool vertical)
            {
                void Stroke(Rect r)
                {
                    var edge = outline;
                    edge.a *= color.a;
                    DrawRect(new Rect(r.x-1,r.y-1,r.width+2,r.height+2), edge);
                    DrawRect(r, color);
                }
                Stroke(new Rect(c.x + offset,c.y - thickness*.5f,length,thickness));
                Stroke(new Rect(c.x - offset - length,c.y - thickness*.5f,length,thickness));
                if (!vertical) return;
                Stroke(new Rect(c.x - thickness*.5f,c.y + offset,thickness,length));
                Stroke(new Rect(c.x - thickness*.5f,c.y - offset - length,thickness,length));
            }
            if (_hitMarkerTimer <= 0f)
            {
                Mark(gap, magic ? 6.8f : 5f, 1.8f, line, magic || linedUp);
                if (linedUp) GUIUtility.RotateAroundPivot(45f, c);
                DrawRect(new Rect(c.x-3.1f,c.y-3.1f,6.2f,6.2f),outline);
                DrawRect(new Rect(c.x-2,c.y-2,4,4),linedUp ? line : accent);
            }
            else
            {
                float t = Mathf.Clamp01(_hitMarkerTimer / (_hitMarkerKill ? .28f : .16f));
                Color hit = _hitMarkerKill ? _colCoral : _headshotMarkerTimer > 0f ? _colGold : new Color(1f,.91f,.58f);
                hit.a = Mathf.Clamp01(t*3);
                GUIUtility.RotateAroundPivot(45f, c);
                Mark((_hitMarkerKill ? 6f : 4f) + 7f * (1f - t), _hitMarkerKill ? 12 : 8, _hitMarkerKill ? 3.2f : 2.4f, hit, true);
                DrawRect(new Rect(c.x-1.6f,c.y-1.6f,3.2f,3.2f),Color.white);
            }
            GUI.matrix = original;
        }

        private void DrawCrosshair()
        {
            if ((!trapPlacer || !trapPlacer.IsInPlacementMode) && (!coopManager || !coopManager.GameplayInputBlocked))
                DrawReticle();

            // Floating Damage Numbers popping over hit enemies!
            Camera cam = Camera.main;
            if (cam != null && _damagePopups.Count > 0)
            {
                Color prevCol = GUI.color;
                for (int i = 0; i < _damagePopups.Count; i++)
                {
                    var p = _damagePopups[i];
                    Vector3 sp = cam.WorldToScreenPoint(p.WorldPos);
                    if (sp.z <= 0.5f || sp.z > 55f) continue;
                    float alpha = Mathf.Clamp01(1f - (p.Age / p.Lifetime) * (p.Age / p.Lifetime));
                    GUI.color = new Color(1f, 1f, 1f, alpha);
                    float side = p.IsBurn ? 23f : -12f;
                    Rect dr = new Rect(sp.x - 44f + side, Screen.height - sp.y - 32f, 88f, 24f);
                    DrawShadowedLabel(dr, p.Text, p.IsBig ? _centerBoldStyle : _smallCenterStyle, p.Color);
                }
                GUI.color = prevCol;
            }
        }

        private void DrawEnemyHealthBars()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            _visibleHealthBars.Clear();
            var enemies=waveManager ? waveManager.ActiveEnemies : null;
            int n=enemies?.Count ?? 0;
            var focus = _aimCamera ? _aimCamera.AimTarget : null;
            for (int i=-1; i<n+(_dummies?.Length??0); i++)
            {
                IDamageableEnemy enemy=i<0 ? focus : i<n ? (IDamageableEnemy)enemies[i] : _dummies[i-n];
                if (i>=0 && ReferenceEquals(enemy,focus)) continue;
                // The interface bypasses Unity's destroyed-object null check.
                if (enemy is not MonoBehaviour behaviour || !behaviour || !behaviour.isActiveAndEnabled || enemy.IsDead) continue;

                float yOff = enemy is EnemyAgent agent ? agent.HealthBarHeight : 2.10f;
                Vector3 worldPos = enemy.EnemyTransform.position + Vector3.up * yOff;
                Vector3 screenPos = cam.WorldToScreenPoint(worldPos);
                bool focused = i < 0;
                if (screenPos.z <= .5f || screenPos.z > (focused ? 78f : 42f)) continue;
                if (!focused && !enemy.IsBoss && screenPos.z > (enemy.HealthNormalized < .99f ? 31f : 16f)) continue;

                float sx = screenPos.x;
                float sy = Screen.height - screenPos.y;
                if (sx < -50f || sx > Screen.width + 50f || sy < 0 || sy > Screen.height) continue;
                float scale = Mathf.Lerp(1f, 0.46f, Mathf.InverseLerp(8f, 44f, screenPos.z));
                float barW = (enemy.MaxHealth >= 300f ? 84f : 57f) * scale;
                if (focused) barW = Mathf.Max(69f,barW*1.16f);
                float barH = focused ? 8f : Mathf.Max(4f, Mathf.Round(7f * scale));

                Rect bg = new Rect(sx - barW * 0.5f, sy - barH * 0.5f, barW, barH);
                bool covered = false;
                for (int j=0; j<_visibleHealthBars.Count; ++j)
                    if (_visibleHealthBars[j].Overlaps(bg)) { covered = true; break; }
                if (covered) continue;
                _visibleHealthBars.Add(new Rect(bg.x-3f,bg.y-3f,bg.width+6f,bg.height+6f));
                if (focused) DrawRect(new Rect(bg.x-1f,bg.y-1f,bg.width+2f,bg.height+2f), _colSunWhite);
                DrawRect(bg, _colNavyDeep);

                Color hpCol;
                if (enemy.IsBurning) hpCol = _colEmber;
                else if (enemy.IsSlowed) hpCol = _colTurquoise;
                else hpCol = Color.Lerp(new Color(.96f,.15f,.08f), new Color(1f,.55f,.29f), enemy.HealthNormalized);

                float fillW = Mathf.Max(0f, (bg.width - 2f) * enemy.HealthNormalized);
                if (fillW > 1f)
                {
                    DrawRect(new Rect(bg.x + 1f, bg.y + 1f, fillW, bg.height - 2f), hpCol);
                }
            }
        }


        private void DrawChevronBar(Rect rect, float fillFrac, Color fillColor, string label)
        {
            fillFrac = Mathf.Clamp01(fillFrac);
            Color prev = GUI.color;

            // Dark chevron backdrop
            GUI.color = new Color(0.03f, 0.08f, 0.14f, 0.78f);
            if (_chevronFillTex != null) GUI.DrawTexture(rect, _chevronFillTex);

            // Clipped chevron fill
            if (fillFrac > 0.01f && _chevronFillTex != null)
            {
                GUI.BeginGroup(new Rect(rect.x, rect.y, rect.width * fillFrac, rect.height));
                GUI.color = fillColor;
                GUI.DrawTexture(new Rect(0f, 0f, rect.width, rect.height), _chevronFillTex);
                GUI.EndGroup();
            }

            GUI.color = new Color(0.95f, 0.98f, 1.0f, 0.92f);
            if (_chevronFrameTex != null) GUI.DrawTexture(rect, _chevronFrameTex);
            GUI.color = prev;

            DrawShadowedLabel(new Rect(rect.x + 12f, rect.y + 2f, rect.width - 24f, rect.height - 2f), label, _microBoldStyle, _colSunWhite);
        }

        private void DrawRoundedPanel(Rect rect, Color bgColor, Color borderColor)
        {
            Color prev = GUI.color;
            GUI.color = bgColor;
            GUI.Box(rect, GUIContent.none, _cardBoxStyle);
            GUI.color = new Color(borderColor.r, borderColor.g, borderColor.b, borderColor.a * 0.88f);
            GUI.Box(rect, GUIContent.none, _borderBoxStyle);
            GUI.color = prev;
        }

        private void DrawCircle(Rect rect, Color color)
        {
            if (_circleTex == null) return;
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _circleTex);
            GUI.color = prev;
        }

        private void DrawCircleRing(Rect rect, Color color)
        {
            if (_circleRingTex == null) return;
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _circleRingTex);
            GUI.color = prev;
        }

        private void DrawShadowedLabel(Rect rect, string text, GUIStyle style, Color textColor)
        {
            Color prev = GUI.color;
            GUI.color = new Color(0.01f, 0.03f, 0.07f, 0.92f);
            GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), text, style);
            GUI.color = textColor;
            GUI.Label(rect, text, style);
            GUI.color = prev;
        }

        private void DrawRect(Rect rect, Color color)
        {
            if (_whiteTex == null) return;
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _whiteTex);
            GUI.color = prev;
        }

        private static string GetHeroInitials(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "H";
            string[] parts = name.Trim().Split(' ');
            if (parts.Length >= 2 && parts[0].Length > 0 && parts[parts.Length - 1].Length > 0)
            {
                return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[parts.Length - 1][0])}";
            }
            return parts[0].Length >= 2
                ? parts[0].Substring(0, 2).ToUpperInvariant()
                : parts[0].ToUpperInvariant();
        }

        private static Texture2D CreateRoundedRectTexture(int size, int radius, bool filled, bool borderOnly)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float half = (size - 1) * 0.5f;
            float r = Mathf.Min(radius, half - 1f);
            float innerHalf = half - r;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                float shade = Mathf.Lerp(0.88f, 1.05f, y / (float)(size - 1));
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - half) - innerHalf);
                    float dy = Mathf.Max(0f, Mathf.Abs(y - half) - innerHalf);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - r;

                    if (borderOnly)
                    {
                        float outer = Mathf.Clamp01(0.5f - dist);
                        float inner = Mathf.Clamp01(0.5f - (dist + 2.0f));
                        pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(outer - inner));
                    }
                    else
                    {
                        float alpha = filled ? Mathf.Clamp01(0.5f - dist) : 0f;
                        pixels[y * size + x] = new Color(shade, shade, shade, alpha);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateCircleTexture(int size, bool ringOnly)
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
                float shade = Mathf.Lerp(0.86f, 1.06f, y / (float)(size - 1));
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - radius;

                    if (ringOnly)
                    {
                        float outer = Mathf.Clamp01(0.5f - dist);
                        float inner = Mathf.Clamp01(0.5f - (dist + 3.0f));
                        pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(outer - inner));
                    }
                    else
                    {
                        float alpha = Mathf.Clamp01(0.5f - dist);
                        pixels[y * size + x] = new Color(shade, shade, shade, alpha);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateRiftVortexOrbTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float half = (size - 1) * 0.5f;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float ang = Mathf.Atan2(ny, nx);

                    float swirl = 0.5f + 0.5f * Mathf.Sin(ang * 7f + r * 7.5f) * Mathf.Cos(ang * 5f - r * 5.0f);
                    float edge = 0.72f + swirl * 0.24f;
                    float outerAlpha = Mathf.Clamp01((edge - r) / 0.34f);
                    float coreGlow = Mathf.Clamp01(1f - r * 1.15f);

                    float lum = Mathf.Clamp01(0.55f + coreGlow * 0.55f + swirl * 0.20f);
                    float cr = Mathf.Lerp(0.45f, 1.0f, coreGlow);
                    float cg = Mathf.Lerp(0.85f, 1.0f, coreGlow);
                    float cb = 1.0f;

                    pixels[y * size + x] = new Color(cr * lum, cg * lum, cb * lum, outerAlpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateChevronBarTexture(int width, int height, bool frameOnly)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float halfH = (height - 1) * 0.5f;
            float tipLen = height * 0.58f;
            Color[] pixels = new Color[width * height];

            for (int y = 0; y < height; y++)
            {
                float dy = Mathf.Abs(y - halfH);
                float shade = Mathf.Lerp(0.82f, 1.08f, y / (float)(height - 1));
                float rightEdge = (width - 2f) - (dy / Mathf.Max(1f, halfH)) * tipLen;

                for (int x = 0; x < width; x++)
                {
                    // Signed distance inside the pointed chevron bar (negative inside)
                    float dTopBot = dy - (halfH - 1.5f);
                    float dLeft = 1.5f - x;
                    float dRight = (x - rightEdge) * 0.72f;
                    float sd = Mathf.Max(dTopBot, Mathf.Max(dLeft, dRight));

                    if (frameOnly)
                    {
                        float outer = Mathf.Clamp01(0.5f - sd);
                        float inner = Mathf.Clamp01(0.5f - (sd + 2.2f));
                        pixels[y * width + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(outer - inner));
                    }
                    else
                    {
                        float alpha = Mathf.Clamp01(0.5f - sd);
                        pixels[y * width + x] = new Color(shade, shade, shade, alpha);
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static string GetFirstNameUpper(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName)) return "HÉROE";
            string[] parts = fullName.Trim().Split(' ');
            return parts[0].ToUpperInvariant();
        }

        private static Texture2D BeginIconTex(int size, out Color[] pixels)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            pixels = new Color[size * size];
            return tex;
        }

        private static void PaintDisc(Color[] pixels, int size, float cx, float cy, float r, Color col)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    float a = Mathf.Clamp01(r + 0.6f - d) * col.a;
                    if (a <= 0.001f) continue;
                    int idx = y * size + x;
                    Color dst = pixels[idx];
                    float outA = a + dst.a * (1f - a);
                    if (outA > 0.001f)
                    {
                        pixels[idx] = new Color(
                            (col.r * a + dst.r * dst.a * (1f - a)) / outA,
                            (col.g * a + dst.g * dst.a * (1f - a)) / outA,
                            (col.b * a + dst.b * dst.a * (1f - a)) / outA,
                            outA);
                    }
                }
            }
        }

        private static void PaintSeg(Color[] pixels, int size, float ax, float ay, float bx, float by, float halfW, Color col)
        {
            float vx = bx - ax;
            float vy = by - ay;
            float lenSq = Mathf.Max(0.0001f, vx * vx + vy * vy);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float t = Mathf.Clamp01(((x - ax) * vx + (y - ay) * vy) / lenSq);
                    float px = ax + vx * t;
                    float py = ay + vy * t;
                    float d = Mathf.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                    float a = Mathf.Clamp01(halfW + 0.6f - d) * col.a;
                    if (a <= 0.001f) continue;
                    int idx = y * size + x;
                    Color dst = pixels[idx];
                    float outA = a + dst.a * (1f - a);
                    if (outA > 0.001f)
                    {
                        pixels[idx] = new Color(
                            (col.r * a + dst.r * dst.a * (1f - a)) / outA,
                            (col.g * a + dst.g * dst.a * (1f - a)) / outA,
                            (col.b * a + dst.b * dst.a * (1f - a)) / outA,
                            outA);
                    }
                }
            }
        }

        private static Texture2D CreateCigaretteIconTexture(int s)
        {
            var tex = BeginIconTex(s, out Color[] px);
            // Smoke wisps rising from lit ember tip (top-right)
            PaintDisc(px, s, s * 0.78f, s * 0.78f, s * 0.10f, new Color(0.92f, 0.96f, 1f, 0.45f));
            PaintDisc(px, s, s * 0.84f, s * 0.88f, s * 0.08f, new Color(0.92f, 0.96f, 1f, 0.30f));
            // White paper shaft + warm cork filter + glowing orange-red ember tip
            PaintSeg(px, s, s * 0.16f, s * 0.24f, s * 0.74f, s * 0.62f, s * 0.095f, new Color(0.97f, 0.97f, 0.95f, 1f));
            PaintSeg(px, s, s * 0.16f, s * 0.24f, s * 0.36f, s * 0.37f, s * 0.098f, new Color(0.90f, 0.60f, 0.24f, 1f));
            PaintDisc(px, s, s * 0.75f, s * 0.63f, s * 0.105f, new Color(1.00f, 0.36f, 0.08f, 1f));
            PaintDisc(px, s, s * 0.76f, s * 0.64f, s * 0.055f, new Color(1.00f, 0.88f, 0.38f, 1f));
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateSwordIconTexture(int s)
        {
            var tex = BeginIconTex(s, out Color[] px);
            PaintSeg(px, s, s * 0.28f, s * 0.28f, s * 0.82f, s * 0.82f, s * 0.085f, new Color(0.88f, 0.94f, 1f, 1f));
            PaintSeg(px, s, s * 0.16f, s * 0.42f, s * 0.42f, s * 0.16f, s * 0.065f, new Color(1.00f, 0.82f, 0.36f, 1f));
            PaintSeg(px, s, s * 0.14f, s * 0.14f, s * 0.28f, s * 0.28f, s * 0.060f, new Color(0.56f, 0.32f, 0.14f, 1f));
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateStaffIconTexture(int s)
        {
            var tex = BeginIconTex(s, out Color[] px);
            PaintSeg(px, s, s * 0.18f, s * 0.16f, s * 0.70f, s * 0.68f, s * 0.065f, new Color(0.72f, 0.48f, 0.22f, 1f));
            PaintDisc(px, s, s * 0.74f, s * 0.74f, s * 0.18f, new Color(0.00f, 0.78f, 0.96f, 0.48f));
            PaintDisc(px, s, s * 0.74f, s * 0.74f, s * 0.12f, new Color(0.58f, 0.96f, 1.00f, 1f));
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateNavajillaIconTexture(int s)
        {
            var tex = BeginIconTex(s, out Color[] px);
            // Stylized folding pocket-knife: crimson/dark-wood grip (bottom-left), brass bolsters, gleaming tapered stiletto steel blade (top-right)
            Color crimsonWood = new Color(0.52f, 0.12f, 0.14f, 1f);
            Color brass = new Color(0.96f, 0.78f, 0.26f, 1f);
            Color steel = new Color(0.84f, 0.91f, 0.98f, 1f);
            Color glint = new Color(1.00f, 1.00f, 1.00f, 1f);

            // Handle body (bottom-left -> mid)
            PaintSeg(px, s, s * 0.15f, s * 0.19f, s * 0.44f, s * 0.44f, s * 0.088f, crimsonWood);
            // Brass butt bolster & pivot bolster + rivet
            PaintDisc(px, s, s * 0.15f, s * 0.19f, s * 0.085f, brass);
            PaintDisc(px, s, s * 0.45f, s * 0.45f, s * 0.088f, brass);
            PaintDisc(px, s, s * 0.29f, s * 0.31f, s * 0.032f, brass);
            // Tapered steel stiletto blade (mid -> sharp top-right tip)
            PaintSeg(px, s, s * 0.48f, s * 0.48f, s * 0.74f, s * 0.74f, s * 0.068f, steel);
            PaintSeg(px, s, s * 0.68f, s * 0.68f, s * 0.87f, s * 0.87f, s * 0.042f, steel);
            // Bright razor specular spine highlight + star glint at tip
            PaintSeg(px, s, s * 0.50f, s * 0.52f, s * 0.84f, s * 0.86f, s * 0.022f, glint);
            PaintDisc(px, s, s * 0.87f, s * 0.87f, s * 0.045f, glint);

            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateRifleIconTexture(int s)
        {
            var tex = BeginIconTex(s, out Color[] px);
            // Assault rifle on a diagonal: wooden stock (bottom-left), dark receiver, gold banana magazine,
            // steel barrel and the folding-knife bayonet glinting at the top-right.
            Color wood = new Color(0.62f, 0.34f, 0.16f, 1f);
            Color gun = new Color(0.22f, 0.25f, 0.30f, 1f);
            Color gold = new Color(1.00f, 0.80f, 0.26f, 1f);
            Color steel = new Color(0.84f, 0.91f, 0.98f, 1f);
            PaintSeg(px, s, s * 0.08f, s * 0.22f, s * 0.30f, s * 0.38f, s * 0.085f, wood);
            PaintSeg(px, s, s * 0.30f, s * 0.38f, s * 0.58f, s * 0.58f, s * 0.08f, gun);
            PaintSeg(px, s, s * 0.44f, s * 0.44f, s * 0.52f, s * 0.20f, s * 0.055f, gold);
            PaintSeg(px, s, s * 0.34f, s * 0.36f, s * 0.36f, s * 0.22f, s * 0.045f, wood);
            PaintSeg(px, s, s * 0.56f, s * 0.58f, s * 0.70f, s * 0.68f, s * 0.07f, wood);
            PaintSeg(px, s, s * 0.66f, s * 0.68f, s * 0.86f, s * 0.82f, s * 0.035f, steel);
            PaintSeg(px, s, s * 0.70f, s * 0.62f, s * 0.92f, s * 0.76f, s * 0.03f, new Color(1f, 1f, 1f, 1f));
            PaintDisc(px, s, s * 0.86f, s * 0.82f, s * 0.04f, gold);
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateBarricadeIconTexture(int s)
        {
            var tex = BeginIconTex(s, out Color[] px);
            Color brickA = new Color(0.92f, 0.66f, 0.32f, 1f);
            Color brickB = new Color(0.78f, 0.50f, 0.22f, 1f);
            PaintSeg(px, s, s * 0.16f, s * 0.26f, s * 0.84f, s * 0.26f, s * 0.09f, brickB);
            PaintSeg(px, s, s * 0.20f, s * 0.50f, s * 0.80f, s * 0.50f, s * 0.09f, brickA);
            PaintSeg(px, s, s * 0.16f, s * 0.74f, s * 0.84f, s * 0.74f, s * 0.09f, brickB);
            PaintSeg(px, s, s * 0.28f, s * 0.16f, s * 0.28f, s * 0.84f, s * 0.055f, new Color(0.96f, 0.84f, 0.54f, 1f));
            PaintSeg(px, s, s * 0.72f, s * 0.16f, s * 0.72f, s * 0.84f, s * 0.055f, new Color(0.96f, 0.84f, 0.54f, 1f));
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateSpikesIconTexture(int s)
        {
            var tex = BeginIconTex(s, out Color[] px);
            PaintSeg(px, s, s * 0.14f, s * 0.22f, s * 0.86f, s * 0.22f, s * 0.08f, new Color(0.42f, 0.50f, 0.58f, 1f));
            Color steel = new Color(0.92f, 0.96f, 1.00f, 1f);
            PaintSeg(px, s, s * 0.24f, s * 0.26f, s * 0.26f, s * 0.78f, s * 0.065f, steel);
            PaintSeg(px, s, s * 0.50f, s * 0.26f, s * 0.50f, s * 0.86f, s * 0.075f, steel);
            PaintSeg(px, s, s * 0.76f, s * 0.26f, s * 0.74f, s * 0.78f, s * 0.065f, steel);
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateSpringIconTexture(int s)
        {
            var tex = BeginIconTex(s, out Color[] px);
            Color cyan = new Color(0.24f, 0.86f, 1.00f, 1f);
            PaintSeg(px, s, s * 0.20f, s * 0.22f, s * 0.80f, s * 0.22f, s * 0.075f, new Color(0.96f, 0.82f, 0.36f, 1f));
            PaintSeg(px, s, s * 0.26f, s * 0.32f, s * 0.74f, s * 0.44f, s * 0.055f, cyan);
            PaintSeg(px, s, s * 0.74f, s * 0.44f, s * 0.26f, s * 0.58f, s * 0.055f, cyan);
            PaintSeg(px, s, s * 0.50f, s * 0.64f, s * 0.50f, s * 0.86f, s * 0.065f, new Color(1f, 1f, 1f, 1f));
            PaintSeg(px, s, s * 0.34f, s * 0.72f, s * 0.50f, s * 0.86f, s * 0.055f, new Color(1f, 1f, 1f, 1f));
            PaintSeg(px, s, s * 0.66f, s * 0.72f, s * 0.50f, s * 0.86f, s * 0.055f, new Color(1f, 1f, 1f, 1f));
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Texture2D CreateTarIconTexture(int s)
        {
            var tex = BeginIconTex(s, out Color[] px);
            Color tar = new Color(0.44f, 0.24f, 0.78f, 1f);
            Color bubble = new Color(0.78f, 0.56f, 1.00f, 1f);
            PaintDisc(px, s, s * 0.38f, s * 0.40f, s * 0.24f, tar);
            PaintDisc(px, s, s * 0.62f, s * 0.42f, s * 0.22f, tar);
            PaintDisc(px, s, s * 0.50f, s * 0.56f, s * 0.18f, tar);
            PaintDisc(px, s, s * 0.36f, s * 0.56f, s * 0.07f, bubble);
            PaintDisc(px, s, s * 0.64f, s * 0.66f, s * 0.09f, bubble);
            PaintDisc(px, s, s * 0.52f, s * 0.36f, s * 0.06f, bubble);
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }
    }
}
