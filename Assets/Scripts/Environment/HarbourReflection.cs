using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Orcos4.Environment
{
    // One small reflection target for the basin. We reuse the last mesh in
    // each LOD group and the original pier geometry. No second scene camera.
    [DisallowMultipleComponent]
    public sealed class HarbourReflection : MonoBehaviour
    {
        sealed class Batch
        {
            public Mesh mesh;
            public bool timber;
            public readonly List<Transform> anchors = new();
            public Matrix4x4[] visible;
            public int count;

            public void Collect(Plane[] planes, Vector3 camera)
            {
                count = 0;
                foreach (var t in anchors)
                {
                    if (!t || !t.gameObject.activeInHierarchy) continue;
                    var m = t.localToWorldMatrix;
                    var box = mesh.bounds;
                    var c = m.MultiplyPoint3x4(box.center);
                    c.y = -c.y;
                    Vector3 size = Vector3.Scale(box.size,t.lossyScale);
                    float radius = size.magnitude*.52f;
                    float maxDistance = Mathf.Min(187f, 65f + radius*15f);
                    if ((c-camera).sqrMagnitude > maxDistance*maxDistance) continue;
                    if (!GeometryUtility.TestPlanesAABB(planes,new Bounds(c,Vector3.one*(radius*2.15f)))) continue;
                    visible[count++] = m;
                }
            }
        }

        sealed class BasinPass : ScriptableRenderPass
        {
            readonly int textureID = Shader.PropertyToID("_MooringMirror");
            readonly Plane[] planes = new Plane[6];
            readonly List<Batch> groups;
            readonly Material hull;
            readonly Material timber;
            readonly bool instanced;

            sealed class Data
            {
                public List<Batch> groups;
                public Material hull;
                public Material timber;
                public bool instanced;
            }

            public BasinPass(List<Batch> batches, Material boats, Material docks)
            {
                groups = batches;
                hull = boats;
                timber = docks;
                instanced = SystemInfo.supportsInstancing;
                renderPassEvent = RenderPassEvent.BeforeRenderingOpaques;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var camera = frame.Get<UniversalCameraData>().camera;
                GeometryUtility.CalculateFrustumPlanes(camera,planes);
                var eye = camera.transform.position;
                foreach (var batch in groups) batch.Collect(planes, eye);
                int width = Mathf.Clamp(camera.pixelWidth/2, 192, 704);
                int height = Mathf.Clamp(camera.pixelHeight/2, 112, 432);
                var colour = graph.CreateTexture(new TextureDesc(width, height)
                {
                    name = "Harbour reflection",
                    colorFormat = GraphicsFormat.R8G8B8A8_UNorm,
                    clearBuffer = true,
                    clearColor = Color.clear,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                });
                var depth = graph.CreateTexture(new TextureDesc(width, height)
                {
                    name = "Harbour depth",
                    depthBufferBits = DepthBits.Depth16,
                    clearBuffer = true
                });

                using var builder = graph.AddRasterRenderPass<Data>("Salou - reflect moorings",out var data);
                data.groups = groups;
                data.hull = hull;
                data.timber = timber;
                data.instanced = instanced;
                builder.SetRenderAttachment(colour,0,AccessFlags.Write);
                builder.SetRenderAttachmentDepth(depth,AccessFlags.Write);
                builder.SetGlobalTextureAfterPass(colour,textureID);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data pass, RasterGraphContext ctx) =>
                {
                    foreach (var batch in pass.groups)
                    {
                        if (batch.count == 0) continue;
                        Material mat = batch.timber ? pass.timber : pass.hull;
                        if (pass.instanced && batch.count > 1)
                            ctx.cmd.DrawMeshInstanced(batch.mesh,0,mat,0,batch.visible,batch.count);
                        else for (int i = 0; i < batch.count; i++)
                            ctx.cmd.DrawMesh(batch.mesh,batch.visible[i],mat,0,0);
                    }
                });
            }
        }

        readonly List<Batch> groups = new();
        Material hull, timber;
        MeshRenderer sea;
        MaterialPropertyBlock properties;
        BasinPass pass;

        void Track(MeshFilter f, bool dock)
        {
            if (!f || !f.sharedMesh) return;
            Batch group = null;
            foreach (var b in groups)
                if (b.mesh == f.sharedMesh && b.timber == dock && b.anchors.Count < 256)
                {
                    group = b;
                    break;
                }
            if (group == null)
            {
                group = new Batch { mesh = f.sharedMesh, timber = dock };
                groups.Add(group);
            }
            group.anchors.Add(f.transform);
        }

        public void Install(IReadOnlyList<GameObject> models)
        {
            var shader = Resources.Load<Shader>("VFX/HarbourMirror");
            if (!shader || !shader.isSupported || pass != null) return;
            // Piers, timber supports and the sea all exist before this pass.
            foreach (var f in FindObjectsByType<MeshFilter>())
            {
                string key = f.name;
                if (key == "Mediterranean_Sea") sea = f.GetComponent<MeshRenderer>();
                if (key == "Floating_Walkway" || key.StartsWith("PWC_Timber_") ||
                    key.StartsWith("FingerJetty_") || (key.StartsWith("Deck_") &&
                    f.transform.parent && f.transform.parent.name.StartsWith("Pontoon_")))
                    Track(f,true);
            }
            if (!sea) return;
            foreach (var model in models)
            {
                var t = model.transform;
                if (t.childCount != 3 || t.parent.name.StartsWith("Rack_")) continue;
                Track(t.GetChild(2).GetComponent<MeshFilter>(), false);
            }
            foreach (var batch in groups) batch.visible = new Matrix4x4[batch.anchors.Count];
            hull = new Material(shader) { name = "Hull reflection", enableInstancing = true };
            timber = new Material(shader) { name = "Pier reflection", enableInstancing = true };
            timber.SetFloat("_Timber",1);
            properties = new MaterialPropertyBlock();
            pass = new BasinPass(groups,hull,timber);
            SetActive(true);
        }

        void SetActive(bool active)
        {
            if (!sea || properties == null) return;
            sea.GetPropertyBlock(properties);
            properties.SetFloat("_MooringStrength", active ? 1f : 0f);
            sea.SetPropertyBlock(properties);
        }

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
            SetActive(true);
        }

        void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            if (pass == null || !sea || !sea.enabled || camera.cameraType != CameraType.Game) return;
            if (camera.TryGetComponent<UniversalAdditionalCameraData>(out var options) &&
                options.renderType == CameraRenderType.Base)
                options.scriptableRenderer.EnqueuePass(pass);
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            SetActive(false);
        }

        void OnDestroy()
        {
            if (hull) Destroy(hull);
            if (timber) Destroy(timber);
        }
    }
}
