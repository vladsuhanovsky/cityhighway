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
        internal static Comparison Preview { get; private set; }
        internal static bool Reviewing { get; private set; }
        internal static bool ReviewFailed { get; private set; }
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

        [Serializable]
        sealed class ReviewRequest
        {
            public string platform = "guest", action = "guest_review", credential;
        }

        [Serializable]
        internal sealed class Comparison
        {
            public string id = "", result = "", revision = "", name = "";
            public bool verified = true;
            public int wallet = -1, games = -1, wins = -1;

            public bool Missing => result == "missing";

            public static Comparison Read(long code, string text, string expected)
            {
                if (code != 200 || string.IsNullOrEmpty(expected) ||
                    string.IsNullOrEmpty(text) || text.Length > 512) return null;
                var row = new Comparison();
                try { JsonUtility.FromJsonOverwrite(text, row); }
                catch (ArgumentException) { return null; }
                if (row.verified || row.id != expected) return null;
                if (row.Missing) return row.revision == "none" ? row : null;
                if (row.result != "review" || !Cursor.Valid(row.revision) ||
                    string.IsNullOrWhiteSpace(row.name) || row.name.Length > 16 ||
                    row.wallet < 0 || row.games < 0 || row.wins < 0 || row.wins > row.games) return null;
                foreach (char c in row.name)
                    if (char.IsControl(c) || c == '<' || c == '>') return null;
                return row;
            }
        }

        internal static string ReviewBody(string credential) => ValidKey(credential)
            ? JsonUtility.ToJson(new ReviewRequest { credential = credential }) : null;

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

            internal static bool Valid(string id) => Guid.TryParseExact(id, "N", out var value) &&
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

            public bool Confirm(Comparison reviewed)
            {
                if (Conflict == null || reviewed == null) return false;
                // The read may have observed a newer revision than the original 409.
                Base = reviewed.revision;
                Pending = Conflict = null;
                return true;
            }
        }

        static void Remember()
        {
            PlayerPrefs.SetString(_scope + ".revision", _cursor.Serialized);
            PlayerPrefs.Save();
        }

        internal static bool SendNow(PlayerProfile player)
        {
            if (!Enabled(player) || _request != null ||
                (Status != State.Retry && Status != State.Unavailable)) return false;
            Status = State.Pending;
            _due = 0;
            return true;
        }

        internal static void Compare(PlayerProfile player)
        {
            if (!Enabled(player) || Status != State.Conflict || _request != null) return;
            Preview = null;
            ReviewFailed = false;
            try
            {
                Reviewing = true;
                Post(ReviewBody(_credential));
            }
            catch (Exception)
            {
                Cancel();
                ReviewFailed = true;
            }
        }

        internal static void DismissComparison()
        {
            if (Reviewing) Cancel();
            Preview = null;
            ReviewFailed = false;
        }

        internal static bool Replace(PlayerProfile player, Comparison reviewed)
        {
            if (!Enabled(player) || Status != State.Conflict || _request != null ||
                reviewed != Preview || !_cursor.Confirm(reviewed)) return false;
            Preview = null;
            Status = State.Pending;
            _due = 0;
            Tick();
            return true;
        }

        static void Cancel()
        {
            Preview = null;
            Reviewing = ReviewFailed = false;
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

        static void Post(string body)
        {
            var web = _request = new UnityWebRequest(CloudProfiles.Url + "/functions/v1/player-sync", UnityWebRequest.kHttpVerbPOST);
            web.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            web.downloadHandler = new DownloadHandlerBuffer();
            web.redirectLimit = 0;
            web.timeout = CloudProfileSyncSchedule.RequestTimeout;
            web.SetRequestHeader("Content-Type", "application/json");
            web.SetRequestHeader("apikey", CloudProfiles.PublishableKey);
            CloudProfiles.ApplyStageHeader(web);
            _changed = false;
            if (!Reviewing) Status = State.Sending;
            web.SendWebRequest();
        }

        internal static void Tick()
        {
            Observe();
            if (Status == State.Off || (Status == State.Conflict && !Reviewing)) return;
            float now = Time.realtimeSinceStartup;
            try
            {
                if (_request != null)
                {
                    if (!_request.isDone) return;
                    var code = _request.responseCode;
                    if (Reviewing)
                    {
                        Preview = Comparison.Read(code, _request.downloadHandler.text, _publicId);
                        ReviewFailed = Preview == null;
                        Reviewing = false;
                        _request.Dispose();
                        _request = null;
                        return; // Stay paused until the player confirms this comparison.
                    }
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
                Post(body);
            }
            catch (Exception)
            {
                bool failedRead = Reviewing;
                Cancel();
                ReviewFailed = failedRead;
                Status = _cursor.Conflict == null ? State.Retry : State.Conflict;
                _due = now + 60f;
            }
        }
    }
}
