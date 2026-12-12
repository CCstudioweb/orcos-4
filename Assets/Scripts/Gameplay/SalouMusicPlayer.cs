using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Ready-to-use looping soundtrack player for Port Esportiu de Salou.
    /// - Plays the AudioClip assigned in the Inspector OR automatically loads
    ///   <c>Assets/Resources/Audio/SalouSoundtrack.*</c> (<c>.wav</c>, <c>.mp3</c>, <c>.ogg</c>).
    /// - Handles WebGL browser autoplay restrictions cleanly by starting/resuming playback
    ///   on the first mouse click, key press, or touch via <c>UnityEngine.InputSystem</c>.
    /// - Supports pressing <c>[N]</c> (when not typing inside the Co-Op Lobby) to toggle mute/unmute
    ///   with a crisp <c>PlaytestHUD</c> toast notification.
    /// Zero mutable static fields.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class SalouMusicPlayer : MonoBehaviour
    {
        [Header("Soundtrack")]
        public AudioClip soundtrackClip;
        public string resourcesClipPath = "Audio/SalouSoundtrack";
        [Range(0f, 1f)] public float volume = 0.45f;
        public bool startMuted;

        private AudioSource _source;
        private SalouCoopManager _coop;
        private PlaytestHUD _hud;

        private bool _isMuted;
        private bool _hasUnlockedAutoplay;

        private readonly Color _toastOnColor = new Color(0.00f, 0.71f, 0.85f, 1f);
        private readonly Color _toastOffColor = new Color(0.93f, 0.29f, 0.23f, 1f);

        public bool IsMuted => _isMuted;
        public bool IsPlaying => _source != null && _source.isPlaying;
        public bool HasSoundtrackClip => soundtrackClip != null;

        private void Awake()
        {
            _isMuted = startMuted;
            EnsureAudioSource();
            ResolveSoundtrackClip();
            ApplySourceSettings();
        }

        private void Start()
        {
            _coop = FindAnyObjectByType<SalouCoopManager>();
            _hud = FindAnyObjectByType<PlaytestHUD>();

            if (!_isMuted && _source != null && _source.clip != null && !_source.isPlaying)
            {
                _source.Play();
            }
        }

        private void Update()
        {
            if (_source == null)
            {
                EnsureAudioSource();
                ApplySourceSettings();
            }

            // Pick up a clip assigned dynamically via Inspector during Play Mode
            if (soundtrackClip != null && _source.clip != soundtrackClip)
            {
                _source.clip = soundtrackClip;
            }

            float targetVolume = _isMuted ? 0f : Mathf.Clamp01(volume);
            if (!Mathf.Approximately(_source.volume, targetVolume))
            {
                _source.volume = targetVolume;
            }

            if (_source.mute != _isMuted)
            {
                _source.mute = _isMuted;
            }

            // Handle [N] mute/unmute toggle when not typing inside the Co-Op Lobby
            var kb = Keyboard.current;
            if (kb != null && kb.nKey.wasPressedThisFrame)
            {
                if (_coop == null) _coop = FindAnyObjectByType<SalouCoopManager>();
                bool lobbyOpen = _coop != null && _coop.IsLobbyOpen;
                if (!lobbyOpen)
                {
                    ToggleMute();
                }
            }

            // WebGL browser autoplay policy unlock: start/resume looping soundtrack on first user gesture
            if (!_isMuted && _source.clip != null && (!_source.isPlaying || !_hasUnlockedAutoplay))
            {
                if (DetectUserGestureThisFrame())
                {
                    _hasUnlockedAutoplay = true;
                    EnsurePlaybackRunning();
                }
            }
        }

        public void ToggleMute()
        {
            SetMuted(!_isMuted, showToast: true);
        }

        public void SetMuted(bool muted, bool showToast = true)
        {
            _isMuted = muted;

            if (_source != null)
            {
                _source.mute = _isMuted;
                _source.volume = _isMuted ? 0f : Mathf.Clamp01(volume);
                if (!_isMuted && _source.clip != null)
                {
                    _hasUnlockedAutoplay = true;
                    EnsurePlaybackRunning();
                }
            }

            if (showToast)
            {
                if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                if (_hud != null)
                {
                    _hud.ShowToast(
                        _isMuted ? "Música: OFF [N]" : "Música: ON [N]",
                        _isMuted ? _toastOffColor : _toastOnColor);
                }
            }
        }

        public void SetVolume(float newVolume)
        {
            volume = Mathf.Clamp01(newVolume);
            if (_source != null)
            {
                _source.volume = _isMuted ? 0f : volume;
            }
        }

        private void EnsureAudioSource()
        {
            _source = GetComponent<AudioSource>();
            if (_source == null)
            {
                _source = gameObject.AddComponent<AudioSource>();
            }
        }

        private void ResolveSoundtrackClip()
        {
            if (soundtrackClip == null && !string.IsNullOrWhiteSpace(resourcesClipPath))
            {
                soundtrackClip = Resources.Load<AudioClip>(resourcesClipPath);
            }

            if (_source != null && soundtrackClip != null)
            {
                _source.clip = soundtrackClip;
            }
        }

        private void ApplySourceSettings()
        {
            if (_source == null) return;
            _source.playOnAwake = false;
            _source.loop = true;
            _source.spatialBlend = 0f;
            _source.dopplerLevel = 0f;
            _source.mute = _isMuted;
            _source.volume = _isMuted ? 0f : Mathf.Clamp01(volume);
        }

        private void EnsurePlaybackRunning()
        {
            if (_source == null || _source.clip == null || _isMuted) return;
            _source.loop = true;
            _source.spatialBlend = 0f;
            _source.mute = false;
            _source.volume = Mathf.Clamp01(volume);
            if (!_source.isPlaying)
            {
                _source.Play();
            }
            else
            {
                _source.UnPause();
            }
        }

        private static bool DetectUserGestureThisFrame()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame)
            {
                return true;
            }

            var mouse = Mouse.current;
            if (mouse != null &&
                (mouse.leftButton.wasPressedThisFrame ||
                 mouse.rightButton.wasPressedThisFrame ||
                 mouse.middleButton.wasPressedThisFrame))
            {
                return true;
            }

            var touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.wasPressedThisFrame)
            {
                return true;
            }

            var pointer = Pointer.current;
            if (pointer != null && pointer.press.wasPressedThisFrame)
            {
                return true;
            }

            return false;
        }
    }
}
