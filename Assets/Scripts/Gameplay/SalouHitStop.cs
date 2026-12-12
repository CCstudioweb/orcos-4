using Orcos4.Multiplayer;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Hit-stop: a few hundredths of a second of near-frozen time when a melee blow lands, so the
    /// contact reads. Solo only (in a co-op room every client must keep simulating at full speed),
    /// and never fights the pause menu: time is only restored if it is still the hit-stop value.
    /// </summary>
    public sealed class SalouHitStop : MonoBehaviour
    {
        private const float FrozenScale = .06f;
        private float _until;
        private float _restore = 1f;
        private bool _active;
        private SalouCoopManager _coop;

        public static SalouHitStop Resolve()
        {
            var existing = FindAnyObjectByType<SalouHitStop>();
            if (existing) return existing;
            return new GameObject("Hit-stop").AddComponent<SalouHitStop>();
        }

        public void Request(float seconds)
        {
            if (!_coop) _coop = FindAnyObjectByType<SalouCoopManager>();
            if (_coop && _coop.IsInRoom) return;
            if (!_active && Time.timeScale < .5f) return; // paused or already slowed by something else
            _until = Mathf.Max(_until, Time.unscaledTime + Mathf.Clamp(seconds, 0f, .14f));
            if (_active) return;
            _active = true;
            _restore = Time.timeScale;
            Time.timeScale = FrozenScale;
        }

        private void Update()
        {
            if (!_active || Time.unscaledTime < _until) return;
            _active = false;
            if (Mathf.Approximately(Time.timeScale, FrozenScale)) Time.timeScale = _restore;
        }

        private void OnDisable()
        {
            if (_active && Mathf.Approximately(Time.timeScale, FrozenScale)) Time.timeScale = _restore;
            _active = false;
        }
    }
}
