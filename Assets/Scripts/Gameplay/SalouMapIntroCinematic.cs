using System;
using System.Collections.Generic;
using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Real-time map presentation, played like a level fly-over before the first prep phase:
    /// the rift to defend, both enemy entrances, the live AI routes and the wave-5 boss.
    /// Every shot is built from the baked pathfinder data, so it stays correct if the routes change.
    /// Also drives the slow drone shot behind the title screen (AttractMode).
    /// </summary>
    [DefaultExecutionOrder(240)]
    public sealed class SalouMapIntroCinematic : MonoBehaviour
    {
        [Header("Behaviour")]
        public bool autoPlayOnFirstMatch = true;
        public float skipHoldSeconds = 0.55f;

        public bool IsPlaying => _playing;
        /// <summary>True while the title screen wants the slow drone orbit behind the menu.</summary>
        public bool AttractMode { get; set; }
        /// <summary>Raised once when playback ends, whether it finished or was skipped.</summary>
        public event Action Finished;

        private struct Shot
        {
            public string Kicker, Title, Body;
            public Color Accent;
            public float Duration, Fov;
            public Func<float, (Vector3 pos, Vector3 look)> Pose;
            public Vector3 Marker;
            public string MarkerLabel;
            public bool HasMarker, ShowBoss;
        }

        private readonly List<Shot> _shots = new(10);
        private SalouWaveManager _wave;
        private SalouPortPathfinder _nav;
        private SalouCoopManager _coop;
        private SalouRoutePreview _routes;
        private HeroSquadSwitcher _squad;
        private Camera _cam;
        private ThirdPersonOrbitCamera _orbit;
        private bool _orbitWasEnabled;
        private float _savedFov, _savedFar;

        private bool _playing, _menuPreview, _playedThisSession, _forceNext;
        private int _shotIndex;
        private float _shotTime, _skipHeld, _totalTime;
        private Vector3 _smoothLook;
        private bool _hasSmoothLook;

        private GameObject _bossStage;
        private AudioSource _sfx;
        private AudioClip _whoosh, _point;

        // Attract (title screen) drone
        private float _attractAngle = 205f;
        private bool _attractActive;
        private float _attractSavedFov;

        // IMGUI
        private Texture2D _ring;
        private GUIStyle _kicker, _title, _body, _hint;
        private Font _heavy, _bold, _regular;

        private static readonly Color Gold = new(1f, .84f, .36f);
        private static readonly Color Amber = new(1f, .69f, .19f);
        private static readonly Color Teal = new(.15f, .91f, .93f);
        private static readonly Color Coral = new(.95f, .32f, .25f);
        private static readonly Color Ink = new(.012f, .04f, .08f, .9f);

        private const float FadeTime = .28f;

        private void Awake()
        {
            _wave = GetComponent<SalouWaveManager>();
            _heavy = Resources.Load<Font>("Type/BarlowCondensed-BlackItalic");
            _bold = Resources.Load<Font>("Type/BarlowCondensed-Bold");
            _regular = Resources.Load<Font>("Type/Barlow-SemiBold");
            _whoosh = Resources.Load<AudioClip>("Audio/SFX_PortWhoosh");
            _point = Resources.Load<AudioClip>("Audio/SFX_PortPoint");
            _sfx = gameObject.AddComponent<AudioSource>();
            _sfx.playOnAwake = false;
            _sfx.spatialBlend = 0f;
            _sfx.ignoreListenerPause = true;
            _ring = BuildRing(96);
        }

        private void OnDestroy()
        {
            if (_ring) Destroy(_ring);
            if (_bossStage) Destroy(_bossStage);
        }

        private void Resolve()
        {
            if (!_nav) _nav = FindAnyObjectByType<SalouPortPathfinder>();
            if (!_coop) _coop = FindAnyObjectByType<SalouCoopManager>();
            if (!_routes) _routes = GetComponent<SalouRoutePreview>();
            if (!_squad) _squad = FindAnyObjectByType<HeroSquadSwitcher>();
            if (!_cam) _cam = Camera.main;
            if (_cam && !_orbit) _orbit = _cam.GetComponent<ThirdPersonOrbitCamera>();
        }

        /// <summary>Forces the next match start to play the presentation (tutorial).</summary>
        public void RequestOnNextMatch() => _forceNext = true;

        /// <summary>Called by the wave manager when players leave the lobby for the first time.</summary>
        public void PlayForMatchStartIfNeeded()
        {
            if (_playing) return;
            if (_forceNext || (autoPlayOnFirstMatch && !_playedThisSession)) Play(false);
        }

        /// <summary>Plays the presentation. menuPreview=true plays it over the title menu and returns there.</summary>
        public void Play(bool menuPreview)
        {
            Resolve();
            if (!_cam || !_nav) return;
            _nav.EnsureBaked();
            _forceNext = false;
            _playedThisSession = true;
            _menuPreview = menuPreview;
            StopAttract();
            BuildShots();
            if (_shots.Count == 0) return;

            _orbitWasEnabled = _orbit && _orbit.enabled;
            if (_orbit) _orbit.enabled = false;
            _savedFov = _cam.fieldOfView;
            _savedFar = _cam.farClipPlane;
            _cam.farClipPlane = Mathf.Max(_savedFar, 900f);
            if (_coop) _coop.CinematicCapturesInput = true;
            if (_routes) _routes.ShowAllRoutes = true;

            _playing = true;
            _shotIndex = 0;
            _shotTime = 0f;
            _totalTime = 0f;
            _skipHeld = 0f;
            _hasSmoothLook = false;
            OnShotStarted();
        }

        public void Skip()
        {
            if (_playing) Stop();
        }

        private void Stop()
        {
            _playing = false;
            if (_bossStage) { Destroy(_bossStage); _bossStage = null; }
            if (_cam)
            {
                _cam.fieldOfView = _savedFov;
                _cam.farClipPlane = _savedFar;
            }
            if (_orbit)
            {
                _orbit.enabled = _orbitWasEnabled || !_menuPreview;
                if (!_menuPreview && _squad && _squad.ActiveHeroObject)
                    _orbit.SetTarget(_squad.ActiveHeroObject.transform, true);
            }
            if (_coop) _coop.CinematicCapturesInput = false;
            if (_routes) _routes.ShowAllRoutes = false;
            Finished?.Invoke();
        }

        // ------------------------------------------------------------------ shots

        private void BuildShots()
        {
            _shots.Clear();
            Vector3 rift = _nav.RiftPos;
            Vector3[] dor = Valid(_nav.CachedDorimarRoute) ? _nav.CachedDorimarRoute : _nav.ComputeRouteFrom(_nav.DorimarSpawnPos);
            Vector3[] jet = Valid(_nav.CachedJetSkiRoute) ? _nav.CachedJetSkiRoute : _nav.ComputeRouteFrom(_nav.JetSkiSpawnPos);
            Vector3 dorSpawn = Valid(dor) ? dor[0] : _nav.DorimarSpawnPos;
            Vector3 jetSpawn = Valid(jet) ? jet[0] : _nav.JetSkiSpawnPos;
            Vector3 center = (rift + dorSpawn + jetSpawn) / 3f;
            center.y = 1.5f;

            int riftPoints = _wave ? _wave.MaxRiftHealth : 20;
            int waves = _wave ? _wave.TotalWaves : 5;
            string tier = _wave ? SalouDifficultyRules.GetProfile(_wave.CurrentDifficulty).DisplayName : "Temporada Alta";
            bool touch = IsTouchDevice();

            // 1 · Establishing aerial orbit
            _shots.Add(new Shot
            {
                Kicker = "ORCOS 4  ·  MAPA 1",
                Title = "PORT ESPORTIU DE SALOU",
                Body = $"Costa Daurada  ·  {waves} oleadas  ·  {tier}",
                Accent = Gold, Duration = 5.2f, Fov = 46f,
                Pose = t =>
                {
                    float a = Mathf.Lerp(208f, 236f, t) * Mathf.Deg2Rad;
                    float r = Mathf.Lerp(165f, 140f, Ease(t));
                    var p = center + new Vector3(Mathf.Sin(a) * r, Mathf.Lerp(92f, 80f, t), Mathf.Cos(a) * r);
                    return (p, center + Vector3.up * 2f);
                }
            });

            // 2 · The rift, pushed in from the harbour side
            Vector3 riftDir = new Vector3(.52f, 0f, -.85f).normalized;
            _shots.Add(new Shot
            {
                Kicker = "LO QUE TENÉIS QUE DEFENDER",
                Title = "LA FISURA DEL NÀUTIC",
                Body = $"Cada enemigo que la alcanza le quita puntos. Empezáis con {riftPoints}: si llega a cero, Salou cae.",
                Accent = Teal, Duration = 6.2f, Fov = 42f,
                HasMarker = true, Marker = rift + Vector3.up * 1.6f, MarkerLabel = "FISURA",
                Pose = t =>
                {
                    float e = Ease(t);
                    var from = rift + riftDir * 46f + Vector3.up * 27f;
                    var to = rift + riftDir * 12f + Quaternion.Euler(0, 18f, 0) * riftDir * 2f + Vector3.up * 4.6f;
                    return (Vector3.Lerp(from, to, e), rift + Vector3.up * Mathf.Lerp(.6f, 1.4f, e));
                }
            });

            // 3 · Entrance 1 — Dorimar
            if (Valid(dor))
            {
                _shots.Add(SpawnShot(dor, "ENTRADA 1  ·  DESDE LA OLEADA 1", "BARCO DORIMAR",
                    "La horda desembarca en la gasolinera del espigón.", Amber, "DORIMAR"));
                _shots.Add(RouteShot(dor, $"RECORRIDO 1  ·  {Length(dor):0} M", "POR EL ESPIGÓN HASTA LA TERRAZA",
                    "Es el camino largo: encadena trampas a lo largo de las flechas doradas.", Amber, 9.4f));
            }

            // 4 · Entrance 2 — Jet Ski Tours
            if (Valid(jet))
            {
                _shots.Add(SpawnShot(jet, "ENTRADA 2  ·  DESDE LA OLEADA 2", "JET SKI TOURS",
                    "Una segunda horda salta desde las plataformas de motos de agua.", Teal, "JET SKI"));
                _shots.Add(RouteShot(jet, $"RECORRIDO 2  ·  {Length(jet):0} M", "EL ATAJO A LA FISURA",
                    "Más corto y más rápido. Necesitará sus propias defensas.", Teal, 5.6f));
            }

            // 5 · Boss teaser at the Dorimar landing
            if (Valid(dor) && _wave && _wave.managerPrefab)
            {
                Vector3 fwd = Flat(Ahead(dor, 14f) - dorSpawn);
                Vector3 bossPos = dorSpawn + fwd * 6f;
                _shots.Add(new Shot
                {
                    Kicker = $"OLEADA {waves}  ·  JEFE FINAL",
                    Title = "JORDI UGET",
                    Body = "Gerente del Náutico. Desembarca con escolta y su grito de guerra barre el muelle.",
                    Accent = Coral, Duration = 4.8f, Fov = 38f, ShowBoss = true,
                    Pose = t =>
                    {
                        float e = Ease(t);
                        var side = Vector3.Cross(Vector3.up, fwd);
                        var p = bossPos + fwd * Mathf.Lerp(9.5f, 6.8f, e) + side * Mathf.Lerp(2.6f, 1.2f, e) + Vector3.up * Mathf.Lerp(.9f, 1.25f, e);
                        return (p, bossPos + Vector3.up * Mathf.Lerp(2.1f, 2.6f, e));
                    }
                });
                PrepareBoss(bossPos, Quaternion.LookRotation(fwd, Vector3.up));
            }

            // 6 · Back to the hero (skipped when previewing from the menu)
            if (!_menuPreview && _squad && _squad.ActiveHeroObject)
            {
                Transform hero = _squad.ActiveHeroObject.transform;
                _shots.Add(new Shot
                {
                    Kicker = "FASE DE PREPARACIÓN",
                    Title = "¡A DEFENDER EL PUERTO!",
                    Body = touch
                        ? "Coloca trampas con el botón TRAMPAS y pulsa LISTO cuando estéis preparados."
                        : "Coloca trampas con [B] o [6]-[9] y pulsa [G] cuando estéis preparados.",
                    Accent = Gold, Duration = 3.6f, Fov = 52f,
                    Pose = t =>
                    {
                        float e = Ease(t);
                        Vector3 f = Flat(hero.forward);
                        Vector3 target = hero.position + Vector3.up * 1.45f;
                        var from = hero.position - f * 16f + Vector3.up * 11f;
                        var to = hero.position - f * 4.4f + Vector3.Cross(Vector3.up, f) * .6f + Vector3.up * 1.95f;
                        return (Vector3.Lerp(from, to, e), Vector3.Lerp(target, target + f * 6f, e));
                    }
                });
            }
        }

        private Shot SpawnShot(Vector3[] route, string kicker, string title, string body, Color accent, string label)
        {
            Vector3 spawn = route[0];
            Vector3 fwd = Flat(Ahead(route, 16f) - spawn);
            Vector3 side = Vector3.Cross(Vector3.up, fwd);
            return new Shot
            {
                Kicker = kicker, Title = title, Body = body, Accent = accent, Duration = 4.4f, Fov = 44f,
                HasMarker = true, Marker = spawn + Vector3.up * 1.2f, MarkerLabel = label,
                Pose = t =>
                {
                    float e = Ease(t);
                    float k = Mathf.Lerp(1.18f, .9f, e);
                    var p = spawn + (fwd * 13f + side * 15f) * k + Vector3.up * Mathf.Lerp(10f, 7f, e);
                    return (p, spawn + fwd * 3f + Vector3.up);
                }
            };
        }

        private Shot RouteShot(Vector3[] route, string kicker, string title, string body, Color accent, float duration)
        {
            float[] cum = Cumulative(route);
            float total = cum[^1];
            return new Shot
            {
                Kicker = kicker, Title = title, Body = body, Accent = accent, Duration = duration, Fov = 50f,
                Pose = t =>
                {
                    float s = Mathf.Lerp(0f, total, EaseSoft(t));
                    Vector3 here = Smooth(route, cum, s, 9f);
                    Vector3 ahead = Smooth(route, cum, Mathf.Min(total, s + 26f), 12f);
                    Vector3 dir = Flat(ahead - here);
                    if (dir.sqrMagnitude < .01f) dir = Flat(route[^1] - route[0]);
                    var p = here - dir * 11f + Vector3.Cross(Vector3.up, dir) * 4f + Vector3.up * 15f;
                    return (p, ahead + Vector3.up);
                }
            };
        }

        private void PrepareBoss(Vector3 pos, Quaternion facingAway)
        {
            if (_bossStage) Destroy(_bossStage);
            _bossStage = new GameObject("Presentación · Jordi Uget");
            _bossStage.SetActive(false);
            var model = Instantiate(_wave.managerPrefab, _bossStage.transform).transform;
            model.position = pos;
            // Face the camera, which sits ahead of him along the route.
            model.rotation = facingAway;
            model.localScale *= 1.55f;
            var scripts = model.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = scripts.Length - 1; i >= 0; --i) { scripts[i].enabled = false; Destroy(scripts[i]); }
            foreach (var c in model.GetComponentsInChildren<Collider>(true)) { c.enabled = false; Destroy(c); }
            foreach (var rb in model.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
            foreach (var a in model.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
            foreach (var a in model.GetComponentsInChildren<Animator>(true))
            {
                a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                a.applyRootMotion = false;
            }
            var key = new GameObject("Luz del jefe");
            key.transform.SetParent(_bossStage.transform, false);
            key.transform.position = pos + facingAway * new Vector3(1.4f, 3.2f, 3.4f);
            var light = key.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, .55f, .42f);
            light.range = 9f;
            light.intensity = 6f;
            light.shadows = LightShadows.None;
        }

        // ------------------------------------------------------------------ playback

        private void Update()
        {
            if (!_playing) return;
            float dt = Time.unscaledDeltaTime;
            if (WantsSkip(dt)) { Stop(); return; }

            _shotTime += dt;
            _totalTime += dt;
            if (_shotTime >= _shots[_shotIndex].Duration)
            {
                _shotIndex++;
                _shotTime = 0f;
                if (_shotIndex >= _shots.Count) { Stop(); return; }
                OnShotStarted();
            }
        }

        private void OnShotStarted()
        {
            var shot = _shots[_shotIndex];
            _hasSmoothLook = false;
            if (_bossStage) _bossStage.SetActive(shot.ShowBoss);
            if (_sfx && _whoosh && _shotIndex > 0) _sfx.PlayOneShot(_whoosh, .32f);
            if (_sfx && _point && shot.HasMarker) _sfx.PlayOneShot(_point, .38f);
        }

        private bool WantsSkip(float dt)
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) return true;
            bool held = (kb != null && (kb.spaceKey.isPressed || kb.enterKey.isPressed || kb.numpadEnterKey.isPressed)) ||
                        (Mouse.current != null && Mouse.current.leftButton.isPressed) ||
                        (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed);
            _skipHeld = held ? _skipHeld + dt : Mathf.Max(0f, _skipHeld - dt * 3f);
            // Ignore the click/key that just closed the menu.
            return _totalTime > .35f && _skipHeld >= skipHoldSeconds;
        }

        private void LateUpdate()
        {
            Resolve();
            if (_playing && _cam)
            {
                var shot = _shots[_shotIndex];
                float t = Mathf.Clamp01(_shotTime / shot.Duration);
                var (pos, look) = shot.Pose(t);
                if (!_hasSmoothLook) { _smoothLook = look; _hasSmoothLook = true; }
                _smoothLook = Vector3.Lerp(_smoothLook, look, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 7f));
                _cam.transform.position = pos;
                _cam.transform.rotation = Quaternion.LookRotation(_smoothLook - pos, Vector3.up);
                _cam.fieldOfView = shot.Fov;
                return;
            }
            UpdateAttract();
        }

        private void UpdateAttract()
        {
            bool want = AttractMode && _cam && _nav;
            if (!want) { StopAttract(); return; }
            if (!_attractActive)
            {
                _attractActive = true;
                _attractSavedFov = _cam.fieldOfView;
                _nav.EnsureBaked();
            }
            Vector3 rift = _nav.RiftPos;
            Vector3 c = Vector3.Lerp(rift, _nav.JetSkiSpawnPos, .45f);
            c.y = 1.5f;
            _attractAngle += Time.unscaledDeltaTime * 2.4f;
            float a = _attractAngle * Mathf.Deg2Rad;
            var p = c + new Vector3(Mathf.Sin(a) * 92f, 34f + Mathf.Sin(Time.unscaledTime * .07f) * 4f, Mathf.Cos(a) * 92f);
            _cam.transform.position = p;
            _cam.transform.rotation = Quaternion.LookRotation(c + Vector3.up * 6f - p, Vector3.up);
            _cam.fieldOfView = 44f;
        }

        private void StopAttract()
        {
            if (!_attractActive) return;
            _attractActive = false;
            if (_cam) _cam.fieldOfView = _attractSavedFov;
        }

        // ------------------------------------------------------------------ overlay

        private void OnGUI()
        {
            if (!_playing || _shots.Count == 0) return;
            GUI.depth = -200;
            EnsureStyles();
            var shot = _shots[_shotIndex];
            float sw = Screen.width, sh = Screen.height;
            float u = Mathf.Clamp(Mathf.Min(sw / 1280f, sh / 720f), .55f, 2.2f);

            // Letterbox
            float barIn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_totalTime / .5f));
            float bar = sh * .105f * barIn;
            Fill(new Rect(0, 0, sw, bar), Color.black);
            Fill(new Rect(0, sh - bar, sw, bar), Color.black);

            // World marker (rift / entrances)
            if (shot.HasMarker && _cam)
            {
                Vector3 sp = _cam.WorldToScreenPoint(shot.Marker);
                if (sp.z > .5f)
                {
                    float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 5.2f);
                    float size = (58f + pulse * 14f) * u;
                    var c = shot.Accent; c.a = .9f;
                    var prev = GUI.color;
                    GUI.color = c;
                    GUI.DrawTexture(new Rect(sp.x - size * .5f, sh - sp.y - size * .5f, size, size), _ring);
                    GUI.color = prev;
                    var lr = new Rect(sp.x - 120 * u, sh - sp.y - size * .5f - 34 * u, 240 * u, 28 * u);
                    Label(lr, shot.MarkerLabel, _kicker, (int)(20 * u), c, TextAnchor.MiddleCenter);
                }
            }

            // Lower-third caption
            float appear = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_shotTime - .18f) / .5f));
            float slide = (1f - appear) * 26f * u;
            float x = 64f * u - slide, w = Mathf.Min(sw - 96f * u, 760f * u);
            float baseY = sh - bar - 150f * u;
            var accent = shot.Accent; accent.a = appear;
            Fill(new Rect(x - 18 * u, baseY - 10 * u, w + 36 * u, 132 * u), new Color(Ink.r, Ink.g, Ink.b, .62f * appear));
            Fill(new Rect(x - 18 * u, baseY - 10 * u, 5 * u, 132 * u), accent);
            Label(new Rect(x, baseY, w, 24 * u), shot.Kicker, _kicker, (int)(18 * u), accent, TextAnchor.MiddleLeft);
            Label(new Rect(x, baseY + 22 * u, w, 56 * u), shot.Title, _title, (int)(48 * u), new Color(.98f, .99f, 1f, appear), TextAnchor.MiddleLeft);
            Label(new Rect(x, baseY + 78 * u, w, 44 * u), shot.Body, _body, (int)(18 * u), new Color(.8f, .88f, .95f, appear), TextAnchor.UpperLeft);

            // Chapter progress dots
            float dot = 9f * u, gap = 7f * u;
            float dx = sw - 64f * u - _shots.Count * (dot + gap);
            for (int i = 0; i < _shots.Count; i++)
            {
                var col = i < _shotIndex ? new Color(1, 1, 1, .7f) : i == _shotIndex ? Gold : new Color(1, 1, 1, .22f);
                Fill(new Rect(dx + i * (dot + gap), bar * .5f - dot * .5f, dot, dot), col);
            }

            // Skip hint
            bool touch = IsTouchDevice();
            string hint = touch ? "MANTÉN PULSADO PARA SALTAR" : "MANTÉN ESPACIO PARA SALTAR";
            var hr = new Rect(sw - 404f * u, sh - bar * .5f - 13f * u, 340f * u, 26f * u);
            Label(hr, hint, _hint, (int)(16 * u), new Color(1, 1, 1, .78f), TextAnchor.MiddleRight);
            float fill = Mathf.Clamp01(_skipHeld / skipHoldSeconds);
            Fill(new Rect(sw - 404f * u + 340f * u - 220f * u, hr.yMax + 2f * u, 220f * u, 3f * u), new Color(1, 1, 1, .18f));
            Fill(new Rect(sw - 404f * u + 340f * u - 220f * u, hr.yMax + 2f * u, 220f * u * fill, 3f * u), Gold);

            // Dip to black between shots
            float inA = 1f - Mathf.Clamp01(_shotTime / FadeTime);
            float outA = 1f - Mathf.Clamp01((shot.Duration - _shotTime) / FadeTime);
            bool last = _shotIndex == _shots.Count - 1;
            float black = Mathf.Max(inA, last ? 0f : outA);
            if (black > .001f) Fill(new Rect(0, 0, sw, sh), new Color(0, 0, 0, black));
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
            _hint = Make(_bold);
        }

        private static void Label(Rect r, string text, GUIStyle style, int size, Color color, TextAnchor anchor)
        {
            style.fontSize = Mathf.Max(8, size);
            style.alignment = anchor;
            var shadow = new Color(0, 0, 0, color.a * .55f);
            style.normal.textColor = shadow;
            GUI.Label(new Rect(r.x + 1.5f, r.y + 2f, r.width, r.height), text, style);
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

        // ------------------------------------------------------------------ helpers

        private static bool IsTouchDevice() => Application.isMobilePlatform || (Touchscreen.current != null && Mouse.current == null);
        private static bool Valid(Vector3[] r) => r != null && r.Length >= 2;
        private static float Ease(float t) => t * t * (3f - 2f * t);
        private static float EaseSoft(float t) => Mathf.Lerp(t, Ease(t), .6f);
        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward; }

        private static float Length(Vector3[] r)
        {
            float l = 0f;
            for (int i = 1; i < r.Length; i++) l += Vector3.Distance(r[i - 1], r[i]);
            return l;
        }

        private static float[] Cumulative(Vector3[] r)
        {
            var c = new float[r.Length];
            for (int i = 1; i < r.Length; i++) c[i] = c[i - 1] + Vector3.Distance(r[i - 1], r[i]);
            return c;
        }

        private static Vector3 Sample(Vector3[] r, float[] cum, float s)
        {
            if (s <= 0f) return r[0];
            if (s >= cum[^1]) return r[^1];
            int i = Array.BinarySearch(cum, s);
            if (i >= 0) return r[i];
            i = ~i;
            float seg = cum[i] - cum[i - 1];
            return Vector3.Lerp(r[i - 1], r[i], seg > 1e-4f ? (s - cum[i - 1]) / seg : 0f);
        }

        private static Vector3 Smooth(Vector3[] r, float[] cum, float s, float window)
        {
            Vector3 sum = Vector3.zero;
            for (int k = -3; k <= 3; k++) sum += Sample(r, cum, s + k * window / 3f);
            return sum / 7f;
        }

        private static Vector3 Ahead(Vector3[] r, float metres) => Sample(r, Cumulative(r), metres);

        private static Texture2D BuildRing(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float c = (size - 1) * .5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                float a = Mathf.Clamp01(1f - Mathf.Abs(d - .82f) / .09f) + Mathf.Clamp01(1f - Mathf.Abs(d - .5f) / .05f) * .45f;
                tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(a)));
            }
            tex.Apply(false, true);
            return tex;
        }
    }
}
