using System.Linq;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Tests
{
    public sealed class UiGamepadFocusTests
    {
        [Test]
        public void BackNeverFallsThroughAnUnavailableScope()
        {
            var root = new VisualElement();
            var modal = new VisualElement();
            root.Add(modal);
            Assert.AreSame(root, UiGamepadFocus.BackScope(root, null));
            Assert.AreSame(modal, UiGamepadFocus.BackScope(root, modal));
            modal.SetEnabled(false);
            Assert.IsNull(UiGamepadFocus.BackScope(root, modal));
            modal.SetEnabled(true);
            modal.style.display = DisplayStyle.None;
            Assert.IsNull(UiGamepadFocus.BackScope(root, modal));
            modal.style.display = DisplayStyle.Flex;
            modal.RemoveFromHierarchy();
            Assert.IsNull(UiGamepadFocus.BackScope(root, modal));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HiddenPageBlocksNestedFocusAndBackUntilReopened(bool collapse)
        {
            var page = new VisualElement();
            var dialog = new VisualElement();
            var action = new Button { name = "gamepad-close" };
            page.Add(dialog);
            dialog.Add(action);
            if (collapse) page.style.display = DisplayStyle.None;
            else page.style.visibility = Visibility.Hidden;

            Assert.IsNull(UiGamepadFocus.FirstEligible(dialog));
            Assert.IsFalse(UiGamepadFocus.IsEligible(action, dialog));
            Assert.IsNull(UiGamepadFocus.FindEligibleNamed(dialog, action.name));
            Assert.IsNull(UiGamepadFocus.BackScope(dialog, null));
            Assert.IsNull(UiGamepadFocus.BackScope(dialog, action));

            page.style.display = DisplayStyle.Flex;
            page.style.visibility = Visibility.Visible;
            Assert.AreSame(action, UiGamepadFocus.FirstEligible(dialog));
            Assert.AreSame(action, UiGamepadFocus.FindEligibleNamed(dialog, action.name));
            Assert.AreSame(dialog, UiGamepadFocus.BackScope(dialog, null));
            Assert.IsFalse(UiGamepadFocus.IsEligible(new Button(), dialog));
        }

        [Test]
        public void BackIgnoresHiddenRootEvenWithoutModal()
        {
            var root = new VisualElement();
            root.style.display = DisplayStyle.None;
            Assert.IsNull(UiGamepadFocus.BackScope(root, null));
            Assert.IsNull(UiGamepadFocus.BackScope(root, root));
        }

        [Test]
        public void ReadOnlyListYieldsToFooterAndLaterListActions()
        {
            var root = new VisualElement();
            var info = new ScrollView { focusable = true };
            info.Add(new Label("Details") { focusable = false });
            root.Add(info);
            var choices = new ScrollView { focusable = true };
            var choice = new Button();
            choices.Add(choice);
            root.Add(choices);
            var close = new Button();
            root.Add(close);
            Assert.AreSame(choice, UiGamepadFocus.FirstEligible(root));
            choice.SetEnabled(false);
            Assert.AreSame(close, UiGamepadFocus.FirstEligible(root));
            close.style.display = DisplayStyle.None;
            Assert.AreSame(info, UiGamepadFocus.FirstEligible(root));
            info.style.visibility = Visibility.Hidden;
            Assert.AreSame(choices, UiGamepadFocus.FirstEligible(root));
        }

        [TestCase("ru")]
        [TestCase("en")]
        public void ClassicStyleControlUsesNativeFocusableButtonAndLocalizedText(string language)
        {
            string old = LocalizationService.Language;
            try
            {
                LocalizationService.SetLanguage(language);
                var slot = new PlayerSlot("Bot", true);
                var current = CityHighways.Core.ClassicBotPersonality.Balanced;
                var titles = new System.Collections.Generic.HashSet<string>();
                for (int i = 0; i < 6; i++)
                {
                    slot.classicPersonality = current;
                    var root = MainMenuView.CreateClassicBotStyleControl(slot, 3);
                    var button = root.Q<Button>("gamepad-classic-bot-style-3");
                    Assert.IsNotNull(button);
                    Assert.AreSame(button, UiGamepadFocus.FirstEligible(root));
                    Assert.AreSame(button, UiGamepadFocus.FindEligibleNamed(root, button.name));
                    StringAssert.StartsWith(language == "en" ? "Style: " : "Стиль: ", button.text);
                    Assert.IsTrue(titles.Add(button.text));
                    Assert.IsNotEmpty(button.tooltip);
                    StringAssert.DoesNotContain("menu.new_game.bot_style", button.text);
                    StringAssert.DoesNotContain("menu.new_game.bot_style", button.tooltip);
                    current = ClassicBotPersonalityText.Next(current);
                }
                Assert.AreEqual(CityHighways.Core.ClassicBotPersonality.Balanced, current);
            }
            finally { LocalizationService.SetLanguage(old); }
        }

        [Test]
        public void FirstEligibleSkipsHiddenPagesAndStartsOnVisibleButton()
        {
            var root = new VisualElement();
            var hiddenPage = new VisualElement();
            var hiddenButton = new Button();
            hiddenPage.Add(hiddenButton);
            hiddenPage.style.display = DisplayStyle.None;
            root.Add(hiddenPage);

            var visiblePage = new VisualElement();
            var first = new Button();
            var second = new Button();
            visiblePage.Add(first);
            visiblePage.Add(second);
            root.Add(visiblePage);

            Assert.AreSame(first, UiGamepadFocus.FirstEligible(root));
            Assert.IsFalse(UiGamepadFocus.IsEligible(hiddenButton, root));
            Assert.IsTrue(UiGamepadFocus.IsEligible(second, root));
        }

        [Test]
        public void NestedHiddenAndDisabledContainersCannotReceiveFocus()
        {
            var root = new VisualElement();
            var invisible = new VisualElement();
            invisible.style.visibility = Visibility.Hidden;
            var hiddenChild = new Button();
            invisible.Add(hiddenChild);
            root.Add(invisible);

            var disabled = new VisualElement();
            var disabledChild = new Button();
            disabled.Add(disabledChild);
            disabled.SetEnabled(false);
            root.Add(disabled);

            var available = new Button();
            root.Add(available);

            Assert.IsFalse(UiGamepadFocus.IsEligible(hiddenChild, root));
            Assert.IsFalse(UiGamepadFocus.IsEligible(disabledChild, root));
            Assert.AreSame(available, UiGamepadFocus.FirstEligible(root));
        }

        [Test]
        public void FocusIgnoresDecorativeAndUnrelatedElements()
        {
            var root = new VisualElement();
            root.Add(new Label("Heading"));
            var decor = new VisualElement { focusable = false };
            root.Add(decor);
            var button = new Button();
            root.Add(button);
            var unrelated = new Button();

            Assert.IsFalse(UiGamepadFocus.IsEligible(decor, root));
            Assert.IsFalse(UiGamepadFocus.IsEligible(unrelated, root));
            Assert.AreSame(button, UiGamepadFocus.FirstEligible(root));
        }

        [Test]
        public void FocusWakesOnlyForMeaningfulControllerInput()
        {
            Assert.IsFalse(UiGamepadFocus.HasNavigationIntent(
                Vector2.zero, Vector2.zero, false));
            Assert.IsFalse(UiGamepadFocus.HasNavigationIntent(
                Vector2.zero, new Vector2(0.05f, -0.02f), false));
            Assert.IsTrue(UiGamepadFocus.HasNavigationIntent(
                Vector2.up, Vector2.zero, false));
            Assert.IsTrue(UiGamepadFocus.HasNavigationIntent(
                Vector2.zero, new Vector2(0.9f, 0f), false));
            Assert.IsTrue(UiGamepadFocus.HasNavigationIntent(
                Vector2.zero, Vector2.zero, true));
        }

        [Test]
        public void BackButtonsAreRecognizedInRussianAndEnglish()
        {
            Assert.IsTrue(Ui.IsBackLabel("← Назад"));
            Assert.IsTrue(Ui.IsBackLabel("← Назад к настройкам"));
            Assert.IsTrue(Ui.IsBackLabel("← Back"));
            Assert.IsTrue(Ui.IsBackLabel("← Back to menu"));
            Assert.IsFalse(Ui.IsBackLabel("← Continue"));
            Assert.IsFalse(Ui.IsBackLabel("Назад без стрелки"));
            Assert.IsFalse(Ui.IsBackLabel(""));
            Assert.IsFalse(Ui.IsBackLabel(null));
        }

        [Test]
        public void NamedCardCanBeRecoveredOnlyWhenItIsVisibleAndEnabled()
        {
            var root = new VisualElement();
            var card = new VisualElement
            {
                name = "gamepad-contract-choice-0-abc",
                focusable = true
            };
            root.Add(card);
            Assert.AreSame(card, UiGamepadFocus.FindEligibleNamed(root, card.name));
            Assert.IsNull(UiGamepadFocus.FindEligibleNamed(root, "absent"));
            Assert.IsNull(UiGamepadFocus.FindEligibleNamed(root, null));

            card.style.display = DisplayStyle.None;
            Assert.IsNull(UiGamepadFocus.FindEligibleNamed(root, card.name));
            card.style.display = DisplayStyle.Flex;
            card.SetEnabled(false);
            Assert.IsNull(UiGamepadFocus.FindEligibleNamed(root, card.name));
        }

        [Test]
        public void MapCursorConsumesBackInsteadOfDismissingGameOverlay()
        {
            Assert.IsTrue(UiGamepadFocus.ShouldGoBack(true, false));
            Assert.IsFalse(UiGamepadFocus.ShouldGoBack(true, true));
            Assert.IsFalse(UiGamepadFocus.ShouldGoBack(false, true));
            Assert.IsFalse(UiGamepadFocus.ShouldGoBack(false, false));
        }

        [Test]
        public void ActiveOverlayHasFocusPriorityOverUnderlyingHud()
        {
            var root = new VisualElement();
            var toolbar = new Button();
            root.Add(toolbar);
            var overlay = new VisualElement();
            overlay.Add(new Button());
            root.Add(overlay);
            Assert.AreSame(overlay, UiGamepadFocus.ResolveScope(root, overlay));
            Assert.AreSame(overlay.Children().First(), UiGamepadFocus.FirstEligible(
                UiGamepadFocus.ResolveScope(root, overlay)));

            overlay.style.display = DisplayStyle.None;
            Assert.AreSame(root, UiGamepadFocus.ResolveScope(root, overlay));
            overlay.style.display = DisplayStyle.Flex;
            overlay.SetEnabled(false);
            Assert.AreSame(root, UiGamepadFocus.ResolveScope(root, overlay));
        }

        [Test]
        public void DetachedModalCannotClaimFocusFromGameplay()
        {
            var root = new VisualElement();
            var unrelated = new VisualElement();
            Assert.AreSame(root, UiGamepadFocus.ResolveScope(root, unrelated));
            Assert.AreSame(root, UiGamepadFocus.ResolveScope(root, null));
            Assert.IsNull(UiGamepadFocus.ResolveScope(null, unrelated));
        }

        [Test]
        public void FocusableModalBackdropPrefersNestedCloseButton()
        {
            var backdrop = new VisualElement { focusable = true };
            var dialog = new VisualElement();
            var close = new Button();
            backdrop.Add(dialog);
            dialog.Add(close);
            Assert.AreSame(close, UiGamepadFocus.FirstEligible(backdrop));
            close.SetEnabled(false);
            Assert.AreSame(backdrop, UiGamepadFocus.FirstEligible(backdrop));
        }

        [Test]
        public void RestoreCandidateMustBelongToVisibleEnabledHud()
        {
            var root = new VisualElement();
            var action = new Button();
            root.Add(action);
            Assert.AreSame(action, GamepadFocusReturn.RestorableControl(root, action));
            action.style.display = DisplayStyle.None;
            Assert.IsNull(GamepadFocusReturn.RestorableControl(root, action));
            action.style.display = DisplayStyle.Flex;
            action.SetEnabled(false);
            Assert.IsNull(GamepadFocusReturn.RestorableControl(root, action));
            Assert.IsNull(GamepadFocusReturn.RestorableControl(root, new Button()));
        }

        [Test]
        public void OpeningDialogCannotSupplyItsOwnHudReturnTarget()
        {
            var root = new VisualElement();
            var hud = new Button { name = "gamepad-action" };
            var modal = new VisualElement { focusable = true };
            var body = new VisualElement();
            var confirm = new Button { name = hud.name };
            root.Add(hud);
            root.Add(modal);
            modal.Add(body);
            body.Add(confirm);

            Assert.IsNull(GamepadFocusReturn.RestorableControl(root, modal, modal));
            Assert.IsNull(GamepadFocusReturn.RestorableControl(root, confirm, modal));
            Assert.AreSame(hud, GamepadFocusReturn.RestorableControl(root, hud, modal));
            Assert.AreSame(confirm, GamepadFocusReturn.RestorableControl(root, confirm));
        }

        [Test]
        public void RebuiltHudNameCannotRedirectReturnToMap()
        {
            var root = new VisualElement();
            var old = new Button { name = "gamepad-action" };
            var map = new MapView { focusable = true, name = old.name };
            root.Add(map);
            Assert.IsNull(GamepadFocusReturn.RestoreCandidate(root, old));
            var replacement = new Button { name = old.name };
            root.Add(replacement);
            Assert.AreSame(replacement, GamepadFocusReturn.RestoreCandidate(root, old));
        }

        [Test]
        public void MapViewIsNeverUsedAsHudReturnTarget()
        {
            var root = new VisualElement();
            var map = new MapView { focusable = true };
            root.Add(map);
            Assert.IsNull(GamepadFocusReturn.RestorableControl(root, map));
        }

        [Test]
        public void FocusReturnManagerDoesNotActOnDetachedPanels()
        {
            var memory = new GamepadFocusReturn();
            var root = new VisualElement();
            var modal = new VisualElement();
            root.Add(modal);
            Assert.DoesNotThrow(() => memory.Update(root, modal, true));
            Assert.DoesNotThrow(() => memory.Update(root, root, true));
            Assert.DoesNotThrow(() => memory.Update(root, null, false));
            Assert.DoesNotThrow(() => memory.Update(null, modal, true));
        }

        [Test]
        public void EmptyOrDetachedUiDoesNotStealFocus()
        {
            Assert.IsNull(UiGamepadFocus.FirstEligible(null));
            Assert.IsNull(UiGamepadFocus.FirstEligible(new VisualElement()));
            Assert.IsFalse(UiGamepadFocus.EnsureFocus(new VisualElement()));
            Assert.IsFalse(UiGamepadFocus.FocusFirst(new VisualElement()));
        }

        [Test]
        public void MouseHandoffIgnoresSmallJitterButDetectsTrackpadMovement()
        {
            Assert.IsFalse(UiGamepadFocus.HasMouseIntent(Vector2.zero));
            Assert.IsFalse(UiGamepadFocus.HasMouseIntent(new Vector2(1f, 1f)));
            Assert.IsTrue(UiGamepadFocus.HasMouseIntent(new Vector2(3f, 0f)));
            Assert.IsTrue(UiGamepadFocus.HasMouseIntent(new Vector2(-4f, 5f)));
        }

        [Test]
        public void ScrollContainerDoesNotTakeInitialFocusFromItsVisibleAction()
        {
            var root = new VisualElement();
            var scroll = new ScrollView { focusable = true };
            var action = new Button();
            scroll.Add(action);
            root.Add(scroll);
            Assert.AreSame(action, UiGamepadFocus.FirstEligible(root));

            action.SetEnabled(false);
            Assert.AreSame(scroll, UiGamepadFocus.FirstEligible(root));
        }

        [Test]
        public void DuplicateNamedFocusPrefersVisibleRebuiltCard()
        {
            var root = new VisualElement();
            var oldCard = new Button { name = "gamepad-card" };
            var newCard = new Button { name = "gamepad-card" };
            oldCard.style.display = DisplayStyle.None;
            root.Add(oldCard);
            root.Add(newCard);
            Assert.AreSame(newCard, UiGamepadFocus.FindEligibleNamed(root, "gamepad-card"));

            newCard.SetEnabled(false);
            Assert.IsNull(UiGamepadFocus.FindEligibleNamed(root, "gamepad-card"));
        }

        [Test]
        public void NamedFocusNeverEscapesActiveBlockingModal()
        {
            var root = new VisualElement();
            var hud = new Button { name = "gamepad-contract-action" };
            var modal = new VisualElement();
            var inside = new Button { name = "gamepad-contract-action" };
            root.Add(hud);
            modal.Add(inside);
            root.Add(modal);

            Assert.AreSame(inside, UiGamepadFocus.FindEligibleNamedInScope(
                root, modal, "gamepad-contract-action"));
            Assert.IsNull(UiGamepadFocus.FindEligibleNamedInScope(
                root, modal, "gamepad-only-on-hud"));
            Assert.AreSame(hud, UiGamepadFocus.FindEligibleNamedInScope(
                root, root, "gamepad-contract-action"));
        }

        [Test]
        public void HiddenOrDetachedScopeCannotCaptureFocus()
        {
            var root = new VisualElement();
            var hud = new Button { name = "gamepad-control" };
            var hidden = new VisualElement();
            hidden.style.display = DisplayStyle.None;
            hidden.Add(new Button { name = "gamepad-control" });
            root.Add(hud);
            root.Add(hidden);

            Assert.AreSame(hud, UiGamepadFocus.FindEligibleNamedInScope(
                root, hidden, "gamepad-control"));
            Assert.AreSame(hud, UiGamepadFocus.FindEligibleNamedInScope(
                root, new VisualElement(), "gamepad-control"));
            Assert.IsNull(UiGamepadFocus.FindEligibleNamedInScope(
                root, hidden, "missing"));
            Assert.IsNull(UiGamepadFocus.FindEligibleNamedInScope(
                null, hidden, "gamepad-control"));
            Assert.IsFalse(UiGamepadFocus.RestoreNamedFocus(
                root, hidden, "gamepad-control"), "Detached tree has no panel.");
        }

        [Test]
        public void DisabledButtonsInModalCannotBeRecoveredByName()
        {
            var root = new VisualElement();
            var modal = new VisualElement();
            var disabled = new Button { name = "gamepad-confirm" };
            disabled.SetEnabled(false);
            modal.Add(disabled);
            root.Add(modal);
            Assert.IsNull(UiGamepadFocus.FindEligibleNamedInScope(
                root, modal, "gamepad-confirm"));
        }

        [Test]
        public void StableControllerNamesIncludeBothGameplayHudAndLayerRows()
        {
            foreach (var name in new[]
            {
                "gamepad-contract-choice",
                "gamepad-card-resource-2",
                "gamepad-layer-classic-4",
                "gamepad-layer-magnate-16",
                "gamepad-magnate-hub-1",
                "gamepad-hud-undo",
                "gamepad-hud-redo"
            })
                Assert.IsTrue(UiGamepadFocus.IsStableControllerName(name), name);

            foreach (var name in new[] { "", "Gamepad-hud-undo", "label", "gamepad-controller-help" })
                Assert.IsFalse(UiGamepadFocus.IsStableControllerName(name), name);
            Assert.IsFalse(UiGamepadFocus.IsStableControllerName(null));
        }

        [Test]
        public void RebuiltStableActionCannotRestoreBehindModal()
        {
            var root = new VisualElement();
            var hud = new Button { name = "gamepad-hud-undo" };
            var modal = new VisualElement();
            var confirm = new Button { name = "gamepad-dialog-confirm" };
            root.Add(hud);
            modal.Add(confirm);
            root.Add(modal);

            Assert.IsNull(UiGamepadFocus.FindEligibleNamedInScope(
                root, modal, "gamepad-hud-undo"));
            Assert.AreSame(confirm, UiGamepadFocus.FindEligibleNamedInScope(
                root, modal, "gamepad-dialog-confirm"));
            modal.style.display = DisplayStyle.None;
            Assert.AreSame(hud, UiGamepadFocus.FindEligibleNamedInScope(
                root, modal, "gamepad-hud-undo"));
        }

        [Test]
        public void ModalReturnCanFindRebuiltNamedHudAction()
        {
            var root = new VisualElement();
            var oldButton = new Button { name = "gamepad-hud-menu" };
            root.Add(oldButton);
            Assert.AreSame(oldButton, GamepadFocusReturn.RestoreCandidate(root, oldButton));

            root.Remove(oldButton);
            var replacement = new Button { name = "gamepad-hud-menu" };
            root.Add(replacement);
            Assert.AreSame(replacement, GamepadFocusReturn.RestoreCandidate(root, oldButton));

            replacement.SetEnabled(false);
            Assert.IsNull(GamepadFocusReturn.RestoreCandidate(root, oldButton));
        }

        [Test]
        public void ModalReturnNeverResurrectsAnonymousOrMapFocus()
        {
            var root = new VisualElement();
            var old = new Button();
            root.Add(old);
            root.Remove(old);
            Assert.IsNull(GamepadFocusReturn.RestoreCandidate(root, old));

            var map = new MapView { focusable = true, name = "gamepad-map" };
            root.Add(map);
            Assert.IsNull(GamepadFocusReturn.RestoreCandidate(root, map));
            Assert.IsNull(GamepadFocusReturn.RestoreCandidate(root, null));
            Assert.IsNull(GamepadFocusReturn.RestoreCandidate(null, old));
        }
    }
}
