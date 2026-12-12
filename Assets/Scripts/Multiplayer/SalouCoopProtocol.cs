using System;

namespace Orcos4.Multiplayer
{
    /// <summary>
    /// Compile-time event type identifiers shared between SalouCoopManager, coop.php, and WebRTC P2P packets.
    /// Uses const strings (zero mutable static fields per Unity 6 Roslyn rules).
    /// </summary>
    public static class CoopEventTypes
    {
        public const string EnemyHit = "enemy_hit";
        public const string TrapPlaced = "trap_placed";
        public const string AttackFx = "attack_fx";
        public const string StartWave = "start_wave";
        public const string RestartMatch = "restart_match";
        public const string RtcSignal = "rtc_signal";
    }

    // -------------------------------------------------------------------------
    // Room Discovery & Lifecycle DTOs (JsonUtility compatible)
    // -------------------------------------------------------------------------

    [Serializable]
    public class CoopRoomSummary
    {
        public string code;
        public string roomName;
        public string hostName;
        public int playerCount;
        public int maxPlayers;
        public int wave;
        public string matchState;
    }

    [Serializable]
    public class CoopListRoomsResponse
    {
        public bool ok;
        public string error;
        public CoopRoomSummary[] rooms;
    }

    [Serializable]
    public class CoopCreateRoomRequest
    {
        public string playerName;
        public int heroIndex;
        public string roomName;
        public string roomCode;
    }

    [Serializable]
    public class CoopJoinRoomRequest
    {
        public string roomCode;
        public string playerName;
        public int heroIndex;
    }

    [Serializable]
    public class CoopLeaveRoomRequest
    {
        public string roomCode;
        public string playerId;
    }

    [Serializable]
    public class CoopRoomActionResponse
    {
        public bool ok;
        public string error;
        public string roomCode;
        public string roomName;
        public string playerId;
        public bool isHost;
        public string hostId;
        public int slotIndex;
        public int lastEventId;
        public string hostWorldJson;
        public CoopPlayerState[] players;
    }

    [Serializable]
    public class CoopBasicResponse
    {
        public bool ok;
        public string error;
    }

    // -------------------------------------------------------------------------
    // Real-Time Sync DTOs (HTTP 8-10 Hz + WebRTC P2P Accelerator)
    // -------------------------------------------------------------------------

    [Serializable]
    public class CoopPlayerState
    {
        public string playerId;
        public string name;
        public int heroIndex;
        public int slotIndex;
        public float x;
        public float y;
        public float z;
        public float yaw;
        public float speed;
        public bool grounded;
        public int weaponIndex;
        public bool channeling;
    }

    [Serializable]
    public class CoopOutgoingEvent
    {
        public string type;
        public string targetId;
        public string payloadJson;
    }

    [Serializable]
    public class CoopIncomingEvent
    {
        public int id;
        public string senderId;
        public string targetId;
        public string type;
        public string payloadJson;
    }

    [Serializable]
    public class CoopSyncRequest
    {
        public string roomCode;
        public string playerId;
        public int lastEventId;
        public int heroIndex;
        public float x;
        public float y;
        public float z;
        public float yaw;
        public float speed;
        public bool grounded;
        public int weaponIndex;
        public bool channeling;
        public int wave;
        public string matchState;
        public string hostWorldJson;
        public CoopOutgoingEvent[] outEvents;
    }

    [Serializable]
    public class CoopSyncResponse
    {
        public bool ok;
        public string error;
        public string roomCode;
        public string roomName;
        public bool isHost;
        public string hostId;
        public int lastEventId;
        public string hostWorldJson;
        public CoopPlayerState[] players;
        public CoopIncomingEvent[] events;
    }

    // -------------------------------------------------------------------------
    // Host-Authoritative World Snapshot DTOs
    // -------------------------------------------------------------------------

    [Serializable]
    public class CoopWorldSnapshot
    {
        public int wave;
        public string matchState;
        public int revision;
        public int difficulty;
        public int votes;
        public int splashes;
        public int riftHealth;
        public int gold;
        public float prepTimer;
        public int totalKills;
        public int enemiesLeftToSpawn;
        public CoopEnemySnapshot[] enemies;
        public CoopTrapSnapshot[] traps;
    }

    [Serializable]
    public struct CoopEnemySnapshot
    {
        public int id;
        public int type;
        public float x;
        public float y;
        public float z;
        public float yaw;
        public float hp;
        public float maxHp;
        public bool boss;
        public bool burning;
        public bool slowed;
        public bool dead;
    }

    [Serializable]
    public struct CoopTrapSnapshot
    {
        public float hp;
        public float maxHp;
        public float remaining;
        public int id;
        public int slot;
        public float x;
        public float y;
        public float z;
        public float yaw;
    }

    // -------------------------------------------------------------------------
    // Gameplay Event Payload Structs
    // -------------------------------------------------------------------------

    [Serializable]
    public struct CoopHitEventPayload
    {
        public int enemyNetId;
        public float damage;
        public float knockX;
        public float knockY;
        public float knockZ;
        public float slowFactor;
        public float slowDur;
        public float burnDps;
        public float burnDur;
    }

    [Serializable]
    public struct CoopTrapEventPayload
    {
        public int sellId;
        public int slot;
        public float x;
        public float y;
        public float z;
        public float yaw;
    }

    [Serializable]
    public struct CoopAttackFxPayload
    {
        public int weaponIndex;
        public bool isSecondary;
        public float ax;
        public float ay;
        public float az;
    }

    // -------------------------------------------------------------------------
    // WebRTC P2P Envelope & Signaling DTOs
    // -------------------------------------------------------------------------

    [Serializable]
    public class CoopWebRtcPacket
    {
        public string kind; // "state" | "event" | "world"
        public string roomCode;
        public string senderId;
        public CoopPlayerState player;
        public CoopIncomingEvent evt;
        public string hostWorldJson;
    }

    [Serializable]
    public class CoopRtcSignalEnvelope
    {
        public string targetId;
        public string signalJson;
    }
}
