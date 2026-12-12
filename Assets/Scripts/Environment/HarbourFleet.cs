using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orcos4.Environment
{
    // Attach to the real moorings and parking spots, which already own their
    // movement, physics, crew and network identities. No new gameplay objects.
    [DisallowMultipleComponent]
    public sealed class HarbourFleet : MonoBehaviour
    {
        readonly Dictionary<(Color32, bool), Material> finishes = new();
        readonly List<MeshRenderer> replaced = new();
        readonly List<GameObject> models = new();
        Shader shader;

        public int CarCount { get; private set; }
        public int VesselCount { get; private set; }
        public int JetCount { get; private set; }
        public int TenderCount { get; private set; }

        static Dictionary<string, Mesh[]> Library(string path, int levels)
        {
            var models = new Dictionary<string, Mesh[]>();
            foreach (Mesh mesh in Resources.LoadAll<Mesh>(path))
            {
                int split = mesh.name.LastIndexOf('_');
                if (split <= 0 || !int.TryParse(mesh.name.Substring(split+1), out int n) || n < 0 || n >= levels)
                    continue;
                string key = mesh.name.Substring(0, split);
                if (!models.TryGetValue(key, out var group)) models[key] = group = new Mesh[levels];
                group[n] = mesh;
            }
            return models;
        }

        static Color32 Colour(byte r, byte g, byte b) => new(r, g, b, 255);

        static Color32 Coachwork(Transform root, Material paint)
        {
            if (root.name == "Espigon_RedSUV") return Colour(174,49,44);
            if (root.name == "Espigon_DarkCar") return Colour(54,63,75);
            if (root.name == "Espigon_WhiteSUV") return Colour(224,227,219);
            return paint.name switch
            {
                "Graphite" => Colour(58,70,83),
                "Azure" => Colour(26,104,161),
                "Garnet" => Colour(172,46,49),
                "Silver" => Colour(168,185,194),
                _ => Colour(233,233,224)
            };
        }

        static Color32 Stripe(Transform root)
        {
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            foreach (var m in renderer.sharedMaterials)
            {
                if (!m) continue;
                string n = m.name;
                if (n.StartsWith("M_JetSki", StringComparison.Ordinal) ||
                    n == "M_YellowAccent" || n.StartsWith("M_Boat", StringComparison.Ordinal) && !m.mainTexture)
                    return m.color;
            }
            return Colour(19,80,127);
        }

        Material Finish(Color32 tint, bool marine)
        {
            if (finishes.TryGetValue((tint,marine), out var m)) return m;
            m = new Material(shader)
            {
                name = (marine ? "Enamel " : "Lacquer ") + ColorUtility.ToHtmlStringRGB(tint),
                enableInstancing = true
            };
            m.SetColor("_Paint", tint);
            m.SetFloat("_Marine", marine ? 1f : 0f);
            finishes.Add((tint,marine),m);
            return m;
        }

        static string Boat(string name)
        {
            if (name.StartsWith("Marina_RacingSail_",StringComparison.Ordinal)) return "Regatta";
            if (name.Contains("Sailboat")) return "Sloop";
            if (name.Contains("LuxuryYacht")) return "Flybridge";
            if (name.Contains("MotorCruiser")) return "Runabout";
            if (name.Contains("FishingBoat")) return "Fisher";
            if (name.Contains("CabinCruiser")) return "Cabin";
            if (name.Contains("Yacht")) return "Sports";
            return null;
        }

        static string Car(Transform root, BoxCollider collider)
        {
            string key = root.name;
            if (key.Contains("Flatbed")) return "Flatbed";
            if (key.Contains("Van")) return key.EndsWith("_2",StringComparison.Ordinal) ? "Cargo" : "Service";
            if (key.Contains("SUV") || key.EndsWith("_5",StringComparison.Ordinal)) return "Crossover";
            float length = collider.size.z * root.lossyScale.z;
            if (length < 3.08f) return "City";
            if (length > 3.8f) return "Hatch";
            return length > 3.4f ? "Sport" : "Crossover";
        }

        static bool Ski(string name)
        {
            return name == "Rack_JetSki_L" || name == "Rack_JetSki_R" ||
                name.StartsWith("Platform_JetSki_",StringComparison.Ordinal) ||
                name.StartsWith("NorthQuay_Floating_JetSki_",StringComparison.Ordinal) && char.IsDigit(name[^1]);
        }

        void Retire(MeshRenderer r)
        {
            if (!r || !r.enabled) return;
            replaced.Add(r);
            r.enabled = false;
        }

        bool Fit(Transform root, Dictionary<string,Mesh[]> bank, string key, Color32 tint, BoxCollider parking = null)
        {
            if (key == null || !bank.TryGetValue(key,out var meshes)) return false;
            foreach (var mesh in meshes) if (!mesh) return false;

            var old = root.GetComponentsInChildren<MeshRenderer>(true);
            if (old.Length == 0) return false;
            bool marine = !parking;
            var bounds = meshes[0].bounds;
            var pivot = new GameObject("Salou " + key) { layer = root.gameObject.layer };
            models.Add(pivot);
            pivot.transform.SetParent(root, false);
            if (parking)
            {
                // Wheelbase stays within the old parking collider. Mirrors may
                // overhang a few centimetres. The bodywork is centred on it.
                var size = Vector3.Scale(parking.size,root.lossyScale);
                float sz = Mathf.Clamp(size.z / bounds.size.z, .95f, 1.07f);
                float sx = Mathf.Clamp((size.x+.115f) / bounds.size.x, .93f, 1.045f);
                var scale = new Vector3(sx/root.lossyScale.x, 1f/root.lossyScale.y, sz/root.lossyScale.z);
                pivot.transform.localScale = scale;
                var origin = new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
                pivot.transform.localPosition = parking.center - Vector3.up*parking.size.y*.5f - Vector3.Scale(origin,scale);
            }
            var material = Finish(tint,marine);
            var levels = new LOD[meshes.Length];
            bool ski = key == "Sport" || key == "Tour";
            for (int i = 0; i < meshes.Length; i++)
            {
                var part = new GameObject(meshes[i].name) { layer = pivot.layer };
                part.transform.SetParent(pivot.transform,false);
                part.AddComponent<MeshFilter>().sharedMesh = meshes[i];
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = i == 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                float coverage = !marine ? (i == 0 ? .112f : .020f) :
                    ski ? (i == 0 ? .146f : i == 1 ? .065f : .020f) :
                          (i == 0 ? .31f : i == 1 ? .115f : .022f);
                levels[i] = new LOD(coverage, new Renderer[] {renderer});
            }
            var lod = pivot.AddComponent<LODGroup>();
            lod.SetLODs(levels);
            lod.localReferencePoint = bounds.center;
            // Do not let the mast alone force full-detail hulls across the port.
            lod.size = bounds.size.z;
            foreach (var r in old) Retire(r);
            return true;
        }

        public void Install()
        {
            if (models.Count != 0) return;
            shader = Resources.Load<Shader>("VFX/HarbourFinish");
            if (!shader || !shader.isSupported) return;

            var cars = Library("SalouRoad",2);
            var boats = Library("SalouMarine",3);
            int parked = 0;
            var batches = new List<MeshRenderer>();
            foreach (var f in FindObjectsByType<MeshFilter>())
            {
                string key = f.name;
                if (key == "AutosClub" || key == "AutosJaume" || key == "AutosQuay")
                {
                    batches.Add(f.GetComponent<MeshRenderer>());
                    continue;
                }
                if (key != "body" || !f.sharedMesh || f.sharedMesh.subMeshCount != 3) continue;
                var root = f.transform.parent;
                if (!root || !root.TryGetComponent<BoxCollider>(out var c) ||
                    !f.TryGetComponent<MeshRenderer>(out var r)) continue;
                var slots = r.sharedMaterials;
                if (slots.Length < 3 || !slots[1] || !slots[2] || slots[1].name != "AutoGlass") continue;
                ++parked;
                if (Fit(root,cars,Car(root,c),Coachwork(root,slots[2]),c)) ++CarCount;
            }
            if (parked > 0 && parked == CarCount)
                foreach (var batch in batches) Retire(batch);

            foreach (var t in FindObjectsByType<Transform>())
            {
                string key = t.name;
                if (Ski(key))
                {
                    bool shortHull = key == "Rack_JetSki_R" ||
                        (char.IsDigit(key[^1]) && (key[^1]-'0')%2 == 0);
                    if (Fit(t,boats,shortHull ? "Sport" : "Tour", Stripe(t))) ++JetCount;
                }
                else if (key == "Rack_TopRIB")
                {
                    if (Fit(t,boats,"Tender",Stripe(t))) ++TenderCount;
                }
                else if (key == "Dorimar_Catamaran_Hull3D")
                {
                    if (Fit(t,boats,"Excursion",Colour(23,88,157))) ++VesselCount;
                }
                else if (t.TryGetComponent<MooredVessel>(out _) && Fit(t,boats,Boat(key),Stripe(t)))
                    ++VesselCount;
            }
            if (!TryGetComponent<HarbourReflection>(out var reflection))
                reflection = gameObject.AddComponent<HarbourReflection>();
            reflection.Install(models);
        }

        void OnDestroy()
        {
            foreach (var go in models) if (go) Destroy(go);
            foreach (var m in finishes.Values) if (m) Destroy(m);
            foreach (var r in replaced) if (r) r.enabled = true;
        }
    }
}
