using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Security.Cryptography;

namespace CityHighways.Net
{
    public interface IReconnectStore
    {
        string Read(string target);
        void Write(string target, string key);
    }

    // Separate session-scoped metadata. Never store the seat key in a return card.
    public interface IReturnCardStore
    {
        string ReadCard(string target);
        void WriteCard(string target, string value);
        void RemoveCard(string target);
    }

    /// <summary>In-memory reconnect keys scoped to local profile object, platform account and exact destination.</summary>
    public sealed class ReconnectCredentialCache
    {
        readonly ConditionalWeakTable<object, Dictionary<string, string>> _profiles =
            new ConditionalWeakTable<object, Dictionary<string, string>>();

        readonly IReconnectStore _store;

        public ReconnectCredentialCache(IReconnectStore store = null) => _store = store;

        static string Target(string owner, string account, string destination)
        {
            if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(destination)) return null;
            account = account ?? "";
            string scope = owner.Length + ":" + owner + account.Length + ":" + account + destination;
            using (var hash = SHA256.Create())
                return "CityHighways/rejoin/v1/" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(scope))).Replace("-", "");
        }

        // Only remember a key once the host has actually started this client.
        public void Remember(string owner, string account, string destination, string key)
        {
            if (_store == null || !IsValid(key)) return;
            string target = Target(owner, account, destination);
            if (target == null) return;
            try { _store.Write(target, key); }
            catch (Exception) { /* Optional OS storage must not interrupt a match. */ }
        }

        // A restart offer must not invent a new identity for a missing seat.
        public string SavedSeat(string owner, string account, string destination)
        {
            if (_store == null || string.IsNullOrEmpty(owner)) return null;
            try
            {
                string target = Target(owner, account, destination);
                string key = target == null ? null : _store.Read(target);
                return IsValid(key) ? key : null;
            }
            catch (Exception) { return null; }
        }

        public static string NewKey()
        {
            var bytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }

        public static bool IsValid(string key)
        {
            if (key == null || key.Length != 64) return false;
            foreach (char c in key)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }

        public string For(object profile, string account, string destination, string owner = null)
        {
            if (profile == null || string.IsNullOrWhiteSpace(destination)) return NewKey();
            var keys = _profiles.GetValue(profile, _ => new Dictionary<string, string>(StringComparer.Ordinal));
            account = account ?? "";
            owner = owner ?? "";
            string scope = owner.Length + ":" + owner + account.Length + ":" + account + destination;
            if (!keys.TryGetValue(scope, out string key))
            {
                string target = _store == null ? null : Target(owner, account, destination);
                if (target != null)
                {
                    try { key = _store.Read(target); }
                    catch (Exception) { /* Continue with a process-local key. */ }
                }
                if (!IsValid(key)) key = NewKey();
                keys.Add(scope, key);
            }
            return key;
        }
    }
}
