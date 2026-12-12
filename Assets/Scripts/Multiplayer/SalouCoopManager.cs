using System;
using System.Collections;
using System.Collections.Generic;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif
using System.Text;
using Orcos4.Characters;
using Orcos4.Gameplay;
using UnityEngine;
using UnityEngine.Networking;

namespace Orcos4.Multiplayer
{
    /// <summary>
    /// 4-player Co-Op networking controller for Orcs Must Die! in Salou.
    /// Talks to CC Studio's live PHP backend (https://www.ccstudioweb.es/orcos4/api/coop.php) at 8-10 Hz
    /// and accelerates player/world updates over browser WebRTC DataChannels when running in WebGL.
    /// Zero mutable static fields (find via FindAnyObjectByType&lt;SalouCoopManager&gt;()).
    /// </summary>
    public class SalouCoopManager : MonoBehaviour
    {
        [Header("CC Studio Co-Op Server")]
        public string serverApiUrl = "https://www.ccstudioweb.es/orcos4/api/coop.php";
        public string webGlInviteBaseUrl = "https://www.ccstudioweb.es/orcos4/";
        [Range(0.08f, 0.35f)]
        public float syncInterval = 0.12f;
        [Range(0.04f, 0.15f)]
        public float webRtcStateInterval = 0.05f;
        public int requestTimeoutSeconds = 10;

        [Header("Scene References (Auto-Resolved if Empty)")]
        public HeroSquadSwitcher squadSwitcher;
        public SalouWaveManager waveManager;
        public PlaytestHUD playtestHud;

        // Public Co-Op State
        private bool _isInRoom;
        private bool _isHost;
        private string _roomCode = "";
        private string _roomName = "";
        private string _playerId = "";
        private string _hostId = "";
        private int _slotIndex;
        private int _lastEventId;
        private string _localPlayerName = "Jugador";
        private bool _isLobbyOpen = true;
        private string _pendingInviteRoomCode = "";
        private string _lastStatusMessage = "Conectado a CC Studio";
        private bool _isBusy;
        private bool _hasSentLeaveOnExit;

        // Sync & Event Queues
        private bool _syncInFlight;
        private float _syncTimer;
#if UNITY_WEBGL && !UNITY_EDITOR
        private float _rtcStateTimer;
#endif
        private string _lastAppliedWorldJson = "";
        private readonly List<CoopOutgoingEvent> _pendingOutEvents = new List<CoopOutgoingEvent>(32);
        private readonly List<CoopPlayerState> _roomPlayers = new List<CoopPlayerState>(4);
        private readonly Dictionary<string, RemoteCoopPlayer> _remotePlayers = new Dictionary<string, RemoteCoopPlayer>(4);
        private readonly List<string> _staleRemoteIds = new List<string>(4);
        private readonly HashSet<string> _activePeerIdSet = new HashSet<string>();

        // Local hero kinematics cache for accurate m/s speed telemetry
        private Vector3 _lastLocalHeroPos;
        private bool _hasLastLocalHeroPos;
        private float _computedLocalSpeed;

        // Public Properties
        public bool IsInRoom => _isInRoom;
        public bool IsHost => _isInRoom && _isHost;
        public bool IsRemoteClient => _isInRoom && !_isHost;
        public string RoomCode => _roomCode;
        public string RoomName => _roomName;
        public string PlayerId => _playerId;
        public string HostId => _hostId;
        public int SlotIndex => _slotIndex;
        public string LocalPlayerName
        {
            get => _localPlayerName;
            set => _localPlayerName = string.IsNullOrWhiteSpace(value) ? "Jugador" : value.Trim();
        }
        public int ConnectedPlayerCount => _isInRoom ? Mathf.Max(1, _roomPlayers.Count) : 1;
        // The game can keep simulating for teammates while a local modal owns input.
        public bool HudCapturesInput { get; internal set; }
        // A local map presentation owns camera and controls while it plays.
        public bool CinematicCapturesInput { get; set; }
        public bool GameplayInputBlocked => _isLobbyOpen || HudCapturesInput || CinematicCapturesInput;
        public bool IsLobbyOpen
        {
            get => _isLobbyOpen;
            set => _isLobbyOpen = value;
        }
        public string PendingInviteRoomCode => _pendingInviteRoomCode;
        public string LastStatusMessage => _lastStatusMessage;
        public bool IsBusy => _isBusy;
        public IReadOnlyList<CoopPlayerState> RoomPlayers => _roomPlayers;

        // Gameplay Integration Events & Delegates
        public event Action<CoopWorldSnapshot> OnRemoteWorldSnapshotReceived;
        public event Action<CoopHitEventPayload> OnRemoteEnemyHitReceived;
        public event Action<CoopTrapEventPayload> OnRemoteTrapPlaceReceived;
        public event Action<string> OnRemoteStartWaveReceived;
        public event Action OnRemoteRestartMatchReceived;
        public event Action OnLeftRemoteRoom;
        public Func<CoopWorldSnapshot> BuildHostWorldSnapshot;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern string Orcos4_GetQueryRoomCode();

        [DllImport("__Internal")]
        private static extern void Orcos4_CopyInviteUrl(string url);

        [DllImport("__Internal")]
        private static extern void Orcos4_WebRtcJoin(string roomCode, string playerId, int isHost, string apiUrl);

        [DllImport("__Internal")]
        private static extern void Orcos4_WebRtcSend(string json);

        [DllImport("__Internal")]
        private static extern void Orcos4_WebRtcSignal(string senderId, string signalJson);

        [DllImport("__Internal")]
        private static extern void Orcos4_WebRtcSyncPeers(string peerIdsCsv);

        [DllImport("__Internal")]
        private static extern void Orcos4_WebRtcLeave();
#endif

        private void Start()
        {
            ResolveSceneRefs();

            string savedName = PlayerPrefs.GetString("Orcos4_PlayerName", "");
            if (!string.IsNullOrWhiteSpace(savedName))
            {
                _localPlayerName = savedName.Trim();
            }

            // Read ?room=XXXX from browser URL when running in WebGL
#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                string queryRoom = Orcos4_GetQueryRoomCode();
                if (!string.IsNullOrWhiteSpace(queryRoom))
                {
                    _pendingInviteRoomCode = SanitizeRoomCode(queryRoom);
                    if (!string.IsNullOrEmpty(_pendingInviteRoomCode))
                    {
                        _isLobbyOpen = true;
                        _lastStatusMessage = $"Invitación detectada: sala {_pendingInviteRoomCode}";
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SalouCoopManager] Could not read URL room code: {ex.Message}");
            }
#endif
        }

        private void Update()
        {
            UpdateLocalHeroSpeed(Time.deltaTime);

            if (!_isInRoom) return;

            float dt = Time.unscaledDeltaTime;
            _syncTimer -= dt;
            if (_syncTimer <= 0f && !_syncInFlight)
            {
                _syncTimer = Mathf.Max(0.08f, syncInterval);
                StartCoroutine(SyncCoroutine());
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            _rtcStateTimer -= dt;
            if (_rtcStateTimer <= 0f)
            {
                _rtcStateTimer = Mathf.Max(0.04f, webRtcStateInterval);
                BroadcastLocalStateOverWebRtc();
            }
#endif
        }

        private void OnApplicationQuit()
        {
            SendBestEffortLeaveOnShutdown();
        }

        private void OnDestroy()
        {
            SendBestEffortLeaveOnShutdown();
            ClearAllRemotePlayers();
        }

        private void ResolveSceneRefs()
        {
            if (squadSwitcher == null) squadSwitcher = FindAnyObjectByType<HeroSquadSwitcher>();
            if (waveManager == null) waveManager = FindAnyObjectByType<SalouWaveManager>();
            if (playtestHud == null) playtestHud = FindAnyObjectByType<PlaytestHUD>();
        }

        private void UpdateLocalHeroSpeed(float dt)
        {
            if (squadSwitcher == null) squadSwitcher = FindAnyObjectByType<HeroSquadSwitcher>();
            GameObject activeHero = squadSwitcher != null ? squadSwitcher.ActiveHeroObject : null;
            if (activeHero == null || dt <= 0.0001f)
            {
                _hasLastLocalHeroPos = false;
                _computedLocalSpeed = 0f;
                return;
            }

            Vector3 currentPos = activeHero.transform.position;
            if (_hasLastLocalHeroPos)
            {
                Vector3 delta = currentPos - _lastLocalHeroPos;
                delta.y = 0f;
                float rawSpeed = delta.magnitude / dt;
                _computedLocalSpeed = rawSpeed > 30f ? 0f : Mathf.Lerp(_computedLocalSpeed, rawSpeed, Mathf.Clamp01(12f * dt));
            }
            _lastLocalHeroPos = currentPos;
            _hasLastLocalHeroPos = true;
        }

        // ---------------------------------------------------------------------
        // Public Gameplay Event Queue API (called by Gameplay Hooks)
        // ---------------------------------------------------------------------

        public void QueueEnemyHitEvent(
            int enemyNetId,
            float damage,
            Vector3 knockback,
            float slowFactor,
            float slowDur,
            float burnDps,
            float burnDur)
        {
            if (!_isInRoom) return;

            var payload = new CoopHitEventPayload
            {
                enemyNetId = enemyNetId,
                damage = damage,
                knockX = knockback.x,
                knockY = knockback.y,
                knockZ = knockback.z,
                slowFactor = slowFactor,
                slowDur = slowDur,
                burnDps = burnDps,
                burnDur = burnDur
            };

            EnqueueOutgoingEvent(CoopEventTypes.EnemyHit, _hostId, JsonUtility.ToJson(payload));
        }

        public void RequestTrapSale(int id)
        {
            if (!IsRemoteClient || id <= 0) return;
            var payload = new CoopTrapEventPayload { sellId = id, slot = -1 };
            EnqueueOutgoingEvent(CoopEventTypes.TrapPlaced, _hostId, JsonUtility.ToJson(payload));
        }

        public void QueueTrapPlacedEvent(int slot, Vector3 pos, float yaw)
        {
            if (!_isInRoom) return;

            var payload = new CoopTrapEventPayload
            {
                slot = slot,
                x = pos.x,
                y = pos.y,
                z = pos.z,
                yaw = yaw
            };

            EnqueueOutgoingEvent(CoopEventTypes.TrapPlaced, _hostId, JsonUtility.ToJson(payload));
        }

        public void QueueAttackFxEvent(int weaponIndex, bool isSecondary, Vector3 aimPoint)
        {
            if (!_isInRoom) return;

            var payload = new CoopAttackFxPayload
            {
                weaponIndex = weaponIndex,
                isSecondary = isSecondary,
                ax = aimPoint.x,
                ay = aimPoint.y,
                az = aimPoint.z
            };

            EnqueueOutgoingEvent(CoopEventTypes.AttackFx, "", JsonUtility.ToJson(payload));
        }

        public void QueueStartWaveEvent()
        {
            if (!_isInRoom) return;
            EnqueueOutgoingEvent(CoopEventTypes.StartWave, "", "{}");
        }

        public void QueueRestartMatchEvent()
        {
            if (!_isInRoom) return;
            EnqueueOutgoingEvent(CoopEventTypes.RestartMatch, "", "{}");
        }

        private void EnqueueOutgoingEvent(string type, string targetId, string payloadJson)
        {
            if (_pendingOutEvents.Count >= 64)
            {
                _pendingOutEvents.RemoveAt(0);
            }
            _pendingOutEvents.Add(new CoopOutgoingEvent
            {
                type = type,
                targetId = targetId ?? "",
                payloadJson = payloadJson ?? "{}"
            });
        }

        // ---------------------------------------------------------------------
        // Public Room API
        // ---------------------------------------------------------------------

        public void RequestListRooms(Action<CoopRoomSummary[], string> cb)
        {
            StartCoroutine(ListRoomsCoroutine(cb));
        }

        public void CreateRoom(string playerName, int heroIndex, string roomName, Action<bool, string> cb)
        {
            if (_isBusy)
            {
                cb?.Invoke(false, "Solicitud en curso...");
                return;
            }
            StartCoroutine(CreateRoomCoroutine(playerName, heroIndex, roomName, cb));
        }

        public void JoinRoom(string roomCode, string playerName, int heroIndex, Action<bool, string> cb)
        {
            if (_isBusy)
            {
                cb?.Invoke(false, "Solicitud en curso...");
                return;
            }

            string cleanCode = SanitizeRoomCode(roomCode);
            if (string.IsNullOrEmpty(cleanCode))
            {
                cb?.Invoke(false, "Introduce un código de sala válido.");
                return;
            }

            StartCoroutine(JoinRoomCoroutine(cleanCode, playerName, heroIndex, cb));
        }

        public void LeaveRoom()
        {
            if (!_isInRoom) return;

            string leavingCode = _roomCode;
            string leavingPlayerId = _playerId;

            ResetLocalRoomState();
            _lastStatusMessage = "Has salido de la sala.";

            if (!string.IsNullOrEmpty(leavingCode) && !string.IsNullOrEmpty(leavingPlayerId))
            {
                StartCoroutine(SendLeaveRoomCoroutine(leavingCode, leavingPlayerId));
            }
        }

        public void CopyInviteLink()
        {
            if (!_isInRoom || string.IsNullOrEmpty(_roomCode)) return;

            string baseUrl = string.IsNullOrWhiteSpace(webGlInviteBaseUrl)
                ? "https://www.ccstudioweb.es/orcos4/"
                : webGlInviteBaseUrl.Trim();
            if (!baseUrl.EndsWith("/")) baseUrl += "/";
            string inviteUrl = $"{baseUrl}?room={_roomCode}";

#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                Orcos4_CopyInviteUrl(inviteUrl);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SalouCoopManager] CopyInviteUrl JS bridge error: {ex.Message}");
            }
#else
            GUIUtility.systemCopyBuffer = inviteUrl;
#endif

            _lastStatusMessage = $"Enlace copiado: {inviteUrl}";
            ResolveSceneRefs();
            if (playtestHud != null)
            {
                playtestHud.ShowToast($"Enlace copiado · Sala {_roomCode}", new Color(1.00f, 0.84f, 0.36f), 2.4f);
            }
        }

        // ---------------------------------------------------------------------
        // WebRTC Browser Bridge Receivers (called via SendMessage from orcos4-coop.js)
        // ---------------------------------------------------------------------

        public void OnWebRtcPacket(string json)
        {
            if (!_isInRoom || string.IsNullOrWhiteSpace(json)) return;

            CoopWebRtcPacket packet;
            try
            {
                packet = JsonUtility.FromJson<CoopWebRtcPacket>(json);
            }
            catch
            {
                return;
            }

            if (packet == null || packet.senderId == _playerId) return;
            if (!string.IsNullOrEmpty(packet.roomCode) && !string.Equals(packet.roomCode, _roomCode, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (packet.kind == "state" && packet.player != null && !string.IsNullOrEmpty(packet.player.playerId))
            {
                if (_remotePlayers.TryGetValue(packet.player.playerId, out RemoteCoopPlayer remote) && remote != null)
                {
                    remote.ApplyNetworkState(packet.player, packet.player.playerId == _hostId);
                }
            }
            else if (packet.kind == "world" && IsRemoteClient && !string.IsNullOrEmpty(packet.hostWorldJson))
            {
                ApplyHostWorldJsonIfNew(packet.hostWorldJson);
            }
        }

        public void OnWebRtcSignalOut(string json)
        {
            if (!_isInRoom || string.IsNullOrWhiteSpace(json)) return;

            try
            {
                var env = JsonUtility.FromJson<CoopRtcSignalEnvelope>(json);
                if (env == null || string.IsNullOrEmpty(env.signalJson)) return;
                EnqueueOutgoingEvent(CoopEventTypes.RtcSignal, env.targetId ?? "", env.signalJson);
            }
            catch
            {
                // Ignore malformed signaling envelope silently
            }
        }

        // ---------------------------------------------------------------------
        // HTTP Coroutines (coop.php)
        // ---------------------------------------------------------------------

        private IEnumerator ListRoomsCoroutine(Action<CoopRoomSummary[], string> cb)
        {
            string url = BuildActionUrl("list_rooms");
            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                req.timeout = requestTimeoutSeconds;
                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    string err = $"Error de red: {req.error}";
                    _lastStatusMessage = err;
                    cb?.Invoke(Array.Empty<CoopRoomSummary>(), err);
                    yield break;
                }

                string raw = req.downloadHandler != null ? req.downloadHandler.text : "";
                CoopListRoomsResponse resp = TryParseJson<CoopListRoomsResponse>(raw);
                if (resp == null || !resp.ok)
                {
                    string err = resp != null && !string.IsNullOrEmpty(resp.error) ? resp.error : "Respuesta inválida del servidor.";
                    _lastStatusMessage = err;
                    cb?.Invoke(Array.Empty<CoopRoomSummary>(), err);
                    yield break;
                }

                CoopRoomSummary[] rooms = resp.rooms ?? Array.Empty<CoopRoomSummary>();
                _lastStatusMessage = rooms.Length > 0
                    ? $"{rooms.Length} sala(s) activa(s) en CC Studio"
                    : "Conectado a CC Studio · Sin salas abiertas";
                cb?.Invoke(rooms, null);
            }
        }

        private IEnumerator CreateRoomCoroutine(string playerName, int heroIndex, string roomName, Action<bool, string> cb)
        {
            _isBusy = true;
            if (_isInRoom)
            {
                LeaveRoom();
            }

            string cleanPlayer = SanitizePlayerName(playerName);
            _localPlayerName = cleanPlayer;
            PlayerPrefs.SetString("Orcos4_PlayerName", cleanPlayer);
            PlayerPrefs.Save();

            string cleanRoomName = string.IsNullOrWhiteSpace(roomName)
                ? $"Puerto de {cleanPlayer}"
                : roomName.Trim();

            var body = new CoopCreateRoomRequest
            {
                playerName = cleanPlayer,
                heroIndex = Mathf.Clamp(heroIndex, 0, 4),
                roomName = cleanRoomName,
                roomCode = ""
            };

            string url = BuildActionUrl("create_room");
            using (UnityWebRequest req = CreateJsonPostRequest(url, JsonUtility.ToJson(body)))
            {
                yield return req.SendWebRequest();
                _isBusy = false;

                if (req.result != UnityWebRequest.Result.Success)
                {
                    string err = $"No se pudo crear la sala: {req.error}";
                    _lastStatusMessage = err;
                    cb?.Invoke(false, err);
                    yield break;
                }

                string raw = req.downloadHandler != null ? req.downloadHandler.text : "";
                CoopRoomActionResponse resp = TryParseJson<CoopRoomActionResponse>(raw);
                if (resp == null || !resp.ok || string.IsNullOrEmpty(resp.roomCode))
                {
                    string err = resp != null && !string.IsNullOrEmpty(resp.error) ? resp.error : "Error al crear la sala.";
                    _lastStatusMessage = err;
                    cb?.Invoke(false, err);
                    yield break;
                }

                EnterRoomFromResponse(resp);
                _lastStatusMessage = $"Sala {_roomCode} creada · ¡Comparte el código o enlace!";
                cb?.Invoke(true, _roomCode);
            }
        }

        private IEnumerator JoinRoomCoroutine(string roomCode, string playerName, int heroIndex, Action<bool, string> cb)
        {
            _isBusy = true;
            if (_isInRoom)
            {
                LeaveRoom();
            }

            string cleanPlayer = SanitizePlayerName(playerName);
            _localPlayerName = cleanPlayer;
            PlayerPrefs.SetString("Orcos4_PlayerName", cleanPlayer);
            PlayerPrefs.Save();

            var body = new CoopJoinRoomRequest
            {
                roomCode = roomCode,
                playerName = cleanPlayer,
                heroIndex = Mathf.Clamp(heroIndex, 0, 4)
            };

            string url = BuildActionUrl("join_room");
            using (UnityWebRequest req = CreateJsonPostRequest(url, JsonUtility.ToJson(body)))
            {
                yield return req.SendWebRequest();
                _isBusy = false;

                if (req.result != UnityWebRequest.Result.Success)
                {
                    string err = $"No se pudo unir a {roomCode}: {req.error}";
                    _lastStatusMessage = err;
                    cb?.Invoke(false, err);
                    yield break;
                }

                string raw = req.downloadHandler != null ? req.downloadHandler.text : "";
                CoopRoomActionResponse resp = TryParseJson<CoopRoomActionResponse>(raw);
                if (resp == null || !resp.ok || string.IsNullOrEmpty(resp.roomCode))
                {
                    string err = resp != null && !string.IsNullOrEmpty(resp.error) ? resp.error : $"Sala {roomCode} no encontrada o llena.";
                    _lastStatusMessage = err;
                    cb?.Invoke(false, err);
                    yield break;
                }

                EnterRoomFromResponse(resp);
                _lastStatusMessage = $"Unido a sala {_roomCode} ({ConnectedPlayerCount}/4)";
                cb?.Invoke(true, _roomCode);
            }
        }

        private IEnumerator SendLeaveRoomCoroutine(string roomCode, string playerId)
        {
            var body = new CoopLeaveRoomRequest
            {
                roomCode = roomCode,
                playerId = playerId
            };

            string url = BuildActionUrl("leave_room");
            using (UnityWebRequest req = CreateJsonPostRequest(url, JsonUtility.ToJson(body)))
            {
                req.timeout = 5;
                yield return req.SendWebRequest();
            }
        }

        private IEnumerator SyncCoroutine()
        {
            if (!_isInRoom || _syncInFlight) yield break;
            _syncInFlight = true;

            ResolveSceneRefs();

            // Snapshot pending outgoing events so new events queued while in-flight stay safe
            CoopOutgoingEvent[] sentBatch = _pendingOutEvents.Count > 0
                ? _pendingOutEvents.ToArray()
                : Array.Empty<CoopOutgoingEvent>();
            _pendingOutEvents.Clear();

            CoopPlayerState localState = SampleLocalPlayerState();
            int currentWave = waveManager != null ? waveManager.CurrentWave : 1;
            string currentMatchState = waveManager != null ? waveManager.State.ToString() : "Prep";

            string hostWorldJson = "";
            if (_isHost && BuildHostWorldSnapshot != null)
            {
                try
                {
                    CoopWorldSnapshot snapshot = BuildHostWorldSnapshot();
                    if (snapshot != null)
                    {
                        hostWorldJson = JsonUtility.ToJson(snapshot);
#if UNITY_WEBGL && !UNITY_EDITOR
                        BroadcastHostWorldOverWebRtc(hostWorldJson);
#endif
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[SalouCoopManager] BuildHostWorldSnapshot failed: {ex.Message}");
                }
            }

            var syncReq = new CoopSyncRequest
            {
                roomCode = _roomCode,
                playerId = _playerId,
                lastEventId = _lastEventId,
                heroIndex = localState.heroIndex,
                x = localState.x,
                y = localState.y,
                z = localState.z,
                yaw = localState.yaw,
                speed = localState.speed,
                grounded = localState.grounded,
                weaponIndex = localState.weaponIndex,
                channeling = localState.channeling,
                wave = currentWave,
                matchState = currentMatchState,
                hostWorldJson = hostWorldJson,
                outEvents = sentBatch
            };

            string activeRoomCode = _roomCode;
            string activePlayerId = _playerId;
            string url = BuildActionUrl("sync");

            using (UnityWebRequest req = CreateJsonPostRequest(url, JsonUtility.ToJson(syncReq)))
            {
                yield return req.SendWebRequest();
                _syncInFlight = false;

                // If player left or switched rooms while sync was in-flight, ignore stale response
                if (!_isInRoom || _roomCode != activeRoomCode || _playerId != activePlayerId)
                {
                    yield break;
                }

                if (req.result != UnityWebRequest.Result.Success)
                {
                    RequeueFailedEvents(sentBatch);
                    _lastStatusMessage = $"Reconectando con CC Studio ({req.error})...";
                    yield break;
                }

                string raw = req.downloadHandler != null ? req.downloadHandler.text : "";
                CoopSyncResponse resp = TryParseJson<CoopSyncResponse>(raw);
                if (resp == null || !resp.ok)
                {
                    string err = resp != null ? resp.error : "";
                    if (!string.IsNullOrEmpty(err) &&
                        (err.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         err.IndexOf("closed", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        ResetLocalRoomState();
                        _lastStatusMessage = "La sala fue cerrada en el servidor.";
                        _isLobbyOpen = true;
                        yield break;
                    }

                    RequeueFailedEvents(sentBatch);
                    yield break;
                }

                bool wasHost = _isHost;
                _isHost = resp.isHost;
                if (!string.IsNullOrEmpty(resp.hostId)) _hostId = resp.hostId;
                if (!string.IsNullOrEmpty(resp.roomName)) _roomName = resp.roomName;
                if (resp.lastEventId > _lastEventId) _lastEventId = resp.lastEventId;

                if (!wasHost && _isHost && playtestHud != null)
                {
                    playtestHud.ShowToast("Ahora eres el HOST de la sala", new Color(1.00f, 0.84f, 0.36f), 2.6f);
                }

                SyncPlayersFromServer(resp.players, false);

                if (IsRemoteClient && !string.IsNullOrEmpty(resp.hostWorldJson))
                {
                    ApplyHostWorldJsonIfNew(resp.hostWorldJson);
                }

                if (resp.events != null && resp.events.Length > 0)
                {
                    ProcessIncomingEvents(resp.events);
                }
            }
        }

        // ---------------------------------------------------------------------
        // Internal Room & Replication Helpers
        // ---------------------------------------------------------------------

        private void EnterRoomFromResponse(CoopRoomActionResponse resp)
        {
            ClearAllRemotePlayers();
            _pendingOutEvents.Clear();
            _lastAppliedWorldJson = "";
            _hasSentLeaveOnExit = false;

            _isInRoom = true;
            _roomCode = SanitizeRoomCode(resp.roomCode);
            _roomName = resp.roomName ?? "";
            _playerId = resp.playerId ?? "";
            _isHost = resp.isHost;
            _hostId = resp.hostId ?? "";
            _slotIndex = resp.slotIndex;
            _lastEventId = resp.lastEventId;
            _syncTimer = 0.05f;
#if UNITY_WEBGL && !UNITY_EDITOR
            _rtcStateTimer = 0.05f;
#endif

            SyncPlayersFromServer(resp.players, true);

            if (IsRemoteClient && !string.IsNullOrEmpty(resp.hostWorldJson))
            {
                ApplyHostWorldJsonIfNew(resp.hostWorldJson);
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                Orcos4_WebRtcJoin(_roomCode, _playerId, _isHost ? 1 : 0, serverApiUrl);
                NotifyWebRtcPeerList();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SalouCoopManager] WebRtcJoin skipped: {ex.Message}");
            }
#endif
        }

        private void ResetLocalRoomState()
        {
            bool wasGuest = IsRemoteClient;
            _isInRoom = false;
            _isHost = false;
            _roomCode = "";
            _roomName = "";
            _playerId = "";
            _hostId = "";
            _slotIndex = 0;
            _lastEventId = 0;
            _lastAppliedWorldJson = "";
            _pendingOutEvents.Clear();
            _roomPlayers.Clear();
            ClearAllRemotePlayers();
            if (wasGuest) OnLeftRemoteRoom?.Invoke();

#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                Orcos4_WebRtcLeave();
            }
            catch
            {
                // Ignore WebRTC cleanup errors
            }
#endif
        }

        private void SyncPlayersFromServer(CoopPlayerState[] players, bool snapNewPlayers)
        {
            _roomPlayers.Clear();
            _activePeerIdSet.Clear();

            if (players != null)
            {
                for (int i = 0; i < players.Length; i++)
                {
                    CoopPlayerState p = players[i];
                    if (p == null || string.IsNullOrEmpty(p.playerId)) continue;
                    _roomPlayers.Add(p);

                    if (p.playerId == _playerId)
                    {
                        _slotIndex = p.slotIndex;
                        continue;
                    }

                    _activePeerIdSet.Add(p.playerId);

                    if (!_remotePlayers.TryGetValue(p.playerId, out RemoteCoopPlayer remote) || remote == null)
                    {
                        remote = SpawnRemotePlayer(p);
                        _remotePlayers[p.playerId] = remote;
                        remote.ApplyNetworkState(p, p.playerId == _hostId, true);
                    }
                    else
                    {
                        remote.ApplyNetworkState(p, p.playerId == _hostId, snapNewPlayers);
                    }
                }
            }

            // Remove players who left the room
            _staleRemoteIds.Clear();
            foreach (var kvp in _remotePlayers)
            {
                if (!_activePeerIdSet.Contains(kvp.Key))
                {
                    _staleRemoteIds.Add(kvp.Key);
                }
            }

            for (int i = 0; i < _staleRemoteIds.Count; i++)
            {
                string id = _staleRemoteIds[i];
                if (_remotePlayers.TryGetValue(id, out RemoteCoopPlayer gone) && gone != null)
                {
                    Destroy(gone.gameObject);
                }
                _remotePlayers.Remove(id);
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            NotifyWebRtcPeerList();
#endif
        }

        private RemoteCoopPlayer SpawnRemotePlayer(CoopPlayerState state)
        {
            ResolveSceneRefs();
            var go = new GameObject($"RemoteCoop_{state.playerId}");
            go.transform.position = new Vector3(state.x, state.y, state.z);
            go.transform.rotation = Quaternion.Euler(0f, state.yaw, 0f);
            var remote = go.AddComponent<RemoteCoopPlayer>();
            remote.Initialize(state.playerId, state.name, state.heroIndex, state.slotIndex, state.playerId == _hostId, squadSwitcher);
            return remote;
        }

        private void ClearAllRemotePlayers()
        {
            foreach (var kvp in _remotePlayers)
            {
                if (kvp.Value != null)
                {
                    Destroy(kvp.Value.gameObject);
                }
            }
            _remotePlayers.Clear();
            _activePeerIdSet.Clear();
        }

        private void ApplyHostWorldJsonIfNew(string hostWorldJson)
        {
            if (string.IsNullOrWhiteSpace(hostWorldJson)) return;
            if (string.Equals(hostWorldJson, _lastAppliedWorldJson, StringComparison.Ordinal)) return;

            CoopWorldSnapshot snapshot = TryParseJson<CoopWorldSnapshot>(hostWorldJson);
            if (snapshot == null) return;

            _lastAppliedWorldJson = hostWorldJson;
            OnRemoteWorldSnapshotReceived?.Invoke(snapshot);
        }

        private void ProcessIncomingEvents(CoopIncomingEvent[] events)
        {
            for (int i = 0; i < events.Length; i++)
            {
                CoopIncomingEvent evt = events[i];
                if (evt == null) continue;
                if (evt.id > _lastEventId) _lastEventId = evt.id;

                // Never echo our own events back to ourselves
                if (evt.senderId == _playerId) continue;

                // Honor targeted events (e.g. WebRTC signaling or host-directed hits)
                if (!string.IsNullOrEmpty(evt.targetId) && evt.targetId != _playerId) continue;

                switch (evt.type)
                {
                    case CoopEventTypes.EnemyHit:
                        if (!string.IsNullOrEmpty(evt.payloadJson))
                        {
                            try
                            {
                                var hit = JsonUtility.FromJson<CoopHitEventPayload>(evt.payloadJson);
                                OnRemoteEnemyHitReceived?.Invoke(hit);
                            }
                            catch { }
                        }
                        break;

                    case CoopEventTypes.TrapPlaced:
                        if (!string.IsNullOrEmpty(evt.payloadJson))
                        {
                            try
                            {
                                var trap = JsonUtility.FromJson<CoopTrapEventPayload>(evt.payloadJson);
                                OnRemoteTrapPlaceReceived?.Invoke(trap);
                            }
                            catch { }
                        }
                        break;

                    case CoopEventTypes.AttackFx:
                        if (!string.IsNullOrEmpty(evt.payloadJson) &&
                            _remotePlayers.TryGetValue(evt.senderId, out RemoteCoopPlayer remote) &&
                            remote != null)
                        {
                            try
                            {
                                var fx = JsonUtility.FromJson<CoopAttackFxPayload>(evt.payloadJson);
                                remote.PlayRemoteAttackFx(fx);
                            }
                            catch { }
                        }
                        break;

                    case CoopEventTypes.StartWave:
                        OnRemoteStartWaveReceived?.Invoke(evt.senderId);
                        break;

                    case CoopEventTypes.RestartMatch:
                        OnRemoteRestartMatchReceived?.Invoke();
                        break;

                    case CoopEventTypes.RtcSignal:
#if UNITY_WEBGL && !UNITY_EDITOR
                        if (!string.IsNullOrEmpty(evt.payloadJson))
                        {
                            try
                            {
                                Orcos4_WebRtcSignal(evt.senderId ?? "", evt.payloadJson);
                            }
                            catch { }
                        }
#endif
                        break;
                }
            }
        }

        private CoopPlayerState SampleLocalPlayerState()
        {
            ResolveSceneRefs();
            var state = new CoopPlayerState
            {
                playerId = _playerId,
                name = _localPlayerName,
                slotIndex = _slotIndex,
                heroIndex = squadSwitcher != null ? Mathf.Max(0, squadSwitcher.ActiveHeroIndex) : 0,
                grounded = true
            };

            GameObject activeHero = squadSwitcher != null ? squadSwitcher.ActiveHeroObject : null;
            if (activeHero != null)
            {
                Vector3 pos = activeHero.transform.position;
                state.x = pos.x;
                state.y = pos.y;
                state.z = pos.z;
                state.yaw = activeHero.transform.eulerAngles.y;
                state.speed = _computedLocalSpeed;
            }

            HeroLocomotionController loco = squadSwitcher != null ? squadSwitcher.ActiveLocomotion : null;
            if (loco != null)
            {
                state.grounded = loco.IsGrounded;
            }

            HeroCombatAndLoadout combat = squadSwitcher != null ? squadSwitcher.ActiveCombat : null;
            if (combat != null)
            {
                state.weaponIndex = combat.ActiveWeaponIndex;
                state.channeling = combat.ActiveWeapon != null && combat.ActiveWeapon.IsSecondaryChanneling;
            }

            return state;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private void BroadcastLocalStateOverWebRtc()
        {
            if (!_isInRoom || _remotePlayers.Count == 0) return;

            try
            {
                var packet = new CoopWebRtcPacket
                {
                    kind = "state",
                    roomCode = _roomCode,
                    senderId = _playerId,
                    player = SampleLocalPlayerState()
                };
                Orcos4_WebRtcSend(JsonUtility.ToJson(packet));
            }
            catch
            {
                // Silent fallback to coop.php HTTP sync
            }
        }

        private void BroadcastHostWorldOverWebRtc(string hostWorldJson)
        {
            if (!_isInRoom || !_isHost || _remotePlayers.Count == 0 || string.IsNullOrEmpty(hostWorldJson)) return;

            try
            {
                var packet = new CoopWebRtcPacket
                {
                    kind = "world",
                    roomCode = _roomCode,
                    senderId = _playerId,
                    hostWorldJson = hostWorldJson
                };
                Orcos4_WebRtcSend(JsonUtility.ToJson(packet));
            }
            catch
            {
                // Silent fallback to coop.php HTTP sync
            }
        }

        private void NotifyWebRtcPeerList()
        {
            if (!_isInRoom) return;
            try
            {
                if (_activePeerIdSet.Count == 0)
                {
                    Orcos4_WebRtcSyncPeers("");
                    return;
                }
                var sb = new StringBuilder(64);
                bool first = true;
                foreach (string peerId in _activePeerIdSet)
                {
                    if (!first) sb.Append(',');
                    sb.Append(peerId);
                    first = false;
                }
                Orcos4_WebRtcSyncPeers(sb.ToString());
            }
            catch
            {
                // Ignore WebRTC peer-list errors
            }
        }
#endif

        private void RequeueFailedEvents(CoopOutgoingEvent[] failedBatch)
        {
            if (failedBatch == null || failedBatch.Length == 0) return;
            for (int i = failedBatch.Length - 1; i >= 0; i--)
            {
                if (_pendingOutEvents.Count < 64)
                {
                    _pendingOutEvents.Insert(0, failedBatch[i]);
                }
            }
        }

        private void SendBestEffortLeaveOnShutdown()
        {
            if (_hasSentLeaveOnExit || !_isInRoom || string.IsNullOrEmpty(_roomCode) || string.IsNullOrEmpty(_playerId))
            {
                return;
            }
            _hasSentLeaveOnExit = true;

            try
            {
                var body = new CoopLeaveRoomRequest
                {
                    roomCode = _roomCode,
                    playerId = _playerId
                };
                UnityWebRequest req = CreateJsonPostRequest(BuildActionUrl("leave_room"), JsonUtility.ToJson(body));
                req.timeout = 2;
                req.SendWebRequest();
            }
            catch
            {
                // Best-effort leave during teardown
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                Orcos4_WebRtcLeave();
            }
            catch { }
#endif
        }

        private string BuildActionUrl(string action)
        {
            string baseUrl = string.IsNullOrWhiteSpace(serverApiUrl)
                ? "https://www.ccstudioweb.es/orcos4/api/coop.php"
                : serverApiUrl.Trim();
            char sep = baseUrl.Contains("?") ? '&' : '?';
            return $"{baseUrl}{sep}action={action}";
        }

        private UnityWebRequest CreateJsonPostRequest(string url, string jsonBody)
        {
            byte[] payload = Encoding.UTF8.GetBytes(jsonBody ?? "{}");
            var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
            req.uploadHandler = new UploadHandlerRaw(payload);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Accept", "application/json");
            req.timeout = requestTimeoutSeconds;
            return req;
        }

        private static T TryParseJson<T>(string rawJson) where T : class
        {
            if (string.IsNullOrWhiteSpace(rawJson)) return null;
            try
            {
                return JsonUtility.FromJson<T>(rawJson);
            }
            catch
            {
                return null;
            }
        }

        private static string SanitizeRoomCode(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            var sb = new StringBuilder(8);
            string trimmed = raw.Trim().ToUpperInvariant();
            for (int i = 0; i < trimmed.Length && sb.Length < 8; i++)
            {
                char c = trimmed[i];
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static string SanitizePlayerName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Jugador";
            string trimmed = raw.Trim();
            return trimmed.Length > 18 ? trimmed.Substring(0, 18) : trimmed;
        }
    }
}
