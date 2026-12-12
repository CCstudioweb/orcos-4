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

        // Animated 3D hero portraits (loaded from Assets/Resources/Portraits/)
        private readonly Texture2D[] _portraitsOpen = new Texture2D[5];
        private readonly Texture2D[] _portraitsBlink = new Texture2D[5];
        private float _blinkCycleTimer = 2.6f;
        private float _blinkClosedRemaining;

        // Jet Ski Tours Salou & Cambrils + OMD3 Palette (instance readonly -> zero mutable statics!)
        private readonly Color _colTurquoise = new Color(0.00f, 0.71f, 0.85f, 1f);
        private readonly Color _colRiftBlue = new Color(0.18f, 0.66f, 1.00f, 1f);
        private readonly Color _colCoral = new Color(0.93f, 0.29f, 0.23f, 1f);
        private readonly Color _colEmber = new Color(1.00f, 0.44f, 0.12f, 1f);
        private readonly Color _colNavyGlass = new Color(0.04f, 0.12f, 0.21f, 0.80f);
        private readonly Color _colNavyDeep = new Color(0.02f, 0.08f, 0.15f, 0.90f);
        private readonly Color _colGold = new Color(1.00f, 0.84f, 0.36f, 1f);
        private readonly Color _colEmerald = new Color(0.20f, 0.88f, 0.50f, 1f);
        private readonly Color _colSunWhite = new Color(0.98f, 0.99f, 1.00f, 1f);

        // Procedural UI Textures (all created in Awake, destroyed in OnDestroy)
        private Texture2D _whiteTex;
        private Texture2D _roundedCardTex;
        private Texture2D _roundedBorderTex;
        private Texture2D _circleTex;
        private Texture2D _circleRingTex;
        private Texture2D _riftOrbTex;
        private Texture2D _chevronFillTex;
        private Texture2D _chevronFrameTex;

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

        private bool _showControls = true;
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
        }

        private void Start()
        {
            if (squadSwitcher == null) squadSwitcher = FindAnyObjectByType<HeroSquadSwitcher>();
            if (orbitCamera == null && Camera.main != null) orbitCamera = Camera.main.GetComponent<ThirdPersonOrbitCamera>();
            if (waveManager == null) waveManager = FindAnyObjectByType<SalouWaveManager>();
            if (trapPlacer == null) trapPlacer = FindAnyObjectByType<TrapPlacerController>();
            if (coopManager == null) coopManager = FindAnyObjectByType<SalouCoopManager>();

            for (int i = 0; i < 5; i++)
            {
                _portraitsOpen[i] = Resources.Load<Texture2D>($"Portraits/Portrait_{i}_Open");
                _portraitsBlink[i] = Resources.Load<Texture2D>($"Portraits/Portrait_{i}_Blink");
            }

            // Auto-hide large production controls reference on compact/mobile viewports
            if (Screen.width < 960 || Application.isMobilePlatform)
            {
                _showControls = false;
            }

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
            if (kb != null && kb.hKey.wasPressedThisFrame)
            {
                _showControls = !_showControls;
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

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (coopManager == null) coopManager = FindAnyObjectByType<SalouCoopManager>();
            // Never draw in-game HUD behind or over the Co-Op Lobby modal!
            if (coopManager != null && coopManager.IsLobbyOpen) return;

            GUI.depth = 0;
            EnsureStyles();

            DrawEnemyHealthBars();
            DrawClosestEnemyIndicator();
            DrawCrosshair();

            // Exact Orcs Must Die! 3 spatial architecture:
            DrawTopLeftPortraitAndControls();   // 1. Portrait + Chevron HP/Mana + Production Controls List
            DrawTopCenterRiftOrb();             // 2. Iconic Glowing Blue Rift Orb + Prep Banner
            DrawTopRightWaveCounter();          // 3. Open Arcade "OLEADAS 1/5" + Enemies
            DrawBottomLeftGoldAndSkills();      // 4. Big Gold Coin Counter + Dash + Active Skills
            DrawBottomCenterOMD3Hotbar();       // 5. Open Floating Square Loadout Tiles + $Cost below

            DrawSellPrompt();
            DrawToast();

            if (waveManager != null && (waveManager.State == MatchState.Victory || waveManager.State == MatchState.Defeat))
            {
                DrawEndMatchOverlay(waveManager.State == MatchState.Victory);
            }
        }

        // =====================================================================
        //  1. TOP-LEFT: OMD3 HERO MEDALLION + CHEVRON HP/MANA + CONTROLS [H]
        // =====================================================================

        private void DrawTopLeftPortraitAndControls()
        {
            var loco = squadSwitcher != null ? squadSwitcher.ActiveLocomotion : null;
            var combat = squadSwitcher != null ? squadSwitcher.ActiveCombat : null;
            var weapon = combat != null ? combat.ActiveWeapon : null;

            string heroName = loco != null ? loco.heroName : "Héroe";
            string initials = GetHeroInitials(heroName);
            int heroIdx = squadSwitcher != null ? squadSwitcher.ActiveHeroIndex : 0;

            Color[] heroAuras =
            {
                new Color(0.18f, 0.52f, 0.85f, 1f), // Javier
                new Color(0.18f, 0.62f, 0.34f, 1f), // David
                new Color(0.76f, 0.44f, 0.16f, 1f), // Nacho
                new Color(0.86f, 0.24f, 0.16f, 1f), // Mihail (Crimson Winston energy!)
                new Color(0.92f, 0.48f, 0.10f, 1f), // Vadillo
            };
            Color aura = heroAuras[Mathf.Clamp(heroIdx, 0, heroAuras.Length - 1)];

            // Circular Hero Medallion (74x74 at top-left, exact OMD3 placement with live animated 3D hero portrait!)
            Rect medallion = new Rect(12f, 10f, 74f, 74f);
            DrawCircle(medallion, _colNavyDeep);
            DrawCircle(new Rect(medallion.x + 4f, medallion.y + 4f, medallion.width - 8f, medallion.height - 8f), aura * 0.85f);

            int clampedIdx = Mathf.Clamp(heroIdx, 0, 4);
            Texture2D portraitTex = (_blinkClosedRemaining > 0f && _portraitsBlink[clampedIdx] != null)
                ? _portraitsBlink[clampedIdx]
                : _portraitsOpen[clampedIdx];

            if (portraitTex != null)
            {
                // Subtle alive breathing scale & idle head bob inside the circular portrait frame
                float breathe = Mathf.Sin(Time.time * 2.5f);
                float pad = 4.5f - breathe * 0.65f;
                float bobY = breathe * 1.1f;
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

            DrawCircleRing(medallion, _colSunWhite);
            DrawCircleRing(new Rect(medallion.x + 2f, medallion.y + 2f, medallion.width - 4f, medallion.height - 4f), _colTurquoise);

            // Compact height pill cleanly pinned to bottom rim of portrait (never covers face!)
            string heightTxt = loco != null ? $"{loco.realHeightMeters:F2}m" : "";
            if (!string.IsNullOrEmpty(heightTxt))
            {
                Rect hPill = new Rect(medallion.x + 13f, medallion.yMax - 14f, medallion.width - 26f, 15f);
                DrawRoundedPanel(hPill, _colNavyDeep, _colGold);
                DrawShadowedLabel(hPill, heightTxt, _microCenterStyle, _colGold);
            }

            // Pointed Chevron HP Bar (Coral-Red, top) & Mana Bar (Electric Turquoise, below) extending right from portrait!
            float barX = medallion.xMax - 6f;
            float maxBarW = Mathf.Clamp(Screen.width * 0.24f, 156f, 206f);
            Rect hpRect = new Rect(barX, 16f, maxBarW, 22f);
            DrawChevronBar(hpRect, 1.0f, _colCoral, heroName.ToUpperInvariant());

            float manaFrac = combat != null ? combat.ManaNormalized : 1f;
            int curMana = combat != null ? Mathf.RoundToInt(combat.CurrentMana) : 100;
            int maxMana = combat != null ? Mathf.RoundToInt(combat.MaxMana) : 100;
            bool blowing = weapon != null && weapon.IsSecondaryChanneling;
            Rect manaRect = new Rect(barX, 42f, maxBarW - 22f, 20f);
            Color manaCol = blowing ? new Color(0.28f, 0.94f, 1.0f, 1f) : _colTurquoise;
            DrawChevronBar(manaRect, manaFrac, manaCol, blowing ? $"MANÁ {curMana} (HUMO)" : $"MANÁ {curMana}/{maxMana}");

            // Score / Splashes readout right underneath the bars (exact OMD3 "SCORE: 5,332" spot!)
            int kills = (waveManager != null ? waveManager.TotalKills : 0) + _practiceKOs;
            int splashes = (waveManager != null ? waveManager.HarborSplashes : 0) + _practiceSplashes;
            DrawShadowedLabel(new Rect(barX + 8f, 65f, 218f, 18f), $"BAJAS: {kills}  ·  AL MAR: {splashes}", _smallBoldStyle, _colGold);

            // Compact 1-5 Hero Switcher Pills neatly aligned at y = 90px
            string[] shortNames = { "1:Jav", "2:Dav", "3:Nac", "4:Mih", "5:Vad" };
            float pillW = 48f;
            for (int i = 0; i < 5; i++)
            {
                bool active = (heroIdx == i);
                Rect r = new Rect(14f + i * (pillW + 4f), 90f, pillW, 19f);
                Color bg = active ? (i == 3 ? _colCoral : _colTurquoise) : _colNavyGlass;
                DrawRoundedPanel(r, bg, active ? _colSunWhite : new Color(0.18f, 0.44f, 0.60f, 0.65f));
                DrawShadowedLabel(r, shortNames[i], _microCenterStyle, _colSunWhite);
            }

            // Production Controls Reference List right below the portrait block (y = 116px, toggle with [H])!
            if (_showControls)
            {
                Rect panel = new Rect(14f, 116f, 268f, 204f);
                DrawRoundedPanel(panel, _colNavyGlass, _colTurquoise);
                DrawRect(new Rect(panel.x + 10f, panel.y + 1f, 84f, 3f), _colCoral);
                DrawRect(new Rect(panel.x + 94f, panel.y + 1f, panel.width - 104f, 3f), _colTurquoise);

                DrawShadowedLabel(new Rect(panel.x + 10f, panel.y + 6f, 96f, 18f), "ORCOS 4", _brandBoldStyle, _colCoral);
                DrawShadowedLabel(new Rect(panel.x + 116f, panel.y + 6f, 142f, 18f), "CONTROLES [H]", _brandBoldStyle, _colTurquoise);

                string lines =
                    "WASD: Mover   |   Espacio: Saltar\n" +
                    "Shift: Correr   |   Ctrl/C: Esquivar\n" +
                    "LMB: Ataque / Estocada Fuego\n" +
                    "RMB: Especial / Mantener Humo\n" +
                    "E / Q / Rueda: Cambiar Arma (3)\n" +
                    "1 - 5: Cambiar Héroe (4=Mihail)\n" +
                    "6-9 / B: Trampas   |   V: Rotar 90°\n" +
                    "X: Vender trampa (75% Oro)\n" +
                    "G: Oleada   |   L: Sala Co-Op\n" +
                    "Tab: Ratón   |   M: Panel Táctil";
                DrawShadowedLabel(new Rect(panel.x + 10f, panel.y + 26f, panel.width - 18f, panel.height - 32f), lines, _bodyStyle, new Color(0.92f, 0.97f, 1.0f));
            }
        }

        // =====================================================================
        //  2. TOP-CENTER: ICONIC OMD3 GLOWING BLUE RIFT ORB + PREP PROMPT
        // =====================================================================

        private void DrawTopCenterRiftOrb()
        {
            int riftHp = waveManager != null ? waveManager.RiftHealth : 20;
            int maxRift = waveManager != null ? waveManager.MaxRiftHealth : 20;
            float frac = maxRift > 0 ? Mathf.Clamp01(riftHp / (float)maxRift) : 0f;

            float orbSize = 72f;
            Rect orbRect = new Rect((Screen.width - orbSize) * 0.5f, 8f, orbSize, orbSize);

            // Subtle breathing glow on the blue Rift vortex orb (shifts coral-tinted when Rift is critical!)
            float pulse = 0.92f + Mathf.Sin(Time.time * 3.6f) * 0.08f;
            Color orbTint = frac > 0.35f ? _colRiftBlue : Color.Lerp(_colCoral, _colRiftBlue, 0.35f);
            Color prev = GUI.color;
            GUI.color = new Color(orbTint.r, orbTint.g, orbTint.b, pulse);
            if (_riftOrbTex != null) GUI.DrawTexture(orbRect, _riftOrbTex);
            GUI.color = prev;

            // Huge bold white Rift HP number right inside the glowing blue orb (exact OMD3 "14" orb!)
            DrawShadowedLabel(new Rect(orbRect.x, orbRect.y + 12f, orbRect.width, 40f), riftHp.ToString(), _bigOrbNumberStyle, _colSunWhite);
            DrawShadowedLabel(new Rect(orbRect.x - 24f, orbRect.yMax - 8f, orbRect.width + 48f, 16f), "GRIETA NÀUTIC", _microCenterStyle, new Color(0.76f, 0.95f, 1.0f));

            // Pulsing Prep Prompt neatly below the Rift orb during Prep Phase (clamped for narrow/mobile viewports!)
            if (waveManager != null && waveManager.State == MatchState.Prep)
            {
                int wave = waveManager.CurrentWave;
                float prepPulse = 0.82f + Mathf.Sin(Time.time * 5.0f) * 0.16f;
                float prepW = Mathf.Min(432f, Screen.width - 28f);
                Rect prep = new Rect((Screen.width - prepW) * 0.5f, orbRect.yMax + 12f, prepW, 28f);
                DrawRoundedPanel(prep, new Color(0.06f, 0.38f, 0.24f, 0.90f * prepPulse), _colEmerald);
                string prepTxt = prepW < 340f
                    ? $"PREP ({Mathf.CeilToInt(waveManager.PrepTimeRemaining)}s) — [G] Oleada {wave}"
                    : $"PREPARACIÓN ({Mathf.CeilToInt(waveManager.PrepTimeRemaining)}s) — Pulsa [G] para lanzar Oleada {wave}";
                DrawShadowedLabel(prep, prepTxt, _smallCenterStyle, _colSunWhite);
            }
        }

        // =====================================================================
        //  3. TOP-RIGHT: ICONIC OMD3 OPEN "OLEADAS 1/5" + ENEMIES COUNTER
        // =====================================================================

        private void DrawTopRightWaveCounter()
        {
            int wave = waveManager != null ? waveManager.CurrentWave : 1;
            int maxWaves = waveManager != null ? waveManager.TotalWaves : 5;
            int enemies = waveManager != null ? waveManager.EnemiesRemaining : 0;

            float rightPad = 24f;
            float blockW = 190f;
            float x = Screen.width - blockW - rightPad;

            // Clean open OMD3 typography (exact "WAVES / 6/6" look, zero bulky box!)
            DrawShadowedLabel(new Rect(x, 12f, blockW, 18f), "OLEADAS", _waveHeaderStyle, _colTurquoise);
            DrawShadowedLabel(new Rect(x, 26f, blockW, 38f), $"{wave}/{maxWaves}", _waveBigNumberStyle, _colSunWhite);

            // Compact Enemy Counter Pill directly below
            Rect enBadge = new Rect(Screen.width - 146f - rightPad, 68f, 146f, 24f);
            Color enBg = enemies > 0 ? new Color(0.50f, 0.12f, 0.11f, 0.86f) : _colNavyGlass;
            DrawRoundedPanel(enBadge, enBg, enemies > 0 ? _colCoral : _colTurquoise);
            DrawShadowedLabel(enBadge, $"ENEMIGOS:  {enemies}", _smallCenterStyle, _colSunWhite);
        }

        // =====================================================================
        //  4. BOTTOM-LEFT: ICONIC OMD3 GOLD COUNTER + DASH + ACTIVE SKILLS
        // =====================================================================

        private void DrawBottomLeftGoldAndSkills()
        {
            int gold = waveManager != null ? waveManager.Gold : 700;
            var loco = squadSwitcher != null ? squadSwitcher.ActiveLocomotion : null;
            var combat = squadSwitcher != null ? squadSwitcher.ActiveCombat : null;
            var weapon = combat != null ? combat.ActiveWeapon : null;

            float baseY = Screen.height - 96f;

            // Active Weapon Ability Hint right above Dash & Gold
            if (weapon != null)
            {
                bool isCig = weapon is GiantCigaretteWeapon;
                Color skillCol = isCig ? _colEmber : (weapon.category == WeaponCategory.Magic ? _colTurquoise : _colGold);
                string skillStr = $"LMB {weapon.primaryAbilityName}   ·   RMB {weapon.secondaryAbilityName}";
                DrawShadowedLabel(new Rect(18f, baseY - 12f, 360f, 18f), skillStr, _microBoldStyle, skillCol);
            }

            // Compact Dash Gauge
            if (loco != null)
            {
                Rect dashRect = new Rect(18f, baseY + 10f, 210f, 18f);
                DrawRoundedPanel(dashRect, _colNavyDeep, _colEmerald);
                float ready = 1f - loco.DashCooldownNormalized;
                float fillW = Mathf.Max(0f, (dashRect.width - 4f) * ready);
                if (fillW > 2f)
                {
                    DrawRect(new Rect(dashRect.x + 2f, dashRect.y + 2f, fillW, dashRect.height - 4f), _colEmerald * (ready >= 0.99f ? 0.82f : 0.45f));
                }
                string dashTxt = loco.DashCooldownRemaining > 0.05f
                    ? $"Esquivar ({loco.DashCooldownRemaining:F1}s)"
                    : "Esquivar [Ctrl / C]  LISTO";
                DrawShadowedLabel(new Rect(dashRect.x + 6f, dashRect.y + 1f, dashRect.width - 10f, dashRect.height), dashTxt, _microBoldStyle, _colSunWhite);
            }

            // Iconic OMD3 Bottom-Left Gold Coin Emblem + Large Bold Gold Number (like "4,182" in OMD3!)
            Rect coinRect = new Rect(18f, Screen.height - 54f, 34f, 34f);
            DrawCircle(coinRect, new Color(0.76f, 0.54f, 0.10f, 1f));
            DrawCircle(new Rect(coinRect.x + 4f, coinRect.y + 4f, coinRect.width - 8f, coinRect.height - 8f), _colGold);
            DrawCircleRing(coinRect, _colSunWhite);
            DrawShadowedLabel(coinRect, "$", _titleStyle, _colNavyDeep);

            DrawShadowedLabel(new Rect(coinRect.xMax + 8f, Screen.height - 56f, 180f, 38f), gold.ToString("N0"), _goldBigStyle, _colSunWhite);
        }

        // =====================================================================
        //  5. BOTTOM-CENTER: ICONIC OMD3 OPEN FLOATING SQUARE HOTBAR
        // =====================================================================

        private void DrawBottomCenterOMD3Hotbar()
        {
            bool inTrapMode = trapPlacer != null && trapPlacer.IsInPlacementMode;
            int selectedTrap = trapPlacer != null ? trapPlacer.SelectedSlot : -1;
            int gold = waveManager != null ? waveManager.Gold : 700;

            WeaponBase weapon = squadSwitcher != null && squadSwitcher.ActiveCombat != null
                ? squadSwitcher.ActiveCombat.ActiveWeapon
                : null;

            float tileSize = Screen.width < 900 ? 54f : 68f;
            float gap = Screen.width < 900 ? 6f : 10f;
            float totalW = tileSize * 5f + gap * 4f;
            float startX = (Screen.width - totalW) * 0.5f;
            float y = Screen.height - tileSize - 26f;

            // Subtle single-line mode hint cleanly above the tiles (never overflows screen!)
            float hintW = Mathf.Min(totalW + 180f, Screen.width - 24f);
            Rect hintRect = new Rect((Screen.width - hintW) * 0.5f, y - 24f, hintW, 18f);
            string hintText = Screen.width < 900
                ? (inTrapMode ? "TRAMPAS · [LMB] Poner · [V] Rotar · [B] Combate" : "[LMB] Ataque · [RMB] Especial · [E] Arma")
                : (inTrapMode
                    ? "MODO TRAMPAS:  [LMB] Colocar  ·  [V] Rotar 90°  ·  [X] Vender 75%  ·  [RMB/B] Combate"
                    : "MODO COMBATE:  [LMB] Ataque  ·  [RMB] Especial  ·  [E/Q] Arma  ·  [6-9/B] Trampas");
            DrawShadowedLabel(hintRect, hintText, _microCenterStyle, inTrapMode ? _colGold : new Color(0.84f, 0.96f, 1.0f));

            // Tile 0: Active Weapon [E]
            bool isCigarette = weapon is GiantCigaretteWeapon;
            bool isMagic = weapon != null && weapon.category == WeaponCategory.Magic;
            Color wAccent = isCigarette ? _colEmber : (isMagic ? _colTurquoise : _colGold);
            string wGlyph = isCigarette ? "CIG" : (isMagic ? "MAG" : "ESP");
            string wName = isCigarette ? "Cigarrillo" : (isMagic ? "Bastón" : "Espada");
            string wFooter = weapon == null ? "" : weapon.IsSecondaryChanneling ? "Activo"
                : weapon.CanSecondary ? "Especial" : $"{weapon.SecondaryCooldownRemaining:F1} s";

            Rect wRect = new Rect(startX, y, tileSize, tileSize);
            DrawHotbarTile(wRect, "E", wGlyph, wName, wFooter, !inTrapMode, true, wAccent);
            if (!inTrapMode && weapon != null && !weapon.CanSecondary)
            {
                Rect meter = new Rect(wRect.x + 7f, wRect.yMax - 7f, wRect.width - 14f, 3f);
                DrawRect(meter, _colNavyDeep);
                meter.width *= 1f - weapon.SecondaryCooldownNormalized;
                if (meter.width > 0f) DrawRect(meter, wAccent);
            }

            // Tiles 1..4: Traps [6]..[9] with crisp $100 / $150 / $200 / $125 directly below each tile (exact OMD3!)
            string[] keys = { "6", "7", "8", "9" };
            string[] glyphs = { "BAR", "PIN", "MUE", "ALQ" };
            string[] names = { "Barricada", "Pinchos", "Muelle", "Alquitrán" };
            int[] defaultCosts = { 100, 150, 200, 125 };
            Color[] accents =
            {
                _colGold,
                new Color(0.86f, 0.92f, 0.98f),
                _colTurquoise,
                new Color(0.68f, 0.44f, 0.96f)
            };

            for (int i = 0; i < 4; i++)
            {
                int cost = trapPlacer != null ? trapPlacer.GetTrapCost(i) : defaultCosts[i];
                bool selected = inTrapMode && selectedTrap == i;
                bool canAfford = gold >= cost;

                Rect r = new Rect(startX + (i + 1) * (tileSize + gap), y, tileSize, tileSize);
                DrawHotbarTile(r, keys[i], glyphs[i], names[i], $"${cost}", selected, canAfford, accents[i]);
            }
        }

        private void DrawHotbarTile(
            Rect rect,
            string keyLabel,
            string iconGlyph,
            string shortTitle,
            string footerText,
            bool isActive,
            bool canAfford,
            Color accent)
        {
            Color tileBg = isActive
                ? new Color(accent.r * 0.28f + 0.04f, accent.g * 0.28f + 0.12f, accent.b * 0.28f + 0.20f, 0.92f)
                : (canAfford ? _colNavyGlass : new Color(0.28f, 0.08f, 0.09f, 0.78f));
            Color borderCol = isActive
                ? accent
                : (canAfford ? new Color(0.65f, 0.84f, 0.96f, 0.55f) : _colCoral);

            DrawRoundedPanel(rect, tileBg, borderCol);
            if (isActive)
            {
                // Luminous OMD3 double highlight border on active slot
                DrawRect(new Rect(rect.x + 8f, rect.y + 1f, rect.width - 16f, 3f), accent);
            }

            // Small key number in top-left corner of tile (exact OMD3 tile style!)
            DrawShadowedLabel(new Rect(rect.x + 5f, rect.y + 3f, 20f, 16f), keyLabel, _microBoldStyle, isActive ? accent : _colSunWhite);

            // Stylized center emblem pill + label
            Rect emblem = new Rect(rect.x + 15f, rect.y + 16f, rect.width - 30f, 24f);
            DrawRoundedPanel(emblem, new Color(accent.r * 0.35f, accent.g * 0.35f, accent.b * 0.35f, 0.85f), accent);
            DrawShadowedLabel(emblem, iconGlyph, _smallCenterStyle, _colSunWhite);

            DrawShadowedLabel(new Rect(rect.x + 2f, rect.yMax - 20f, rect.width - 4f, 17f), shortTitle, _microCenterStyle, _colSunWhite);

            // Crisp gold cost / footer directly underneath the square tile (exact "$300 $600 $700" OMD3 look!)
            Color footerCol = !canAfford ? _colCoral : (footerText.StartsWith("$") ? _colTurquoise : _colGold);
            DrawShadowedLabel(new Rect(rect.x - 4f, rect.yMax + 2f, rect.width + 8f, 18f), footerText, _smallCenterStyle, footerCol);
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

            Rect r = new Rect((Screen.width - 420f) * 0.5f, 124f, 420f, 34f);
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
                    : (activeWeapon != null && activeWeapon.category == WeaponCategory.Magic
                        ? _colTurquoise
                        : _colGold));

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
    }
}
