using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orcos4.Gameplay
{
    // One world-space mesh for all short contact marks, attack trails and
    // bolts. Bounded storage keeps the cost predictable in crowded waves.
    [DefaultExecutionOrder(110)]
    internal sealed class PortCombatEffects : MonoBehaviour
    {
        private struct Spark
        {
            public Vector3 point, direction;
            public Color tint;
            public float size, born, life;
            public bool flash;
        }

        private struct Arc
        {
            public Vector3 center, forward;
            public Color tint;
            public float radius, angle, born, life;
            public bool reverse, loop;
        }

        private readonly Spark[] _sparks = new Spark[512];
        private readonly Arc[] _arcs = new Arc[24];
        private readonly List<MagicBoltProjectile> _bolts = new List<MagicBoltProjectile>(12);
        private readonly List<Vector3> _xyz = new List<Vector3>(5400);
        private readonly List<Color32> _tint = new List<Color32>(5400);
        private readonly List<Vector3> _uv = new List<Vector3>(5400);
        private readonly List<int> _indices = new List<int>(14800);
        private int _sparkHead, _arcHead;
        private Mesh _mesh;
        private Material _material;
        private MeshRenderer _renderer;
        private Camera _view;
        private Vector3 _right, _up, _normal;
        private float _renderUntil;
        private uint _sequence = 8221;

        private void Awake()
        {
            _mesh = new Mesh { name = "Salou • Contactos" };
            _mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            Shader sh = Resources.Load<Shader>("VFX/PortCombat")
                        ?? Shader.Find("Orcos4/PortCombat")
                        ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                        ?? Shader.Find("Sprites/Default");
            _material = new Material(sh) { name = "Salou • Trazos" };
            _renderer.sharedMaterial = _material;
        }

        private void OnDestroy()
        {
            if (_mesh) Destroy(_mesh);
            if (_material) Destroy(_material);
        }

        // Do not advance gameplay's random stream for cosmetic particles.
        private float Next()
        {
            _sequence ^= _sequence << 13;
            _sequence ^= _sequence >> 17;
            _sequence ^= _sequence << 5;
            return (_sequence & 0xFFFF) / 65535f;
        }

        public MagicBoltProjectile RentBolt()
        {
            for (int i = 0; i < _bolts.Count; ++i)
            {
                var old = _bolts[i];
                if (!old || old.gameObject.activeSelf) continue;
                old.gameObject.SetActive(true);
                return old;
            }
            var go = new GameObject("ArcaneBolt_Projectile");
            go.transform.SetParent(transform, false);
            var bolt = go.AddComponent<MagicBoltProjectile>();
            _bolts.Add(bolt);
            return bolt;
        }

        public void Burst(Vector3 at, Color primary, Color secondary, int count, float speed)
        {
            float now = Time.time;
            _renderUntil = Mathf.Max(_renderUntil, now + .41f);
            _sparks[_sparkHead++ % _sparks.Length] = new Spark {
                point = at, born = now, life = .116f, flash = true, tint = primary,
                size = Mathf.Clamp(speed * .092f, .22f, .89f)
            };
            for (int i = 0; i < count; ++i)
            {
                float angle = (i + Next()) * (Mathf.PI*2f/count);
                float y = Next() * 1.33f - .35f;
                Vector3 dir = new Vector3(Mathf.Cos(angle),y,Mathf.Sin(angle)).normalized;
                _sparks[_sparkHead++ % _sparks.Length] = new Spark {
                    point = at, direction = dir * (speed * (.33f + Next() * .74f)),
                    tint = i%3==0 ? secondary : primary, born = now,
                    life = .145f + Next()*.24f, size = .016f + Next()*.043f
                };
            }
        }

        public void Ribbon(Vector3 at, Vector3 forward, float radius, float degrees, Color color,
                           bool reverse, bool loop, float duration)
        {
            forward.y = 0;
            if (forward.sqrMagnitude < .001f) forward = Vector3.forward;
            _arcs[_arcHead++ % _arcs.Length] = new Arc {
                center = at, forward = forward.normalized, radius = radius,
                angle = degrees, tint = color, born = Time.time, life = duration,
                reverse = reverse, loop = loop
            };
            _renderUntil = Mathf.Max(_renderUntil, Time.time + duration);
        }

        private void Vertex(Vector3 point, Color tint, float u, float v, float mode)
        {
            _xyz.Add(point);
            _tint.Add(tint);
            _uv.Add(new Vector3(u,v,mode));
        }

        private void Link()
        {
            int k = _xyz.Count-4;
            _indices.Add(k); _indices.Add(k+1); _indices.Add(k+2);
            _indices.Add(k+1); _indices.Add(k+3); _indices.Add(k+2);
        }

        private void Quad(Vector3 a, Vector3 b, Vector3 start, Vector3 end, Color color, float mode)
        {
            Vertex(a-start,color,0,-1,mode); Vertex(a+start,color,0,1,mode);
            Vertex(b-end,color,1,-1,mode); Vertex(b+end,color,1,1,mode);
            Link();
        }

        private void Flash(Vector3 p, float radius, Color tint)
        {
            var half = _up * radius;
            Quad(p - _right*radius, p + _right*radius, half, half, tint, 0);
        }

        private void WriteSpark(in Spark s, float age)
        {
            float k = 1 - age/s.life;
            Color color = s.tint;
            color.a *= Mathf.Clamp01(k*2);
            if (s.flash)
            {
                Flash(s.point - _normal*.055f, s.size * (.45f + k*.55f), color);
                return;
            }
            Vector3 p = s.point + s.direction * (age * (1f - .37f*age/s.life)) - Vector3.up*(age*age*4.25f);
            Vector3 tangent = s.direction - Vector3.up*(age*8.5f);
            Vector3 width = Vector3.Cross(tangent,_normal).normalized * (s.size*k);
            Quad(p - tangent*(.052f*k),p+ tangent*.008f,width,width,color,1);
        }

        private void WriteArc(in Arc arc, float t)
        {
            int segments = arc.angle > 230 ? 48 : 26;
            Vector3 right = Vector3.Cross(Vector3.up, arc.forward);
            float progress = 1 - (1-t)*(1-t);
            float radius = arc.radius * (arc.loop ? .12f + progress*.88f : .65f + progress*.35f);
            float width = Mathf.Clamp(arc.radius*.107f,.14f,.54f) * (1 - .68f*t);
            float leading = arc.loop ? 1f : Mathf.Clamp01(t*3.2f+.25f);
            float trailing = arc.loop ? 0f : Mathf.Max(0f,(t-.28f)*1.25f);
            for (int i=0; i<=segments; ++i)
            {
                float f = i/(float)segments;
                float u = Mathf.Lerp(trailing,leading,f);
                float angle = (u-.5f) * arc.angle * Mathf.Deg2Rad * (arc.reverse ? -1 : 1);
                Vector3 dir = arc.forward*Mathf.Cos(angle) + right*Mathf.Sin(angle);
                float envelope = arc.loop ? 1 : Mathf.Sqrt(Mathf.Max(0, Mathf.Sin(f*Mathf.PI)));
                Vector3 center = arc.center + dir*radius;
                center.y += arc.loop ? .08f + .065f * Mathf.Sin(Mathf.PI*t) : (.5f-u)*.55f;
                Color color = arc.tint;
                color.a *= envelope * Mathf.Clamp01((1-t)*1.7f);
                Vector3 edge = (dir + Vector3.up*(arc.loop ? .56f : .32f))*(width*envelope);
                Vertex(center-edge,color,u,-1,2);
                Vertex(center+edge,color,u,1,2);
                if (i > 0) Link();
            }
        }

        private void WriteBolt(MagicBoltProjectile bolt)
        {
            var head = bolt.transform.position;
            var tail = bolt.Tail;
            var color = new Color(.05f,.79f,1f,bolt.Brightness);
            var width = Vector3.Cross(head-tail,_normal).normalized;
            Quad(tail,head,width*.052f,width*.19f,color,3);
            Flash(head, .32f * bolt.Brightness, color);
        }

        private void LateUpdate()
        {
            if (!_view) _view = Camera.main;
            if (!_view) return;
            float now = Time.time;
            bool burst = now <= _renderUntil;
            _xyz.Clear(); _indices.Clear(); _tint.Clear(); _uv.Clear();
            _normal = _view.transform.forward;
            _up = _view.transform.up;
            _right = _view.transform.right;
            if (burst)
            {
                for (int i=0; i<_sparks.Length; i++)
                {
                    float age = now - _sparks[i].born;
                    if (age >= 0 && age < _sparks[i].life) WriteSpark(_sparks[i],age);
                }
                for (int i=0; i<_arcs.Length; i++)
                {
                    float age = now - _arcs[i].born;
                    if (age >= 0 && age < _arcs[i].life) WriteArc(_arcs[i],age/_arcs[i].life);
                }
            }
            for (int i=0; i<_bolts.Count; i++)
                if (_bolts[i] && _bolts[i].isActiveAndEnabled) WriteBolt(_bolts[i]);

            _renderer.enabled = _xyz.Count > 0;
            if (!_renderer.enabled) return;
            _mesh.Clear();
            _mesh.SetVertices(_xyz);
            _mesh.SetColors(_tint);
            _mesh.SetUVs(0,_uv);
            _mesh.SetTriangles(_indices,0,true);
        }
    }
}
