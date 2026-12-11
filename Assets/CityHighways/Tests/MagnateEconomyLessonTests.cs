using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace CityHighways.Tests
{
    public sealed class MagnateEconomyLessonTests
    {
        [TestCase(2, 2, MagnateTrafficPolicy.LegacyGridlock, 2)]
        [TestCase(3, 2, MagnateTrafficPolicy.LegacyGridlock, 0)]
        [TestCase(3, 2, MagnateTrafficPolicy.PriorityAdmission, 2)]
        [TestCase(3, 4, MagnateTrafficPolicy.PriorityAdmission, 3)]
        public void SingleRoadExampleMatchesCapacityPolicy(int trucks, int capacity, MagnateTrafficPolicy policy, int expected)
        {
            Assert.AreEqual(expected, MagnateEconomyLesson.Admitted(trucks, capacity, policy));
        }

        [TestCase(0, 0)]
        [TestCase(2, 0)]
        [TestCase(3, 1)]
        [TestCase(5, 1)]
        [TestCase(6, 2)]
        [TestCase(20, 2)]
        public void DemandExampleUsesActualThresholds(int deliveries, int expected)
        {
            Assert.AreEqual(expected, MagnateEconomyLesson.DemandLevel(deliveries));
        }

        [TestCase(HubKind.Airport, CargoKind.Perishable)]
        [TestCase(HubKind.Port, CargoKind.Heavy)]
        [TestCase(HubKind.Station, CargoKind.Fragile)]
        public void ProductionRecipeUsesActualProcessorRule(HubKind hub, CargoKind expected)
        {
            Assert.AreEqual(expected, MagnateEconomyLesson.Output(hub, true));
            Assert.AreEqual(LogisticsGame.ProcessorOutput(hub), MagnateEconomyLesson.Output(hub, true));
            Assert.AreEqual(CargoKind.Fragile, MagnateEconomyLesson.Output(hub, false));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void FreeSlotBeforeFinalAttemptReleasesOutput(int waits)
        {
            var queue = new MagnateEconomyLesson.QueueExample(1);
            Assert.AreEqual(2, queue.Capacity);
            for (int i = 0; i < waits; i++) queue.NextRound();
            Assert.AreEqual(MagnateEconomyLesson.OutputState.Awaiting, queue.State);
            queue.FreeSlot();
            queue.NextRound();
            Assert.AreEqual(MagnateEconomyLesson.OutputState.Released, queue.State);
            Assert.AreEqual(queue.Capacity, queue.Occupied);
            int attempts = queue.Attempt;
            queue.NextRound();
            queue.FreeSlot();
            Assert.AreEqual(attempts, queue.Attempt);
            Assert.AreEqual(queue.Capacity, queue.Occupied);
        }

        [Test]
        public void FullQueueExpiresAfterInitialPlusTwoAttempts()
        {
            var queue = new MagnateEconomyLesson.QueueExample(5);
            Assert.AreEqual(6, queue.Capacity);
            queue.NextRound();
            queue.NextRound();
            Assert.AreEqual(MagnateEconomyLesson.OutputState.Awaiting, queue.State);
            queue.NextRound();
            Assert.AreEqual(MagnateEconomyLesson.OutputState.Discarded, queue.State);
            queue.FreeSlot();
            queue.NextRound();
            Assert.AreEqual(3, queue.Attempt);
            Assert.AreEqual(6, queue.Occupied);
        }

        [Test]
        public void OrdinaryRulesHaveNoPreviewLessons()
        {
            var legacy = MagnateConfig.For(MagnateDifficulty.Normal);
            var preview = MagnateEconomyLesson.PreviewConfig();
            foreach (MagnateEconomyLesson.Topic topic in System.Enum.GetValues(typeof(MagnateEconomyLesson.Topic)))
            {
                Assert.IsFalse(MagnateEconomyLesson.Enabled(topic, legacy));
                Assert.IsTrue(MagnateEconomyLesson.Enabled(topic, preview));
            }
            preview.ProductionChains = false;
            Assert.IsFalse(MagnateEconomyLesson.Enabled(MagnateEconomyLesson.Topic.Queue, preview));
        }

        [TestCase("ru")]
        [TestCase("en")]
        public void AllFourExamplesHaveIndependentControlsAndTranslatedResult(string language)
        {
            string previous = LocalizationService.Language;
            try
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                var config = MagnateEconomyLesson.PreviewConfig();
                var root = MagnateEconomyLesson.BuildAll(config);
                foreach (string topic in new[] { "traffic", "production", "queue", "demand" })
                {
                    var example = root.Q("magnate-economy-lesson-" + topic);
                    Assert.IsNotNull(example);
                    Assert.IsNotNull(example.Q<Button>("gamepad-magnate-lesson-" + topic + "-reset"));
                    var result = example.Q<Label>("magnate-lesson-result");
                    Assert.IsNotNull(result);
                    Assert.IsNotEmpty(result.text);
                    Assert.AreEqual(language == "ru", System.Text.RegularExpressions.Regex.IsMatch(result.text, "[а-яё]", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
                }
                Assert.AreEqual(MagnateTrafficPolicy.PriorityAdmission, config.TrafficPolicy);
                Assert.IsTrue(config.ProductionChains && config.ProductionBacklog && config.SpecializedProduction && config.DynamicCityDemand);
            }
            finally { LocalizationService.SetLanguage(previous, savePreference: false); }
        }
    }
}
