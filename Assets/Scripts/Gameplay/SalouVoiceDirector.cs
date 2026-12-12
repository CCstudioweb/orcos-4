using System.Collections.Generic;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// One voice channel for every spoken line, so two characters never talk over each other.
    /// Story lines (announcer, intro) queue; hero lines (selection, specials) wait for nothing but never cut
    /// a story line; combat barks need both their action trigger AND a quiet gap since the last line.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SalouVoiceDirector : MonoBehaviour
    {
        public enum Kind { Bark = 0, Hero = 1, Story = 2 }

        [Tooltip("Silence required after any line before a combat bark may play (random in range).")]
        public Vector2 barkGapSeconds = new Vector2(9f, 15f);

        private struct Line
        {
            public AudioClip Clip;
            public float Volume, Pitch;
            public Kind Kind;
        }

        private readonly Queue<Line> _queue = new();
        private AudioSource _source;
        private Kind _playing;
        private float _nextBarkAt;

        public bool IsSpeaking => _source && _source.isPlaying;
        public Kind PlayingKind => _playing;

        /// <summary>Finds the scene's director or creates one.</summary>
        public static SalouVoiceDirector Resolve()
        {
            var found = FindAnyObjectByType<SalouVoiceDirector>();
            return found ? found : new GameObject("Voces · Director").AddComponent<SalouVoiceDirector>();
        }

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.priority = 8;
        }

        /// <summary>Requests a line. Returns true if it played now or was queued.</summary>
        public bool Play(AudioClip clip, Kind kind, float volume, float pitch = 1f)
        {
            if (!clip || !_source) return false;
            var line = new Line { Clip = clip, Volume = volume, Pitch = pitch, Kind = kind };
            bool busy = _source.isPlaying;
            switch (kind)
            {
                case Kind.Story:
                    // Never cut a person mid-sentence: wait behind story or hero lines, only barks are interrupted.
                    if (busy && _playing != Kind.Bark) { _queue.Enqueue(line); return true; }
                    PlayLine(line);
                    return true;
                case Kind.Hero:
                    if (busy && _playing == Kind.Story) return false;
                    if (_queue.Count > 0) return false;
                    PlayLine(line);
                    return true;
                default:
                    if (busy || _queue.Count > 0 || Time.unscaledTime < _nextBarkAt) return false;
                    PlayLine(line);
                    return true;
            }
        }

        public void StopAll()
        {
            _queue.Clear();
            if (_source) _source.Stop();
        }

        private void PlayLine(Line line)
        {
            _source.Stop();
            _source.clip = line.Clip;
            _source.volume = line.Volume;
            _source.pitch = line.Pitch;
            _source.Play();
            _playing = line.Kind;
            float length = line.Clip.length / Mathf.Max(.5f, line.Pitch);
            _nextBarkAt = Time.unscaledTime + length + Random.Range(barkGapSeconds.x, barkGapSeconds.y);
        }

        private void Update()
        {
            if (_queue.Count > 0 && _source && !_source.isPlaying) PlayLine(_queue.Dequeue());
        }
    }
}
