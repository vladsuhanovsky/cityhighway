using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// «Новая игра»: баннер призрака над кнопкой «Начать игру» — лучший результат друга (или другого профиля этого
    /// компьютера, или свой) на выбранной карте в выбранном режиме, с кнопками «Бросить вызов» (рейд) и «▶ Повтор».
    /// </summary>
    public sealed partial class MainMenuView
    {
        VisualElement _ghostBanner;
        Label _ghostText, _ghostOthers, _ghostPosition;
        VisualElement _ghostPager;
        Button _ghostRaid, _ghostWatch;
        Ghost _bannerGhost;
        readonly GhostBannerRequest _ghostRequest = new GhostBannerRequest();

        VisualElement BuildGhostBanner()
        {
            _ghostBanner = MenuSkin.Card(12);
            _ghostBanner.name = "new-game-records";
            _ghostBanner.style.marginTop = 10;
            _ghostBanner.style.borderLeftWidth = 4;
            _ghostBanner.style.borderLeftColor = Theme.Gold;
            var header = Ui.Row();
            header.style.alignItems = Align.Center;
            header.style.flexWrap = Wrap.Wrap;
            header.Add(new MenuIcon(MenuIcon.Glyph.Trophy, 26, Theme.Gold));
            _ghostText = Ui.Text("", 16, Theme.Text, true);
            _ghostText.name = "new-game-record-title";
            _ghostText.style.whiteSpace = WhiteSpace.Normal;
            _ghostText.style.flexBasis = 270;
            _ghostText.style.flexGrow = 1;
            _ghostText.style.marginLeft = 10;
            header.Add(_ghostText);
            _ghostPager = Ui.Row();
            _ghostPager.style.alignItems = Align.Center;
            bool en = LocalizationService.Language == "en";
            void Arrow(string key, string glyph, int direction, string hint)
            {
                var button = MenuSkin.Button(glyph, () =>
                {
                    if (_page == Page.NewGame && !_homeDialogOpen && Root.panel != null)
                        RefreshGhostBanner(direction);
                }, ButtonKind.Secondary, 20);
                button.name = "gamepad-ghost-" + key;
                button.tooltip = hint;
                button.style.width = 42;
                _ghostPager.Add(button);
            }
            Arrow("prev", "‹", -1, en ? "Previous record" : "Предыдущий рекорд");
            _ghostPosition = Ui.Text("", 15, Theme.Gold, true);
            _ghostPosition.name = "ghost-position";
            _ghostPosition.style.unityTextAlign = TextAnchor.MiddleCenter;
            _ghostPosition.style.minWidth = 82;
            _ghostPager.Add(_ghostPosition);
            Arrow("next", "›", 1, en ? "Next record" : "Следующий рекорд");
            header.Add(_ghostPager);
            _ghostBanner.Add(header);
            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.alignItems = Align.Center;
            actions.style.marginTop = 6;
            _ghostOthers = Ui.Text("", 14, MenuSkin.Muted);
            _ghostOthers.style.whiteSpace = WhiteSpace.Normal;
            _ghostOthers.style.flexBasis = 220;
            _ghostOthers.style.flexGrow = 1;
            _ghostText.enableRichText = _ghostOthers.enableRichText = false;
            actions.Add(_ghostOthers);
            _ghostWatch = MenuSkin.Button(GhostBannerText.Watch(en), () => RequestGhost(false), ButtonKind.Secondary, 14);
            _ghostWatch.name = "gamepad-ghost-watch";
            actions.Add(_ghostWatch);
            _ghostRaid = MenuSkin.Button("", () => RequestGhost(true), ButtonKind.Primary, 14);
            _ghostRaid.name = "gamepad-ghost-raid";
            _ghostRaid.style.marginLeft = 8;
            actions.Add(_ghostRaid);
            _ghostBanner.Add(actions);

            // Рекорды друзей пришли из облака — обновить баннер, пока меню на экране.
            Action onChanged = null;
            onChanged = () =>
            {
                if (Root.panel == null)
                {
                    SocialCloud.Changed -= onChanged;
                    return;
                }
                RefreshGhostBanner();
            };
            SocialCloud.Changed += onChanged;

            Ui.Show(_ghostBanner, false);
            return _ghostBanner;
        }

        internal void LearnRecordMode(GameMode mode) => OpenModeTour(mode);

        void CancelGhostRequest()
        {
            _ghostRequest.Cancel();
            _bannerGhost = null;
        }

        void RequestGhost(bool raid)
        {
            if (Root.panel == null || _page != Page.NewGame || _bannerGhost == null) return;
            var ghost = _bannerGhost;
            if (_homeDialogOpen || _ghostRequest.Pending) return;
            if (raid && !ModeAccess.Open(Profiles.Active, _setup.Mode))
            {
                OpenModeTour(_setup.Mode);
                return;
            }
            var owner = Profiles.Active;
            if (!_ghostRequest.TryBegin(out int token)) return;
            _ghostWatch.SetEnabled(false);
            _ghostRaid.SetEnabled(false);
            bool english = LocalizationService.Language == "en";
            _ghostOthers.text = raid ? (english ? "Preparing raid…" : "Готовим рейд…")
                : (english ? "Loading replay…" : "Загружаем повтор…");

            bool Complete()
            {
                if (Root.panel == null || _page != Page.NewGame ||
                    !_ghostRequest.TryComplete(token)) return false;
                _ghostWatch.SetEnabled(true);
                _ghostRaid.SetEnabled(true);
                if (!ReferenceEquals(owner, Profiles.Active) || _homeDialogOpen)
                {
                    RefreshGhostBanner();
                    return false;
                }
                return true;
            }

            ghost.LoadReplay(replay =>
            {
                if (!Complete()) return;
                if (raid)
                {
                    var issue = RecordRaid.Check(ghost);
                    if (issue != RecordRaid.Issue.None) { _ghostOthers.text = RecordRaid.Message(issue); return; }
                    _app.StartRaid(ghost);
                }
                else _app.ShowRecordReplay(ghost, _ghostWatch);
            }, error =>
            {
                if (Complete()) _ghostOthers.text = error;
            });
        }

        void RefreshGhostBanner(int direction = 0)
        {
            if (_ghostBanner == null) return;
            if (_setup.magnate)
            {
                CancelGhostRequest();
                Ui.Show(_ghostBanner, false);
                return;
            }
            string mode = _setup.cooperative ? "coop" : "classic";
            var ghosts = Ghosts.For(mode, _setup.mapResourcePath, _setup.coopDifficulty, _setup.scenario);
            ShowRecords(ghosts, direction);
        }

        void ShowRecords(IReadOnlyList<Ghost> ghosts, int direction)
        {
            int index = GhostBannerRequest.Selection(ghosts, _bannerGhost, direction);
            var next = index < 0 ? null : ghosts[index];
            if (!GhostBannerRequest.SameRecord(_bannerGhost, next))
            {
                CancelGhostRequest();
                _bannerGhost = next;
            }
            _ghostRaid.SetEnabled(!_ghostRequest.Pending);
            _ghostWatch.SetEnabled(!_ghostRequest.Pending);
            Ui.Show(_ghostBanner, _bannerGhost != null);
            if (_bannerGhost == null) return;
            bool english = LocalizationService.Language == "en";
            Ui.Show(_ghostPager, ghosts.Count > 1);
            _ghostPosition.text = $"{index + 1} / {ghosts.Count}";
            _ghostText.text = _bannerGhost.Challenge;
            _ghostWatch.text = GhostBannerText.Watch(english);
            bool locked = !ModeAccess.Open(Profiles.Active, _setup.Mode);
            _ghostRaid.tooltip = locked ? ModeAccess.Step(Profiles.Active, _setup.Mode) : GhostBannerText.Tooltip(english);
            _ghostRaid.text = locked ? ModeTour.UnlockCaption : GhostBannerText.Raid(_bannerGhost.Source == "self", english);
            if (_ghostRequest.Pending) return;
            string source = _bannerGhost.Source switch
            {
                "friend" => english ? "Steam friend" : "Друг Steam",
                "club" => english ? "Club member" : "Участник клуба",
                "self" => english ? "Personal best" : "Личный рекорд",
                _ => english ? "On this device" : "На этом устройстве"
            };
            string scenario = ScenarioMenuLocalization.Title((CityHighways.Core.ScenarioKind)_setup.scenario);
            _ghostOthers.text = source + " · " + scenario +
                (_setup.cooperative ? " · " + CoopDifficultyText.Title(_setup.coopDifficulty) : "");
        }
    }
}
