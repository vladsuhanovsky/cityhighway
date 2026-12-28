using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>Управление игровыми панелями, выдвижным меню и окнами настроек.</summary>
    public sealed partial class GameView
    {
        // ================================================================== Панели, меню и окна

        // Both actions use the exact offers returned by Core. Only the list scrolls.
        internal static VisualElement RoadPaymentPanel(Game game, Road road, IReadOnlyList<PaymentOption> options,
            bool upgrade, bool free, Action<PaymentOption?> select, Action cancel)
        {
            var box = MenuSkin.Card(14);
            box.name = "road-payment";
            box.pickingMode = PickingMode.Position;
            box.style.width = 476;
            box.style.maxWidth = Length.Percent(94);
            box.style.maxHeight = Length.Percent(92);
            box.style.borderTopColor = Theme.Gold;
            box.style.borderTopWidth = 3;
            var player = game.CurrentPlayer;
            int cost = upgrade ? game.UpgradeCost(road) : game.BuildCost(road);
            string a = game.Map.LocationName(road.A), b = game.Map.LocationName(road.B);
            string heading = upgrade ? (EnglishUi ? "Upgrade to highway" : "Улучшить до магистрали")
                : (EnglishUi ? "Build a road" : "Построить дорогу");
            var header = Ui.Row();
            header.style.flexShrink = 0;
            header.style.alignItems = Align.Center;
            var title = Ui.Text(heading, 18, Theme.Gold, true);
            title.style.flexGrow = 1;
            title.style.whiteSpace = WhiteSpace.Normal;
            header.Add(title);
            header.Add(Ui.Text(EnglishUi ? $"Cards needed · {cost}" : $"Цена в картах · {cost}", 14, Theme.Text, true));
            box.Add(header);
            var route = Ui.Text(EnglishUi ? $"{DisplayPlace(a)} — {DisplayPlace(b)}" : $"{a} — {b}", 16, Theme.Text, true);
            route.style.marginTop = 4;
            route.style.whiteSpace = WhiteSpace.Normal;
            route.style.flexShrink = 0;
            box.Add(route);
            string info = EnglishUi ? "Choose a payment to build this turn." : "Выберите оплату, чтобы построить дорогу в этот ход.";
            if (upgrade)
            {
                string jam = game.IsJammed(road.Id) ? (EnglishUi ? " Clears the jam." : " Пробка исчезнет.")
                    : (EnglishUi ? " No traffic jams." : " Без пробок.");
                info = (EnglishUi
                    ? $"Uses your turn · +{game.Config.UpgradePoints} pts · rival toll ×{game.Config.RushHourTollMultiplier}."
                    : $"Занимает ход · +{game.Config.UpgradePoints} очк. · плата соперников ×{game.Config.RushHourTollMultiplier}.") + jam;
            }
            var detail = Ui.Text(info, 13, MenuSkin.Muted);
            detail.style.whiteSpace = WhiteSpace.Normal;
            detail.style.marginTop = 4;
            detail.style.marginBottom = 8;
            detail.style.flexShrink = 0;
            box.Add(detail);

            var list = new ScrollView(ScrollViewMode.Vertical) { name = "payment-options" };
            list.style.minHeight = 0;
            list.style.flexShrink = 1;
            Ui.StyleScroller(list);
            box.Add(list);
            if (free && !upgrade)
            {
                var foreman = MenuSkin.Button(EnglishUi ? $"Build for free · Foreman × {player.FreeRoadsLeft}"
                    : $"Построить бесплатно · Прораб × {player.FreeRoadsLeft}", () => select(null));
                foreman.name = "gamepad-road-free";
                foreman.style.marginBottom = 5;
                foreman.style.flexShrink = 0;
                list.Add(foreman);
            }
            foreach (var option in options)
            {
                var pay = MenuSkin.Button("", () => select(option), ButtonKind.Secondary);
                pay.name = "gamepad-road-pay-" + option.Resource;
                pay.style.flexDirection = FlexDirection.Row;
                pay.style.alignItems = Align.Center;
                pay.style.flexShrink = 0;
                pay.style.marginBottom = 5;
                Ui.Padding(pay, 5, 12);
                void Icon(Resource resource)
                {
                    var icon = new CardView(30, 42, false) { pickingMode = PickingMode.Ignore };
                    icon.Set(resource);
                    icon.style.marginRight = 6;
                    pay.Add(icon);
                }
                Icon(option.Resource);
                if (option.Resource != Resource.Machinery && option.Machinery > 0) Icon(Resource.Machinery);
                var lines = Ui.Column();
                lines.pickingMode = PickingMode.Ignore;
                lines.style.flexGrow = 1;
                lines.style.flexShrink = 1;
                lines.style.minWidth = 0;
                string label = PaymentLabel(cost, option);
                string remaining = RemainingCards(player, cost, option);
                pay.tooltip = label + "\n" + remaining;
                var amount = Ui.Text(label, 15, Theme.Text, true);
                var after = Ui.Text(remaining, 13, MenuSkin.Muted);
                amount.style.whiteSpace = after.style.whiteSpace = WhiteSpace.Normal;
                lines.Add(amount);
                lines.Add(after);
                pay.Add(lines);
                pay.Add(Ui.Text("›", 21, Theme.Gold, true));
                list.Add(pay);
            }
            if (options.Count == 0 && !free)
            {
                var missing = Ui.Text(GameTooltipText.Shortage(player, road, cost), 15, Theme.Gold, true);
                missing.name = "payment-shortage";
                missing.style.whiteSpace = WhiteSpace.Normal;
                missing.style.backgroundColor = MenuSkin.Inset;
                Ui.Padding(missing, 12, 12);
                list.Add(missing);
            }
            var back = MenuSkin.Button(LocalizationService.Get("game.ui.104"), cancel, ButtonKind.Ghost);
            back.name = "gamepad-road-cancel";
            back.style.marginTop = 6;
            back.style.flexShrink = 0;
            Ui.MarkBack(back, cancel);
            box.Add(back);
            return box;
        }

        static string RemainingCards(PlayerState player, int cost, PaymentOption option)
        {
            string left = EnglishUi ? "Left in hand" : "Останется";
            int machines = player.CardCount(Resource.Machinery) - option.Machinery;
            string machinery = $"{Palette.CardTitle(Resource.Machinery)} × {machines}";
            if (option.Resource == Resource.Machinery) return $"{left} · {machinery}";
            int material = player.CardCount(option.Resource) - (cost - option.Machinery);
            return $"{left} · {Palette.CardTitle(option.Resource)} × {material} · {machinery}";
        }

        VisualElement SheetElement(SheetKind kind) =>
            kind == SheetKind.Actions ? _actionsSheet : kind == SheetKind.Contracts ? _contractsSheet : kind == SheetKind.Log ? _logSheet : null;

        void ToggleSheet(SheetKind kind)
        {
            if (_sheet == kind) CloseSheet();
            else OpenSheet(kind);
        }

        /// <summary>Открыть одну из нижних панелей (другая, если была, уезжает).</summary>
        void OpenSheet(SheetKind kind)
        {
            if (kind == SheetKind.None || _sheet == kind) return;
            var previous = SheetElement(_sheet);
            if (previous != null) Ui.Slide(previous, false, 0f, SheetHiddenY(_sheet));
            if (kind == SheetKind.Log) ClosePlayers();
            _sheet = kind;
            Ui.Slide(SheetElement(kind), true, 0f, SheetHiddenY(kind));
            _app.Sound.Play(Sfx.Open, 0.5f);
            if (kind == SheetKind.Log)
            {
                _logSeenTotal = _logTotal;
                RefreshLog(rebuild: true);
            }
            else Ui.Show(_logNewButton, false);
            if (_game != null) RefreshTabs();
        }

        /// <summary>Журнал прячется вверх (его кнопка наверху), остальные панели — вниз.</summary>
        static float SheetHiddenY(SheetKind kind) => kind == SheetKind.Log ? -110f : 110f;

        void CloseSheet()
        {
            var current = SheetElement(_sheet);
            if (current == null) return;
            Ui.Slide(current, false, 0f, SheetHiddenY(_sheet));
            _sheet = SheetKind.None;
            _app.Sound.Play(Sfx.Close, 0.45f);
            if (_game != null) RefreshTabs();
        }

        bool _autoChoiceOpen;

        /// <summary>
        /// Панели открываются сами там, где без них не обойтись: выбор контрактов — панель контрактов,
        /// начало своего хода — панель действий. Ходят соперники — панель действий уезжает, поле открыто.
        /// Закрыл панель сам — в этот же ход она больше не выскакивает.
        /// </summary>
        void AutoPanels()
        {
            if (_game == null || _game.Phase == GamePhase.GameOver) return;
            if (TryGetContractChooser(out var chooser))
            {
                string key = $"choose:{chooser.Index}:{_game.Phase}:{chooser.CharacterOffer.Count}:" + string.Join(",", chooser.PendingContracts.Select(c => c.Id));
                if (key != _autoSheetKey && _overlayKind == OverlayKind.None)
                {
                    _autoSheetKey = key;
                    _autoChoiceOpen = true;
                    OpenSheet(SheetKind.Contracts);
                }
                return;
            }
            if (_autoChoiceOpen)
            {
                _autoChoiceOpen = false;
                if (_sheet == SheetKind.Contracts) CloseSheet();
            }

            bool myMove = HumanToAct && !NeedsHandoff && _overlayKind == OverlayKind.None &&
                          (_game.Phase == GamePhase.AwaitingAction || _game.Phase == GamePhase.DrawingSecondCard);
            if (myMove)
            {
                string key = $"turn:{_game.TurnNumber}:{_game.ActingPlayerIndex}";
                if (key != _autoSheetKey)
                {
                    _autoSheetKey = key;
                    if (_sheet == SheetKind.None) OpenSheet(SheetKind.Actions);
                }
            }
            else if (!HumanToAct && _sheet == SheetKind.Actions) CloseSheet();
        }

        VisualElement DeckCounters()
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Stretch;
            row.style.marginTop = row.style.marginBottom = 10;
            var captions = EnglishUi ? new[] { "Deck", "Discard", "Contracts left" }
                : new[] { "Колода", "Сброс", "Контракты в колоде" };
            for (int i = 0; i < captions.Length; i++)
            {
                var cell = MenuSkin.Card(5);
                cell.style.flexBasis = 0;
                cell.style.flexGrow = i == 2 ? 1.4f : 1;
                cell.style.minWidth = 0;
                if (i > 0) cell.style.marginLeft = 4;
                _deckCounts[i] = Ui.Number("0", 18, Theme.Gold, true);
                _deckCounts[i].style.unityTextAlign = TextAnchor.MiddleCenter;
                cell.Add(_deckCounts[i]);
                var label = Ui.Text(captions[i], 12, MenuSkin.Muted);
                label.style.whiteSpace = WhiteSpace.Normal;
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
                cell.Add(label);
                row.Add(cell);
            }
            return row;
        }

        VisualElement DrawerShortcuts()
        {
            var group = Ui.Column();
            group.style.marginBottom = 10;
            var top = Ui.Row();
            var bottom = Ui.Row();
            bottom.style.marginTop = 5;
            group.Add(top);
            group.Add(bottom);
            void Link(VisualElement row, string id, string label, Action show)
            {
                var link = MenuSkin.Button(label, () =>
                {
                    CloseDrawer();
                    show();
                }, ButtonKind.Secondary, 14);
                link.name = "gamepad-drawer-" + id;
                link.style.flexGrow = 1;
                link.style.flexBasis = 0;
                link.style.minWidth = 0;
                link.style.whiteSpace = WhiteSpace.Normal;
                if (row.childCount > 0) link.style.marginLeft = 5;
                row.Add(link);
            }
            Link(top, "actions", LocalizationService.Get("game.hud.actions"), () => OpenSheet(SheetKind.Actions));
            Link(top, "contracts", LocalizationService.Get("game.hud.contracts"), () => OpenSheet(SheetKind.Contracts));
            Link(bottom, "players", EnglishUi ? "Players" : "Игроки", OpenPlayers);
            Link(bottom, "log", LocalizationService.Get("game.ui.021"), () => OpenSheet(SheetKind.Log));
            return group;
        }

        void ToggleDrawer()
        {
            if (_drawerOpen) CloseDrawer();
            else OpenDrawer();
        }

        void OpenDrawer()
        {
            if (_drawerOpen) return;
            ClosePlayers();
            _drawerOpen = true;
            _goalsPage.scrollOffset = Vector2.zero;
            Ui.Slide(_drawer, true, 105f, 0f);
            _app.Sound.Play(Sfx.Open, 0.5f);
            if (_game != null)
            {
                _seenGoalOwners = _game.ActiveGoals.Count(g => _game.GoalOwner(g.Id).HasValue);
                RefreshTabs();
            }
        }

        void CloseDrawer()
        {
            if (!_drawerOpen) return;
            _drawerOpen = false;
            Ui.Slide(_drawer, false, 105f, 0f);
            _app.Sound.Play(Sfx.Close, 0.45f);
        }

        VisualElement ModalElement(Modal modal) =>
            modal == Modal.Settings ? _settingsModal : modal == Modal.Rules ? _rulesModal :
            modal == Modal.Mission ? _missionModal : modal == Modal.Dispatch ? _dispatchModal : null;

        void OpenDispatch(string order)
        {
            if (_game == null || !_game.IsCooperative || _game.CityOrders.Count == 0 ||
                _game.Phase == GamePhase.GameOver || _modal != Modal.None || _overlayKind != OverlayKind.None) return;
            if (_dispatchModal == null)
            {
                _dispatchModal = ModalCard(EnglishUi ? "City orders" : "Заказы города", 770f, out _dispatchBody);
                _dispatchModal.name = "coop-dispatch-window";
                _dispatchModal.style.backgroundColor = MenuSkin.Surface;
                Ui.Radius(_dispatchModal, 3f);
            }
            _dispatchBody.Clear();
            _dispatch = _coopPanel.Dispatch(order, CloseModal);
            _dispatchBody.Add(_dispatch);
            OpenModal(Modal.Dispatch);
        }

        /// <summary>Карточка окна: заголовок с крестиком (или без, если title == null) и тело.</summary>
        VisualElement ModalCard(string title, float width, out VisualElement body)
        {
            var card = Ui.Column();
            card.pickingMode = PickingMode.Position;
            card.style.width = width;
            card.style.maxWidth = Length.Percent(94f);
            card.style.maxHeight = Length.Percent(92f);
            card.style.backgroundColor = Theme.Panel;
            Ui.Radius(card, 16f);
            Ui.Border(card, 1f, Theme.Line);
            Ui.Padding(card, 18f, 22f);
            Ui.Shadow(card, 16f, 22f, 0.6f);
            var header = Ui.Row();
            header.style.marginBottom = 12f;
            header.Add(Ui.Text(title ?? "", 22f, Theme.Text, true));
            var spacer = Ui.Box();
            spacer.style.flexGrow = 1f;
            header.Add(spacer);
            header.Add(new IconButton(IconButton.Glyph.Close, "", CloseModal, 12f));
            card.Add(header);
            if (title == null) Ui.Show(header, false);
            body = Ui.Column();
            body.style.flexShrink = 1f;
            body.style.minHeight = 0f;
            card.Add(body);
            card.style.display = DisplayStyle.None;
            card.style.opacity = 0f;
            _modalLayer.Add(card);
            return card;
        }

        void TogglePlayers()
        {
            if (_playersOpen) ClosePlayers();
            else OpenPlayers();
        }

        /// <summary>Панель «Игроки» выезжает справа на поле. Справа же меню и журнал — их убираем, чтобы не наслаивались.</summary>
        void OpenPlayers()
        {
            if (_playersOpen) return;
            CloseDrawer();
            if (_sheet == SheetKind.Log) CloseSheet();
            _playersOpen = true;
            if (_game != null) RefreshPlayers();
            Ui.Slide(_playersPanel, true, 110f, 0f);
            _app.Sound.Play(Sfx.Open, 0.5f);
            if (_game != null) RefreshTabs();
        }

        void ClosePlayers()
        {
            if (!_playersOpen) return;
            _playersOpen = false;
            Ui.Slide(_playersPanel, false, 110f, 0f);
            _app.Sound.Play(Sfx.Close, 0.45f);
            if (_game != null) RefreshTabs();
        }

        void ToggleModal(Modal modal)
        {
            if (_modal == modal) CloseModal();
            else OpenModal(modal);
        }

        void OpenModal(Modal modal)
        {
            if (modal == Modal.None || ModalElement(modal) == null) return;
            if (modal == Modal.Mission)
            {
                var mission = CampaignCatalog.Find(_setup.campaignMission);
                if (mission == null || _game == null || _game.Phase == GamePhase.GameOver) return;
                _missionBody.Clear();
                if (_checkpointFailed)
                {
                    var game = _game;
                    var retry = MenuSkin.Button(CampaignText.T("Retry autosave", "Повторить автосохранение"), null, ButtonKind.Primary, 15);
                    retry.name = "gamepad-mission-retry-save";
                    retry.style.flexShrink = 0;
                    retry.style.marginBottom = 6;
                    retry.clicked += () =>
                    {
                        if (_modal != Modal.Mission || !_missionBody.Contains(retry) || game != _game) return;
                        SaveLocalSession();
                        retry.text = _checkpointFailed ? CampaignText.T("Save failed · Retry", "Ошибка сохранения · Повторить") :
                            CampaignText.T("Mission saved", "Миссия сохранена");
                        Ui.SetEnabled(retry, _checkpointFailed);
                        if (!_checkpointFailed && _gamepadFocusActive) UiGamepadFocus.FocusFirst(_missionBody);
                    };
                    _missionBody.Add(retry);
                }
                _missionBody.Add(CampaignMissionPanel.Live(mission, _game, CloseModal, out _refreshMission));
            }
            var previous = ModalElement(_modal);
            if (previous != null) previous.style.display = DisplayStyle.None;
            _modal = modal;
            _notifications.SetToastCovered(modal == Modal.Mission || modal == Modal.Dispatch);
            if (modal == Modal.Settings) BuildSettings();
            if (modal == Modal.Rules)
            {
                _rulesBody.Clear();
                _rulesBody.Add(MenuRulesPage.BuildForGame(_game?.Config ?? new GameConfig(), CloseModal,
                    _game != null && _game.IsCooperative ? GameMode.Coop : GameMode.Classic));
            }
            Ui.Slide(_modalLayer, true, 0f, 0f);
            Ui.Slide(ModalElement(modal), true, 0f, 4f);
            if (_gamepadFocusActive)
                UiGamepadFocus.FocusFirst(ModalElement(modal));
            _app.Sound.Play(Sfx.Open, 0.5f);
        }

        void CloseModal()
        {
            if (_modal == Modal.None) return;
            bool mission = _modal == Modal.Mission;
            bool dispatch = _modal == Modal.Dispatch;
            Ui.Slide(ModalElement(_modal), false, 0f, 4f);
            Ui.Slide(_modalLayer, false, 0f, 0f);
            _modal = Modal.None;
            if (dispatch)
            {
                _dispatch.Invalidate();
                _notifications.SetToastCovered(false);
                if (_gamepadFocusActive && _overlayKind == OverlayKind.None) _coopPanel.FocusPlan();
            }
            if (mission)
            {
                _refreshMission = null;
                _notifications.SetToastCovered(false);
                if (_gamepadFocusActive && _overlayKind == OverlayKind.None) _campaignGoal?.Focus();
            }
            _app.Sound.Play(Sfx.Close, 0.45f);
        }

        /// <summary>Окно настроек прямо в партии: звук, громкость, наклон поля, мини-карта.</summary>
        void BuildSettings()
        {
            _settingsBody.Clear();
            var display = _app.Display;

            VisualElement Row(string caption)
            {
                var row = Ui.Row();
                row.style.justifyContent = Justify.SpaceBetween;
                row.style.marginBottom = 12f;
                row.Add(Ui.Text(caption, 16f, Theme.Text));
                _settingsBody.Add(row);
                return row;
            }

            void Toggle(string caption, Func<bool> get, Action<bool> set)
            {
                var row = Row(caption);
                var button = Ui.Button(LocalizationService.Get(get() ? "common.enabled" : "common.disabled"), () => { }, ButtonKind.Secondary, 14f);
                button.style.width = 170f;
                button.clicked += () =>
                {
                    set(!get());
                    button.text = LocalizationService.Get(get() ? "common.enabled" : "common.disabled");
                };
                row.Add(button);
            }

            Toggle(LocalizationService.Get("game.settings.sound"), () => _app.Sound.Enabled, on =>
            {
                _app.Sound.Enabled = on;
                _setup.sound = on;
                if (_setup.practice || _setup.tutorial)
                {
                    // Тренировка и обучение — свой набор настроек: переносим в сохранённые только звук.
                    var stored = GameSetup.Load();
                    stored.sound = on;
                    stored.Save();
                }
                else _setup.Save();
            });

            if (display != null)
            {
                var volumeRow = Row(LocalizationService.Get("game.settings.volume"));
                var controls = Ui.Row();
                var value = Ui.Number($"{Mathf.RoundToInt(display.volume * 100f)}%", 16f, Theme.Text, true);
                value.style.width = 70f;
                value.style.unityTextAlign = TextAnchor.MiddleCenter;
                void Change(float delta)
                {
                    display.volume = Mathf.Clamp01(Mathf.Round((display.volume + delta) * 10f) / 10f);
                    display.Save();
                    display.Apply();
                    value.text = $"{Mathf.RoundToInt(display.volume * 100f)}%";
                    _app.Sound.Play(Sfx.Bell, 0.5f);
                }
                var quieter = Ui.Button("–", () => Change(-0.1f), ButtonKind.Secondary, 16f);
                quieter.style.width = 44f;
                var louder = Ui.Button("+", () => Change(0.1f), ButtonKind.Secondary, 16f);
                louder.style.width = 44f;
                controls.Add(quieter);
                controls.Add(value);
                controls.Add(louder);
                volumeRow.Add(controls);

                Toggle(LocalizationService.Get("game.settings.board_tilt"), () => display.tiltedBoard, on =>
                {
                    display.tiltedBoard = on;
                    display.Save();
                    _map.TiltEnabled = on;
                });
                Toggle(LocalizationService.Get("game.settings.city_3d"), () => !_map.PixelParis && display.city3D, on =>
                {
                    if (on && _map.PixelParis)
                    {
                        _map.SetPixelParis(false);
                        BuildLayersList();
                    }
                    display.city3D = on;
                    display.Save();
                    if (on) Setup3D();
                    else Release3D();
                });

                // Угол камеры 3D-города: 30° — почти сверху, 45° — панорама.
                var angleRow = Row(LocalizationService.Get("game.settings.camera_angle"));
                var angles = Ui.Row();
                var angleButtons = new List<Button>();
                foreach (var degrees in DisplaySettings.TiltOptions)
                {
                    float angle = degrees;
                    var button = Ui.Button($"{angle:0}°", () => { }, ButtonKind.Secondary, 14f);
                    button.style.width = 56f;
                    button.style.marginLeft = 4f;
                    button.clicked += () =>
                    {
                        display.tiltDegrees = angle;
                        display.Save();
                        _map.CameraTiltDegrees = angle;
                        _map.RefreshLayout();
                        foreach (var other in angleButtons)
                            other.style.borderBottomColor = other == button ? Theme.Accent : Color.clear;
                    };
                    button.style.borderBottomWidth = 3f;
                    button.style.borderBottomColor = Mathf.Approximately(display.tiltDegrees, angle) ? Theme.Accent : Color.clear;
                    angleButtons.Add(button);
                    angles.Add(button);
                }
                angleRow.Add(angles);
                Toggle(LocalizationService.Get("game.settings.minimap"), () => display.showMinimap, on =>
                {
                    display.showMinimap = on;
                    display.Save();
                    Ui.Slide(_minimap, on, -120f, 0f);
                });
            }

            var hint = Ui.Text(LocalizationService.Get("game.settings.display_hint"), 13f, Theme.TextDim);
            hint.style.marginTop = 4f;
            _settingsBody.Add(hint);
        }

    }
}
