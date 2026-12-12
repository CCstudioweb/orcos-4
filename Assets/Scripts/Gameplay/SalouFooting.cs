using Orcos4.Characters;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orcos4.Gameplay
{
    // One small decal for both soles. Only the local hero supplies movement audio.
    [DefaultExecutionOrder(260)]
    public sealed class SalouFooting : MonoBehaviour
    {
        private Transform _body, _left, _right;
        private HeroLocomotionController _motor;
        private readonly RaycastHit[] _hits = new RaycastHit[12];
        private Mesh _quad;
        private Material _material;
        private AudioSource _steps;
        private SalouAudioSettings _settings;
        private readonly AudioClip[] _stone = new AudioClip[3], _deck = new AudioClip[3];
        private AudioClip _swoop, _splash;
        private float _travel, _lastStep, _air, _lastLeft, _lastRight;
        // Foot-plant detection: each sole's lowest recent height (slowly relaxing, so it adapts to the rig's ankle offset).
        private float _minLeft = 1f, _minRight = 1f, _lastLeftStep, _lastRightStep;
        private bool _leftDown = true, _rightDown = true;
        private Vector3 _previous;
        private bool _dodging, _preview;
        private int _sample;
        private Collider _floor;
        private bool _wood;

        public void Follow(Transform body, bool preview = false)
        {
            _body = body;
            _preview = preview;
            _left = _right = null;
            foreach (Transform bone in body.GetComponentsInChildren<Transform>())
            {
                if (bone.name == "foot_l") _left = bone;
                if (bone.name == "foot_r") _right = bone;
            }
            _motor = preview ? null : body.GetComponent<HeroLocomotionController>();
            _previous = body.position;
            _travel = _air = 0f;
            _dodging = false;
            if (!_quad)
            {
                _quad = new Mesh { name = "Contacto de las botas" };
                _quad.vertices = new[] { new Vector3(-.84f,0,-.8f), new Vector3(.84f,0,-.8f),
                    new Vector3(.84f,0,.8f), new Vector3(-.84f,0,.8f) };
                _quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                _quad.UploadMeshData(true);
                var shader = Resources.Load<Shader>("VFX/BootContact");
                if (shader) _material = new Material(shader);
            }
            if (preview || _steps) return;
            _settings = FindAnyObjectByType<SalouAudioSettings>();
            _steps = gameObject.AddComponent<AudioSource>();
            _steps.playOnAwake = false;
            _steps.spatialBlend = 0f;
            _steps.priority = 165;
            for (int i=0; i<3; ++i)
            {
                _stone[i] = Resources.Load<AudioClip>("Audio/SFX_Stone" + (i+1));
                _deck[i] = Resources.Load<AudioClip>("Audio/SFX_Deck" + (i+1));
            }
            _swoop = Resources.Load<AudioClip>("Audio/SFX_Dodge");
            _splash = Resources.Load<AudioClip>("Audio/SFX_HarborSplash");
        }

        private void OnDestroy()
        {
            if (_quad) Destroy(_quad);
            if (_material) Destroy(_material);
        }

        private void Play(AudioClip clip, float gain)
        {
            if (!clip || !_steps) return;
            float volume = gain * (_settings ? _settings.EffectiveSfxVolume : 1f);
            if (volume > .001f) _steps.PlayOneShot(clip, volume);
        }

        public void Splash()
        {
            Play(_splash, .43f);
            _air = _travel = 0f;
            _previous = _body.position;
        }

        private void LateUpdate()
        {
            if (!_body || !_body.gameObject.activeInHierarchy) return;
            Vector3 position = _body.position;
            var count = Physics.RaycastNonAlloc(position + Vector3.up*.33f,Vector3.down,_hits,3f,~0,QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            int index = -1;
            for (int i=0; i<count; i++)
            {
                ref var h = ref _hits[i];
                if (h.normal.y < .8f || h.distance >= best || h.transform.IsChildOf(_body)) continue;
                best = h.distance;
                index = i;
            }
            if (index < 0) { _previous=position; return; }
            var ground = _hits[index];
            if (ground.collider != _floor)
            {
                _floor = ground.collider;
                string surface = _floor.name;
                _wood = surface.Contains("Deck") || surface.Contains("Pontoon") || surface.Contains("Wood")
                    || surface.Contains("Plank") || surface.Contains("Pasarela");
            }

            var rot = Quaternion.FromToRotation(Vector3.up,ground.normal) * _body.rotation;
            var inv = Quaternion.Inverse(rot);
            var center = ground.point + ground.normal*.012f;
            Vector3 Local(Transform bone) => inv * ((bone ? bone.position : position) - center);
            var left = Local(_left);
            var right = Local(_right);
            Vector4 Boot(Vector3 foot) => new Vector4(foot.x,foot.z+.055f,1f-Mathf.InverseLerp(.08f,.30f,foot.y),0);
            float alpha = 1f - Mathf.InverseLerp(.08f,1.65f,position.y-ground.point.y);
            if (_material && alpha>0 && ground.point.y > .08f)
            {
                _material.SetVector("_LeftBoot",Boot(left));
                _material.SetVector("_RightBoot",Boot(right));
                _material.SetFloat("_Opacity",alpha);
                var draw = new RenderParams(_material) { shadowCastingMode=ShadowCastingMode.Off, receiveShadows=false,
                    lightProbeUsage=LightProbeUsage.Off, reflectionProbeUsage=ReflectionProbeUsage.Off };
                Graphics.RenderMesh(draw, _quad, 0, Matrix4x4.TRS(center,rot,Vector3.one));
            }
            if (!_preview && _motor && Time.deltaTime>0f) MoveSound(position,left.y,right.y);
            _previous=position;
        }

        private void MoveSound(Vector3 position, float left, float right)
        {
            bool dash = _motor.IsDashing;
            if (dash && !_dodging) Play(_swoop,.24f);
            _dodging=dash;
            if (!_motor.IsGrounded)
            {
                _air+=Time.deltaTime;
                _travel=0;
                _lastLeft=left; _lastRight=right;
                return;
            }
            var delta = position-_previous;
            delta.y=0;
            float distance = delta.magnitude;
            float speed01 = Mathf.Clamp01(distance/Time.deltaTime/8f);
            bool landed = _air>.16f;
            _air=0;
            if (landed)
            {
                Step(.295f);
                _leftDown=_rightDown=true;
                _lastLeft=left; _lastRight=right;
                return;
            }
            if (dash || distance>1.8f) { _travel=0; _lastLeft=left; _lastRight=right; return; }

            if (_left && _right)
            {
                // A step sounds exactly when a sole reaches the ground: entering the contact band while descending.
                float dt = Time.deltaTime;
                _minLeft = Mathf.Min(_minLeft + .03f*dt, left);
                _minRight = Mathf.Min(_minRight + .03f*dt, right);
                bool moving = distance/dt > .55f;
                bool PlantNow(float y, float last, float min, ref bool down, ref float lastFootStep)
                {
                    const float band = .045f, release = .085f;
                    if (down) { if (y > min + release) down = false; return false; }
                    if (y > min + band || y > last) return false;
                    down = true;
                    if (Time.time - lastFootStep < .16f) return false;
                    lastFootStep = Time.time;
                    return true;
                }
                bool l = PlantNow(left, _lastLeft, _minLeft, ref _leftDown, ref _lastLeftStep);
                bool r = PlantNow(right, _lastRight, _minRight, ref _rightDown, ref _lastRightStep);
                _lastLeft=left; _lastRight=right;
                if (moving && (l || r) && Time.time-_lastStep >= .12f) Step(Mathf.Lerp(.085f,.17f,speed01));
                return;
            }

            // Rigs without foot bones: fall back to stride distance.
            _lastLeft=left; _lastRight=right;
            if (distance<.001f) { _travel=0; return; }
            _travel += distance;
            float stride = Mathf.Lerp(.66f,1.80f,speed01);
            if (Time.time-_lastStep < .19f || _travel < stride) return;
            _travel=0;
            Step(Mathf.Lerp(.078f,.16f,speed01));
        }

        private void Step(float gain)
        {
            _lastStep=Time.time;
            _sample=(_sample+1)%3;
            Play(_wood ? _deck[_sample] : _stone[_sample],gain);
        }
    }
}
