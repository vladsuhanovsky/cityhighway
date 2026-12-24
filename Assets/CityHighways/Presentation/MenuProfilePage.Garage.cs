using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    public sealed partial class MenuProfilePage
    {
        VisualElement GarageCard(PlayerProfile profile)
        {
            var garage = Card(14f);
            garage.name = "profile-garage";
            garage.style.marginTop = 12f;
            garage.Add(Ui.Text(LocalizationService.Get("profile.garage.title"), 18f, Theme.Text, true));
            garage.Add(Caption(LocalizationService.Get("profile.garage.hint"), 13f, Theme.TextDim, 0f, 4f));
            var company = CompanyIdentity.Read(Profiles.Book, profile);
            if (!string.IsNullOrEmpty(company.Name))
                garage.Add(Caption(company.Name, 14f, GameColors.Accent, 0f, 4f));
            garage.Add(Btn(LocalizationService.Get("profile.garage.edit_company"), () => { _overviewPane = 1; Navigate(ProfileSection.Overview); }, ButtonKind.Secondary, 13f));
            var stage = new FleetGarageStage();
            stage.Show(FleetLivery.Read(Profiles.Book, profile, FleetLivery.VehicleIds[0]));
            garage.Add(stage);
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginTop = 8f;
            foreach (string vehicle in FleetLivery.VehicleIds)
                row.Add(GarageVehicleCard(profile, vehicle, stage));
            garage.Add(row);
            return garage;
        }

        VisualElement GarageVehicleCard(PlayerProfile profile, string vehicle, FleetGarageStage stage)
        {
            var current = FleetLivery.Read(Profiles.Book, profile, vehicle);
            var card = Card(10f);
            card.name = "garage-" + vehicle;
            card.style.flexBasis = 224f;
            card.style.flexGrow = 1;
            card.style.marginRight = 8f;
            card.style.marginBottom = 8f;
            card.style.alignItems = Align.Stretch;
            card.Add(Ui.Text(LocalizationService.Get("profile.garage.vehicle." + vehicle), 16f, Theme.Text, true));
            var preview = new FleetVehiclePreview();
            preview.style.alignSelf = Align.Center;
            card.Add(preview);
            var schemes = FleetLivery.SchemeIds.ToList();
            var paint = new DropdownField("", schemes.Select(id => LocalizationService.Get("profile.garage.scheme." + id)).ToList(),
                schemes.IndexOf(current.Scheme));
            paint.name = "garage-scheme-" + vehicle;
            card.Add(paint);
            var colors = new List<string> { "" };
            colors.AddRange(CompanyIdentity.ColorIds);
            var colorLabels = colors.Select(id => LocalizationService.Get(id.Length == 0 ?
                "profile.garage.color.inherit" : "profile.company.color." + id)).ToList();
            card.Add(Ui.Text(LocalizationService.Get("profile.garage.color.primary"), 14f, ProfileMuted));
            var primary = new DropdownField("", new List<string>(colorLabels), colors.IndexOf(current.PrimaryOverride));
            primary.name = "garage-primary-" + vehicle;
            card.Add(primary);
            card.Add(Ui.Text(LocalizationService.Get("profile.garage.color.secondary"), 14f, ProfileMuted));
            var secondary = new DropdownField("", new List<string>(colorLabels), colors.IndexOf(current.SecondaryOverride));
            secondary.name = "garage-secondary-" + vehicle;
            card.Add(secondary);
            var emblem = new Toggle(LocalizationService.Get("profile.garage.show_emblem")) { value = !current.HideEmblem };
            card.Add(emblem);
            string Scheme() => paint.index >= 0 && paint.index < schemes.Count ? schemes[paint.index] : "company";
            string ColorId(DropdownField field) => field.index >= 0 && field.index < colors.Count ? colors[field.index] : "";
            FleetLivery Draft() => FleetLivery.Preview(Profiles.Book, profile, vehicle, Scheme(), !emblem.value,
                ColorId(primary), ColorId(secondary));
            void Refresh()
            {
                preview.Set(Draft());
                secondary.SetEnabled(Scheme() != "solid");
            }
            card.Add(Btn(LocalizationService.Get("profile.garage.inspect"), () => stage.Show(Draft()), ButtonKind.Secondary, 13f));
            paint.RegisterValueChangedCallback(_ => { Refresh(); stage.Show(Draft()); });
            emblem.RegisterValueChangedCallback(_ => { Refresh(); stage.Show(Draft()); });
            primary.RegisterValueChangedCallback(_ => { Refresh(); stage.Show(Draft()); });
            secondary.RegisterValueChangedCallback(_ => { Refresh(); stage.Show(Draft()); });
            card.Add(Btn(LocalizationService.Get("profile.garage.color.reset"), () =>
            {
                primary.SetValueWithoutNotify(colorLabels[0]);
                secondary.SetValueWithoutNotify(colorLabels[0]);
                Refresh(); stage.Show(Draft());
            }, ButtonKind.Secondary, 12f));
            Refresh();
            var save = Btn(LocalizationService.Get("profile.garage.save"), () =>
            {
                if (Profiles.Active != profile) return;
                var book = Profiles.Book;
                bool saved = ProfileCosmeticSave.TryCommit(book, profile,
                    () => FleetLivery.Store(book, profile, vehicle, Scheme(), !emblem.value,
                        ColorId(primary), ColorId(secondary)), Profiles.TrySaveLocal);
                _status = LocalizationService.Get(saved ? "profile.garage.saved" : "profile.company.failed");
                Rebuild();
            }, ButtonKind.Secondary, 13f);
            card.Add(save);
            return card;
        }
    }
}
