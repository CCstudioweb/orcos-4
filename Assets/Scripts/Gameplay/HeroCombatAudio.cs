using UnityEngine;

namespace Orcos4.Gameplay
{
    // Belongs to the local player. Changing loadout should neither restart
    // the voice counter nor cut off the release of an attack.
    [DisallowMultipleComponent]
    internal sealed class HeroCombatAudio : MonoBehaviour
    {
        private AudioSource _swing, _feedback;
        private SalouAudioSettings _settings;
        private readonly AudioClip[] _lines = new AudioClip[8];
        private AudioClip _slash, _cast, _frost, _ember, _contact, _finish;
        private readonly AudioClip[] _impacts = new AudioClip[3];
        private AudioSource _impact;
        private int _lastImpact = -1;
        private int _counter, _previous = -1;
        private SalouVoiceDirector _director;
        private float _nextContact;
        private float Sfx => _settings ? _settings.EffectiveSfxVolume : .92f;

        private AudioSource Emitter(string label)
        {
            var node = new GameObject(label);
            node.transform.SetParent(transform, false);
            var source = node.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            return source;
        }

        private void Awake()
        {
            _settings = FindAnyObjectByType<SalouAudioSettings>();
            _swing = Emitter("Combat • Gesto");
            _feedback = Emitter("Combat • Contacto");
            _impact = Emitter("Combat • Impacto");
            for (int i = 0; i < 3; ++i) _impacts[i] = Resources.Load<AudioClip>($"Audio/SFX_HitImpact_{i+1}");
            for (int i = 0; i < 4; ++i)
            {
                _lines[i] = Resources.Load<AudioClip>($"Audio/SFX_AttackStd_{i+1}");
                _lines[i+4] = Resources.Load<AudioClip>($"Audio/SFX_Piti_{i+1}");
            }
            _slash = Resources.Load<AudioClip>("Audio/SFX_PortWhoosh");
            _cast = Resources.Load<AudioClip>("Audio/SFX_PortArcane");
            _frost = Resources.Load<AudioClip>("Audio/SFX_PortFrost");
            _ember = Resources.Load<AudioClip>("Audio/SFX_PortEmber");
            _contact = Resources.Load<AudioClip>("Audio/SFX_PortPoint");
            _finish = Resources.Load<AudioClip>("Audio/SFX_PortFinish");
        }

        public void Attack(bool includePiti)
        {
            // Both conditions: every third attack AND enough silence since the last spoken line.
            if (++_counter % 3 != 0) return;
            if (!_director) _director = SalouVoiceDirector.Resolve();
            int choices = includePiti ? 8 : 4;
            int offset = Random.Range(0, choices);
            for (int i = 0; i <= choices; ++i)
            {
                int id = (offset + i) % choices;
                if (!_lines[id] || (id == _previous && i < choices)) continue;
                if (_director.Play(_lines[id], SalouVoiceDirector.Kind.Bark, Sfx, Random.Range(.97f, 1.03f))) _previous = id;
                break;
            }
        }

        public void Release(WeaponBase weapon, bool special)
        {
            bool magic = weapon is MagicWeapon;
            bool fire = weapon is GiantCigaretteWeapon;
            var clip = magic ? (special ? _frost : _cast) : fire ? _ember : _slash;
            if (!clip) return;
            _swing.pitch = Random.Range(.96f, 1.04f) *
                (weapon is NavajillaWeapon ? 1.34f : !magic && special ? .81f : 1f);
            _swing.PlayOneShot(clip, Sfx * (special ? .46f : magic ? .38f : .28f));
        }

        /// <summary>Melee blow connecting: a close, dry thud (never the same sample twice in a row).</summary>
        public void Impact(bool heavy, bool lethal)
        {
            int id = Random.Range(0, _impacts.Length);
            if (id == _lastImpact) id = (id + 1) % _impacts.Length;
            _lastImpact = id;
            var clip = _impacts[id];
            if (!clip) return;
            _impact.pitch = Random.Range(.94f, 1.04f) * (heavy ? .84f : 1f) * (lethal ? .9f : 1f);
            _impact.PlayOneShot(clip, Sfx * (heavy || lethal ? .72f : .58f));
        }

        public void Contact(bool lethal)
        {
            if (!lethal && Time.time < _nextContact) return;
            var clip = lethal ? _finish : _contact;
            if (!clip) return;
            _feedback.pitch = Random.Range(.975f, 1.025f);
            _feedback.PlayOneShot(clip, Sfx * (lethal ? .38f : .20f));
            _nextContact = Time.time + (lethal ? .18f : .08f);
        }
    }
}
