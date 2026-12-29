using System;
using System.Collections.Generic;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // Watching a recording and taking the author's seat have different requirements.
    // These are consistency checks, not server-side verification of a score.
    internal static class RecordRaid
    {
        internal enum Issue { None, Session, Missing, Map, Rules, Seat, Score, Record }

        internal static bool SupportsMap(string path) => RecordFilters.MapIndex(path) >= 0;

        internal static Issue Check(Ghost ghost)
        {
            if (ghost == null) return Issue.Missing;
            if (!ghost.SessionCurrent) return Issue.Session;
            return Inspect(ghost, ghost.Replay);
        }

        internal static Issue Inspect(Ghost ghost, ReplayFile file)
        {
            if (ghost == null || !ReplayLocalSanity.IsReadable(file) || file.Actions == 0) return Issue.Missing;
            if (!SupportsMap(file.mapPath)) return Issue.Map;
            var config = file.start.config;
            if (file.IsCoop != config.Cooperative || config.Scenario < 0 || config.Scenario >= Scenarios.All.Count ||
                (file.IsCoop && (config.CoopDifficulty < 0 || config.CoopDifficulty > 2)) ||
                (file.start.characters != null && Array.Exists(file.start.characters,
                    c => c != (int)Characters.Draft && !Enum.IsDefined(typeof(CharacterKind), c)))) return Issue.Rules;
            int seat = file.authorSeat;
            if (seat < 0 || file.humans == null || !file.humans[seat] ||
                file.players.Length < config.MinPlayers || file.players.Length > config.MaxPlayers)
                return Issue.Seat;
            if (file.scores[seat] != file.authorScore || file.authorScore != ghost.Score || file.won != ghost.Won)
                return Issue.Score;
            if (!ghost.MatchesRecord(file)) return Issue.Record;
            return Issue.None;
        }

        internal static string Message(Issue issue) => issue switch
        {
            Issue.Session => T("Steam session changed. Reopen the record.", "Сеанс Steam изменился. Откройте рекорд заново."),
            Issue.Map => T("Raids are only available on current official maps.", "Рейды доступны только на действующих официальных картах."),
            Issue.Rules => T("The recorded rules are incompatible.", "Правила этой записи несовместимы с рейдом."),
            Issue.Seat => T("The author's seat could not be verified.", "Не удалось определить место автора партии."),
            Issue.Score => T("The recording and the result disagree.", "Итог партии не совпадает с рекордом."),
            Issue.Record => T("The recording does not match the selected record.", "Повтор не соответствует выбранному рекорду."),
            Issue.Missing => T("Not enough replay data for a raid.", "Для рейда недостаточно данных о партии."),
            _ => ""
        };

        // Take the original seat without importing the last local match's scenario or campaign.
        internal static GameSetup Setup(ReplayFile file, string player, GameSetup preferences)
        {
            var setup = new GameSetup
            {
                magnate = false, cooperative = file.IsCoop, scenario = file.start.config.Scenario,
                coopDifficulty = file.IsCoop ? file.start.config.CoopDifficulty : 0,
                mapResourcePath = file.mapPath, sound = preferences.sound, turnSeconds = preferences.turnSeconds,
                hideCardsBetweenTurns = false, players = new List<PlayerSlot>()
            };
            for (int i = 0; i < file.start.players.Length; i++)
            {
                bool bot = i != file.authorSeat;
                string name = bot ? file.start.players[i] : player;
                if (bot && string.Equals(name, player, StringComparison.OrdinalIgnoreCase)) name += T(" (bot)", " (бот)");
                setup.players.Add(new PlayerSlot(name, bot, BotLevel.Smart));
            }
            return setup;
        }
    }

    // One instance per open record. Never resolve a different leaderboard row on confirmation.
    internal sealed class ReplayChallenge
    {
        readonly Ghost _ghost;
        readonly ReplayReview _review;
        readonly PlayerProfile _owner;
        readonly Action _pause, _launch, _learn;
        readonly Label _title, _details, _message;
        readonly Button _action, _cancel;
        readonly RecordRaid.Issue _issue;
        bool _confirming, _closed;
        internal readonly VisualElement Root = MenuSkin.Card(10);

        internal ReplayChallenge(Ghost ghost, PlayerProfile owner, ReplayReview review, Action pause, Action launch, Action learn)
        {
            _ghost = ghost;
            _review = review;
            _owner = owner;
            _pause = pause;
            _launch = launch;
            _learn = learn;
            _issue = RecordRaid.Check(ghost);
            Root.name = "replay-record";
            Root.style.marginBottom = 12;
            Root.style.borderLeftWidth = 4;
            Root.style.borderLeftColor = Theme.Gold;
            Root.style.flexShrink = 0;
            Label Line(float size, Color ink, bool bold)
            {
                var line = Ui.Text("", size, ink, bold);
                line.enableRichText = false;
                line.style.whiteSpace = WhiteSpace.Normal;
                line.style.marginBottom = 5;
                Root.Add(line);
                return line;
            }
            _title = Line(16, Theme.Gold, true);
            _title.name = "replay-record-title";
            _details = Line(14, Theme.Text, false);
            _message = Line(14, MenuSkin.Muted, false);
            _message.name = "replay-record-message";
            Button Add(string id, Action action, ButtonKind kind)
            {
                var button = MenuSkin.Button("", action, kind, 14);
                button.name = "gamepad-replay-" + id;
                button.style.whiteSpace = WhiteSpace.Normal;
                button.style.minHeight = 38;
                button.style.marginTop = 4;
                Root.Add(button);
                return button;
            }
            _action = Add("raid", Activate, ButtonKind.Primary);
            _cancel = Add("cancel-raid", () => Cancel(), ButtonKind.Ghost);
            Refresh();
        }

        GameMode Mode => _ghost.IsCoop ? GameMode.Coop : GameMode.Classic;

        internal void Refresh()
        {
            var file = _ghost.Replay;
            bool english = LocalizationService.Language == "en";
            string who = _ghost.Source == "self" ? T("Your record", "Ваш рекорд") : _ghost.Name;
            _title.text = $"{who} · {ReplayText.Points(_ghost.Score)}";
            _details.text = RecordFilters.BoardTitle(file.mapPath, file.map) + " · " + ModeTabs.Title(Mode);
            if (_issue == RecordRaid.Issue.None)
            {
                _details.text += " · " + ScenarioMenuLocalization.Title((ScenarioKind)file.start.config.Scenario);
                if (file.IsCoop) _details.text += " · " + CoopDifficultyText.Title(file.start.config.CoopDifficulty);
            }
            bool open = ModeAccess.Open(_owner, Mode);
            if (!open) _confirming = false;
            _message.text = _issue != RecordRaid.Issue.None ? RecordRaid.Message(_issue) :
                !open ? ModeAccess.Step(_owner, Mode) :
                _confirming ? T($"Take seat {file.authorSeat + 1} of {file.players.Length} and play from the beginning with the same deal?",
                    $"Занять место {file.authorSeat + 1} из {file.players.Length} и начать партию с той же раздачей?") : "";
            Ui.Show(_message, _message.text.Length > 0);
            _action.text = !open ? ModeTour.UnlockCaption :
                _confirming ? T("Start raid", "Начать рейд") : GhostBannerText.Raid(_ghost.Source == "self", english);
            _cancel.text = T("Keep watching", "К просмотру");
            Ui.Show(_action, _issue == RecordRaid.Issue.None && (!open || _review.CanLaunch(file)));
            Ui.Show(_cancel, _confirming);
        }

        void Activate()
        {
            if (_closed || Root.panel == null || !Root.enabledInHierarchy || _issue != RecordRaid.Issue.None) return;
            if (RecordRaid.Check(_ghost) != RecordRaid.Issue.None) { Invalidate(); return; }
            if (ModeAccess.Open(_owner, Mode) && !_review.CanLaunch(_ghost.Replay)) return;
            _pause();
            if (!ModeAccess.Open(_owner, Mode))
            {
                _closed = true;
                _learn();
                return;
            }
            if (!_confirming)
            {
                _confirming = true;
                Refresh();
                _cancel.Focus();
                return;
            }
            _closed = true;
            _launch();
        }

        internal bool Cancel()
        {
            if (_closed || !_confirming) return false;
            _confirming = false;
            Refresh();
            _action.Focus();
            return true;
        }

        internal void Invalidate()
        {
            _closed = true;
            _confirming = false;
            Ui.Show(Root, false);
        }
    }
}
