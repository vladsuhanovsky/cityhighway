using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    public sealed partial class MenuProfilePage
    {
        internal System.Action<PixelCitizen> CitizenChanged;
        internal System.Func<string> ReadMenuWeather;
        internal System.Func<WalkOptions> ReadWalk;
        internal System.Action<WalkOptions> SetWalk;
        internal System.Func<int> ReadWeatherMotion;
        internal System.Action NextWeatherMotion;
        internal System.Func<bool> TrafficPaused;
        bool WeatherMoving => DisplaySettings.WeatherMoves(ReadWeatherMotion?.Invoke() ?? 0, Ui.ReducedMotion);
        bool _followOutfit;
        internal System.Action<string> SetMenuWeather;
        CitizenPortrait _walkingPreview, _comparisonPreview;
        bool _showPresets, _showGreetings, _showProgress;
        internal enum CitizenTrack { Levels, Shop, Cases }
        CitizenTrack _progressTrack;
        bool _missingOnly, _showLooks;
        string _previewGreeting, _pendingGreeting;
        internal System.Action<string> GreetingChanged;
        internal static string GreetingChoice(PlayerProfile profile, string draft) =>
            System.Array.IndexOf(PixelCitizen.Greetings, draft) >= 0 ? draft : PixelCitizen.Greeting(profile);
        float _greetingStart;
        bool _comparePortraits;
        int _stageLight;
        PixelCitizen _previewCitizen, _confirmCitizen;
        int _citizenFilter;
        bool _portraitStill, _portraitLeft;

        bool _showStreet;
        internal static readonly string[] StreetWeather = { "clear", "rain", "snow", "autumn" };
        string _weather = "clear";

        internal static (int x, int y) WeatherPoint(int seed, int width, float time, string weather)
        {
            bool rain = weather == "rain";
            float speed = rain ? 69 + seed % 9 * 5 : weather == "snow" ? 12 + seed % 5 * 2 : 18 + seed % 4 * 3;
            float drift = rain ? -.19f * speed * time : 6 * time + 5 * Mathf.Sin(seed + time * 1.7f) +
                (weather == "autumn" ? 12 : 4) * Mathf.Sin(time * .92f);
            return (Mathf.FloorToInt(Mathf.Repeat(seed * 37 + seed % 7 * 9 + drift, Mathf.Max(1, width))),
                Mathf.FloorToInt(Mathf.Repeat(seed * 23 + time * speed, 78)));
        }
        VisualElement _streetPreview;
        float _streetClock;
        int _streetFrame;
        bool _streetFrozen;

        internal static MenuHighwayOverlay.StepPose StreetPose(float width, float time, bool frozen,
            WalkOptions options = default) =>
            MenuHighwayOverlay.SampleWalk(width * .5f, width, 1f, time, options, frozen);

        void TickStreet(float dt)
        {
            if (_streetPreview == null) return;
            bool frozen = (ReadWalk?.Invoke() ?? default).Frozen(Ui.ReducedMotion) || _portraitStill;
            // A standing pose freezes the character, not the season.
            if (!frozen || (WeatherMoving && _weather != "clear")) _streetClock += dt;
            int frame = Mathf.FloorToInt(_streetClock * 25);
            if (_streetFrame == frame && frozen == _streetFrozen) return;
            _streetFrame = frame;
            _streetFrozen = frozen;
            _streetPreview.MarkDirtyRepaint();
        }

        internal void OpenStreet()
        {
            var profile = Profiles.Active;
            if (profile == null) return;
            var selected = PixelCitizen.Selected(profile);
            OpenCitizenGallery(selected);
            _showStreet = true;
            _portraitStill = false;
            string mode = ReadMenuWeather?.Invoke() ?? "clear";
            _followOutfit = mode == "outfit";
            _weather = MenuHighwayOverlay.WeatherFor(mode, selected);
            Rebuild();
            var scene = _streetPreview;
            scene?.schedule.Execute(() =>
            {
                if (_streetPreview != scene || profile != Profiles.Active || !_scroll.Contains(scene)) return;
                _scroll.ScrollTo(scene);
                _content.Q<Button>("gamepad-street-pace")?.Focus();
            });
        }

        // All changes are local display preferences, including when previewing a locked outfit.
        internal static VisualElement WalkControls(PixelCitizen[] roster, System.Func<WalkOptions> read,
            System.Action<WalkOptions> save, System.Func<bool> current, System.Action repaint)
        {
            var area = Ui.Column();
            area.name = "street-preferences";
            area.style.marginTop = 8;
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            area.Add(row);
            string Text(string key) => CitizenText("walk." + key);
            var hint = Ui.Text("", 13, MenuSkin.Muted);
            hint.style.whiteSpace = WhiteSpace.Normal;
            area.Add(hint);
            var invitations = Ui.Row();
            invitations.name = "street-invitations";
            invitations.style.flexWrap = Wrap.Wrap;
            invitations.style.marginTop = 4;
            area.Add(invitations);
            bool expanded = false;
            Button pace = null, motion = null, decor = null, company = null, reset = null, edit = null;
            var guests = new System.Collections.Generic.List<(PixelCitizen actor, Button control, Label caption)>();
            void UpdateLabels()
            {
                var value = read();
                pace.text = Text(value.PaceKey);
                bool english = LocalizationService.Language == "en";
                Ui.Show(motion, Ui.ReducedMotion || value.AnimateWhenReduced);
                motion.text = value.AnimateWhenReduced
                    ? (english ? "Walk · Always" : "Ходьба · Всегда")
                    : (english ? "Enable walking" : "Включить ходьбу");
                decor.text = Text(value.DecorKey);
                int count = 0;
                foreach (var (actor, control, label) in guests)
                {
                    bool invited = value.Invited(actor.Id);
                    if (invited) count++;
                    label.text = (invited ? "✓ " : "– ") + actor.Title;
                    label.style.color = invited ? Theme.Gold : MenuSkin.Muted;
                    control.tooltip = string.Format(Text(invited ? "exclude" : "invite"), actor.Title);
                    Ui.Border(control, 1, invited ? Theme.Gold : MenuSkin.Edge);
                }
                company.text = value.Solo ? Text("alone") : string.Format(Text("team"), count);
                edit.text = Text(expanded ? "collapse" : "invite_list");
                Ui.Show(edit, !value.Solo && guests.Count > 0);
                Ui.Show(invitations, !value.Solo && expanded && guests.Count > 0);
                hint.text = value.Frozen(Ui.ReducedMotion) ? Text("reduced") :
                    !value.Solo && guests.Count == 0 ? Text("unlock") :
                    !value.Solo && count == 0 ? Text("no_invites") : Text("hint");
                Ui.SetEnabled(reset, !value.Equals(default(WalkOptions)));
            }
            void Change(WalkOptions value)
            {
                if (!current()) return;
                save(value);
                UpdateLabels();
                repaint();
            }
            Button Add(string id, System.Func<WalkOptions, WalkOptions> change)
            {
                var button = Chip("", false, () =>
                {
                    if (!current()) return;
                    Change(change(read()));
                });
                button.name = "gamepad-street-" + id;
                button.style.whiteSpace = WhiteSpace.Normal;
                button.style.maxWidth = Length.Percent(100);
                row.Add(button);
                return button;
            }
            pace = Add("pace", value => new WalkOptions((value.Pace + 1) % 3, value.Decor, value.Solo, value.HiddenGuests, value.AnimateWhenReduced));
            motion = Add("walk-motion", value => new WalkOptions(value.Pace, value.Decor, value.Solo, value.HiddenGuests,
                !value.AnimateWhenReduced));
            decor = Add("decor", value => new WalkOptions(value.Pace, (value.Decor + 1) % 4, value.Solo, value.HiddenGuests, value.AnimateWhenReduced));
            company = Add("company", value => new WalkOptions(value.Pace, value.Decor, !value.Solo, value.HiddenGuests, value.AnimateWhenReduced));
            edit = Chip("", false, () =>
            {
                if (!current()) return;
                expanded = !expanded;
                UpdateLabels();
            });
            edit.name = "gamepad-street-guest-list";
            row.Add(edit);
            foreach (var actor in roster)
            {
                var control = Btn("", () =>
                {
                    if (!current() || !expanded || read().Solo) return;
                    Change(read().ToggleGuest(actor.Id));
                }, ButtonKind.Ghost, 13);
                control.name = "gamepad-street-guest-" + actor.Id;
                control.style.flexDirection = FlexDirection.Row;
                control.style.alignItems = Align.Center;
                control.style.marginRight = control.style.marginBottom = 5;
                Ui.Padding(control, 3, 8);
                var portrait = new CitizenPortrait(26);
                portrait.Set(actor);
                portrait.style.marginRight = 6;
                control.Add(portrait);
                var label = Ui.Text("", 13, Theme.Text, true);
                label.pickingMode = PickingMode.Ignore;
                control.Add(label);
                invitations.Add(control);
                guests.Add((actor, control, label));
            }
            reset = Add("reset", _ => default);
            reset.text = Text("reset");
            reset.tooltip = Text("reset_hint");
            UpdateLabels();
            return area;
        }

        VisualElement StreetPreview(PixelCitizen look, string greeting, System.Func<bool> current, System.Action<string> refresh)
        {
            if (_followOutfit) _weather = MenuHighwayOverlay.WeatherFor("outfit", look);
            var card = Card(8);
            card.style.marginBottom = 8;
            var controls = Ui.Row();
            controls.style.flexWrap = Wrap.Wrap;
            controls.style.marginBottom = 5;
            card.Add(controls);
            foreach (string weather in StreetWeather)
            {
                string target = "gamepad-street-" + weather;
                var chip = Chip(CitizenText("weather." + weather), weather == _weather, () =>
                {
                    if (!current() || (weather == _weather && !_followOutfit)) return;
                    _followOutfit = false;
                    _weather = weather;
                    refresh(target);
                });
                chip.name = target;
                controls.Add(chip);
            }
            if (_weather != "clear")
            {
                var outfit = look.SeasonalLook(_weather);
                string target = "gamepad-street-outfit";
                var tryOn = Chip(CitizenText("weather.try"), outfit == look, () =>
                {
                    if (!current() || outfit == look) return;
                    _previewCitizen = outfit;
                    _confirmCitizen = null;
                    _status = "";
                    refresh(target);
                });
                tryOn.name = target;
                tryOn.tooltip = outfit.OutfitLabel;
                controls.Add(tryOn);
            }
            var scene = new VisualElement { name = "citizen-street-preview", pickingMode = PickingMode.Ignore };
            _streetPreview = scene;
            _streetFrozen = (ReadWalk?.Invoke() ?? default).Frozen(Ui.ReducedMotion) || _portraitStill;
            scene.style.height = 156;
            scene.style.flexShrink = 0;
            scene.style.overflow = Overflow.Hidden;
            Ui.Radius(scene, 6);
            int light = _stageLight;
            var roster = DistrictTeam(Profiles.Active, look);
            var visitors = (ReadWalk?.Invoke() ?? default).Guests(roster);
            var mesh = new ColorMesh();
            scene.generateVisualContent += ctx =>
            {
                float width = scene.contentRect.width;
                if (!(width > 0)) return;
                mesh.Clear();
                DrawPromenade(mesh, width, light, look, _pendingGreeting ?? greeting, _streetFrame / 25f, _streetFrozen, _weather,
                    WeatherMoving, ReadWalk?.Invoke() ?? default, visitors);
                mesh.Flush(ctx);
            };
            card.Add(scene);
            if (ReadWalk != null && SetWalk != null)
                card.Add(WalkControls(roster, ReadWalk, options =>
                {
                    var previous = ReadWalk();
                    SetWalk(options);
                    if (previous.Pace != options.Pace)
                        _streetClock = MenuHighwayOverlay.ChangePace(_streetClock,
                            Mathf.Ceil(scene.contentRect.width / 2), 1, previous, options);
                    if (_portraitStill && (previous.Pace != options.Pace ||
                        (!previous.AnimateWhenReduced && options.AnimateWhenReduced)))
                    {
                        _portraitStill = false;
                        refresh(previous.Pace != options.Pace ? "gamepad-street-pace" : "gamepad-street-walk-motion");
                    }
                }, current, () =>
                {
                    visitors = ReadWalk().Guests(roster);
                    scene.MarkDirtyRepaint();
                }));
            if (SetMenuWeather != null && ReadMenuWeather != null)
            {
                var actions = Ui.Row();
                actions.style.flexWrap = Wrap.Wrap;
                actions.style.alignItems = Align.Center;
                actions.style.marginTop = 5;
                card.Add(actions);
                string active = ReadMenuWeather();
                var status = Ui.Text(string.Format(LocalizationService.Get("menu.scenery.weather"),
                    CitizenText("weather." + active)), 13, Theme.Gold, true);
                status.style.marginRight = 8;
                actions.Add(status);
                void Setting(string mode, string key)
                {
                    string id = "gamepad-street-menu-" + key;
                    var choose = Chip(CitizenText("weather." + key), mode == active && (mode != "outfit" || _followOutfit), () =>
                    {
                        if (!current()) return;
                        _followOutfit = mode == "outfit";
                        if (ReadMenuWeather() != mode) SetMenuWeather(mode);
                        refresh(id);
                    });
                    choose.name = id;
                    choose.tooltip = CitizenText("weather.hint");
                    actions.Add(choose);
                }
                Setting(_weather, "apply");
                Setting("outfit", "outfit");
                if (NextWeatherMotion != null && ReadWeatherMotion != null)
                {
                    const string id = "gamepad-street-motion";
                    var motion = Chip(DisplaySettings.WeatherMotionLabel(ReadWeatherMotion(), Ui.ReducedMotion), WeatherMoving, () =>
                    {
                        if (!current()) return;
                        NextWeatherMotion();
                        refresh(id);
                    });
                    motion.name = id;
                    motion.tooltip = LocalizationService.Get("menu.weather_motion.hint");
                    actions.Add(motion);
                }
            }
            var note = Ui.Text(look.OutfitLabel + " · " + CitizenText("street_hint"), 13, Theme.TextDim);
            note.style.whiteSpace = WhiteSpace.Normal;
            note.style.marginTop = 4;
            card.Add(note);
            return card;
        }

        static void DrawPromenade(ColorMesh mesh, float width, int light, PixelCitizen look,
            string greeting, float time, bool frozen, string weather, bool animateWeather,
            WalkOptions options, PixelCitizen[] visitors)
        {
            const int scale = 2;
            int w = Mathf.CeilToInt(width / scale);
            bool night = light == 2, lit = light != 0;
            void Box(int x, int y, int dx, int dy, int rgb)
            {
                mesh.Rect(new Rect(x * scale, y * scale, dx * scale, dy * scale),
                    new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255));
            }
            Box(0, 0, w, 78, night ? 0x122040 : lit ? 0x795583 : 0x6CBEE5);
            Box(0, 20, w, 24, night ? 0x303964 : lit ? 0xF59C74 : 0xC4ECED);
            bool rain = weather == "rain", snow = weather == "snow", leaves = weather == "autumn";
            int sun = night ? 0xE2EFFF : 0xFFE6A5;
            Box(w / 4, 5, 10, 14, sun);
            Box(w / 4 - 2, 7, 14, 10, sun);
            if (night)
            {
                Box(w / 4 + 3, 4, 9, 12, 0x122040);
                for (int x = 4; x < w; x += 13)
                    if (Mathf.Abs(x - w / 4 - 5) > 10)
                        Box(x, 2 + x * 7 % 10, 1, 1, 0xC4DEF3);
            }
            if (rain || snow)
            {
                Box(0, 0, w, 39, night ? 0x1D2941 : lit ? 0x766F89 : snow ? 0xAECFDA : 0x66849B);
                for (int x = 6; x < w; x += 54)
                {
                    int y = 4 + x % 9;
                    int gray = night ? 0x303A55 : lit ? 0x988798 : snow ? 0xDBEFF6 : 0x8199AC;
                    Box(x, y, 35, 4, gray); Box(x + 7, y - 3, 18, 5, gray);
                }
            }
            for (int i = 0; i * 19 < w; i++)
            {
                int x = i * 19, y = 12 + (i * 13 + 9) % 18;
                Box(x, y, 18, 42 - y, night ? 0x192644 : lit ? 0x443A60 : 0x447497);
                Box(x + 3, y - 2, 7, 2, 0x304664);
                if (snow)
                {
                    Box(x, y, 18, 1, 0xDCEFFA);
                    Box(x + 3, y - 2, 7, 1, 0xF5FAFF);
                }
                for (int a = 0; a < 3; a++)
                    for (int b = y + 3; b < 38; b += 6)
                        Box(x + 2 + a * 5, b, 3, 3, lit && (a + i + b) % 3 != 0
                            ? 0xFFDC83 : night ? 0x334568 : 0x81B1CA);
            }
            Box(0, 39, w, 19, 0x202B3A);
            for (int x = 0; x < w; x += 16) Box(x, 47, 8, 1, 0xE6C76B);
            void Car(int x, int y, int color, bool left)
            {
                Box(x + 3, y, 10, 5, color);
                Box(x + 5, y + 1, 6, 2, 0xC7EEFF);
                Box(x, y + 3, 16, 3, color);
                Box(x + (left ? 0 : 14), y + 4, 2, 1, 0xFFF0AD);
                Box(x + 2, y + 5, 3, 2, 0x101726);
                Box(x + 11, y + 5, 3, 2, 0x101726);
            }
            float t = frozen ? 0 : time;
            Car(Mathf.FloorToInt(Mathf.Repeat(w * .23f + 32 * t, w + 20)) - 16, 39, 0xF25046, false);
            Car(w - Mathf.FloorToInt(Mathf.Repeat(w * .28f + 43 * t, w + 20)), 48, 0x24B9CF, true);
            Box(0, 58, w, 20, night ? 0x4B5268 : 0x8893A0);
            for (int x = 0; x < w; x += 16)
            {
                Box(x, 58, 1, 20, 0x586579);
                Box(x, 53, 2, 9, 0x27354B);
            }
            Box(0, 55, w, 1, 0xADBCCC);
            Box(0, 58, w, 1, 0xCBD3DE);
            Box(0, 68, w, 1, 0x62697D);
            for (int x = 8; x < w; x += 112)
            {
                Box(x, 25, 2, 39, 0x243147);
                Box(x, 24, 11, 2, 0x243147);
                Box(x + 5, 26, 6, 2, lit ? 0xFFF2A4 : 0xEBF4FB);
                if (lit)
                {
                    for (int step = 0; step < 6; step++)
                    {
                        int spread = 4 + step * 2;
                        mesh.Rect(new Rect((x + 8 - spread) * scale, (28 + 6 * step) * scale,
                            spread * 2 * scale, 6 * scale), new Color32(255, 218, 112, (byte)(48 - step * 5)));
                    }
                    Box(x - 5, 64, 26, 2, night ? 0x85745D : 0xB49B73);
                    Box(x + 1, 64, 14, 1, 0xE4BB77);
                }
            }
            MenuHighwayOverlay.DrawPromenadeLayer(mesh, 0, width, 66 * scale, .85f, 1.25f, t,
                frozen, options, night ? 1f : lit ? .5f : 0f, weather, visitors, look);
            if (rain || snow || leaves)
            {
                if (snow)
                {
                    Box(0, 54, w, 1, 0xF3FAFF);
                    Box(0, 74, w, 4, night ? 0xA6B7D0 : 0xDEEFF9);
                    for (int x = 4; x < w; x += 112)
                    {
                        Box(x + 4, 23, 11, 1, 0xF5FBFF);
                            Box(x, 73, 28, 2, 0xCFECFF);
                    }
                }
                if (rain)
                {
                    for (int x = 10; x < w; x += 56)
                    {
                        Box(x, 70, 19, 2, 0x49627E);
                        Box(x + 5, 69, 10, 1, 0x49627E);
                        int phase = animateWeather ? (int)(time * 9 + x) % 7 : 0;
                    Box(x + 3 + phase, 70, 7, 1, lit ? 0xE5C17E : 0xAACFE6);
                    if (animateWeather && phase < 4)
                    {
                        Box(x + 8 - phase, 69 - phase, 1, 1, 0xC2EAFF);
                        Box(x + 10 + phase, 69 - phase, 1, 1, 0xC2EAFF);
                    }
                    }
                }
                if (leaves)
                    for (int x = 7; x < w; x += 39) Box(x, 71 + x % 6, 4, 2, 0xDA783A);
                for (int i = 0; animateWeather && i < w / (leaves ? 9 : 3); i++)
                {
                    var p = WeatherPoint(i, w, time, weather);
                    if (leaves)
                    {
                        int color = i % 3 == 0 ? 0xFFCA48 : i % 3 == 1 ? 0xE75A29 : 0xAB3D22;
                        int tilt = Mathf.RoundToInt(Mathf.Sin(i + time * 5));
                        Box(p.x, p.y, 3, 1, color);
                        Box(p.x + 1 + tilt, p.y - 1, 1, 2, color);
                    }
                    else if (snow)
                        Box(p.x, p.y, i % 5 == 0 ? 2 : 1, i % 5 == 0 ? 2 : 1, 0xF5FBFF);
                    else
                    {
                        Box(p.x, p.y, 1, 2, 0x98B7D9);
                        Box(p.x - 1, p.y + 2, 1, 2, 0x739DBD);
                    }
                }
            }
            var pose = StreetPose(w, t, frozen, options);
            int center = Mathf.RoundToInt(pose.center);
            Box(center - 8, 72, 16, 2, 0x354155);
            int frame = pose.greeting >= 0 ? PixelCitizen.GreetingFrame(greeting, pose.greeting, false)
                : pose.still ? -1 : PixelCitizen.Step(t * options.Speed);
            look.Draw(mesh, center * scale, 49 * scale, scale, frame, pose.reverse);
        }



        internal void OpenProfile()
        {
            _confirmCitizen = _previewCitizen = null;
            _status = "";
            Rebuild();
        }

        internal void OpenCitizenGallery(PixelCitizen target = null, bool customize = false, CitizenTrack? track = null)
        {
            _citizenFilter = 0;
            _customize = customize;
            _followOutfit = false;
            _showStreet = _showLooks = false;
            _weather = "clear";
            _streetClock = _streetFrame = 0;
            _showPresets = _showGreetings = false;
            _showProgress = track.HasValue;
            if (track.HasValue)
            {
                _progressTrack = track.Value;
                _missingOnly = false;
            }
            _pendingGreeting = _previewGreeting = null;
            _citizenQuery = _status = "";
            _tabOffsets[ProfileSection.Wardrobe] = 0;
            Navigate(ProfileSection.Wardrobe);
            if (target == null || Profiles.Active == null) return;
            _previewCitizen = target.Saved(Profiles.Active);
            _confirmCitizen = null;
            Rebuild();
            _scroll.scrollOffset = Vector2.zero;
        }

        internal void TryNewsLook(PixelCitizen look, string greeting, bool street = false, string weather = "clear")
        {
            if (look == null || Profiles.Active == null) return;
            OpenCitizenGallery(look);
            _previewCitizen = look;
            _confirmCitizen = null;
            _showPresets = false;
            _showGreetings = greeting != null;
            _customize = street;
            _showStreet = _showLooks = street;
            _weather = System.Array.IndexOf(StreetWeather, weather) >= 0 ? weather : "clear";
            _pendingGreeting = greeting;
            _previewGreeting = Ui.ReducedMotion ? null : greeting;
            _greetingStart = _time;
            Rebuild();
            _scroll.scrollOffset = Vector2.zero;
        }

        static string CitizenText(string key) => LocalizationService.Get("citizen." + key);
        static string CollectionProgress(PlayerProfile profile) =>
            string.Format(CitizenText("count"), PixelCitizen.All.Count(c => c.Available(profile)), PixelCitizen.All.Length);

        VisualElement CitizenStage(PixelCitizen citizen, float width, bool comparison = false)
        {
            var stage = Ui.Column();
            stage.style.alignItems = Align.Center;
            stage.style.marginTop = stage.style.marginBottom = 6;
            stage.style.flexShrink = 0;
            stage.style.overflow = Overflow.Hidden;
            Ui.Padding(stage, 10, 14);
            Ui.Radius(stage, 8);
            int light = _stageLight;
            var mesh = new ColorMesh();
            stage.generateVisualContent += ctx =>
            {
                float w = stage.layout.width, h = stage.layout.height;
                if (!(w > 0 && h > 0)) return;
                mesh.Clear();
                DrawStreetPortrait(mesh, w, h, light);
                mesh.Flush(ctx);
            };
            var figure = new CitizenPortrait(width);
            figure.Set(citizen);
            figure.Standing = _portraitStill;
            figure.FaceLeft = _portraitLeft;
            if (comparison) _comparisonPreview = figure;
            else _walkingPreview = figure;
            stage.Add(figure);
            return stage;
        }

        // Draw the same-sized street at either preview scale, using a 48 × 64 pixel grid.
        static void DrawStreetPortrait(ColorMesh mesh, float width, float height, int light)
        {
            float dx = width / 48, dy = height / 64;
            void Box(int x, int y, int w, int h, Color color)
            {
                float left = Mathf.Round(dx * x), top = Mathf.Round(dy * y);
                mesh.Rect(new Rect(left, top, Mathf.Round(dx * (x + w)) - left,
                    Mathf.Round(dy * (y + h)) - top), color);
            }
            Color sky = light == 0 ? new Color32(95, 173, 219, 255) :
                light == 1 ? new Color32(112, 80, 146, 255) : new Color32(13, 26, 58, 255);
            Color horizon = light == 0 ? new Color32(214, 240, 233, 255) :
                light == 1 ? new Color32(255, 157, 95, 255) : new Color32(49, 85, 130, 255);
            Color windows = light == 0 ? new Color32(152, 203, 222, 255) : new Color32(255, 214, 122, 255);
            Color far = light == 0 ? new Color32(66, 122, 157, 255) : new Color32(58, 64, 106, 255);
            Color near = new Color32(28, 47, 74, 255);
            Color lamp = new Color32(255, 242, 189, 255);
            mesh.VerticalGradient(new Rect(0, 0, width, height), sky, horizon);
            Box(36, 6, 6, 8, lamp);
            Box(35, 7, 8, 6, lamp);
            if (light == 2)
            {
                Box(35, 6, 5, 6, sky);
                for (int i = 0; i < 13; i++) Box((i * 13 + 1) % 46, 2 + i * 7 % 14, 1, 1, lamp);
            }
            else
            {
                Box(2, 10, 12, 2, horizon);
                Box(5, 8, 5, 2, horizon);
            }
            for (int i = 0; i < 8; i++)
            {
                int x = i * 6, y = 16 + (i * 11 + 5) % 15;
                Box(x, y, 6, 46 - y, i % 2 == 0 ? far : near);
                Box(x + 2, y - 2, 2, 2, far);
                for (int j = y + 2; j < 42; j += 4)
                {
                    if ((i + j) % 3 != 0) Box(x + 1, j, 1, 2, windows);
                    if (j % 5 != 0) Box(x + 4, j, 1, 2, windows);
                }
            }
            Box(0, 43, 48, 10, near);
            for (int x = 1; x < 48; x += 8) Box(x, 47, 5, 1, windows);
            Box(0, 52, 48, 12, far);
            for (int x = 0; x < 48; x += 8) Box(x, 49, 1, 7, near);
            Box(0, 50, 48, 1, windows);
            Box(0, 54, 48, 1, near);
            Box(0, 61, 48, 1, near);
            Box(10, 58, 28, 2, new Color(0, 0, 0, .35f));
        }

        static string AccessLabel(PlayerProfile profile, PixelCitizen citizen)
        {
            if (citizen.Id == PixelCitizen.Selected(profile).Id) return CitizenText("active");
            if (citizen.Available(profile)) return CitizenText("owned");
            if (citizen.CaseOnly) return CitizenText("cases");
            return citizen.Price > 0 ? string.Format(CitizenText("price"), citizen.Price)
                : string.Format(CitizenText("level"), citizen.Level);
        }

        internal static bool MatchesFilter(PixelCitizen item, PlayerProfile profile, int filter)
        {
            switch (filter)
            {
                case 1: return item.Available(profile);
                case 2: return item.Level > 1;
                case 3: return item.Price > 0;
                case 4: return item.Favorite(profile);
                case 6: return item.CaseOnly;
                case 5: return item.Price > 0 && !item.Available(profile) && profile.wallet >= item.Price;
                default: return true;
            }
        }

        VisualElement PresetShelf(PlayerProfile profile, PixelCitizen look, System.Func<bool> current,
            System.Action<string> refresh)
        {
            var shelf = Card(10);
            shelf.name = "citizen-presets";
            shelf.style.marginBottom = 8;
            var hint = Caption(CitizenText(look.Available(profile) && look.GearAvailable(profile) ? "preset_hint" : "preset_locked"),
                13, Theme.TextDim, 0, 6);
            hint.style.whiteSpace = WhiteSpace.Normal;
            shelf.Add(hint);
            var prompt = Ui.Column();
            var slots = Ui.Column();
            shelf.Add(slots);
            shelf.Add(prompt);
            for (int i = 0; i < PixelCitizen.PresetCount; i++)
            {
                int slot = i;
                var stored = PixelCitizen.Preset(profile, slot);
                string key = "gamepad-citizen-slot-" + slot;
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                row.style.flexWrap = Wrap.Wrap;
                row.style.marginBottom = 4;
                slots.Add(row);
                string label = $"{i + 1}  " + (stored?.OutfitLabel ?? CitizenText("preset_empty"));
                var preview = Btn(label, () =>
                {
                    if (!current() || stored == null || stored != PixelCitizen.Preset(profile, slot)) return;
                    _previewCitizen = stored;
                    _confirmCitizen = null;
                    _status = "";
                    refresh(stored == PixelCitizen.Selected(profile) ? key : "gamepad-citizen-choose");
                }, stored != null && stored == look ? ButtonKind.Primary : ButtonKind.Secondary, 14);
                preview.name = key;
                preview.style.height = 54;
                preview.style.paddingLeft = 44;
                preview.style.flexGrow = 1;
                preview.style.flexBasis = 240;
                preview.style.unityTextAlign = TextAnchor.MiddleLeft;
                preview.style.whiteSpace = WhiteSpace.Normal;
                Ui.SetEnabled(preview, stored != null);
                if (stored != null)
                {
                    var icon = new CitizenPortrait(30);
                    icon.Set(stored);
                    icon.style.position = Position.Absolute;
                    icon.style.left = 7;
                    icon.style.top = 2;
                    preview.Add(icon);
                }
                row.Add(preview);
                void Save(PixelCitizen value)
                {
                    if (!current()) return;
                    _confirmCitizen = null;
                    string error = Profiles.SaveCitizenPreset(profile, slot, stored, value);
                    _status = error ?? string.Format(CitizenText(value == null ? "preset_cleared" : "preset_saved"), slot + 1);
                    refresh(value == null ? "gamepad-citizen-presets" : key);
                }
                void Ask(PixelCitizen value, Button origin)
                {
                    if (!current()) return;
                    if (stored == null) { Save(value); return; }
                    prompt.Clear();
                    Ui.Show(slots, false);
                    string message = string.Format(CitizenText(value == null ? "preset_erase" : "preset_replace"),
                        slot + 1, stored.OutfitLabel, value?.OutfitLabel);
                    var question = Caption(message, 14, Theme.Gold, 4, 8);
                    question.style.whiteSpace = WhiteSpace.Normal;
                    prompt.Add(question);
                    var actions = Ui.Row();
                    prompt.Add(actions);
                    var confirm = Btn(CitizenText(value == null ? "preset_clear" : "preset_save"), () =>
                    {
                        if (prompt.Contains(actions)) Save(value);
                    }, ButtonKind.Primary, 14);
                    confirm.name = key + "-confirm";
                    actions.Add(confirm);
                    var cancel = Btn(CitizenText("cancel"), () =>
                    {
                        if (!current()) return;
                        prompt.Clear();
                        Ui.Show(slots, true);
                        origin.Focus();
                    }, ButtonKind.Secondary, 14);
                    cancel.name = key + "-cancel";
                    actions.Add(cancel);
                    cancel.Focus();
                }
                Button save = null;
                save = Btn(CitizenText(stored == null ? "preset_save" : "preset_swap"), () => Ask(look, save),
                    ButtonKind.Secondary, 13);
                save.name = key + "-save";
                Ui.SetEnabled(save, look.Available(profile) && look.GearAvailable(profile) && stored != look);
                row.Add(save);
                if (stored == null) continue;
                Button clear = null;
                clear = Btn(CitizenText("preset_clear"), () => Ask(null, clear), ButtonKind.Ghost, 13);
                clear.name = key + "-clear";
                row.Add(clear);
            }
            return shelf;
        }

        internal static PixelCitizen[] ProgressTrack(PlayerProfile profile, bool shop) =>
            ProgressTrack(profile, shop ? CitizenTrack.Shop : CitizenTrack.Levels, false);

        internal static PixelCitizen[] ProgressTrack(PlayerProfile profile, CitizenTrack track, bool missing)
        {
            bool Included(PixelCitizen citizen) => track == CitizenTrack.Cases ? citizen.CaseOnly :
                track == CitizenTrack.Shop ? citizen.Price > 0 : citizen.Level > 1;
            return PixelCitizen.All.Where(c => Included(c) && (!missing || !c.Available(profile)))
                .OrderBy(c => c.Available(profile) ? 1 : 0)
                .ThenBy(c => track == CitizenTrack.Cases ? c.DropValue : track == CitizenTrack.Shop ? c.Price : c.Level)
                .ThenBy(c => c.Id, System.StringComparer.Ordinal).ToArray();
        }

        // Compare actual drop probabilities. This only inspects the pool and never rolls it.
        internal static (ContainerKind source, double chance) CitizenSource(PlayerProfile profile,
            System.Collections.Generic.List<LootItem> pool, PixelCitizen citizen)
        {
            if (citizen == null || !citizen.CaseOnly || citizen.Available(profile)) return (null, 0);
            var target = pool.FirstOrDefault(item => item.Id == citizen.Ownership);
            if (target == null) return (null, 0);
            var candidates = Containers.Candidates(profile, pool, (int)target.Level);
            ContainerKind source = null;
            double best = 0;
            foreach (var kind in Containers.Kinds)
            {
                double chance = Containers.DropPercent(Containers.EffectiveOdds(pool, kind), target, candidates);
                if (chance > best || (source != null && chance == best && kind.Price < source.Price))
                {
                    best = chance;
                    source = kind;
                }
            }
            return (source, best);
        }

        void OpenProgress(CitizenTrack track)
        {
            OpenCitizenGallery(track: track);
            FocusProgress();
        }

        void FocusProgress()
        {
            var shelf = _content.Q("citizen-progress");
            if (shelf == null) return;
            var tab = shelf.Q<Button>("gamepad-progress-" + TrackKey(_progressTrack));
            shelf.schedule.Execute(() =>
            {
                if (!_content.Contains(shelf) || shelf.panel == null || tab == null) return;
                tab.Focus();
                _scroll.ScrollTo(tab);
            });
        }

        static string TrackKey(CitizenTrack track) =>
            track == CitizenTrack.Shop ? "shop" : track == CitizenTrack.Cases ? "cases" : "levels";

        VisualElement ProgressShelf(PlayerProfile profile, System.Func<bool> current, System.Action<string> refresh)
        {
            var shelf = Card(10);
            shelf.name = "citizen-progress";
            shelf.style.marginBottom = 8;
            var tabs = Ui.Row();
            tabs.style.flexWrap = Wrap.Wrap;
            shelf.Add(tabs);
            foreach (var group in new[] { CitizenTrack.Levels, CitizenTrack.Shop, CitizenTrack.Cases })
            {
                string key = TrackKey(group);
                string id = "gamepad-progress-" + key;
                var track = ProgressTrack(profile, group, false);
                var tab = Chip(CitizenText(key) + $"  {track.Count(c => c.Available(profile))}/{track.Length}",
                    _progressTrack == group, () =>
                    {
                        if (!current()) return;
                        _progressTrack = group;
                        refresh(id);
                    });
                tab.name = id;
                tabs.Add(tab);
            }
            var missing = Chip((_missingOnly ? "✓ " : "") + StatsView.Progress("missing"), _missingOnly, () =>
            {
                if (!current()) return;
                _missingOnly = !_missingOnly;
                refresh("gamepad-progress-missing");
            });
            missing.name = "gamepad-progress-missing";
            tabs.Add(missing);
            bool shop = _progressTrack == CitizenTrack.Shop;
            bool cases = _progressTrack == CitizenTrack.Cases;
            string summary = cases ? StatsView.Progress("case_help") :
                shop ? string.Format(CitizenText("track_balance"), profile.wallet)
                : string.Format(CitizenText("track_rank"), PixelCitizen.Rank(profile), ProfileLevel.Xp(profile));
            shelf.Add(ProgressText(summary, 14, Theme.Gold, true));
            var note = Caption(CitizenText("track_help"), 13, Theme.TextDim, 0, 5);
            note.style.whiteSpace = WhiteSpace.Normal;
            shelf.Add(note);
            var milestones = Ui.Row();
            milestones.style.flexWrap = Wrap.Wrap;
            shelf.Add(milestones);
            var items = ProgressTrack(profile, _progressTrack, _missingOnly);
            if (items.Length == 0) shelf.Add(ProgressText(StatsView.Progress("collected"), 14, GameColors.Success, true));
            var pool = cases ? Containers.Pool(profile) : null;
            foreach (var item in items)
            {
                bool open = item.Available(profile);
                int left = item.GoalCost - item.GoalProgress(profile);
                string requirement = cases ? CitizenText("cases") :
                    string.Format(CitizenText(shop ? "price" : "level"), shop ? item.Price : item.Level);
                string remaining = open ? CitizenText("owned") : left == 0 ? CitizenText("track_ready") :
                    string.Format(CitizenText(shop ? "track_short" : "xp_left"), left);
                if (cases && !open)
                {
                    var (source, chance) = CitizenSource(profile, pool, item);
                    remaining = source == null ? CitizenText("cases") :
                        StatsView.Progress("chance", source.DisplayName, chance);
                }
                var card = Btn("", () =>
                {
                    if (!current()) return;
                    _showProgress = false;
                    _previewCitizen = item.Saved(profile);
                    _confirmCitizen = null;
                    _status = "";
                    refresh(item.CaseOnly && !open ? "gamepad-citizen-cases" :
                        _customize ? "gamepad-citizen-color-" + _previewCitizen.ColorKey : "gamepad-citizen-customize");
                }, ButtonKind.Secondary, 13);
                card.name = "gamepad-progress-" + item.Id;
                card.style.width = 224;
                card.style.maxWidth = Length.Percent(100);
                card.style.height = StyleKeyword.Auto;
                card.style.minHeight = 90;
                card.style.flexGrow = 1;
                card.style.marginRight = card.style.marginBottom = 5;
                card.style.flexDirection = FlexDirection.Row;
                card.style.alignItems = Align.Center;
                Ui.Padding(card, 6, 8);
                var figure = new CitizenPortrait(36);
                figure.Set(item.Saved(profile));
                figure.style.marginRight = 8;
                card.Add(figure);
                var info = Ui.Column();
                info.pickingMode = PickingMode.Ignore;
                info.style.flexShrink = 1;
                info.style.minWidth = 0;
                var name = Ui.Text((item.Favorite(profile) ? "★ " : "") + item.Title, 14, Theme.Text, true);
                name.style.whiteSpace = WhiteSpace.Normal;
                info.Add(name);
                info.Add(Ui.Text(requirement, 12, Theme.TextDim));
                if (!cases)
                {
                    var meter = new ProgressBar(132, 5, open ? GameColors.Success : Theme.Gold);
                    meter.style.maxWidth = Length.Percent(100);
                    meter.Set(item.GoalProgress(profile) / (float)item.GoalCost);
                    info.Add(meter);
                }
                var state = Ui.Text(remaining, 13, open ? GameColors.Success : Theme.Gold);
                state.style.whiteSpace = WhiteSpace.Normal;
                info.Add(state);
                card.Add(info);
                if (PixelCitizen.Goal(profile) == item) Ui.Border(card, 2, Theme.Gold);
                card.RegisterCallback<FocusInEvent>(_ =>
                {
                    if (current() && card.panel != null) _scroll.ScrollTo(card);
                });
                milestones.Add(card);
            }
            return shelf;
        }

        VisualElement GreetingShelf(PlayerProfile profile, System.Func<bool> current, System.Action<string> refresh)
        {
            var shelf = Card(10);
            shelf.name = "citizen-greetings";
            shelf.style.marginBottom = 8;
            var help = Caption(CitizenText(Ui.ReducedMotion ? "greeting_still" : "greeting_help"),
                13, Theme.TextDim, 0, 5);
            help.style.whiteSpace = WhiteSpace.Normal;
            shelf.Add(help);
            var choices = Ui.Row();
            choices.style.flexWrap = Wrap.Wrap;
            shelf.Add(choices);
            string active = PixelCitizen.Greeting(profile);
            string pending = GreetingChoice(profile, _pendingGreeting);
            var look = _previewCitizen ?? PixelCitizen.Selected(profile);
            var selection = Caption("", 14, Theme.Gold, 0, 5);
            selection.style.whiteSpace = WhiteSpace.Normal;
            shelf.Add(selection);
            void ShowSelection()
            {
                selection.text = string.Format(CitizenText(pending == active ? "gesture_current" : "gesture_pending"),
                    CitizenText("greeting." + pending));
            }
            ShowSelection();
            var controls = new System.Collections.Generic.List<Button>();
            var apply = Btn(CitizenText("greeting_save"), () =>
            {
                if (!current() || pending == active) return;
                string error = Profiles.SetGreeting(profile, pending);
                _status = error ?? CitizenText("greeting_saved");
                if (error == null)
                {
                    _pendingGreeting = null;
                    GreetingChanged?.Invoke(pending);
                }
                refresh("gamepad-greeting-" + pending);
            }, ButtonKind.Primary, 14);
            apply.name = "gamepad-greeting-apply";
            Ui.SetEnabled(apply, pending != active);
            foreach (string key in PixelCitizen.Greetings)
            {
                Button button = null;
                button = Btn((active == key ? "✓ " : "") + CitizenText("greeting." + key), () =>
                {
                    if (!current()) return;
                    pending = _pendingGreeting = key;
                    ShowSelection();
                    _greetingStart = _time;
                    _previewGreeting = Ui.ReducedMotion ? null : key;
                    foreach (var choice in controls) Ui.Border(choice, 2, choice == button ? Theme.Gold : Theme.Line);
                    Ui.SetEnabled(apply, pending != active);
                }, ButtonKind.Secondary, 14);
                button.name = "gamepad-greeting-" + key;
                button.style.flexDirection = FlexDirection.Column;
                button.style.alignItems = Align.Center;
                button.style.justifyContent = Justify.Center;
                button.style.height = 96;
                button.style.minWidth = 100;
                var icon = new CitizenPortrait(38);
                icon.Set(look);
                icon.Greet(key, .35f);
                var label = Ui.Text(button.text, 13, active == key ? Theme.Gold : Theme.Text, true);
                label.pickingMode = PickingMode.Ignore;
                button.text = "";
                Ui.Padding(button, 4, 4);
                button.Add(icon);
                button.Add(label);
                if (key == pending) Ui.Border(button, 2, Theme.Gold);
                button.style.marginRight = button.style.marginBottom = 5;
                controls.Add(button);
                choices.Add(button);
            }
            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            actions.Add(apply);
            var undo = Btn(CitizenText("gesture_reset"), () =>
            {
                if (!current()) return;
                _pendingGreeting = _previewGreeting = null;
                _status = "";
                refresh("gamepad-greeting-" + active);
            }, ButtonKind.Ghost, 13);
            undo.name = "gamepad-greeting-reset";
            actions.Add(undo);
            shelf.Add(actions);
            return shelf;
        }

        VisualElement LookShelf(PixelCitizen look, System.Func<bool> current, System.Action<string> refresh)
        {
            var shelf = Ui.Column();
            var hint = Ui.Text(CitizenText("looks_hint"), 12, Theme.TextDim);
            hint.style.whiteSpace = WhiteSpace.Normal;
            shelf.Add(hint);
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            shelf.Add(row);
            for (int i = 0; i < PixelCitizen.Looks.Length; i++)
            {
                var variant = look.TryLook(i);
                string key = PixelCitizen.Looks[i].key;
                string target = "gamepad-citizen-look-" + key;
                var tile = Btn("", () =>
                {
                    if (!current() || look == variant) return;
                    _previewCitizen = variant;
                    _confirmCitizen = null;
                    _status = "";
                    refresh(target);
                }, ButtonKind.Secondary, 12);
                tile.name = target;
                tile.tooltip = variant.OutfitLabel;
                tile.style.width = 104;
                tile.style.height = 96;
                tile.style.marginRight = tile.style.marginBottom = 4;
                tile.style.flexDirection = FlexDirection.Column;
                tile.style.alignItems = Align.Center;
                tile.style.justifyContent = Justify.Center;
                Ui.Padding(tile, 0, 0);
                var portrait = new CitizenPortrait(40);
                portrait.Set(variant);
                portrait.pickingMode = PickingMode.Ignore;
                tile.Add(portrait);
                var label = Ui.Text(CitizenText("look." + key), 12, look == variant ? Theme.Gold : Theme.Text, true);
                if (!variant.GearAvailable(_shownProfile))
                {
                    tile.tooltip += " · " + CitizenText("cases");
                    tile.style.borderTopColor = Theme.Gold;
                    tile.style.borderTopWidth = 3;
                }
                label.pickingMode = PickingMode.Ignore;
                tile.Add(label);
                if (look == variant) Ui.Border(tile, 2, Theme.Gold);
                row.Add(tile);
            }
            return shelf;
        }

        void CitizenGallery(PlayerProfile profile)
        {
            var matches = new System.Collections.Generic.List<PixelCitizen>();
            var selected = PixelCitizen.Selected(profile);
            var look = _previewCitizen ?? selected;
            bool recoloring = look.Id == selected.Id && look != selected;
            bool available = look.Available(profile);
            bool lockedGear = !look.GearAvailable(profile);
            bool buying = !available && look.Price > 0 && !lockedGear;
            bool confirming = buying && look == _confirmCitizen;
            var page = Ui.Column();
            page.name = "citizen-gallery";
            _content.Add(page);

            bool Current() => _content.Contains(page) && Profiles.Active == profile && _shownProfile == profile;
            void Update(string target)
            {
                Rebuild();
                var next = _content.Q<Button>(target);
                _scroll.scrollOffset = Vector2.zero;
                next?.schedule.Execute(() =>
                {
                    if (next.panel != null && _content.Contains(next) && next.enabledInHierarchy &&
                        next.resolvedStyle.display != DisplayStyle.None)
                    {
                        next.Focus();
                        if (target.StartsWith("gamepad-progress-", System.StringComparison.Ordinal)) _scroll.ScrollTo(next);
                    }
                });
            }

            var banner = Card(12);
            banner.style.flexDirection = FlexDirection.Row;
            banner.style.alignItems = Align.Center;
            banner.style.marginBottom = 10;
            var stageRow = Ui.Row();
            stageRow.style.flexShrink = 0;
            stageRow.style.alignItems = Align.Center;
            banner.style.flexWrap = Wrap.Wrap;
            bool comparing = _comparePortraits && look != selected;
            if (comparing)
            {
                var current = Ui.Column();
                current.style.marginRight = 5;
                current.Add(CitizenStage(selected, 58, true));
                current.Add(Ui.Text(CitizenText("active"), 12, Theme.TextDim));
                stageRow.Add(current);
            }
            var preview = Ui.Column();
            preview.Add(CitizenStage(look, comparing ? 58 : 80));
            if (comparing) preview.Add(Ui.Text(CitizenText("preview"), 12, Theme.Gold));
            stageRow.Add(preview);
            banner.Add(stageRow);
            var detail = Ui.Column();
            detail.style.flexGrow = 1;
            detail.style.flexShrink = 1;
            detail.style.minWidth = 260;
            detail.style.marginLeft = 18;
            banner.Add(detail);
            var heading = Ui.Row();
            heading.style.flexWrap = Wrap.Wrap;
            heading.style.alignItems = Align.Center;
            var titleLabel = Ui.Text(look.Title, 23, Theme.Gold, true);
            titleLabel.style.marginRight = 10;
            heading.Add(titleLabel);
            bool favorite = look.Favorite(profile);
            var bookmark = Btn(CitizenText(favorite ? "unstar" : "star"), () =>
            {
                if (!Current()) return;
                _confirmCitizen = null;
                _status = Profiles.SetCitizenFavorite(profile, look.Id, !favorite) ?? "";
                Update("gamepad-citizen-star");
            }, ButtonKind.Ghost, 13);
            bookmark.name = "gamepad-citizen-star";
            bookmark.tooltip = CitizenText("star_hint");
            heading.Add(bookmark);
            bool pinned = PixelCitizen.Goal(profile)?.Id == look.Id;
            if (pinned || !available)
            {
                var goal = Btn(CitizenText(pinned ? "unpin" : "pin"), () =>
                {
                    if (!Current()) return;
                    _confirmCitizen = null;
                    _status = Profiles.SetCitizenGoal(profile, pinned ? null : look.Id) ?? "";
                    Update("gamepad-citizen-goal");
                }, ButtonKind.Ghost, 13);
                goal.name = "gamepad-citizen-goal";
                goal.tooltip = CitizenText("goal_hint");
                heading.Add(goal);
            }
            detail.Add(heading);
            detail.Add(Caption(CollectionProgress(profile) + "   ·   " + AccessLabel(profile, look), 14, Theme.Text, 0, 4));
            string note = CitizenText(recoloring ? "recolor_note" : "scope");
            if (confirming) note = string.Format(CitizenText("balance"), profile.wallet, profile.wallet - look.Price);
            else if (buying && profile.wallet < look.Price) note = string.Format(CitizenText("short"), look.Price - profile.wallet);
            else if (lockedGear || (!available && look.CaseOnly)) note = CitizenText("case_hint");
            else if (!available && !buying) note = string.Format(CitizenText("progress"), PixelCitizen.Rank(profile), look.Level);
            if (!available && !buying && !look.CaseOnly && !lockedGear) note += "  " + string.Format(CitizenText("xp_left"), look.RemainingXp(profile));
            var info = Caption(note, 13, confirming ? Theme.Gold : Theme.TextDim, 0, 6);
            info.style.whiteSpace = WhiteSpace.Normal;
            detail.Add(info);
            if (!confirming)
            {
                var edit = Chip(CitizenText(_customize ? "collapse" : "customize"), _customize, () =>
                {
                    if (!Current()) return;
                    _customize = !_customize;
                    Update("gamepad-citizen-customize");
                });
                edit.name = "gamepad-citizen-customize";
                heading.Add(edit);
            }
            var colors = Ui.Row();
            Ui.Show(colors, _customize && !confirming);
            colors.style.alignItems = Align.Center;
            colors.style.flexWrap = Wrap.Wrap;
            colors.style.marginTop = 6;
            detail.Add(colors);
            foreach (var color in PixelCitizen.Colors)
            {
                var painted = look.Painted(color.key);
                string id = "gamepad-citizen-color-" + color.key;
                var swatch = Btn("", () =>
                {
                    if (!Current() || look == painted) return;
                    _previewCitizen = painted;
                    _confirmCitizen = null;
                    _status = "";
                    Update(id);
                }, ButtonKind.Secondary, 13);
                swatch.name = id;
                swatch.tooltip = CitizenText("color." + color.key);
                swatch.style.width = 40;
                swatch.style.height = 34;
                swatch.style.marginRight = 5;
                swatch.style.justifyContent = Justify.Center;
                swatch.style.alignItems = Align.Center;
                Ui.Padding(swatch, 0, 0);
                var sample = Ui.Box();
                sample.style.backgroundColor = painted.Coat;
                sample.style.width = 28;
                sample.style.height = 22;
                sample.style.borderBottomWidth = 6;
                sample.style.borderBottomColor = painted.Trim;
                sample.pickingMode = PickingMode.Ignore;
                swatch.Add(sample);
                if (painted == look) Ui.Border(swatch, 2, Theme.Gold);
                colors.Add(swatch);
            }
            colors.Add(Ui.Text("✓ " + CitizenText("color." + look.ColorKey), 13, Theme.Gold, true));

            var gearRow = Ui.Row();
            Ui.Show(gearRow, _customize && !confirming);
            gearRow.style.flexWrap = Wrap.Wrap;
            gearRow.style.alignItems = Align.Center;
            gearRow.style.marginTop = 6;
            detail.Add(gearRow);
            foreach (string key in PixelCitizen.Accessories)
            {
                var variant = look.WithAccessory(key);
                string name = "gamepad-citizen-gear-" + key;
                bool locked = !variant.GearAvailable(profile);
                var chip = Chip((variant == look ? "✓ " : "") + variant.AccessoryTitle +
                    (locked ? " · " + CitizenText("cases") : ""),
                    variant == look, () =>
                    {
                        if (!Current() || variant == look) return;
                        _previewCitizen = variant;
                        _confirmCitizen = null;
                        _status = "";
                        Update(name);
                    });
                chip.name = name;
                chip.tooltip = CitizenText(locked ? "case_hint" : "gear_hint");
                chip.style.marginBottom = 4;
                gearRow.Add(chip);
            }
            if (look.StyleKey != "original")
            {
                var reset = Btn(CitizenText("base_look"), () =>
                {
                    if (!Current()) return;
                    _previewCitizen = PixelCitizen.Find(look.Id);
                    _confirmCitizen = null;
                    _status = "";
                    Update("gamepad-citizen-color-original");
                }, ButtonKind.Ghost, 13);
                reset.name = "gamepad-citizen-default";
                gearRow.Add(reset);
            }
            if (!confirming)
            {
                var toggle = Chip(CitizenText("looks"), _showLooks, () =>
                {
                    if (!Current()) return;
                    _showLooks = !_showLooks;
                    Update("gamepad-citizen-looks");
                });
                toggle.name = "gamepad-citizen-looks";
                gearRow.Add(toggle);
                if (_customize && _showLooks) detail.Add(LookShelf(look, Current, Update));
            }
            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.marginTop = 8;
            detail.Add(actions);
            if (lockedGear || (look.CaseOnly && !available))
            {
                var find = Btn(CaseText("sources"), () =>
                {
                    if (!Current()) return;
                    if (lockedGear) FindCaseReward(profile, PixelCitizen.GearId(look.AccessoryKey));
                    else FindCaseReward(profile, look.Ownership);
                }, ButtonKind.Primary, 14);
                find.name = "gamepad-citizen-cases";
                find.style.marginRight = 6;
                actions.Add(find);
            }
            if (look != selected && !lockedGear && (available || buying))
            {
                string label = available ? CitizenText(recoloring ? "apply_color" : "wear") : string.Format(
                    CitizenText(confirming ? "confirm" : "buy"), look.Price);
                var choose = Btn(label, () =>
                {
                    if (!Current()) return;
                    if (buying && !confirming)
                    {
                        _confirmCitizen = look;
                        Update("gamepad-citizen-cancel");
                        return;
                    }
                    if (confirming && _confirmCitizen != look) return;
                    _confirmCitizen = null;
                    string error = Profiles.ChooseCitizen(profile, look.Id, confirming, paint: look.ColorKey, accessory: look.AccessoryKey);
                    _status = error ?? string.Format(CitizenText("chosen"), look.Title);
                    if (error == null)
                    {
                        CitizenChanged?.Invoke(look);
                        _previewCitizen = null;
                        if (_citizenQuery.Length > 0) _citizenQuery = "";
                    }
                    Update(_showProgress ? "gamepad-citizen-progress" : _citizenFilter == 5 && look.Available(profile)
                        ? "gamepad-citizen-filter-5" : "gamepad-citizen-" + look.Id);
                }, ButtonKind.Primary, 14);
                choose.name = "gamepad-citizen-choose";
                choose.style.marginRight = 6;
                Ui.SetEnabled(choose, !buying || profile.wallet >= look.Price);
                actions.Add(choose);
            }
            if (look != selected)
            {
                var cancel = Btn(CitizenText("cancel"), () =>
                {
                    if (!Current()) return;
                    _previewCitizen = _confirmCitizen = null;
                    _status = "";
                    Update(_showProgress ? "gamepad-citizen-progress" : _citizenFilter == 5 && look.Available(profile)
                        ? "gamepad-citizen-filter-5" : "gamepad-citizen-" + look.Id);
                }, ButtonKind.Ghost, 14);
                cancel.name = "gamepad-citizen-cancel";
                actions.Add(cancel);
            }
            if (!confirming)
            {
                var progress = Btn(CitizenText("track"), () =>
                {
                    if (!Current()) return;
                    _showProgress = !_showProgress;
                    _showPresets = _showGreetings = false;
                    _pendingGreeting = _previewGreeting = null;
                    _status = "";
                    Update("gamepad-citizen-progress");
                    if (_showProgress) FocusProgress();
                }, _showProgress ? ButtonKind.Primary : ButtonKind.Ghost, 13);
                progress.name = "gamepad-citizen-progress";
                actions.Add(progress);
                var greetings = Btn(CitizenText("greetings"), () =>
                {
                    if (!Current()) return;
                    _showGreetings = !_showGreetings;
                    _showProgress = false;
                    _showPresets = false;
                    _pendingGreeting = _previewGreeting = null;
                    _status = "";
                    Update("gamepad-citizen-greetings");
                }, _showGreetings ? ButtonKind.Primary : ButtonKind.Ghost, 13);
                greetings.name = "gamepad-citizen-greetings";
                actions.Add(greetings);
                var presets = Btn(CitizenText(_showPresets ? "preset_hide" : "presets"), () =>
                {
                    if (!Current()) return;
                    _showPresets = !_showPresets;
                    _showProgress = false;
                    _showGreetings = false;
                    _pendingGreeting = _previewGreeting = null;
                    _status = "";
                    Update("gamepad-citizen-presets");
                }, ButtonKind.Ghost, 13);
                presets.name = "gamepad-citizen-presets";
                actions.Add(presets);
                var street = Btn(CitizenText("street"), () =>
                {
                    if (!Current()) return;
                    _showStreet = !_showStreet;
                    if (_showStreet)
                    {
                        string mode = ReadMenuWeather?.Invoke() ?? "clear";
                        _followOutfit = mode == "outfit";
                        _weather = MenuHighwayOverlay.WeatherFor(mode, look);
                    }
                    _streetClock = _streetFrame = 0;
                    Update("gamepad-citizen-street");
                }, _showStreet ? ButtonKind.Primary : ButtonKind.Ghost, 13);
                street.name = "gamepad-citizen-street";
                actions.Add(street);
                var scene = Btn(CitizenText(_stageLight == 0 ? "day" : _stageLight == 1 ? "dusk" : "night"), () =>
                {
                    if (!Current()) return;
                    _stageLight = (_stageLight + 1) % 3;
                    Update("gamepad-citizen-light");
                }, ButtonKind.Ghost, 13);
                scene.name = "gamepad-citizen-light";
                scene.tooltip = CitizenText("light_hint");
                if (_showStreet || _customize) actions.Add(scene);
                if (look != selected)
                {
                    var compare = Btn(CitizenText(comparing ? "single" : "compare"), () =>
                    {
                        if (!Current()) return;
                        _comparePortraits = !_comparePortraits;
                        Update("gamepad-citizen-compare");
                    }, ButtonKind.Ghost, 13);
                    compare.name = "gamepad-citizen-compare";
                    actions.Add(compare);
                }
            }
            if (!confirming && (_customize || _showStreet) && !Ui.ReducedMotion)
            {
                var pose = Btn(CitizenText(_portraitStill ? "walk" : "stand"), () =>
                {
                    if (!Current()) return;
                    _portraitStill = !_portraitStill;
                    Update("gamepad-citizen-pose");
                }, ButtonKind.Ghost, 13);
                pose.name = "gamepad-citizen-pose";
                actions.Add(pose);
                if (!_portraitStill)
                {
                    var flip = Btn(CitizenText("turn"), () =>
                    {
                        if (!Current()) return;
                        _portraitLeft = !_portraitLeft;
                        Update("gamepad-citizen-turn");
                    }, ButtonKind.Ghost, 13);
                    flip.name = "gamepad-citizen-turn";
                    actions.Add(flip);
                }
            }
            page.Add(banner);
            if (_showStreet && !confirming) page.Add(StreetPreview(look, PixelCitizen.Greeting(profile), Current, Update));
            if (_showPresets && !confirming) page.Add(PresetShelf(profile, look, Current, Update));
            if (_showGreetings && !confirming) page.Add(GreetingShelf(profile, Current, Update));
            if (_showProgress && !confirming)
            {
                page.Add(ProgressShelf(profile, Current, Update));
                return;
            }

            var browse = Ui.Row();
            browse.style.alignItems = Align.Center;
            browse.style.justifyContent = Justify.Center;
            void Browse(int delta)
            {
                if (!Current() || matches.Count == 0) return;
                int at = matches.FindIndex(c => c.Id == look.Id);
                int target = at < 0 ? (delta > 0 ? 0 : matches.Count - 1)
                    : (at + delta + matches.Count) % matches.Count;
                _previewCitizen = matches[target].Saved(profile);
                _confirmCitizen = null;
                _status = "";
                Update(delta > 0 ? "gamepad-citizen-next" : "gamepad-citizen-prev");
            }
            var prev = Btn("‹", () => Browse(-1), ButtonKind.Secondary, 20);
            var nextLook = Btn("›", () => Browse(1), ButtonKind.Secondary, 20);
            prev.name = "gamepad-citizen-prev";
            nextLook.name = "gamepad-citizen-next";
            prev.tooltip = CitizenText("previous");
            nextLook.tooltip = CitizenText("next_look");
            var position = Ui.Text("", 14, Theme.Text, true);
            position.style.marginLeft = position.style.marginRight = 16;
            browse.Add(prev);
            browse.Add(position);
            browse.Add(nextLook);
            browse.style.marginBottom = 8;
            page.Add(browse);

            var filters = Ui.Row();
            filters.style.flexWrap = Wrap.Wrap;
            string[] keys = { "all", "owned", "levels", "shop", "favorites", "ready", "cases" };
            for (int i = 0; i < keys.Length; i++)
            {
                int filter = i;
                var chip = Chip(CitizenText(keys[i]) + "  " + PixelCitizen.All.Count(c => MatchesFilter(c, profile, filter)), i == _citizenFilter, () =>
                {
                    if (!Current()) return;
                    _citizenFilter = filter;
                    _confirmCitizen = null;
                    _status = "";
                    Update("gamepad-citizen-filter-" + filter);
                });
                chip.name = "gamepad-citizen-filter-" + i;
                chip.style.flexGrow = 1;
                filters.Add(chip);
            }
            page.Add(filters);
            var tiles = new System.Collections.Generic.List<(Button button, string terms, PixelCitizen citizen)>();
            MenuSearchBar search = null;
            var empty = Ui.Text(CitizenText("empty"), 14, Theme.TextDim);
            empty.style.whiteSpace = WhiteSpace.Normal;
            void Filter(string query)
            {
                _citizenQuery = query ?? "";
                var words = MenuSearchBar.Terms(_citizenQuery);
                matches.Clear();
                int hits = 0;
                foreach (var tile in tiles)
                {
                    bool match = MenuSearchBar.Matches(tile.terms, words);
                    Ui.Show(tile.button, match);
                    if (match)
                    {
                        matches.Add(tile.citizen);
                        hits++;
                    }
                }
                search?.Count(hits, tiles.Count);
                int index = matches.FindIndex(c => c.Id == look.Id);
                position.text = index < 0 ? string.Format(CitizenText("found"), hits)
                    : $"{index + 1} / {hits}";
                Ui.Show(browse, hits > 1 || (hits == 1 && index < 0));
                empty.text = CitizenText(words.Length != 0 ? "empty" :
                    _citizenFilter == 4 ? "no_stars" : _citizenFilter == 5 ? "no_ready" : "empty");
                Ui.Show(empty, hits == 0);
            }
            search = CitizenSearch(Filter);
            page.Add(search);
            page.Add(empty);
            var grid = Ui.Row();
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.justifyContent = Justify.Center;
            page.Add(grid);
            foreach (var item in PixelCitizen.All)
            {
                bool unlocked = item.Available(profile);
                if (!MatchesFilter(item, profile, _citizenFilter)) continue;
                var savedLook = item.Saved(profile);
                var tile = Btn("", () =>
                {
                    if (!Current()) return;
                    _previewCitizen = savedLook;
                    _confirmCitizen = null;
                    _status = "";
                    Update(item.CaseOnly && !unlocked ? "gamepad-citizen-cases" :
                        savedLook != selected && (unlocked || (item.Price > 0 && profile.wallet >= item.Price))
                        ? "gamepad-citizen-choose" : _customize ? "gamepad-citizen-color-" + savedLook.ColorKey : "gamepad-citizen-customize");
                }, ButtonKind.Secondary, 14);
                tile.name = "gamepad-citizen-" + item.Id;
                tile.style.flexBasis = 154;
                tile.style.flexGrow = 1;
                tile.style.maxWidth = 202;
                tile.style.height = 154;
                tile.style.flexShrink = 0;
                tile.style.flexDirection = FlexDirection.Column;
                tile.style.alignItems = Align.Center;
                tile.style.marginRight = tile.style.marginTop = 8;
                if (look.Id == item.Id) Ui.Border(tile, 2, Theme.Gold);
                var figure = new CitizenPortrait(48);
                figure.Set(look.Id == item.Id ? look : savedLook);
                tile.Add(figure);
                var title = Ui.Text((item.Id == selected.Id ? "✓ " : "") + (item.Favorite(profile) ? "★ " : "") + item.Title, 14, Theme.Text, true);
                title.pickingMode = PickingMode.Ignore;
                tile.Add(title);
                var access = Ui.Text(AccessLabel(profile, item), 14, unlocked ? GameColors.Success : Theme.Gold);
                access.pickingMode = PickingMode.Ignore;
                tile.Add(access);
                tile.RegisterCallback<FocusInEvent>(_ =>
                {
                    if (Current() && tile.panel != null) _scroll.ScrollTo(tile);
                });
                grid.Add(tile);
                tile.tooltip = savedLook.OutfitLabel;
                tiles.Add((tile, savedLook.OutfitLabel + " " + access.text, item));
            }
            Filter(_citizenQuery);
        }
    }
}
