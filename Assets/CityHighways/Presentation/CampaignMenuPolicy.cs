using System.IO;

namespace CityHighways.Presentation
{
    // A readable save is not the same as an empty slot. In particular, a
    // missing/corrupt primary must never cause the campaign menu to silently
    // offer a fresh mission over recoverable progress.
    public static class CampaignMenuPolicy
    {
        public enum MissionState { Locked, Available, Completed }

        internal static (int finished, int total, int gold) ChapterProgress(bool coop, int completed, int[] medals)
        {
            int finished = 0, total = 0, gold = 0;
            for (int i = 0; i < CampaignCatalog.All.Count; i++)
            {
                if (CampaignCatalog.All[i].Coop != coop) continue;
                total++;
                if (i >= completed) continue;
                finished++;
                if (medals != null && i < medals.Length && medals[i] == 3) gold++;
            }
            return (finished, total, gold);
        }

        internal static int MedalCount(int[] medals, int completed, int tier)
        {
            if (medals == null || tier < 1 || tier > 3) return 0;
            int count = 0;
            for (int i = 0; i < completed && i < medals.Length; i++)
                if (medals[i] == tier) count++;
            return count;
        }

        // Mission progress, the checkpoint slot and mode access are independent.
        internal enum BriefingAction { Unavailable, Checkpoint, PreviousMission, Exercises, Training, Launch }

        internal static BriefingAction NextAction(CampaignMission mission, int completed, bool slotExists,
            string owner, string activeOwner, PlayerProfile player)
        {
            if (mission == null || player == null || !CampaignStorage.ValidOwner(owner) || owner != activeOwner ||
                completed < 0 || completed > CampaignCatalog.All.Count || CampaignCatalog.Index(mission.Id) < 0)
                return BriefingAction.Unavailable;
            if (slotExists) return BriefingAction.Checkpoint;
            if (State(mission.Id, completed) == MissionState.Locked) return BriefingAction.PreviousMission;
            var mode = mission.Coop ? GameMode.Coop : GameMode.Classic;
            if (ModeAccess.Open(player, mode)) return BriefingAction.Launch;
            return ModeAccess.Ready(player, mode) ? BriefingAction.Training : BriefingAction.Exercises;
        }

        public static MissionState State(string id, int completed)
        {
            if (!CampaignCatalog.Unlocked(id, completed)) return MissionState.Locked;
            return CampaignCatalog.Index(id) < completed ? MissionState.Completed : MissionState.Available;
        }

        public static CampaignMission ResultMission(string id, bool passed, bool saved, bool next)
        {
            int index = CampaignCatalog.Index(id);
            if (index < 0 || (passed && !saved)) return null;
            if (!next) return CampaignCatalog.All[index];
            return passed && index + 1 < CampaignCatalog.All.Count ? CampaignCatalog.All[index + 1] : null;
        }

        public static bool SlotExists(string path) =>
            !string.IsNullOrEmpty(path) && (File.Exists(path) || File.Exists(SaveFileStorage.BackupPath(path)));

        public static bool CanLaunch(string id, int completed, bool slotExists, string owner, string activeOwner) =>
            !slotExists && CampaignStorage.ValidOwner(owner) && owner == activeOwner &&
            State(id, completed) != MissionState.Locked;

        // Older snapshot-only saves lack a replay header. When one exists the seed must match.
        public static bool MatchesMission(SaveFile file)
        {
            if (file?.setup == null || file.game == null) return false;
            var mission = CampaignCatalog.Find(file.setup.campaignMission);
            return mission != null && mission.Matches(file.setup) &&
                (file.game.start == null || file.game.start.seed == mission.Seed);
        }

        public static bool CanResume(SaveFile file, string owner, string activeOwner, int completed)
        {
            return file?.setup != null && CampaignStorage.ValidOwner(owner) && owner == activeOwner &&
                file.setup.campaignOwner == owner && CampaignCatalog.Unlocked(file.setup.campaignMission, completed) &&
                MatchesMission(file);
        }
    }
}
