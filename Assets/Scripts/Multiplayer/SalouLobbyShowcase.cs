using Orcos4.Gameplay;
using UnityEngine;

namespace Orcos4.Multiplayer
{
    // One world camera, one visual copy. The real hero never leaves the spawn or
    // broadcasts the showroom position to teammates.
    [DefaultExecutionOrder(220)]
    public sealed class SalouLobbyShowcase : MonoBehaviour
    {
        private GameObject _stage;
        private GameObject _source;
        private Transform _model;
        private Camera _camera;
        private SalouCoopLobbyUI _lobby;
        private float _baseFov;
        private float _turn, _spin;
        private float _shownAt;
        private readonly Vector3 _point = new(-29f, 1.453f, -59f);

        private void Awake() => _lobby=GetComponent<SalouCoopLobbyUI>();
        public void Turn(float pixels)
        {
            _turn -= pixels * .42f;
            _spin = 0;
        }

        private void Clear()
        {
            if (_stage) { _stage.SetActive(false); Destroy(_stage); }
            _source = null;
            _stage = null;
            if (_camera && _baseFov > 0) _camera.fieldOfView = _baseFov;
            _baseFov = 0;
        }

        private void OnDisable() => Clear();

        private void Present(GameObject source)
        {
            if (_stage) { _stage.SetActive(false); Destroy(_stage); }
            _source = source;
            _stage = new GameObject("Selección · Muelle de Ponent");
            _stage.SetActive(false);
            _model = Instantiate(source, _stage.transform).transform;
            _model.name = "Vista de " + source.name;
            _model.position = _point;
            // Remove consumers before their required components. Awake must never run on
            // the copy, even when the displayed hero changes twice within one frame.
            var scripts = _model.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = scripts.Length - 1; i >= 0; --i)
            {
                scripts[i].enabled = false;
                Destroy(scripts[i]);
            }
            foreach (var c in _model.GetComponentsInChildren<Collider>(true))
            {
                c.enabled = false;
                Destroy(c);
            }
            foreach (var rb in _model.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic=true;
            foreach (var a in _model.GetComponentsInChildren<AudioSource>(true)) a.enabled=false;
            foreach (var a in _model.GetComponentsInChildren<Animator>(true))
            {
                a.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                a.updateMode=AnimatorUpdateMode.UnscaledTime;
                a.applyRootMotion=false;
            }
            _stage.AddComponent<SalouFooting>().Follow(_model, true);
            var key = new GameObject("Luz de retrato");
            key.transform.SetParent(_stage.transform,false);
            key.transform.position=_point+new Vector3(-1.02f,2.19f,1.23f);
            var light=key.AddComponent<Light>();
            light.type=LightType.Point;
            light.shadows=LightShadows.None;
            light.color=new Color(1f,.91f,.8f);
            light.range=3.6f;
            light.intensity=5.1f;
            _turn=0;
            _spin=14;
            _shownAt=Time.unscaledTime;
            // Keep the hierarchy inactive until Unity has removed gameplay scripts.
        }

        private void LateUpdate()
        {
            if (!_lobby || !_lobby.ShowPreview)
            {
                if (_stage) Clear();
                return;
            }
            if (!_camera) _camera=Camera.main;
            if (!_camera) return;
            var target=_lobby.squadSwitcher.ActiveHeroObject;
            if (!target) return;
            if (!_stage || _source != target) Present(target);
            else if (!_stage.activeSelf) _stage.SetActive(true);

            if (_baseFov <= 0f) _baseFov = _camera.fieldOfView;
            float age=Time.unscaledTime-_shownAt;
            float yaw=-50f+Mathf.Sin(Time.unscaledTime*.18f)*1.6f;
            var facing=Quaternion.Euler(0,yaw,0);
            _spin=Mathf.MoveTowards(_spin,0,Time.unscaledDeltaTime*46f);
            _model.rotation=facing*Quaternion.Euler(0,_turn+3f+_spin,0);
            float fov=Mathf.Lerp(40f, 35.8f, Mathf.InverseLerp(1.2f,1.75f,_camera.aspect));
            float distance=4.18f+.13f*Mathf.Exp(-age*5);
            float span=2*distance*Mathf.Tan(fov*.5f*Mathf.Deg2Rad);
            float side=span*_camera.aspect*(_lobby.PreviewViewportX-.5f);
            var look=_point+facing*new Vector3(side,.93f,0);
            _camera.fieldOfView=fov;
            _camera.transform.position=look+facing*new Vector3(0,.11f,distance);
            _camera.transform.LookAt(look);
        }
    }
}
