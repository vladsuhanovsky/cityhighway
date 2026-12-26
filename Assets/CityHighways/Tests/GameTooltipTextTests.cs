using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Tests
{
    public class GameTooltipTextTests
    {
        [TestCase("ru", "Кликните, чтобы построить", "Построил: ")]
        [TestCase("en", "Click to build", "Built by: ")]
        public void RoadTextUsesCurrentCoreStateWithoutMutatingIt(string language, string buildHint, string ownerHint)
        {
            string original = LocalizationService.Language;
            try
            {
                LocalizationService.SetLanguage(language);
                var game = TestCities.Started(TestCities.Small());
                var road = game.Map.Roads.First(r => r.Id == "r1");
                game.Debug_SetHand(0, Resource.Asphalt, Resource.Asphalt);
                string before = JsonUtility.ToJson(game.CreateSave());
                StringAssert.Contains(buildHint, GameTooltipText.Road(game, road, 0, false, true));
                StringAssert.DoesNotContain(buildHint, GameTooltipText.Road(game, road, 0, false, false));
                Assert.AreEqual(before, JsonUtility.ToJson(game.CreateSave()));
                var result = game.BuildRoad("r1", Resource.Asphalt, 0);
                Assert.IsTrue(result.Success, result.Error);
                string built = JsonUtility.ToJson(game.CreateSave());
                StringAssert.Contains(ownerHint + game.Players[0].Name, GameTooltipText.Road(game, road, 0, false, false));
                Assert.AreEqual(built, JsonUtility.ToJson(game.CreateSave()));
            }
            finally { LocalizationService.SetLanguage(original); }
        }

        [TestCase("ru")]
        [TestCase("en")]
        public void HandoffHidesPrivateCardsAndContractLines(string language)
        {
            string original = LocalizationService.Language;
            try
            {
                LocalizationService.SetLanguage(language);
                var game = TestCities.Started(TestCities.Small());
                var contract = game.Players[0].Contracts.First();
                var location = game.Map.Locations.First(l => l.DistrictId == contract.DistrictA);
                string hidden = GameTooltipText.Location(game, location, 0, true);
                string visible = GameTooltipText.Location(game, location, 0, false);
                StringAssert.Contains(GameTooltipText.ContractTitle(game.Map, contract), visible);
                StringAssert.DoesNotContain(GameTooltipText.ContractTitle(game.Map, contract), hidden);
                Assert.AreEqual(LocalizationService.Get("game.tooltip.hand_hidden"),
                    GameTooltipText.ResourceCards(game, 0, true, Resource.Asphalt));
                game.Debug_SetHand(0, Resource.Asphalt, Resource.Asphalt);
                StringAssert.Contains(language == "en" ? ": 2 cards" : ": 2 шт.",
                    GameTooltipText.ResourceCards(game, 0, false, Resource.Asphalt));
            }
            finally { LocalizationService.SetLanguage(original); }
        }

        [TestCase("ru", "Не хватает карт · 1", "Кликните для выбора оплаты")]
        [TestCase("en", "Missing 1", "Click to choose payment")]
        public void RoadPreviewCountsOnlyEligibleCardsAndHidesPrivateOptions(string language, string shortage, string choose)
        {
            string original = LocalizationService.Language;
            try
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                var game = TestCities.Started(TestCities.Small());
                var road = game.Map.GetRoad("r4");
                game.Debug_SetHand(0, Resource.Concrete, Resource.Gravel, Resource.Machinery);
                StringAssert.Contains(shortage, GameTooltipText.Road(game, road, 0, false, true));
                StringAssert.DoesNotContain(shortage, GameTooltipText.Road(game, road, 1, false, true));
                StringAssert.DoesNotContain(shortage, GameTooltipText.Road(game, road, 0, true, true));
                var neutral = new Road("neutral", "n1", "s1", 3, null);
                StringAssert.Contains(shortage, GameTooltipText.Shortage(game.CurrentPlayer, neutral, 3));
                game.Debug_SetHand(0, Resource.Concrete, Resource.Machinery, Resource.Machinery, Resource.Machinery);
                StringAssert.Contains(choose, GameTooltipText.Road(game, road, 0, false, true));
                game.Debug_GiveRoad(0, road.Id);
                StringAssert.Contains(choose, GameTooltipText.Road(game, road, 0, false, true));
                StringAssert.DoesNotContain(choose, GameTooltipText.Road(game, road, 0, false, false));
            }
            finally { LocalizationService.SetLanguage(original, savePreference: false); }
        }

        [Test]
        public void MixedAndMachineryPaymentsPreviewDistinctBalancesWithoutSpendingCards()
        {
            var game = TestCities.Started(TestCities.Small());
            var road = game.Map.GetRoad("r1");
            game.Debug_SetHand(0, Resource.Asphalt, Resource.Machinery, Resource.Machinery);
            string before = JsonUtility.ToJson(game.CreateSave());
            var panel = GameView.RoadPaymentPanel(game, road, game.GetPaymentOptions(road.Id), false, false,
                _ => Assert.Fail("Unexpected charge"), () => Assert.Fail("Unexpected cancel"));
            var mixed = panel.Q<Button>("gamepad-road-pay-Asphalt");
            Assert.AreEqual(2, mixed.Query<CardView>().ToList().Count);
            StringAssert.Contains("× 0", mixed.tooltip);
            StringAssert.Contains("× 1", mixed.tooltip);
            var machines = panel.Q<Button>("gamepad-road-pay-Machinery");
            Assert.AreEqual(1, machines.Query<CardView>().ToList().Count);
            StringAssert.Contains("× 0", machines.tooltip);
            Assert.AreEqual(before, JsonUtility.ToJson(game.CreateSave()));
        }

        [Test]
        public void RoadTooltipFlipsAwayFromThePointerAtBothEdges()
        {
            var p = GameFxTuning.TooltipPosition(new Vector2(780, 500), new Vector2(800, 520), 300, 180);
            Assert.Less(p.x + 300, 780);
            Assert.Less(p.y + 180, 500);
            Assert.GreaterOrEqual(p.x, 8);
            Assert.GreaterOrEqual(p.y, 8);
        }

        [TestCase(770, 250)]
        [TestCase(280, 250)]
        public void MagnateTooltipAvoidsTheMentorWhenSpaceAllows(int x, int y)
        {
            var coach = new Rect(x, y, 400, 270);
            var size = new Vector2(300, 160);
            var bounds = new Vector2(x + 420, 540);
            var position = GameFxTuning.AvoidCoach(new Vector2(x - 100, y + 20), size, bounds, coach);
            var tooltip = new Rect(position, size);
            Assert.IsFalse(tooltip.Overlaps(coach));
            Assert.GreaterOrEqual(tooltip.xMin, 8);
            Assert.GreaterOrEqual(tooltip.yMin, 8);
            Assert.LessOrEqual(tooltip.xMax, bounds.x - 8);
            Assert.LessOrEqual(tooltip.yMax, bounds.y - 8);
        }

        [Test]
        public void TradeWarningChecksTheSendersInventoryAndTermsOnly()
        {
            string Reason(int give, int own, int influence, int cost, bool pass, Resource want, int count) =>
                GameView.TradeWarning(Resource.Asphalt, give, own, cost, influence, pass, want, count, 0, false, "");
            Assert.IsEmpty(Reason(1, 1, 0, 0, false, Resource.Steel, 2));
            Assert.IsEmpty(Reason(0, 0, 0, 0, true, Resource.Steel, 1));
            Assert.IsNotEmpty(Reason(1, 1, 0, 0, false, Resource.Asphalt, 1));
            Assert.IsNotEmpty(Reason(2, 1, 0, 0, false, Resource.Steel, 1));
            Assert.IsNotEmpty(Reason(0, 0, 0, 1, false, Resource.Steel, 1));
            Assert.IsNotEmpty(Reason(1, 1, 0, 0, false, Resource.Steel, 0));
        }

        [TestCase("ru", "очков")]
        [TestCase("en", "pts")]
        public void PlayerAndPiecesTextUseCoreValues(string language, string scoreLabel)
        {
            string original = LocalizationService.Language;
            try
            {
                LocalizationService.SetLanguage(language);
                var game = TestCities.Started(TestCities.Small());
                var player = game.Players[0];
                string before = JsonUtility.ToJson(game.CreateSave());
                string text = GameTooltipText.Player(game, 0, " [tag]");
                StringAssert.Contains(player.Name, text);
                StringAssert.Contains(" [tag]", text);
                StringAssert.Contains(game.VisibleScore(player) + " " + scoreLabel, text);
                Assert.AreEqual(string.Format(LocalizationService.Get("game.tooltip.remaining_roads"),
                    player.RoadPieces, game.Config.RoadPiecesFor(game.Players.Count), game.Config.FinalRoundPieces),
                    GameTooltipText.Pieces(game, 0));
                Assert.AreEqual(before, JsonUtility.ToJson(game.CreateSave()));
            }
            finally { LocalizationService.SetLanguage(original); }
        }
    }
}
