using System;
using System.Collections.Generic;
using Orcos4.Multiplayer;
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
        public GameObject managerPrefab;
        public const string BossTitle = "Jordi Uget — Gerente del Náutico";

        [Header("Match Rules")]
        public int startingGold = 550;
        public int maxRiftHealth = 20;
        public float allReadyCountdownSeconds = 3f;
        public float partialReadyCountdownSeconds = 20f;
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
        private float _prepTimer = -1f;
        private bool _prepCountdownActive;
        private bool _localVotedReady;
        private readonly HashSet<string> _readyPlayerIds = new HashSet<string>();

        private int _totalKills;
        private int _harborSplashes;
        private int _enemiesLeftToSpawn;
        private float _spawnTimer;
        private int _spawnIndex;

        private struct SpawnOrder
        {
            public GameObject Prefab;
            public int SpawnPortalIndex; // 0 = Barco DORIMAR / Gasolinera, 1 = Plataformas Jet Ski Tours (Wave 2+)
            public bool IsBoss;
        }

        private SalouDifficulty _currentDifficulty = SalouDifficulty.TemporadaAlta;
        private HeroSquadSwitcher _squadSwitcher;

        private readonly Queue<SpawnOrder> _spawnQueue = new Queue<SpawnOrder>();
        private readonly List<EnemyAgent> _activeEnemies = new List<EnemyAgent>();
        private readonly List<TrapBase> _playerPlacedTraps = new();
        private SalouMapIntroCinematic _intro;
        private SalouVoiceDirector _voice;
        public int PlacedTrapCount
        {
            get
            {
                _playerPlacedTraps.RemoveAll(t => t == null || !t.isActiveAndEnabled);
                return _playerPlacedTraps.Count;
            }
        }

        private Vector3[] _activeRoute;
        private SalouPortPathfinder _pathfinder;
        private PlaytestHUD _hud;
        private SalouAudioSettings _audioSettings;
        private AudioSource _announcerSource;
        private AudioSource _introSource;
        private AudioSource _enemyBarkSource;
        private AudioClip _abrirFisuraClip;
        private AudioClip _introUrgainClip;
        private readonly AudioClip[] _enemyBarkClips = new AudioClip[5];
        private int _loadedEnemyBarkCount;
        private int _lastEnemyBarkIndex = -1;
        private float _enemyBarkTimer = 3.8f;
        private bool _hasPlayedMatchIntro;
        private bool _matchStarted;

        public bool MatchStarted => _matchStarted;
        public bool MatchOver => _state == MatchState.Victory || _state == MatchState.Defeat;
        internal IReadOnlyList<EnemyAgent> ActiveEnemies => _activeEnemies;
        private SalouCoopManager _coop;
        private int _nextEnemyNetId = 1;
        private readonly Dictionary<int, EnemyAgent> _remoteEnemiesById = new Dictionary<int, EnemyAgent>();
        private readonly HashSet<int> _seenRemoteIds = new HashSet<int>();
        private readonly List<int> _staleRemoteIds = new List<int>();

        public MatchState State => _state;
        public SalouDifficulty CurrentDifficulty => _currentDifficulty;
        public int MaxBarricadesAllowed => SalouDifficultyRules.GetMaxBarricades(ActiveTeamSize);
        public EnemyAgent ActiveBoss
        {
            get
            {
                for (int i = 0; i < _activeEnemies.Count; i++)
                {
                    EnemyAgent e = _activeEnemies[i];
                    if (e != null && !e.IsDead && e.IsBoss)
                    {
                        return e;
                    }
                }
                return null;
            }
        }
        public int Gold => _gold;
        public int RiftHealth => _riftHealth;
        public int MaxRiftHealth => maxRiftHealth;
        public int CurrentWave => _currentWave;
        public int TotalWaves => totalWaves;
        public float PrepTimeRemaining => _prepCountdownActive ? Mathf.Max(0f, _prepTimer) : 0f;
        public bool IsPrepCountdownActive => _state == MatchState.Prep && _prepCountdownActive;
        public int ReadyPlayersCount => _coop != null && _coop.IsRemoteClient ? _guestVotes : _readyPlayerIds.Count;
        public int ActiveTeamSize => GetActiveCoopPlayerMultiplier();
        public bool HasLocalVotedReady => _localVotedReady;
        public int TotalKills => _totalKills;
        public int HarborSplashes => _harborSplashes;
        public int EnemiesRemaining => _enemiesLeftToSpawn + CountLivingActiveEnemies();

        private void Start()
        {
            _hud = FindAnyObjectByType<PlaytestHUD>();
            _audioSettings = FindAnyObjectByType<SalouAudioSettings>();
            if (_audioSettings == null) _audioSettings = gameObject.AddComponent<SalouAudioSettings>();
            _pathfinder = FindAnyObjectByType<SalouPortPathfinder>();
            if (_pathfinder == null)
            {
                _pathfinder = gameObject.AddComponent<SalouPortPathfinder>();
            }
            if (!GetComponent<SalouRoutePreview>()) gameObject.AddComponent<SalouRoutePreview>();
            _intro = GetComponent<SalouMapIntroCinematic>();
            if (!_intro) _intro = gameObject.AddComponent<SalouMapIntroCinematic>();
            if (!GetComponent<SalouTutorialDirector>()) gameObject.AddComponent<SalouTutorialDirector>();
            _pickups = GetComponent<SalouPickupDirector>();
            if (!_pickups) _pickups = gameObject.AddComponent<SalouPickupDirector>();
            _leaderboard = GetComponent<SalouLeaderboard>();
            if (!_leaderboard) _leaderboard = gameObject.AddComponent<SalouLeaderboard>();
            _voice = SalouVoiceDirector.Resolve();
            var squadForVitals = FindAnyObjectByType<HeroSquadSwitcher>();
            if (squadForVitals && !squadForVitals.GetComponent<HeroVitals>()) squadForVitals.gameObject.AddComponent<HeroVitals>();
            EnsureAnnouncerAudio();
            BindCoopManager();
            ResolveRouteFromScene();
            StartFreshMatch();
        }

        private void OnDestroy()
        {
            if (_coop != null)
            {
                _coop.BuildHostWorldSnapshot = null;
                _coop.OnRemoteWorldSnapshotReceived -= HandleRemoteWorldSnapshot;
                _coop.OnRemoteEnemyHitReceived -= HandleRemoteEnemyHit;
                _coop.OnRemoteStartWaveReceived -= HandleRemoteStartWave;
                _coop.OnRemoteRestartMatchReceived -= HandleRemoteRestartMatch;
                _coop.OnLeftRemoteRoom -= LeaveGuestMatch;
            }
        }

        private void BindCoopManager()
        {
            if (_coop != null) return;
            _coop = FindAnyObjectByType<SalouCoopManager>();
            if (_coop == null) return;

            _coop.BuildHostWorldSnapshot = BuildCoopWorldSnapshot;
            _coop.OnRemoteWorldSnapshotReceived += HandleRemoteWorldSnapshot;
            _coop.OnRemoteEnemyHitReceived += HandleRemoteEnemyHit;
            _coop.OnRemoteStartWaveReceived += HandleRemoteStartWave;
            _coop.OnRemoteRestartMatchReceived += HandleRemoteRestartMatch;
            _coop.OnLeftRemoteRoom += LeaveGuestMatch;
        }

        public void SetDifficulty(SalouDifficulty diff)
        {
            if (_matchStarted || (_coop && _coop.IsRemoteClient)) return;
            _currentDifficulty = diff;
            if (!_matchStarted)
            {
                SalouDifficultyProfile prof = SalouDifficultyRules.GetProfile(diff);
                startingGold = prof.StartingGold;
                maxRiftHealth = prof.RiftHealth;
                _gold = prof.StartingGold;
                _riftHealth = prof.RiftHealth;
            }
        }

        private SalouPickupDirector _pickups;
        private SalouLeaderboard _leaderboard;

        public void StartFreshMatch()
        {
            ClearActiveWaveEnemies();
            if (_pickups) _pickups.Clear();
            if (_leaderboard) _leaderboard.ResetMatch();
            ClearPlayerPlacedTraps();

            SalouDifficultyProfile prof = SalouDifficultyRules.GetProfile(_currentDifficulty);
            startingGold = prof.StartingGold;
            maxRiftHealth = prof.RiftHealth;
            _gold = prof.StartingGold;
            _riftHealth = prof.RiftHealth;
            _currentWave = 1;
            _totalKills = 0;
            _harborSplashes = 0;
            _enemiesLeftToSpawn = 0;
            _spawnQueue.Clear();

            // Stay paused in waiting lobby until player confirms hero & enters the match!
            bool lobbyCurrentlyOpen = _coop != null && _coop.IsLobbyOpen;
            _matchStarted = !lobbyCurrentlyOpen;
            EnterPrepPhase(1);
        }

        public void BeginMatchFromLobby()
        {
            if (_matchStarted) return;
            _matchStarted = true;
            if (_intro) _intro.PlayForMatchStartIfNeeded();
            if (_coop && _coop.IsRemoteClient)
            {
                if (!_hasPlayedMatchIntro) { _hasPlayedMatchIntro = true; PlayMatchIntroVoice(); }
                return;
            }
            _prepCountdownActive = false;
            _prepTimer = -1f;
            _readyPlayerIds.Clear();
            _localVotedReady = false;
            if (!_hasPlayedMatchIntro)
            {
                _hasPlayedMatchIntro = true;
                PlayMatchIntroVoice();
            }
        }

        public void RestartMatch()
        {
            if (_coop && _coop.IsRemoteClient) return;
            if (!_placer) _placer = FindAnyObjectByType<TrapPlacerController>();
            if (_placer) _placer.ExitPlacementMode();
            if (!_squadSwitcher) _squadSwitcher = FindAnyObjectByType<HeroSquadSwitcher>();
            if (_squadSwitcher) _squadSwitcher.ResetForMatch();
            _hasPlayedMatchIntro = false;
            StartFreshMatch();
            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                if (_matchStarted) _hud.ShowToast("Partida reiniciada · Prepara la defensa", new Color(0.28f, 0.92f, 1.0f));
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

        private int _nextTrapId = 1;
        private int _snapshotRevision;
        private int _guestVotes;
        private int _lastHostRevision;
        private string _lastHostId;
        private TrapPlacerController _placer;
        private readonly Dictionary<int, TrapBase> _mirrors = new();
        private readonly HashSet<int> _trapIds = new();
        private readonly List<int> _oldTrapIds = new();

        internal TrapBase FindPlacedTrap(int id)
        {
            if (id <= 0) return null;
            foreach (var t in _playerPlacedTraps)
                if (t != null && t.isActiveAndEnabled && t.NetworkId == id) return t;
            return null;
        }

        public void RegisterPlayerPlacedTrap(GameObject trapObj)
        {
            if (!trapObj || !trapObj.TryGetComponent<TrapBase>(out var trap)) return;
            if (trap.NetworkId == 0) trap.NetworkId = _nextTrapId++;
            _playerPlacedTraps.Add(trap);
        }

        private CoopTrapSnapshot[] CaptureTraps()
        {
            _playerPlacedTraps.RemoveAll(t => t == null || !t.isActiveAndEnabled);
            if (_playerPlacedTraps.Count == 0) return Array.Empty<CoopTrapSnapshot>();
            var result = new CoopTrapSnapshot[_playerPlacedTraps.Count];
            for (int i = 0; i < result.Length; ++i)
            {
                var t = _playerPlacedTraps[i];
                var p = t.transform.position;
                var wall = t as BarricadeTrap;
                result[i] = new CoopTrapSnapshot {
                    id = t.NetworkId, slot = (int)t.trapKind,
                    x = p.x, y = p.y, z = p.z, yaw = t.transform.eulerAngles.y,
                    hp = wall ? wall.Health : 0f, maxHp = wall ? wall.maxHealth : 0f,
                    remaining = (float)Math.Round(t.CooldownRemaining, 2)
                };
            }
            return result;
        }

        private void MirrorTraps(CoopTrapSnapshot[] traps)
        {
            if (traps == null) return;
            if (!_placer) _placer = FindAnyObjectByType<TrapPlacerController>();
            if (!_placer) return;
            _trapIds.Clear();
            bool changed = false;
            foreach (var entry in traps)
            {
                if (entry.id <= 0 || !_trapIds.Add(entry.id)) continue;
                if (!_mirrors.TryGetValue(entry.id, out var trap) || !trap)
                {
                    var pf = _placer.GetTrapPrefab(entry.slot);
                    if (!pf) continue;
                    var obj = Instantiate(pf, new Vector3(entry.x, entry.y, entry.z), Quaternion.Euler(0, entry.yaw, 0));
                    trap = obj.GetComponent<TrapBase>();
                    if (!trap) { Destroy(obj); continue; }
                    trap.isSampleTrap = false;
                    trap.NetworkId = entry.id;
                    _nextTrapId = Mathf.Max(entry.id + 1, _nextTrapId);
                    _mirrors[entry.id] = trap;
                    RegisterPlayerPlacedTrap(obj);
                    changed = true;
                }
                trap.SetRemoteState(entry);
            }
            _oldTrapIds.Clear();
            foreach (var pair in _mirrors)
                if (!_trapIds.Contains(pair.Key)) _oldTrapIds.Add(pair.Key);
            foreach (int id in _oldTrapIds)
            {
                var trap = _mirrors[id];
                _mirrors.Remove(id);
                _playerPlacedTraps.Remove(trap);
                if (trap) { trap.gameObject.SetActive(false); Destroy(trap.gameObject); }
                changed = true;
            }
            if (changed)
            {
                _placer.RefreshBarricadeCount();
                if (_pathfinder) _pathfinder.RefreshBarricadesAndRoutes(false);
            }
        }

        private void LeaveGuestMatch()
        {
            _lastHostId = null;
            _lastHostRevision = _guestVotes = 0;
            _hasPlayedMatchIntro = false;
            StartFreshMatch();
        }

        private bool StillConnected(string playerId)
        {
            if (_coop == null || !_coop.IsInRoom) return true;
            if (playerId == _coop.PlayerId) return true;
            foreach (var player in _coop.RoomPlayers)
                if (player != null && player.playerId == playerId) return true;
            return false;
        }

        public void LaunchNextWaveNow()
        {
            if (!_matchStarted || _state != MatchState.Prep || _localVotedReady || (_coop && _coop.GameplayInputBlocked)) return;
            if (_coop != null && _coop.IsRemoteClient)
            {
                if (!_localVotedReady)
                {
                    _localVotedReady = true;
                    _coop.QueueStartWaveEvent();
                    if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                    if (_hud != null)
                    {
                        _hud.ShowToast("¡Listo! Voto enviado para comenzar la oleada", new Color(0.28f, 0.92f, 1.0f), 2.2f);
                    }
                }
                return;
            }

            string localId = (_coop != null && !string.IsNullOrEmpty(_coop.PlayerId)) ? _coop.PlayerId : "local_host";
            _localVotedReady = true;
            RegisterWaveStartVote(localId);
        }

        private void RegisterWaveStartVote(string voterId)
        {
            if (_state != MatchState.Prep) return;
            if (!_matchStarted || string.IsNullOrEmpty(voterId) || !StillConnected(voterId)) return;
            bool newlyAdded = _readyPlayerIds.Add(voterId);

            int teamSize = GetActiveCoopPlayerMultiplier();
            int readyCount = _readyPlayerIds.Count;
            bool allReady = readyCount >= teamSize;

            if (allReady)
            {
                float target = Mathf.Max(1f, allReadyCountdownSeconds);
                _prepTimer = _prepCountdownActive ? Mathf.Min(_prepTimer, target) : target;
                _prepCountdownActive = true;

                if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                if (_hud != null)
                {
                    string msg = teamSize > 1
                        ? $"¡Todos listos ({readyCount}/{teamSize})! Oleada {_currentWave} en {Mathf.CeilToInt(_prepTimer)}s"
                        : $"¡Oleada {_currentWave} comienza en {Mathf.CeilToInt(_prepTimer)}s!";
                    _hud.ShowToast(msg, new Color(1.0f, 0.56f, 0.18f), 2.4f);
                }
            }
            else if (!_prepCountdownActive)
            {
                _prepCountdownActive = true;
                _prepTimer = Mathf.Max(3f, partialReadyCountdownSeconds);

                if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                if (_hud != null)
                {
                    _hud.ShowToast(
                        $"¡Listos {readyCount}/{teamSize}! Oleada {_currentWave} en {Mathf.CeilToInt(_prepTimer)}s (todos [G] = 3s)",
                        new Color(1.00f, 0.84f, 0.36f),
                        3.0f);
                }
            }
            else if (newlyAdded)
            {
                if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                if (_hud != null)
                {
                    _hud.ShowToast(
                        $"Listos {readyCount}/{teamSize} — Oleada {_currentWave} en {Mathf.CeilToInt(_prepTimer)}s",
                        new Color(0.28f, 0.92f, 1.0f),
                        2.0f);
                }
            }
        }

        private void Update()
        {
            if (_coop == null) BindCoopManager();
            bool lobbyOpen = _coop != null && _coop.IsLobbyOpen;
            bool isRemoteClient = _coop != null && _coop.IsRemoteClient;

            // Keep match completely frozen in the Waiting Lobby until player selects hero & starts!
            if (!_matchStarted)
            {
                if (!lobbyOpen)
                {
                    BeginMatchFromLobby();
                }
                else
                {
                    _prepCountdownActive = false;
                    _prepTimer = -1f;
                    return;
                }
            }

            // Play Urgain's iconic Port de Salou intro once match starts
            if (!lobbyOpen && !_hasPlayedMatchIntro)
            {
                _hasPlayedMatchIntro = true;
                PlayMatchIntroVoice();
            }

            // While paused in the Co-Op Lobby during solo Prep, hold prep countdown cleanly
            if (lobbyOpen && _state == MatchState.Prep && (_coop == null || !_coop.IsInRoom))
            {
                return;
            }

            var kb = Keyboard.current;
            if ((!_coop || !_coop.GameplayInputBlocked) && kb != null && kb.gKey.wasPressedThisFrame && _state == MatchState.Prep)
            {
                LaunchNextWaveNow();
                return;
            }

            if (isRemoteClient)
            {
                // Host drives waves & enemy AI authoritatively; client mirrors snapshots smoothly!
                CleanupNullEnemies();
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_state == MatchState.Prep)
            {
                // NEVER auto-start waves: countdown only runs once at least one team member presses Start [G]!
                if (_prepCountdownActive)
                {
                    if (_coop && _coop.IsInRoom && _readyPlayerIds.Count > 0)
                    {
                        _readyPlayerIds.RemoveWhere(id => !StillConnected(id));
                        if (_readyPlayerIds.Count == 0)
                        {
                            _prepCountdownActive = false;
                            _prepTimer = -1;
                            _localVotedReady = false;
                            return;
                        }
                    }
                    // If a teammate disconnected and everyone remaining is now ready, accelerate to 3s!
                    int teamSize = GetActiveCoopPlayerMultiplier();
                    if (_readyPlayerIds.Count >= teamSize && _prepTimer > allReadyCountdownSeconds)
                    {
                        _prepTimer = allReadyCountdownSeconds;
                    }

                    _prepTimer -= dt;
                    if (_prepTimer <= 0f)
                    {
                        BeginWave(_currentWave);
                    }
                }
            }
            else if (_state == MatchState.WaveActive)
            {
                UpdateWaveSpawning(dt);
                CleanupNullEnemies();
                UpdateRandomEnemyBarks(dt);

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
            if (_pickups) _pickups.OnPrepPhase(upcomingWave);
            _prepCountdownActive = false;
            _prepTimer = -1f;
            _readyPlayerIds.Clear();
            _localVotedReady = false;

            if (upcomingWave > 1)
            {
                for (int i = _playerPlacedTraps.Count - 1; i >= 0; i--)
                {
                    TrapBase trapObj = _playerPlacedTraps[i];
                    if (trapObj == null)
                    {
                        _playerPlacedTraps.RemoveAt(i);
                        continue;
                    }
                    trapObj.RepairBetweenWaves();
                }
            }
        }

        private int GetActiveCoopPlayerMultiplier()
        {
            if (_coop != null && _coop.IsInRoom)
            {
                return Mathf.Clamp(_coop.ConnectedPlayerCount, 1, 4);
            }
            return 1;
        }

        private void BeginWave(int waveNum)
        {
            _currentWave = waveNum;
            _state = MatchState.WaveActive;
            _spawnQueue.Clear();
            int coopMult = GetActiveCoopPlayerMultiplier();
            BuildWaveSpawnQueue(waveNum, coopMult);
            _enemiesLeftToSpawn = _spawnQueue.Count;
            _spawnTimer = 0.25f;
            _spawnIndex = 0;

            if (_pathfinder != null)
            {
                _pathfinder.RefreshBarricadesAndRoutes(false);
            }

            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                if (waveNum >= totalWaves)
                {
                    _hud.ShowToast("Última oleada · Defiende los dos accesos", new Color(1.00f, 0.36f, 0.24f), 4.0f);
                }
                else
                {
                    string multTag = coopMult > 1 ? $" ({coopMult}J CO-OP: {_enemiesLeftToSpawn} ENEMIGOS)" : "";
                    string msg = waveNum >= 2
                        ? $"¡OLEADA {waveNum} / {totalWaves} — DORIMAR + JET SKI TOURS{multTag}!"
                        : $"¡OLEADA {waveNum} / {totalWaves} DESDE BARCO DORIMAR{multTag}!";
                    _hud.ShowToast(msg, new Color(1.0f, 0.56f, 0.18f), 2.8f);
                }
            }

            PlayAbrirFisuraVoice(waveNum);
        }

        private void EnsureAnnouncerAudio()
        {
            if (_abrirFisuraClip == null)
            {
                _abrirFisuraClip = Resources.Load<AudioClip>("Audio/SFX_AbrirFisura");
            }
            if (_introUrgainClip == null)
            {
                _introUrgainClip = Resources.Load<AudioClip>("Audio/SFX_IntroUrgain");
            }
            if (_announcerSource == null)
            {
                _announcerSource = gameObject.AddComponent<AudioSource>();
                _announcerSource.playOnAwake = false;
                _announcerSource.loop = false;
                _announcerSource.spatialBlend = 0f;
                _announcerSource.volume = 0.95f;
            }
            if (_introSource == null)
            {
                _introSource = gameObject.AddComponent<AudioSource>();
                _introSource.playOnAwake = false;
                _introSource.loop = false;
                _introSource.spatialBlend = 0f;
                _introSource.volume = 0.95f;
            }
            if (_loadedEnemyBarkCount == 0)
            {
                for (int i = 0; i < _enemyBarkClips.Length; i++)
                {
                    _enemyBarkClips[i] = Resources.Load<AudioClip>($"Audio/SFX_Enemy_{i + 1}");
                    if (_enemyBarkClips[i] != null) _loadedEnemyBarkCount++;
                }
            }
            if (_enemyBarkSource == null)
            {
                var barkObj = new GameObject("EnemyBark_3DSource");
                barkObj.transform.SetParent(transform, false);
                _enemyBarkSource = barkObj.AddComponent<AudioSource>();
                _enemyBarkSource.playOnAwake = false;
                _enemyBarkSource.loop = false;
                _enemyBarkSource.spatialBlend = 0.65f;
                _enemyBarkSource.minDistance = 8f;
                _enemyBarkSource.maxDistance = 48f;
                _enemyBarkSource.rolloffMode = AudioRolloffMode.Linear;
                _enemyBarkSource.volume = 0.90f;
            }
        }

        private void UpdateRandomEnemyBarks(float dt)
        {
            if (_loadedEnemyBarkCount == 0 || _enemyBarkSource == null) return;
            if (_introSource != null && _introSource.isPlaying) return;
            if (_announcerSource != null && _announcerSource.isPlaying) return;
            if (_enemyBarkSource.isPlaying) return;
            if (_voice && _voice.IsSpeaking) return; // orc grunts never cover a spoken line

            _enemyBarkTimer -= dt;
            if (_enemyBarkTimer > 0f) return;

            Camera cam = Camera.main;
            Vector3 listenerPos = cam != null ? cam.transform.position : Vector3.zero;
            EnemyAgent speaker = GetClosestActiveEnemy(listenerPos, out float dist);
            if (speaker == null || dist > 44f)
            {
                _enemyBarkTimer = 1.5f;
                return;
            }

            int chosen = -1;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                int idx = UnityEngine.Random.Range(0, _enemyBarkClips.Length);
                if (_enemyBarkClips[idx] != null && (idx != _lastEnemyBarkIndex || _loadedEnemyBarkCount == 1))
                {
                    chosen = idx;
                    break;
                }
            }
            if (chosen < 0) return;

            _lastEnemyBarkIndex = chosen;
            float sfxVol = _audioSettings != null ? _audioSettings.EffectiveSfxVolume : 0.90f;
            _enemyBarkSource.transform.position = speaker.transform.position + Vector3.up * 1.5f;
            _enemyBarkSource.clip = _enemyBarkClips[chosen];
            _enemyBarkSource.volume = sfxVol;
            _enemyBarkSource.pitch = UnityEngine.Random.Range(0.95f, 1.06f);
            _enemyBarkSource.Play();
            _enemyBarkTimer = UnityEngine.Random.Range(4.8f, 8.2f);
        }

        private void PlayMatchIntroVoice()
        {
            EnsureAnnouncerAudio();
            if (_introSource != null && _introUrgainClip != null)
            {
                float sfxVol = _audioSettings != null ? _audioSettings.EffectiveSfxVolume : 0.95f;
                if (!_voice) _voice = SalouVoiceDirector.Resolve();
                _voice.Play(_introUrgainClip, SalouVoiceDirector.Kind.Story, sfxVol);
                if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                if (_hud != null)
                {
                    _hud.ShowToast("¡Zánganos! ¡Defended las birritas del puerto!", new Color(1.00f, 0.84f, 0.36f), 4.5f);
                }
            }
        }

        private void PlayAbrirFisuraVoice(int waveNum)
        {
            EnsureAnnouncerAudio();
            if (_announcerSource == null || _abrirFisuraClip == null) return;
            // Queued on the shared voice channel: it waits for Urgain or a hero line to finish.
            float sfxVol = _audioSettings != null ? _audioSettings.EffectiveSfxVolume : 0.95f;
            if (!_voice) _voice = SalouVoiceDirector.Resolve();
            _voice.Play(_abrirFisuraClip, SalouVoiceDirector.Kind.Story, sfxVol);
        }

        private void BuildWaveSpawnQueue(int waveNum, int coopMultiplier = 1)
        {
            SalouDifficultyProfile prof = SalouDifficultyRules.GetProfile(_currentDifficulty);
            float countScale = prof.EnemyCountMult * SalouDifficultyRules.GetCoopCountMultiplier(coopMultiplier);

            // Wave 1: Barco DORIMAR / Gasolinera only (portal 0).
            // Wave 2+: Dual-front assault from BOTH Barco DORIMAR (0) AND Jet Ski Tours Platforms (1)!
            // Sublinear Co-Op + Difficulty enemy count scaling keeps hordes intense and WebGL-smooth!
            switch (waveNum)
            {
                case 1:
                    // Wave 1: Desembarco en el Dorimar
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(5, countScale), 0);
                    EnqueueBurst(puglinGoblinPrefab, ScaleSpawnCount(4, countScale), 0);
                    EnqueueBurst(orcWarriorPrefab, ScaleSpawnCount(4, countScale), 0);
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(3, countScale), 0);
                    EnqueueBurst(puglinGoblinPrefab, ScaleSpawnCount(2, countScale), 0);
                    break;
                case 2:
                    // Wave 2: Flanqueo Jet Ski Tours (Dorimar + Jet Ski)
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(4, countScale), 0);
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(3, countScale), 1);
                    EnqueueBurst(puglinGoblinPrefab, ScaleSpawnCount(4, countScale), 0);
                    EnqueueBurst(puglinGoblinPrefab, ScaleSpawnCount(3, countScale), 1);
                    EnqueueBurst(orcWarriorPrefab, ScaleSpawnCount(4, countScale), 0);
                    EnqueueBurst(orcWarriorPrefab, ScaleSpawnCount(3, countScale), 1);
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(3, countScale), 0);
                    EnqueueBurst(puglinGoblinPrefab, ScaleSpawnCount(2, countScale), 1);
                    break;
                case 3:
                    // Wave 3: Desembarco de Brutos on both fronts
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(4, countScale), 0);
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(3, countScale), 1);
                    EnqueueBurst(orcWarriorPrefab, ScaleSpawnCount(3, countScale), 0);
                    EnqueueBurst(orcWarriorPrefab, ScaleSpawnCount(3, countScale), 1);
                    EnqueueBurst(puglinGoblinPrefab, ScaleSpawnCount(4, countScale), 0);
                    EnqueueBurst(puglinGoblinPrefab, ScaleSpawnCount(4, countScale), 1);
                    EnqueueBurst(orcBrutePrefab, ScaleSpawnCount(1, countScale), 0);
                    EnqueueBurst(orcBrutePrefab, ScaleSpawnCount(1, countScale), 1);
                    EnqueueBurst(orcWarriorPrefab, ScaleSpawnCount(4, countScale), 0);
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(3, countScale), 1);
                    break;
                case 4:
                    // Wave 4: Asalto a Dos Bandas
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(4, countScale), 0);
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(4, countScale), 1);
                    EnqueueBurst(orcWarriorPrefab, ScaleSpawnCount(3, countScale), 0);
                    EnqueueBurst(orcWarriorPrefab, ScaleSpawnCount(3, countScale), 1);
                    EnqueueBurst(orcBrutePrefab, ScaleSpawnCount(2, countScale), 0);
                    EnqueueBurst(orcBrutePrefab, ScaleSpawnCount(1, countScale), 1);
                    EnqueueBurst(puglinGoblinPrefab, ScaleSpawnCount(5, countScale), 0);
                    EnqueueBurst(puglinGoblinPrefab, ScaleSpawnCount(5, countScale), 1);
                    EnqueueBurst(orcWarriorPrefab, ScaleSpawnCount(6, countScale), 0);
                    EnqueueBurst(orcBrutePrefab, ScaleSpawnCount(1, countScale), 1);
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(4, countScale), 0);
                    break;
                default:
                    // Wave 5: La Batalla de las Birritas — Final Horde + Boss Jordi Uget from Barco DORIMAR (portal 0)!
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(4, countScale), 0);
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(3, countScale), 1);
                    EnqueueBurst(orcWarriorPrefab, ScaleSpawnCount(3, countScale), 0);
                    EnqueueBurst(orcWarriorPrefab, ScaleSpawnCount(3, countScale), 1);
                    EnqueueBossOrder(managerPrefab ? managerPrefab : orcBrutePrefab, 0);
                    EnqueueBurst(orcBrutePrefab, ScaleSpawnCount(2, countScale), 0);
                    EnqueueBurst(orcBrutePrefab, ScaleSpawnCount(1, countScale), 1);
                    EnqueueBurst(puglinGoblinPrefab, ScaleSpawnCount(4, countScale), 0);
                    EnqueueBurst(puglinGoblinPrefab, ScaleSpawnCount(4, countScale), 1);
                    EnqueueBurst(orcWarriorPrefab, ScaleSpawnCount(4, countScale), 0);
                    EnqueueBurst(orcWarriorPrefab, ScaleSpawnCount(4, countScale), 1);
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(3, countScale), 0);
                    EnqueueBurst(impRunnerPrefab, ScaleSpawnCount(2, countScale), 1);
                    EnqueueBurst(orcBrutePrefab, ScaleSpawnCount(1, countScale), 0);
                    EnqueueBurst(orcBrutePrefab, ScaleSpawnCount(1, countScale), 1);
                    break;
            }
        }

        private static int ScaleSpawnCount(int baseCount, float countScale)
        {
            return Mathf.Max(1, Mathf.RoundToInt(baseCount * countScale));
        }

        private void EnqueueBossOrder(GameObject prefab, int spawnPortalIndex)
        {
            GameObject chosen = prefab ?? orcBrutePrefab ?? orcWarriorPrefab ?? puglinGoblinPrefab ?? impRunnerPrefab;
            if (chosen == null) return;
            _spawnQueue.Enqueue(new SpawnOrder
            {
                Prefab = chosen,
                SpawnPortalIndex = spawnPortalIndex,
                IsBoss = true
            });
        }

        private void EnqueueBurst(GameObject prefab, int count, int spawnPortalIndex)
        {
            GameObject chosen = prefab ?? orcWarriorPrefab ?? puglinGoblinPrefab ?? impRunnerPrefab ?? orcBrutePrefab;
            if (chosen == null) return;
            for (int i = 0; i < count; i++)
            {
                _spawnQueue.Enqueue(new SpawnOrder
                {
                    Prefab = chosen,
                    SpawnPortalIndex = spawnPortalIndex,
                    IsBoss = false
                });
            }
        }

        private void UpdateWaveSpawning(float dt)
        {
            if (_spawnQueue.Count == 0) return;

            _spawnTimer -= dt;
            if (_spawnTimer > 0f) return;

            int coopMult = GetActiveCoopPlayerMultiplier();
            float baseInterval = Mathf.Max(0.42f, 0.88f - (_currentWave - 1) * 0.10f);
            float diffIntervalMult = SalouDifficultyRules.GetSpawnIntervalMultiplier(_currentDifficulty);
            float interval = Mathf.Max(0.22f, (baseInterval * diffIntervalMult) / Mathf.Sqrt(coopMult));
            _spawnTimer = interval;

            SpawnOrder order = _spawnQueue.Dequeue();
            _enemiesLeftToSpawn = _spawnQueue.Count;
            SpawnEnemy(order);
        }

        private void SpawnEnemy(SpawnOrder order)
        {
            GameObject prefab = order.Prefab;
            int portalIndex = order.SpawnPortalIndex;
            if (prefab == null) return;

            Vector3[] route = null;
            if (_pathfinder != null)
            {
                _pathfinder.EnsureBaked();
                route = portalIndex == 1 ? _pathfinder.CachedJetSkiRoute : _pathfinder.CachedDorimarRoute;
                if (route == null || route.Length < 2)
                {
                    Vector3 fallbackStart = portalIndex == 1 ? _pathfinder.JetSkiSpawnPos : _pathfinder.DorimarSpawnPos;
                    route = _pathfinder.ComputeRouteFrom(fallbackStart);
                }
            }
            if (route == null || route.Length < 2)
            {
                route = _activeRoute;
            }
            if (route == null || route.Length < 2) return;

            float jitter = order.IsBoss ? 0.25f : (portalIndex == 1 ? 0.55f : 1.15f);
            Vector3 startPos = route[0] + new Vector3(UnityEngine.Random.Range(-jitter, jitter), 0.05f, UnityEngine.Random.Range(-jitter, jitter));
            Vector3 lookDir = route[1] - route[0];
            lookDir.y = 0f;
            Quaternion startRot = lookDir.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(lookDir.normalized, Vector3.up)
                : Quaternion.identity;

            GameObject obj = Instantiate(prefab, startPos, startRot);
            var agent = obj.GetComponent<EnemyAgent>();
            if (agent != null)
            {
                agent.netId = _nextEnemyNetId++;
                agent.enemyTypeIndex = ResolveEnemyTypeIndex(prefab);
                agent.isRemoteControlled = false;
                float track = order.IsBoss ? 0f : (((_spawnIndex++ % 3) - 1) * (portalIndex == 1 ? 0.42f : 0.72f));
                agent.InitializeRoute(route, this, track);

                SalouDifficultyProfile prof = SalouDifficultyRules.GetProfile(_currentDifficulty);
                int teamSize = GetActiveCoopPlayerMultiplier();
                float coopHpMult = SalouDifficultyRules.GetCoopHpMultiplier(teamSize);
                float coopGoldMult = SalouDifficultyRules.GetCoopGoldMultiplier(teamSize);
                agent.ApplyBalanceScaling(
                    prof.EnemyHpMult * coopHpMult,
                    prof.EnemySpeedMult,
                    prof.GoldRewardMult * coopGoldMult,
                    order.IsBoss,
                    order.IsBoss ? BossTitle : null);

                _activeEnemies.Add(agent);
            }

            if (order.IsBoss)
            {
                GameplayVfx.SpawnAoERing(startPos + Vector3.up * 0.2f, 4.2f, new Color(1.0f, 0.30f, 0.16f), new Color(1.0f, 0.84f, 0.32f), 0.75f);
                GameplayVfx.SpawnImpactBurst(startPos + Vector3.up * 1.4f, new Color(1.0f, 0.36f, 0.18f), new Color(1.0f, 0.84f, 0.36f), 16, 7.5f);
                if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                if (_hud != null)
                {
                    _hud.ShowToast(BossTitle + " ha desembarcado", new Color(1.00f, 0.36f, 0.24f), 4.0f);
                }
            }
            else
            {
                Color fxCol = portalIndex == 1 ? new Color(0.0f, 0.78f, 0.95f) : new Color(0.85f, 0.25f, 0.20f);
                GameplayVfx.SpawnImpactBurst(startPos + Vector3.up * 0.8f, fxCol, new Color(1.0f, 0.72f, 0.20f), 6, 4.0f);
            }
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

            SalouDifficultyProfile prof = SalouDifficultyRules.GetProfile(_currentDifficulty);
            int clearBonus = Mathf.Max(50, Mathf.RoundToInt(waveClearBonusGold * prof.GoldRewardMult));
            AddGold(clearBonus);
            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                _hud.ShowToast($"¡Oleada {_currentWave} superada! +{clearBonus} Oro", new Color(0.30f, 0.95f, 0.48f));
            }
            EnterPrepPhase(_currentWave + 1);
        }

        private float GetActiveHeroGoldBonusMultiplier()
        {
            if (_squadSwitcher == null) _squadSwitcher = FindAnyObjectByType<HeroSquadSwitcher>();
            HeroCombatAndLoadout combat = _squadSwitcher != null ? _squadSwitcher.ActiveCombat : null;
            if (combat == null) combat = FindAnyObjectByType<HeroCombatAndLoadout>();
            return combat != null ? Mathf.Max(1f, combat.GetGoldBonusMultiplier()) : 1f;
        }

        public void OnEnemyKilled(EnemyAgent agent, bool byWaterSplash, int goldEarned)
        {
            _totalKills++;
            if (agent != null && _pickups) _pickups.OnEnemyKilled(agent.transform.position, agent.isBoss);
            int finalGold = goldEarned > 0
                ? Mathf.Max(1, Mathf.RoundToInt(goldEarned * GetActiveHeroGoldBonusMultiplier()))
                : 0;
            AddGold(finalGold);
            if (agent != null) _activeEnemies.Remove(agent);

            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (byWaterSplash)
            {
                _harborSplashes++;
                if (_hud != null)
                {
                    _hud.ShowToast($"¡AL MAR! +{finalGold} ORO", new Color(0.22f, 0.92f, 1.0f));
                }
            }
        }

        public void AwardSplashBonus(int bonusGold)
        {
            _harborSplashes++;
            int finalBonus = bonusGold > 0
                ? Mathf.Max(1, Mathf.RoundToInt(bonusGold * GetActiveHeroGoldBonusMultiplier()))
                : 0;
            AddGold(finalBonus);
            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                _hud.ShowToast($"¡BONUS AL MAR! +{finalBonus} ORO", new Color(0.22f, 0.92f, 1.0f));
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
                _hud.ShowToast($"¡FISURA DEL NÀUTIC DAÑADA! (-{damage})", new Color(1.0f, 0.24f, 0.24f));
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
            _remoteEnemiesById.Clear();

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
                var t = _playerPlacedTraps[i];
                if (!t) continue;
                t.gameObject.SetActive(false);
                Destroy(t.gameObject);
            }
            bool hadTraps = _playerPlacedTraps.Count > 0;
            _playerPlacedTraps.Clear();
            _mirrors.Clear();
            if (hadTraps && _pathfinder) _pathfinder.RefreshBarricadesAndRoutes(false);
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

        private int ResolveEnemyTypeIndex(GameObject prefab)
        {
            if (prefab == impRunnerPrefab) return 0;
            if (prefab == puglinGoblinPrefab) return 1;
            if (prefab == orcWarriorPrefab) return 2;
            if (prefab == orcBrutePrefab || prefab == managerPrefab) return 3;
            return 2;
        }

        private GameObject GetEnemyPrefabByType(int typeIdx)
        {
            switch (typeIdx)
            {
                case 0: return impRunnerPrefab ?? orcWarriorPrefab;
                case 1: return puglinGoblinPrefab ?? orcWarriorPrefab;
                case 2: return orcWarriorPrefab ?? impRunnerPrefab;
                case 3: return orcBrutePrefab ?? orcWarriorPrefab;
                default: return orcWarriorPrefab ?? impRunnerPrefab;
            }
        }

        private CoopWorldSnapshot BuildCoopWorldSnapshot()
        {
            CleanupNullEnemies();
            var list = new List<CoopEnemySnapshot>(_activeEnemies.Count);
            for (int i = 0; i < _activeEnemies.Count; i++)
            {
                var e = _activeEnemies[i];
                if (e == null) continue;
                Vector3 p = e.transform.position;
                list.Add(new CoopEnemySnapshot
                {
                    id = e.netId,
                    type = e.enemyTypeIndex,
                    x = (float)Math.Round(p.x, 2),
                    y = (float)Math.Round(p.y, 2),
                    z = (float)Math.Round(p.z, 2),
                    yaw = (float)Math.Round(e.transform.eulerAngles.y, 1),
                    hp = (float)Math.Round(e.Health, 1),
                    maxHp = (float)Math.Round(e.MaxHealth, 1),
                    boss = e.IsBoss,
                    burning = e.IsBurning,
                    slowed = e.IsSlowed,
                    dead = e.IsDead
                });
            }

            return new CoopWorldSnapshot
            {
                revision = ++_snapshotRevision,
                difficulty = (int)_currentDifficulty,
                votes = _readyPlayerIds.Count,
                splashes = _harborSplashes,
                wave = _currentWave,
                matchState = _state.ToString(),
                riftHealth = _riftHealth,
                gold = _gold,
                prepTimer = _prepCountdownActive ? (float)Math.Round(_prepTimer, 2) : -1f,
                totalKills = _totalKills,
                enemiesLeftToSpawn = _enemiesLeftToSpawn,
                enemies = list.ToArray(),
                traps = CaptureTraps()
            };
        }

        private void HandleRemoteWorldSnapshot(CoopWorldSnapshot snap)
        {
            if (snap == null) return;

            if (snap.revision > 0)
            {
                var hostId = _coop ? _coop.HostId : "";
                if (_lastHostRevision == 0 || _lastHostId != hostId)
                {
                    ClearActiveWaveEnemies();
                    ClearPlayerPlacedTraps();
                    _lastHostId = hostId;
                }
                else if (snap.revision <= _lastHostRevision) return;
                _lastHostRevision = snap.revision;
                _currentDifficulty = (SalouDifficulty)Mathf.Clamp(snap.difficulty, 0, 2);
                maxRiftHealth = SalouDifficultyRules.GetProfile(_currentDifficulty).RiftHealth;
                _guestVotes = Mathf.Clamp(snap.votes, 0, 4);
                _harborSplashes = snap.splashes;
                MirrorTraps(snap.traps);
            }
            int prevWave = _currentWave;
            MatchState prevState = _state;
            _currentWave = Mathf.Max(1, snap.wave);
            if (Enum.TryParse(snap.matchState, out MatchState parsed))
            {
                _state = parsed;
            }
            if (_state != MatchState.Prep || prevWave != _currentWave || prevState != MatchState.Prep)
            {
                _localVotedReady = false;
            }
            _riftHealth = snap.riftHealth;
            _gold = snap.gold;
            _prepCountdownActive = _state == MatchState.Prep && snap.prepTimer > 0f;
            _prepTimer = _prepCountdownActive ? snap.prepTimer : -1f;
            _totalKills = snap.totalKills;
            _enemiesLeftToSpawn = snap.enemiesLeftToSpawn;

            _seenRemoteIds.Clear();
            if (snap.enemies != null)
            {
                for (int i = 0; i < snap.enemies.Length; i++)
                {
                    CoopEnemySnapshot es = snap.enemies[i];
                    if (es.id <= 0) continue;
                    _seenRemoteIds.Add(es.id);

                    if (!_remoteEnemiesById.TryGetValue(es.id, out EnemyAgent agent) || agent == null)
                    {
                        if (es.dead) continue;
                        GameObject pf = es.boss && managerPrefab ? managerPrefab : GetEnemyPrefabByType(es.type);
                        if (pf == null) continue;
                        GameObject go = Instantiate(pf, new Vector3(es.x, es.y, es.z), Quaternion.Euler(0f, es.yaw, 0f));
                        agent = go.GetComponent<EnemyAgent>();
                        if (agent == null) continue;
                        agent.netId = es.id;
                        agent.enemyTypeIndex = es.type;
                        agent.isRemoteControlled = true;
                    if (es.boss) agent.ApplyBalanceScaling(es.maxHp / 1800f, 1f, 1f, true, BossTitle);
                        _remoteEnemiesById[es.id] = agent;
                        if (!_activeEnemies.Contains(agent)) _activeEnemies.Add(agent);
                    }

                    agent.ApplyRemoteSnapshot(new Vector3(es.x, es.y, es.z), es.yaw, es.hp, es.maxHp, es.burning, es.slowed, es.dead);
                }
            }

            // Clean up enemies that were removed on the Host
            _staleRemoteIds.Clear();
            foreach (var kv in _remoteEnemiesById)
            {
                if (!_seenRemoteIds.Contains(kv.Key)) _staleRemoteIds.Add(kv.Key);
            }
            for (int i = 0; i < _staleRemoteIds.Count; i++)
            {
                int sid = _staleRemoteIds[i];
                if (_remoteEnemiesById.TryGetValue(sid, out EnemyAgent stale) && stale != null)
                {
                    _activeEnemies.Remove(stale);
                    Destroy(stale.gameObject);
                }
                _remoteEnemiesById.Remove(sid);
            }
        }

        private void HandleRemoteEnemyHit(CoopHitEventPayload hit)
        {
            if (_coop != null && _coop.IsRemoteClient) return;
            for (int i = 0; i < _activeEnemies.Count; i++)
            {
                var e = _activeEnemies[i];
                if (e != null && !e.IsDead && e.netId == hit.enemyNetId)
                {
                    if (hit.damage > 0f)
                    {
                        e.TakeHit(hit.damage, new Vector3(hit.knockX, hit.knockY, hit.knockZ), hit.slowDur, hit.slowFactor);
                    }
                    if (hit.burnDps > 0f && hit.burnDur > 0f)
                    {
                        e.ApplyBurn(hit.burnDps, hit.burnDur);
                    }
                    break;
                }
            }
        }

        private void HandleRemoteStartWave(string senderId)
        {
            if (_coop != null && _coop.IsRemoteClient) return;
            RegisterWaveStartVote(senderId);
        }

        private void HandleRemoteRestartMatch()
        {
            if (!_coop || _coop.IsRemoteClient) return;
            // Older clients can request a restart, but only the host can commit it.
            if (_hud && !MatchOver) _hud.ShowToast("Un compañero quiere reiniciar la partida", Color.white);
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
