using System;
using System.IO;
using CityHighways.Core;
using UnityEngine;

namespace CityHighways.Presentation
{
    [Serializable]
    public class SaveFile
    {
        public GameSetup setup;
        public GameSaveData game;
        public string savedAt;
        public string matchId;

        internal string MatchKey => !string.IsNullOrEmpty(matchId) ? matchId :
            "legacy-" + MatchJournal.Fingerprint(JsonUtility.ToJson(game));
        public float playSeconds;
        public CoopAssignment[] coopAssignments;
    }

    /// <summary>
    /// Автосохранение незаконченной партии в файл cityhighways_save.json
    /// (Windows: %USERPROFILE%\AppData\LocalLow\&lt;компания&gt;\&lt;игра&gt;).
    /// </summary>
    public static class SaveSystem
    {
        static string SavePath => Path.Combine(Application.persistentDataPath, "cityhighways_save.json");

        public static bool HasSave => File.Exists(SavePath);

        static string PathFor(GameSetup setup) => setup != null && setup.IsCampaign
            ? CampaignStorage.CheckpointPath(setup.campaignOwner) : SavePath;

        // Practice flags are transient: never serialize them into an ordinary checkpoint.
        public static bool AllowsCheckpoint(GameSetup setup) => setup == null || (!setup.practice && !setup.tutorial);

        public static void Save(GameSetup setup, Game game, float playSeconds, CoopAssignment[] assignments = null, string matchId = null) =>
            TrySave(setup, game, playSeconds, assignments, matchId);

        internal static bool TrySave(GameSetup setup, Game game, float playSeconds, CoopAssignment[] assignments, string matchId)
        {
            if (!AllowsCheckpoint(setup) || game == null || game.Phase == GamePhase.GameOver) return false;
            try
            {
                var file = new SaveFile
                {
                    matchId = matchId,
                    setup = setup,
                    game = game.CreateSave(),
                    coopAssignments = game.IsCooperative ? assignments : null,
                    savedAt = DateTime.Now.ToString("dd.MM.yyyy HH:mm"),
                    playSeconds = playSeconds
                };

                // Пишем во временный файл и подменяем: если игру закроют посреди записи, старое сохранение уцелеет.
                SaveFileStorage.Write(PathFor(setup), file);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Не удалось сохранить партию: " + e.Message);
                return false;
            }
        }

        public static SaveFile Load()
        {
            var file = Read(SavePath, null);
            return file != null && Profiles.Paid(Profiles.Book, file.MatchKey) ? null : file;
        }

        public static SaveFile LoadCampaign(string owner)
        {
            if (!CampaignStorage.ValidOwner(owner)) return null;
            return Read(CampaignStorage.CheckpointPath(owner), owner);
        }

        static SaveFile Read(string path, string owner)
        {
            try
            {
                return SaveFileStorage.Read(path, owner);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Не удалось прочитать сохранение: " + e.Message);
                return null;
            }
        }

        internal static bool HasBackup => File.Exists(SaveFileStorage.BackupPath(SavePath));

        internal static SaveFileStorage.Recovery PreviewRecovery()
        {
            try
            {
                var recovery = new SaveFileStorage.Recovery(SavePath);
                return Profiles.Paid(Profiles.Book, recovery.Preview.MatchKey) ? null : recovery;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Не удалось проверить резервную копию: " + e.Message);
                return null;
            }
        }

        internal static bool TryRecover(SaveFileStorage.Recovery recovery)
        {
            if (recovery == null) return false;
            try
            {
                recovery.Apply(key => Profiles.Paid(Profiles.Book, key));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Не удалось восстановить партию: " + e.Message);
                return false;
            }
        }

        // Из меню можно удалить только тот обычный слот, который видел игрок.
        internal static bool DeleteIfUnchanged(string path, SaveFile displayed)
        {
            if (displayed?.setup == null || displayed.setup.IsCampaign || !AllowsCheckpoint(displayed.setup))
                return false;
            var current = SaveFileStorage.Read(path, null);
            if (current == null || !string.Equals(JsonUtility.ToJson(current),
                JsonUtility.ToJson(displayed), StringComparison.Ordinal)) return false;
            SaveFileStorage.Delete(path);
            return true;
        }

        internal static bool TryDiscardDisplayed(SaveFile displayed)
        {
            try { return DeleteIfUnchanged(SavePath, displayed); }
            catch (Exception e)
            {
                Debug.LogWarning("Не удалось удалить сохранение: " + e.Message);
                return false;
            }
        }

        public static void Delete(GameSetup setup = null)
        {
            if (!AllowsCheckpoint(setup)) return;
            try
            {
                string path = PathFor(setup);
                SaveFileStorage.Delete(path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Не удалось удалить сохранение: " + e.Message);
            }
        }
    }
}
