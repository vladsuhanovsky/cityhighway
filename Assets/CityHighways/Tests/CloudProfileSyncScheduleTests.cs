using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public class CloudProfileSyncScheduleTests
    {
        static CloudProfiles.SyncResponse Reply(PlayerProfile profile, params CloudProfiles.AdminAction[] actions) =>
            new CloudProfiles.SyncResponse
            {
                id = "steam:" + profile.steamId, platformUserId = profile.steamId, verified = true,
                revision = profile.pendingCloudRevision, actions = actions
            };

        [Test]
        public void RetryWithNewerReceiptWaitsForNextRevisionWithoutGrantingTwice()
        {
            var profile = MakeReview().Local;
            profile.appliedActions.Add(7);
            var sent = new long[] { 7 };
            var messages = new List<string>();
            var retry = Reply(profile, new CloudProfiles.AdminAction { id = 7, kind = "grant_influence", amount = 5 });
            retry.repeated = true;
            retry.acknowledged = Array.Empty<long>();
            Assert.AreEqual(CloudProfileDelivery.Result.FollowUp,
                CloudProfileDelivery.Commit(profile, retry, profile.steamId, retry.revision, sent, () => true, messages));
            CollectionAssert.AreEqual(sent, profile.appliedActions);
            Assert.AreEqual(22, profile.wallet);
            profile.pendingCloudRevision = Guid.NewGuid().ToString("N");
            var next = Reply(profile);
            next.acknowledged = sent;
            Assert.AreEqual(CloudProfileDelivery.Result.Saved,
                CloudProfileDelivery.Commit(profile, next, profile.steamId, next.revision, sent, () => true, messages));
            Assert.IsEmpty(profile.appliedActions);
            Assert.AreEqual(22, profile.wallet);
            Assert.IsEmpty(messages);
        }

        [TestCase("\"wins\":1", "\"wins\":4")]
        [TestCase("\"dailyTotal\":0", "\"dailyTotal\":-1")]
        [TestCase("\"containersOpened\":0", "\"containersOpened\":2147483648")]
        [TestCase("\"note\":\"Знак\"", "\"note\":false")]
        [TestCase("\"citizenPresets\":[]", "\"citizenPresets\":[null]")]
        [TestCase("\"citizenPaints\":[]", "\"citizenPaints\":[42]")]
        [TestCase("\"favoriteCitizens\":[]", "\"favoriteCitizens\":\"mechanic\"")]
        public void ReviewAndConflictRejectTheSameDamagedProgress(string field, string replacement)
        {
            StringAssert.Contains(field, ConflictBody());
            Assert.IsFalse(CloudProfileResponse.TryReadConflict(ConflictBody().Replace(field, replacement), out _));
            Assert.IsFalse(CloudProfileResponse.TryReadReview(ReviewResponse().Replace(field, replacement), "123456", out _));
        }

        [Test]
        public void OlderCosmeticsRemainOptionalAndNegativeDeltasSurviveReview()
        {
            var json = ReviewResponse().Replace("\"citizenPresets\":[],", "")
                .Replace("\"favoriteCitizens\":[],", "").Replace("\"citizenPaints\":[],", "")
                .Replace("\"metric\":2", "\"metric\":-3");
            Assert.IsTrue(CloudProfileResponse.TryReadReview(json, "123456", out var result));
            Assert.AreEqual(-15, result.history.Single().amount);
            Assert.AreEqual(-3, result.characterProgress.Single().metric);
        }

        static string ConflictBody()
        {
            var profile = new PlayerProfile
            {
                steamId = "123456", wallet = 0, games = 8, wins = 3, earnedTotal = 15,
                cloudRevision = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", cityTeamMigrated = true
            };
            profile.owned.Add("item");
            profile.appliedActions.Add(9007199254740991L);
            profile.history.Add(new WalletEntry { amount = -15, source = "shop", time = "2026-01-02 13:15", note = "Знак" });
            profile.characterProgress.Add(new CharacterProgress { kind = "Foreman", games = 3, wins = 1, metric = 2 });
            return "{\"id\":\"steam:123456\",\"platformUserId\":\"123456\",\"verified\":true," +
                "\"error\":\"profile_conflict\",\"remote\":" + JsonUtility.ToJson(profile) + "}";
        }

        static string ReviewResponse() =>
            ConflictBody().Replace("\"error\":\"profile_conflict\"", "\"action\":\"review\"");

        [Test]
        public void ReviewRequestContainsOnlyAuthenticationAndReadIntent()
        {
            string json = CloudProfiles.ReviewBody("123456", "test-ticket");
            Assert.IsTrue(SocialReportAck.TryReadRoot(json, 1024, out var fields));
            CollectionAssert.AreEquivalent(new[] { "platform", "action", "claimedId", "ticket" }, fields.Keys);
            Assert.AreEqual("review", fields["action"]);
            Assert.AreEqual("steam", fields["platform"]);
            Assert.AreEqual("123456", fields["claimedId"]);
            Assert.AreEqual("test-ticket", fields["ticket"]);
        }

        [TestCase("\"action\":\"review\"", "\"action\":\"report\"")]
        [TestCase("\"action\":\"review\"", "\"error\":\"profile_conflict\"")]
        [TestCase("\"action\":\"review\"", "\"action\":\"review\",\"actions\":[]")]
        [TestCase("\"action\":\"review\"", "\"action\":\"review\",\"acknowledged\":[1]")]
        [TestCase("\"action\":\"review\"", "\"action\":\"review\",\"error\":\"partial\"")]
        [TestCase("\"verified\":true", "\"verified\":false")]
        [TestCase("\"wallet\":0,", "")]
        [TestCase("\"steamId\":\"123456\"", "\"steamId\":\"789456\"")]
        public void ReviewRequiresAnExplicitVerifiedReadAndCompleteProfile(string field, string change)
        {
            string body = ReviewResponse();
            StringAssert.Contains(field, body);
            Assert.IsFalse(CloudProfileResponse.TryReadReview(body.Replace(field, change), "123456", out var remote));
            Assert.IsNull(remote);
        }

        [Test]
        public void ReviewRejectsAnotherOwnerAndSameRevisionWithDifferentProgress()
        {
            string body = ReviewResponse();
            Assert.IsFalse(CloudProfileResponse.TryReadReview(body, "654321", out _));
            Assert.IsFalse(CloudProfileResponse.TryReadConflict(body, out _));
            Assert.IsFalse(CloudProfileResponse.TryRead(body, out _));
            Assert.IsTrue(CloudProfileResponse.TryReadReview(body, "123456", out var cloud));
            var local = new PlayerProfile { steamId = "123456", wallet = 99, pendingCloudRevision = "pending" };
            var review = new CloudProfiles.Review(local, cloud);
            Assert.IsTrue(CloudProfileResponse.TryReadReview(body, "123456", out var latest));
            Assert.AreEqual(CloudProfiles.CheckState.Current, CloudProfiles.CompareReview(review, latest));
            latest.wallet = 15;
            Assert.AreEqual(CloudProfiles.CheckState.Failed, CloudProfiles.CompareReview(review, latest));
            latest.cloudRevision = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
            Assert.AreEqual(CloudProfiles.CheckState.Updated, CloudProfiles.CompareReview(review, latest));
            latest.steamId = "999999";
            Assert.AreEqual(CloudProfiles.CheckState.Failed, CloudProfiles.CompareReview(review, latest));
            Assert.IsTrue(review.Matches());
            Assert.AreEqual(99, local.wallet);
            Assert.AreEqual("pending", local.pendingCloudRevision);
            Assert.AreEqual(0, cloud.wallet);
            local.wallet++;
            Assert.AreEqual(CloudProfiles.CheckState.Updated, CloudProfiles.CompareReview(review, cloud));
        }

        [Test]
        public void ConflictReaderPreservesZeroWalletHistoryAndExactActionIds()
        {
            var json = ConflictBody();
            Assert.IsTrue(CloudProfileResponse.TryReadConflict(json, out var result));
            Assert.AreEqual(0, result.remote.wallet);
            Assert.AreEqual("Знак", result.remote.history[0].note);
            Assert.AreEqual(9007199254740991L, result.remote.appliedActions[0]);
            Assert.AreEqual(2, result.remote.characterProgress[0].metric);
            Assert.IsTrue(CloudProfileResponse.TryReadConflict(json.Replace("\"citizenPresets\":[],", ""), out _));
            Assert.IsFalse(CloudProfileResponse.TryReadConflict(json.PadRight(CloudProfileResponse.MaxCharacters + 1), out _));
        }

        [TestCase("\"wallet\":0,", "")]
        [TestCase("\"wallet\":0", "\"wallet\":\"0\"")]
        [TestCase("\"wallet\":0", "\"wallet\":0,\"wallet\":12")]
        [TestCase("\"games\":8", "\"games\":2")]
        [TestCase("\"verified\":true", "\"verified\":1")]
        [TestCase("\"verified\":true", "\"verified\":false")]
        [TestCase("\"platformUserId\":\"123456\"", "\"platformUserId\":\"123457\"")]
        [TestCase("\"steamId\":\"123456\"", "\"steamId\":\"123457\"")]
        [TestCase("\"error\":\"profile_conflict\"", "\"error\":\"partial\"")]
        [TestCase("\"owned\":[\"item\"]", "\"owned\":[null]")]
        [TestCase("\"amount\":-15", "\"amount\":false")]
        [TestCase("\"amount\":-15,", "")]
        [TestCase("\"metric\":2", "\"metric\":2147483648")]
        [TestCase("\"earnedTotal\":15", "\"futureInventory\":[],\"earnedTotal\":15")]
        [TestCase("[9007199254740991]", "[9007199254740992]")]
        [TestCase("[9007199254740991]", "[12,12]")]
        [TestCase("\"pendingCloudRevision\":\"\"", "\"pendingCloudRevision\":\"unfinished\"")]
        public void InvalidConflictNeverOffersAnIncompleteReplacement(string field, string replacement)
        {
            string body = ConflictBody();
            StringAssert.Contains(field, body);
            Assert.IsFalse(CloudProfileResponse.TryReadConflict(body.Replace(field, replacement), out var result));
            Assert.IsNull(result);
        }

        [Test]
        public void WalletComparisonCountsRepeatedPurchasesAndNeverEditsEitherHistory()
        {
            var a = new PlayerProfile { wallet = 52 };
            var b = new PlayerProfile { wallet = 52 };
            WalletEntry Buy(string note) => new WalletEntry
                { time = "2026-01-02 13:15", source = "shop", amount = -5, note = note };
            a.history.AddRange(new[] { Buy("first"), Buy("first"), Buy("last") });
            b.history.AddRange(new[] { Buy("first"), Buy("other") });
            string before = JsonUtility.ToJson(a) + JsonUtility.ToJson(b);
            var device = CloudProfileReview.WalletOnly(a, b);
            var cloud = CloudProfileReview.WalletOnly(b, a);
            CollectionAssert.AreEqual(new[] { "last", "first" }, device.Select(entry => entry.note));
            CollectionAssert.AreEqual(new[] { "other" }, cloud.Select(entry => entry.note));
            Assert.IsEmpty(CloudProfileReview.WalletOnly(a, a));
            Assert.AreEqual(before, JsonUtility.ToJson(a) + JsonUtility.ToJson(b));
        }

        static string SuccessBody(PlayerProfile profile, string actions, string receipts = "")
        {
            return "{\"id\":\"steam:" + profile.steamId + "\",\"platformUserId\":\"" + profile.steamId +
                "\",\"verified\":true,\"banned\":false,\"banReason\":\"\",\"revision\":\"" +
                profile.pendingCloudRevision + "\",\"repeated\":false,\"unchanged\":false,\"actions\":" +
                actions + receipts + "}";
        }

        [TestCase("\"banned\":false,", "")]
        [TestCase("\"banned\":false", "\"banned\":0")]
        [TestCase("\"verified\":true", "\"verified\":\"true\"")]
        [TestCase("\"repeated\":false", "\"repeated\":null")]
        [TestCase("\"unchanged\":false", "\"unchanged\":1")]
        [TestCase("\"verified\":true", "\"verified\":true,\"error\":\"partial\"")]
        [TestCase("\"actions\":[", "\"actions\":[],\"actions\":[")]
        [TestCase("\"id\":16", "\"id\":9007199254740992")]
        [TestCase("\"id\":16", "\"id\":\"16\"")]
        [TestCase("\"amount\":0", "\"amount\":false")]
        [TestCase("\"amount\":0", "\"amount\":null")]
        [TestCase("\"amount\":0", "\"amount\":0.5")]
        [TestCase("\"amount\":0", "\"amount\":2147483648")]
        [TestCase("\"amount\":0", "\"amount\":\"0\"")]
        [TestCase("\"amount\":0", "\"amount\":1,\"amount\":0")]
        [TestCase(",\"amount\":0", "")]
        [TestCase("\"acknowledged\":[9]", "\"acknowledged\":[9,9]")]
        [TestCase("\"acknowledged\":[9]", "\"acknowledged\":[0]")]
        [TestCase("\"acknowledged\":[9]", "\"acknowledged\":[\"9\"]")]
        public void InvalidWireFieldsCannotBecomeImplicitWalletOrAccountDefaults(string field, string invalid)
        {
            var profile = MakeReview().Local;
            string body = SuccessBody(profile,
                "[{\"id\":15,\"kind\":\"grant_influence\",\"amount\":4},{\"id\":16,\"kind\":\"set_wallet\",\"amount\":0}]",
                ",\"acknowledged\":[9]");
            Assert.IsTrue(CloudProfileResponse.TryRead(body, out _));
            StringAssert.Contains(field, body);
            Assert.IsFalse(CloudProfileResponse.TryRead(body.Replace(field, invalid), out var response));
            Assert.IsNull(response);
        }

        [Test]
        public void ExplicitZeroCommitsOnceAndPreservesNullableItemAndMessageFields()
        {
            var profile = MakeReview().Local;
            profile.appliedActions.Add(9);
            string body = SuccessBody(profile,
                "[{\"id\":10,\"kind\":\"set_wallet\",\"amount\":0,\"item\":null,\"note\":null}," +
                "{\"id\":11,\"kind\":\"grant_item\",\"amount\":null,\"item\":\"gear/satchel\",\"note\":null}," +
                "{\"id\":12,\"kind\":\"message\",\"amount\":null,\"item\":null,\"note\":\"A \\\"gift\\\"\"}]",
                ",\"acknowledged\":[9]");
            Assert.IsTrue(CloudProfileResponse.TryRead(body, out var response));
            int writes = 0;
            var messages = new List<string>();
            CloudProfileDelivery.Result Deliver() => CloudProfileDelivery.Commit(profile, response, profile.steamId,
                response.revision, new long[] { 9 }, () => { writes++; return true; }, messages);
            Assert.AreEqual(CloudProfileDelivery.Result.FollowUp, Deliver());
            Assert.AreEqual(CloudProfileDelivery.Result.Invalid, Deliver());
            Assert.AreEqual(1, writes);
            Assert.AreEqual(0, profile.wallet);
            Assert.AreEqual(-22, profile.history.Single().amount);
            Assert.IsFalse(profile.cloudBanned);
            CollectionAssert.Contains(profile.owned, "gear/satchel");
            CollectionAssert.AreEqual(new long[] { 10, 11, 12 }, profile.appliedActions);
            Assert.AreEqual("A \"gift\"", messages.Last());
        }

        [TestCase("")]
        [TestCase(",\"acknowledged\":null")]
        [TestCase(",\"acknowledged\":[]")]
        public void LegacyWireRepliesNeverInferReceiptDelivery(string acknowledgement)
        {
            var profile = MakeReview().Local;
            profile.appliedActions.Add(7);
            Assert.IsTrue(CloudProfileResponse.TryRead(SuccessBody(profile, "[]", acknowledgement), out var response));
            Assert.AreEqual(CloudProfileDelivery.Result.Saved, CloudProfileDelivery.Commit(
                profile, response, profile.steamId, response.revision, new long[] { 7 }, () => true, new List<string>()));
            CollectionAssert.AreEqual(new long[] { 7 }, profile.appliedActions);
        }

        [Test]
        public void ResponseLimitsMatchTheReceiptBatchAndRejectOversizedBodies()
        {
            var profile = MakeReview().Local;
            string Body(int count) => SuccessBody(profile, "[]",
                ",\"acknowledged\":[" + string.Join(",", Enumerable.Range(1, count)) + "]");
            Assert.IsTrue(CloudProfileResponse.TryRead(Body(CloudActionReceipts.BatchSize), out var response));
            Assert.AreEqual(CloudActionReceipts.BatchSize, response.acknowledged.Length);
            Assert.IsFalse(CloudProfileResponse.TryRead(Body(CloudActionReceipts.BatchSize + 1), out _));
            Assert.IsFalse(CloudProfileResponse.TryRead(Body(1).PadRight(CloudProfileResponse.MaxCharacters + 1), out _));
        }

        [TestCase("invalid-id")]
        [TestCase("duplicate")]
        [TestCase("null-entry")]
        [TestCase("missing")]
        [TestCase("unsupported")]
        [TestCase("empty-item")]
        [TestCase("wrong-player")]
        [TestCase("wrong-record")]
        [TestCase("wrong-revision")]
        [TestCase("same-base")]
        [TestCase("missing-base")]
        [TestCase("conflicting-flags")]
        [TestCase("stale")]
        [TestCase("error")]
        [TestCase("overflow")]
        [TestCase("earnings")]
        public void InvalidDeliveryDoesNotAdvanceTheRevisionOrApplyEarlierActions(string problem)
        {
            var profile = MakeReview().Local;
            profile.appliedActions.Add(4);
            var first = new CloudProfiles.AdminAction { id = 5, kind = "grant_influence", amount = 25 };
            var last = new CloudProfiles.AdminAction { id = 6, kind = "grant_item", item = "gear/camera" };
            var reply = Reply(profile, first, last);
            reply.acknowledged = new long[] { 4 };
            string revision = reply.revision;
            switch (problem)
            {
                case "invalid-id": last.id = 0; break;
                case "duplicate": last.id = first.id; break;
                case "null-entry": reply.actions[1] = null; break;
                case "missing": reply.actions = null; break;
                case "unsupported": last.kind = "not_supported"; break;
                case "empty-item": last.item = " "; break;
                case "wrong-player": reply.platformUserId = "456"; break;
                case "wrong-record": reply.id = "steam:456"; break;
                case "same-base": profile.cloudRevision = revision; break;
                case "missing-base": reply.unchanged = true; break;
                case "conflicting-flags":
                    profile.cloudRevision = Guid.NewGuid().ToString("N");
                    reply.unchanged = reply.repeated = true;
                    break;
                case "wrong-revision": reply.revision = Guid.NewGuid().ToString("N"); break;
                case "stale": profile.pendingCloudRevision = Guid.NewGuid().ToString("N"); break;
                case "error": reply.error = "rejected"; break;
                case "overflow": profile.wallet = int.MaxValue; break;
                case "earnings": profile.earnedTotal = int.MaxValue; break;
            }
            string original = JsonUtility.ToJson(profile);
            int writes = 0;
            var messages = new List<string>();
            var result = CloudProfileDelivery.Commit(profile, reply, profile.steamId, revision,
                new long[] { 4 }, () => { writes++; return true; }, messages);
            Assert.AreEqual(CloudProfileDelivery.Result.Invalid, result);
            Assert.AreEqual(0, writes);
            Assert.AreEqual(original, JsonUtility.ToJson(profile));
            Assert.IsEmpty(messages);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FailedWalletAndInventoryWriteRollsBackAllFieldsAndRetryAppliesOnce(bool throws)
        {
            var profile = MakeReview().Local;
            profile.cloudRevision = Guid.NewGuid().ToString("N");
            profile.appliedActions.Add(7);
            profile.frame = "gear/camera";
            for (int i = 0; i < 400; i++) profile.history.Add(new WalletEntry { amount = i });
            var history = profile.history;
            var owned = profile.owned;
            var receipts = profile.appliedActions;
            string original = JsonUtility.ToJson(profile);
            var reply = Reply(profile,
                new CloudProfiles.AdminAction { id = 8, kind = "grant_influence", amount = 10 },
                new CloudProfiles.AdminAction { id = 9, kind = "revoke_item", item = "gear/camera" },
                new CloudProfiles.AdminAction { id = 10, kind = "grant_item", item = "gear/satchel" },
                new CloudProfiles.AdminAction { id = 11, kind = "message", note = "Receipt" });
            reply.acknowledged = new long[] { 7 };
            var messages = new List<string> { "Existing" };
            var sent = new long[] { 7 };
            string staged = null;
            bool FailSave()
            {
                staged = JsonUtility.ToJson(profile);
                if (throws) throw new IOException();
                return false;
            }
            var result = CloudProfileDelivery.Commit(profile, reply, profile.steamId, reply.revision, sent, FailSave, messages);
            Assert.AreEqual(CloudProfileDelivery.Result.StorageFailed, result);
            Assert.AreEqual(original, JsonUtility.ToJson(profile));
            Assert.AreSame(history, profile.history);
            Assert.AreSame(owned, profile.owned);
            Assert.AreSame(receipts, profile.appliedActions);
            CollectionAssert.AreEqual(new[] { "Existing" }, messages);
            Assert.AreEqual(32, JsonUtility.FromJson<PlayerProfile>(staged).wallet);
            reply.repeated = true;
            result = CloudProfileDelivery.Commit(profile, reply, profile.steamId, reply.revision, sent, () => true, messages);
            Assert.AreEqual(CloudProfileDelivery.Result.FollowUp, result);
            Assert.AreEqual(32, profile.wallet);
            Assert.AreEqual(10, profile.earnedTotal);
            Assert.AreEqual(400, profile.history.Count);
            Assert.AreEqual(1, profile.history[0].amount);
            Assert.IsEmpty(profile.frame);
            Assert.IsFalse(profile.cloudBanned);
            CollectionAssert.Contains(profile.owned, "gear/satchel");
            CollectionAssert.DoesNotContain(profile.owned, "gear/camera");
            CollectionAssert.AreEqual(new long[] { 8, 9, 10, 11 }, profile.appliedActions);
            Assert.AreEqual("Receipt", messages.Last());
            Assert.AreEqual(4, messages.Count);

            // The server can return an outstanding action after a lost acknowledgement.
            reply.repeated = false;
            profile.pendingCloudRevision = reply.revision = Guid.NewGuid().ToString("N");
            reply.acknowledged = profile.appliedActions.ToArray();
            result = CloudProfileDelivery.Commit(profile, reply, profile.steamId, reply.revision,
                reply.acknowledged, () => true, messages);
            Assert.AreEqual(CloudProfileDelivery.Result.Saved, result);
            Assert.AreEqual(32, profile.wallet);
            Assert.AreEqual(4, messages.Count);
            CollectionAssert.AreEqual(reply.acknowledged, profile.appliedActions);
        }

        [TestCase("grant_influence", 28)]
        [TestCase("set_wallet", 6)]
        [TestCase("grant_item", 22)]
        [TestCase("revoke_item", 22)]
        [TestCase("message", 22)]
        public void RestoredReceiptSurvivesFailedConfirmationWithoutReapplying(string kind, int expectedWallet)
        {
            var profile = MakeReview().Local;
            var action = new CloudProfiles.AdminAction
            {
                id = 81, kind = kind, amount = 6, note = "Receipt test",
                item = kind == "revoke_item" ? "gear/camera" : "gear/satchel"
            };
            var messages = new List<string>();
            var first = Reply(profile, action);
            first.acknowledged = Array.Empty<long>();
            Assert.AreEqual(CloudProfileDelivery.Result.FollowUp,
                CloudProfileDelivery.Commit(profile, first, profile.steamId, first.revision,
                    Array.Empty<long>(), () => true, messages));
            Assert.AreEqual(expectedWallet, profile.wallet);
            if (kind == "grant_item") CollectionAssert.Contains(profile.owned, action.item);
            if (kind == "revoke_item") CollectionAssert.DoesNotContain(profile.owned, action.item);
            var historyCount = profile.history.Count;
            var messageCount = messages.Count;
            var inventory = profile.owned.ToArray();

            // The restored server still has the action in its pending queue.
            profile = JsonUtility.FromJson<PlayerProfile>(JsonUtility.ToJson(profile));
            var sent = new long[] { 81 };
            profile.pendingCloudRevision = Guid.NewGuid().ToString("N");
            var pending = Reply(profile, action);
            pending.acknowledged = Array.Empty<long>();
            Assert.AreEqual(CloudProfileDelivery.Result.Saved,
                CloudProfileDelivery.Commit(profile, pending, profile.steamId, pending.revision,
                    sent, () => true, messages));
            CollectionAssert.AreEqual(sent, profile.appliedActions);

            profile.pendingCloudRevision = Guid.NewGuid().ToString("N");
            var confirmed = Reply(profile);
            confirmed.acknowledged = sent;
            Assert.AreEqual(CloudProfileDelivery.Result.StorageFailed,
                CloudProfileDelivery.Commit(profile, confirmed, profile.steamId, confirmed.revision,
                    sent, () => false, messages));
            CollectionAssert.AreEqual(sent, profile.appliedActions);
            Assert.AreEqual(CloudProfileDelivery.Result.Saved,
                CloudProfileDelivery.Commit(profile, confirmed, profile.steamId, confirmed.revision,
                    sent, () => true, messages));
            Assert.IsEmpty(profile.appliedActions);
            Assert.AreEqual(expectedWallet, profile.wallet);
            Assert.AreEqual(historyCount, profile.history.Count);
            Assert.AreEqual(messageCount, messages.Count);
            CollectionAssert.AreEqual(inventory, profile.owned);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ChoicesKeepOnlyTheReviewedReceiptsAndNeverCombineGrants(bool useCloud)
        {
            var original = MakeReview();
            original.Local.appliedActions.AddRange(new long[] { 47, 53 });
            original.Cloud.appliedActions.AddRange(new long[] { 47, 62 });
            var review = new CloudProfiles.Review(original.Local, original.Cloud);
            Assert.AreEqual(1, CloudProfileReview.UniqueReceipts(review.DevicePreview, review.CloudPreview));
            Assert.AreEqual(1, CloudProfileReview.UniqueReceipts(review.CloudPreview, review.DevicePreview));
            PlayerProfile chosen = null;
            var result = CloudProfiles.ApplyReviewed(review, useCloud, () => true,
                _ => { }, selected => { chosen = selected; return true; });
            Assert.AreEqual(CloudProfiles.ChoiceResult.Saved, result);
            CollectionAssert.AreEqual(useCloud ? new long[] { 47, 62 } : new long[] { 47, 53 }, chosen.appliedActions);
            Assert.AreEqual(useCloud ? 60 : 22, chosen.wallet);
            Assert.IsTrue(review.Matches());
        }

        [Test]
        public void ReceiptOrderAndInvalidLocalDuplicatesDoNotProduceExtraWarnings()
        {
            var review = MakeReview();
            review.Local.appliedActions.AddRange(new long[] { 41, 42, 42, -1, 0 });
            review.Cloud.appliedActions.AddRange(new long[] { 42, 41 });
            Assert.Zero(CloudProfileReview.UniqueReceipts(review.Local, review.Cloud));
            Assert.Zero(CloudProfileReview.UniqueReceipts(review.Cloud, review.Local));
            review.Cloud.appliedActions.Clear();
            Assert.AreEqual(2, CloudProfileReview.UniqueReceipts(review.Local, review.Cloud));
        }

        [Test]
        public void NoChangeReceiptKeepsBaseAndEditsMadeDuringTheRequest()
        {
            var profile = MakeReview().Local;
            string baseline = profile.cloudRevision = Guid.NewGuid().ToString("N");
            var reply = Reply(profile);
            reply.unchanged = true;
            profile.wallet++;
            profile.appliedActions.AddRange(new long[] { 41, 42 });
            reply.acknowledged = new long[] { 41, 42 };
            var result = CloudProfileDelivery.Commit(profile, reply, profile.steamId, reply.revision,
                new long[] { 41 }, () => true, new List<string>());
            Assert.AreEqual(CloudProfileDelivery.Result.FollowUp, result);
            Assert.AreEqual(baseline, profile.cloudRevision);
            Assert.IsEmpty(profile.pendingCloudRevision);
            Assert.AreEqual(23, profile.wallet);
            CollectionAssert.AreEqual(new long[] { 42 }, profile.appliedActions);
        }

        [Test]
        public void DebitAndWalletHistoryReflectTheAmountActuallyRemoved()
        {
            var profile = MakeReview().Local;
            var reply = Reply(profile,
                new CloudProfiles.AdminAction { id = 5, kind = "grant_influence", amount = -100 },
                new CloudProfiles.AdminAction { id = 6, kind = "set_wallet", amount = 12 });
            var result = CloudProfileDelivery.Commit(profile, reply, profile.steamId, reply.revision,
                Array.Empty<long>(), () => true, new List<string>());
            Assert.AreEqual(CloudProfileDelivery.Result.FollowUp, result);
            Assert.AreEqual(12, profile.wallet);
            CollectionAssert.AreEqual(new[] { -22, 12 }, profile.history.Select(e => e.amount));
        }

        [Test]
        public void MissingHttpCompletionDoesNotBlockLaterSyncOrAcceptStaleReplies()
        {
            var schedule = new CloudProfileSyncSchedule();
            Assert.IsTrue(schedule.TryBegin(0, out var first));
            Assert.AreEqual(15, schedule.SecondsLeft(0));
            Assert.IsTrue(schedule.BeginHttp(first, 14));
            Assert.IsFalse(schedule.TicketExpired(20));
            Assert.AreEqual(1, schedule.SecondsLeft(38.1f));
            Assert.IsFalse(schedule.HttpExpired(38.99f));
            Assert.IsTrue(schedule.HttpExpired(39));
            Assert.IsTrue(schedule.Fail(first, 39));
            Assert.IsFalse(schedule.TryBegin(53, out _));
            Assert.IsTrue(schedule.TryBegin(54, out var second));
            Assert.IsFalse(schedule.Complete(first, 55));
            Assert.IsFalse(schedule.HttpExpired(55));
            Assert.IsTrue(schedule.IsCurrent(second));
            Assert.IsFalse(schedule.BeginHttp(second, 69));
            schedule.Reset(70);
            Assert.AreEqual(0, schedule.SecondsLeft(70));
            Assert.IsFalse(schedule.Fail(second, 80));
        }

        static CloudProfiles.Review MakeReview()
        {
            var local = new PlayerProfile
            {
                steamId = "123456", name = "Device", wallet = 22, games = 8, wins = 3,
                cityTeamMigrated = true, campaignId = Guid.NewGuid().ToString("N"),
                pendingCloudRevision = Guid.NewGuid().ToString("N"), modeLessons = 3, modeTraining = 1,
                customNickname = true, cloudBanned = true, cloudBanReason = "local",
                owned = new List<string> { "citizen/mechanic", "gear/camera" }
            };
            var cloud = new PlayerProfile
            {
                steamId = local.steamId, name = "Remote", wallet = 60, games = 11, wins = 2,
                cloudRevision = Guid.NewGuid().ToString("N"), cityTeamMigrated = true,
                modeLessons = 12, modeTraining = 2, pixelCitizen = "dispatcher",
                owned = new List<string> { "citizen/dispatcher", "gear/satchel" }
            };
            return new CloudProfiles.Review(local, cloud);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SelectionPersistsExactlyOneReviewedVersionAfterBackup(bool useCloud)
        {
            var review = MakeReview();
            var book = new ProfileBook();
            book.profiles.Add(review.Local);
            string backup = null;
            bool saved = false;
            var expected = useCloud ? review.CloudPreview : review.DevicePreview;
            var result = CloudProfiles.ApplyReviewed(review, useCloud, () => true,
                json => backup = json, chosen => CloudProfiles.CommitChoice(book, review.Local, chosen, () =>
                {
                    saved = backup != null && book.profiles[0] == chosen;
                    return true;
                }));
            Assert.IsTrue(saved);
            Assert.AreEqual(CloudProfiles.ChoiceResult.Saved, result);
            StringAssert.Contains(JsonUtility.ToJson(review.Local), backup);
            StringAssert.Contains(JsonUtility.ToJson(review.Cloud), backup);
            var active = book.profiles.Single();
            Assert.AreEqual(JsonUtility.ToJson(expected), JsonUtility.ToJson(active));
            Assert.AreEqual(useCloud ? 60 : 22, active.wallet);
            Assert.AreEqual(useCloud ? 15 : 3, active.modeLessons);
            Assert.AreEqual(useCloud ? 3 : 1, active.modeTraining);
            Assert.AreEqual(review.Local.campaignId, active.campaignId);
            Assert.AreEqual("Device", active.name);
            Assert.IsTrue(active.customNickname && active.cloudBanned);
            Assert.AreEqual("local", active.cloudBanReason);
            Assert.AreEqual(review.Cloud.cloudRevision, active.cloudRevision);
            Assert.IsEmpty(active.pendingCloudRevision);
            CollectionAssert.AreEquivalent(useCloud ? review.Cloud.owned : review.Local.owned, active.owned);
            Assert.IsTrue(review.Matches());
        }

        [TestCase("local")]
        [TestCase("remote")]
        [TestCase("revision")]
        [TestCase("account")]
        public void ChangedReviewCannotBeCommitted(string changed)
        {
            var review = MakeReview();
            bool owner = true;
            if (changed == "local") review.Local.owned[0] = "citizen/artist";
            if (changed == "remote") review.Cloud.owned[0] = "citizen/artist";
            if (changed == "revision") review.Cloud.cloudRevision = Guid.NewGuid().ToString("N");
            int backups = 0, writes = 0;
            var result = CloudProfiles.ApplyReviewed(review, true, () => owner,
                json => { backups++; owner = false; }, chosen => { writes++; return true; });
            Assert.AreEqual(CloudProfiles.ChoiceResult.Changed, result);
            Assert.AreEqual(changed == "account" ? 1 : 0, backups);
            Assert.AreEqual(0, writes);
        }

        [Test]
        public void BackupFailureAndWriteFailureRemainDistinctAndRetryable()
        {
            var review = MakeReview();
            var book = new ProfileBook();
            book.profiles.Add(review.Local);
            int writes = 0;
            bool Commit(PlayerProfile chosen)
            {
                writes++;
                return CloudProfiles.CommitChoice(book, review.Local, chosen, () => writes > 1);
            }
            Assert.AreEqual(CloudProfiles.ChoiceResult.BackupFailed,
                CloudProfiles.ApplyReviewed(review, true, () => true, json => throw new IOException(), Commit));
            Assert.AreEqual(0, writes);
            Assert.AreEqual(CloudProfiles.ChoiceResult.SaveFailed,
                CloudProfiles.ApplyReviewed(review, true, () => true, json => { }, Commit));
            Assert.AreSame(review.Local, book.profiles[0]);
            Assert.AreEqual(CloudProfiles.ChoiceResult.Saved,
                CloudProfiles.ApplyReviewed(review, true, () => true, json => { }, Commit));
            Assert.AreEqual(60, book.profiles[0].wallet);
        }

        [TestCase("truncated")]
        [TestCase("different")]
        [TestCase("larger")]
        [TestCase("missing")]
        [TestCase("valid")]
        public void ProfileChoiceRequiresAnExactReadableBackup(string scenario)
        {
            string root = Path.Combine(Path.GetTempPath(), "cityhighways-choice-" + Guid.NewGuid().ToString("N"));
            string folder = Path.Combine(root, "profile-backups");
            string path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".json");
            Directory.CreateDirectory(folder);
            var versions = MakeReview();
            versions.Local.name = "Мостовик";
            var review = new CloudProfiles.Review(versions.Local, versions.Cloud);
            int commits = 0;
            try
            {
                var result = CloudProfiles.ApplyReviewed(review, true, () => true, json =>
                {
                    if (scenario == "valid") ReplayStorageIO.WriteAtomic(path, json);
                    else
                    {
                        if (scenario == "truncated") File.WriteAllText(path, json.Substring(0, json.Length - 1));
                        if (scenario == "different") File.WriteAllText(path, json.Replace("123456", "654321"));
                        if (scenario == "larger") File.WriteAllText(path, json + " ");
                        ReplayStorageIO.VerifyProfileBackup(path, json);
                    }
                }, selected => { commits++; return true; });
                bool valid = scenario == "valid";
                Assert.AreEqual(valid ? CloudProfiles.ChoiceResult.Saved : CloudProfiles.ChoiceResult.BackupFailed, result);
                Assert.AreEqual(valid ? 1 : 0, commits);
                if (valid)
                {
                    string json = File.ReadAllText(path);
                    StringAssert.Contains(JsonUtility.ToJson(review.Local), json);
                    StringAssert.Contains(JsonUtility.ToJson(review.Cloud), json);
                }
                Assert.IsTrue(review.Matches());
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                Directory.Delete(folder);
                Directory.Delete(root);
            }
        }

        [TestCase(GameMode.Magnate)]
        [TestCase(GameMode.Classic)]
        [TestCase(GameMode.Coop)]
        public void TrainingComparisonUsesActualOutcomesAndIndependentTasks(GameMode mode)
        {
            var device = new PlayerProfile();
            var cloud = new PlayerProfile();
            Assert.IsTrue(ModeAccess.Solve(device, mode, 0));
            Assert.IsTrue(ModeAccess.Solve(cloud, mode, 1));
            Assert.AreEqual(1, CloudProfileReview.MissingSteps(device, cloud).Count);
            Assert.AreEqual(1, CloudProfileReview.MissingSteps(cloud, device).Count);
            Assert.AreNotEqual(CloudProfileReview.MissingSteps(device, cloud)[0],
                CloudProfileReview.MissingSteps(cloud, device)[0]);
            var review = new CloudProfiles.Review(device, cloud);
            Assert.IsTrue(ModeAccess.Ready(review.CloudPreview, mode));
            Assert.IsFalse(ModeAccess.Open(review.CloudPreview, mode));
            Assert.IsEmpty(CloudProfileReview.MissingSteps(review.DevicePreview, review.CloudPreview));
            Assert.AreEqual(1, CloudProfileReview.MissingSteps(review.CloudPreview, review.DevicePreview).Count);
            Assert.IsTrue(ModeAccess.Solve(cloud, mode, 0));
            Assert.IsTrue(ModeAccess.Finish(cloud, mode, true));
            review = new CloudProfiles.Review(device, cloud);
            var missing = CloudProfileReview.MissingSteps(review.CloudPreview, review.DevicePreview);
            Assert.AreEqual(1, missing.Count);
            StringAssert.Contains(ModeTabs.Title(mode), missing[0]);
            Assert.IsEmpty(CloudProfileReview.MissingSteps(review.DevicePreview, review.CloudPreview));
        }

        [TestCase("ru")]
        [TestCase("en")]
        public void MasteryComparisonFindsDifferentGoalsWithEqualCountsAndNeverWritesToPreviews(string language)
        {
            string original = LocalizationService.Language;
            try
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                var left = new PlayerProfile();
                var right = new PlayerProfile();
                left.masteryDone.AddRange(new[] { "Foreman.1", "Foreman.1", "<b>private</b>" });
                right.masteryDone.AddRange(new[] { "Bridger.1", "hidden" });
                right.characterProgress.Add(new CharacterProgress { kind = "Lucky", games = 2, metric = 3 });
                string before = JsonUtility.ToJson(left) + JsonUtility.ToJson(right);
                var labels = CloudProfileReview.Exclusive(left, right, 4);
                Assert.AreEqual(2, labels.Count);
                StringAssert.Contains(CharacterLocalization.Title(Core.CharacterKind.Foreman), labels[0]);
                StringAssert.DoesNotContain("private", string.Join(" ", labels));
                StringAssert.DoesNotContain("hidden", string.Join(" ", CloudProfileReview.Exclusive(right, left, 4)));
                Assert.IsTrue(CloudProfileReview.RoleDiffers(left, right, Core.CharacterKind.Foreman));
                Assert.IsTrue(CloudProfileReview.RoleDiffers(left, right, Core.CharacterKind.Lucky));
                Assert.IsFalse(CloudProfileReview.RoleDiffers(left, right, Core.CharacterKind.Insurer));
                Assert.AreEqual(before, JsonUtility.ToJson(left) + JsonUtility.ToJson(right));
            }
            finally { LocalizationService.SetLanguage(original, savePreference: false); }
        }

        [Test]
        public void EqualInventorySizesStillRevealDifferentUnlocksWithoutRawIdentifiers()
        {
            var review = MakeReview();
            var device = review.DevicePreview;
            var cloud = review.CloudPreview;
            Assert.AreEqual(1, CloudProfileReview.Exclusive(device, cloud, 1).Count);
            Assert.AreEqual(1, CloudProfileReview.Exclusive(cloud, device, 1).Count);
            Assert.AreEqual(1, CloudProfileReview.Exclusive(cloud, device, 2).Count);
            device.owned.Add("gear/camera");
            device.owned.Add("<size=300>PRIVATE");
            var items = CloudProfileReview.Exclusive(device, cloud, 2);
            Assert.AreEqual(2, items.Count);
            StringAssert.DoesNotContain("PRIVATE", string.Join(" ", items));
            Assert.IsTrue(review.Matches());
            Assert.AreEqual(2, review.Prepare(false).owned.Count);
        }

        [Test]
        public void StatusRemainsPendingUntilLastQueuedChangeIsSent()
        {
            var schedule = new CloudProfileSyncSchedule();
            schedule.Reset(0);
            Assert.IsTrue(schedule.TryBegin(1, out int first));
            Assert.IsTrue(schedule.BeginHttp(first));
            schedule.MarkDirty(2);
            Assert.IsTrue(schedule.Complete(first, 3));
            Assert.IsTrue(schedule.Pending);
            Assert.IsTrue(schedule.TryBegin(10, out int second));
            Assert.IsTrue(schedule.Fail(second, 11));
            Assert.AreEqual(1, schedule.RetrySeconds(25.5f));
            Assert.AreEqual(0, schedule.RetrySeconds(26));
            Assert.IsTrue(schedule.TryBegin(26, out int retry));
            Assert.IsTrue(schedule.BeginHttp(retry));
            Assert.IsTrue(schedule.Complete(retry, 27));
            Assert.IsFalse(schedule.Pending);
        }

        [Test]
        public void FailedConflictSaveRestoresOriginalProfileAndLeavesOtherSlotsAlone()
        {
            var book = new ProfileBook();
            var other = new PlayerProfile();
            var local = new PlayerProfile { steamId = "123456", wallet = 22 };
            var cloud = new PlayerProfile { steamId = local.steamId, wallet = 60 };
            book.profiles.Add(other);
            book.profiles.Add(local);
            Assert.IsFalse(CloudProfiles.CommitChoice(book, local, cloud, () => false));
            Assert.AreSame(local, book.profiles[1]);
            Assert.Throws<IOException>(() => CloudProfiles.CommitChoice(book, local, cloud, () => throw new IOException()));
            Assert.AreSame(local, book.profiles[1]);
            Assert.IsTrue(CloudProfiles.CommitChoice(book, local, cloud, () => true));
            Assert.AreSame(cloud, book.profiles[1]);
            Assert.AreSame(other, book.profiles[0]);
            Assert.IsFalse(CloudProfiles.CommitChoice(book, local, cloud, () => true));
        }

        [Test]
        public void ConflictSnapshotRequiresSameOwnerAndCommittedRevision()
        {
            var profile = new PlayerProfile { steamId = "123456", cloudRevision = Guid.NewGuid().ToString("N") };
            Assert.IsTrue(CloudProfiles.ValidSnapshot(profile, "123456"));
            Assert.IsFalse(CloudProfiles.ValidSnapshot(profile, "123457"));
            profile.pendingCloudRevision = "pending";
            Assert.IsFalse(CloudProfiles.ValidSnapshot(profile, "123456"));
            profile.pendingCloudRevision = "";
            profile.cloudRevision = "";
            Assert.IsFalse(CloudProfiles.ValidSnapshot(profile, "123456"));
        }

        [Test]
        public void ConflictSnapshotRejectsImpossibleCountersAndMissingInventory()
        {
            var profile = new PlayerProfile { steamId = "123456", cloudRevision = Guid.NewGuid().ToString("N"), wins = 3, games = 2 };
            Assert.IsFalse(CloudProfiles.ValidSnapshot(profile, "123456"));
            profile.games = 3;
            profile.owned = null;
            Assert.IsFalse(CloudProfiles.ValidSnapshot(profile, "123456"));
        }

        [Test]
        public void LostResponseOrLegacyServerRetainsReceipts()
        {
            var pending = new List<long> { 7, 9 };
            var sent = CloudActionReceipts.Batch(pending);
            Assert.IsFalse(CloudActionReceipts.Confirm(pending, sent, null, Array.Empty<long>()));
            Assert.IsFalse(CloudActionReceipts.Confirm(pending, sent, Array.Empty<long>(), Array.Empty<long>()));
            CollectionAssert.AreEqual(sent, CloudActionReceipts.Batch(pending));
            Assert.IsTrue(CloudActionReceipts.Confirm(pending, sent, sent, Array.Empty<long>()));
            Assert.IsFalse(CloudActionReceipts.Confirm(pending, sent, sent, Array.Empty<long>()));
            Assert.IsEmpty(pending);
        }

        [Test]
        public void OnlySentAndAcknowledgedReceiptsCanBeCleared()
        {
            var pending = new List<long> { 1, 2, 3 };
            var sent = CloudActionReceipts.Batch(pending);
            pending.Add(4);
            Assert.IsTrue(CloudActionReceipts.Confirm(pending, sent, new long[] { 1, 2, 4, 99 }, new long[] { 2 }));
            CollectionAssert.AreEqual(new long[] { 2, 3, 4 }, pending);
        }

        [Test]
        public void ReceiptBacklogDrainsInBoundedBatches()
        {
            var pending = Enumerable.Range(1, 503).Select(i => (long)i).ToList();
            var sent = CloudActionReceipts.Batch(pending);
            Assert.AreEqual(500, sent.Length);
            Assert.IsTrue(CloudActionReceipts.Confirm(pending, sent, sent, Array.Empty<long>()));
            CollectionAssert.AreEqual(new long[] { 501, 502, 503 }, CloudActionReceipts.Batch(pending));
        }

        [Test]
        public void BatchSkipsInvalidAndRepeatedIdentifiers()
        {
            CollectionAssert.AreEqual(new long[] { 8, 3 },
                CloudActionReceipts.Batch(new List<long> { 0, 8, -1, 8, 3 }));
            Assert.IsEmpty(CloudActionReceipts.Batch(null));
        }

        [Test]
        public void TicketTimeoutRejectsLateCallbackEvenWithinSameAccount()
        {
            var schedule = new CloudProfileSyncSchedule();
            schedule.Reset(0);
            Assert.IsTrue(schedule.TryBegin(1, out int first));
            Assert.IsFalse(schedule.TicketExpired(15.99f));
            Assert.IsTrue(schedule.TicketExpired(16));
            Assert.IsTrue(schedule.Fail(first, 16));
            Assert.IsFalse(schedule.BeginHttp(first));
            Assert.IsFalse(schedule.TryBegin(30, out _));
            Assert.IsTrue(schedule.TryBegin(31, out int next));
            Assert.IsFalse(schedule.IsCurrent(first));
            Assert.IsFalse(schedule.Complete(first, 31));
            Assert.IsTrue(schedule.IsCurrent(next));
        }

        [Test]
        public void HttpPhaseIsNotExpiredByTicketDeadline()
        {
            var schedule = new CloudProfileSyncSchedule();
            Assert.IsTrue(schedule.TryBegin(0, out int token));
            Assert.IsTrue(schedule.BeginHttp(token));
            Assert.IsFalse(schedule.BeginHttp(token));
            Assert.IsFalse(schedule.TicketExpired(30));
            Assert.IsFalse(schedule.TryBegin(30, out _));
            Assert.IsTrue(schedule.Complete(token, 30));
            Assert.IsFalse(schedule.Due(329));
            Assert.IsTrue(schedule.Due(330));
        }

        [Test]
        public void FailuresBackOffAndDirtySavesCannotBypassRetry()
        {
            var schedule = new CloudProfileSyncSchedule();
            float now = 0;
            foreach (float delay in new[] { 15f, 30f, 60f, 120f, 240f, 300f, 300f })
            {
                Assert.IsTrue(schedule.TryBegin(now, out int token));
                Assert.IsTrue(schedule.Fail(token, now));
                schedule.MarkDirty(now, 1);
                Assert.IsFalse(schedule.Due(now + delay - 0.01f));
                Assert.IsFalse(schedule.TryBegin(now + delay - 0.01f, out _));
                now += delay;
                Assert.IsTrue(schedule.Due(now));
            }
            Assert.IsTrue(schedule.TryBegin(now, out int success));
            Assert.IsTrue(schedule.Complete(success, now));
            Assert.IsTrue(schedule.TryBegin(now, out int retry));
            schedule.Fail(retry, now);
            Assert.IsTrue(schedule.Due(now + 15));
        }

        [Test]
        public void PauseAndReconnectKeepTheLocalRewardUntilTheServerConfirmsIt()
        {
            var profile = MakeReview().Local;
            var reward = new CloudProfiles.AdminAction { id = 19, kind = "grant_influence", amount = 5 };
            var initial = Reply(profile, reward);
            var messages = new List<string>();
            Assert.AreEqual(CloudProfileDelivery.Result.FollowUp,
                CloudProfileDelivery.Commit(profile, initial, profile.steamId, initial.revision,
                    Array.Empty<long>(), () => true, messages));
            profile.pendingCloudRevision = Guid.NewGuid().ToString("N");
            var schedule = new CloudProfileSyncSchedule();
            Assert.IsTrue(schedule.TryBegin(0, out int first));
            Assert.IsTrue(schedule.Fail(first, 1));
            profile.games++;
            schedule.MarkDirty(2, 1);
            Assert.IsFalse(schedule.TryBegin(15, out _));

            profile = JsonUtility.FromJson<PlayerProfile>(JsonUtility.ToJson(profile));
            Assert.IsTrue(schedule.TryBegin(16, out int retry));
            var sent = CloudActionReceipts.Batch(profile.appliedActions);
            CollectionAssert.AreEqual(new long[] { 19 }, sent);
            var response = Reply(profile);
            response.acknowledged = sent;
            Assert.AreEqual(CloudProfileDelivery.Result.Saved,
                CloudProfileDelivery.Commit(profile, response, profile.steamId, response.revision,
                    sent, () => true, messages));
            Assert.IsTrue(schedule.Complete(retry, 17));
            Assert.AreEqual(27, profile.wallet);
            Assert.AreEqual(9, profile.games);
            Assert.IsEmpty(profile.appliedActions);
            Assert.AreEqual(1, messages.Count);
        }

        [Test]
        public void ChangesDuringFlightAreNotLost()
        {
            var schedule = new CloudProfileSyncSchedule();
            Assert.IsTrue(schedule.TryBegin(0, out int token));
            schedule.MarkDirty(2);
            schedule.MarkDirty(3);
            schedule.Complete(token, 4);
            Assert.IsFalse(schedule.Due(9.99f));
            Assert.IsTrue(schedule.Due(10));
        }

        [Test]
        public void AdminReceiptSchedulesPromptFollowUp()
        {
            var schedule = new CloudProfileSyncSchedule();
            schedule.TryBegin(0, out int token);
            schedule.BeginHttp(token);
            schedule.MarkDirty(5, 1);
            schedule.Complete(token, 5);
            Assert.IsFalse(schedule.Due(5.99f));
            Assert.IsTrue(schedule.Due(6));
        }

        [Test]
        public void AccountResetFencesOldResponsesAndClearsBackoff()
        {
            var schedule = new CloudProfileSyncSchedule();
            schedule.TryBegin(0, out int old);
            schedule.Fail(old, 0);
            schedule.Reset(1);
            Assert.IsTrue(schedule.Due(2));
            schedule.TryBegin(2, out int current);
            Assert.IsFalse(schedule.Fail(old, 2));
            Assert.IsTrue(schedule.IsCurrent(current));
        }

        [Test]
        public void ReloadAfterCommitCannotDuplicateRewardEvenIfAcknowledgementWasLost()
        {
            string folder = Path.Combine(Path.GetTempPath(), "cityhighways-sync-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "profile.json");
            try
            {
                var profile = MakeReview().Local;
                var reward = new CloudProfiles.AdminAction { id = 42, kind = "grant_influence", amount = 5 };
                var response = Reply(profile, reward);
                bool Save()
                {
                    ReplayStorageIO.WriteAtomic(path, JsonUtility.ToJson(profile));
                    return true;
                }
                var messages = new List<string>();
                Assert.AreEqual(CloudProfileDelivery.Result.FollowUp,
                    CloudProfileDelivery.Commit(profile, response, profile.steamId, response.revision,
                        Array.Empty<long>(), Save, messages));
                profile = JsonUtility.FromJson<PlayerProfile>(File.ReadAllText(path));
                Assert.AreEqual(27, profile.wallet);
                Assert.AreEqual(response.revision, profile.cloudRevision);
                Assert.IsEmpty(profile.pendingCloudRevision);
                CollectionAssert.AreEqual(new long[] { 42 }, profile.appliedActions);

                profile.pendingCloudRevision = Guid.NewGuid().ToString("N");
                response = Reply(profile, reward);
                Assert.AreEqual(CloudProfileDelivery.Result.Saved,
                    CloudProfileDelivery.Commit(profile, response, profile.steamId, response.revision,
                        CloudActionReceipts.Batch(profile.appliedActions), Save, messages));
                var restored = JsonUtility.FromJson<PlayerProfile>(File.ReadAllText(path));
                Assert.AreEqual(27, restored.wallet);
                Assert.AreEqual(1, restored.history.Count);
                Assert.AreEqual(1, messages.Count);
                CollectionAssert.AreEqual(new long[] { 42 }, restored.appliedActions);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                if (Directory.Exists(folder)) Directory.Delete(folder);
            }
        }

        [Test]
        public void AtomicProfileRoundTripRetainsProgressAndReceipts()
        {
            string folder = Path.Combine(Path.GetTempPath(), "cityhighways-profile-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "profiles.json");
            try
            {
                var book = new ProfileBook();
                var profile = new PlayerProfile { name = "Анна", wallet = 100 };
                book.profiles.Add(profile);
                ReplayStorageIO.WriteAtomic(path, JsonUtility.ToJson(book));
                profile.wallet = 120;
                profile.appliedActions.Add(42);
                ReplayStorageIO.WriteAtomic(path, JsonUtility.ToJson(book));
                var restored = JsonUtility.FromJson<ProfileBook>(File.ReadAllText(path));
                Assert.AreEqual("Анна", restored.profiles[0].name);
                Assert.AreEqual(120, restored.profiles[0].wallet);
                CollectionAssert.AreEqual(new long[] { 42 }, restored.profiles[0].appliedActions);
                Assert.AreEqual(1, Directory.GetFiles(folder).Length);
                // Strict encoding rejects corrupt UTF-16 before replacing the old file.
                Assert.Throws<System.Text.EncoderFallbackException>(() => ReplayStorageIO.WriteAtomic(path, "\ud800"));
                Assert.AreEqual(120, JsonUtility.FromJson<ProfileBook>(File.ReadAllText(path)).profiles[0].wallet);
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }
    }
}
