using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    public sealed partial class MenuProfilePage
    {
        VisualElement ExhibitionCard(PlayerProfile profile)
        {
            var card = Card(14f);
            card.name = "profile-exhibition";
            card.style.marginTop = 12f;
            card.Add(Ui.Text(LocalizationService.Get("profile.exhibit.title"), 18f, Theme.Text, true));
            card.Add(Caption(LocalizationService.Get("profile.exhibit.hint"), 13f, Theme.TextDim, 0f, 4f));
            var available = ProfileExhibition.All.Where(e => e.IsUnlocked(profile)).ToList();
            card.Add(Ui.Text(string.Format(LocalizationService.Get("profile.exhibit.progress"), available.Count,
                ProfileExhibition.All.Count), 14f, GameColors.Accent, true));
            var saved = ProfileExhibition.Read(Profiles.Book, profile);
            var ids = new List<string> { "" };
            ids.AddRange(available.Select(e => e.Id));
            var labels = ids.Select(id => id.Length == 0 ? LocalizationService.Get("profile.exhibit.empty") :
                LocalizationService.Get("profile.exhibit.item." + id)).ToList();
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            for (int slot = 0; slot < ProfileExhibition.SlotCount; slot++)
            {
                int index = slot;
                var pedestal = Card(10f);
                pedestal.style.flexBasis = 224f;
                pedestal.style.flexGrow = 1;
                pedestal.style.marginRight = 8f;
                pedestal.style.marginBottom = 8f;
                pedestal.Add(Ui.Text(string.Format(LocalizationService.Get("profile.exhibit.slot"), slot + 1), 14f, Theme.Text, true));
                var selector = new DropdownField("", new List<string>(labels), Mathf.Max(0, ids.IndexOf(saved[slot])));
                var preview = Ui.Column();
                preview.style.height = 100f;
                preview.style.justifyContent = Justify.Center;
                preview.style.alignItems = Align.Center;
                string Selected() => selector.index >= 0 && selector.index < ids.Count ? ids[selector.index] : "";
                void Draw()
                {
                    preview.Clear();
                    var exhibit = ProfileExhibition.Find(Selected());
                    if (exhibit?.Vehicle != null)
                    {
                        var vehicle = new FleetVehiclePreview();
                        vehicle.Set(FleetLivery.Read(Profiles.Book, profile, exhibit.Vehicle));
                        preview.Add(vehicle);
                    }
                    else
                    {
                        if (exhibit != null) preview.Add(ExhibitArt(exhibit.Id));
                        var label = Ui.Text(LocalizationService.Get(exhibit == null ? "profile.exhibit.empty" :
                            "profile.exhibit.item." + exhibit.Id), 15f, Theme.TextDim, true);
                        label.style.whiteSpace = WhiteSpace.Normal;
                        preview.Add(label);
                    }
                }
                selector.RegisterValueChangedCallback(_ => Draw());
                Draw();
                pedestal.Add(preview);
                pedestal.Add(selector);
                pedestal.Add(Btn(LocalizationService.Get("profile.exhibit.save"), () =>
                {
                    if (Profiles.Active != profile || !_content.Contains(card)) return;
                    var book = Profiles.Book;
                    bool ok = ProfileCosmeticSave.TryCommit(book, profile,
                        () => ProfileExhibition.Store(book, profile, index, Selected()), Profiles.TrySaveLocal);
                    _status = LocalizationService.Get(ok ? "profile.exhibit.saved" : "profile.company.failed");
                    Rebuild();
                }, ButtonKind.Secondary, 13f));
                row.Add(pedestal);
            }
            card.Add(row);
            foreach (var group in new[] { "vehicles", "cities", "medals" })
            {
                var members = ProfileExhibition.All.Where(e => e.Group == group).ToList();
                var heading = Ui.Text(LocalizationService.Get("profile.exhibit.group." + group) +
                    $"   {members.Count(e => e.IsUnlocked(profile))}/{members.Count}", 16f, Theme.Gold, true);
                heading.style.marginTop = 8;
                card.Add(heading);
                var grid = Ui.Row();
                grid.style.flexWrap = Wrap.Wrap;
                card.Add(grid);
                foreach (var exhibit in members)
                {
                    bool unlocked = exhibit.IsUnlocked(profile);
                    var item = Ui.Column();
                    item.style.flexBasis = 225;
                    item.style.flexGrow = 1;
                    item.style.marginRight = item.style.marginTop = 6;
                    item.style.backgroundColor = MenuSkin.Inset;
                    Ui.Padding(item, 10, 10);
                    Ui.Radius(item, 3);
                    item.style.borderTopColor = unlocked ? GameColors.Success : MenuSkin.Edge;
                    item.style.borderTopWidth = 3;
                    grid.Add(item);
                    var title = Ui.Text(LocalizationService.Get("profile.exhibit.item." + exhibit.Id), 16, Theme.Text, true);
                    title.style.whiteSpace = WhiteSpace.Normal;
                    item.Add(title);
                    item.Add(Caption(LocalizationService.Get(unlocked ? "profile.exhibit.unlocked" : "profile.exhibit.locked"),
                        14, unlocked ? GameColors.Success : ProfileMuted, 0, 3));
                    if (unlocked) continue;
                    var goal = Achievements.All.FirstOrDefault(a => a.Id == exhibit.Achievement);
                    if (goal != null)
                    {
                        item.Add(Caption(goal.Description, 14, ProfileMuted, 0, 4));
                        var gap = Ui.Box();
                        gap.style.flexGrow = 1;
                        item.Add(gap);
                        var open = Btn(goal.Title + "  ›", () =>
                        {
                            if (Profiles.Active == profile && _content.Contains(item)) OpenGoal(goal);
                        }, ButtonKind.Secondary, 14);
                        open.style.marginTop = 7;
                        open.style.whiteSpace = WhiteSpace.Normal;
                        open.name = "gamepad-exhibit-goal-" + exhibit.Id;
                        item.Add(open);
                    }
                    else if (exhibit.Map != null)
                        item.Add(Caption(LocalizationService.Get("profile.exhibit.play_map"), 14, ProfileMuted, 0, 4));
                }
            }
            return card;
        }

        static VisualElement ExhibitArt(string id)
        {
            var art = new VisualElement { pickingMode = PickingMode.Ignore };
            art.style.width = 108;
            art.style.height = 60;
            var mesh = new ColorMesh();
            art.generateVisualContent += ctx =>
            {
                mesh.Clear();
                DrawExhibit(mesh, art.contentRect, id);
                mesh.Flush(ctx);
            };
            return art;
        }

        internal static void DrawExhibit(ColorMesh mesh, Rect bounds, string id)
        {
            var g = new PixelGrid(mesh, bounds, 36, 22);
            const int gold = 0xFFBD37, light = 0xFFF1B6, ink = 0x09182A, teal = 0x39CCC7;
            void B(int x, int y, int w, int h, int color) => g.Box(x, y, w, h, color);
            B(2, 20, 32, 2, ink);
            if (id == "moscow")
            {
                for (int i = 0; i < 3; i++)
                {
                    int x = 5 + i * 9, y = i == 1 ? 3 : 7;
                    B(x, y + 6, 8, 14 - y, 0xC34246);
                    B(x + 1, y + 5, 6, 2, light);
                    for (int j = 0; j < 3; j++) B(x + 3 - j, y + j * 2, 2 + 2 * j, 2, teal);
                    B(x + 3, y - 2, 2, 2, gold);
                    B(x + 3, y + 8, 2, 3, ink);
                }
                B(4, 17, 28, 3, 0xF27054);
            }
            else if (id == "amsterdam" || id == "chongqing")
            {
                bool canal = id == "amsterdam";
                for (int i = 0; i < 5; i++)
                {
                    int x = 3 + i * 6, y = (canal ? 7 : 2) + (i * 3 + 2) % (canal ? 4 : 7);
                    B(x, y, 5, 18 - y, canal ? (i % 2 == 0 ? 0xDB754B : 0xBA4741) : 0x417EB3);
                    B(x + 1, y - 2, 3, 2, canal ? light : teal);
                    for (int j = y + 2; j < 16; j += 3) B(x + 1, j, 3, 1, gold);
                }
                B(2, 18, 32, 2, 0x438CD2);
                B(7, 18, 8, 1, teal); B(22, 19, 6, 1, teal);
                if (!canal)
                {
                    B(2, 14, 32, 2, 0xF65352);
                    B(8, 8, 2, 10, 0xF65352); B(26, 8, 2, 10, 0xF65352);
                    for (int i = 0; i < 4; i++) { B(10 + 2 * i, 9 + i, 2, 1, light); B(24 - 2 * i, 9 + i, 2, 1, light); }
                }
            }
            else
            {
                int ribbon = id == "first_win" ? 0xF44E50 : id == "mg_win" ? 0x4F9AE8 : teal;
                for (int i = 0; i < 5; i++) { B(8 + i, 1 + i, 6, 3, ribbon); B(22 - i, 1 + i, 6, 3, ribbon); }
                B(13, 6, 10, 13, gold); B(11, 8, 14, 9, gold);
                B(13, 8, 10, 9, 0xC47128); B(16, 9, 4, 6, light);
                B(14, 10, 8, 2, light); B(15, 15, 6, 1, light);
            }
        }
    }
}
