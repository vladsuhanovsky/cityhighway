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
        readonly Button fullView, upperView, headView, resetView;
        readonly Button rotateLeft, rotateRight, zoomOut, zoomIn;
        readonly Label photoStatus;
        readonly VisualElement portrait, image;
        City3DScene currentCity;
        RenderTexture shownTexture;
        bool portraitOpen;
        bool previewTarget, lastPreviewTarget;
        float portraitYaw = 35f, portraitZoom = 1f;
        CharacterCloseupFraming portraitFraming = CharacterCloseupFraming.Full;
        readonly VisualElement walkCommands;
        readonly Button pauseWalk, reverseWalk, inspectConstruction, automaticInspection;
        readonly Label inspectionStatus, walkLocation;
        readonly Button nextWalkLocation;
        string lastWalkLocation;
        bool lastWalkOnPad, lastCanChooseLocation;
        GameObject target;
        int routeVersion;
        bool dressed, lastDressed, lastPaused, lastCanInspect, lastInspecting, lastApproaching;
        bool lastAutomatic, lastCanEnableAutomatic;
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
            walkLocation = Ui.Text("", 11f, Theme.TextDim);
            walkLocation.name = "character-walk-location";
            walkLocation.style.whiteSpace = WhiteSpace.Normal;
            Add(walkLocation);
            nextWalkLocation = Ui.Button("", () =>
            {
                if (previewTarget || map.IsObservingCharacter || portraitOpen || target == null ||
                    currentCity?.WalkObservationTarget != target || currentCity.WalkRouteVersion != routeVersion) return;
                currentCity.TryChooseNextWalkLocation();
                UpdateLabel();
            }, ButtonKind.Secondary, 12f);
            nextWalkLocation.name = "character-walk-next-location";
            nextWalkLocation.style.minHeight = 32f;
            nextWalkLocation.style.whiteSpace = WhiteSpace.Normal;
            Add(nextWalkLocation);
            Ui.Show(nextWalkLocation, false);
            Ui.Show(walkLocation, false);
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
            inspectConstruction = Ui.Button("", () =>
            {
                if (!CanControlWalk) return;
                if (currentCity.IsInspectingConstruction) currentCity.CancelConstructionInspection();
                else currentCity.TryBeginConstructionInspection();
                UpdateLabel();
            }, ButtonKind.Secondary, 12f);
            inspectConstruction.name = "character-walk-inspect-construction";
            inspectConstruction.style.minHeight = 32f;
            inspectConstruction.style.whiteSpace = WhiteSpace.Normal;
            Add(inspectConstruction);
            Ui.Show(inspectConstruction, false);
            automaticInspection = Ui.Button("", () =>
            {
                if (!CanControlWalk || !dressed) return;
                currentCity.SetAutomaticInspection(!currentCity.AutomaticInspectionEnabled);
                UpdateLabel();
            }, ButtonKind.Secondary, 12f);
            automaticInspection.name = "character-walk-auto-inspection";
            automaticInspection.style.minHeight = 32f;
            automaticInspection.style.whiteSpace = WhiteSpace.Normal;
            Add(automaticInspection);
            Ui.Show(automaticInspection, false);
            inspectionStatus = Ui.Text("", 11f, Theme.TextDim);
            inspectionStatus.name = "character-walk-inspection-status";
            inspectionStatus.style.whiteSpace = WhiteSpace.Normal;
            Add(inspectionStatus);
            Ui.Show(inspectionStatus, false);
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
            Button Action(string label, string key, System.Action action)
            {
                var button = Ui.Button(label, action, ButtonKind.Secondary, 13f);
                button.name = key;
                button.style.flexGrow = 1f;
                row.Add(button);
                return button;
            }
            rotateLeft = Action("←", "character-photo-left", () => ChangePortrait(portraitYaw - 30f, portraitZoom, portraitFraming));
            rotateRight = Action("→", "character-photo-right", () => ChangePortrait(portraitYaw + 30f, portraitZoom, portraitFraming));
            zoomOut = Action("−", "character-photo-out", () => ChangePortrait(portraitYaw, portraitZoom - .1f, portraitFraming));
            zoomIn = Action("+", "character-photo-in", () => ChangePortrait(portraitYaw, portraitZoom + .1f, portraitFraming));
            portrait.Add(row);
            var frames = Ui.Row();
            frames.style.flexWrap = Wrap.Wrap;
            Button Frame(string key, CharacterCloseupFraming framing)
            {
                var button = Ui.Button("", () => ChangePortrait(portraitYaw, 1f, framing), ButtonKind.Secondary, 12f);
                button.name = "character-photo-" + key;
                button.style.flexGrow = 1f;
                button.style.minHeight = 28f;
                frames.Add(button);
                return button;
            }
            fullView = Frame("full", CharacterCloseupFraming.Full);
            upperView = Frame("upper", CharacterCloseupFraming.UpperBody);
            headView = Frame("head", CharacterCloseupFraming.Head);
            portrait.Add(frames);
            resetView = Ui.Button("", () => ChangePortrait(35f, 1f, CharacterCloseupFraming.Full), ButtonKind.Secondary, 12f);
            resetView.name = "character-photo-reset";
            portrait.Add(resetView);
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

        static GameObject ResolveTarget(City3DScene city,out bool diagnostic)
        {
            diagnostic = false;
#if UNITY_EDITOR
            if (city != null && city.NavigationPreviewObservationEnabled)
            {
                diagnostic = true;
                return city.NavigationObservationTarget;
            }
#endif
            return city?.WalkObservationTarget;
        }

        bool CurrentTargetMatches()
        {
            var next = ResolveTarget(currentCity,out bool diagnostic);
            return target != null && target == next && diagnostic == previewTarget &&
                (diagnostic || currentCity.WalkRouteVersion == routeVersion);
        }

        bool CanControlWalk => !previewTarget && map.IsObservingCharacter &&
            map.CanObserveCharacter && CurrentTargetMatches();

        void Toggle()
        {
            if (map.IsObservingCharacter)
            {
                map.EndCharacterObservation(true);
                if (!previewTarget) currentCity?.ResumeAutomaticWalk();
            }
            else if (CurrentTargetMatches())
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

        void ChangePortrait(float yaw, float zoom, CharacterCloseupFraming framing)
        {
            if (!portraitOpen || !City3DScene.TryNormalizeCharacterCloseup(yaw, zoom, out var angle, out var scale)) return;
            if (portraitYaw == angle && portraitZoom == scale && portraitFraming == framing) return;
            portraitYaw = angle; portraitZoom = scale; portraitFraming = framing;
            photoStatus.text = "";
            photoStatus.tooltip = "";
            captureButton.SetEnabled(false);
            SyncPortrait();
        }

        void UpdatePortraitControls()
        {
            fullView.text = LocalizationService.Get("character.photo.frame.full");
            upperView.text = LocalizationService.Get("character.photo.frame.upper");
            headView.text = LocalizationService.Get("character.photo.frame.head");
            resetView.text = LocalizationService.Get("character.photo.reset");
            rotateLeft.tooltip = LocalizationService.Get("profile.wardrobe.view.left");
            rotateRight.tooltip = LocalizationService.Get("profile.wardrobe.view.right");
            zoomOut.tooltip = LocalizationService.Get("profile.wardrobe.view.out");
            zoomIn.tooltip = LocalizationService.Get("profile.wardrobe.view.in");
            fullView.SetEnabled(portraitFraming != CharacterCloseupFraming.Full || portraitZoom != 1f);
            upperView.SetEnabled(portraitFraming != CharacterCloseupFraming.UpperBody || portraitZoom != 1f);
            headView.SetEnabled(portraitFraming != CharacterCloseupFraming.Head || portraitZoom != 1f);
            zoomOut.SetEnabled(portraitZoom > .8f);
            zoomIn.SetEnabled(portraitZoom < 1.4f);
            resetView.SetEnabled(portraitYaw != 35f || portraitZoom != 1f || portraitFraming != CharacterCloseupFraming.Full);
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
                !currentCity.TryShowCharacterCloseup(portraitYaw, portraitZoom, portraitFraming, out var texture))
            { ClosePortrait(); return; }
            if (shownTexture != texture)
            {
                shownTexture = texture;
                image.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(texture));
            }
            UpdatePortraitControls();
            captureButton.text = LocalizationService.Get("character.photo.capture");
            captureButton.SetEnabled(currentCity.CanCaptureCharacterPhoto);
            Ui.Show(portrait, true);
            portraitButton.text = LocalizationService.Get("character.observation.close_closeup");
        }

        void ClosePortrait()
        {
            portraitOpen = false;
            portraitYaw = 35f;
            portraitZoom = 1f;
            portraitFraming = CharacterCloseupFraming.Full;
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
                if (!previewTarget) currentCity?.ResumeAutomaticWalk();
                ClosePortrait();
                currentCity = city;
                target = null;
                previewTarget = false;
            }
            bool diagnostic = false;
            var next = city != null && ProfileRenderVisibility.IsParentVisible(this) && map.CanObserveCharacter
                ? ResolveTarget(city,out diagnostic) : null;
            // Replacing a diagnostic leg retains its root and camera session.
            // Ordinary walker versions still end an observation on relocation.
            int version = diagnostic ? 0 : city?.WalkRouteVersion ?? 0;
            if (next == null || next != target || diagnostic != previewTarget || version != routeVersion)
            {
                map.EndCharacterObservation(true);
                if (!previewTarget && (target != null || lastActive)) city?.ResumeAutomaticWalk();
                if (portraitOpen) ClosePortrait();
            }
            routeVersion = version;
            target = next;
            previewTarget = diagnostic;
            dressed = !previewTarget && target != null && city.HasProfileWalker;
            if (map.IsObservingCharacter && target != null) map.UpdateCharacterObservation(target.transform.position);
            else if (lastActive && !previewTarget && !lastPreviewTarget) city?.ResumeAutomaticWalk();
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
            bool paused = !previewTarget && active && currentCity != null && currentCity.WalkPaused;
            bool inspecting = active && dressed && currentCity != null && currentCity.IsInspectingConstruction;
            bool canInspect = active && dressed && currentCity != null && currentCity.CanInspectConstruction;
            bool approaching = inspecting && currentCity.IsApproachingConstruction;
            bool automatic = active && dressed && currentCity != null && currentCity.AutomaticInspectionEnabled;
            bool canEnableAutomatic = active && dressed && currentCity != null && currentCity.CanEnableAutomaticInspection;
            string location = !previewTarget && target != null ? currentCity?.WalkLocationName ?? "" : "";
            bool onPad = !previewTarget && target != null && currentCity != null && currentCity.WalkLocationOnPad;
            bool canChooseLocation = !previewTarget && target != null && !active && !portraitOpen && currentCity != null && currentCity.CanChooseNextWalkLocation;
            if (lastPreviewTarget == previewTarget && language == current && lastActive == active && lastDressed == dressed && lastPaused == paused &&
                lastCanInspect == canInspect && lastInspecting == inspecting && lastApproaching == approaching &&
                lastAutomatic == automatic && lastCanEnableAutomatic == canEnableAutomatic &&
                lastWalkLocation == location && lastWalkOnPad == onPad && lastCanChooseLocation == canChooseLocation) return;
            lastPreviewTarget = previewTarget;
            lastWalkLocation = location;
            lastWalkOnPad = onPad;
            lastCanChooseLocation = canChooseLocation;
            Ui.Show(walkLocation, location.Length != 0);
            walkLocation.text = location.Length == 0 ? "" : string.Format(
                LocalizationService.Get(onPad ? "character.walk.location.hub" : "character.walk.location.station"),
                CityMapText.Name(location));
            Ui.Show(nextWalkLocation, canChooseLocation);
            nextWalkLocation.text = LocalizationService.Get("character.walk.location.next");
            nextWalkLocation.tooltip = LocalizationService.Get("character.walk.location.hint");
            lastAutomatic = automatic;
            lastCanEnableAutomatic = canEnableAutomatic;
            Ui.Show(automaticInspection, active && dressed);
            automaticInspection.SetEnabled(automatic || canEnableAutomatic);
            automaticInspection.text = LocalizationService.Get(automatic ?
                "character.walk.auto.disable" : "character.walk.auto.enable");
            automaticInspection.tooltip = LocalizationService.Get("character.walk.auto.hint");
            lastCanInspect = canInspect;
            lastInspecting = inspecting;
            lastApproaching = approaching;
            Ui.Show(inspectConstruction, canInspect || inspecting);
            Ui.Show(inspectionStatus, inspecting || automatic);
            inspectionStatus.text = inspecting ? LocalizationService.Get(approaching ?
                "character.walk.inspect.approaching" : "character.walk.inspect.observing") :
                automatic ? LocalizationService.Get("character.walk.auto.waiting") : "";
            inspectConstruction.text = LocalizationService.Get(inspecting ?
                (approaching ? "character.walk.inspect.cancel_approach" : "character.walk.inspect.stop") :
                "character.walk.inspect.start");
            inspectConstruction.tooltip = LocalizationService.Get("character.walk.inspect.hint");
            lastDressed = dressed;
            lastPaused = paused;
            Ui.Show(walkCommands, active && !previewTarget);
            Ui.Show(portraitButton, dressed);
            pauseWalk.text = LocalizationService.Get(paused || approaching ? "character.walk.resume" : "character.walk.pause");
            reverseWalk.text = LocalizationService.Get("character.walk.reverse");
            language = current;
            lastActive = active;
            toggle.text = previewTarget && !active ? "Follow navigation preview (Editor)" :
                LocalizationService.Get(active ? "character.observation.return" :
                    dressed ? "character.observation.find" : "character.walk.follow");
            toggle.tooltip = LocalizationService.Get(active ? "character.observation.return_hint" :
                dressed ? "character.observation.find_hint" : "character.walk.follow_hint");
        }
    }
}
