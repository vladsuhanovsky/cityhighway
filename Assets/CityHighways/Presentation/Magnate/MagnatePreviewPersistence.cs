using System;
using System.IO;
using System.Linq;
using CityHighways.Core;
using UnityEngine;

namespace CityHighways.Presentation
{
    // Deliberately limited to the no-rewards economy preview. Ordinary
    // Magnate and Classic have no dependency on this session adapter.
    public static class MagnatePreviewPersistence
    {
        public static string CurrentOwner(bool create = false) => CampaignStorage.Owner(Profiles.Active, create);

        public static bool HasSlot(string root, string owner)
        {
            if (!CampaignStorage.ValidOwner(owner)) return false;
            string path = MagnateCheckpointStorage.PathFor(root, owner);
            return File.Exists(path) || File.Exists(MagnateCheckpointStorage.BackupPath(path));
        }

        public static bool HasBackup(string root, string owner) =>
            CampaignStorage.ValidOwner(owner) && File.Exists(MagnateCheckpointStorage.BackupPath(
                MagnateCheckpointStorage.PathFor(root, owner)));

        public static bool IsPreview(LogisticsGame game)
        {
            if (game == null) return false;
            var c = game.Config;
            return c.OpeningBuildRound && c.TrafficPolicy == MagnateTrafficPolicy.PriorityAdmission &&
                c.ProductionChains && c.ProductionBacklog && c.SpecializedProduction && c.DynamicCityDemand &&
                c.RandomFirstPlayer == game.Players.Any(p => p.IsBot);
        }

        public static bool CanSave(GameSetup setup, LogisticsGame game, string boundOwner, string activeOwner,
            bool sceneReady, bool animationPending)
        {
            return sceneReady && !animationPending && setup != null && setup.IsMagnateEconomyPreview &&
                CampaignStorage.ValidOwner(boundOwner) && boundOwner == activeOwner &&
                IsPreview(game) && game.Phase != MagnatePhase.GameOver &&
                setup.players != null && setup.players.Count == game.Players.Count && setup.players.All(p => p != null) &&
                setup.players.Select(p => p.name).SequenceEqual(game.Players.Select(p => p.Name)) &&
                setup.players.Select(p => p.isBot).SequenceEqual(game.Players.Select(p => p.IsBot));
        }

        // Recreate only the player slots and rule preset of the saved match.
        // Display preferences come from the current local menu; no saved profile
        // or ordinary settings are overwritten, and credit stays disabled.
        public static GameSetup RestoreSetup(MagnateLoadedSession loaded, GameSetup preferences)
        {
            if (loaded == null || !loaded.Data.practice || !IsPreview(loaded.Game))
                throw new InvalidDataException("This is not a resumable economy preview.");
            var setup = new GameSetup
            {
                magnate = true, cooperative = false, practice = true, magnateEconomyPreview = true,
                magnateDifficulty = (int)loaded.Game.Config.Difficulty,
                sound = preferences?.sound ?? true, magnateLayers = preferences?.magnateLayers ?? 109
            };
            foreach (var p in loaded.Game.Players)
                setup.players.Add(new PlayerSlot(p.Name, p.IsBot));
            return setup;
        }

        public static MagnateLoadedSession Read(string root, string owner, bool backup = false)
        {
            string path = MagnateCheckpointStorage.PathFor(root, owner);
            var loaded = backup ? MagnateCheckpointStorage.ReadBackup(path, owner) : MagnateCheckpointStorage.Read(path, owner);
            if (loaded != null && (!loaded.Data.practice || !IsPreview(loaded.Game)))
                throw new InvalidDataException("This slot does not contain an economy preview.");
            return loaded;
        }

        public static string Recover(string root, string owner)
        {
            if (Read(root, owner, true) == null) throw new InvalidDataException("No recoverable preview backup.");
            return MagnateCheckpointStorage.RestoreBackup(MagnateCheckpointStorage.PathFor(root, owner), owner);
        }

        // Only remove a readable snapshot belonging to the exact finished
        // practice run. A damaged or unrelated slot is preserved for recovery.
        public static bool Finish(string root, string owner, LogisticsGame game)
        {
            if (!IsPreview(game) || game.Phase != MagnatePhase.GameOver) return false;
            if (!HasSlot(root, owner)) return true;
            var loaded = Read(root, owner);
            if (loaded == null || loaded.Game.ReportRunId != game.ReportRunId) return false;
            MagnateCheckpointStorage.Discard(root, owner);
            return true;
        }
    }
}
