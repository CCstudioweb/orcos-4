using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Persistent audio preferences for Orcs Must Die! in Salou (Music volume, Voices/SFX volume, Master mute).
    /// Saved via PlayerPrefs (works in Unity Editor, Standalone, and WebGL IndexedDB) with zero mutable static fields.
    /// </summary>
    public class SalouAudioSettings : MonoBehaviour
    {
        private const string PrefMaster = "Orcos4_Vol_Master";
        private const string PrefMusic = "Orcos4_Vol_Music";
        private const string PrefSfx = "Orcos4_Vol_Sfx";
        private const string PrefMuted = "Orcos4_Audio_Muted";

        [Range(0f, 1f)] public float masterVolume = 1.0f;
        [Range(0f, 1f)] public float musicVolume = 0.20f;
        [Range(0f, 1f)] public float sfxVolume = 0.95f;
        public bool allMuted;

        // AudioListener already applies the master gain once to the final mix.
        public float EffectiveMusicVolume => allMuted ? 0f : Mathf.Clamp01(musicVolume);
        public float EffectiveSfxVolume => allMuted ? 0f : Mathf.Clamp01(sfxVolume);

        private void Awake()
        {
            LoadPreferences();
            ApplyMasterVolume();
        }

        public void LoadPreferences()
        {
            if (PlayerPrefs.HasKey(PrefMaster)) masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMaster, 1.0f));
            if (PlayerPrefs.HasKey(PrefMusic)) musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMusic, 0.20f));
            if (PlayerPrefs.HasKey(PrefSfx)) sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfx, 0.95f));
            if (PlayerPrefs.HasKey(PrefMuted)) allMuted = PlayerPrefs.GetInt(PrefMuted, 0) == 1;
        }

        public void SetMasterVolume(float val)
        {
            masterVolume = Mathf.Clamp01(val);
            PlayerPrefs.SetFloat(PrefMaster, masterVolume);
            ApplyMasterVolume();
        }

        public void SetMusicVolume(float val)
        {
            musicVolume = Mathf.Clamp01(val);
            PlayerPrefs.SetFloat(PrefMusic, musicVolume);
        }

        public void SetSfxVolume(float val)
        {
            sfxVolume = Mathf.Clamp01(val);
            PlayerPrefs.SetFloat(PrefSfx, sfxVolume);
        }

        public void SetAllMuted(bool muted)
        {
            allMuted = muted;
            PlayerPrefs.SetInt(PrefMuted, allMuted ? 1 : 0);
            ApplyMasterVolume();
        }

        private void ApplyMasterVolume()
        {
            AudioListener.volume = allMuted ? 0f : Mathf.Clamp01(masterVolume);
        }
    }
}
