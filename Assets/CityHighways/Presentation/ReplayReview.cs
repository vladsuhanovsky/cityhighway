using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CityHighways.Core;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // Private reconstruction of a recording. No profile writes, rewards, bots, network or HUD.
    // Positions refer to the number of applied commands, like ReplayView's slider.
    internal sealed class ReplayReview
    {
        internal enum Result { Reading, Complete, Unfinished, InvalidCommand, ScoreMismatch, UnknownAuthor, Incompatible }

        readonly ReplayFile _file;
        readonly List<int> _starts = new List<int>();
        readonly List<int> _scores = new List<int> { 0 };
        Game _game;
        int _author;
        int[] _totals;
        bool _won;
        int _turns;

        internal Result State { get; private set; }
        internal int Position { get; private set; }
        internal int Count => _starts.Count;
        internal int Total => _file?.Actions ?? 0;
        internal bool Done => State != Result.Reading;

        internal ReplayReview(ReplayFile file, CityMap map)
        {
            _file = file;
            if (file?.start?.players == null || file.start.config == null || file.history == null ||
                file.Actions > Replays.MaxCloudReplayActions || map == null)
            {
                Finish(Result.Incompatible);
                return;
            }
            _author = file.authorSeat;
            try
            {
                var start = file.start;
                var characters = start.characters?.Select(value => (CharacterKind)value).ToArray();
                _game = new Game(map, start.players, start.config, start.seed, characters);
                NoteRound();
                if (Total == 0) Finish(Result.Unfinished);
            }
            catch (Exception) { Finish(Result.Incompatible); }
        }

        void NoteRound()
        {
            if (_game.Phase == GamePhase.SetupContracts || _game.Phase == GamePhase.GameOver) return;
            int round = (_game.TurnNumber - 1) / _game.Players.Count + 1;
            if (round <= _starts.Count) return;
            _starts.Add(Position);
            if (_author < 0 || _author >= _game.Players.Count) return;
            var player = _game.Players[_author];
            _scores.Add(player.RoadPoints + player.GoalPoints + player.LuckPoints);
        }

        // Bound both the command count and elapsed work on the Unity main thread.
        internal void Advance(int limit = 48)
        {
            if (Done || limit <= 0) return;
            long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 500;
            try
            {
                do
                {
                    if (_game.Phase == GamePhase.GameOver || !_game.Execute(_file.history[Position]).Success)
                    {
                        Finish(Result.InvalidCommand);
                        return;
                    }
                    Position++;
                    NoteRound();
                } while (Position < Total && --limit > 0 && Stopwatch.GetTimestamp() < deadline);
                if (Position < Total) return;
                if (_game.Phase != GamePhase.GameOver || _game.Result == null)
                {
                    Finish(Result.Unfinished);
                    return;
                }
                _totals = _game.Result.Ranking.OrderBy(p => p.PlayerIndex).Select(p => p.Total).ToArray();
                _won = _game.Result.Winners.Any(p => p.PlayerIndex == _author);
                _turns = _game.TurnNumber;
                Finish(_author < 0 || _author >= _totals.Length ? Result.UnknownAuthor :
                    MatchesResult(_file) ? Result.Complete : Result.ScoreMismatch);
            }
            catch (Exception)
            {
                Finish(Position < Total ? Result.InvalidCommand : Result.Incompatible);
            }
        }

        void Finish(Result state)
        {
            State = state;
            _game = null;
        }

        bool MatchesResult(ReplayFile file) => _totals != null && file.scores != null &&
            _author >= 0 && _author < _totals.Length && _author == file.authorSeat &&
            file.authorScore == _totals[_author] && file.won == _won && file.turns == _turns &&
            _totals.SequenceEqual(file.scores);

        internal bool CanLaunch(ReplayFile file) => State == Result.Complete &&
            ReferenceEquals(file, _file) && file.Actions == Position && MatchesResult(file);

        // A legacy partial recording may be studied but cannot start a raid.
        internal int[] Timeline() => (State == Result.Complete || State == Result.Unfinished) &&
            _scores.Count > 1 ? _scores.ToArray() : null;

        internal int RoundAt(int position)
        {
            int index = _starts.BinarySearch(position);
            return index < 0 ? ~index : index + 1;
        }

        internal int StartOf(int round) => round > 0 && round <= Count ? _starts[round - 1] : -1;

        internal string Status => State switch
        {
            Result.Reading => T($"Checking moves · {Position}/{Total}", $"Проверяем ходы · {Position}/{Total}"),
            Result.Complete => T("Result matches the replay", "Результат совпал с записью"),
            Result.InvalidCommand => T($"Cannot replay action {Position + 1}.", $"Не удалось повторить действие {Position + 1}."),
            Result.UnknownAuthor => T("Replay only · unknown author seat", "Только просмотр · место автора неизвестно"),
            Result.ScoreMismatch => T("The final result differs from the record.", "Итог партии расходится с рекордом."),
            Result.Unfinished => T("This recording ends before the match is over.", "Запись обрывается до конца партии."),
            _ => T("Cannot reproduce this match.", "Не удалось воспроизвести партию.")
        };
    }
}
