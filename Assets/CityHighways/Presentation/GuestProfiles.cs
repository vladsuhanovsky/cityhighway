using System;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace CityHighways.Presentation
{
    // One opt-in per local book and deployment. The device credential stays out of
    // profile JSON, Steam uploads, backups, logs and the public support ID.
    internal static class GuestProfiles
    {
        internal enum State { Off, Pending, Sending, Current, Retry, Unavailable, Conflict }
        internal static State Status { get; private set; }
        static PlayerProfile _owner;
        static string _scope, _bookId, _credential, _publicId;
        static UnityWebRequest _request;
        static float _due;
        static Cursor _cursor;
        internal static string ConflictRevision => _cursor?.Conflict;
        internal static int RetrySeconds => Mathf.Max(0, Mathf.CeilToInt(_due - Time.realtimeSinceStartup));
        static bool _changed;

        [Serializable]
        sealed class Snapshot
        {
            public string platform = "guest";
            public string action = "guest_snapshot";
            public string credential, name, version, baseRevision, revision;
            public int wallet, games, wins;
        }

        [Serializable]
        sealed class Reply
        {
            public string id = "";
            public bool verified = true;
            public string result = "", revision = "";
        }

        internal static string Scope(string bookId, string stage, string url)
        {
            if (!Guid.TryParseExact(bookId, "N", out var guid) || guid == Guid.Empty) return null;
            return "ViaTopia.Guest.1." + url + "." + stage + "." + bookId;
        }

        internal static bool Eligible(PlayerProfile player) =>
            player != null && !player.IsSteam && !player.needsNickname;

        internal static string Body(PlayerProfile player, string credential, string version, Cursor cursor)
        {
            if (cursor == null || cursor.Pending == null || cursor.Conflict != null ||
                !Eligible(player) || !ValidKey(credential) || Profiles.ValidateNickname(player.name) != null ||
                player.wallet < 0 || player.games < 0 || player.wins < 0 || player.wins > player.games)
                return null;
            return JsonUtility.ToJson(new Snapshot
            {
                baseRevision = cursor.Base, revision = cursor.Pending,
                credential = credential, name = player.name.Trim(), version = version ?? "",
                wallet = player.wallet, games = player.games, wins = player.wins
            });
        }

        static bool ValidKey(string key)
        {
            if (key == null || key.Length != 64) return false;
            bool nonzero = false;
            foreach (char c in key)
            {
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
                nonzero |= c != '0';
            }
            return nonzero;
        }

        static string Hex(byte[] value, int count) =>
            BitConverter.ToString(value, 0, count).Replace("-", "").ToLowerInvariant();

        internal static string NewKey()
        {
            var bytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return Hex(bytes, bytes.Length);
        }

        internal static string SupportId(string key)
        {
            if (!ValidKey(key)) return null;
            using (var hash = SHA256.Create())
                return "guest:" + Hex(hash.ComputeHash(Encoding.ASCII.GetBytes(key)), 16);
        }

        // Keep only revision labels across retries. Read current stats when resending.
        internal sealed class Cursor
        {
            public string Base { get; private set; } = "none";
            public string Pending { get; private set; }
            public string Conflict { get; private set; }
            public string Serialized => Base + ":" + Pending + ":" + Conflict;

            static bool Valid(string id) => Guid.TryParseExact(id, "N", out var value) &&
                value != Guid.Empty && value.ToString("N") == id;

            public Cursor(string stored = null)
            {
                var parts = stored?.Split(':');
                if (parts == null || parts.Length != 3 || !(parts[0] == "none" || Valid(parts[0]))) return;
                Base = parts[0];
                if (Valid(parts[1]) && parts[1] != Base) Pending = parts[1];
                if ((parts[2] == "none" || Valid(parts[2])) && parts[2] != Base && parts[2] != Pending)
                    Conflict = parts[2];
            }

            public void Begin()
            {
                if (Conflict == null && Pending == null) Pending = Guid.NewGuid().ToString("N");
            }

            public State Receive(long code, string text, string expected)
            {
                if (Conflict != null) return State.Conflict;
                if (Pending == null || string.IsNullOrEmpty(expected) ||
                    string.IsNullOrEmpty(text) || text.Length > 512) return State.Retry;
                var reply = new Reply();
                try { JsonUtility.FromJsonOverwrite(text, reply); }
                catch (ArgumentException) { return State.Retry; }
                if (reply.verified || reply.id != expected) return State.Retry;
                if (code == 409 && reply.result == "conflict" && reply.revision != Pending &&
                    reply.revision != Base && (reply.revision == "none" || Valid(reply.revision)))
                {
                    Conflict = reply.revision;
                    return State.Conflict;
                }
                if (code != 200 || reply.revision != Pending ||
                    !(reply.result == "saved" || reply.result == "repeat" || reply.result == "refresh"))
                    return State.Retry;
                Base = Pending;
                Pending = null;
                return reply.result == "refresh" ? State.Pending : State.Current;
            }

            public bool Confirm(string reviewed)
            {
                if (Conflict == null || reviewed != Conflict) return false;
                Base = Conflict;
                Pending = Conflict = null;
                return true;
            }
        }

        static void Remember()
        {
            PlayerPrefs.SetString(_scope + ".revision", _cursor.Serialized);
            PlayerPrefs.Save();
        }

        internal static bool SendNow(PlayerProfile player, string reviewed = null)
        {
            if (!Enabled(player) || _request != null) return false;
            if (Status == State.Conflict)
            {
                if (!_cursor.Confirm(reviewed)) return false;
            }
            else if (reviewed != null || (Status != State.Retry && Status != State.Unavailable)) return false;
            Status = State.Pending;
            _due = 0;
            return true;
        }

        static void Cancel()
        {
            var request = _request;
            _request = null;
            if (request == null) return;
            try { request.Abort(); }
            finally { request.Dispose(); }
        }

        static void Observe()
        {
            var book = Profiles.Book;
            var player = book.profiles.Count == 1 ? book.profiles[0] : null;
            if (Profiles.ReadFailed || !Eligible(player)) player = null;
            if (ReferenceEquals(_owner, player) && _bookId == book.playerId) return;
            _bookId = book.playerId;
            Cancel();
            _owner = player;
            _scope = player == null ? null : Scope(book.playerId, CloudProfiles.StageId, CloudProfiles.Url);
            _credential = _publicId = null;
            _cursor = null;
            Status = State.Off;
            if (_scope == null) return;
            var key = PlayerPrefs.GetString(_scope, "");
            if (ValidKey(key)) _credential = key;
            _cursor = new Cursor(_credential == null ? null : PlayerPrefs.GetString(_scope + ".revision", ""));
            if (_credential == null || PlayerPrefs.GetInt(_scope + ".share", 0) != 1) return;
            _publicId = SupportId(_credential);
            Status = _cursor.Conflict != null ? State.Conflict : State.Pending;
            _due = Time.realtimeSinceStartup + 1f;
        }

        internal static bool Enabled(PlayerProfile player)
        {
            Observe();
            return player != null && _owner == player && Status != State.Off;
        }

        internal static string Id(PlayerProfile player) => Enabled(player) ? _publicId : null;

        internal static bool SetEnabled(PlayerProfile player, bool enabled)
        {
            Observe();
            if (_scope == null || player == null || player != _owner) return false;
            if (enabled && !Profiles.TrySaveLocal()) return false;
            try
            {
                if (enabled)
                {
                    _credential ??= NewKey();
                    PlayerPrefs.SetString(_scope, _credential);
                    PlayerPrefs.SetString(_scope + ".revision", _cursor.Serialized);
                }
                PlayerPrefs.SetInt(_scope + ".share", enabled ? 1 : 0);
                PlayerPrefs.Save();
            }
            catch (Exception) { return false; }
            Cancel();
            _publicId = enabled ? SupportId(_credential) : null;
            Status = !enabled ? State.Off : _cursor.Conflict != null ? State.Conflict : State.Pending;
            _due = 0;
            return true;
        }

        internal static void MarkDirty()
        {
            if (Status == State.Off) return;
            if (_request != null) { _changed = true; return; }
            if (Status == State.Current)
            {
                Status = State.Pending;
                _due = Time.realtimeSinceStartup + CloudProfileSyncSchedule.SaveDelay;
            }
        }

        internal static void Tick()
        {
            Observe();
            if (Status == State.Off || Status == State.Conflict) return;
            float now = Time.realtimeSinceStartup;
            try
            {
                if (_request != null)
                {
                    if (!_request.isDone) return;
                    var code = _request.responseCode;
                    var state = code == 400 || code == 404 ? State.Unavailable :
                        _cursor.Receive(code, _request.downloadHandler.text, _publicId);
                    _request.Dispose();
                    _request = null;
                    Status = _changed && state == State.Current ? State.Pending : state;
                    if (state == State.Current || state == State.Pending || state == State.Conflict) Remember();
                    _due = now + (Status == State.Pending ? CloudProfileSyncSchedule.SaveDelay :
                        Status == State.Retry ? 60f : CloudProfileSyncSchedule.Period);
                    return;
                }
                if (now < _due) return;
                _due = now + 60f;
                _cursor.Begin();
                var body = Body(_owner, _credential, Application.version, _cursor);
                if (body == null) { Status = State.Unavailable; return; }
                // Persist the in-flight label before any bytes can leave the device.
                Remember();
                var web = _request = new UnityWebRequest(CloudProfiles.Url + "/functions/v1/player-sync", UnityWebRequest.kHttpVerbPOST);
                web.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                web.downloadHandler = new DownloadHandlerBuffer();
                web.redirectLimit = 0;
                web.timeout = CloudProfileSyncSchedule.RequestTimeout;
                web.SetRequestHeader("Content-Type", "application/json");
                web.SetRequestHeader("apikey", CloudProfiles.PublishableKey);
                CloudProfiles.ApplyStageHeader(web);
                _changed = false;
                Status = State.Sending;
                web.SendWebRequest();
            }
            catch (Exception)
            {
                Cancel();
                Status = _cursor.Conflict == null ? State.Retry : State.Conflict;
                _due = now + 60f;
            }
        }
    }
}
