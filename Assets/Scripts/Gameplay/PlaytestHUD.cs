using System.Collections.Generic;
using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Orcs Must Die! 3 inspired HUD fused with the Mediterranean Jet Ski Tours Salou & Cambrils palette
    /// (Electric Turquoise #00B4D8, Vibrant Coral #EE4B3B, Deep Marine Navy #0A2239, Coastal Gold #FFD166):
    /// - TOP-LEFT: Circular Hero Medallion + Pointed Chevron HP & Mana Bars + Squad 1-5 pills + Production Controls [H].
    /// - TOP-CENTER: Iconic glowing blue Rift Vortex Orb with huge Rift HP counter + Prep prompt [G].
    /// - TOP-RIGHT: Open arcade "OLEADAS 1/5" counter + "ENEMIGOS" readout.
    /// - BOTTOM-LEFT: Large Gold coin counter + Dash bar + active LMB/RMB skill readout.
    /// - BOTTOM-CENTER: Open floating OMD3 square loadout hotbar ([E] Weapon + [6-9] Traps with $100-$200 below each tile).
    /// </summary>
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

        // Jet Ski Tours Salou & Cambrils + OMD3 Palette (Propuesta 1: Costa Dorada Arcade — zero mutable statics!)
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

        // Crisp procedural 32x32 hotbar icons (Propuesta 1)
        private Texture2D _iconCigaretteTex;
        private Texture2D _iconSwordTex;
        private Texture2D _iconStaffTex;
        private Texture2D _iconNavajillaTex;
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
        private bool _showAudioOptions;
        private int _practiceSplashes;
        private int _practiceKOs;
        private float _hitMarkerTimer;
        private bool _hitMarkerKill;

        private string _toastMessage;
        private Color _toastColor = new Color(0.00f, 0.71f, 0.85f, 1f);
        private float _toastTimer;

        private readonly List<IDamageableEnemy> _cachedEnemies = new List<IDamageableEnemy>();
        private float _enemyRefreshTimer;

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

            // Propuesta 1: Clean arcade HUD with controls hidden by default (toggle anytime via [H] or top-right button)
            _showControls = false;

            RefreshEnemies();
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

            var kb = Keyboard.current;
            if (kb != null && (coopManager == null || !coopManager.IsLobbyOpen))
            {
                if (kb.hKey.wasPressedThisFrame)
                {
                    _showControls = !_showControls;
                }
                if (kb.oKey.wasPressedThisFrame)
                {
                    ToggleAudioOptions(!_showAudioOptions);
                }
                else if (_showAudioOptions && kb.escapeKey.wasPressedThisFrame)
                {
                    ToggleAudioOptions(false);
                }
            }
            else if (_showAudioOptions && coopManager != null && coopManager.IsLobbyOpen)
            {
                _showAudioOptions = false;
            }

            _enemyRefreshTimer -= dt;
            if (_enemyRefreshTimer <= 0f)
            {
                _enemyRefreshTimer = 0.45f;
                RefreshEnemies();
            }
        }

        private void RefreshEnemies()
        {
            _cachedEnemies.Clear();
            EnemyAgent[] agents = FindObjectsByType<EnemyAgent>();
            for (int i = 0; i < agents.Length; i++)
            {
                if (agents[i] != null) _cachedEnemies.Add(agents[i]);
            }
            PracticeEnemyDummy[] dummies = FindObjectsByType<PracticeEnemyDummy>();
            for (int i = 0; i < dummies.Length; i++)
            {
                if (dummies[i] != null) _cachedEnemies.Add(dummies[i]);
            }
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
        }

        private void ToggleAudioOptions(bool open)
        {
            _showAudioOptions = open;
            if (orbitCamera == null && Camera.main != null) orbitCamera = Camera.main.GetComponent<ThirdPersonOrbitCamera>();
            if (orbitCamera != null)
            {
                orbitCamera.SetCursorLocked(!open);
            }
            else
            {
                Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = open;
            }
        }

        private void OnGUI()
        {
            if (coopManager == null) coopManager = FindAnyObjectByType<SalouCoopManager>();
            // Never draw in-game HUD behind or over the Co-Op Lobby modal!
            if (coopManager != null && coopManager.IsLobbyOpen) return;

            GUI.depth = 0;
            EnsureStyles();

            // World-space & decorative Propuesta 1 (Costa Dorada Arcade) elements only on Repaint for max FPS
            if (Event.current.type == EventType.Repaint)
            {
                DrawEnemyHealthBars();
                DrawClosestEnemyIndicator();
                if (!_showAudioOptions) DrawCrosshair();

                DrawTopLeftPortraitAndControls();   // 1. Medallion + Chevron HP/Mana + Passive Badge + Co-Op Friend Pills + [H] Card
                DrawTopCenterRiftOrb();             // 2. Glowing Blue Rift Orb + GRIETA NÀUTIC + Prep Banner
                DrawBossHealthBar();                // 2b. Wave 5 Boss Health Bar centered neatly below the Rift Orb
                DrawTopRightWaveBox();              // 3. Framed Gold-Bordered Wave Box (OLEADA / ENEMIGOS + 2/5)
                DrawBottomLeftGoldAndSkills();      // 4. Framed Gold Coin Pill + Compact Dash
                DrawBottomCenterOMD3Hotbar();       // 5. Floating Square Loadout Tiles w/ Procedural Icons & Prices

                DrawSellPrompt();
                DrawToast();

                if (waveManager != null && (waveManager.State == MatchState.Victory || waveManager.State == MatchState.Defeat))
                {
                    DrawEndMatchOverlay(waveManager.State == MatchState.Victory);
                }
            }

            // Interactive Propuesta 1 Top-Right Quick Pills (Audio [O], SALA [L], [H]) + Audio Popover
            DrawTopRightQuickBarAndAudioPopover();
        }

        // =====================================================================
        //  1. TOP-LEFT: PROPUESTA 1 MEDALLION + CHEVRON HP/MANA + CO-OP PILLS
        // =====================================================================

        private void DrawTopLeftPortraitAndControls()
        {
            var loco = squadSwitcher != null ? squadSwitcher.ActiveLocomotion : null;
            var combat = squadSwitcher != null ? squadSwitcher.ActiveCombat : null;
            var weapon = combat != null ? combat.ActiveWeapon : null;

            string heroName = loco != null ? loco.heroName : "Héroe";
            string shortHeroName = GetFirstNameUpper(heroName);
            string initials = GetHeroInitials(heroName);
            int heroIdx = squadSwitcher != null ? squadSwitcher.ActiveHeroIndex : 0;

            Color[] heroAuras =
            {
                new Color(0.18f, 0.52f, 0.85f, 1f), // Javier
                new Color(0.18f, 0.62f, 0.34f, 1f), // David
                new Color(0.76f, 0.44f, 0.16f, 1f), // Nacho
                new Color(0.86f, 0.24f, 0.16f, 1f), // Mihail
                new Color(0.92f, 0.48f, 0.10f, 1f), // Vadillo
            };
            Color aura = heroAuras[Mathf.Clamp(heroIdx, 0, heroAuras.Length - 1)];

            // Circular Hero Medallion (68x68, Coastal Gold border + Electric Turquoise outer halo -> exact Propuesta 1!)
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
            float maxBarW = Mathf.Clamp(Screen.width * 0.20f, 152f, 198f);
            Rect hpRect = new Rect(barX, 20f, maxBarW, 21f);
            DrawChevronBar(hpRect, 1.0f, _colCoral, $"{shortHeroName} · 100%");

            float manaFrac = combat != null ? combat.ManaNormalized : 1f;
            int curMana = combat != null ? Mathf.RoundToInt(combat.CurrentMana) : 100;
            int maxMana = combat != null ? Mathf.RoundToInt(combat.MaxMana) : 100;
            bool blowing = weapon != null && weapon.IsSecondaryChanneling;
            Rect manaRect = new Rect(barX, 45f, maxBarW - 22f, 19f);
            Color manaCol = blowing ? new Color(0.28f, 0.94f, 1.0f, 1f) : _colTurquoise;
            DrawChevronBar(manaRect, manaFrac, manaCol, blowing ? $"MANÁ {curMana} · HUMO" : $"MANÁ {curMana}/{maxMana}");

            // Active Hero Passive Badge neatly tucked below the chevron Mana bar (1 crisp line, never overlaps Co-Op pills)
            string passiveName = combat != null ? combat.ActiveHeroPassiveName : null;
            if (!string.IsNullOrWhiteSpace(passiveName))
            {
                string passiveLabel = $"PASIVA: {passiveName.Trim()}";
                float maxPassiveW = Mathf.Max(140f, Screen.width * 0.40f - (barX + 4f));
                float passiveW = Mathf.Clamp(passiveLabel.Length * 6.5f + 18f, 140f, Mathf.Min(232f, maxPassiveW));
                Rect passiveRect = new Rect(barX + 4f, 67f, passiveW, 17f);
                DrawRoundedPanel(passiveRect, new Color(0.02f, 0.08f, 0.14f, 0.80f), new Color(_colGold.r, _colGold.g, _colGold.b, 0.65f));
                DrawShadowedLabel(new Rect(passiveRect.x + 7f, passiveRect.y, passiveRect.width - 12f, passiveRect.height), passiveLabel, _microBoldStyle, _colGold);
            }

            // Co-Op Connected Friends Pills directly below the medallion (exact Propuesta 1 `.p1-party`!)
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
                    if (px + pillW > Screen.width * 0.42f) break;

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
                DrawShadowedLabel(scorePill, $"BAJAS: {kills}  ·  AL MAR: {splashes}", _microCenterStyle, _colGold);
                nextY += 25f;
            }

            // Optional Production Controls Reference Card (HIDDEN by default in Propuesta 1; toggle anytime via [H]!)
            if (_showControls)
            {
                Rect panel = new Rect(14f, nextY + 2f, 266f, 204f);
                DrawRoundedPanel(panel, _colNavyGlass, _colTurquoise);
                DrawRect(new Rect(panel.x + 10f, panel.y + 1f, 84f, 3f), _colCoral);
                DrawRect(new Rect(panel.x + 94f, panel.y + 1f, panel.width - 104f, 3f), _colTurquoise);

                DrawShadowedLabel(new Rect(panel.x + 10f, panel.y + 6f, 96f, 18f), "ORCOS 4", _brandBoldStyle, _colCoral);
                DrawShadowedLabel(new Rect(panel.x + 114f, panel.y + 6f, 144f, 18f), "CONTROLES [H]", _brandBoldStyle, _colTurquoise);

                string lines =
                    "WASD: Mover   |   Espacio: Saltar\n" +
                    "Shift: Correr   |   Ctrl/C: Esquivar\n" +
                    "LMB: Ataque / Estocada Fuego\n" +
                    "RMB: Especial / Mantener Humo\n" +
                    "E / Q / Rueda: Cambiar Arma (4)\n" +
                    "1 - 5: Cambiar Héroe (4=Mihail)\n" +
                    "6-9 / B: Trampas   |   V: Rotar 90°\n" +
                    "X: Vender (100% Prep / 50%×HP Oleada)\n" +
                    "G: Oleada   |   L: Sala   |   O: Audio\n" +
                    "Tab: Ratón   |   M: Panel Táctil";
                DrawShadowedLabel(new Rect(panel.x + 10f, panel.y + 26f, panel.width - 18f, panel.height - 32f), lines, _bodyStyle, new Color(0.92f, 0.97f, 1.0f));
            }
        }

        // =====================================================================
        //  2. TOP-CENTER: ICONIC PROPUESTA 1 GLOWING BLUE RIFT ORB + PREP PROMPT
        // =====================================================================

        private void DrawTopCenterRiftOrb()
        {
            int riftHp = waveManager != null ? waveManager.RiftHealth : 20;
            int maxRift = waveManager != null ? waveManager.MaxRiftHealth : 20;
            float frac = maxRift > 0 ? Mathf.Clamp01(riftHp / (float)maxRift) : 0f;

            float orbSize = 66f;
            Rect orbRect = new Rect((Screen.width - orbSize) * 0.5f, 8f, orbSize, orbSize);

            float pulse = 0.92f + Mathf.Sin(Time.time * 3.6f) * 0.08f;
            Color orbTint = frac > 0.35f ? _colRiftBlue : Color.Lerp(_colCoral, _colRiftBlue, 0.35f);
            Color prev = GUI.color;
            GUI.color = new Color(orbTint.r, orbTint.g, orbTint.b, pulse);
            if (_riftOrbTex != null) GUI.DrawTexture(orbRect, _riftOrbTex);
            GUI.color = prev;
            DrawCircleRing(new Rect(orbRect.x + 4f, orbRect.y + 4f, orbRect.width - 8f, orbRect.height - 8f), new Color(0.88f, 0.97f, 1.0f, 0.92f));

            DrawShadowedLabel(new Rect(orbRect.x, orbRect.y + 11f, orbRect.width, 40f), riftHp.ToString(), _bigOrbNumberStyle, _colSunWhite);
            DrawShadowedLabel(new Rect(orbRect.x - 28f, orbRect.yMax - 4f, orbRect.width + 56f, 16f), "GRIETA NÀUTIC", _microCenterStyle, new Color(0.84f, 0.96f, 1.0f));

            if (waveManager != null && waveManager.State == MatchState.Prep)
            {
                int wave = waveManager.CurrentWave;
                bool countdownActive = waveManager.IsPrepCountdownActive;
                int teamSize = waveManager.ActiveTeamSize;
                int readyCount = waveManager.ReadyPlayersCount;
                float prepLeft = waveManager.PrepTimeRemaining;
                bool fastCountdown = countdownActive && (prepLeft <= 3.5f || readyCount >= teamSize);

                float prepPulse = 0.86f + Mathf.Sin(Time.time * (fastCountdown ? 8.0f : 4.5f)) * 0.12f;
                float prepW = Mathf.Min(450f, Screen.width - 28f);
                Rect prep = new Rect((Screen.width - prepW) * 0.5f, orbRect.yMax + 15f, prepW, 28f);

                Color bgCol;
                Color borderCol;
                string prepTxt;
                if (!countdownActive)
                {
                    bgCol = new Color(0.04f, 0.30f, 0.24f, 0.92f * prepPulse);
                    borderCol = _colEmerald;
                    prepTxt = prepW < 360f
                        ? $"OLEADA {wave} LISTA — Pulsa [G] para Comenzar"
                        : $"FASE DE PREPARACIÓN — Pulsa [G] para Comenzar Oleada {wave}";
                }
                else if (fastCountdown)
                {
                    bgCol = new Color(0.54f, 0.16f, 0.08f, 0.94f * prepPulse);
                    borderCol = _colEmber;
                    prepTxt = $"¡OLEADA {wave} COMIENZA EN {Mathf.CeilToInt(prepLeft)}s!";
                }
                else
                {
                    bgCol = new Color(0.36f, 0.24f, 0.04f, 0.92f * prepPulse);
                    borderCol = _colGold;
                    string readyHint = waveManager.HasLocalVotedReady
                        ? $"Listos {readyCount}/{teamSize} — Esperando equipo"
                        : $"Listos {readyCount}/{teamSize} — [G] para 3s";
                    prepTxt = $"OLEADA {wave} EN {Mathf.CeilToInt(prepLeft)}s  ·  {readyHint}";
                }

                DrawRoundedPanel(prep, bgCol, borderCol);
                DrawShadowedLabel(prep, prepTxt, _smallCenterStyle, _colSunWhite);
            }
        }

        private bool HasActiveBoss()
        {
            return waveManager != null && waveManager.ActiveBoss != null && !waveManager.ActiveBoss.IsDead;
        }

        private void DrawBossHealthBar()
        {
            if (!HasActiveBoss()) return;

            EnemyAgent boss = waveManager.ActiveBoss;
            float barBoxW = Mathf.Min(432f, Screen.width - 36f);
            float barBoxH = 44f;
            float boxX = (Screen.width - barBoxW) * 0.5f;
            float boxY = 88f;
            Rect bossBox = new Rect(boxX, boxY, barBoxW, barBoxH);

            DrawRoundedPanel(bossBox, _colNavyDeep, _colGold);
            DrawRect(new Rect(bossBox.x + 12f, bossBox.y + 1f, bossBox.width - 24f, 2.5f), _colCoral);

            string rawName = !string.IsNullOrWhiteSpace(boss.DisplayName)
                ? boss.DisplayName.Trim().ToUpperInvariant()
                : "JORDI UGET · CORSARIO DEL DORIMAR";
            string bossTitle = rawName.Contains("CORSARIO") || rawName.Contains("DORIMAR")
                ? rawName
                : $"{rawName} · CORSARIO DEL DORIMAR";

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
            DrawShadowedLabel(track, $"{curHp:N0} / {maxHp:N0} HP", _microCenterStyle, _colSunWhite);
        }

        // =====================================================================
        //  3. TOP-RIGHT: PROPUESTA 1 GOLD-FRAMED WAVE BOX + AUDIO/SALA QUICK BAR
        // =====================================================================

        private void DrawTopRightWaveBox()
        {
            int wave = waveManager != null ? waveManager.CurrentWave : 1;
            int maxWaves = waveManager != null ? waveManager.TotalWaves : 5;
            int enemies = waveManager != null ? waveManager.EnemiesRemaining : 0;

            float rightPad = 14f;
            float boxW = 182f;
            float boxH = 44f;
            Rect box = new Rect(Screen.width - boxW - rightPad, 12f, boxW, boxH);

            DrawRoundedPanel(box, _colNavyGlass, _colGold);

            // Left stacked metadata: OLEADA / ENEMIGOS: N
            DrawShadowedLabel(new Rect(box.x + 8f, box.y + 6f, 96f, 15f), "OLEADA", _waveHeaderStyle, _colSoftCyan);
            DrawShadowedLabel(new Rect(box.x + 8f, box.y + 21f, 96f, 16f), $"ENEMIGOS: {enemies}", _waveHeaderStyle, enemies > 0 ? _colCoral : _colSunWhite);

            // Right bold gold wave counter ("2/5")
            _waveBigNumberStyle.fontSize = 25;
            DrawShadowedLabel(new Rect(box.xMax - 74f, box.y + 4f, 64f, 36f), $"{wave}/{maxWaves}", _waveBigNumberStyle, _colGold);
        }

        private void DrawTopRightQuickBarAndAudioPopover()
        {
            if (audioSettings == null) audioSettings = FindAnyObjectByType<SalouAudioSettings>();
            if (coopLobbyUI == null) coopLobbyUI = FindAnyObjectByType<SalouCoopLobbyUI>();

            float rightPad = 14f;
            float y = 62f;
            float h = 24f;
            float gap = 6f;

            bool inRoom = coopManager != null && coopManager.IsInRoom;
            string roomLabel = inRoom
                ? $"SALA: {coopManager.RoomCode} ({coopManager.ConnectedPlayerCount}/4)"
                : "CO-OP [L]";
            float roomW = inRoom ? 132f : 78f;
            float audioW = 78f;
            float helpW = 36f;

            Rect helpRect = new Rect(Screen.width - rightPad - helpW, y, helpW, h);
            Rect roomRect = new Rect(helpRect.x - gap - roomW, y, roomW, h);
            Rect audioRect = new Rect(roomRect.x - gap - audioW, y, audioW, h);

            // [O] Audio Quick Pill
            if (DrawInteractivePill(audioRect, "Audio [O]", _showAudioOptions ? _colGold : _colTurquoise, _showAudioOptions))
            {
                ToggleAudioOptions(!_showAudioOptions);
            }

            // [L] Co-Op Room Quick Pill
            if (DrawInteractivePill(roomRect, roomLabel, inRoom ? _colGold : _colTurquoise, false))
            {
                if (_showAudioOptions) ToggleAudioOptions(false);
                if (coopLobbyUI != null) coopLobbyUI.SetLobbyOpen(true);
                else if (coopManager != null) coopManager.IsLobbyOpen = true;
            }

            // [H] Controls Reference Toggle Pill
            if (DrawInteractivePill(helpRect, "[H]", _showControls ? _colGold : _colTurquoise, _showControls))
            {
                _showControls = !_showControls;
            }

            // Sleek Floating Audio Options Popover directly below the Top-Right bar!
            if (_showAudioOptions)
            {
                float popW = 244f;
                float popH = 128f;
                Rect pop = new Rect(Screen.width - rightPad - popW, y + h + 8f, popW, popH);

                if (Event.current.type == EventType.Repaint)
                {
                    DrawRoundedPanel(pop, _colNavyDeep, _colGold);
                    DrawRect(new Rect(pop.x + 10f, pop.y + 1f, pop.width - 20f, 3f), _colTurquoise);
                    DrawShadowedLabel(new Rect(pop.x + 12f, pop.y + 8f, 170f, 18f), "OPCIONES DE AUDIO", _smallBoldStyle, _colGold);
                }

                // Close [X] button
                Rect closeBtn = new Rect(pop.xMax - 28f, pop.y + 6f, 22f, 20f);
                if (DrawInteractivePill(closeBtn, "X", _colCoral, false))
                {
                    ToggleAudioOptions(false);
                    return;
                }

                float musicVal = audioSettings != null ? audioSettings.musicVolume : 0.20f;
                float sfxVal = audioSettings != null ? audioSettings.sfxVolume : 0.95f;
                bool muted = audioSettings != null && audioSettings.allMuted;

                // Music Volume row
                if (Event.current.type == EventType.Repaint)
                {
                    DrawShadowedLabel(new Rect(pop.x + 12f, pop.y + 34f, 108f, 18f), $"MÚSICA: {Mathf.RoundToInt(musicVal * 100f)}%", _microBoldStyle, _colSoftCyan);
                }
                float newMusic = GUI.HorizontalSlider(new Rect(pop.x + 114f, pop.y + 37f, pop.width - 126f, 16f), musicVal, 0f, 1f);
                if (audioSettings != null && Mathf.Abs(newMusic - musicVal) > 0.002f)
                {
                    audioSettings.SetMusicVolume(newMusic);
                }

                // Voices / SFX Volume row
                if (Event.current.type == EventType.Repaint)
                {
                    DrawShadowedLabel(new Rect(pop.x + 12f, pop.y + 60f, 108f, 18f), $"VOCES/SFX: {Mathf.RoundToInt(sfxVal * 100f)}%", _microBoldStyle, _colSoftCyan);
                }
                float newSfx = GUI.HorizontalSlider(new Rect(pop.x + 114f, pop.y + 63f, pop.width - 126f, 16f), sfxVal, 0f, 1f);
                if (audioSettings != null && Mathf.Abs(newSfx - sfxVal) > 0.002f)
                {
                    audioSettings.SetSfxVolume(newSfx);
                }

                // Mute / Unmute + Done buttons
                Rect muteBtn = new Rect(pop.x + 12f, pop.y + 90f, 126f, 26f);
                if (DrawInteractivePill(muteBtn, muted ? "AUDIO: OFF" : "AUDIO: ON", muted ? _colCoral : _colEmerald, muted))
                {
                    if (audioSettings != null) audioSettings.SetAllMuted(!muted);
                }

                Rect okBtn = new Rect(muteBtn.xMax + 8f, pop.y + 90f, pop.width - 158f, 26f);
                if (DrawInteractivePill(okBtn, "LISTO [O]", _colGold, false))
                {
                    ToggleAudioOptions(false);
                }
            }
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

        // =====================================================================
        //  4. BOTTOM-LEFT: PROPUESTA 1 FRAMED GOLD COIN PILL + COMPACT DASH
        // =====================================================================

        private void DrawBottomLeftGoldAndSkills()
        {
            int gold = waveManager != null ? waveManager.Gold : 700;
            var loco = squadSwitcher != null ? squadSwitcher.ActiveLocomotion : null;
            var combat = squadSwitcher != null ? squadSwitcher.ActiveCombat : null;
            var weapon = combat != null ? combat.ActiveWeapon : null;

            bool compact = Screen.width < 900;

            // Propuesta 1 Bottom-Left Gold Coin Pill (`.p1-bl`)
            float goldW = compact ? 114f : 138f;
            float goldH = compact ? 38f : 44f;
            Rect goldBox = new Rect(14f, Screen.height - goldH - 12f, goldW, goldH);
            DrawRoundedPanel(goldBox, _colNavyGlass, _colGold);

            float coinSz = compact ? 24f : 28f;
            Rect coinRect = new Rect(goldBox.x + 9f, goldBox.y + (goldH - coinSz) * 0.5f, coinSz, coinSz);
            DrawCircle(coinRect, new Color(0.76f, 0.54f, 0.10f, 1f));
            DrawCircle(new Rect(coinRect.x + 3f, coinRect.y + 3f, coinRect.width - 6f, coinRect.height - 6f), _colGold);
            DrawCircleRing(coinRect, new Color(1f, 0.96f, 0.78f, 0.95f));
            DrawShadowedLabel(coinRect, "$", _smallCenterStyle, _colNavyDeep);

            _goldBigStyle.fontSize = compact ? 19 : 23;
            DrawShadowedLabel(new Rect(coinRect.xMax + 8f, goldBox.y + 2f, goldBox.width - coinSz - 20f, goldH - 4f), gold.ToString("N0"), _goldBigStyle, _colGold);

            // Compact Dash Gauge neatly stacked above the Gold Pill (hidden on tiny screens where joystick sits!)
            if (loco != null && !compact)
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
                    : "Esquivar [Ctrl/C] LISTO";
                DrawShadowedLabel(new Rect(dashRect.x + 6f, dashRect.y + 1f, dashRect.width - 10f, dashRect.height), dashTxt, _microBoldStyle, _colSunWhite);

                if (weapon != null)
                {
                    bool isCig = weapon is GiantCigaretteWeapon;
                    bool isNav = weapon is NavajillaWeapon;
                    Color skillCol = isCig ? _colEmber : (isNav ? new Color(0.92f, 0.96f, 1.0f, 1f) : (weapon.category == WeaponCategory.Magic ? _colTurquoise : _colGold));
                    string skillStr = $"LMB {weapon.primaryAbilityName} · RMB {weapon.secondaryAbilityName}";
                    DrawShadowedLabel(new Rect(14f, dashRect.y - 18f, 340f, 16f), skillStr, _microBoldStyle, skillCol);
                }
            }
        }

        // =====================================================================
        //  5. BOTTOM-CENTER: PROPUESTA 1 FLOATING SQUARE HOTBAR WITH ICONS
        // =====================================================================

        private void DrawBottomCenterOMD3Hotbar()
        {
            bool inTrapMode = trapPlacer != null && trapPlacer.IsInPlacementMode;
            int selectedTrap = trapPlacer != null ? trapPlacer.SelectedSlot : -1;
            int gold = waveManager != null ? waveManager.Gold : 700;

            WeaponBase weapon = squadSwitcher != null && squadSwitcher.ActiveCombat != null
                ? squadSwitcher.ActiveCombat.ActiveWeapon
                : null;

            bool compact = Screen.width < 900;
            float tileW = compact ? 52f : 64f;
            float tileH = compact ? 54f : 66f;
            float gap = compact ? 6f : 9f;
            float totalW = tileW * 5f + gap * 4f;
            float startX = (Screen.width - totalW) * 0.5f;
            float y = Screen.height - tileH - 12f;

            // Subtle trap-mode prompt only when placing traps so combat stays ultra clean!
            if (inTrapMode)
            {
                float hintW = Mathf.Min(totalW + 240f, Screen.width - 24f);
                Rect hintRect = new Rect((Screen.width - hintW) * 0.5f, y - 22f, hintW, 18f);
                bool isPrep = waveManager == null || waveManager.State == MatchState.Prep;
                string sellHint = isPrep ? "[X] Vender 100%" : "[X] Vender 50%×HP";
                string barricadeInfo = (selectedTrap == 0 && trapPlacer != null)
                    ? $"  ·  BARRICADAS: {trapPlacer.ActiveBarricadeCount} / {trapPlacer.MaxBarricadeCount}"
                    : "";
                string hintText = compact
                    ? $"TRAMPAS · [LMB] Poner · [V] Rotar{barricadeInfo}"
                    : $"MODO TRAMPAS:  [LMB] Colocar  ·  [V] Rotar 90°  ·  {sellHint}  ·  [RMB/B] Combate{barricadeInfo}";
                bool atCap = selectedTrap == 0 && trapPlacer != null && trapPlacer.ActiveBarricadeCount >= trapPlacer.MaxBarricadeCount;
                DrawShadowedLabel(hintRect, hintText, _microCenterStyle, atCap ? _colCoral : _colGold);
            }

            // Tile 0: Active Weapon [E]
            bool isCigarette = weapon is GiantCigaretteWeapon;
            bool isNavajilla = weapon is NavajillaWeapon;
            bool isMagic = weapon != null && weapon.category == WeaponCategory.Magic;
            Color wAccent = isCigarette ? _colEmber : (isNavajilla ? new Color(0.88f, 0.94f, 1.0f, 1f) : (isMagic ? _colTurquoise : _colGold));
            Texture2D wIcon = isCigarette ? _iconCigaretteTex : (isNavajilla ? _iconNavajillaTex : (isMagic ? _iconStaffTex : _iconSwordTex));
            string wName = isCigarette ? "Piti" : (isNavajilla ? "Navajilla" : (isMagic ? "Bastón" : "Espada"));
            string wFooter = weapon == null ? ""
                : (weapon.IsSecondaryChanneling ? "HUMO"
                    : (isCigarette ? "FUEGO"
                        : (isNavajilla ? (weapon.CanSecondary ? "MÓVIL" : $"{weapon.SecondaryCooldownRemaining:F1}s")
                            : (weapon.CanSecondary ? "LISTO" : $"{weapon.SecondaryCooldownRemaining:F1}s"))));

            Rect wRect = new Rect(startX, y, tileW, tileH);
            DrawHotbarTile(wRect, "E", wIcon, wName, wFooter, !inTrapMode, true, wAccent);
            if (!inTrapMode && weapon != null && !weapon.CanSecondary)
            {
                Rect meter = new Rect(wRect.x + 7f, wRect.yMax - 5f, wRect.width - 14f, 3f);
                DrawRect(meter, _colNavyDeep);
                meter.width *= 1f - weapon.SecondaryCooldownNormalized;
                if (meter.width > 0f) DrawRect(meter, wAccent);
            }

            // Tiles 1..4: Traps [6]..[9] with crisp procedural icons + cyan prices inside tile (exact Propuesta 1!)
            string[] keys = { "6", "7", "8", "9" };
            Texture2D[] icons = { _iconBarricadeTex, _iconSpikesTex, _iconSpringTex, _iconTarTex };
            string[] names = { "Barricada", "Pinchos", "Muelle", "Alquitrán" };
            int[] defaultCosts = { 100, 150, 325, 125 };

            for (int i = 0; i < 4; i++)
            {
                int cost = trapPlacer != null ? trapPlacer.GetTrapCost(i) : defaultCosts[i];
                bool selected = inTrapMode && selectedTrap == i;
                bool canAfford = gold >= cost;

                Rect r = new Rect(startX + (i + 1) * (tileW + gap), y, tileW, tileH);
                DrawHotbarTile(r, keys[i], icons[i], names[i], $"${cost}", selected, canAfford, _colEmber);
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
            DrawShadowedLabel(new Rect(rect.x + 1f, rect.yMax - 27f, rect.width - 2f, 14f), shortTitle, _microCenterStyle, _colSunWhite);
            Color footerCol = !canAfford ? _colCoral : (isActive && !footerText.StartsWith("$") ? _colEmber : _colCyanPrice);
            DrawShadowedLabel(new Rect(rect.x + 1f, rect.yMax - 15f, rect.width - 2f, 14f), footerText, _microCenterStyle, footerCol);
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
            float padY = 142f;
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
            if (trapPlacer == null || trapPlacer.AimedSellTrap == null) return;
            TrapBase trap = trapPlacer.AimedSellTrap;
            Rect r = new Rect((Screen.width - 270f) * 0.5f, Screen.height * 0.5f + 28f, 270f, 28f);
            DrawRoundedPanel(r, _colNavyGlass, _colGold);
            DrawShadowedLabel(r, $"[X] Vender {trap.trapName} (+${trap.SellRefundAmount})", _smallCenterStyle, _colGold);
        }

        private void DrawToast()
        {
            if (_toastTimer <= 0f || string.IsNullOrEmpty(_toastMessage)) return;
            float alpha = Mathf.Clamp01(_toastTimer / 0.45f);
            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);

            float toastY = HasActiveBoss() ? 140f : 124f;
            Rect r = new Rect((Screen.width - 420f) * 0.5f, toastY, 420f, 34f);
            DrawRoundedPanel(r, _colNavyDeep, _toastColor);
            DrawShadowedLabel(r, _toastMessage, _centerBoldStyle, _colSunWhite);

            GUI.color = prev;
        }

        private void DrawEndMatchOverlay(bool victory)
        {
            DrawRect(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.02f, 0.06f, 0.12f, 0.72f));

            float boxW = 470f;
            float boxH = 286f;
            Rect box = new Rect((Screen.width - boxW) * 0.5f, (Screen.height - boxH) * 0.5f, boxW, boxH);
            Color bannerCol = victory ? _colTurquoise : _colCoral;
            DrawRoundedPanel(box, _colNavyDeep, bannerCol);
            DrawRect(new Rect(box.x + 14f, box.y + 1f, box.width - 28f, 5f), bannerCol);

            DrawShadowedLabel(new Rect(box.x, box.y + 22f, box.width, 44f), victory ? "¡VICTORIA EN SALOU!" : "DERROTA", _bannerBigStyle, victory ? _colGold : _colCoral);

            string subtitle = victory
                ? "¡Has defendido La Terrassa del Nàutic de Port de Salou!"
                : "Los orcos han destruido la Grieta de La Terrassa del Nàutic.";
            DrawShadowedLabel(new Rect(box.x + 20f, box.y + 72f, box.width - 40f, 24f), subtitle, _smallCenterStyle, _colTurquoise);

            int kills = (waveManager != null ? waveManager.TotalKills : 0) + _practiceKOs;
            int splashes = (waveManager != null ? waveManager.HarborSplashes : 0) + _practiceSplashes;
            int wave = waveManager != null ? waveManager.CurrentWave : 1;
            int rift = waveManager != null ? waveManager.RiftHealth : 0;

            string stats =
                $"Oleadas alcanzadas:  {wave} / {(waveManager != null ? waveManager.TotalWaves : 5)}\n" +
                $"Enemigos eliminados:  {kills}\n" +
                $"Lanzados al mar (Splash KO):  {splashes}\n" +
                $"Salud de Grieta Nàutic:  {rift} / {(waveManager != null ? waveManager.MaxRiftHealth : 20)}";
            DrawShadowedLabel(new Rect(box.x + 40f, box.y + 112f, box.width - 80f, 96f), stats, _centerBoldStyle, _colSunWhite);

            Rect retryBtn = new Rect(box.x + 90f, box.yMax - 56f, box.width - 180f, 38f);
            DrawRoundedPanel(retryBtn, new Color(0.00f, 0.48f, 0.70f, 0.95f), _colGold);
            DrawShadowedLabel(retryBtn, "Pulsa [R] para Reintentar", _centerBoldStyle, _colSunWhite);
        }

        // =====================================================================
        //  CROSSHAIR & FLOATING ENEMY HEALTH BARS
        // =====================================================================

        private void DrawCrosshair()
        {
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;

            bool inTrapMode = trapPlacer != null && trapPlacer.IsInPlacementMode;
            WeaponBase activeWeapon = squadSwitcher != null && squadSwitcher.ActiveCombat != null
                ? squadSwitcher.ActiveCombat.ActiveWeapon
                : null;

            Color dotColor = inTrapMode
                ? _colEmerald
                : (activeWeapon is GiantCigaretteWeapon
                    ? _colEmber
                    : (activeWeapon is NavajillaWeapon
                        ? new Color(0.92f, 0.96f, 1.0f, 1f)
                        : (activeWeapon != null && activeWeapon.category == WeaponCategory.Magic
                            ? _colTurquoise
                            : _colGold)));

            float kick = _hitMarkerTimer > 0f ? (_hitMarkerKill ? 5.5f : 3.2f) * (_hitMarkerTimer / (_hitMarkerKill ? 0.28f : 0.16f)) : 0f;
            float dotSz = _hitMarkerTimer > 0f ? 6.5f : 5.0f;
            DrawRect(new Rect(cx - dotSz * 0.5f, cy - dotSz * 0.5f, dotSz, dotSz), _hitMarkerTimer > 0f ? (_hitMarkerKill ? _colCoral : _colGold) : dotColor);

            Color tickCol = new Color(1f, 1f, 1f, 0.80f);
            DrawRect(new Rect(cx - 12f - kick, cy - 1f, 6f, 2f), tickCol);
            DrawRect(new Rect(cx + 6f + kick, cy - 1f, 6f, 2f), tickCol);
            DrawRect(new Rect(cx - 1f, cy - 12f - kick, 2f, 6f), tickCol);
            DrawRect(new Rect(cx - 1f, cy + 6f + kick, 2f, 6f), tickCol);

            // Crisp diagonal X-Hitmarker expanding around the crosshair on every hit (coral-red on KO!)
            if (_hitMarkerTimer > 0f)
            {
                float norm = Mathf.Clamp01(_hitMarkerTimer / (_hitMarkerKill ? 0.28f : 0.16f));
                Color hm = _hitMarkerKill ? _colCoral : new Color(1f, 0.94f, 0.70f, 1f);
                hm.a = Mathf.Clamp01(norm * 1.4f);
                float spread = (_hitMarkerKill ? 8f : 6f) + (1f - norm) * 6f;
                int steps = _hitMarkerKill ? 6 : 5;
                for (int s = 0; s < steps; s++)
                {
                    float d = spread + s * 1.7f;
                    DrawRect(new Rect(cx - d - 1.2f, cy - d - 1.2f, 2.6f, 2.6f), hm);
                    DrawRect(new Rect(cx + d - 1.2f, cy - d - 1.2f, 2.6f, 2.6f), hm);
                    DrawRect(new Rect(cx - d - 1.2f, cy + d - 1.2f, 2.6f, 2.6f), hm);
                    DrawRect(new Rect(cx + d - 1.2f, cy + d - 1.2f, 2.6f, 2.6f), hm);
                }
            }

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

            for (int i = 0; i < _cachedEnemies.Count; i++)
            {
                var enemy = _cachedEnemies[i];
                // The interface bypasses Unity's destroyed-object null check.
                if (enemy is not MonoBehaviour behaviour || !behaviour || !behaviour.isActiveAndEnabled || enemy.IsDead) continue;

                float yOff = enemy is EnemyAgent agent ? agent.HealthBarHeight : 2.10f;
                Vector3 worldPos = enemy.EnemyTransform.position + Vector3.up * yOff;
                Vector3 screenPos = cam.WorldToScreenPoint(worldPos);
                if (screenPos.z <= 0.5f || screenPos.z > 44f) continue;

                float sx = screenPos.x;
                float sy = Screen.height - screenPos.y;
                if (sx < -50f || sx > Screen.width + 50f || sy < 0 || sy > Screen.height) continue;
                float scale = Mathf.Lerp(1f, 0.46f, Mathf.InverseLerp(8f, 44f, screenPos.z));
                float barW = (enemy.MaxHealth >= 300f ? 92f : 68f) * scale;
                float barH = Mathf.Round(9f * scale);

                Rect bg = new Rect(sx - barW * 0.5f, sy - barH * 0.5f, barW, barH);
                DrawRect(bg, _colNavyDeep);

                Color hpCol;
                if (enemy.IsBurning) hpCol = _colEmber;
                else if (enemy.IsSlowed) hpCol = _colTurquoise;
                else hpCol = Color.Lerp(_colCoral, _colEmerald, enemy.HealthNormalized);

                float fillW = Mathf.Max(0f, (bg.width - 2f) * enemy.HealthNormalized);
                if (fillW > 1f)
                {
                    DrawRect(new Rect(bg.x + 1f, bg.y + 1f, fillW, bg.height - 2f), hpCol);
                }
            }
        }

        // =====================================================================
        //  PROCEDURAL OMD3 UI DRAWING HELPERS & TEXTURE GENERATORS
        // =====================================================================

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

            // Crisp white OMD3 chevron outline frame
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

                    // Swirling OMD3 arcane rift flames + bright glowing core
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
