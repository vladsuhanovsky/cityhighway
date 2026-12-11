using System;
using CityHighways.Core;
using UnityEngine;

namespace CityHighways.Presentation
{
    public sealed partial class MagnateView
    {
        internal void EnablePreviewCheckpointing()
        {
            if (!_setup.IsMagnateEconomyPreview || _previewOwner == null) return;
            _previewStorageReady = true;
            AutoSavePreviewRound();
        }

        bool PreviewStable => _animating == null && _game.LastReport == _shownReport;

        bool CanSavePreview() => MagnatePreviewPersistence.CanSave(_setup, _game, _previewOwner,
            MagnatePreviewPersistence.CurrentOwner(), _previewStorageReady, !PreviewStable);

        // Only capture after the synchronous game command and bot decision
        // have returned, never from Log/StateChanged or mid-animation.
        bool TrySavePreview(bool notify)
        {
            if (!_setup.IsMagnateEconomyPreview || !_previewStorageReady) return false;
            try
            {
                if (!CanSavePreview())
                {
                    if (notify) Toast(En ? "Cannot save now. Finish movement or check your active profile."
                        : "Сейчас сохранить нельзя. Дождитесь окончания движения или проверьте профиль.", 4f);
                    return false;
                }
                var path = MagnateCheckpointStorage.PathFor(Application.persistentDataPath, _previewOwner);
                var data = MagnateCheckpointStorage.Capture(_previewOwner, _game,
                    (MagnateBotRandom)_botRandom, _time, true);
                MagnateCheckpointStorage.Write(path, _previewOwner, data);
                if (notify) Toast(En ? "Preview saved." : "Тестовая партия сохранена.");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Magnate preview save: " + ex.Message);
                if (notify) Toast(En ? "Save failed. Previous checkpoint was not discarded."
                    : "Не удалось сохранить. Предыдущее сохранение не удалено.", 5f);
                return false;
            }
        }

        // Initial stable state and at most one attempt per new round. Avoid
        // validating and rotating the entire journal on every UI frame/action.
        void AutoSavePreviewRound()
        {
            if (!_previewStorageReady || _previewAutosaveRound == _game.Round || !PreviewStable) return;
            _previewAutosaveRound = _game.Round;
            TrySavePreview(true);
        }

        internal void SavePreviewOnSuspend()
        {
            if (_previewStorageReady && _game.Phase != MagnatePhase.GameOver)
                TrySavePreview(false);
        }

        void FinishPreviewCheckpoint()
        {
            if (!_previewStorageReady || _previewOwner != MagnatePreviewPersistence.CurrentOwner()) return;
            try
            {
                if (!MagnatePreviewPersistence.Finish(Application.persistentDataPath, _previewOwner, _game))
                    Debug.LogWarning("Magnate preview checkpoint retained: it does not belong to this completed run.");
            }
            catch (Exception ex) { Debug.LogWarning("Magnate preview checkpoint retained: " + ex.Message); }
        }

        void SavePreviewAndExit()
        {
            if (!TrySavePreview(true)) return;
            ClosePopup(false);
            _app.ShowMenu();
        }
    }
}
