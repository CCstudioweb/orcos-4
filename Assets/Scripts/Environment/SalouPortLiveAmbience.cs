using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Orcos4.Environment
{
    /// <summary>
    /// Lightweight, WebGL-friendly Mediterranean harbor ambience for Port de Salou:
    /// 1. Adds smooth multi-harmonic sea-breeze fluttering to un-animated flags, feather sails,
    ///    and banners without fighting existing <see cref="WavingFlag"/> components or detaching
    ///    cloth from flagpoles.
    /// 2. Spawns a small flock of stylized low-poly Mediterranean seagulls gliding and flapping
    ///    lazily high above the harbor basin.
    /// 3. Adds gentle water-matched sea-swell bobbing to un-animated floating buoys/markers
    ///    without double-bobbing any vessel or dock managed by <see cref="MooredVessel"/>.
    ///
    /// Strictly zero mutable static fields (Unity 6 Roslyn UAL0010/UAL0013 compliant).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SalouPortLiveAmbience : MonoBehaviour
    {
        private const string UrpLitShaderName = "Universal Render Pipeline/Lit";
        private const string UrpUnlitShaderName = "Universal Render Pipeline/Unlit";

        // Matches SalouCartoonWater.shader & MooredVessel.cs wave speed
        private const float WaterWaveSpeed = 0.62f;

        [Header("Wind on Un-Animated Flags & Banners")]
        [SerializeField] private bool animateUnanimatedFlags = true;
        [SerializeField, Range(0.2f, 2.0f)] private float windStrength = 1.0f;
        [SerializeField, Range(0.3f, 2.5f)] private float windSpeed = 1.0f;

        [Header("Mediterranean Seagulls")]
        [SerializeField] private bool spawnSeagulls = true;
        [SerializeField, Range(0, 12)] private int seagullCount = 7;
        [SerializeField] private Vector2 harborXRange = new Vector2(-40f, 30f);
        [SerializeField] private Vector2 harborZRange = new Vector2(-160f, -60f);
        [SerializeField] private Vector2 altitudeRange = new Vector2(22f, 34f);

        [Header("Un-Animated Floating Buoys")]
        [SerializeField] private bool animateUnanimatedBuoys = true;
        [SerializeField, Range(0.2f, 2.0f)] private float buoyMotionScale = 1.0f;

        private struct PivotFlagEntry
        {
            public Transform Target;
            public Vector3 RestLocalPosition;
            public Quaternion RestLocalRotation;
            public Vector3 PivotLocal;
            public Vector3 PivotOffset;
            public float Phase;
            public float YawAmplitude;
            public float RollAmplitude;
            public float PitchAmplitude;
            public float SpeedScale;
        }

        private sealed class ClothFlagEntry
        {
            public MeshFilter Filter;
            public Mesh OriginalMesh;
            public Mesh RuntimeMesh;
            public Vector3[] BaseVertices;
            public Vector3[] DisplacedVertices;
            public int LongAxis;
            public int ThinAxis;
            public float PinCoord;
            public float Span;
            public float Phase;
            public float Amplitude;
        }

        private struct BuoyEntry
        {
            public Transform Target;
            public Vector3 OriginPosition;
            public Quaternion OriginRotation;
            public float Phase;
            public float HeaveScale;
            public float TiltScale;
        }

        private struct SeagullAgent
        {
            public Transform Root;
            public Transform LeftWing;
            public Transform RightWing;
            public Vector3 Center;
            public float RadiusX;
            public float RadiusZ;
            public float AngularSpeed;
            public float OrbitPhase;
            public float Direction;
            public float AltitudeAmp;
            public float AltitudeFreq;
            public float AltitudePhase;
            public float Eccentricity;
            public float CyclePeriod;
            public float CyclePhase;
            public float FlapSpeed;
            public float FlapPhase;
            public float BankFactor;
        }

        private readonly List<PivotFlagEntry> _pivotFlags = new List<PivotFlagEntry>(16);
        private readonly List<ClothFlagEntry> _clothFlags = new List<ClothFlagEntry>(4);
        private readonly List<BuoyEntry> _buoys = new List<BuoyEntry>(8);
        private readonly List<SeagullAgent> _seagulls = new List<SeagullAgent>(8);

        private readonly List<Mesh> _ownedMeshes = new List<Mesh>(6);
        private readonly List<Material> _ownedMaterials = new List<Material>(4);

        private GameObject _seagullRoot;
        private bool _initialized;

        public int AnimatedFlagCount => _pivotFlags.Count + _clothFlags.Count;
        public int ActiveSeagullCount => _seagulls.Count;
        public int AnimatedBuoyCount => _buoys.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsurePortAmbienceExists()
        {
            if (FindAnyObjectByType<SalouPortLiveAmbience>() != null)
                return;

            string sceneName = SceneManager.GetActiveScene().name;
            bool isSalouScene =
                sceneName.IndexOf("Salou", StringComparison.OrdinalIgnoreCase) >= 0 ||
                sceneName.IndexOf("Port", StringComparison.OrdinalIgnoreCase) >= 0 ||
                FindAnyObjectByType<MooredVessel>() != null ||
                FindAnyObjectByType<WavingFlag>() != null;

            if (!isSalouScene)
                return;

            var host = new GameObject("SalouPortLiveAmbience");
            host.AddComponent<SalouPortLiveAmbience>();
        }

        private void Start()
        {
            if (_initialized)
                return;

            _initialized = true;
            if (!TryGetComponent<HarbourFleet>(out var fleet))
                fleet = gameObject.AddComponent<HarbourFleet>();
            fleet.Install();

            if (animateUnanimatedFlags || animateUnanimatedBuoys)
            {
                DiscoverSceneTargets();
            }

            if (spawnSeagulls && seagullCount > 0)
            {
                BuildSeagullFlock();
            }
        }

        private void OnEnable()
        {
            if (_seagullRoot != null)
            {
                _seagullRoot.SetActive(true);
            }
        }

        private void OnDisable()
        {
            RestoreSceneTargets();

            if (_seagullRoot != null)
            {
                _seagullRoot.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            RestoreSceneTargets();

            for (int i = 0; i < _clothFlags.Count; i++)
            {
                ClothFlagEntry entry = _clothFlags[i];
                if (entry.Filter != null && entry.OriginalMesh != null)
                {
                    entry.Filter.sharedMesh = entry.OriginalMesh;
                }
            }

            if (_seagullRoot != null)
            {
                Destroy(_seagullRoot);
                _seagullRoot = null;
            }

            for (int i = 0; i < _ownedMeshes.Count; i++)
            {
                if (_ownedMeshes[i] != null)
                {
                    Destroy(_ownedMeshes[i]);
                }
            }
            _ownedMeshes.Clear();

            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null)
                {
                    Destroy(_ownedMaterials[i]);
                }
            }
            _ownedMaterials.Clear();

            _pivotFlags.Clear();
            _clothFlags.Clear();
            _buoys.Clear();
            _seagulls.Clear();
        }

        private void Update()
        {
            float t = Time.time;

            if (animateUnanimatedFlags)
            {
                UpdatePivotFlags(t);
                UpdateClothFlags(t);
            }

            if (spawnSeagulls && _seagulls.Count > 0)
            {
                UpdateSeagulls(t);
            }
        }

        private void LateUpdate()
        {
            if (animateUnanimatedBuoys && _buoys.Count > 0)
            {
                UpdateBuoys(Time.time);
            }
        }

        // =========================================================================
        // 1. SCENE DISCOVERY (SINGLE PASS, ZERO CONFLICT WITH WAVINGFLAG / MOOREDVESSEL)
        // =========================================================================

        private void DiscoverSceneTargets()
        {
            Transform[] allTransforms = FindObjectsByType<Transform>();
            var claimedFlags = new HashSet<Transform>();
            var claimedBuoys = new HashSet<Transform>();

            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform tr = allTransforms[i];
                if (tr == null || !tr.gameObject.activeInHierarchy)
                    continue;

                if (tr == transform || tr.IsChildOf(transform))
                    continue;

                if (animateUnanimatedFlags)
                {
                    TryRegisterFlagOrBanner(tr, claimedFlags);
                }

                if (animateUnanimatedBuoys)
                {
                    TryRegisterBuoy(tr, claimedBuoys);
                }
            }
        }

        private void TryRegisterFlagOrBanner(Transform tr, HashSet<Transform> claimed)
        {
            if (claimed.Contains(tr))
                return;

            string name = tr.name;
            if (!MatchesFlagKeyword(name))
                return;

            if (ShouldExcludeFromFlags(tr, name))
                return;

            // Never fight or duplicate existing WavingFlag components anywhere in this hierarchy
            if (tr.GetComponentInParent<WavingFlag>() != null ||
                tr.GetComponentInChildren<WavingFlag>(true) != null)
                return;

            // Check if this transform itself renders flag geometry
            var renderer = tr.GetComponent<MeshRenderer>();
            var filter = tr.GetComponent<MeshFilter>();
            if (renderer != null && filter != null && filter.sharedMesh != null)
            {
                RegisterFlagRenderer(tr, filter, claimed, ComputeSpatialPhase(tr.position));
                return;
            }

            // Otherwise, handle container flag objects like BeachFlag_Left / BeachFlag_Right
            // whose children are Base, Pole, Sail_Main, Sail_Stripe.
            // Keep Base & Pole fixed and pivot only the sail/cloth children around the pole axis!
            bool isBeachFeather = ContainsIgnoreCase(name, "beachflag") || ContainsIgnoreCase(name, "feather");
            float groupPhase = ComputeSpatialPhase(tr.position);

            int childCount = tr.childCount;
            for (int c = 0; c < childCount; c++)
            {
                Transform child = tr.GetChild(c);
                if (child == null || claimed.Contains(child))
                    continue;

                string childName = child.name;
                if (IsStructuralFlagPart(childName))
                    continue;

                var childRenderer = child.GetComponent<MeshRenderer>();
                var childFilter = child.GetComponent<MeshFilter>();
                if (childRenderer == null || childFilter == null || childFilter.sharedMesh == null)
                    continue;

                if (child.GetComponent<WavingFlag>() != null)
                    continue;

                if (isBeachFeather)
                {
                    // Pivot sail panels cleanly around the vertical pole at local (0, y, 0)
                    Vector3 restPos = child.localPosition;
                    Vector3 pivotLocal = new Vector3(0f, restPos.y, 0f);
                    _pivotFlags.Add(new PivotFlagEntry
                    {
                        Target = child,
                        RestLocalPosition = restPos,
                        RestLocalRotation = child.localRotation,
                        PivotLocal = pivotLocal,
                        PivotOffset = restPos - pivotLocal,
                        Phase = groupPhase,
                        YawAmplitude = 8.5f,
                        RollAmplitude = 1.4f,
                        PitchAmplitude = 0.7f,
                        SpeedScale = 1.08f
                    });
                    claimed.Add(child);
                }
                else
                {
                    RegisterFlagRenderer(child, childFilter, claimed, groupPhase);
                }
            }
        }

        private void RegisterFlagRenderer(
            Transform tr,
            MeshFilter filter,
            HashSet<Transform> claimed,
            float sharedPhase)
        {
            Mesh srcMesh = filter.sharedMesh;
            if (srcMesh == null)
                return;

            // If it is a readable, thin subdivided cloth mesh (not a 24-vert Unity Cube primitive),
            // apply smooth vertex cloth ripple pinned along its pole hoist edge.
            if (srcMesh.isReadable && TryRegisterSubdividedCloth(filter, srcMesh, sharedPhase))
            {
                claimed.Add(tr);
                return;
            }

            // For rigid/low-poly flag meshes (e.g. Lifeguard Flag_Green cube), pivot cleanly around
            // the nearest sibling pole or hoist edge so it NEVER detaches from its pole.
            Vector3 restPos = tr.localPosition;
            Quaternion restRot = tr.localRotation;
            Vector3 pivotLocal = ComputeHoistPivotLocal(tr, srcMesh.bounds);

            _pivotFlags.Add(new PivotFlagEntry
            {
                Target = tr,
                RestLocalPosition = restPos,
                RestLocalRotation = restRot,
                PivotLocal = pivotLocal,
                PivotOffset = restPos - pivotLocal,
                Phase = sharedPhase,
                YawAmplitude = 11.5f,
                RollAmplitude = 2.6f,
                PitchAmplitude = 1.1f,
                SpeedScale = 1.0f
            });
            claimed.Add(tr);
        }

        private bool TryRegisterSubdividedCloth(MeshFilter filter, Mesh srcMesh, float phase)
        {
            int vertCount = srcMesh.vertexCount;
            if (vertCount < 36 || vertCount > 640)
                return false;

            Vector3 size = srcMesh.bounds.size;
            float maxDim = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            float minDim = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
            if (maxDim < 0.05f || minDim > maxDim * 0.18f)
                return false;

            int thinAxis = (size.z <= size.x && size.z <= size.y) ? 2 : (size.x <= size.y ? 0 : 1);
            int longAxis;
            if (thinAxis == 2)
                longAxis = size.x >= size.y ? 0 : 1;
            else if (thinAxis == 0)
                longAxis = size.z >= size.y ? 2 : 1;
            else
                longAxis = size.x >= size.z ? 0 : 2;

            float minLong = srcMesh.bounds.min[longAxis];
            float maxLong = srcMesh.bounds.max[longAxis];
            float span = Mathf.Max(0.05f, maxLong - minLong);

            // Pin at the end closest to local origin (hoist edge), or min end if centered
            float pinCoord = Mathf.Abs(minLong) <= Mathf.Abs(maxLong) ? minLong : maxLong;

            Mesh runtimeMesh = Instantiate(srcMesh);
            runtimeMesh.name = srcMesh.name + "_AmbienceCloth";
            filter.sharedMesh = runtimeMesh;
            _ownedMeshes.Add(runtimeMesh);

            Vector3[] baseVerts = runtimeMesh.vertices;
            _clothFlags.Add(new ClothFlagEntry
            {
                Filter = filter,
                OriginalMesh = srcMesh,
                RuntimeMesh = runtimeMesh,
                BaseVertices = baseVerts,
                DisplacedVertices = new Vector3[baseVerts.Length],
                LongAxis = longAxis,
                ThinAxis = thinAxis,
                PinCoord = pinCoord,
                Span = span,
                Phase = phase,
                Amplitude = Mathf.Clamp(span * 0.085f, 0.04f, 0.18f)
            });

            return true;
        }

        private static Vector3 ComputeHoistPivotLocal(Transform tr, Bounds localBounds)
        {
            Vector3 restPos = tr.localPosition;

            // 1. Prefer the exact horizontal position of an adjacent sibling flagpole (e.g. Flag_Pole next to Flag_Green)
            Transform parent = tr.parent;
            if (parent != null)
            {
                float bestSqDist = 9.0f; // within 3m in parent space
                bool foundPole = false;
                Vector3 bestPolePos = Vector3.zero;

                int siblingCount = parent.childCount;
                for (int i = 0; i < siblingCount; i++)
                {
                    Transform sibling = parent.GetChild(i);
                    if (sibling == null || sibling == tr)
                        continue;

                    string sName = sibling.name;
                    if (!ContainsIgnoreCase(sName, "pole") && !ContainsIgnoreCase(sName, "mast"))
                        continue;

                    Vector3 delta = sibling.localPosition - restPos;
                    float horizSq = delta.x * delta.x + delta.z * delta.z;
                    if (horizSq < bestSqDist)
                    {
                        bestSqDist = horizSq;
                        bestPolePos = sibling.localPosition;
                        foundPole = true;
                    }
                }

                if (foundPole)
                {
                    return new Vector3(bestPolePos.x, restPos.y, bestPolePos.z);
                }
            }

            // 2. Fallback: pin at the negative-side edge along the flag's widest horizontal axis
            Vector3 scaledExtents = Vector3.Scale(localBounds.extents, tr.localScale);
            Vector3 localEdgeOffset = scaledExtents.x >= scaledExtents.z
                ? new Vector3(-Mathf.Abs(scaledExtents.x), 0f, 0f)
                : new Vector3(0f, 0f, -Mathf.Abs(scaledExtents.z));

            return restPos + tr.localRotation * localEdgeOffset;
        }

        private void TryRegisterBuoy(Transform tr, HashSet<Transform> claimed)
        {
            string name = tr.name;
            if (!MatchesBuoyKeyword(name))
                return;

            if (ShouldExcludeFromBuoys(tr, name))
                return;

            // Never double-bob anything already animated by MooredVessel
            if (tr.GetComponentInParent<MooredVessel>() != null ||
                tr.GetComponentInChildren<MooredVessel>(true) != null)
                return;

            // Only register the top-most buoy root, regardless of FindObjectsByType iteration order
            Transform ancestor = tr.parent;
            while (ancestor != null)
            {
                if (claimed.Contains(ancestor))
                    return;

                if (MatchesBuoyKeyword(ancestor.name) && !ShouldExcludeFromBuoys(ancestor, ancestor.name))
                    return;

                ancestor = ancestor.parent;
            }

            // Verify this buoy actually sits in the harbor water (WaterY = 0.05m), not on LandY = 1.45m
            float worldY = tr.position.y;
            if (worldY > 0.85f || worldY < -1.5f)
                return;

            if (tr.GetComponentInChildren<Renderer>(true) == null)
                return;

            claimed.Add(tr);
            _buoys.Add(new BuoyEntry
            {
                Target = tr,
                OriginPosition = tr.position,
                OriginRotation = tr.rotation,
                Phase = ComputeSpatialPhase(tr.position),
                HeaveScale = 0.056f,
                TiltScale = 0.145f
            });
        }

        // =========================================================================
        // 2. REALISTIC MEDITERRANEAN WIND ON FLAGS & BANNERS
        // =========================================================================

        private void UpdatePivotFlags(float time)
        {
            int count = _pivotFlags.Count;
            if (count == 0)
                return;

            float speed = windSpeed;
            float strength = windStrength;

            for (int i = 0; i < count; i++)
            {
                PivotFlagEntry entry = _pivotFlags[i];
                if (entry.Target == null)
                    continue;

                float t = time * speed * entry.SpeedScale;
                float p = entry.Phase;

                // Smooth Mediterranean sea-breeze gust envelope (never goes dead-static)
                float gust = 0.72f
                    + 0.22f * Mathf.Sin(time * 0.41f + p * 0.37f)
                    + 0.12f * Mathf.Sin(time * 0.97f + p * 0.83f);

                float amp = gust * strength;

                // Multi-harmonic fluttering: primary breeze sway + mid ripple + crisp flutter
                float yaw = (
                    Mathf.Sin(t * 2.15f + p) * 0.65f +
                    Mathf.Sin(t * 4.75f + p * 1.63f) * 0.25f +
                    Mathf.Cos(t * 7.60f + p * 0.71f) * 0.10f
                ) * entry.YawAmplitude * amp;

                float roll = (
                    Mathf.Sin(t * 3.05f + p + 0.85f) * 0.70f +
                    Mathf.Cos(t * 6.30f + p * 1.31f) * 0.30f
                ) * entry.RollAmplitude * amp;

                float pitch = Mathf.Sin(t * 2.65f + p + 1.9f) * entry.PitchAmplitude * amp;

                Quaternion deltaRot = Quaternion.Euler(pitch, yaw, roll);
                entry.Target.localPosition = entry.PivotLocal + deltaRot * entry.PivotOffset;
                entry.Target.localRotation = deltaRot * entry.RestLocalRotation;
            }
        }

        private void UpdateClothFlags(float time)
        {
            int count = _clothFlags.Count;
            if (count == 0)
                return;

            float speed = windSpeed * 4.5f;
            float strength = windStrength;

            for (int i = 0; i < count; i++)
            {
                ClothFlagEntry entry = _clothFlags[i];
                if (entry.RuntimeMesh == null || entry.BaseVertices == null)
                    continue;

                float t = time * speed + entry.Phase;
                float gust = 0.78f + 0.22f * Mathf.Sin(time * 0.45f + entry.Phase);
                float amp = entry.Amplitude * strength * gust;

                Vector3[] baseVerts = entry.BaseVertices;
                Vector3[] outVerts = entry.DisplacedVertices;
                int vCount = baseVerts.Length;
                int longAxis = entry.LongAxis;
                int thinAxis = entry.ThinAxis;
                float pinCoord = entry.PinCoord;
                float invSpan = 1f / entry.Span;

                for (int v = 0; v < vCount; v++)
                {
                    Vector3 p = baseVerts[v];
                    float ratio = Mathf.Clamp01(Mathf.Abs(p[longAxis] - pinCoord) * invSpan);
                    float pinWeight = ratio * ratio;

                    float wave1 = Mathf.Sin(ratio * 4.4f - t + p.y * 0.7f);
                    float wave2 = Mathf.Cos(ratio * 8.9f - t * 1.42f - p.y * 1.05f) * 0.34f;
                    p[thinAxis] += (wave1 + wave2) * amp * pinWeight;
                    p.y += Mathf.Sin(ratio * 2.9f - t * 0.88f) * (amp * 0.18f) * pinWeight;
                    outVerts[v] = p;
                }

                entry.RuntimeMesh.vertices = outVerts;
                entry.RuntimeMesh.RecalculateNormals();
            }
        }

        // =========================================================================
        // 3. AMBIENT MEDITERRANEAN SEAGULLS (PROCEDURAL LOW-POLY URP LIT)
        // =========================================================================

        private void BuildSeagullFlock()
        {
            Shader shader = Shader.Find(UrpLitShaderName) ?? Shader.Find(UrpUnlitShaderName);
            if (shader == null)
                return;

            Material matWhite = CreateGullMaterial(shader, "M_SalouSeagull_White", new Color(0.96f, 0.96f, 0.94f, 1f), 0.16f);
            Material matGrey = CreateGullMaterial(shader, "M_SalouSeagull_SlateGrey", new Color(0.37f, 0.42f, 0.48f, 1f), 0.14f);
            Material matBeak = CreateGullMaterial(shader, "M_SalouSeagull_Beak", new Color(0.95f, 0.72f, 0.18f, 1f), 0.25f);

            Mesh bodyMesh = BuildSeagullBodyMesh();
            Mesh leftWingMesh = BuildSeagullWingMesh(isRightWing: false);
            Mesh rightWingMesh = BuildSeagullWingMesh(isRightWing: true);

            _ownedMeshes.Add(bodyMesh);
            _ownedMeshes.Add(leftWingMesh);
            _ownedMeshes.Add(rightWingMesh);

            Material[] bodyMats = { matWhite, matBeak, matGrey };
            Material[] wingMats = { matWhite, matGrey };

            _seagullRoot = new GameObject("SalouHarbor_Seagulls");
            _seagullRoot.transform.SetParent(transform, false);

            float xMin = Mathf.Min(harborXRange.x, harborXRange.y);
            float xMax = Mathf.Max(harborXRange.x, harborXRange.y);
            float zMin = Mathf.Min(harborZRange.x, harborZRange.y);
            float zMax = Mathf.Max(harborZRange.x, harborZRange.y);
            float yMin = Mathf.Min(altitudeRange.x, altitudeRange.y);
            float yMax = Mathf.Max(altitudeRange.x, altitudeRange.y);

            for (int i = 0; i < seagullCount; i++)
            {
                // Deterministic golden-ratio spread across Port de Salou harbor basin
                float f = (i + 0.5f) / Mathf.Max(1, seagullCount);
                float h1 = Hash01(i * 17 + 3);
                float h2 = Hash01(i * 29 + 11);
                float h3 = Hash01(i * 43 + 7);
                float h4 = Hash01(i * 61 + 19);

                float radiusX = Mathf.Lerp(13.5f, 23.5f, h1);
                float radiusZ = Mathf.Lerp(14.0f, 26.0f, h2);

                // Keep entire orbit nicely inside the requested harbor sky volume
                float cxMin = Mathf.Min(xMin + radiusX * 0.65f, (xMin + xMax) * 0.5f);
                float cxMax = Mathf.Max(xMax - radiusX * 0.65f, (xMin + xMax) * 0.5f);
                float czMin = Mathf.Min(zMin + radiusZ * 0.65f, (zMin + zMax) * 0.5f);
                float czMax = Mathf.Max(zMax - radiusZ * 0.65f, (zMin + zMax) * 0.5f);

                float cx = Mathf.Lerp(cxMin, cxMax, Mathf.Repeat(f * 1.37f + h3 * 0.25f, 1f));
                float cz = Mathf.Lerp(czMin, czMax, Mathf.Repeat(f + h4 * 0.35f, 1f));
                float cy = Mathf.Lerp(yMin + 1.8f, yMax - 1.8f, Mathf.Repeat(h2 * 0.7f + f * 0.6f, 1f));

                float scale = Mathf.Lerp(1.05f, 1.28f, h3); // ~1.45m - 1.75m readable Mediterranean wingspan

                var gullGo = new GameObject("Seagull_" + (i + 1));
                gullGo.transform.SetParent(_seagullRoot.transform, false);
                gullGo.transform.localScale = Vector3.one * scale;

                ConfigureRenderer(gullGo, bodyMesh, bodyMats);

                var leftWingGo = new GameObject("Wing_L");
                leftWingGo.transform.SetParent(gullGo.transform, false);
                leftWingGo.transform.localPosition = new Vector3(-0.07f, 0.03f, 0.04f);
                ConfigureRenderer(leftWingGo, leftWingMesh, wingMats);

                var rightWingGo = new GameObject("Wing_R");
                rightWingGo.transform.SetParent(gullGo.transform, false);
                rightWingGo.transform.localPosition = new Vector3(0.07f, 0.03f, 0.04f);
                ConfigureRenderer(rightWingGo, rightWingMesh, wingMats);

                float avgRadius = 0.5f * (radiusX + radiusZ);
                float cruiseSpeed = Mathf.Lerp(6.8f, 9.2f, h4);
                float dir = (i % 2 == 0) ? 1f : -1f;

                _seagulls.Add(new SeagullAgent
                {
                    Root = gullGo.transform,
                    LeftWing = leftWingGo.transform,
                    RightWing = rightWingGo.transform,
                    Center = new Vector3(cx, cy, cz),
                    RadiusX = radiusX,
                    RadiusZ = radiusZ,
                    AngularSpeed = cruiseSpeed / Mathf.Max(8f, avgRadius),
                    OrbitPhase = f * Mathf.PI * 2f + h1 * 1.9f,
                    Direction = dir,
                    AltitudeAmp = Mathf.Lerp(1.1f, 2.0f, h2),
                    AltitudeFreq = Mathf.Lerp(0.19f, 0.33f, h3),
                    AltitudePhase = h4 * Mathf.PI * 2f,
                    Eccentricity = Mathf.Lerp(0.06f, 0.16f, h1),
                    CyclePeriod = Mathf.Lerp(6.5f, 9.8f, h2),
                    CyclePhase = h3,
                    FlapSpeed = Mathf.Lerp(9.5f, 12.2f, h4),
                    FlapPhase = h1 * Mathf.PI * 2f,
                    BankFactor = Mathf.Lerp(5.8f, 7.2f, h2)
                });
            }

            // Place gulls immediately on frame 0 so there is never a single frame at world origin
            UpdateSeagulls(Time.time);
        }

        private void UpdateSeagulls(float time)
        {
            int count = _seagulls.Count;
            for (int i = 0; i < count; i++)
            {
                SeagullAgent g = _seagulls[i];
                if (g.Root == null)
                    continue;

                // Smooth elliptical orbit with subtle thermal drift harmonic (closed-form pos, vel, acc)
                float theta = g.OrbitPhase + time * g.AngularSpeed * g.Direction;
                float w = g.AngularSpeed * g.Direction;
                float twoTheta = theta * 2f;
                float w2 = w * 2f;

                float sinT = Mathf.Sin(theta);
                float cosT = Mathf.Cos(theta);
                float sin2T = Mathf.Sin(twoTheta);
                float cos2T = Mathf.Cos(twoTheta);

                float ecc = g.Eccentricity;
                float x = g.Center.x + g.RadiusX * (cosT + ecc * cos2T);
                float z = g.Center.z + g.RadiusZ * (sinT - ecc * 0.7f * sin2T);

                float altArg = time * g.AltitudeFreq + g.AltitudePhase;
                float y = g.Center.y + Mathf.Sin(altArg) * g.AltitudeAmp;

                float vx = g.RadiusX * (-sinT * w - ecc * sin2T * w2);
                float vz = g.RadiusZ * (cosT * w - ecc * 0.7f * cos2T * w2);
                float vy = Mathf.Cos(altArg) * g.AltitudeAmp * g.AltitudeFreq;

                float ax = g.RadiusX * (-cosT * w * w - ecc * cos2T * w2 * w2);
                float az = g.RadiusZ * (-sinT * w * w + ecc * 0.7f * sin2T * w2 * w2);

                Vector3 vel = new Vector3(vx, vy, vz);
                float speedSq = vel.sqrMagnitude;
                if (speedSq > 0.0001f)
                {
                    Vector3 forward = vel / Mathf.Sqrt(speedSq);
                    Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                    float lateralAcc = ax * right.x + az * right.z;

                    // Lean cleanly into turns: right turn (lateralAcc > 0) dips right wing (negative Z roll)
                    float bankDeg = Mathf.Clamp(-lateralAcc * g.BankFactor, -28f, 28f);

                    g.Root.position = new Vector3(x, y, z);
                    g.Root.rotation = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(0f, 0f, bankDeg);
                }

                // Natural Mediterranean gull flap-then-glide wing rhythm
                float cycleT = Mathf.Repeat(time / g.CyclePeriod + g.CyclePhase, 1f);
                float flapEnvelope = 0f;
                const float flapWindow = 0.40f;
                if (cycleT < flapWindow)
                {
                    float u = cycleT / flapWindow;
                    flapEnvelope = Mathf.Sin(u * Mathf.PI);
                }

                // Subtle soaring dihedral during glides + smooth sinusoidal beats while flapping
                float glideDihedral = 8.5f + 2.8f * Mathf.Sin(time * 0.95f + g.FlapPhase);
                float flapOffset = flapEnvelope * Mathf.Sin(time * g.FlapSpeed + g.FlapPhase) * 31f;
                float wingDeg = glideDihedral + flapOffset;

                if (g.RightWing != null)
                {
                    g.RightWing.localRotation = Quaternion.Euler(0f, 0f, wingDeg);
                }

                if (g.LeftWing != null)
                {
                    g.LeftWing.localRotation = Quaternion.Euler(0f, 0f, -wingDeg);
                }
            }
        }

        private Material CreateGullMaterial(Shader shader, string matName, Color baseColor, float smoothness)
        {
            var mat = new Material(shader)
            {
                name = matName
            };

            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", baseColor);
            else if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", baseColor);

            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", smoothness);

            if (mat.HasProperty("_Metallic"))
                mat.SetFloat("_Metallic", 0f);

            _ownedMaterials.Add(mat);
            return mat;
        }

        private static void ConfigureRenderer(GameObject go, Mesh mesh, Material[] materials)
        {
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = materials;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private static Mesh BuildSeagullBodyMesh()
        {
            var verts = new List<Vector3>(24);
            var whiteTris = new List<int>(48);
            var beakTris = new List<int>(18);
            var greyTris = new List<int>(18);

            // Streamlined stylized gull fuselage (+Z forward, +Y up)
            int tailTip = AddVert(verts, new Vector3(0.00f, 0.01f, -0.44f));
            int tailL = AddVert(verts, new Vector3(-0.11f, 0.01f, -0.37f));
            int tailR = AddVert(verts, new Vector3(0.11f, 0.01f, -0.37f));
            int tailRoot = AddVert(verts, new Vector3(0.00f, -0.02f, -0.18f));

            int midTop = AddVert(verts, new Vector3(0.00f, 0.095f, 0.02f));
            int midBot = AddVert(verts, new Vector3(0.00f, -0.075f, 0.04f));
            int midL = AddVert(verts, new Vector3(-0.095f, 0.01f, 0.03f));
            int midR = AddVert(verts, new Vector3(0.095f, 0.01f, 0.03f));

            int headTop = AddVert(verts, new Vector3(0.00f, 0.085f, 0.31f));
            int headBot = AddVert(verts, new Vector3(0.00f, 0.005f, 0.30f));
            int headL = AddVert(verts, new Vector3(-0.048f, 0.045f, 0.29f));
            int headR = AddVert(verts, new Vector3(0.048f, 0.045f, 0.29f));

            int beakTip = AddVert(verts, new Vector3(0.00f, 0.028f, 0.45f));

            // Back mantle (subtle slate-grey saddle on upper back)
            AddOutwardTri(verts, greyTris, midTop, midL, tailRoot, Vector3.up + Vector3.left);
            AddOutwardTri(verts, greyTris, midTop, tailRoot, midR, Vector3.up + Vector3.right);

            // Lower torso & 3D tail fan (crisp white; separate underside verts prevent normal cancellation)
            AddOutwardTri(verts, whiteTris, midBot, tailRoot, midL, Vector3.down + Vector3.left);
            AddOutwardTri(verts, whiteTris, midBot, midR, tailRoot, Vector3.down + Vector3.right);

            int tailBotRoot = AddVert(verts, new Vector3(0.00f, -0.028f, -0.18f));
            int tailBotL = AddVert(verts, new Vector3(-0.11f, -0.002f, -0.37f));
            int tailBotR = AddVert(verts, new Vector3(0.11f, -0.002f, -0.37f));
            int tailBotTip = AddVert(verts, new Vector3(0.00f, -0.002f, -0.44f));

            AddOutwardTri(verts, whiteTris, tailRoot, tailL, tailTip, Vector3.up);
            AddOutwardTri(verts, whiteTris, tailRoot, tailTip, tailR, Vector3.up);
            AddOutwardTri(verts, whiteTris, tailBotRoot, tailBotTip, tailBotL, Vector3.down);
            AddOutwardTri(verts, whiteTris, tailBotRoot, tailBotR, tailBotTip, Vector3.down);

            // Front chest & neck/head (crisp white)
            AddOutwardTri(verts, whiteTris, midTop, headTop, midL, Vector3.up + Vector3.left);
            AddOutwardTri(verts, whiteTris, midTop, midR, headTop, Vector3.up + Vector3.right);
            AddOutwardTri(verts, whiteTris, headTop, headL, midL, Vector3.up + Vector3.left);
            AddOutwardTri(verts, whiteTris, headTop, midR, headR, Vector3.up + Vector3.right);

            AddOutwardTri(verts, whiteTris, midBot, midL, headBot, Vector3.down + Vector3.left);
            AddOutwardTri(verts, whiteTris, midBot, headBot, midR, Vector3.down + Vector3.right);
            AddOutwardTri(verts, whiteTris, headBot, midL, headL, Vector3.down + Vector3.left);
            AddOutwardTri(verts, whiteTris, headBot, headR, midR, Vector3.down + Vector3.right);

            // Yellow-orange Mediterranean gull beak
            AddOutwardTri(verts, beakTris, headTop, beakTip, headL, Vector3.up + Vector3.left);
            AddOutwardTri(verts, beakTris, headTop, headR, beakTip, Vector3.up + Vector3.right);
            AddOutwardTri(verts, beakTris, headBot, headL, beakTip, Vector3.down + Vector3.left);
            AddOutwardTri(verts, beakTris, headBot, beakTip, headR, Vector3.down + Vector3.right);

            var mesh = new Mesh
            {
                name = "SalouSeagull_Body",
                subMeshCount = 3
            };
            mesh.SetVertices(verts);
            mesh.SetTriangles(whiteTris, 0);
            mesh.SetTriangles(beakTris, 1);
            mesh.SetTriangles(greyTris, 2);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildSeagullWingMesh(bool isRightWing)
        {
            float sx = isRightWing ? 1f : -1f;
            var verts = new List<Vector3>(12);
            var innerTris = new List<int>(30);
            var tipTris = new List<int>(24);

            // Classic gull "M-wing" swept silhouette pivoted at shoulder x = 0:
            // Root (shoulder) -> Elbow (slightly forward & arched up) -> Tapered swept-back wingtip
            int rootLead = AddVert(verts, new Vector3(0.00f, 0.015f, 0.13f));
            int rootTrail = AddVert(verts, new Vector3(0.00f, 0.005f, -0.11f));
            int rootBelly = AddVert(verts, new Vector3(0.00f, -0.022f, 0.01f));

            int elbowLead = AddVert(verts, new Vector3(0.34f * sx, 0.055f, 0.15f));
            int elbowTrail = AddVert(verts, new Vector3(0.32f * sx, 0.035f, -0.06f));
            int elbowBelly = AddVert(verts, new Vector3(0.33f * sx, 0.018f, 0.04f));

            int tipLead = AddVert(verts, new Vector3(0.72f * sx, -0.015f, -0.04f));
            int tipTrail = AddVert(verts, new Vector3(0.68f * sx, -0.020f, -0.15f));

            // Inner wing (Submesh 0: coastal white)
            AddOutwardTri(verts, innerTris, rootLead, elbowLead, rootTrail, Vector3.up);
            AddOutwardTri(verts, innerTris, elbowLead, elbowTrail, rootTrail, Vector3.up);

            AddOutwardTri(verts, innerTris, rootLead, rootBelly, elbowLead, Vector3.down + Vector3.forward);
            AddOutwardTri(verts, innerTris, elbowLead, rootBelly, elbowBelly, Vector3.down + Vector3.forward);
            AddOutwardTri(verts, innerTris, rootBelly, rootTrail, elbowBelly, Vector3.down + Vector3.back);
            AddOutwardTri(verts, innerTris, elbowBelly, rootTrail, elbowTrail, Vector3.down + Vector3.back);

            // Outer primary feathers / swept tip (Submesh 1: slate-grey tip)
            AddOutwardTri(verts, tipTris, elbowLead, tipLead, elbowTrail, Vector3.up);
            AddOutwardTri(verts, tipTris, tipLead, tipTrail, elbowTrail, Vector3.up);

            AddOutwardTri(verts, tipTris, elbowLead, elbowBelly, tipLead, Vector3.down + Vector3.forward);
            AddOutwardTri(verts, tipTris, elbowBelly, tipTrail, tipLead, Vector3.down);
            AddOutwardTri(verts, tipTris, elbowBelly, elbowTrail, tipTrail, Vector3.down + Vector3.back);

            var mesh = new Mesh
            {
                name = isRightWing ? "SalouSeagull_WingR" : "SalouSeagull_WingL",
                subMeshCount = 2
            };
            mesh.SetVertices(verts);
            mesh.SetTriangles(innerTris, 0);
            mesh.SetTriangles(tipTris, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static int AddVert(List<Vector3> verts, Vector3 v)
        {
            int idx = verts.Count;
            verts.Add(v);
            return idx;
        }

        private static void AddOutwardTri(List<Vector3> verts, List<int> tris, int i0, int i1, int i2, Vector3 outwardHint)
        {
            Vector3 normal = Vector3.Cross(verts[i1] - verts[i0], verts[i2] - verts[i0]);
            if (Vector3.Dot(normal, outwardHint) >= 0f)
            {
                tris.Add(i0);
                tris.Add(i1);
                tris.Add(i2);
            }
            else
            {
                tris.Add(i0);
                tris.Add(i2);
                tris.Add(i1);
            }
        }

        // =========================================================================
        // 4. HARBOR BUOY BOBBING (SYNCED WITH SALOUCARTOONWATER, ZERO DOUBLE-BOB)
        // =========================================================================

        private void UpdateBuoys(float time)
        {
            int count = _buoys.Count;
            float t = time * WaterWaveSpeed;
            float scale = buoyMotionScale;

            for (int i = 0; i < count; i++)
            {
                BuoyEntry b = _buoys[i];
                if (b.Target == null)
                    continue;

                Vector3 origin = b.OriginPosition;

                // Exact three wave components of SalouCartoonWater.shader
                float a = origin.x * 0.19f + origin.z * 0.14f + t * 1.9f;
                float cWave = origin.x * 0.11f - origin.z * 0.23f + t * 1.4f;
                float dWave = (origin.x - origin.z) * 0.31f + t * 2.3f;

                float heave = b.HeaveScale * scale * (Mathf.Sin(a) + Mathf.Cos(cWave) + 0.35f * Mathf.Sin(dWave));
                float dx = b.TiltScale * scale * (0.19f * Mathf.Cos(a) - 0.11f * Mathf.Sin(cWave) + 0.1085f * Mathf.Cos(dWave));
                float dz = b.TiltScale * scale * (0.14f * Mathf.Cos(a) + 0.23f * Mathf.Sin(cWave) - 0.1085f * Mathf.Cos(dWave));

                Quaternion swellTilt = Quaternion.FromToRotation(Vector3.up, new Vector3(-dx, 1f, -dz));
                float chainYaw = Mathf.Sin(time * 0.55f + b.Phase) * 4.5f * scale;
                Quaternion yawRot = Quaternion.Euler(0f, chainYaw, 0f);

                b.Target.SetPositionAndRotation(
                    origin + Vector3.up * heave,
                    swellTilt * yawRot * b.OriginRotation);
            }
        }

        // =========================================================================
        // 5. RESTORATION & FILTERING HELPERS (ZERO STATIC FIELDS)
        // =========================================================================

        private void RestoreSceneTargets()
        {
            for (int i = 0; i < _pivotFlags.Count; i++)
            {
                PivotFlagEntry entry = _pivotFlags[i];
                if (entry.Target != null)
                {
                    entry.Target.localPosition = entry.RestLocalPosition;
                    entry.Target.localRotation = entry.RestLocalRotation;
                }
            }

            for (int i = 0; i < _buoys.Count; i++)
            {
                BuoyEntry b = _buoys[i];
                if (b.Target != null)
                {
                    b.Target.SetPositionAndRotation(b.OriginPosition, b.OriginRotation);
                }
            }
        }

        private static bool MatchesFlagKeyword(string name)
        {
            return ContainsIgnoreCase(name, "flag")
                || ContainsIgnoreCase(name, "bandera")
                || ContainsIgnoreCase(name, "pennant")
                || ContainsIgnoreCase(name, "banner");
        }

        private static bool ShouldExcludeFromFlags(Transform tr, string name)
        {
            if (tr is RectTransform ||
                tr.GetComponentInParent<Canvas>() != null ||
                tr.GetComponent<Camera>() != null ||
                tr.GetComponent<Light>() != null)
                return true;

            // Never animate poles, containers, UI, signboards, buildings, or buoy hierarchies as flags
            if (IsStructuralFlagPart(name))
                return true;

            if (ContainsIgnoreCase(name, "sign")
                || ContainsIgnoreCase(name, "cartel")
                || ContainsIgnoreCase(name, "poster")
                || ContainsIgnoreCase(name, "corner")
                || ContainsIgnoreCase(name, "building")
                || ContainsIgnoreCase(name, "wall")
                || ContainsIgnoreCase(name, "buoy")
                || ContainsIgnoreCase(name, "boya")
                || ContainsIgnoreCase(name, "hud")
                || ContainsIgnoreCase(name, "canvas"))
                return true;

            Transform ancestor = tr.parent;
            while (ancestor != null)
            {
                if (ContainsIgnoreCase(ancestor.name, "buoy") || ContainsIgnoreCase(ancestor.name, "boya"))
                    return true;
                ancestor = ancestor.parent;
            }

            return false;
        }

        private static bool IsStructuralFlagPart(string name)
        {
            return ContainsIgnoreCase(name, "pole")
                || ContainsIgnoreCase(name, "mast")
                || ContainsIgnoreCase(name, "base")
                || ContainsIgnoreCase(name, "finial")
                || ContainsIgnoreCase(name, "stand")
                || ContainsIgnoreCase(name, "bracket");
        }

        private static bool MatchesBuoyKeyword(string name)
        {
            return ContainsIgnoreCase(name, "buoy")
                || ContainsIgnoreCase(name, "boya")
                || ContainsIgnoreCase(name, "floatmarker")
                || ContainsIgnoreCase(name, "channelmarker");
        }

        private static bool ShouldExcludeFromBuoys(Transform tr, string name)
        {
            if (tr is RectTransform || tr.GetComponentInParent<Canvas>() != null)
                return true;

            return ContainsIgnoreCase(name, "lifebuoy")
                || ContainsIgnoreCase(name, "salvavidas")
                || ContainsIgnoreCase(name, "post")
                || ContainsIgnoreCase(name, "sign")
                || ContainsIgnoreCase(name, "beacon")
                || ContainsIgnoreCase(name, "pole")
                || ContainsIgnoreCase(name, "dock")
                || ContainsIgnoreCase(name, "pier")
                || ContainsIgnoreCase(name, "quay")
                || ContainsIgnoreCase(name, "boat")
                || ContainsIgnoreCase(name, "yacht")
                || ContainsIgnoreCase(name, "jetski")
                || ContainsIgnoreCase(name, "marina");
        }

        private static bool ContainsIgnoreCase(string source, string value)
        {
            return !string.IsNullOrEmpty(source) &&
                   source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static float ComputeSpatialPhase(Vector3 worldPos)
        {
            return (worldPos.x * 0.37f + worldPos.z * 0.53f + worldPos.y * 0.19f) % (Mathf.PI * 2f);
        }

        private static float Hash01(int seed)
        {
            uint x = (uint)seed * 747796405u + 2891336453u;
            x = ((x >> (int)((x >> 28) + 4u)) ^ x) * 277803737u;
            x = (x >> 22) ^ x;
            return (x & 0x00FFFFFFu) / 16777215f;
        }
    }
}
