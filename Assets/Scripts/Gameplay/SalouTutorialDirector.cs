using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Guided first match: map presentation, then one objective at a time detected from real play
    /// (movement, camera, attacks, special, weapon swap, trap placement, ready vote, first wave).
    /// Solo only; the match itself is a normal Turista run that simply continues afterwards.
    /// </summary>
    public sealed class SalouTutorialDirector : MonoBehaviour
    {
        public const string CompletedPrefKey = "orcos4.tutorial.done";
        public static bool HasCompleted => PlayerPrefs.GetInt(CompletedPrefKey, 0) == 1;

        public bool IsActive => _active;

        private enum Step { Presentation, Move, Look, Attack, Special, Swap, Trap, Ready, Defend, Done }

        private struct StepText
        {
            public string Title, Desktop, Touch;
        }

        private readonly StepText[] Texts =
        {
            new() { Title = "PRESENTACIÓN DEL MAPA", Desktop = "", Touch = "" },
            new() { Title = "MUÉVETE",
                Desktop = "Camina con [W] [A] [S] [D]. Mantén [Shift] para correr y [Espacio] para saltar.",
                Touch = "Usa el joystick de la izquierda para caminar por el muelle." },
            new() { Title = "MIRA A TU ALREDEDOR",
                Desktop = "Mueve el ratón para girar la cámara. Apuntas hacia donde miras.",
                Touch = "Desliza el dedo por la mitad derecha de la pantalla para girar la cámara." },
            new() { Title = "ATACA",
                Desktop = "Haz clic izquierdo para atacar. Da tres golpes.",
                Touch = "Pulsa el botón ATAQUE tres veces." },
            new() { Title = "ATAQUE ESPECIAL",
                Desktop = "Clic derecho: el especial de tu arma. Gasta maná (la barra azul), que se recarga solo.",
                Touch = "Pulsa FUEGO para lanzar el especial de tu arma. Gasta maná." },
            new() { Title = "CAMBIA DE ARMA",
                Desktop = "Cambia de arma con [Q] / [E] o la rueda del ratón. Cada héroe lleva cuatro.",
                Touch = "Pulsa ARMA para pasar a la siguiente. Cada héroe lleva cuatro." },
            new() { Title = "COLOCA UNA TRAMPA",
                Desktop = "Pulsa [6] para elegir la Barricada y colócala sobre las flechas doradas con clic izquierdo. [V] la gira.",
                Touch = "Pulsa TRAMPAS, elige la Barricada y tócala sobre las flechas doradas." },
            new() { Title = "¡A POR LA OLEADA!",
                Desktop = "Cuando tengas tus defensas, pulsa [G] para empezar la primera oleada.",
                Touch = "Cuando tengas tus defensas, pulsa LISTO para empezar la primera oleada." },
            new() { Title = "DEFIENDE LA FISURA",
                Desktop = "Que nadie llegue a la fisura. Tirarlos al agua da oro extra.",
                Touch = "Que nadie llegue a la fisura. Tirarlos al agua da oro extra." },
            new() { Title = "¡TUTORIAL COMPLETADO!",
                Desktop = "Entre oleadas compra más trampas y véndelas con [X]. Quedan cuatro oleadas: Jordi Uget te espera en la quinta.",
                Touch = "Entre oleadas compra más trampas. Quedan cuatro oleadas: Jordi Uget te espera en la quinta." },
        };

        private SalouWaveManager _wave;
        private SalouMapIntroCinematic _intro;
        private SalouCoopManager _coop;
        private HeroSquadSwitcher _squad;
        private SalouPortPathfinder _nav;

        private bool _active;
        private Step _step;
        private float _stepTime, _celebrate, _doneTimer;
        private Vector3 _startPos;
        private float _lastYaw, _yawTravel;
        private int _attacks, _startWeapon, _startTraps;
        private bool _primaryWasCooling, _secondaryWasBusy;
        private float _lastMana;
        private Vector3 _trapHint;
        private bool _hasTrapHint;

        private AudioSource _sfx;
        private AudioClip _stepClip, _doneClip;
        private Texture2D _ring;
        private GUIStyle _kicker, _title, _body;
        private Font _heavy, _bold, _regular;

        private static readonly Color Gold = new(1f, .84f, .36f);
        private static readonly Color Teal = new(.15f, .91f, .93f);
        private static readonly Color Emerald = new(.2f, .88f, .5f);
        private static readonly Color Panel = new(.02f, .075f, .14f, .9f);

        private void Awake()
        {
            _wave = GetComponent<SalouWaveManager>();
            _heavy = Resources.Load<Font>("Type/BarlowCondensed-BlackItalic");
            _bold = Resources.Load<Font>("Type/BarlowCondensed-Bold");
            _regular = Resources.Load<Font>("Type/Barlow-SemiBold");
            _stepClip = Resources.Load<AudioClip>("Audio/SFX_PortPoint");
            _doneClip = Resources.Load<AudioClip>("Audio/SFX_PortFinish");
            _sfx = gameObject.AddComponent<AudioSource>();
            _sfx.playOnAwake = false;
            _sfx.spatialBlend = 0f;
            _ring = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float d = Mathf.Sqrt((x - 31.5f) * (x - 31.5f) + (y - 31.5f) * (y - 31.5f)) / 31.5f;
                _ring.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(1f - Mathf.Abs(d - .8f) / .12f)));
            }
            _ring.Apply(false, true);
        }

        private void OnDestroy()
        {
            if (_ring) Destroy(_ring);
        }

        private void Resolve()
        {
            if (!_intro) _intro = GetComponent<SalouMapIntroCinematic>();
            if (!_coop) _coop = FindAnyObjectByType<SalouCoopManager>();
            if (!_squad) _squad = FindAnyObjectByType<HeroSquadSwitcher>();
            if (!_nav) _nav = FindAnyObjectByType<SalouPortPathfinder>();
        }

        /// <summary>Arms the tutorial for the next match start (called from the title menu).</summary>
        public void Begin()
        {
            Resolve();
            if (_coop && _coop.IsInRoom) return;
            if (_wave && !_wave.MatchStarted) _wave.SetDifficulty(SalouDifficulty.Turista);
            if (_intro) _intro.RequestOnNextMatch();
            _active = true;
            _hasTrapHint = false;
            Enter(Step.Presentation);
        }

        public void Cancel()
        {
            _active = false;
        }

        private void Enter(Step step)
        {
            _step = step;
            _stepTime = 0f;
            var combat = _squad ? _squad.ActiveCombat : null;
            var hero = _squad ? _squad.ActiveHeroObject : null;
            if (hero) _startPos = hero.transform.position;
            if (Camera.main) _lastYaw = Camera.main.transform.eulerAngles.y;
            _yawTravel = 0f;
            _attacks = 0;
            _startWeapon = combat ? combat.ActiveWeaponIndex : 0;
            _startTraps = _wave ? _wave.PlacedTrapCount : 0;
            _lastMana = combat ? combat.CurrentMana : 0f;
            _primaryWasCooling = _secondaryWasBusy = true; // need a fresh press after entering the step
            if (step == Step.Done)
            {
                _doneTimer = 8f;
                PlayerPrefs.SetInt(CompletedPrefKey, 1);
                PlayerPrefs.Save();
                if (_sfx && _doneClip) _sfx.PlayOneShot(_doneClip, .7f);
            }
        }

        private void Advance()
        {
            _celebrate = .9f;
            if (_sfx && _stepClip) _sfx.PlayOneShot(_stepClip, .55f);
            Enter(_step + 1);
        }

        private void Update()
        {
            if (!_active) return;
            Resolve();
            if (_coop && _coop.IsInRoom) { _active = false; return; }
            float dt = Time.unscaledDeltaTime;
            if (_celebrate > 0f) _celebrate -= dt;
            if (_coop && _coop.IsLobbyOpen) return;
            if (_intro && _intro.IsPlaying) return;
            _stepTime += dt;

            var kb = Keyboard.current;
            if (kb != null && kb.tKey.wasPressedThisFrame && _step != Step.Done) { Enter(Step.Done); return; }

            if (_wave && _wave.MatchOver && _step < Step.Done) { Enter(Step.Done); return; }
            // Started the wave early: jump straight to the defence objective.
            if (_wave && _wave.State == MatchState.WaveActive && _step < Step.Defend) { Enter(Step.Defend); return; }

            var combat = _squad ? _squad.ActiveCombat : null;
            var weapon = combat ? combat.ActiveWeapon : null;
            switch (_step)
            {
                case Step.Presentation:
                    if (_wave && _wave.MatchStarted) Enter(Step.Move);
                    break;
                case Step.Move:
                    if (Progress() >= 1f) Advance();
                    break;
                case Step.Look:
                    if (Camera.main)
                    {
                        float yaw = Camera.main.transform.eulerAngles.y;
                        _yawTravel += Mathf.Abs(Mathf.DeltaAngle(_lastYaw, yaw));
                        _lastYaw = yaw;
                    }
                    if (Progress() >= 1f) Advance();
                    break;
                case Step.Attack:
                    if (weapon)
                    {
                        bool cooling = weapon.PrimaryCooldownRemaining > 0f;
                        if (cooling && !_primaryWasCooling) _attacks++;
                        _primaryWasCooling = cooling;
                    }
                    if (_attacks >= 3) Advance();
                    break;
                case Step.Special:
                    if (weapon && combat)
                    {
                        bool busy = weapon.SecondaryCooldownRemaining > 0f || weapon.IsSecondaryChanneling;
                        bool spent = combat.CurrentMana < _lastMana - .5f;
                        _lastMana = combat.CurrentMana;
                        if ((busy && !_secondaryWasBusy) || spent) { Advance(); break; }
                        _secondaryWasBusy = busy;
                    }
                    break;
                case Step.Swap:
                    if (combat && combat.ActiveWeaponIndex != _startWeapon) Advance();
                    break;
                case Step.Trap:
                    if (_wave && _wave.PlacedTrapCount > _startTraps) Advance();
                    break;
                case Step.Ready:
                    break; // handled by the WaveActive check above
                case Step.Defend:
                    if (_wave && _wave.State == MatchState.Prep && _wave.CurrentWave >= 2) Advance();
                    break;
                case Step.Done:
                    _doneTimer -= dt;
                    if (_doneTimer <= 0f) _active = false;
                    break;
            }
        }

        private float Progress()
        {
            switch (_step)
            {
                case Step.Move:
                {
                    var hero = _squad ? _squad.ActiveHeroObject : null;
                    if (!hero) return 0f;
                    Vector3 d = hero.transform.position - _startPos; d.y = 0f;
                    return Mathf.Clamp01(d.magnitude / 6f);
                }
                case Step.Look: return Mathf.Clamp01(_yawTravel / 120f);
                case Step.Attack: return _attacks / 3f;
                default: return -1f;
            }
        }

        // ------------------------------------------------------------------ overlay

        private void OnGUI()
        {
            if (!_active || _step == Step.Presentation) return;
            if (_coop && (_coop.IsLobbyOpen || _coop.CinematicCapturesInput)) return;
            if (_wave && _wave.MatchOver && _step != Step.Done) return;
            GUI.depth = -40;
            EnsureStyles();

            float sw = Screen.width, sh = Screen.height;
            float u = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), .62f, 2f);
            bool touch = Application.isMobilePlatform || (Touchscreen.current != null && Mouse.current == null);
            bool portrait = sw < sh;
            var text = Texts[(int)_step];
            string body = touch ? text.Touch : text.Desktop;
            if (_step == Step.Defend && _wave) body += $"\nEnemigos restantes: {_wave.EnemiesRemaining}";

            float w = (portrait ? sw - 32f * u : 360f * u);
            float x = portrait ? 16f * u : sw - w - 22f * u;
            float y = portrait ? sh * .2f : 128f * u;
            float appear = Mathf.SmoothStep(0, 1, Mathf.Clamp01(_stepTime / .35f));
            x += (1f - appear) * 30f * u;

            _body.fontSize = Mathf.RoundToInt(16 * u);
            float bodyH = _body.CalcHeight(new GUIContent(body), w - 36f * u);
            float h = 92f * u + bodyH + (Progress() >= 0f ? 18f * u : 0f) + 26f * u;
            bool done = _step == Step.Done;
            Color accent = done ? Emerald : _celebrate > 0f ? Emerald : Gold;

            Fill(new Rect(x, y, w, h), new Color(Panel.r, Panel.g, Panel.b, Panel.a * appear));
            Fill(new Rect(x, y, 4f * u, h), accent);
            int index = Mathf.Clamp((int)_step, 1, 8);
            string kicker = done ? "TUTORIAL" : $"TUTORIAL  ·  PASO {index} / 8";
            Label(new Rect(x + 18 * u, y + 12 * u, w - 30 * u, 22 * u), kicker, _kicker, (int)(16 * u), Teal);
            Label(new Rect(x + 18 * u, y + 34 * u, w - 30 * u, 40 * u), text.Title, _title, (int)(31 * u), Color.white);
            Label(new Rect(x + 18 * u, y + 80 * u, w - 36 * u, bodyH), body, _body, (int)(16 * u), new Color(.82f, .9f, .96f));

            float p = Progress();
            float by = y + 84 * u + bodyH;
            if (p >= 0f)
            {
                Fill(new Rect(x + 18 * u, by + 4 * u, w - 36 * u, 5 * u), new Color(1, 1, 1, .14f));
                Fill(new Rect(x + 18 * u, by + 4 * u, (w - 36 * u) * p, 5 * u), Gold);
                by += 18 * u;
            }
            if (!done)
            {
                string skip = touch ? "" : "[T] Saltar tutorial";
                Label(new Rect(x + 18 * u, by, w - 36 * u, 20 * u), skip, _kicker, (int)(14 * u), new Color(1, 1, 1, .5f));
                if (touch && GUI.Button(new Rect(x + w - 104 * u, by - 4 * u, 90 * u, 26 * u), GUIContent.none, GUIStyle.none)) Enter(Step.Done);
                if (touch) Label(new Rect(x + w - 104 * u, by - 4 * u, 90 * u, 26 * u), "SALTAR", _kicker, (int)(15 * u), new Color(1, 1, 1, .7f), TextAnchor.MiddleRight);
            }

            // Step-complete flash
            if (_celebrate > 0f && !done)
            {
                var c = Emerald; c.a = Mathf.Clamp01(_celebrate * 1.6f);
                Label(new Rect(x, y - 30 * u, w, 26 * u), "¡HECHO!", _kicker, (int)(20 * u), c, TextAnchor.MiddleRight);
            }

            // World hints
            if (_step == Step.Trap) DrawMarker(TrapHint(), "BARRICADA AQUÍ", Gold, u);
            else if (_step == Step.Defend && _nav) DrawMarker(_nav.RiftPos + Vector3.up * 1.6f, "FISURA", Teal, u);
        }

        private Vector3 TrapHint()
        {
            if (_hasTrapHint || !_nav) return _trapHint;
            var route = _nav.CachedDorimarRoute;
            if (route == null || route.Length < 2) return _nav.RiftPos;
            // A straight stretch of the main lane, about 30 m before the rift.
            float want = 30f, walked = 0f;
            for (int i = route.Length - 1; i > 0; i--)
            {
                float seg = Vector3.Distance(route[i], route[i - 1]);
                if (walked + seg >= want)
                {
                    _trapHint = Vector3.Lerp(route[i], route[i - 1], (want - walked) / Mathf.Max(seg, .01f)) + Vector3.up * .4f;
                    _hasTrapHint = true;
                    return _trapHint;
                }
                walked += seg;
            }
            _trapHint = route[0];
            _hasTrapHint = true;
            return _trapHint;
        }

        private void DrawMarker(Vector3 world, string label, Color color, float u)
        {
            var cam = Camera.main;
            if (!cam) return;
            Vector3 sp = cam.WorldToScreenPoint(world);
            float sw = Screen.width, sh = Screen.height;
            bool behind = sp.z < 0f;
            if (behind) { sp.x = sw - sp.x; sp.y = 0f; }
            float margin = 48f * u;
            bool off = behind || sp.x < margin || sp.x > sw - margin || sp.y < margin || sp.y > sh - margin;
            float sx = Mathf.Clamp(sp.x, margin, sw - margin);
            float sy = sh - Mathf.Clamp(sp.y, margin, sh - margin);
            float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 5f);
            float size = (off ? 30f : 44f + pulse * 10f) * u;
            var prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(sx - size * .5f, sy - size * .5f, size, size), _ring);
            GUI.color = prev;
            string dist = "";
            var hero = _squad ? _squad.ActiveHeroObject : null;
            if (hero) dist = $"  ·  {Vector3.Distance(hero.transform.position, world):0} M";
            Label(new Rect(sx - 130 * u, sy - size * .5f - 26 * u, 260 * u, 22 * u), label + dist, _kicker, (int)(17 * u), color, TextAnchor.MiddleCenter);
        }

        private void EnsureStyles()
        {
            if (_title != null) return;
            GUIStyle Make(Font f) => new GUIStyle(GUI.skin.label)
            {
                font = f, wordWrap = false, clipping = TextClipping.Overflow, padding = new RectOffset(), richText = false
            };
            _kicker = Make(_bold);
            _title = Make(_heavy);
            _body = Make(_regular); _body.wordWrap = true;
        }

        private static void Label(Rect r, string text, GUIStyle style, int size, Color color, TextAnchor anchor = TextAnchor.UpperLeft)
        {
            if (string.IsNullOrEmpty(text)) return;
            style.fontSize = Mathf.Max(8, size);
            style.alignment = anchor;
            style.normal.textColor = new Color(0, 0, 0, color.a * .5f);
            GUI.Label(new Rect(r.x + 1.2f, r.y + 1.6f, r.width, r.height), text, style);
            style.normal.textColor = color;
            GUI.Label(r, text, style);
        }

        private static void Fill(Rect r, Color c)
        {
            var prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = prev;
        }
    }
}
