using System;
using System.Linq;
using CityHighways.Core;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // One in-memory status for the current results dialog. Never retain a payload,
    // a Steam ID or the full server response here. The outbox owns durable retries.
    public sealed class MatchReport
    {
        internal enum Stage { Queued, Sending, Retry, Check, Accepted, Offline, Storage, Invalid, TooLarge, Switched }

        string _key;
        readonly bool _magnate, _personalOnly;
        Stage _stage;
        bool _improved, _closed;
        int _best, _amount;
        string _kind;
        internal Stage State => _stage;
        internal event Action Changed;

        internal MatchReport(string key, bool magnate = false, bool personalOnly = false)
        {
            _key = key;
            _magnate = magnate;
            _personalOnly = personalOnly;
        }

        // A report must describe the game that actually just ended. Replays.Capture
        // has already copied its command history, so a second simulation is unnecessary.
        internal static bool Matches(Game game, ReplayFile file)
        {
            if (game?.Result == null || game.Phase != GamePhase.GameOver ||
                !ReplayLocalSanity.IsReadable(file) || file.Actions == 0 ||
                file.Actions != game.History.Count || file.turns != game.TurnNumber ||
                file.start.seed != game.Seed || file.IsCoop != game.IsCooperative ||
                file.IsCoop != file.start.config.Cooperative ||
                file.start.config.Scenario != game.Config.Scenario ||
                (file.IsCoop && file.start.config.CoopDifficulty != game.Config.CoopDifficulty) ||
                file.players.Length != game.Players.Count || file.authorSeat < 0 ||
                file.humans == null || !file.humans[file.authorSeat] ||
                file.author != file.players[file.authorSeat] ||
                file.authorScore != file.scores[file.authorSeat] ||
                file.authorScore < -100 || file.authorScore > 1000 ||
                file.won != game.Result.Winners.Any(w => w.PlayerIndex == file.authorSeat) ||
                file.start.characters == null || game.StartInfo?.characters == null ||
                !file.start.characters.SequenceEqual(game.StartInfo.characters)) return false;

            foreach (var score in game.Result.Ranking)
            {
                int seat = score.PlayerIndex;
                if (score.Total != file.scores[seat] || file.players[seat] != game.Players[seat].Name ||
                    file.start.players[seat] != file.players[seat]) return false;
            }
            return true;
        }

        internal void Update(string key, Stage stage, SocialCloud.ReportResponse response = null)
        {
            if (_key == null || _key != key || _stage == Stage.Accepted || _stage == Stage.Switched) return;
            if (stage == Stage.Accepted)
            {
                if (response == null) return;
                _best = response.best;
                _improved = response.improved;
                _closed = response.club?.closed == true;
                _amount = response.club?.amount ?? 0;
                _kind = response.club?.kind;
            }
            _stage = stage;
            Changed?.Invoke();
        }

        internal void SwitchAccount()
        {
            _key = _kind = null;
            _best = _amount = 0;
            _stage = Stage.Switched;
            Changed?.Invoke();
        }

        string Contribution()
        {
            if (_personalOnly) return T("Only normal difficulty counts toward the club goal.",
                "В цель клуба идут только партии на обычной сложности.");
            if (_amount <= 0) return _closed ? T("Club goal reached", "Цель клуба выполнена") : "";
            string unit = _kind switch
            {
                "roads" => T("km", "км"),
                "orders" => T("orders", "заказ."),
                "contracts" => T("contracts", "контр."),
                "cargo" => T("deliveries", "груз."),
                "wins" => T("win", "победа"),
                _ => ""
            };
            return T($"Club +{_amount} {unit}", $"Клуб +{_amount} {unit}") +
                (_closed ? T(" · Goal reached", " · Цель выполнена") : "");
        }

        internal string Caption()
        {
            switch (_stage)
            {
                case Stage.Sending: return T("Sending report…", "Отправляем отчёт…");
                case Stage.Retry: return T("Automatic retry · Clubs & friends → Uploads", "Повторим автоматически · «Клубы и друзья» → «Отправка»");
                case Stage.Check: return T("Check report · Clubs & friends → Uploads", "Проверьте отчёт · «Клубы и друзья» → «Отправка»");
                case Stage.Offline: return T("Report not queued · Steam unavailable", "Отчёт не отправлен · Steam недоступен");
                case Stage.Storage: return T("Could not save report to queue", "Не удалось записать отчёт в очередь");
                case Stage.Invalid: return T("Report not sent · Check the replay", "Отчёт не отправлен · Проверьте повтор");
                case Stage.TooLarge: return T("Replay exceeds the upload limit", "Повтор слишком большой для отправки");
                case Stage.Switched: return T("Steam account changed", "Аккаунт Steam изменился");
                case Stage.Accepted:
                    string line = _magnate ? T("Report accepted", "Отчёт принят") :
                        _improved ? T($"New personal best · {_best} pts", $"Новый личный рекорд · {_best} очк.") :
                        T($"Report accepted · Best {_best} pts", $"Отчёт принят · Рекорд {_best} очк.");
                    string club = Contribution();
                    return club.Length > 0 ? line + "  ·  " + club : line;
                default: return T("Report queued", "Отчёт в очереди");
            }
        }

        internal void AddTo(VisualElement parent)
        {
            var line = MenuSkin.Card(9);
            line.name = "match-report";
            line.style.flexShrink = 0;
            line.style.marginTop = 8;
            line.style.borderLeftWidth = 4;
            var caption = Ui.Text("", 15, Theme.Text, true);
            caption.name = "match-report-status";
            caption.enableRichText = false;
            caption.style.whiteSpace = WhiteSpace.Normal;
            line.Add(caption);
            void Refresh()
            {
                caption.text = Caption();
                line.style.borderLeftColor = _stage == Stage.Accepted ? Theme.Gold :
                    _stage == Stage.Check || _stage == Stage.Invalid || _stage == Stage.Storage ||
                    _stage == Stage.TooLarge ? Theme.Danger : MenuSkin.Muted;
            }
            line.RegisterCallback<AttachToPanelEvent>(_ => { Changed += Refresh; Refresh(); });
            line.RegisterCallback<DetachFromPanelEvent>(_ => Changed -= Refresh);
            Refresh();
            parent.Add(line);
        }
    }
}
