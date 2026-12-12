using System.IO;

namespace CityHighways.Presentation
{
    // A readable save is not the same as an empty slot. In particular, a
    // missing/corrupt primary must never cause the campaign menu to silently
    // offer a fresh mission over recoverable progress.
    public static class CampaignMenuPolicy
    {
        public enum MissionState { Locked, Available, Completed }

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

        public static bool CanResume(SaveFile file, string owner, string activeOwner, int completed)
        {
            return file?.setup != null && CampaignStorage.ValidOwner(owner) && owner == activeOwner &&
                file.setup.campaignOwner == owner && CampaignCatalog.Unlocked(file.setup.campaignMission, completed) &&
                CampaignCatalog.Find(file.setup.campaignMission)?.Matches(file.setup) == true;
        }
    }
}
