using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Dual-track looping music player for Orcs Must Die! in Salou:
    /// - Menu / Character Select track (<c>Assets/Resources/Audio/SalouMenuMusic.*</c>, e.g. "Pitis en Salou"):
    ///   plays ONLY while the Character Select / Co-Op Lobby screen is open and smoothly fades out when entering the match!
    /// - Optional In-Game Battle Soundtrack (<c>Assets/Resources/Audio/SalouSoundtrack.*</c>):
    ///   loops during active port defense if present.
    /// - Handles WebGL autoplay unlock cleanly on first click/key/touch and toggles mute with <c>[N]</c>.
    /// Zero mutable static fields.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class SalouMusicPlayer : MonoBehaviour
    {
        [Header("Menu / Character Select Music (Instrumental Background)")]
        public AudioClip menuMusicClip;
        public string menuResourcesPath = "Audio/SalouMenuMusic";
        [Range(0f, 1f)] public float menuVolume = 0.20f;

        [Header("In-Game Battle Soundtrack (Optional)")]
        public AudioClip soundtrackClip;
        public string resourcesClipPath = "Audio/SalouSoundtrack";
        [Range(0f, 1f)] public float volume = 0.42f;

        [Header("Behavior")]
        public float crossfadeSpeed = 3.2f;
        public bool startMuted;

        private AudioSource _menuSource;
        private AudioSource _battleSource;
        private SalouCoopManager _coop;
        private PlaytestHUD _hud;
        private SalouAudioSettings _audioSettings;

        private bool _isMuted;
        private bool _hasUnlockedAutoplay;

        private readonly Color _toastOnColor = new Color(0.00f, 0.71f, 0.85f, 1f);
        private readonly Color _toastOffColor = new Color(0.93f, 0.29f, 0.23f, 1f);

        public bool IsMuted => _isMuted;

        private void Awake()
        {
            _isMuted = startMuted;
            EnsureAudioSources();
            ResolveClips();
        }

        private void Start()
        {
            _coop = FindAnyObjectByType<SalouCoopManager>();
            _hud = FindAnyObjectByType<PlaytestHUD>();
            _audioSettings = FindAnyObjectByType<SalouAudioSettings>();
            UpdateTrackPlayback(10f);
        }

        private void Update()
        {
            EnsureAudioSources();
            if (_coop == null) _coop = FindAnyObjectByType<SalouCoopManager>();
            bool lobbyOpen = _coop != null && _coop.IsLobbyOpen;

            // [N] mute/unmute toggle when not typing inside the Co-Op Lobby
            var kb = Keyboard.current;
            if (kb != null && kb.nKey.wasPressedThisFrame && !lobbyOpen)
            {
                ToggleMute();
            }

            // WebGL browser autoplay unlock on first user click, key press, or touch
            if (!_hasUnlockedAutoplay && DetectUserGestureThisFrame())
            {
                _hasUnlockedAutoplay = true;
                StartActiveTrackIfNeeded(lobbyOpen);
            }

            UpdateTrackPlayback(Time.unscaledDeltaTime);
        }

        public void ToggleMute()
        {
            SetMuted(!_isMuted, true);
        }

        public void SetMuted(bool muted, bool showToast = true)
        {
            _isMuted = muted;
            if (_menuSource != null) _menuSource.mute = _isMuted;
            if (_battleSource != null) _battleSource.mute = _isMuted;

            if (!_isMuted)
            {
                _hasUnlockedAutoplay = true;
                bool lobbyOpen = _coop != null && _coop.IsLobbyOpen;
                StartActiveTrackIfNeeded(lobbyOpen);
            }

            if (showToast)
            {
                if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                if (_hud != null)
                {
                    _hud.ShowToast(_isMuted ? "Música: OFF [N]" : "Música: ON [N]", _isMuted ? _toastOffColor : _toastOnColor);
                }
            }
        }

        private void EnsureAudioSources()
        {
            AudioSource[] existing = GetComponents<AudioSource>();
            if (existing.Length >= 2)
            {
                _menuSource = existing[0];
                _battleSource = existing[1];
            }
            else if (existing.Length == 1)
            {
                _menuSource = existing[0];
                _battleSource = gameObject.AddComponent<AudioSource>();
            }
            else
            {
                _menuSource = gameObject.AddComponent<AudioSource>();
                _battleSource = gameObject.AddComponent<AudioSource>();
            }

            ConfigureSource(_menuSource);
            ConfigureSource(_battleSource);
        }

        private void ConfigureSource(AudioSource src)
        {
            if (src == null) return;
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            src.mute = _isMuted;
        }

        private void ResolveClips()
        {
            if (menuMusicClip == null && !string.IsNullOrWhiteSpace(menuResourcesPath))
            {
                menuMusicClip = Resources.Load<AudioClip>(menuResourcesPath);
            }
            if (soundtrackClip == null && !string.IsNullOrWhiteSpace(resourcesClipPath))
            {
                soundtrackClip = Resources.Load<AudioClip>(resourcesClipPath);
            }
            if (_menuSource != null && menuMusicClip != null) _menuSource.clip = menuMusicClip;
            if (_battleSource != null && soundtrackClip != null) _battleSource.clip = soundtrackClip;
        }

        private void StartActiveTrackIfNeeded(bool lobbyOpen)
        {
            if (_isMuted) return;
            if (lobbyOpen && _menuSource != null && _menuSource.clip != null && !_menuSource.isPlaying)
            {
                _menuSource.Play();
            }
            else if (!lobbyOpen && _battleSource != null && _battleSource.clip != null && !_battleSource.isPlaying)
            {
                _battleSource.Play();
            }
        }

        private void UpdateTrackPlayback(float dt)
        {
            if (_menuSource != null && menuMusicClip != null && _menuSource.clip != menuMusicClip)
                _menuSource.clip = menuMusicClip;
            if (_battleSource != null && soundtrackClip != null && _battleSource.clip != soundtrackClip)
                _battleSource.clip = soundtrackClip;

            if (_audioSettings == null) _audioSettings = FindAnyObjectByType<SalouAudioSettings>();
            bool lobbyOpen = _coop != null && _coop.IsLobbyOpen;
            float configuredMusic = _audioSettings != null ? _audioSettings.EffectiveMusicVolume : Mathf.Clamp01(menuVolume);
            float menuTarget = (!_isMuted && lobbyOpen && menuMusicClip != null) ? configuredMusic : 0f;
            float battleTarget = (!_isMuted && !lobbyOpen && soundtrackClip != null) ? configuredMusic : 0f;

            if (_menuSource != null && _menuSource.clip != null)
            {
                if (menuTarget > 0.001f && !_menuSource.isPlaying)
                {
                    _menuSource.Play();
                }
                _menuSource.volume = Mathf.MoveTowards(_menuSource.volume, menuTarget, crossfadeSpeed * dt);
                if (menuTarget <= 0.001f && _menuSource.volume <= 0.002f && _menuSource.isPlaying)
                {
                    _menuSource.Pause();
                }
            }

            if (_battleSource != null && _battleSource.clip != null)
            {
                if (battleTarget > 0.001f && !_battleSource.isPlaying)
                {
                    _battleSource.Play();
                }
                _battleSource.volume = Mathf.MoveTowards(_battleSource.volume, battleTarget, crossfadeSpeed * dt);
                if (battleTarget <= 0.001f && _battleSource.volume <= 0.002f && _battleSource.isPlaying)
                {
                    _battleSource.Pause();
                }
            }
        }

        private static bool DetectUserGestureThisFrame()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame) return true;
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)) return true;
            var touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.wasPressedThisFrame) return true;
            var pointer = Pointer.current;
            if (pointer != null && pointer.press.wasPressedThisFrame) return true;
            return false;
        }
    }
}
