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
        internal enum State { Off, Pending, Sending, Current, Retry, Unavailable }
        internal static State Status { get; private set; }
        static PlayerProfile _owner;
        static string _scope, _bookId, _credential, _publicId;
        static UnityWebRequest _request;
        static float _due;
        static bool _changed;

        [Serializable]
        sealed class Snapshot
        {
            public string platform = "guest";
            public string action = "guest_snapshot";
            public string credential, name, version;
            public int wallet, games, wins;
        }

        [Serializable]
        sealed class Reply
        {
            public string id = "";
            public bool verified = true;
        }

        internal static string Scope(string bookId, string stage, string url)
        {
            if (!Guid.TryParseExact(bookId, "N", out var guid) || guid == Guid.Empty) return null;
            return "ViaTopia.Guest.1." + url + "." + stage + "." + bookId;
        }

        internal static bool Eligible(PlayerProfile player) =>
            player != null && !player.IsSteam && !player.needsNickname;

        internal static string Body(PlayerProfile player, string credential, string version)
        {
            if (!Eligible(player) || !ValidKey(credential) || Profiles.ValidateNickname(player.name) != null ||
                player.wallet < 0 || player.games < 0 || player.wins < 0 || player.wins > player.games)
                return null;
            return JsonUtility.ToJson(new Snapshot
            {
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

        internal static bool Accepted(string text, string expected)
        {
            if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(text) || text.Length > 256) return false;
            try
            {
                var response = JsonUtility.FromJson<Reply>(text);
                return response != null && !response.verified && response.id == expected;
            }
            catch (ArgumentException) { return false; }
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
            Status = State.Off;
            if (_scope == null) return;
            var key = PlayerPrefs.GetString(_scope, "");
            if (ValidKey(key)) _credential = key;
            if (_credential == null || PlayerPrefs.GetInt(_scope + ".share", 0) != 1) return;
            _publicId = SupportId(_credential);
            Status = State.Pending;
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
                }
                PlayerPrefs.SetInt(_scope + ".share", enabled ? 1 : 0);
                PlayerPrefs.Save();
            }
            catch (Exception) { return false; }
            Cancel();
            _publicId = enabled ? SupportId(_credential) : null;
            Status = enabled ? State.Pending : State.Off;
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
            if (Status == State.Off) return;
            float now = Time.realtimeSinceStartup;
            try
            {
                if (_request != null)
                {
                    if (!_request.isDone) return;
                    bool ok = _request.result == UnityWebRequest.Result.Success &&
                        Accepted(_request.downloadHandler.text, _publicId);
                    bool unavailable = _request.responseCode == 404 || _request.responseCode == 400;
                    _request.Dispose();
                    _request = null;
                    Status = ok ? (_changed ? State.Pending : State.Current) :
                        unavailable ? State.Unavailable : State.Retry;
                    _due = now + (Status == State.Pending ? CloudProfileSyncSchedule.SaveDelay :
                        Status == State.Retry ? 60f : CloudProfileSyncSchedule.Period);
                    return;
                }
                if (now < _due) return;
                _due = now + 60f;
                var body = Body(_owner, _credential, Application.version);
                if (body == null) { Status = State.Unavailable; return; }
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
                Status = State.Retry;
                _due = now + 60f;
            }
        }
    }
}
