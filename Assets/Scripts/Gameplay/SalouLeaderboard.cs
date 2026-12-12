using System;
using System.Collections;
using System.Runtime.InteropServices;
using System.Text;
using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.Networking;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Online leaderboard client for api/scores.php. Tracks the match length, computes the score shown
    /// at the end of a match (the server recomputes it from the same stats), submits runs and caches the
    /// top lists per difficulty (-1 = every difficulty).
    /// </summary>
    public sealed class SalouLeaderboard : MonoBehaviour
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern string Orcos4_PromptText(string title, string current);
#endif

        public string apiUrl = "https://www.ccstudioweb.es/orcos4/api/scores.php";
        public int requestTimeoutSeconds = 10;

        private const string NamePref = "orcos4.rank.name";

        [Serializable] private class SubmitBody
        {
            public string name; public int hero; public int difficulty; public int wave; public bool victory;
            public int kills; public int splashes; public int rift; public int maxRift; public int duration; public int players; public string build;
        }

        [Serializable] public class Entry
        {
            public int rank; public string name; public int hero; public int difficulty; public int wave; public bool victory;
            public int kills; public int players; public int duration; public int score; public string date;
        }

        [Serializable] private class TopResponse { public bool ok; public string error; public int players; public Entry[] entries; }

        [Serializable] public class SubmitResult
        {
            public bool ok; public string error; public int score; public int rank; public int players;
            public int personalBest; public bool newBest; public int difficulty; public Entry[] entries;
        }

        public sealed class Board
        {
            public Entry[] Entries = Array.Empty<Entry>();
            public int Players;
            public bool Loading;
            public string Error;
            public float FetchedAt = -999f;
        }

        private readonly Board[] _boards = { new Board(), new Board(), new Board(), new Board() }; // index = difficulty + 1
        private SalouWaveManager _wave;
        private HeroSquadSwitcher _squad;
        private float _duration;
        private bool _wasOver;

        public bool Submitting { get; private set; }
        public bool Submitted => LastResult != null && LastResult.ok;
        public SubmitResult LastResult { get; private set; }
        public string LastError { get; private set; }
        public int MatchSeconds => Mathf.RoundToInt(_duration);

        public string PlayerName
        {
            get => PlayerPrefs.GetString(NamePref, "");
            set { PlayerPrefs.SetString(NamePref, Clean(value)); PlayerPrefs.Save(); }
        }

        /// <summary>Saved name, else the co-op name, else the hero being played.</summary>
        public string SuggestedName
        {
            get
            {
                string n = PlayerName;
                if (n.Length >= 2) return n;
                var coop = FindAnyObjectByType<SalouCoopManager>();
                if (coop && coop.IsInRoom && Clean(coop.LocalPlayerName).Length >= 2) return Clean(coop.LocalPlayerName);
                if (!_squad) _squad = FindAnyObjectByType<HeroSquadSwitcher>();
                return HeroName(_squad ? _squad.ActiveHeroIndex : 0);
            }
        }

        public static string HeroName(int index)
        {
            switch (index)
            {
                case 0: return "Javier";
                case 1: return "David";
                case 2: return "Nacho";
                case 3: return "Mihail";
                case 4: return "Vadillo";
                default: return "Héroe";
            }
        }

        public static string DifficultyShort(int d) => d == 0 ? "Turista" : d == 2 ? "Agosto" : d == 1 ? "T. alta" : "Todas";

        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s.Trim())
                if (char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-' || c == '.') sb.Append(c);
            string r = sb.ToString().Trim();
            return r.Length > 18 ? r.Substring(0, 18) : r;
        }

        /// <summary>Same formula as scores.php computeScore().</summary>
        public static int ComputeScore(int difficulty, int wave, int totalWaves, bool victory, int kills, int splashes, int rift, int maxRift)
        {
            int cleared = victory ? totalWaves : Mathf.Max(0, wave - 1);
            int b = kills * 10 + splashes * 15 + cleared * 300;
            if (victory) b += 2000 + Mathf.RoundToInt(1500f * rift / Mathf.Max(1, maxRift));
            float mult = difficulty == 0 ? .6f : difficulty == 2 ? 1.5f : 1f;
            return Mathf.RoundToInt(b * mult);
        }

        public int CurrentScore
        {
            get
            {
                if (!_wave) return 0;
                return ComputeScore((int)_wave.CurrentDifficulty, _wave.CurrentWave, _wave.TotalWaves,
                    _wave.State == MatchState.Victory, _wave.TotalKills, _wave.HarborSplashes, _wave.RiftHealth, _wave.MaxRiftHealth);
            }
        }

        public Board GetBoard(int difficulty) => _boards[Mathf.Clamp(difficulty, -1, 2) + 1];

        private void Awake() => _wave = GetComponent<SalouWaveManager>();

        public void ResetMatch()
        {
            _duration = 0f;
            _wasOver = false;
            LastResult = null;
            LastError = null;
            Submitting = false;
        }

        private void Update()
        {
            if (!_wave) return;
            bool over = _wave.MatchOver;
            if (_wave.MatchStarted && !over) _duration += Time.deltaTime;
            if (over && !_wasOver) GetBoard((int)_wave.CurrentDifficulty).FetchedAt = -999f; // refresh on the end screen
            _wasOver = over;
        }

        /// <summary>Asks for a name: a browser prompt on WebGL (works with the phone keyboard), else returns null.</summary>
        public string PromptForName()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                string r = Orcos4_PromptText("Tu nombre para el ranking de Orcos 4", SuggestedName);
                if (r == null) return null;
                r = Clean(r);
                if (r.Length >= 2) PlayerName = r;
                return r;
            }
            catch (Exception) { return null; }
#else
            return null;
#endif
        }

        public void Fetch(int difficulty, bool force = false)
        {
            var board = GetBoard(difficulty);
            if (board.Loading) return;
            if (!force && Time.unscaledTime - board.FetchedAt < 20f) return;
            StartCoroutine(FetchRoutine(difficulty, board));
        }

        private IEnumerator FetchRoutine(int difficulty, Board board)
        {
            board.Loading = true;
            board.Error = null;
            string url = $"{apiUrl}?action=top&limit=10&difficulty={difficulty}";
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = requestTimeoutSeconds;
                yield return req.SendWebRequest();
                board.Loading = false;
                board.FetchedAt = Time.unscaledTime;
                var res = req.result == UnityWebRequest.Result.Success ? Parse<TopResponse>(req.downloadHandler.text) : null;
                if (res == null || !res.ok) { board.Error = res?.error ?? "Sin conexión con el ranking"; yield break; }
                board.Entries = res.entries ?? Array.Empty<Entry>();
                board.Players = res.players;
            }
        }

        public void Submit(string name)
        {
            if (Submitting || Submitted || !_wave || !_wave.MatchOver) return;
            name = Clean(name);
            if (name.Length < 2) { LastError = "Pon un nombre de al menos 2 letras"; return; }
            PlayerName = name;
            if (!_squad) _squad = FindAnyObjectByType<HeroSquadSwitcher>();
            bool victory = _wave.State == MatchState.Victory;
            var body = new SubmitBody
            {
                name = name,
                hero = _squad ? _squad.ActiveHeroIndex : 0,
                difficulty = (int)_wave.CurrentDifficulty,
                wave = Mathf.Clamp(_wave.CurrentWave, 1, _wave.TotalWaves),
                victory = victory,
                kills = _wave.TotalKills,
                splashes = Mathf.Min(_wave.HarborSplashes, _wave.TotalKills),
                rift = Mathf.Max(0, _wave.RiftHealth),
                maxRift = Mathf.Max(1, _wave.MaxRiftHealth),
                duration = Mathf.Max(20, MatchSeconds),
                players = Mathf.Clamp(_wave.ActiveTeamSize, 1, 4),
                build = SalouCoopLobbyUI.BuildLabel,
            };
            StartCoroutine(SubmitRoutine(JsonUtility.ToJson(body)));
        }

        private IEnumerator SubmitRoutine(string json)
        {
            Submitting = true;
            LastError = null;
            using (var req = new UnityWebRequest($"{apiUrl}?action=submit", UnityWebRequest.kHttpVerbPOST))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = requestTimeoutSeconds;
                yield return req.SendWebRequest();
                Submitting = false;
                // 4xx answers still carry a JSON error message worth showing.
                var res = Parse<SubmitResult>(req.downloadHandler != null ? req.downloadHandler.text : null);
                if (res == null) { LastError = "Sin conexión con el ranking"; yield break; }
                if (!res.ok) { LastError = string.IsNullOrEmpty(res.error) ? "No se pudo guardar" : res.error; yield break; }
                LastResult = res;
                var board = GetBoard(res.difficulty);
                board.Entries = res.entries ?? board.Entries;
                board.Players = res.players;
                board.FetchedAt = Time.unscaledTime;
                GetBoard(-1).FetchedAt = -999f;
            }
        }

        private static T Parse<T>(string raw) where T : class
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            try { return JsonUtility.FromJson<T>(raw); } catch (Exception) { return null; }
        }

        public static string FormatTime(int seconds) => $"{seconds / 60}:{seconds % 60:00}";
    }
}
