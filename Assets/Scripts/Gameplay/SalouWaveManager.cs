using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Orcos4.Gameplay
{
    public enum MatchState
    {
        Prep,
        WaveActive,
        Victory,
        Defeat
    }

    /// <summary>
    /// Complete 5-wave Orcs Must Die! defense loop for Port Esportiu de Salou.
    /// Single spawn at La Gasolinera / Barco DORIMAR marching all the way around the Espigon -> East Quay ->
    /// Curved North Quay -> Rift_Terraza_Nautic!
    /// </summary>
    public class SalouWaveManager : MonoBehaviour
    {
        [Header("Enemy Prefabs (Real Quaternius Humanoids)")]
        public GameObject impRunnerPrefab;
        public GameObject puglinGoblinPrefab;
        public GameObject orcWarriorPrefab;
        public GameObject orcBrutePrefab;

        [Header("Match Rules")]
        public int startingGold = 700;
        public int maxRiftHealth = 20;
        public float prepDuration = 12f;
        public int waveClearBonusGold = 150;
        public int totalWaves = 5;

        [Header("Route Binding")]
        public string waypointsRootName = "06_Waypoints_And_Spawns";
        public string primaryLaneName = "Lane_Dorimar";
        public string fallbackLaneName = "Lane_Espigon";
        public string riftMarkerName = "Rift_Terraza_Nautic";
        public Vector3[] fallbackRouteWaypoints;

        private MatchState _state = MatchState.Prep;
        private int _gold;
        private int _riftHealth;
        private int _currentWave; // 1..5
        private float _prepTimer;

        private int _totalKills;
        private int _harborSplashes;
        private int _enemiesLeftToSpawn;
        private float _spawnTimer;
        private int _spawnIndex;

        private readonly Queue<GameObject> _spawnQueue = new Queue<GameObject>();
        private readonly List<EnemyAgent> _activeEnemies = new List<EnemyAgent>();
        private readonly List<GameObject> _playerPlacedTraps = new List<GameObject>();

        private Vector3[] _activeRoute;
        private PlaytestHUD _hud;

        public MatchState State => _state;
        public int Gold => _gold;
        public int RiftHealth => _riftHealth;
        public int MaxRiftHealth => maxRiftHealth;
        public int CurrentWave => _currentWave;
        public int TotalWaves => totalWaves;
        public float PrepTimeRemaining => Mathf.Max(0f, _prepTimer);
        public int TotalKills => _totalKills;
        public int HarborSplashes => _harborSplashes;
        public int EnemiesRemaining => _enemiesLeftToSpawn + CountLivingActiveEnemies();

        private void Start()
        {
            _hud = FindAnyObjectByType<PlaytestHUD>();
            ResolveRouteFromScene();
            StartFreshMatch();
        }

        public void StartFreshMatch()
        {
            ClearActiveWaveEnemies();
            ClearPlayerPlacedTraps();

            _gold = startingGold;
            _riftHealth = maxRiftHealth;
            _currentWave = 1;
            _totalKills = 0;
            _harborSplashes = 0;
            _enemiesLeftToSpawn = 0;
            _spawnQueue.Clear();

            EnterPrepPhase(1);
        }

        public void RestartMatch()
        {
            StartFreshMatch();
            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                _hud.ShowToast("¡Partida reiniciada! Coloca trampas o pulsa [G]", new Color(0.28f, 0.92f, 1.0f));
            }
        }

        public bool TrySpendGold(int amount)
        {
            if (amount <= 0) return true;
            if (_gold < amount) return false;
            _gold -= amount;
            return true;
        }

        public void AddGold(int amount)
        {
            if (amount <= 0) return;
            _gold += amount;
        }

        public void RegisterPlayerPlacedTrap(GameObject trapObj)
        {
            if (trapObj != null)
            {
                _playerPlacedTraps.Add(trapObj);
            }
        }

        public void LaunchNextWaveNow()
        {
            if (_state != MatchState.Prep) return;
            BeginWave(_currentWave);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.gKey.wasPressedThisFrame && _state == MatchState.Prep)
            {
                LaunchNextWaveNow();
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_state == MatchState.Prep)
            {
                _prepTimer -= dt;
                if (_prepTimer <= 0f)
                {
                    BeginWave(_currentWave);
                }
            }
            else if (_state == MatchState.WaveActive)
            {
                UpdateWaveSpawning(dt);
                CleanupNullEnemies();

                if (_spawnQueue.Count == 0 && CountLivingActiveEnemies() == 0)
                {
                    CompleteCurrentWave();
                }
            }
        }

        private void EnterPrepPhase(int upcomingWave)
        {
            _currentWave = upcomingWave;
            _state = MatchState.Prep;
            _prepTimer = prepDuration;
        }

        private void BeginWave(int waveNum)
        {
            _currentWave = waveNum;
            _state = MatchState.WaveActive;
            _spawnQueue.Clear();
            BuildWaveSpawnQueue(waveNum);
            _enemiesLeftToSpawn = _spawnQueue.Count;
            _spawnTimer = 0.25f;
            _spawnIndex = 0;

            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                _hud.ShowToast($"¡OLEADA {waveNum} / {totalWaves} DESDE BARCO DORIMAR!", new Color(1.0f, 0.56f, 0.18f));
            }
        }

        private void BuildWaveSpawnQueue(int waveNum)
        {
            // 5 escalating Orcs Must Die! horde waves mixing Imp Runners, Puglin Goblins, Orc Warriors, and Orc Brutes
            switch (waveNum)
            {
                case 1:
                    // Action-packed Wave 1 (20 enemies total!)
                    EnqueueBurst(impRunnerPrefab, 6);
                    EnqueueBurst(puglinGoblinPrefab, 5);
                    EnqueueBurst(orcWarriorPrefab, 3);
                    EnqueueBurst(impRunnerPrefab, 3);
                    EnqueueBurst(puglinGoblinPrefab, 3);
                    break;
                case 2:
                    // Wave 2 (26 enemies)
                    EnqueueBurst(impRunnerPrefab, 6);
                    EnqueueBurst(puglinGoblinPrefab, 6);
                    EnqueueBurst(orcWarriorPrefab, 5);
                    EnqueueBurst(impRunnerPrefab, 5);
                    EnqueueBurst(puglinGoblinPrefab, 4);
                    break;
                case 3:
                    // Wave 3 (30 enemies + first Orc Brutes)
                    EnqueueBurst(impRunnerPrefab, 7);
                    EnqueueBurst(orcWarriorPrefab, 5);
                    EnqueueBurst(puglinGoblinPrefab, 7);
                    EnqueueBurst(orcBrutePrefab, 2);
                    EnqueueBurst(orcWarriorPrefab, 4);
                    EnqueueBurst(impRunnerPrefab, 5);
                    break;
                case 4:
                    // Wave 4 (36 enemies)
                    EnqueueBurst(impRunnerPrefab, 8);
                    EnqueueBurst(orcWarriorPrefab, 6);
                    EnqueueBurst(orcBrutePrefab, 2);
                    EnqueueBurst(puglinGoblinPrefab, 8);
                    EnqueueBurst(orcWarriorPrefab, 5);
                    EnqueueBurst(orcBrutePrefab, 2);
                    EnqueueBurst(impRunnerPrefab, 5);
                    break;
                default:
                    // Wave 5: Massive Port de Salou Final Horde (44 enemies!)
                    EnqueueBurst(impRunnerPrefab, 9);
                    EnqueueBurst(orcWarriorPrefab, 7);
                    EnqueueBurst(orcBrutePrefab, 3);
                    EnqueueBurst(puglinGoblinPrefab, 9);
                    EnqueueBurst(orcWarriorPrefab, 6);
                    EnqueueBurst(impRunnerPrefab, 7);
                    EnqueueBurst(orcBrutePrefab, 3);
                    break;
            }
        }

        private void EnqueueBurst(GameObject prefab, int count)
        {
            GameObject chosen = prefab ?? orcWarriorPrefab ?? puglinGoblinPrefab ?? impRunnerPrefab ?? orcBrutePrefab;
            if (chosen == null) return;
            for (int i = 0; i < count; i++)
            {
                _spawnQueue.Enqueue(chosen);
            }
        }

        private void UpdateWaveSpawning(float dt)
        {
            if (_spawnQueue.Count == 0) return;

            _spawnTimer -= dt;
            if (_spawnTimer > 0f) return;

            float interval = Mathf.Max(0.42f, 0.88f - (_currentWave - 1) * 0.11f);
            _spawnTimer = interval;

            GameObject prefab = _spawnQueue.Dequeue();
            _enemiesLeftToSpawn = _spawnQueue.Count;
            SpawnEnemyOnDorimarRoute(prefab);
        }

        private void SpawnEnemyOnDorimarRoute(GameObject prefab)
        {
            if (prefab == null || _activeRoute == null || _activeRoute.Length < 2) return;

            // Slight lateral jitter at the Barco DORIMAR / Gasolinera spawn so enemies fan out naturally
            Vector3 startPos = _activeRoute[0] + new Vector3(UnityEngine.Random.Range(-1.4f, 1.4f), 0.05f, UnityEngine.Random.Range(-1.4f, 1.4f));
            Vector3 lookDir = _activeRoute[1] - _activeRoute[0];
            lookDir.y = 0f;
            Quaternion startRot = lookDir.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(lookDir.normalized, Vector3.up)
                : Quaternion.identity;

            GameObject obj = Instantiate(prefab, startPos, startRot);
            var agent = obj.GetComponent<EnemyAgent>();
            if (agent != null)
            {
                float track = ((_spawnIndex++ % 3) - 1) * 0.78f;
                agent.InitializeRoute(_activeRoute, this, track);
                _activeEnemies.Add(agent);
            }

            GameplayVfx.SpawnImpactBurst(startPos + Vector3.up * 0.8f, new Color(0.85f, 0.25f, 0.20f), new Color(1.0f, 0.72f, 0.20f), 6, 4.0f);
        }

        private void CompleteCurrentWave()
        {
            if (_currentWave >= totalWaves)
            {
                _state = MatchState.Victory;
                if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                if (_hud != null)
                {
                    _hud.ShowToast("¡VICTORIA EN PORT DE SALOU!", new Color(0.25f, 0.96f, 0.45f));
                }
                return;
            }

            AddGold(waveClearBonusGold);
            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                _hud.ShowToast($"¡Oleada {_currentWave} superada! +{waveClearBonusGold} Oro", new Color(0.30f, 0.95f, 0.48f));
            }
            EnterPrepPhase(_currentWave + 1);
        }

        public void OnEnemyKilled(EnemyAgent agent, bool byWaterSplash, int goldEarned)
        {
            _totalKills++;
            AddGold(goldEarned);
            if (agent != null) _activeEnemies.Remove(agent);

            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (byWaterSplash)
            {
                _harborSplashes++;
                if (_hud != null)
                {
                    _hud.ShowToast($"¡AL MAR! +{goldEarned} ORO", new Color(0.22f, 0.92f, 1.0f));
                }
            }
        }

        public void AwardSplashBonus(int bonusGold)
        {
            _harborSplashes++;
            AddGold(bonusGold);
            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                _hud.ShowToast($"¡BONUS AL MAR! +{bonusGold} ORO", new Color(0.22f, 0.92f, 1.0f));
            }
        }

        public void OnEnemyReachedRift(EnemyAgent agent, int damage)
        {
            if (agent != null) _activeEnemies.Remove(agent);
            if (_state == MatchState.Victory || _state == MatchState.Defeat) return;

            _riftHealth = Mathf.Max(0, _riftHealth - damage);
            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                _hud.ShowToast($"¡GRIETA DEL NÀUTIC DAÑADA! (-{damage})", new Color(1.0f, 0.24f, 0.24f));
            }

            if (_riftHealth <= 0)
            {
                _state = MatchState.Defeat;
            }
        }

        public EnemyAgent GetClosestActiveEnemy(Vector3 fromPos, out float bestDistance)
        {
            bestDistance = float.MaxValue;
            EnemyAgent closest = null;
            for (int i = 0; i < _activeEnemies.Count; i++)
            {
                var e = _activeEnemies[i];
                if (e == null || e.IsDead) continue;
                float d = Vector3.Distance(fromPos, e.transform.position);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    closest = e;
                }
            }
            return closest;
        }

        private int CountLivingActiveEnemies()
        {
            int count = 0;
            for (int i = 0; i < _activeEnemies.Count; i++)
            {
                if (_activeEnemies[i] != null && !_activeEnemies[i].IsDead) count++;
            }
            return count;
        }

        private void CleanupNullEnemies()
        {
            for (int i = _activeEnemies.Count - 1; i >= 0; i--)
            {
                if (_activeEnemies[i] == null) _activeEnemies.RemoveAt(i);
            }
        }

        private void ClearActiveWaveEnemies()
        {
            for (int i = 0; i < _activeEnemies.Count; i++)
            {
                if (_activeEnemies[i] != null) Destroy(_activeEnemies[i].gameObject);
            }
            _activeEnemies.Clear();

            // Also clean up any stray EnemyAgents
            EnemyAgent[] stray = FindObjectsByType<EnemyAgent>();
            for (int i = 0; i < stray.Length; i++)
            {
                if (stray[i] != null) Destroy(stray[i].gameObject);
            }
        }

        private void ClearPlayerPlacedTraps()
        {
            for (int i = 0; i < _playerPlacedTraps.Count; i++)
            {
                if (_playerPlacedTraps[i] != null) Destroy(_playerPlacedTraps[i]);
            }
            _playerPlacedTraps.Clear();
        }

        private void ResolveRouteFromScene()
        {
            GameObject wpRootGo = !string.IsNullOrEmpty(waypointsRootName) ? GameObject.Find(waypointsRootName) : null;
            Transform wpRoot = wpRootGo != null ? wpRootGo.transform : null;

            Transform laneTf = FindNamedTransform(wpRoot, primaryLaneName) ?? FindNamedTransform(wpRoot, fallbackLaneName);
            Transform riftTf = FindNamedTransform(wpRoot, riftMarkerName);

            var pts = new List<Vector3>();
            if (laneTf != null && laneTf.childCount > 0)
            {
                bool hasExplicitWp = false;
                for (int i = 0; i < laneTf.childCount; i++)
                {
                    string n = laneTf.GetChild(i).name;
                    if (n.StartsWith("WP") || n.StartsWith("Waypoint") || n.StartsWith("Point") || n.StartsWith("Node"))
                    {
                        hasExplicitWp = true;
                        break;
                    }
                }

                for (int i = 0; i < laneTf.childCount; i++)
                {
                    Transform c = laneTf.GetChild(i);
                    string n = c.name;
                    if (hasExplicitWp && !(n.StartsWith("WP") || n.StartsWith("Waypoint") || n.StartsWith("Point") || n.StartsWith("Node"))) continue;
                    if (!hasExplicitWp && (n.Contains("Line") || n.Contains("Label") || n.Contains("Text"))) continue;
                    if (pts.Count == 0 || Vector3.Distance(pts[pts.Count - 1], c.position) > 0.5f)
                    {
                        pts.Add(c.position);
                    }
                }
            }

            if (riftTf != null && pts.Count > 0 && Vector3.Distance(pts[pts.Count - 1], riftTf.position) > 0.5f)
            {
                pts.Add(riftTf.position);
            }

            if (pts.Count >= 2)
            {
                _activeRoute = pts.ToArray();
            }
            else if (fallbackRouteWaypoints != null && fallbackRouteWaypoints.Length >= 2)
            {
                _activeRoute = fallbackRouteWaypoints;
            }
            else
            {
                _activeRoute = new[]
                {
                    new Vector3(-111.0f, 1.45f, -183.5f),
                    new Vector3(-99.5f,  1.45f, -191.5f),
                    new Vector3(-74.0f,  1.45f, -206.5f),
                    new Vector3(-32.0f,  1.45f, -215.0f),
                    new Vector3(12.0f,   1.45f, -216.0f),
                    new Vector3(47.0f,   1.45f, -204.0f),
                    new Vector3(53.0f,   1.45f, -172.0f),
                    new Vector3(47.0f,   1.45f, -138.0f),
                    new Vector3(40.5f,   1.45f, -108.0f),
                    new Vector3(36.0f,   1.45f, -74.0f),
                    new Vector3(22.0f,   1.45f, -60.5f),
                    new Vector3(11.0f,   1.45f, -54.0f),
                    new Vector3(-10.5f,  1.80f, -43.2f)
                };
            }
        }

        private static Transform FindNamedTransform(Transform root, string targetName)
        {
            if (string.IsNullOrEmpty(targetName)) return null;
            if (root != null)
            {
                Transform found = FindChildRecursive(root, targetName);
                if (found != null) return found;
            }
            GameObject go = GameObject.Find(targetName);
            return go != null ? go.transform : null;
        }

        private static Transform FindChildRecursive(Transform parent, string targetName)
        {
            foreach (Transform child in parent)
            {
                if (child.name == targetName) return child;
                Transform nested = FindChildRecursive(child, targetName);
                if (nested != null) return nested;
            }
            return null;
        }
    }
}
