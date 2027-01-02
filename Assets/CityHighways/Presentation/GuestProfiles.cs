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
        internal enum State { Off, Pending, Sending, Current, Retry, Unavailable, Conflict, Checking }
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
        internal static DateTime? LastConfirmedUtc { get; private set; }
        internal static bool LastWasCheck { get; private set; }
        static string _inFlightStamp;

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

        // Bind a local receipt to exactly the fields the player shares and the device key.
        // Neither the nickname nor the counters are stored in the receipt.
        static string Stamp(string credential, string version, string name, int wallet, int games, int wins)
        {
            var fields = JsonUtility.ToJson(new Snapshot
            {
                credential = credential, version = version ?? "", name = name.Trim(),
                wallet = wallet, games = games, wins = wins
            });
            using (var hash = SHA256.Create())
                return Hex(hash.ComputeHash(Encoding.UTF8.GetBytes(fields)), 32);
        }

        internal static string Stamp(PlayerProfile player, string credential, string version)
        {
            if (!Eligible(player) || !ValidKey(credential) || Profiles.ValidateNickname(player.name) != null ||
                player.wallet < 0 || player.games < 0 || player.wins < 0 || player.wins > player.games)
                return null;
            return Stamp(credential, version, player.name, player.wallet, player.games, player.wins);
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
            public string Receipt { get; private set; } = "";

            public bool Unchanged(string stamp) => Pending == null && Conflict == null &&
                Base != "none" && stamp != null && Receipt == Base + ":" + stamp;

            internal static bool Valid(string id) => Guid.TryParseExact(id, "N", out var value) &&
                value != Guid.Empty && value.ToString("N") == id;

            public Cursor(string stored = null, string receipt = null)
            {
                var parts = stored?.Split(':');
                if (parts == null || parts.Length != 3 || !(parts[0] == "none" || Valid(parts[0]))) return;
                Base = parts[0];
                if (Valid(parts[1]) && parts[1] != Base) Pending = parts[1];
                if ((parts[2] == "none" && Base != "none" || Valid(parts[2])) && parts[2] != Pending)
                    Conflict = parts[2];
                if (Pending == null && Conflict == null && Base != "none" && receipt != null &&
                    receipt.StartsWith(Base + ":", StringComparison.Ordinal) && ValidKey(receipt.Substring(Base.Length + 1)))
                    Receipt = receipt;
            }

            public void Begin()
            {
                if (Conflict == null && Pending == null) Pending = Guid.NewGuid().ToString("N");
            }

            public string Prepare(PlayerProfile player, string credential, string version,
                out string stamp, out bool checking)
            {
                stamp = Stamp(player, credential, version);
                checking = Unchanged(stamp);
                if (stamp == null || Conflict != null) return null;
                if (checking) return ReviewBody(credential);
                Begin();
                return Body(player, credential, version, this);
            }

            // Reads never advance a revision. A different or missing row requires the
            // same explicit comparison as a conflicting write, including after restart.
            public State Check(Comparison remote, string credential, string version, string sent)
            {
                if (Conflict != null) return State.Conflict;
                if (!Unchanged(sent) || remote == null || !ValidKey(credential)) return State.Retry;
                if (!remote.Missing && remote.revision == Base &&
                    Stamp(credential, version, remote.name, remote.wallet, remote.games, remote.wins) == sent)
                    return State.Current;
                Conflict = remote.revision;
                Receipt = "";
                return State.Conflict;
            }

            public State Receive(long code, string text, string expected, string sent = null)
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
                Receipt = reply.result != "refresh" && ValidKey(sent) ? Base + ":" + sent : "";
                return reply.result == "refresh" ? State.Pending : State.Current;
            }

            public bool Confirm(Comparison reviewed)
            {
                if (Conflict == null || reviewed == null) return false;
                // The read may have observed a newer revision than the original 409.
                Receipt = "";
                Base = reviewed.revision;
                Pending = Conflict = null;
                return true;
            }
        }

        static void Remember()
        {
            PlayerPrefs.SetString(_scope + ".revision", _cursor.Serialized);
            PlayerPrefs.SetString(_scope + ".receipt", _cursor.Receipt);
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

        internal static void CheckNow(PlayerProfile player)
        {
            if (!Enabled(player) || _request != null || Status != State.Current) return;
            _inFlightStamp = Stamp(player, _credential, Application.version);
            if (!_cursor.Unchanged(_inFlightStamp)) { MarkDirty(); return; }
            try { Post(ReviewBody(_credential), true); }
            catch (Exception)
            {
                Cancel();
                Status = State.Retry;
                _due = Time.realtimeSinceStartup + 60f;
            }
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
            LastConfirmedUtc = null;
            Status = State.Off;
            if (_scope == null) return;
            var key = PlayerPrefs.GetString(_scope, "");
            if (ValidKey(key)) _credential = key;
            _cursor = _credential == null ? new Cursor() : new Cursor(PlayerPrefs.GetString(_scope + ".revision", ""),
                PlayerPrefs.GetString(_scope + ".receipt", ""));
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
            LastConfirmedUtc = null;
            _publicId = enabled ? SupportId(_credential) : null;
            Status = !enabled ? State.Off : _cursor.Conflict != null ? State.Conflict : State.Pending;
            _due = 0;
            return true;
        }

        internal static void MarkDirty()
        {
            if (Status != State.Current || _request != null) return;
            if (_cursor.Unchanged(Stamp(_owner, _credential, Application.version))) return;
            Status = State.Pending;
            _due = Time.realtimeSinceStartup + CloudProfileSyncSchedule.SaveDelay;
        }

        static void Post(string body, bool checking = false)
        {
            var web = _request = new UnityWebRequest(CloudProfiles.Url + "/functions/v1/player-sync", UnityWebRequest.kHttpVerbPOST);
            web.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            web.downloadHandler = new DownloadHandlerBuffer();
            web.redirectLimit = 0;
            web.timeout = CloudProfileSyncSchedule.RequestTimeout;
            web.SetRequestHeader("Content-Type", "application/json");
            web.SetRequestHeader("apikey", CloudProfiles.PublishableKey);
            CloudProfiles.ApplyStageHeader(web);
            if (!Reviewing) Status = checking ? State.Checking : State.Sending;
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
                    bool checking = Status == State.Checking;
                    string payload = _request.downloadHandler.text;
                    var state = code == 400 || code == 404 ? State.Unavailable :
                        checking ? _cursor.Check(Comparison.Read(code, payload, _publicId),
                            _credential, Application.version, _inFlightStamp)
                        : _cursor.Receive(code, payload, _publicId, _inFlightStamp);
                    _request.Dispose();
                    _request = null;
                    Status = state;
                    if (state == State.Current)
                    {
                        LastConfirmedUtc = DateTime.UtcNow;
                        LastWasCheck = checking;
                        // A match may have finished during either a read or a write.
                        if (!_cursor.Unchanged(Stamp(_owner, _credential, Application.version)))
                            Status = State.Pending;
                    }
                    if (state == State.Conflict || (!checking && (state == State.Current || state == State.Pending)))
                        Remember();
                    _due = now + (Status == State.Pending ? CloudProfileSyncSchedule.SaveDelay :
                        Status == State.Retry ? 60f : CloudProfileSyncSchedule.Period);
                    return;
                }
                if (now < _due) return;
                _due = now + 60f;
                var body = _cursor.Prepare(_owner, _credential, Application.version, out _inFlightStamp, out bool readOnly);
                if (body == null) { Status = State.Unavailable; return; }
                // Persist the in-flight label before any bytes can leave the device.
                if (!readOnly) Remember();
                Post(body, readOnly);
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
