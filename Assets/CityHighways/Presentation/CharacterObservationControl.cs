using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>Shared Classic/Magnate control. Only present when an actual local city avatar
    /// or its local route pedestrian is visible; no action dispatch or modal.</summary>
    public sealed class CharacterObservationControl : VisualElement
    {
        readonly MapView map;
        readonly Button toggle, portraitButton, captureButton;
        readonly Label photoStatus;
        readonly VisualElement portrait, image;
        City3DScene currentCity;
        RenderTexture shownTexture;
        bool portraitOpen;
        float portraitYaw = 35f, portraitZoom = 1f;
        readonly VisualElement walkCommands;
        readonly Button pauseWalk, reverseWalk;
        GameObject target;
        int routeVersion;
        bool dressed, lastDressed, lastPaused;
        string language;
        bool lastActive;

        public CharacterObservationControl(MapView map)
        {
            this.map = map;
            name = "character-observation";
            style.marginTop = 4f;
            toggle = Ui.Button("", Toggle, ButtonKind.Secondary, 13f);
            toggle.name = "character-observation-toggle";
            toggle.style.minHeight = 32f;
            Add(toggle);
            walkCommands = Ui.Row();
            pauseWalk = Ui.Button("", () =>
            {
                if (CanControlWalk) currentCity.ToggleWalkPause();
                UpdateLabel();
            }, ButtonKind.Secondary, 12f);
            reverseWalk = Ui.Button("", () =>
            {
                if (CanControlWalk) currentCity.ReverseWalk();
            }, ButtonKind.Secondary, 12f);
            pauseWalk.name = "character-walk-pause";
            reverseWalk.name = "character-walk-reverse";
            pauseWalk.style.flexGrow = reverseWalk.style.flexGrow = 1f;
            walkCommands.Add(pauseWalk);
            walkCommands.Add(reverseWalk);
            Add(walkCommands);
            Ui.Show(walkCommands, false);
            portraitButton = Ui.Button(LocalizationService.Get("character.observation.closeup"), TogglePortrait, ButtonKind.Secondary, 13f);
            portraitButton.name = "character-closeup-toggle";
            Add(portraitButton);
            portrait = new VisualElement { name = "character-closeup-panel" };
            portrait.style.width = 220f;
            portrait.style.backgroundColor = Theme.PanelGlass;
            Ui.Padding(portrait, 6f, 6f);
            Ui.Radius(portrait, 8f);
            image = new VisualElement();
            image.style.height = 138f;
            image.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            portrait.Add(image);
            var row = Ui.Row();
            void Action(string label, System.Action action)
            {
                var button = Ui.Button(label, action, ButtonKind.Secondary, 13f);
                button.style.flexGrow = 1f;
                row.Add(button);
            }
            Action("←", () => portraitYaw -= 30f);
            Action("→", () => portraitYaw += 30f);
            Action("−", () => portraitZoom = Mathf.Max(.8f, portraitZoom - .1f));
            Action("+", () => portraitZoom = Mathf.Min(1.4f, portraitZoom + .1f));
            portrait.Add(row);
            captureButton = Ui.Button(LocalizationService.Get("character.photo.capture"), Capture, ButtonKind.Secondary, 13f);
            captureButton.name = "character-photo-capture";
            captureButton.SetEnabled(false);
            portrait.Add(captureButton);
            photoStatus = Ui.Text("", 11f, Theme.TextDim);
            photoStatus.style.whiteSpace = WhiteSpace.Normal;
            portrait.Add(photoStatus);
            Add(portrait);
            Ui.Show(portrait, false);
            RegisterCallback<DetachFromPanelEvent>(_ => Sync(null));
            Ui.Show(this, false);
        }

        bool CanControlWalk => map.IsObservingCharacter && map.CanObserveCharacter && target != null &&
            currentCity?.WalkObservationTarget == target && currentCity.WalkRouteVersion == routeVersion;

        void Toggle()
        {
            if (map.IsObservingCharacter)
            {
                map.EndCharacterObservation(true);
                currentCity?.ResumeAutomaticWalk();
            }
            else if (target != null && currentCity?.WalkObservationTarget == target && currentCity.WalkRouteVersion == routeVersion)
                map.BeginCharacterObservation(target.transform.position);
            UpdateLabel();
        }

        void TogglePortrait()
        {
            if (portraitOpen) { ClosePortrait(); return; }
            if (!dressed || currentCity == null) return;
            portraitOpen = true;
            SyncPortrait();
        }

        void Capture()
        {
            if (!portraitOpen || currentCity == null || !currentCity.CanCaptureCharacterPhoto) return;
            bool saved = currentCity.TryCaptureCharacterPhoto(out var path);
            photoStatus.text = saved ? LocalizationService.Get("character.photo.saved") :
                LocalizationService.Get("character.photo.failed");
            photoStatus.tooltip = saved ? path : CharacterPhoto.Folder;
        }

        void SyncPortrait()
        {
            if (!portraitOpen) return;
            if (currentCity == null || !dressed ||
                !currentCity.TryShowCharacterCloseup(portraitYaw, portraitZoom, out var texture))
            { ClosePortrait(); return; }
            if (shownTexture != texture)
            {
                shownTexture = texture;
                image.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(texture));
            }
            captureButton.text = LocalizationService.Get("character.photo.capture");
            captureButton.SetEnabled(currentCity.CanCaptureCharacterPhoto);
            Ui.Show(portrait, true);
            portraitButton.text = LocalizationService.Get("character.observation.close_closeup");
        }

        void ClosePortrait()
        {
            portraitOpen = false;
            captureButton.SetEnabled(false);
            photoStatus.text = "";
            photoStatus.tooltip = "";
            image.style.backgroundImage = StyleKeyword.None;
            shownTexture = null;
            Ui.Show(portrait, false);
            currentCity?.CloseCharacterCloseup();
            portraitButton.text = LocalizationService.Get("character.observation.closeup");
        }

        public void Sync(City3DScene city)
        {
            if (!ReferenceEquals(currentCity, city))
            {
                map.EndCharacterObservation(true);
                currentCity?.ResumeAutomaticWalk();
                ClosePortrait();
                currentCity = city;
                target = null;
            }
            var next = city != null && ProfileRenderVisibility.IsParentVisible(this) && map.CanObserveCharacter
                ? city.WalkObservationTarget : null;
            int version = city?.WalkRouteVersion ?? 0;
            if (next == null || next != target || version != routeVersion)
            {
                map.EndCharacterObservation(true);
                if (target != null || lastActive) city?.ResumeAutomaticWalk();
                if (portraitOpen) ClosePortrait();
            }
            routeVersion = version;
            target = next;
            dressed = target != null && city.HasProfileWalker;
            if (map.IsObservingCharacter) map.UpdateCharacterObservation(target.transform.position);
            else if (lastActive) city?.ResumeAutomaticWalk();
            if ((style.display == DisplayStyle.None) == (target != null)) Ui.Show(this, target != null);
            if (portraitOpen) SyncPortrait();
            else if (language != LocalizationService.Language || lastDressed != dressed)
                portraitButton.text = LocalizationService.Get("character.observation.closeup");
            UpdateLabel();
        }

        void UpdateLabel()
        {
            string current = LocalizationService.Language;
            bool active = map.IsObservingCharacter;
            bool paused = active && currentCity != null && currentCity.WalkPaused;
            if (language == current && lastActive == active && lastDressed == dressed && lastPaused == paused) return;
            lastDressed = dressed;
            lastPaused = paused;
            Ui.Show(walkCommands, active);
            Ui.Show(portraitButton, dressed);
            pauseWalk.text = LocalizationService.Get(paused ? "character.walk.resume" : "character.walk.pause");
            reverseWalk.text = LocalizationService.Get("character.walk.reverse");
            language = current;
            lastActive = active;
            toggle.text = LocalizationService.Get(active ? "character.observation.return" :
                dressed ? "character.observation.find" : "character.walk.follow");
            toggle.tooltip = LocalizationService.Get(active ? "character.observation.return_hint" :
                dressed ? "character.observation.find_hint" : "character.walk.follow_hint");
        }
    }
}
