using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class SocialReplaySafetyTests
    {
        static ReplayFile ValidReplay()
        {
            return new ReplayFile
            {
                version = ReplayFile.CurrentVersion,
                id = "game-123",
                mode = "classic",
                mapPath = "Maps/demo",
                map = "Demo",
                author = "Friend",
                authorSeat = 0,
                authorScore = 97,
                won = true,
                turns = 1,
                players = new[] { "Friend", "Bot" },
                scores = new[] { 97, 20 },
                humans = new[] { true, false },
                start = new GameStartInfo
                {
                    players = new[] { "Friend", "Bot" },
                    characters = new[] { 0, 0 },
                    seed = 42,
                    config = new GameConfig()
                },
                history = new[] { new GameCommand { kind = GameCommand.PassKind, player = 0 } }
            };
        }

        static SocialCloud.RecordInfo Record() => new SocialCloud.RecordInfo
        {
            id = 42,
            mode = "classic",
            mapPath = "Maps/demo",
            mapName = "Demo",
            score = 97,
            won = true,
            seats = 2
        };

        [Test]
        public void ScopedRecordRequiresExactScenarioAndCoopTier()
        {
            var record = Record();
            var replay = ValidReplay();
            record.mode = replay.mode = "coop";
            record.ruleCode = 6;
            replay.start.config.Scenario = 1;
            replay.start.config.CoopDifficulty = 2;
            Assert.IsTrue(SocialReplayMatch.Matches(record, replay));
            replay.start.config.Scenario = 0;
            Assert.IsFalse(SocialReplayMatch.Matches(record, replay));
            replay.start.config.Scenario = 1;
            replay.start.config.CoopDifficulty = 1;
            Assert.IsFalse(SocialReplayMatch.Matches(record, replay));
        }

        [Test]
        public void LegacyRecordIsWatchableButCannotEnterScopedBanner()
        {
            var record = Record();
            Assert.IsTrue(SocialReplayMatch.Matches(record, ValidReplay()));
            Assert.IsFalse(SocialReplayMatch.SameRules(record, 0, 0));
        }

        [Test]
        public void ClassicIgnoresCoopTierButRejectsUnknownScenario()
        {
            var record = Record();
            record.ruleCode = 16;
            Assert.IsTrue(SocialReplayMatch.SameRules(record, 5, 2));
            Assert.IsFalse(SocialReplayMatch.SameRules(record, 6, 0));
            record.ruleCode = 17;
            Assert.IsFalse(SocialReplayMatch.SameRules(record, 5, 1));
        }

        static string GzipBase64(string raw)
        {
            var bytes = Encoding.UTF8.GetBytes(raw);
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, System.IO.Compression.CompressionLevel.Optimal, true))
                    gzip.Write(bytes, 0, bytes.Length);
                return Convert.ToBase64String(output.ToArray());
            }
        }

        [Test]
        public void ValidCloudReplayRoundTrip()
        {
            string packed = Replays.Pack(ValidReplay());
            var decoded = Replays.UnpackCloud(packed);
            Assert.IsNotNull(decoded);
            Assert.AreEqual("Maps/demo", decoded.mapPath);
            Assert.AreEqual(97, decoded.authorScore);
            Assert.AreEqual(1, decoded.history.Length);
            Assert.IsTrue(SocialReplayMatch.Matches(Record(), decoded));
        }

        [TestCase("classic")]
        [TestCase("coop")]
        public void ReconciledBestRejectsStaleReplayEvenWhenRecordIdIsReused(string mode)
        {
            var record = Record();
            var winner = ValidReplay();
            var fallback = ValidReplay();
            record.mode = winner.mode = fallback.mode = mode;
            fallback.id = "game-456";
            fallback.scores[0] = fallback.authorScore = 81;
            var original = Replays.UnpackCloud(Replays.Pack(winner));
            var replacement = Replays.UnpackCloud(Replays.Pack(fallback));
            Assert.IsNotNull(original);
            Assert.IsNotNull(replacement);

            record.score = 81;
            Assert.IsFalse(SocialReplayMatch.Matches(record, original));
            Assert.IsTrue(SocialReplayMatch.Matches(record, replacement));

            // Appeal restores the original best at the same board address.
            record.score = 97;
            Assert.IsFalse(SocialReplayMatch.Matches(record, replacement));
            Assert.IsTrue(SocialReplayMatch.Matches(record, original));
        }

        [Test]
        public void LegacyUnpackEntryPointIsAlsoBounded()
        {
            Assert.IsNotNull(Replays.Unpack(Replays.Pack(ValidReplay())));
            Assert.IsNull(Replays.Unpack(GzipBase64(new string('Z',
                Replays.MaxCloudReplayJsonBytes + 1))));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("%%%=")]
        [TestCase("AAAA\n")]
        [TestCase("A===")]
        [TestCase("AAAA===")]
        public void RejectsInvalidBase64WithoutThrowing(string encoded)
        {
            Assert.IsNull(Replays.UnpackCloud(encoded));
        }

        [Test]
        public void RejectsCompressedInputWithExcessiveEncodedSize()
        {
            Assert.IsNull(Replays.UnpackCloud(new string('A', Replays.MaxCloudReplayBase64 + 4)));
        }

        [Test]
        public void RejectsZipBombBeforeAllocatingUnboundedDecodedString()
        {
            string packed = GzipBase64(new string('Z', Replays.MaxCloudReplayJsonBytes + 1));
            Assert.Less(packed.Length, Replays.MaxCloudReplayBase64);
            Assert.IsNull(Replays.UnpackCloud(packed));
        }

        [Test]
        public void RejectsMalformedGzipAndInvalidUtf8()
        {
            Assert.IsNull(Replays.UnpackCloud(Convert.ToBase64String(new byte[] { 1, 2, 3, 4 })));
            var invalidUtf8 = new byte[] { 0xff, 0xfe, 0xfd };
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, System.IO.Compression.CompressionLevel.Optimal, true))
                    gzip.Write(invalidUtf8, 0, invalidUtf8.Length);
                Assert.IsNull(Replays.UnpackCloud(Convert.ToBase64String(output.ToArray())));
            }
        }

        [Test]
        public void RejectsUnsupportedReplayVersionAndGameMode()
        {
            var replay = ValidReplay();
            replay.version = 99;
            Assert.IsNull(Replays.UnpackCloud(Replays.Pack(replay)));
            replay = ValidReplay();
            replay.mode = "magnate";
            Assert.IsNull(Replays.UnpackCloud(Replays.Pack(replay)));
        }

        [Test]
        public void RejectsMissingStartAndPlayerArrays()
        {
            var replay = ValidReplay();
            replay.start = null;
            Assert.IsNull(Replays.UnpackCloud(Replays.Pack(replay)));
            replay = ValidReplay();
            replay.humans = null;
            Assert.IsNull(Replays.UnpackCloud(Replays.Pack(replay)));
            replay = ValidReplay();
            replay.start.players = null;
            Assert.IsNull(Replays.UnpackCloud(Replays.Pack(replay)));
        }

        [Test]
        public void RejectsCloudReplayWithMissingGameConfiguration()
        {
            // JsonUtility may serialize a null inline class as a default
            // object. Rename the actual wire key to simulate a *missing*
            // start.config without changing any other valid replay fields.
            string json = JsonUtility.ToJson(ValidReplay());
            StringAssert.Contains("\"config\":", json);
            string withoutConfig = json.Replace("\"config\":", "\"unknownConfig\":");
            Assert.AreNotEqual(json, withoutConfig);
            Assert.IsNull(Replays.UnpackCloud(GzipBase64(withoutConfig)));
        }

        [Test]
        public void RejectsCloudReplayWithCorruptedPlayerNames()
        {
            var replay = ValidReplay();
            replay.start.players[0] = "";
            Assert.IsNull(Replays.UnpackCloud(Replays.Pack(replay)));
        }

        [Test]
        public void RejectsInconsistentAuthorSeatAndScore()
        {
            var replay = ValidReplay();
            replay.authorSeat = 5;
            Assert.IsNull(Replays.UnpackCloud(Replays.Pack(replay)));
            replay = ValidReplay();
            replay.scores[0] = 44;
            Assert.IsNull(Replays.UnpackCloud(Replays.Pack(replay)));
            replay = ValidReplay();
            replay.humans[0] = false;
            Assert.IsNull(Replays.UnpackCloud(Replays.Pack(replay)));
        }

        [Test]
        public void RejectsMissingOrInconsistentActionHistory()
        {
            var replay = ValidReplay();
            replay.history = null;
            Assert.IsNull(Replays.UnpackCloud(Replays.Pack(replay)));
            replay = ValidReplay();
            replay.history[0].player = 9;
            Assert.IsNull(Replays.UnpackCloud(Replays.Pack(replay)));
        }

        [Test]
        public void RejectsUnknownCloudCommandKind()
        {
            var replay = ValidReplay();
            replay.history[0].kind = "unknown_action";
            Assert.IsNull(Replays.UnpackCloud(Replays.Pack(replay)));
        }

        [Test]
        public void ReplayMetadataMustMatchChosenRecord()
        {
            var replay = ValidReplay();
            var record = Record();
            Assert.IsTrue(SocialReplayMatch.Matches(record, replay));
            record.mapPath = "Maps/other";
            Assert.IsFalse(SocialReplayMatch.Matches(record, replay));
            record = Record();
            record.mode = "coop";
            Assert.IsFalse(SocialReplayMatch.Matches(record, replay));
            record = Record();
            record.score = 95;
            Assert.IsFalse(SocialReplayMatch.Matches(record, replay));
            record = Record();
            record.won = false;
            Assert.IsFalse(SocialReplayMatch.Matches(record, replay));
            record = Record();
            record.seats = 3;
            Assert.IsFalse(SocialReplayMatch.Matches(record, replay));
            record = Record();
            record.mapName = "Different";
            Assert.IsFalse(SocialReplayMatch.Matches(record, replay));
        }

        [Test]
        public void IdOnlyReplayLookupRetainsCompatibility()
        {
            Assert.IsTrue(SocialReplayMatch.Matches(
                new SocialCloud.RecordInfo { id = 42 }, ValidReplay()));
            Assert.IsFalse(SocialReplayMatch.Matches(
                new SocialCloud.RecordInfo { id = 0 }, ValidReplay()));
            Assert.IsFalse(SocialReplayMatch.Matches(null, ValidReplay()));
        }

        [Test]
        public void ValidReplayEnvelopeRequiresTypedAuthorAndBase64Field()
        {
            string packed = Replays.Pack(ValidReplay());
            Assert.IsTrue(SocialReadContracts.ValidateReplay(
                "{\"replay\":\"" + packed + "\",\"author\":\"Friend\"}"));
            Assert.IsTrue(SocialReadContracts.ValidateReplay(
                "{\"replay\":\"" + packed + "\",\"author\":\"\"}"));
            Assert.IsFalse(SocialReadContracts.ValidateReplay(
                "{\"replay\":\"" + packed + "\"}"));
            Assert.IsFalse(SocialReadContracts.ValidateReplay(
                "{\"replay\":\"" + packed + "\",\"author\":null}"));
        }

        [TestCase("{}")]
        [TestCase("{\"replay\":null,\"author\":\"Friend\"}")]
        [TestCase("{\"replay\":true,\"author\":\"Friend\"}")]
        [TestCase("{\"replay\":\"\",\"author\":\"Friend\"}")]
        [TestCase("{\"replay\":\"ABC\",\"author\":\"Friend\"}")]
        [TestCase("{\"replay\":\"AAAA\",\"author\":\"Friend\",\"replay\":\"BBBB\"}")]
        [TestCase("{\"metadata\":{\"replay\":\"AAAA\"},\"author\":\"Friend\"}")]
        public void RejectsMalformedReplayHttpEnvelope(string json)
        {
            Assert.IsFalse(SocialReadContracts.ValidateReplay(json));
        }

        [Test]
        public void RejectsOversizedReplayResponseEnvelope()
        {
            string json = "{\"replay\":\"AAAA\",\"author\":\"" +
                new string('A', 768 * 1024) + "\"}";
            Assert.IsFalse(SocialReadContracts.ValidateReplay(json));
        }
    }
}
