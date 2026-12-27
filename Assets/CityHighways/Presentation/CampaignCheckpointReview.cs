using System;
using System.IO;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // Full model load is reserved for explicit inspection, never for a menu refresh.
    internal sealed class CampaignCheckpointReview
    {
        internal readonly CampaignMission Mission;
        internal readonly int Turn;
        internal readonly string Match;
        readonly string _time, _goal, _contracts, _roads, _orders, _roles;
        readonly int _due;
        readonly bool _danger;
        readonly bool _missing;
        internal bool Available => Mission != null;

        internal static bool Supported(SaveFile file, string owner, string active, int completed) =>
            CampaignMenuPolicy.CanResume(file, owner, active, completed) && SaveSystem.AllowsCheckpoint(file.setup) &&
            file.game.version >= GameSaveData.OldestSupportedVersion && file.game.version <= GameSaveData.CurrentVersion &&
            file.game.phase != (int)GamePhase.GameOver;

        internal static string TimeLine(SaveFile file)
        {
            string turn = T("Turn ", "Ход ") + file.game.turnNumber;
            string time = DateTime.TryParseExact(file.savedAt, "dd.MM.yyyy HH:mm",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var saved)
                ? " · " + saved.ToString("dd.MM.yyyy HH:mm") : "";
            float seconds = file.playSeconds;
            string duration = seconds >= 60 && seconds < int.MaxValue
                ? " · " + (int)(seconds / 60) + T(" min", " мин") : "";
            return turn + time + duration;
        }

        internal static CampaignCheckpointReview Read(string path, string owner, int completed)
        {
            if (!File.Exists(path)) return new CampaignCheckpointReview(true);
            try
            {
                var file = SaveFileStorage.Read(path, owner);
                if (Supported(file, owner, owner, completed))
                {
                    var game = Game.Load(CityHighwaysApp.LoadMap(file.setup.mapResourcePath), file.game);
                    if (game.Phase != GamePhase.GameOver && game.IsCooperative == file.setup.cooperative)
                        return new CampaignCheckpointReview(file, game);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Campaign checkpoint preview: " + ex.Message);
            }
            return new CampaignCheckpointReview(false);
        }

        CampaignCheckpointReview(bool missing) { _missing = missing; }

        CampaignCheckpointReview(SaveFile file, Game game)
        {
            Mission = CampaignCatalog.Find(file.setup.campaignMission);
            Match = file.matchId;
            Turn = game.TurnNumber;
            _time = TimeLine(file);
            _goal = LiveGoal(Mission, game);
            var progress = new CampaignMissionPanel.Progress(Mission, game);
            string scope = Mission.Coop ? T("Team contracts", "Контракты команды") : T("Your contracts", "Ваши контракты");
            _contracts = scope + $" · {progress.Completed}/{progress.Completed + progress.Remaining}";
            var player = game.Players[0];
            int bridges = player.Roads.Count(r => r.IsBridge);
            _roads = T($"Pieces left {player.RoadPieces} · Bridges built {bridges}",
                $"Осталось участков {player.RoadPieces} · Мосты {bridges}");
            if (!Mission.Coop) return;
            _orders = T($"Orders {game.OrdersDone}/{game.OrdersTarget} · Crisis {game.Crisis}/{game.CrisisMax}",
                $"Заказы {game.OrdersDone}/{game.OrdersTarget} · Кризис {game.Crisis}/{game.CrisisMax}");
            _due = game.NextCrisis.Due;
            _danger = game.NextCrisis.AtLimit;
            var plan = new CoopOrderPlan();
            plan.Restore(file.coopAssignments, game.Players.Count, game.CityOrders.Select(o => o.Contract.Id));
            int leads = game.CityOrders.Count(o => plan.Seat(o.Contract.Id, false) >= 0);
            int helpers = game.CityOrders.Count(o => plan.Seat(o.Contract.Id, true) >= 0);
            _roles = T($"Leads {leads} · Helpers {helpers}", $"Ведущих {leads} · Помощников {helpers}");
        }

        internal static string Difference(CampaignCheckpointReview current, CampaignCheckpointReview backup)
        {
            if (!current.Available || !backup.Available) return null;
            if (current.Mission.Id != backup.Mission.Id) return T("These are different missions.", "В копиях разные миссии.");
            if (string.IsNullOrEmpty(current.Match) || string.IsNullOrEmpty(backup.Match)) return null;
            if (current.Match != backup.Match) return T("These are different attempts.", "Это разные попытки пройти миссию.");
            if (current.Turn == backup.Turn) return T("Same turn. Actions or roles may differ.",
                "Один и тот же ход. Действия или назначения могут отличаться.");
            return backup.Turn < current.Turn
                ? T($"Restoring goes back from turn {current.Turn} to {backup.Turn}.",
                    $"После восстановления ход изменится с {current.Turn} на {backup.Turn}.")
                : T("The backup is further ahead.", "В резервной копии сделано больше ходов.");
        }

        internal VisualElement Card(bool backup)
        {
            var card = MenuSkin.Card(12);
            card.name = backup ? "campaign-backup" : "campaign-primary";
            card.style.flexBasis = 285;
            card.style.flexGrow = 1;
            card.style.minWidth = 0;
            card.style.marginRight = 5;
            card.style.marginBottom = 6;
            card.style.backgroundColor = MenuSkin.Inset;
            var accent = backup ? Theme.Gold : GameColors.Success;
            card.style.borderTopColor = Available ? accent : Theme.TextDim;
            card.style.borderTopWidth = 3;
            void Line(string message, Color color, int size = 14, bool bold = false)
            {
                var label = Ui.Text(message, size, color, bold);
                label.enableRichText = false;
                label.style.whiteSpace = WhiteSpace.Normal;
                label.style.marginBottom = 5;
                card.Add(label);
            }
            Line(backup ? T("Backup", "Резервная копия") : T("Current checkpoint", "Текущее сохранение"),
                Available ? accent : Theme.TextDim, 16, true);
            if (!Available)
            {
                Line(_missing ? T("No file", "Файла нет") :
                    T("Cannot load this file for the current profile.", "Файл не удалось загрузить для этого профиля."),
                    _missing ? Theme.TextDim : Theme.Danger);
                return card;
            }
            Line($"{CampaignCatalog.Index(Mission.Id) + 1:00} · " + MissionTitle(Mission), Theme.Text, 16, true);
            Line(_time, Theme.TextDim);
            Line(_goal, Theme.Gold, 14, true);
            Line(_contracts, Theme.Text);
            Line(_roads, Theme.Text);
            if (Mission.Coop)
            {
                Line(_orders, _danger ? Theme.Danger : Theme.Text, 14, true);
                Line(_roles, Theme.Text);
                if (_due > 0) Line(T($"Orders due this round · {_due}", $"Истекают в этом круге · {_due}"), Theme.Gold);
            }
            return card;
        }
    }
}
