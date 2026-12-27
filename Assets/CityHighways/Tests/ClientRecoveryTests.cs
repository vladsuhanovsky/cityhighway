using CityHighways.Net;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public class ClientRecoveryTests
    {
        [Test]
        public void CountdownIsReadOnlyAndTracksEachAttempt()
        {
            var recovery = new ClientRecovery();
            Assert.AreEqual(0, recovery.SecondsLeft(0));
            recovery.BeginSubmit(10);
            Assert.AreEqual(6, recovery.SecondsLeft(9));
            Assert.AreEqual(1, recovery.SecondsLeft(15.99));
            Assert.AreEqual(0, recovery.SecondsLeft(16));
            Assert.AreEqual(0, recovery.SyncAttempt);
            Assert.AreEqual(ClientRecovery.NextAction.RequestSync, recovery.Tick(16));
            Assert.AreEqual(1, recovery.SyncAttempt);
            Assert.AreEqual(6, recovery.SecondsLeft(16));
            Assert.IsFalse(recovery.BeginSync(21));
            Assert.AreEqual(1, recovery.SecondsLeft(21));
            recovery.Tick(22);
            Assert.AreEqual(2, recovery.SyncAttempt);
            recovery.Complete();
            Assert.AreEqual(0, recovery.SecondsLeft(22));
            Assert.AreEqual(0, recovery.SyncAttempt);
        }

        [Test]
        public void SubmitTimeoutKeepsPendingAndRequestsSyncNotSubmit()
        {
            var recovery = new ClientRecovery();
            recovery.BeginSubmit(10);
            Assert.IsTrue(recovery.Pending);
            Assert.IsFalse(recovery.Synchronizing);
            Assert.AreEqual(ClientRecovery.NextAction.None, recovery.Tick(15.99));
            Assert.AreEqual(ClientRecovery.NextAction.RequestSync, recovery.Tick(16));
            Assert.IsTrue(recovery.Pending);
            Assert.IsTrue(recovery.Synchronizing);
        }

        [Test]
        public void SyncAttemptsAreBoundedAndDuplicateRequestsDoNotExtendDeadline()
        {
            var recovery = new ClientRecovery();
            Assert.IsTrue(recovery.BeginSync(0));
            Assert.IsFalse(recovery.BeginSync(5));
            Assert.AreEqual(ClientRecovery.NextAction.RequestSync, recovery.Tick(6));
            Assert.AreEqual(ClientRecovery.NextAction.None, recovery.Tick(11.99));
            Assert.AreEqual(ClientRecovery.NextAction.Close, recovery.Tick(12));
            Assert.IsFalse(recovery.Pending);
            Assert.AreEqual(ClientRecovery.NextAction.None, recovery.Tick(100));
        }

        [Test]
        public void CompletionResetsWaitAndRetryBudget()
        {
            var recovery = new ClientRecovery();
            recovery.BeginSync(0);
            recovery.Tick(6);
            recovery.Complete();
            Assert.IsFalse(recovery.Pending);
            Assert.IsFalse(recovery.Synchronizing);
            Assert.AreEqual(ClientRecovery.NextAction.None, recovery.Tick(100));
            Assert.IsTrue(recovery.BeginSync(100));
            Assert.AreEqual(ClientRecovery.NextAction.RequestSync, recovery.Tick(106));
        }
    }
}
