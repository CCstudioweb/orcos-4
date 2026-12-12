using System.Collections.Generic;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Map pickups. Today: the "Ginebrita Sprite" — a pink strawberry-gin bottle with a lime label that
    /// restores health and some mana. Two appear along the enemy routes at every prep phase and enemies
    /// may drop one when they fall (the boss always drops three). Walk over it to drink it.
    /// Pickups are local to each player in co-op.
    /// </summary>
    public sealed class SalouPickupDirector : MonoBehaviour
    {
        [Header("Ginebrita Sprite")]
        public float healAmount = 40f;
        public float manaAmount = 25f;
        [Range(0f, 1f)] public float dropChance = .08f;
        public float dropLifetime = 25f;
        public int maxPickups = 7;
        public float pickupRadius = 1.35f;

        private sealed class Pickup
        {
            public Transform Root, Model;
            public Vector3 Base;
            public float Age, Lifetime; // Lifetime <= 0: stays until taken
            public float Phase;
        }

        private readonly List<Pickup> _pickups = new();
        private SalouWaveManager _wave;
        private SalouPortPathfinder _nav;
        private HeroSquadSwitcher _squad;
        private HeroVitals _vitals;
        private PlaytestHUD _hud;
        private Mesh _cylinder, _sphere;
        private Material _glass, _label, _cap, _halo;
        private AudioSource _sfx;
        private AudioClip _drink;
        private float _fullToastCooldown;

        private static readonly Color Pink = new(1f, .42f, .62f);
        private static readonly Color Lime = new(.62f, .95f, .22f);

        private void Awake()
        {
            _wave = GetComponent<SalouWaveManager>();
            _sfx = gameObject.AddComponent<AudioSource>();
            _sfx.playOnAwake = false;
            _sfx.spatialBlend = 0f;
            _drink = Resources.Load<AudioClip>("Audio/SFX_PortPoint");
            BuildAssets();
        }

        private void OnDestroy()
        {
            Clear();
            foreach (var m in new Object[] { _glass, _label, _cap, _halo }) if (m) Destroy(m);
        }

        private void BuildAssets()
        {
            var tmpC = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var tmpS = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _cylinder = tmpC.GetComponent<MeshFilter>().sharedMesh;
            _sphere = tmpS.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmpC);
            Destroy(tmpS);

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? lit;
            _glass = MakeLit(lit, Pink, .92f, Pink * .35f);
            _label = MakeLit(lit, Lime, .35f, Lime * .25f);
            _cap = MakeLit(lit, new Color(.82f, .84f, .88f), .8f, Color.black, .9f);
            _halo = new Material(unlit) { name = "Ginebrita · halo" };
            SetColor(_halo, new Color(1f, .55f, .75f));
        }

        private static Material MakeLit(Shader s, Color c, float smooth, Color emission, float metal = 0f)
        {
            var m = new Material(s) { name = "Ginebrita · " + c };
            SetColor(m, c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (emission.maxColorComponent > 0f && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
            }
            return m;
        }

        private static void SetColor(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        // ------------------------------------------------------------------ hooks from the wave manager

        public void Clear()
        {
            _pendingPrepWave = 0;
            foreach (var p in _pickups) if (p.Root) Destroy(p.Root.gameObject);
            _pickups.Clear();
        }

        /// <summary>Two bottles along the routes before each wave (the Jet Ski lane joins from wave 2).</summary>
        public void OnPrepPhase(int upcomingWave)
        {
            _pendingPrepWave = upcomingWave;
            TrySpawnPrepBottles();
        }

        // The very first prep phase fires from SalouWaveManager.Start, before the routes exist: retry until they do.
        private int _pendingPrepWave;

        private void TrySpawnPrepBottles()
        {
            if (_pendingPrepWave <= 0) return;
            if (!_nav) _nav = FindAnyObjectByType<SalouPortPathfinder>();
            if (!_nav) return;
            _nav.EnsureBaked();
            var dor = _nav.CachedDorimarRoute;
            var jet = _nav.CachedJetSkiRoute;
            if (dor == null || dor.Length < 2) return;
            int upcomingWave = _pendingPrepWave;
            _pendingPrepWave = 0;
            // Route bottles of an earlier phase that nobody drank are replaced, not stacked.
            for (int i = _pickups.Count - 1; i >= 0; i--)
                if (_pickups[i].Lifetime <= 0f) { if (_pickups[i].Root) Destroy(_pickups[i].Root.gameObject); _pickups.RemoveAt(i); }
            if (upcomingWave > 1 && jet != null && jet.Length > 1) Spawn(PointAlong(jet, .5f), 0f);
            else if (dor != null && dor.Length > 1) Spawn(PointAlong(dor, .7f), 0f);
            if (dor != null && dor.Length > 1) Spawn(PointAlong(dor, .38f), 0f);
        }

        public void OnEnemyKilled(Vector3 position, bool boss)
        {
            if (boss)
            {
                for (int i = 0; i < 3; i++)
                {
                    float a = i * 120f * Mathf.Deg2Rad;
                    Spawn(position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 1.6f, dropLifetime * 1.6f);
                }
                return;
            }
            if (Random.value < dropChance) Spawn(position, dropLifetime);
        }

        // ------------------------------------------------------------------ pickups

        private void Spawn(Vector3 position, float lifetime)
        {
            if (_pickups.Count >= maxPickups)
            {
                // Replace the oldest timed drop; keep the route bottles.
                int oldest = _pickups.FindIndex(p => p.Lifetime > 0f);
                if (oldest < 0) return;
                if (_pickups[oldest].Root) Destroy(_pickups[oldest].Root.gameObject);
                _pickups.RemoveAt(oldest);
            }
            position = Ground(position);
            var root = new GameObject("Ginebrita Sprite").transform;
            root.position = position;
            var model = new GameObject("Botella").transform;
            model.SetParent(root, false);
            model.localScale = Vector3.one * 2.1f;

            // Pink bottle: body, rounded shoulder, neck, silver cap, lime label band.
            Part(model, _cylinder, _glass, new Vector3(0, .13f, 0), new Vector3(.14f, .13f, .14f));
            Part(model, _sphere, _glass, new Vector3(0, .26f, 0), new Vector3(.14f, .09f, .14f));
            Part(model, _cylinder, _glass, new Vector3(0, .34f, 0), new Vector3(.05f, .06f, .05f));
            Part(model, _cylinder, _cap, new Vector3(0, .41f, 0), new Vector3(.058f, .018f, .058f));
            Part(model, _cylinder, _label, new Vector3(0, .13f, 0), new Vector3(.146f, .055f, .146f));

            var halo = Part(root, _cylinder, _halo, new Vector3(0, .03f, 0), new Vector3(1.1f, .004f, 1.1f));
            halo.name = "Halo";

            _pickups.Add(new Pickup { Root = root, Model = model, Base = position, Lifetime = lifetime, Phase = Random.value * 6f });
        }

        private static Transform Part(Transform parent, Mesh mesh, Material mat, Vector3 pos, Vector3 scale)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        private static Vector3 Ground(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) &&
                !hit.collider.GetComponentInParent<EnemyAgent>())
                return hit.point;
            p.y = Mathf.Max(p.y, 1.47f);
            return p;
        }

        private static Vector3 PointAlong(Vector3[] r, float fraction)
        {
            float total = 0f;
            for (int i = 1; i < r.Length; i++) total += Vector3.Distance(r[i - 1], r[i]);
            float want = total * fraction, walked = 0f;
            for (int i = 1; i < r.Length; i++)
            {
                float seg = Vector3.Distance(r[i - 1], r[i]);
                if (walked + seg >= want) return Vector3.Lerp(r[i - 1], r[i], (want - walked) / Mathf.Max(seg, .01f));
                walked += seg;
            }
            return r[^1];
        }

        private void Update()
        {
            if (_pendingPrepWave > 0) TrySpawnPrepBottles();
            if (_pickups.Count == 0) return;
            if (!_squad) _squad = FindAnyObjectByType<HeroSquadSwitcher>();
            if (!_vitals && _squad) _vitals = _squad.GetComponent<HeroVitals>();
            float dt = Time.deltaTime;
            if (_fullToastCooldown > 0f) _fullToastCooldown -= dt;
            var hero = _squad ? _squad.ActiveHeroObject : null;

            for (int i = _pickups.Count - 1; i >= 0; i--)
            {
                var p = _pickups[i];
                if (!p.Root) { _pickups.RemoveAt(i); continue; }
                p.Age += dt;
                float t = Time.time + p.Phase;
                p.Model.localPosition = new Vector3(0f, .5f + Mathf.Sin(t * 2.4f) * .09f, 0f);
                p.Model.localRotation = Quaternion.Euler(0f, t * 95f, Mathf.Sin(t * 1.3f) * 8f);
                bool expiring = p.Lifetime > 0f && p.Lifetime - p.Age < 5f;
                p.Root.gameObject.SetActive(!expiring || Mathf.Repeat(p.Age * 6f, 1f) > .3f || p.Age >= p.Lifetime);
                if (p.Lifetime > 0f && p.Age >= p.Lifetime) { Destroy(p.Root.gameObject); _pickups.RemoveAt(i); continue; }

                if (!hero || (_vitals && _vitals.IsDown)) continue;
                Vector3 d = hero.transform.position - p.Base;
                if (Mathf.Abs(d.y) > 2f) continue;
                d.y = 0f;
                if (d.sqrMagnitude > pickupRadius * pickupRadius) continue;
                if (TryDrink()) { Destroy(p.Root.gameObject); _pickups.RemoveAt(i); }
            }
        }

        private bool TryDrink()
        {
            var combat = _squad ? _squad.ActiveCombat : null;
            bool needHp = _vitals && _vitals.Health < _vitals.MaxHealth - .5f;
            bool needMana = combat && combat.CurrentMana < combat.MaxMana - .5f;
            if (!_hud) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (!needHp && !needMana)
            {
                if (_fullToastCooldown <= 0f && _hud) _hud.ShowToast("Ginebrita Sprite: guárdala para cuando la necesites", Pink, 1.6f);
                _fullToastCooldown = 3f;
                return false;
            }
            float healed = _vitals ? _vitals.Heal(healAmount) : 0f;
            float manaBefore = combat ? combat.CurrentMana : 0f;
            if (combat) combat.RestoreMana(manaAmount);
            int manaGained = combat ? Mathf.RoundToInt(combat.CurrentMana - manaBefore) : 0;
            int hpGained = Mathf.RoundToInt(healed);
            if (_sfx && _drink) { _sfx.pitch = 1.18f; _sfx.PlayOneShot(_drink, .7f); }
            string gains = hpGained > 0 && manaGained > 0 ? $"+{hpGained} vida  ·  +{manaGained} maná"
                : hpGained > 0 ? $"+{hpGained} vida" : $"+{manaGained} maná";
            if (_hud) _hud.ShowToast("¡GINEBRITA SPRITE!  " + gains, Pink, 2.2f);
            return true;
        }
    }
}
