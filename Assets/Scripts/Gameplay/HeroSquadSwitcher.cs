using System;
using Orcos4.Characters;
using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Lets the player switch live between all 5 Orcos 4 heroes (Keys 1-5) in Play Mode,
    /// preserving world position, rotation, and camera focus seamlessly.
    /// Mihail Yavorov ([4]) automatically equips his signature Giant Cigarette weapon,
    /// while all heroes can freely cycle all 3 weapons (Sword, Staff, Giant Cigarette) with [E]/[Q]/Scroll!
    /// Also supports Key R to restart the match and respawn all practice enemies.
    /// </summary>
    [DefaultExecutionOrder(-70)]
    public class HeroSquadSwitcher : MonoBehaviour
    {
        [Serializable]
        public struct HeroRosterEntry
        {
            public string displayName;
            public float heightMeters;
            public GameObject prefab;
            public int defaultWeaponIndex;
        }

        [Header("5-Hero Roster (Keys 1 - 5)")]
        public HeroRosterEntry[] roster = new HeroRosterEntry[5];
        public int startingHeroIndex = 0;

        [Header("Shared 5-Weapon Modular Arsenal")]
        public GameObject meleeWeaponPrefab;
        public GameObject magicWeaponPrefab;
        public GameObject giantCigaretteWeaponPrefab;
        public GameObject navajillaWeaponPrefab;
        [Tooltip("Optional; falls back to Resources/Weapons/PF_Weapon_NavajillaGitana.")]
        public GameObject assaultRifleWeaponPrefab;

        [Header("References")]
        public ThirdPersonOrbitCamera orbitCamera;
        public Transform spawnPoint;

        private GameObject _activeHeroObject;
        private HeroLocomotionController _activeLocomotion;
        private HeroCombatAndLoadout _activeCombat;
        private int _activeHeroIndex = -1;

        public int ActiveHeroIndex => _activeHeroIndex;
        public GameObject ActiveHeroObject => _activeHeroObject;
        public HeroLocomotionController ActiveLocomotion => _activeLocomotion;
        public HeroCombatAndLoadout ActiveCombat => _activeCombat;

        private SalouCoopManager _coop;
        private SalouWaveManager _wave;
        private SalouFooting _footing;

        public GameObject ResolveRiflePrefab()
        {
            if (assaultRifleWeaponPrefab == null)
            {
                assaultRifleWeaponPrefab = Resources.Load<GameObject>("Weapons/PF_Weapon_NavajillaGitana");
            }
            return assaultRifleWeaponPrefab;
        }

        private void Start()
        {
            _coop = FindAnyObjectByType<SalouCoopManager>();
            _wave = FindAnyObjectByType<SalouWaveManager>();
            DisableShowcaseHeroInputs();

            if (orbitCamera == null && Camera.main != null)
            {
                orbitCamera = Camera.main.GetComponent<ThirdPersonOrbitCamera>();
            }

            Vector3 startPos = spawnPoint != null ? spawnPoint.position : transform.position;
            Quaternion startRot = spawnPoint != null ? spawnPoint.rotation : transform.rotation;
            int idx = Mathf.Clamp(startingHeroIndex, 0, Mathf.Max(0, roster.Length - 1));
            int startWeapon = (roster != null && idx < roster.Length) ? roster[idx].defaultWeaponIndex : 0;
            SwitchToHero(idx, startPos, startRot, startWeapon, true);
        }

        private void DisableShowcaseHeroInputs()
        {
            // Keep any T-Pose showcase lineup in PortDeSalou purely visual so it never hijacks WASD input
            HeroLocomotionController[] existing = FindObjectsByType<HeroLocomotionController>();
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] != null && existing[i].gameObject != _activeHeroObject)
                {
                    existing[i].isLocallyControlled = false;
                }
            }
        }

        private float _confirmRestartUntil = -1f;

        private void Update()
        {
            var coop = _coop;
            if (coop != null && coop.GameplayInputBlocked) { _confirmRestartUntil=-1f; return; }

            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) TrySwitchToIndex(0);
            else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) TrySwitchToIndex(1);
            else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) TrySwitchToIndex(2);
            else if (kb.digit4Key.wasPressedThisFrame || kb.numpad4Key.wasPressedThisFrame) TrySwitchToIndex(3);
            else if (kb.digit5Key.wasPressedThisFrame || kb.numpad5Key.wasPressedThisFrame) TrySwitchToIndex(4);

            if (kb.rKey.wasPressedThisFrame && _wave && _wave.MatchStarted)
            {
                if (coop && coop.IsRemoteClient)
                {
                    FindAnyObjectByType<PlaytestHUD>()?.ShowToast("El anfitrión puede reiniciar la partida", Color.white);
                    return;
                }
                if (Time.unscaledTime > _confirmRestartUntil)
                {
                    _confirmRestartUntil = Time.unscaledTime + 2f;
                    FindAnyObjectByType<PlaytestHUD>()?.ShowToast("Pulsa R otra vez para reiniciar", new Color(1f,.84f,.36f), 2f);
                    return;
                }
                _confirmRestartUntil=-1f;
                _wave.RestartMatch();
            }
        }

        public void TrySwitchToIndex(int index)
        {
            if (roster == null || index < 0 || index >= roster.Length) return;
            if (index == _activeHeroIndex && _activeHeroObject != null) return;
            if (roster[index].prefab == null) return;

            Vector3 pos = _activeHeroObject != null
                ? _activeHeroObject.transform.position
                : (spawnPoint != null ? spawnPoint.position : transform.position);
            Quaternion rot = _activeHeroObject != null
                ? _activeHeroObject.transform.rotation
                : (spawnPoint != null ? spawnPoint.rotation : transform.rotation);

            // If this hero has a signature weapon (e.g. Mihail Yavorov -> Giant Cigarette = slot 2), auto-equip it!
            bool choosing = _coop != null && _coop.IsLobbyOpen && (_wave == null || !_wave.MatchStarted);
            int weaponIdx = choosing || roster[index].defaultWeaponIndex > 0
                ? roster[index].defaultWeaponIndex
                : (_activeCombat != null ? _activeCombat.ActiveWeaponIndex : 0);

            SwitchToHero(index, pos, rot, weaponIdx, false);
        }

        private void SwitchToHero(int index, Vector3 position, Quaternion rotation, int weaponIndex, bool snapCameraYaw)
        {
            if (roster == null || index < 0 || index >= roster.Length) return;
            HeroRosterEntry entry = roster[index];
            if (entry.prefab == null)
            {
                Debug.LogWarning($"[HeroSquadSwitcher] Missing hero prefab at index {index} ({entry.displayName}).");
                return;
            }

            float manaFraction = !snapCameraYaw && _activeCombat != null && _wave != null && _wave.MatchStarted
                ? _activeCombat.ManaNormalized : 1f;
            if (_activeHeroObject != null)
            {
                _activeHeroObject.SetActive(false);
                Destroy(_activeHeroObject);
                _activeHeroObject = null;
            }

            _activeHeroObject = Instantiate(entry.prefab, position, rotation);
            _activeHeroObject.name = $"ActivePlayer_{entry.displayName.Replace(" ", "")}";
            _activeHeroIndex = index;

            _activeLocomotion = _activeHeroObject.GetComponent<HeroLocomotionController>();
            if (_activeLocomotion == null)
            {
                _activeLocomotion = _activeHeroObject.AddComponent<HeroLocomotionController>();
            }
            _activeLocomotion.heroName = entry.displayName;
            if (entry.heightMeters > 0.5f) _activeLocomotion.realHeightMeters = entry.heightMeters;
            _activeLocomotion.isLocallyControlled = true;
            if (!_footing) _footing = gameObject.AddComponent<SalouFooting>();
            _footing.Follow(_activeHeroObject.transform);

            var sockets = _activeHeroObject.GetComponent<WeaponSocketManager>();
            if (sockets == null) sockets = _activeHeroObject.AddComponent<WeaponSocketManager>();
            sockets.AutoBindSockets();

            _activeCombat = _activeHeroObject.GetComponent<HeroCombatAndLoadout>();
            if (_activeCombat == null) _activeCombat = _activeHeroObject.AddComponent<HeroCombatAndLoadout>();
            _activeCombat.ConfigureLoadout(meleeWeaponPrefab, magicWeaponPrefab, orbitCamera, weaponIndex, giantCigaretteWeaponPrefab, navajillaWeaponPrefab, ResolveRiflePrefab());

            if (manaFraction < 1f) _activeCombat.TryConsumeMana((1f - manaFraction) * _activeCombat.MaxMana);
            if (orbitCamera != null)
            {
                orbitCamera.SetTarget(_activeHeroObject.transform, snapCameraYaw);
            }

            if (!snapCameraYaw && (_coop == null || !_coop.IsLobbyOpen))
            {
                Color ringCol = entry.defaultWeaponIndex == 2
                    ? new Color(1.0f, 0.44f, 0.12f)
                    : new Color(0.00f, 0.71f, 0.85f);
                GameplayVfx.SpawnAoERing(position, 1.8f, ringCol, new Color(1.0f, 0.82f, 0.40f), 0.30f);
            }
        }

        /// <summary>Brings the active hero back at the quay spawn (after a knock-out).</summary>
        internal void RespawnActiveHero()
        {
            if (_activeHeroIndex < 0 || spawnPoint == null) return;
            int weapon = _activeCombat != null ? _activeCombat.ActiveWeaponIndex : roster[_activeHeroIndex].defaultWeaponIndex;
            SwitchToHero(_activeHeroIndex, spawnPoint.position, spawnPoint.rotation, weapon, true);
        }

        internal void ResetForMatch()
        {
            if (_activeHeroIndex < 0 || spawnPoint == null) return;
            int weapon = _activeCombat != null ? _activeCombat.ActiveWeaponIndex : roster[_activeHeroIndex].defaultWeaponIndex;
            SwitchToHero(_activeHeroIndex, spawnPoint.position, spawnPoint.rotation, weapon, true);
            RespawnAllPracticeEnemies();
        }

        private void RespawnAllPracticeEnemies()
        {
            PracticeEnemyDummy[] dummies = FindObjectsByType<PracticeEnemyDummy>();
            for (int i = 0; i < dummies.Length; i++)
            {
                if (dummies[i] != null) dummies[i].ResetToSpawn();
            }
        }
    }
}
