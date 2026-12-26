using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>Карточки контрактов, выбор, закреплённые маршруты и подсветка карты.</summary>
    public sealed partial class GameView
    {
        float _contractWidth = ContractsSheetWidth;
        int _filterViewer = -1, _contractFilter;

        void FitContracts(float width)
        {
            if (float.IsNaN(width) || width < 100f) return;
            float w = GameFxTuning.SheetWidth(width, _contractWidth);
            _contractsSheet.style.width = w;
            _contractsSheet.style.marginLeft = -w / 2f;
        }

        void RefreshContracts()
        {
            _contractWidth = ContractsSheetWidth;
            _contractsBox.Clear();
            _contractDecision.Clear();
            Ui.Show(_contractDecision, false);
            ClearContractHighlight();

            if (TryGetContractChooser(out var chooser)) BuildContractChoice(chooser);
            else
            {
                BuildContractList();
                RestorePinnedHighlight();
            }
            FitContracts(Root.layout.width);
        }

        bool TryGetContractChooser(out PlayerState chooser)
        {
            chooser = null;
            if (!HumanToAct) return false;
            if (_game.Phase != GamePhase.SetupContracts && _game.Phase != GamePhase.ChoosingContracts) return false;
            var player = _game.Players[_game.ActingPlayerIndex];
            if (player.PendingContracts.Count == 0 && player.CharacterOffer.Count == 0) return false;
            chooser = player;
            return true;
        }

        static CharacterIcon HeroOf(CharacterKind kind, Color color)
        {
            var icon = new CharacterIcon(64, kind, color);
            icon.style.marginRight = 12;
            return icon;
        }

        /// <summary>Выбор компании в начале партии: предложенные персонажи с их способностями.</summary>
        VisualElement CharacterChoiceCard(PlayerState player)
        {
            var card = Ui.Card(12f);
            Ui.Border(card, 2f, Theme.Gold);
            card.style.marginBottom = 10f;
            card.Add(Ui.Text(LocalizationService.Get("game.ui.073"), 17f, Theme.Gold, true));
            var hint = Ui.Text(LocalizationService.Get("game.ui.074"), 12f, Theme.TextDim);
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.marginTop = 4f;
            hint.style.marginBottom = 8f;
            card.Add(hint);
            foreach (var kind in player.CharacterOffer)
            {
                var chosen = kind;
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 8f;
                row.style.backgroundColor = Theme.Panel;
                Ui.Radius(row, 8f);
                Ui.Padding(row, 8f, 10f);
                row.Add(HeroOf(kind, Palette.PlayerColor(player.Index)));
                var texts = Ui.Column();
                texts.style.flexGrow = 1f;
                texts.style.flexShrink = 1f;
                texts.style.minWidth = 0;
                texts.Add(Ui.Text(CharacterLocalization.Title(kind), 16f, Theme.Text, true));
                var ability = Ui.Text(CharacterLocalization.Ability(kind, _game.Config), 14f, Theme.TextDim);
                ability.style.whiteSpace = WhiteSpace.Normal;
                texts.Add(ability);
                row.Add(texts);
                var pick = Ui.Button(LocalizationService.Get("game.ui.075"), () => Act(() => _game.ChooseCharacter(player.Index, chosen)), ButtonKind.Primary, 14f);
                pick.style.marginLeft = 10f;
                pick.style.flexShrink = 0;
                row.Add(pick);
                card.Add(row);
            }
            return card;
        }

        void BuildContractChoice(PlayerState player)
        {
            if (player.CharacterOffer.Count > 0) _contractsBox.Add(CharacterChoiceCard(player));
            if (player.PendingContracts.Count == 0) return;
            bool setup = _game.Phase == GamePhase.SetupContracts;
            int minKeep = setup ? _game.Config.InitialContractsMinKeep : _game.Config.ContractsMinKeep;
            int required = Math.Min(minKeep, player.PendingContracts.Count);

            string key = player.Index + ":" + string.Join(",", player.PendingContracts.Select(c => c.Id));
            if (key != _selectionKey)
            {
                _selectionKey = key;
                _selectedContracts.Clear();
                if (setup)
                    foreach (var c in player.PendingContracts) _selectedContracts.Add(c.Id);
            }

            var header = Ui.Row();
            header.style.flexWrap = Wrap.Wrap;
            header.style.marginBottom = 8;
            var title = Ui.Text(LocalizationService.Get(setup ? "game.ui.076" : "game.ui.077"),
                GameFxTuning.ContractsHeaderFontSize(Root.layout.width), Theme.Gold, true);
            title.style.marginRight = 14;
            header.Add(title);
            var hint = Ui.Text(EnglishUi ? "Select routes to keep. Unfinished routes cost points."
                : "Отметьте маршруты. За невыполненные контракты вычтут очки.", 15, MenuSkin.Muted);
            hint.style.flexShrink = 1;
            header.Add(hint);
            _contractsBox.Add(header);

            var cards = player.PendingContracts.Select(contract => ContractCard(player.Index, contract, player.PendingContracts.Count > 1 ? _choiceCarousel : null, true,
                _selectedContracts.Contains(contract.Id), () =>
                {
                    if (!_selectedContracts.Remove(contract.Id)) _selectedContracts.Add(contract.Id);
                    _app.Sound.Play(Sfx.Click, 0.5f);
                    _dirty = true;
                })).ToList();
            if (player.CharacterOffer.Count == 0 && cards.Count < 3)
                _contractWidth = cards.Count == 1 ? 480 : 540;
            if (cards.Count == 1)
            {
                cards[0].style.width = Length.Percent(100);
                cards[0].style.minHeight = 138;
                _contractsBox.Add(cards[0]);
            }
            else
            {
                _choiceCarousel.SetCards(cards);
                _contractsBox.Add(_choiceCarousel);
            }

            Ui.Show(_contractDecision, true);
            int count = _selectedContracts.Count;
            int missing = Math.Max(0, required - count);
            string summary = EnglishUi ? $"Selected {count} of {cards.Count}  ·  Minimum {required}"
                : $"Выбрано {count} из {cards.Count}  ·  Минимум {required}";
            var selection = Ui.Text(summary, 16, missing > 0 ? Theme.Gold : Theme.Text, true);
            selection.name = "contract-selection-count";
            selection.style.flexGrow = 1;
            selection.style.marginRight = 10;
            _contractDecision.Add(selection);

            string caption = missing > 0 ? (EnglishUi ? $"Choose {missing} more" : $"Выберите ещё {missing}")
                : (EnglishUi ? $"Take selected ({count})" : $"Взять выбранные ({count})");
            var confirm = MenuSkin.Button(caption, () =>
            {
                var ids = _selectedContracts.ToList();
                if (ids.Count < required)
                {
                    Flash(EnglishUi ? $"You must keep at least {required} contracts." : $"Нужно оставить хотя бы {required}.");
                    return;
                }
                Act(() => setup ? _game.KeepInitialContracts(player.Index, ids) : _game.KeepContracts(ids));
            }, ButtonKind.Primary, 15f);
            confirm.name = "gamepad-confirm-contracts";
            confirm.style.minHeight = 42;
            Ui.SetEnabled(confirm, missing == 0);
            _contractDecision.Add(confirm);
        }

        void BuildContractList()
        {
            var viewer = _game.Players[Viewer];
            if (NeedsHandoff)
            {
                _contractsBox.Add(Ui.Text(LocalizationService.Get("game.ui.078"), 14f, Theme.TextDim));
                return;
            }
            if (viewer.Contracts.Count == 0)
            {
                _contractsBox.Add(Ui.Text(LocalizationService.Get("game.ui.079"), 14f, Theme.TextDim));
                return;
            }

            if (_filterViewer != viewer.Index)
            {
                _filterViewer = viewer.Index;
                _contractFilter = 0;
            }
            var checks = viewer.Contracts.Select(c => _game.CheckContract(viewer.Index, c))
                .OrderBy(c => c.Completed).ToList();
            int complete = checks.Count(c => c.Completed);
            var filters = Ui.Row();
            filters.style.flexWrap = Wrap.Wrap;
            filters.style.marginBottom = 5;
            void Filter(int id, string label, int count)
            {
                var tab = MenuSkin.Button($"{label} · {count}", () =>
                {
                    if (_contractFilter == id || Viewer != viewer.Index || NeedsHandoff) return;
                    _contractFilter = id;
                    RefreshContracts();
                    _contractsBox.Q<Button>("gamepad-contract-filter-" + id)?.Focus();
                }, _contractFilter == id ? ButtonKind.Secondary : ButtonKind.Ghost, 14);
                tab.name = "gamepad-contract-filter-" + id;
                tab.style.marginRight = tab.style.marginBottom = 4;
                MenuSkin.SelectTab(tab, _contractFilter == id);
                filters.Add(tab);
            }
            Filter(0, EnglishUi ? "All" : "Все", checks.Count);
            Filter(1, EnglishUi ? "Active" : "Активные", checks.Count - complete);
            Filter(2, EnglishUi ? "Completed" : "Выполнены", complete);
            _contractsBox.Add(filters);
            if (_contractFilter != 0) checks.RemoveAll(c => c.Completed != (_contractFilter == 2));
            if (checks.Count == 0)
            {
                string empty = _contractFilter == 2
                    ? (EnglishUi ? "No completed contracts yet." : "Выполненных контрактов пока нет.")
                    : (EnglishUi ? "All contracts are complete." : "Все контракты выполнены.");
                _contractsBox.Add(Ui.Text(empty, 15, MenuSkin.Muted));
                return;
            }
            var tip = Ui.Text(LocalizationService.Get("game.ui.080"), 13f, Theme.TextDim);
            tip.style.whiteSpace = WhiteSpace.Normal;
            tip.style.marginBottom = 4f;
            _contractsBox.Add(tip);

            if (checks.Count == 1)
            {
                var only = checks[0];
                var card = ContractCard(viewer.Index, only.Contract, null, false, only.Completed, null);
                card.style.width = Length.Percent(100);
                _contractsBox.Add(card);
                return;
            }
            _contractCarousel.SetCards(checks.Select(check =>
                ContractCard(viewer.Index, check.Contract, _contractCarousel, false, check.Completed, null)).ToList());
            _contractsBox.Add(_contractCarousel);
        }

        /// <summary>
        /// Карточка контракта: цветная кромка — статус (зелёная — выполнен своими дорогами, латунная — через чужие,
        /// у выбора — взят или нет), районы с метками цветов подсветки, очки крупно моноширинными цифрами.
        /// Наведение подсвечивает районы и путь на карте, клик закрепляет маршрут (или берёт контракт при выборе).
        /// </summary>
        VisualElement ContractCard(int playerIndex, Contract contract, CardCarousel carousel, bool selection, bool marked, Action onSelect)
        {
            var check = _game.CheckContract(playerIndex, contract);
            int foreign = check.ForeignRoads.Count;
            bool done = !selection && marked;
            bool pinned = !selection && IsPinned(playerIndex, contract);

            var card = Ui.Column();
            // Keep the focused contract after Refresh() rebuilds carousel cards.
            card.name = "gamepad-contract-" + (selection ? "choice-" : "owned-") +
                playerIndex + "-" + contract.Id;
            card.pickingMode = PickingMode.Position;
            card.style.width = ContractCardWidth;
            // Use minimum height rather than fixed height: English names and
            // long toll descriptions can grow without clipping the footer.
            card.style.minHeight = 172f;
            card.style.backgroundColor = pinned || (selection && marked) ? MenuSkin.Blue : MenuSkin.Inset;
            Ui.Radius(card, 3f);
            Ui.Padding(card, 12f, 14f);
            Ui.Border(card, 1f, pinned ? Theme.Accent : MenuSkin.Edge);
            var edge = selection ? (marked ? Theme.Success : Theme.TextDim)
                : done ? (foreign > 0 ? Theme.Gold : Theme.Success)
                : Theme.PanelHover;
            card.style.borderTopWidth = 5f;
            card.style.borderTopColor = pinned ? Theme.Gold : edge;
            Ui.Transitions(card, "translate", "background-color");

            var tags = Ui.Row();
            tags.style.flexShrink = 1f;
            tags.style.flexWrap = Wrap.Wrap;
            tags.style.alignItems = Align.Center;
            string kind = contract.Kind == ContractKind.Transit ? LocalizationService.Get("game.ui.081") : contract.Kind == ContractKind.Hub ? LocalizationService.Get("game.ui.082") : LocalizationService.Get("game.ui.083");
            tags.Add(Ui.Text(kind, 11f, contract.IsComplex ? MapView.ThirdColor : Theme.TextDim, true));
            var tagSpace = Ui.Box();
            tagSpace.style.flexGrow = 1f;
            tags.Add(tagSpace);
            if (_game.Players[playerIndex].IsMayorContract(contract.Id))
                tags.Add(Ui.Text(EnglishUi ? $"CITY HALL +{_game.Config.AuctionBonus}" : $"МЭРИЯ +{_game.Config.AuctionBonus}", 11f, Theme.Gold, true));
            if (pinned) tags.Add(Ui.Text(EnglishUi ? "PINNED" : "НА КАРТЕ", 11, Theme.Gold, true));
            if (selection && marked) tags.Add(Ui.Text(LocalizationService.Get("game.ui.084"), 11f, Theme.Success, true));
            card.Add(tags);

            VisualElement DistrictLine(Color chip, string prefix, string district)
            {
                var line = Ui.Row();
                line.style.alignItems = Align.FlexStart;
                line.style.marginTop = 6f;
                if (prefix != null)
                {
                    var p = Ui.Text(prefix, 13f, Theme.TextDim);
                    p.style.marginRight = 5f;
                    line.Add(p);
                }
                line.Add(DistrictChip(chip));
                var name = Ui.Text(DistrictName(district), 16f, done ? Theme.TextDim : Theme.Text, true);
                name.style.flexShrink = 1f;
                name.style.whiteSpace = WhiteSpace.Normal;
                line.Add(name);
                return line;
            }
            card.Add(DistrictLine(MapView.FromColor, null, contract.DistrictA));
            card.Add(DistrictLine(MapView.ToColor, null, contract.DistrictB));
            if (contract.IsComplex)
                card.Add(DistrictLine(MapView.ThirdColor, contract.Kind == ContractKind.Transit ? LocalizationService.Get("game.ui.085") : LocalizationService.Get("game.ui.086"), contract.DistrictC));

            var space = Ui.Box();
            space.style.flexGrow = 1f;
            card.Add(space);

            var bottom = Ui.Row();
            bottom.style.alignItems = Align.FlexEnd;
            bottom.style.marginTop = 8f;
            string status;
            Color statusColor = Theme.TextDim;
            if (selection)
            {
                status = marked ? (EnglishUi ? "Remove" : "Убрать") : (EnglishUi ? "Select" : "Выбрать");
                statusColor = Theme.Text;
            }
            else if (done && foreign > 0)
            {
                status = EnglishUi ? $"via {foreign} rival roads · toll −{check.Toll}" + (check.JamFee > 0 ? $" · jam −{check.JamFee}" : "") : $"через {foreign} чужих · проезд −{check.Toll}" + (check.JamFee > 0 ? $" · пробка −{check.JamFee}" : "");
                statusColor = Theme.Gold;
            }
            else if (done)
            {
                status = LocalizationService.Get("game.ui.089");
                statusColor = Theme.Success;
            }
            else if (contract.Kind == ContractKind.Hub && check.LegsCompleted > 0)
                status = EnglishUi ? $"completed {check.LegsCompleted} of {check.LegsTotal}" : $"готово {check.LegsCompleted} из {check.LegsTotal}";
            else status = LocalizationService.Get("game.ui.090");
            var statusLabel = Ui.Text(status, 14f, statusColor, selection);
            statusLabel.style.flexGrow = 1f;
            statusLabel.style.flexShrink = 1f;
            statusLabel.style.whiteSpace = WhiteSpace.Normal;
            bottom.Add(statusLabel);
            bottom.Add(Ui.Number(done ? "+" + contract.Points : contract.Points.ToString(), 26f, done ? Theme.Success : Theme.Gold, true));
            card.Add(bottom);

            card.RegisterCallback<PointerEnterEvent>(_ =>
            {
                card.style.translate = new Translate(new Length(0f),
                    new Length(Ui.ReducedMotion ? 0f : -4f));
                ShowContractHighlight(playerIndex, contract);
            });
            card.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                card.style.translate = new Translate(new Length(0f), new Length(0f));
                // Уводим курсор — возвращается закреплённый маршрут (если есть), а не пустая карта.
                if (!selection) RestorePinnedHighlight();
                else ClearContractHighlight();
            });
            void ActivateContract()
            {
                if (selection)
                {
                    onSelect?.Invoke();
                    return;
                }
                if (IsPinned(playerIndex, contract)) _pinnedContracts.Remove(playerIndex);
                else _pinnedContracts[playerIndex] = contract.Id;
                _app.Sound.Play(Sfx.Click, 0.5f);
                _dirty = true;
            }
            card.RegisterCallback<ClickEvent>(_ =>
            {
                if (carousel != null && carousel.WasDragged) return;
                ActivateContract();
            });
            GamepadSelectable.Attach(card, ActivateContract,
                () => ShowContractHighlight(playerIndex, contract),
                () =>
                {
                    if (!selection) RestorePinnedHighlight();
                    else ClearContractHighlight();
                });
            return card;
        }

        bool IsPinned(int playerIndex, Contract contract) =>
            _pinnedContracts.TryGetValue(playerIndex, out var id) && id == contract.Id;

        /// <summary>
        /// Вернуть закреплённую подсветку текущего зрителя. Путь пересчитывается заново — после постройки
        /// своих участков он сразу становится зелёным. Если контракта у игрока больше нет, закрепление снимается.
        /// </summary>
        void RestorePinnedHighlight()
        {
            ClearContractHighlight();
            if (_game == null || NeedsHandoff || TryGetContractChooser(out _)) return;
            var viewer = _game.Players[Viewer];
            if (!_pinnedContracts.TryGetValue(viewer.Index, out var id)) return;
            var contract = viewer.Contracts.FirstOrDefault(c => c.Id == id);
            if (contract == null)
            {
                _pinnedContracts.Remove(viewer.Index);
                return;
            }
            ShowContractHighlight(viewer.Index, contract);
        }

        /// <summary>
        /// «● Район А — ● Район Б»: метки тех же цветов, что и подсветка на карте (жёлтый, красный).
        /// Транзит: «… через ● В», узел: «… и ● В»; третий район фиолетовый.
        /// </summary>
        VisualElement DistrictPair(Contract contract, Color textColor)
        {
            var line = Ui.Row();
            line.style.flexWrap = Wrap.Wrap;
            line.style.alignItems = Align.Center;
            line.Add(DistrictChip(MapView.FromColor));
            line.Add(Ui.Text(DistrictName(contract.DistrictA), 14f, textColor));
            line.Add(Ui.Text(" — ", 14f, Theme.TextDim));
            line.Add(DistrictChip(MapView.ToColor));
            line.Add(Ui.Text(DistrictName(contract.DistrictB), 14f, textColor));
            if (contract.IsComplex)
            {
                line.Add(Ui.Text(EnglishUi ? (contract.Kind == ContractKind.Transit ? " via " : " and ") : (contract.Kind == ContractKind.Transit ? " через " : " и "), 14f, Theme.TextDim));
                line.Add(DistrictChip(MapView.ThirdColor));
                line.Add(Ui.Text(DistrictName(contract.DistrictC), 14f, textColor));
            }
            return line;
        }

        /// <summary>Название контракта одной строкой: «А — Б», «А — Б через В» или «А — Б и В».</summary>
        string ContractTitle(Contract contract) => GameTooltipText.ContractTitle(_game.Map, contract);

        static VisualElement DistrictChip(Color color)
        {
            var chip = Ui.Box();
            chip.style.width = 9f;
            chip.style.height = 9f;
            chip.style.marginRight = 5f;
            chip.style.backgroundColor = color;
            Ui.Radius(chip, 4.5f);
            return chip;
        }

        /// <summary>Подсветить районы контракта и найденный путь: свои дороги — зелёным, чужие — оранжевым.</summary>
        void ShowContractHighlight(int playerIndex, Contract contract)
        {
            ClearContractHighlight();
            _map.SetContractHighlight(contract.DistrictA, contract.DistrictB, contract.DistrictC);

            var check = _game.CheckContract(playerIndex, contract);
            foreach (var road in check.Path)
            {
                bool mine = _game.GetRoadOwner(road.Id) == playerIndex;
                _map.PathRoads[road.Id] = mine ? new Color(0.30f, 0.85f, 0.40f, 0.95f) : new Color(1f, 0.55f, 0.10f, 0.95f);
            }
            _map.Repaint();
        }

        void ClearContractHighlight()
        {
            _map.ClearContractHighlight();
        }

    }
}
