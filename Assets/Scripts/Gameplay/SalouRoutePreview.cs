using System.Collections.Generic;
using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orcos4.Gameplay
{
    // One static mesh for both lanes. The shader advances the pulse in metres.
    // Rebuild only when a route changes, never during an active wave.
    public sealed class SalouRoutePreview : MonoBehaviour
    {
        private SalouPortPathfinder _navigation;
        private SalouWaveManager _wave;
        private SalouCoopManager _coop;
        private Vector3[] _dorimar, _jet;
        private Mesh _mesh;
        private Material _material;
        private readonly List<Vector3> _positions = new(2200);
        private readonly List<Vector2> _info = new(2200);
        private readonly List<Color32> _tints = new(2200);
        private readonly List<int> _indices = new(4400);
        private readonly RaycastHit[] _hits = new RaycastHit[12];
        /// <summary>Set by the map presentation: draw both lanes even outside prep / before wave 2.</summary>
        public bool ShowAllRoutes { get; set; }

        private void Start()
        {
            _wave = GetComponent<SalouWaveManager>();
            _navigation = FindAnyObjectByType<SalouPortPathfinder>();
            _coop = FindAnyObjectByType<SalouCoopManager>();
            var shader = Resources.Load<Shader>("VFX/PortRoute");
            if (!shader || !_navigation || !_wave) { enabled=false; return; }
            _mesh = new Mesh { name = "Accesos a la fisura" };
            _material = new Material(shader);
        }

        private void OnDestroy()
        {
            if (_mesh) Destroy(_mesh);
            if (_material) Destroy(_material);
        }

        private void LateUpdate()
        {
            if (!_wave) return;
            if (!ShowAllRoutes && (!_wave.MatchStarted || _wave.State!=MatchState.Prep || (_coop && _coop.IsLobbyOpen))) return;
            if (ShowAllRoutes) _navigation.EnsureBaked();
            Vector3[] dorimar = _navigation.CachedDorimarRoute;
            Vector3[] jet = _wave.CurrentWave > 1 || ShowAllRoutes ? _navigation.CachedJetSkiRoute : null;
            if (_dorimar!=dorimar || _jet!=jet)
            {
                _dorimar=dorimar;
                _jet=jet;
                _positions.Clear();
                _indices.Clear();
                _info.Clear();
                _tints.Clear();
                Trace(dorimar, new Color32(255,176,49,239));
                Trace(jet, new Color32(39,233,238,238));
                _mesh.Clear();
                _mesh.SetVertices(_positions);
                _mesh.SetColors(_tints);
                _mesh.SetUVs(0,_info);
                _mesh.SetTriangles(_indices,0);
            }
            if (_mesh.vertexCount==0) return;
            var draw = new RenderParams(_material) { shadowCastingMode=ShadowCastingMode.Off, receiveShadows=false,
                lightProbeUsage=LightProbeUsage.Off, reflectionProbeUsage=ReflectionProbeUsage.Off };
            Graphics.RenderMesh(draw,_mesh,0,Matrix4x4.identity);
        }

        private void Trace(Vector3[] route, Color32 color)
        {
            if (route==null || route.Length<2) return;
            const float stride=2.9f;
            float walked=0f, next=1.2f;
            for (int i=1; i<route.Length; i++)
            {
                Vector3 start=route[i-1];
                var vector=route[i]-start;
                float length=vector.magnitude;
                if (length<.01f) continue;
                var forward=vector/length;
                for (;next<=walked+length;next+=stride)
                {
                    Vector3 p=start+forward*(next-walked);
                    if ((p-route[^1]).sqrMagnitude<5f) continue;
                    // Follow actual pavement heights even along a long simplified edge.
                    int count=Physics.RaycastNonAlloc(p+Vector3.up*.48f,Vector3.down,_hits,1f,~0,QueryTriggerInteraction.Ignore);
                    float best=1.1f;
                    Vector3 normal=Vector3.up;
                    for (int j=0; j<count; j++)
                    {
                        ref var hit=ref _hits[j];
                        if (hit.distance>=best || hit.normal.y<.8f || hit.collider is CharacterController ||
                            hit.collider.GetComponentInParent<TrapBase>()) continue;
                        normal=hit.normal;
                        best=hit.distance;
                    }
                    if (best>=1f) continue;
                    p.y+=.48f-best+.037f;
                    var f=Vector3.ProjectOnPlane(forward,normal).normalized;
                    var side=Vector3.Cross(normal,f);
                    Mark(p,side,f,.48f,next,new Color32(6,27,42,174),0);
                    Mark(p+normal*.002f,side,f,.39f,next,color,1);
                }
                walked+=length;
            }
        }

        private void Mark(Vector3 center,Vector3 side,Vector3 forward,float size,float metres,Color32 tint,float lit)
        {
            int n=_positions.Count;
            void V(float x,float z)
            {
                _positions.Add(center+(side*x+forward*z)*size);
                _tints.Add(tint);
                _info.Add(new Vector2(metres,lit));
            }
            V(-1,-.28f); V(0,.70f); V(1,-.28f); V(.72f,-.58f); V(0,.11f); V(-.72f,-.58f);
            void Tri(int a,int b,int c) { _indices.Add(n+a); _indices.Add(n+b); _indices.Add(n+c); }
            Tri(0,1,4); Tri(0,4,5); Tri(1,2,3); Tri(1,3,4);
        }
    }
}
