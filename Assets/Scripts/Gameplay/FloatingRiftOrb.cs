using UnityEngine;
using UnityEngine.Rendering;

namespace Orcos4.Gameplay
{
    // An astrolabe above the objective. All geometry is visual-only and uses the
    // existing terrace marker, so neither the pathfinder nor the player collides.
    public class FloatingRiftOrb : MonoBehaviour
    {
        public float hoverAmplitude = .22f;
        public float hoverFrequency = 1.65f;
        public float spinSpeedDeg = 38f;
        public Transform outerRing;
        public Transform innerRing;

        private Vector3 _baseLocalPos;
        private SalouWaveManager _wave;
        private Light _light;
        private Material _core, _aura, _floor, _brass, _turquoise;
        private Mesh _ringMesh, _sealMesh;
        private GameObject _compass;
        private int _previousLife;
        private float _hit, _lastAlert = -1;
        private static readonly int Alert = Shader.PropertyToID("_Alert");

        private void Awake() => _baseLocalPos = transform.localPosition;

        private void Start()
        {
            _wave = FindAnyObjectByType<SalouWaveManager>();
            _light = GetComponentInChildren<Light>();
            if (_light) { _light.range=5.1f; _light.shadows=LightShadows.None; }
            var coreShader = Resources.Load<Shader>("VFX/HarbourRift");
            var detail = Resources.Load<Shader>("VFX/RiftNavigation");
            if (!coreShader || !detail) return;
            _core = new Material(coreShader);
            _aura = Layer(detail,1);
            _brass = Layer(detail,2);
            _turquoise = Layer(detail,3);
            _floor = Layer(detail,0);
            _floor.renderQueue=2960;
            _aura.renderQueue=2980;
            Assign(transform.Find("Rift_BlueOrb_Core"),_core);
            Assign(transform.Find("Rift_BlueOrb_Aura"),_aura);
            _ringMesh = Torus();
            outerRing = Shape("Meridiano de latón",transform,_ringMesh,_brass).transform;
            innerRing = Shape("Ecuador turquesa",transform,_ringMesh,_turquoise).transform;
            innerRing.localScale=Vector3.one*.855f;
            outerRing.localRotation=Quaternion.Euler(28,0,18);
            innerRing.localRotation=Quaternion.Euler(63,35,-14);
            _sealMesh = new Mesh {name="Rosa de los vientos"};
            _sealMesh.vertices=new[] { new Vector3(-1,0,-1),new Vector3(1,0,-1),new Vector3(1,0,1),new Vector3(-1,0,1) };
            _sealMesh.triangles=new[] {0,2,1,0,3,2};
            _sealMesh.uv=new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            _sealMesh.RecalculateNormals();
            _sealMesh.UploadMeshData(true);
            _compass=Shape("Rosa de los vientos",transform.parent,_sealMesh,_floor);
            _compass.transform.localPosition=Vector3.up*.034f;
            _compass.transform.localScale=Vector3.one*1.76f;
            _compass.transform.rotation=Quaternion.identity;
        }

        private static Material Layer(Shader shader,int layer)
        {
            var mat=new Material(shader);
            mat.SetFloat("_Layer",layer);
            return mat;
        }

        private static GameObject Shape(string id,Transform parent,Mesh mesh,Material mat)
        {
            var obj=new GameObject(id);
            obj.transform.SetParent(parent,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            obj.AddComponent<MeshRenderer>();
            Assign(obj.transform,mat);
            return obj;
        }

        private static void Assign(Transform root,Material mat)
        {
            if (!root || !root.TryGetComponent<Renderer>(out var r)) return;
            r.sharedMaterial=mat;
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.receiveShadows=false;
            r.lightProbeUsage=LightProbeUsage.Off;
            r.reflectionProbeUsage=ReflectionProbeUsage.Off;
        }

        // Two rings share one mesh, with four raised bezels around each orbit.
        private static Mesh Torus()
        {
            const int around=96, sides=8;
            var points = new Vector3[(around+1)*sides];
            var normals = new Vector3[points.Length];
            var uv = new Vector2[points.Length];
            var indices = new int[around*sides*6];
            int k=0;
            for (int i=0; i<=around; ++i)
            {
                float u=i/(float)around, t=Mathf.PI*2*u;
                var radial=new Vector3(Mathf.Cos(t),0,Mathf.Sin(t));
                float tube=.0215f+.031f*Mathf.Pow(Mathf.Abs(Mathf.Cos(t*2)),54f);
                for (int j=0; j<sides; ++j)
                {
                    float v=j/(float)sides, a=2*Mathf.PI*v;
                    int x=i*sides+j;
                    normals[x]=radial*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a);
                    points[x]=radial*.875f+normals[x]*tube;
                    uv[x]=new Vector2(u,v);
                    if (i==around) continue;
                    int y=i*sides+(j+1)%sides;
                    indices[k++]=x; indices[k++]=y; indices[k++]=x+sides;
                    indices[k++]=y; indices[k++]=y+sides; indices[k++]=x+sides;
                }
            }
            var mesh=new Mesh {name="Anillo del astrolabio",vertices=points,normals=normals,uv=uv,triangles=indices};
            mesh.UploadMeshData(true);
            return mesh;
        }

        private void Update()
        {
            float t=Time.time, dt=Time.deltaTime;
            int life=_wave ? _wave.RiftHealth : 20;
            if (life<_previousLife) _hit=1f;
            _previousLife=life;
            _hit=Mathf.MoveTowards(_hit,0,dt*1.55f);
            float health=_wave ? (float)life/Mathf.Max(1,_wave.MaxRiftHealth) : 1f;
            float danger=Mathf.Max(_hit,1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.08f,.42f,health)));
            if (Mathf.Abs(danger-_lastAlert)>.001f)
            {
                if (_core) _core.SetFloat(Alert,danger);
                if (_aura) _aura.SetFloat(Alert,danger);
                if (_floor) _floor.SetFloat(Alert,danger);
                if (_turquoise) _turquoise.SetFloat(Alert,danger);
                if (_light) _light.color=Color.Lerp(new Color(.07f,.76f,1f),new Color(1,.17f,.035f),danger);
                _lastAlert=danger;
            }
            if (_light) _light.intensity=2.2f+.18f*Mathf.Sin(t*2f)+_hit*2.9f;
            float bob = Mathf.Sin(t*hoverFrequency)*hoverAmplitude*.65f;
            transform.localPosition=_baseLocalPos+Vector3.up*(bob-.20f);
            transform.Rotate(Vector3.up,spinSpeedDeg*dt*.69f,Space.Self);
            if (outerRing) outerRing.Rotate(new Vector3(11,-22,6)*dt,Space.Self);
            if (innerRing) innerRing.Rotate(new Vector3(-14,38,-8)*dt,Space.Self);
        }

        private void OnDestroy()
        {
            if (_compass) Destroy(_compass);
            if (_ringMesh) Destroy(_ringMesh);
            if (_sealMesh) Destroy(_sealMesh);
            if (_brass) Destroy(_brass);
            if (_turquoise) Destroy(_turquoise);
            if (_floor) Destroy(_floor);
            if (_core) Destroy(_core);
            if (_aura) Destroy(_aura);
        }
    }
}
