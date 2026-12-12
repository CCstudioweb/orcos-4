using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orcos4.Environment
{
    // Never reassign GameObject layers: most scenery also carries its gameplay collider.
    // Unity still performs normal frustum culling. This pass only removes distant detail
    // and cells fully concealed by the opaque cylinder inside the Club Nàutic.
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class PortVisibility : MonoBehaviour
    {
        [Serializable]
        public sealed class Cell
        {
            public Bounds bounds;
            public float distance;
            public MeshRenderer[] renderers;
            [NonSerialized] public bool hidden;
        }

        [SerializeField, HideInInspector] private Cell[] cells = Array.Empty<Cell>();
        public int ManagedCount { get; private set; }
        public int HiddenCount { get; private set; }
        public int BehindClubCount { get; private set; }

        private Camera view;
        private Vector3 previous;
        private bool dirty;
        private bool applied;

#if UNITY_EDITOR
        public void Configure(Cell[] groups) => cells = groups;
#endif

        private void OnEnable()
        {
            view = GetComponent<Camera>();
            ManagedCount = 0;
            foreach (var cell in cells) ManagedCount += cell.renderers.Length;
            dirty = true;
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            Restore();
        }

        private void Restore()
        {
            if (!applied) return;
            foreach (var cell in cells) SetHidden(cell,false);
            applied = false;
            dirty = true;
            HiddenCount = BehindClubCount = 0;
        }

        private static void SetHidden(Cell cell, bool hide)
        {
            if (cell.hidden == hide) return;
            cell.hidden = hide;
            foreach (var r in cell.renderers)
                if (r) r.forceRenderingOff = hide;
        }

        private static bool BehindClub(Vector3 eye, Bounds bounds)
        {
            // At a single fraction of every sightline to the cell, test the entire
            // interpolated AABB against the club's inscribed cylinder. Using a single
            // slice proves the whole cell is hidden, including corners and mast tops.
            Vector3 delta = bounds.center - eye;
            float sq = delta.x * delta.x + delta.z * delta.z;
            if (sq < 1f) return false;
            float t = ((-3.7f-eye.x)*delta.x + (-11f-eye.z)*delta.z)/sq;
            if (t <= 0f || t >= 1f) return false;
            Vector3 p = eye + delta*t;
            Vector3 e = bounds.extents*t;
            if (p.y-e.y < 1.55f || p.y+e.y > 10.9f) return false;
            float x = Mathf.Abs(p.x+3.7f)+e.x;
            float z = Mathf.Abs(p.z+11f)+e.z;
            return x*x + z*z < 21f*21f;
        }

        private void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera != view)
            {
                // A free camera or reflection probe must not inherit the player's occlusion.
                Restore();
                return;
            }
            Vector3 eye = view.transform.position;
            if (!dirty && (eye-previous).sqrMagnitude < .25f) return;
            dirty = false;
            applied = true;
            previous = eye;
            float shadowRange = GraphicsSettings.currentRenderPipeline is UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset rp
                ? rp.shadowDistance : QualitySettings.shadowDistance;
            HiddenCount = BehindClubCount = 0;
            foreach (var cell in cells)
            {
                float sq = cell.bounds.SqrDistance(eye);
                // Keep all possible nearby shadow casters, including those outside the frustum.
                float range = Mathf.Max(shadowRange+12f,cell.distance+(cell.hidden ? -5f : 5f));
                bool distant = sq > range*range;
                bool blocked = !distant && sq > (shadowRange+12f)*(shadowRange+12f) && BehindClub(eye,cell.bounds);
                SetHidden(cell,distant || blocked);
                if (cell.hidden) HiddenCount += cell.renderers.Length;
                if (blocked) BehindClubCount += cell.renderers.Length;
            }
        }
    }
}

