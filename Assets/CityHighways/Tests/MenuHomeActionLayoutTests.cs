using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace CityHighways.Tests
{
    public sealed class MenuHomeActionLayoutTests
    {
        [TestCase(false, false, 0f)]
        [TestCase(false, true, 1f)]
        [TestCase(true, false, 1f)]
        [TestCase(true, true, 1f)]
        public void HighlightSurvivesEitherInput(bool pointer, bool focus, float expected)
        {
            Assert.AreEqual(expected, MenuButton.HighlightTarget(pointer, focus));
        }

        [Test]
        public void HatLiftIsBriefPeriodicAndOptional()
        {
            Assert.AreEqual(0f, ProfileCard.HatLift(2f, false));
            Assert.AreEqual(1.6f, ProfileCard.HatLift(3f, false), .001f);
            Assert.AreEqual(0f, ProfileCard.HatLift(4f, false));
            Assert.AreEqual(1.6f, ProfileCard.HatLift(15f, false), .001f);
            Assert.AreEqual(0f, ProfileCard.HatLift(3f, true));
        }

        [TestCase(0, 0, 0)]
        [TestCase(-1, 13, 0)]
        [TestCase(5, 6, 0)]
        [TestCase(6, 7, 6)]
        [TestCase(8, 12, 6)]
        [TestCase(99, 13, 12)]
        public void PlayerChooserIncludesArchivedPlayersBeyondFirstEight(int index, int count, int start)
        {
            Assert.AreEqual(start, StatsView.PlayerPageStart(index, count));
        }

        [Test]
        public void BulletinsWrapBothWays()
        {
            int last = MainMenuView.BulletinIndex(0, -1);
            Assert.Greater(last, 0);
            Assert.AreEqual(0, MainMenuView.BulletinIndex(last, 1));
            Assert.AreEqual(0, MainMenuView.BulletinIndex(MainMenuView.BulletinIndex(0, 1), -1));
        }

        [TestCase(0, 0, 0)]
        [TestCase(15, 1, 0)]
        [TestCase(16, 1, 15)]
        [TestCase(30, 2, 15)]
        [TestCase(31, 2, 30)]
        [TestCase(31, -1, 0)]
        public void HistoryClampsToExistingPages(int count, int page, int start)
        {
            Assert.AreEqual(start, StatsView.HistoryStart(page, count));
        }

        [Test]
        public void HistoryFiltersBeforePagingWithoutChangingJournalOrder()
        {
            var games = new System.Collections.Generic.List<GameStat>();
            for (int i = 0; i < 32; i++) games.Add(new GameStat { turns = i, online = i % 2 == 0 });
            var matches = StatsView.HistoryMatches(games, game => game.online);
            Assert.AreEqual(16, matches.Count);
            Assert.AreSame(games[30], matches[0]);
            Assert.AreEqual(0, matches[StatsView.HistoryStart(1, matches.Count)].turns);
            Assert.AreEqual(0, games[0].turns);
        }

        [Test]
        public void CharacterRecordExcludesGuestsBotsAndUnattributedMatches()
        {
            PlayerStat Entry(string id, bool won, bool guest = false, string kind = "human") =>
                new PlayerStat { playerId = id, name = "Same", character = "A", winner = won, guest = guest, kind = kind };
            var games = new[]
            {
                new GameStat { results = new[] { Entry("owner", false), Entry("owner", true, true),
                    Entry("", true), Entry("other", true), Entry("owner", true, false, "smart") } },
                new GameStat { results = new[] { Entry("owner", true) } },
                new GameStat { mode = "magnate", results = new[] { Entry("owner", true) } }
            };
            var record = MainMenuView.CharacterRecord(games, "owner")["A"];
            Assert.AreEqual(2, record.played);
            Assert.AreEqual(1, record.won);
            Assert.IsEmpty(MainMenuView.CharacterRecord(games, ""));
        }

        [TestCase(0, 3, -1, 2)]
        [TestCase(2, 3, 1, 0)]
        [TestCase(1, 3, -1, 0)]
        [TestCase(0, 1, -1, 0)]
        [TestCase(-1, 4, 1, 1)]
        public void MapAndScenarioChoiceWrapsInBothDirections(int current, int count, int step, int expected)
        {
            Assert.AreEqual(expected, MainMenuView.StepChoice(current, count, step));
        }

        [Test]
        public void PlayerCardsFollowProgressSeatEvenWithMatchingNames()
        {
            var setup = new GameSetup { magnate = true };
            setup.players.Clear();
            setup.players.Add(new PlayerSlot("A", true));
            setup.players.Add(new PlayerSlot("A", false));
            setup.players.Add(new PlayerSlot("A", false));
            VisualElement Card(int i) => MainMenuView.PlayerCard(setup, i, _ => { }, _ => { });
            Assert.IsNull(Card(0).Q("seat-owner"));
            Assert.IsNull(Card(0).Q("seat-guest"));
            Assert.IsNotNull(Card(1).Q("seat-owner"));
            Assert.IsNotNull(Card(2).Q("seat-guest"));
            Assert.IsNull(Card(1).Q("seat-character-1"));
            Assert.IsTrue(Card(1).Q<Button>("seat-remove-1").enabledSelf);
            setup.players.RemoveAt(1);
            setup.magnate = false;
            var remaining = Card(1);
            Assert.IsNotNull(remaining.Q("seat-owner"));
            Assert.IsNotNull(remaining.Q("seat-character-1"));
            Assert.IsFalse(remaining.Q<Button>("seat-remove-1").enabledSelf);
        }

        [Test]
        public void AllSixActionsReadOneEditableWidth()
        {
            Assert.AreEqual(480f, MenuHomeActionLayout.WidthFor(null));
            Assert.That(MenuHomeActionLayout.Width, Is.InRange(320f, 640f));
        }

        [Test]
        public void MainButtonsShareAnEditablePrimaryHeight()
        {
            Assert.AreEqual(58f, MenuHomeActionLayout.PrimaryHeightFor(null));
            Assert.That(MenuHomeActionLayout.PrimaryHeight, Is.InRange(40f, 85f));
        }

        [Test]
        public void SecondaryActionsHaveIndependentEditableHeightAndFontSize()
        {
            Assert.AreEqual(46f, MenuHomeActionLayout.SecondaryHeightFor(null));
            Assert.AreEqual(17f, MenuHomeActionLayout.SecondaryFontSizeFor(null));
            Assert.That(MenuHomeActionLayout.SecondaryHeight, Is.InRange(30f, 70f));
            Assert.That(MenuHomeActionLayout.SecondaryFontSize, Is.InRange(12f, 24f));
        }

        [Test]
        public void DefaultPairUsesFourPixelGapButUserMayCustomizeIt()
        {
            Assert.AreEqual(4f, MenuHomeActionLayout.InsidePairGapFor(null));
            Assert.AreEqual(
                MenuHomeActionLayout.PrimaryHeight + MenuHomeActionLayout.InsidePairGap +
                MenuHomeActionLayout.SecondaryHeight,
                MenuHomeActionLayout.PairHeight);
        }

        [Test]
        public void DefaultGroupsHaveTwelvePixelGapButUserMayCustomizeIt()
        {
            Assert.AreEqual(12f, MenuHomeActionLayout.BetweenGroupsGapFor(null));
            Assert.AreEqual(
                MenuHomeActionLayout.PairHeight * 3f +
                MenuHomeActionLayout.BetweenGroupsGap * 2f,
                MenuHomeActionLayout.ThreePairsHeight);
        }

        [Test]
        public void GroupAndInnerSpacingRespectInspectorRanges()
        {
            Assert.That(MenuHomeActionLayout.InsidePairGap, Is.InRange(0f, 20f));
            Assert.That(MenuHomeActionLayout.BetweenGroupsGap, Is.InRange(0f, 30f));
        }
    }
}
