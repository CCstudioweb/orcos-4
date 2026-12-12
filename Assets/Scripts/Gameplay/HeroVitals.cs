using System.Collections.Generic;
using Orcos4.Characters;
using Orcos4.Multiplayer;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Health of the local hero. Enemies standing next to the hero stop, wind up and strike;
    /// a dodge (dash) or stepping out of reach during the wind-up avoids the hit.
    /// At zero health the hero is knocked out for a few seconds and comes back at the quay spawn.
    /// Lives on the squad switcher so it survives hero swaps and respawns.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HeroVitals : MonoBehaviour
    {
        public float regenDelay = 5f;
        public float regenPerSecond = 6f;
        public float knockoutSeconds = 6f;
        public float respawnInvulnerability = 2.5f;
        public int maxStrikesPerSecond = 3;

        public float Health => _hp;
        public float MaxHealth => _max;
        public float HealthNormalized => _max > 0f ? Mathf.Clamp01(_hp / _max) : 0f;
        public bool IsDown => _down;
        public float RespawnRemaining => _down ? Mathf.Max(0f, _downTimer) : 0f;
        /// <summary>1 right after a hit, fading to 0 (HUD red vignette).</summary>
        public float DamageFlash => _flash;
        public int KnockOuts => _knockOuts;

        private struct PendingStrike
        {
            public EnemyAgent Enemy;
            public float At;
        }

        private readonly List<PendingStrike> _pending = new(8);
        private readonly Queue<float> _recentStrikes = new();
        private HeroSquadSwitcher _squad;
        private SalouWaveManager _wave;
        private SalouCoopManager _coop;
        private PlaytestHUD _hud;
        private GameObject _hero;
        private float _hp = 100f, _max = 100f;
        private float _lastHitAt = -99f, _flash, _invulnerable;
        private bool _down;
        private float _downTimer, _downAnim;
        private Quaternion _downStart;
        private int _knockOuts;
        private AudioSource _sfx;
        private AudioClip _hurt;

        private void Awake()
        {
            _squad = GetComponent<HeroSquadSwitcher>();
            _sfx = gameObject.AddComponent<AudioSource>();
            _sfx.playOnAwake = false;
            _sfx.spatialBlend = 0f;
            _hurt = Resources.Load<AudioClip>("Audio/SFX_HitImpact_2");
        }

        private static float MaxFor(int heroIndex) => heroIndex == 1 ? 120f : 100f; // David is the tank

        private float DifficultyScale()
        {
            if (!_wave) return 1f;
            switch (_wave.CurrentDifficulty)
            {
                case SalouDifficulty.Turista: return .8f;
                case SalouDifficulty.AgostoSalou: return 1.5f;
                default: return 1.15f;
            }
        }

        /// <summary>Heals the hero (pickups); returns the amount actually restored.</summary>
        public float Heal(float amount)
        {
            if (_down || amount <= 0f) return 0f;
            float before = _hp;
            _hp = Mathf.Min(_max, _hp + amount);
            return _hp - before;
        }

        public void TakeDamage(float amount, Vector3 from)
        {
            if (_down || _invulnerable > 0f || amount <= 0f || !_hero) return;
            _hp -= amount * DifficultyScale();
            _lastHitAt = Time.time;
            _flash = 1f;
            if (_sfx && _hurt) _sfx.PlayOneShot(_hurt, .55f);
            var cam = Camera.main ? Camera.main.GetComponent<ThirdPersonOrbitCamera>() : null;
            if (cam) cam.AddShake(.14f);
            if (_hp <= 0f) KnockOut();
        }

        private void KnockOut()
        {
            _hp = 0f;
            _down = true;
            _downTimer = knockoutSeconds;
            _downAnim = 0f;
            _knockOuts++;
            _pending.Clear();
            var combat = _squad ? _squad.ActiveCombat : null;
            var loco = _squad ? _squad.ActiveLocomotion : null;
            if (combat) combat.Downed = true;
            if (loco) loco.isLocallyControlled = false;
            _downStart = _hero.transform.rotation;
            if (!_hud) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud) _hud.ShowToast("¡K.O.! Vuelves al muelle en unos segundos", new Color(.95f, .32f, .25f), 2.6f);
        }

        private void Update()
        {
            if (!_squad) return;
            if (!_wave) _wave = FindAnyObjectByType<SalouWaveManager>();
            if (!_coop) _coop = FindAnyObjectByType<SalouCoopManager>();
            float dt = Time.deltaTime;
            if (_flash > 0f) _flash = Mathf.Max(0f, _flash - dt * 2.2f);
            if (_invulnerable > 0f) _invulnerable -= dt;

            var hero = _squad.ActiveHeroObject;
            if (hero != _hero)
            {
                _hero = hero;
                _max = MaxFor(_squad.ActiveHeroIndex);
                _hp = _max;
                _down = false;
                _pending.Clear();
            }
            if (!_hero) return;

            if (_wave && _wave.MatchOver == false && !_wave.MatchStarted) { _hp = _max; return; }

            if (_down)
            {
                _downAnim = Mathf.Min(1f, _downAnim + dt / .38f);
                float e = 1f - (1f - _downAnim) * (1f - _downAnim);
                _hero.transform.rotation = Quaternion.Slerp(_downStart, _downStart * Quaternion.Euler(-84f, 0f, 0f), e);
                _downTimer -= dt;
                if (_downTimer <= 0f) Respawn();
                return;
            }

            if (Time.time - _lastHitAt > regenDelay && _hp < _max)
                _hp = Mathf.Min(_max, _hp + regenPerSecond * dt);

            bool blocked = _coop && _coop.GameplayInputBlocked;
            if (blocked || !_wave || _wave.MatchOver) { _pending.Clear(); return; }

            ScanForStrikes();
            ResolveStrikes();
        }

        private void ScanForStrikes()
        {
            while (_recentStrikes.Count > 0 && Time.time - _recentStrikes.Peek() > 1f) _recentStrikes.Dequeue();
            Vector3 p = _hero.transform.position;
            var enemies = _wave.ActiveEnemies;
            for (int i = 0; i < enemies.Count && _recentStrikes.Count < maxStrikesPerSecond; i++)
            {
                var e = enemies[i];
                if (!e || !e.CanStrikeHero) continue;
                Vector3 d = e.transform.position - p;
                if (Mathf.Abs(d.y) > 2f) continue;
                d.y = 0f;
                if (d.sqrMagnitude > e.HeroStrikeReach * e.HeroStrikeReach) continue;
                e.BeginHeroStrike(p);
                _pending.Add(new PendingStrike { Enemy = e, At = Time.time + e.HeroStrikeWindup });
                _recentStrikes.Enqueue(Time.time);
            }
        }

        private void ResolveStrikes()
        {
            var loco = _squad.ActiveLocomotion;
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                var s = _pending[i];
                if (Time.time < s.At) continue;
                _pending.RemoveAt(i);
                if (!s.Enemy || s.Enemy.IsDead) continue;
                if (s.Enemy.HeroStrikeInterrupted) continue; // hit during its wind-up: the blow never lands
                if (loco && loco.IsDashing) continue; // dodge i-frames
                Vector3 d = s.Enemy.transform.position - _hero.transform.position;
                d.y = 0f;
                float reach = s.Enemy.HeroStrikeReach + .7f;
                if (d.sqrMagnitude > reach * reach) continue; // stepped out of reach during the wind-up
                TakeDamage(s.Enemy.HeroStrikeDamage, s.Enemy.transform.position);
                if (_down) break;
            }
        }

        private void Respawn()
        {
            _down = false;
            var combat = _squad.ActiveCombat;
            if (combat) combat.Downed = false;
            _invulnerable = respawnInvulnerability;
            _squad.RespawnActiveHero();
            // The squad switcher spawns a fresh hero object; Update picks it up with full health.
        }
    }
}
