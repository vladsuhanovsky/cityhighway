using CityHighways.Net;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public class ReconnectCredentialCacheTests
    {
        internal sealed class Store : IReconnectStore
        {
            public bool Unavailable, IgnoreWrite;
            public string Target, Key;
            public string Read(string target)
            {
                if (Unavailable) throw new System.InvalidOperationException();
                return target == Target ? Key : null;
            }
            public void Write(string target, string key)
            {
                if (Unavailable) throw new System.InvalidOperationException();
                if (IgnoreWrite) return;
                Target = target;
                Key = key;
            }
        }

        [Test]
        public void RestartRequiresSameOwnerAccountAndDestination()
        {
            var store = new Store();
            var cache = new ReconnectCredentialCache(store);
            string key = cache.For(new object(), "account", "lan:host", "owner");
            Assert.IsNull(store.Key);
            cache.Remember("owner", "account", "lan:host", key);
            StringAssert.DoesNotContain("lan:host", store.Target);
            var fresh = new ReconnectCredentialCache(store);
            var profile = new object();
            Assert.AreEqual(key, fresh.For(profile, "account", "lan:host", "owner"));
            Assert.AreNotEqual(key, fresh.For(profile, "account", "lan:host", "other"));
            Assert.AreNotEqual(key, fresh.For(profile, "other", "lan:host", "owner"));
            Assert.AreNotEqual(key, fresh.For(profile, "account", "steam:host", "owner"));
        }

        [Test]
        public void UnknownOwnerDoesNotUseSystemStorage()
        {
            var store = new Store();
            var cache = new ReconnectCredentialCache(store);
            var profile = new object();
            string key = cache.For(profile, "", "lan:host");
            cache.Remember(null, "", "lan:host", key);
            Assert.IsNull(store.Target);
            Assert.AreEqual(key, cache.For(profile, "", "lan:host"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void UnavailableOrInvalidRecordFallsBackToMemory(bool unavailable)
        {
            var store = new Store();
            var cache = new ReconnectCredentialCache(store);
            cache.Remember("owner", "", "lan:host", ReconnectCredentialCache.NewKey());
            store.Unavailable = unavailable;
            store.Key = "broken";
            var profile = new object();
            string key = cache.For(profile, "", "lan:host", "owner");
            Assert.IsTrue(ReconnectCredentialCache.IsValid(key));
            cache.Remember("owner", "", "lan:host", key);
            Assert.AreEqual(key, cache.For(profile, "", "lan:host", "owner"));
        }

        [Test]
        public void ExplicitReturnNeverInventsOrImportsAnActiveKey()
        {
            var profile = new object();
            var store = new Store();
            var cache = new ReconnectCredentialCache(store);
            string key = ReconnectCredentialCache.NewKey();
            cache.Remember("owner", "account", "lan:table", key);
            Assert.IsNull(cache.ActiveSeat(profile, "owner", "account", "lan:table"));
            Assert.AreEqual(key, cache.SavedSeat("owner", "account", "lan:table"));
            Assert.IsTrue(cache.CommitStarted(profile, "owner", "account", "lan:table", key));
            Assert.AreEqual(key, cache.ActiveSeat(profile, "owner", "account", "lan:table"));
            Assert.IsNull(cache.ActiveSeat(profile, "other", "account", "lan:table"));
            Assert.IsNull(cache.ActiveSeat(profile, "owner", "other", "lan:table"));
            Assert.IsNull(cache.ActiveSeat(profile, "owner", "account", "lan:other"));
            Assert.IsNull(cache.ActiveSeat(new object(), "owner", "account", "lan:table"));
            Assert.IsNull(new ReconnectCredentialCache(store).ActiveSeat(profile, "owner", "account", "lan:table"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SessionKeyStillWorksWhenThePlatformCannotPersistIt(bool throws)
        {
            var profile = new object();
            var store = new Store();
            var cache = new ReconnectCredentialCache(store);
            string oldKey = ReconnectCredentialCache.NewKey(), next = ReconnectCredentialCache.NewKey();
            Assert.IsTrue(cache.CommitStarted(profile, "owner", "", "steam:42", oldKey));
            store.Unavailable = throws;
            store.IgnoreWrite = !throws;
            Assert.IsFalse(cache.CommitStarted(profile, "owner", "", "steam:42", next));
            Assert.AreEqual(next, cache.ActiveSeat(profile, "owner", "", "steam:42"));
            Assert.AreEqual(oldKey, store.Key);
            Assert.AreEqual(next, cache.For(profile, "", "steam:42", "owner"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("invalid")]
        public void InvalidStartDoesNotReplaceEitherCopyOfTheLastSeat(string invalid)
        {
            var profile = new object();
            var store = new Store();
            var cache = new ReconnectCredentialCache(store);
            string key = ReconnectCredentialCache.NewKey();
            Assert.IsTrue(cache.CommitStarted(profile, "owner", "A", "ugs-code:X", key));
            Assert.IsFalse(cache.CommitStarted(profile, "owner", "A", "ugs-code:X", invalid));
            Assert.AreEqual(key, store.Key);
            Assert.AreEqual(key, cache.ActiveSeat(profile, "owner", "A", "ugs-code:X"));
        }

        [Test]
        public void KeyIsRandomAndWellFormed()
        {
            string first = ReconnectCredentialCache.NewKey();
            Assert.IsTrue(ReconnectCredentialCache.IsValid(first));
            Assert.AreNotEqual(first, ReconnectCredentialCache.NewKey());
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("nickname")]
        [TestCase("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaag")]
        public void InvalidKeyIsRejected(string key) => Assert.IsFalse(ReconnectCredentialCache.IsValid(key));

        [Test]
        public void CredentialIsScopedByProfileAccountAndDestination()
        {
            var cache = new ReconnectCredentialCache();
            var a = new object();
            var b = new object();
            string key = cache.For(a, "accountA", "lan:host");
            Assert.AreEqual(key, cache.For(a, "accountA", "lan:host"));
            Assert.AreNotEqual(key, cache.For(b, "accountA", "lan:host"));
            Assert.AreNotEqual(key, cache.For(a, "accountB", "lan:host"));
            Assert.AreNotEqual(key, cache.For(a, "accountA", "lan:other"));
            Assert.AreNotEqual(key, new ReconnectCredentialCache().For(a, "accountA", "lan:host"));
        }
    }
}
