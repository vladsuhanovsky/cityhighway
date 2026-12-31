import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";

const get = path => readFileSync(new URL("../" + path, import.meta.url), "utf8");
const view = get("Assets/CityHighways/Presentation/MainMenuView.cs");
const road = get("Assets/CityHighways/Presentation/MenuHighwayOverlay.cs");
const route = get("Assets/CityHighways/Presentation/MenuRoadDeparture.cs");
test("departure follows the painted lanes and exit ramp", () => {
    assert.match(road, /MenuRoadDeparture\.LaneY\(r.height, right\)/);
    for (const key of ["ExitStart", "ExitEnd", "ExitRise"]) assert.ok(road.includes("MenuRoadDeparture." + key));
});

test("tutorial links, history filters and room availability stay wired", () => {
    const tutorial = get("Assets/CityHighways/Presentation/MainMenuView.Tutorial.cs");
    const stats = get("Assets/CityHighways/Presentation/MenuStatsPage.cs");
    const online = get("Assets/CityHighways/Presentation/MenuOnlinePage.cs");
    assert.ok(tutorial.includes("ShowPlayerBook(PlayerBookView.LessonPage(mode))"));
    assert.ok(stats.includes("MatchesQuery(game, _historyQuery)"));
    assert.ok(online.includes("Ui.SetEnabled(enter, available &&"));
    assert.ok(online.includes("menu.online.full"));
});

test("profile goals link to filtered achievements and expose localized search", () => {
    const page = get("Assets/CityHighways/Presentation/MenuProfilePage.cs");
    assert.ok(page.includes("_achievementQuery = goal.Title"));
    assert.ok(page.includes("MatchesGoal(item.text, _achievementQuery)"));
    for (const lang of [ru, en])
        for (const key of ["profile.goal.next", "profile.goal.search"]) assert.ok(translated(lang, key));
});

test("news reader supports short windows and keyboard paging", () => {
    assert.ok(view.includes("reader.scrollOffset = Vector2.zero"));
    assert.ok(view.includes("KeyCode.PageDown") && view.includes("KeyCode.PageUp"));
    assert.ok(view.includes("illustration.MarkDirtyRepaint()"));
});

test("campaign separates daily and mission views without losing the selected filters", () => {
    const page = get("Assets/CityHighways/Presentation/MainMenuView.Campaign.cs");
    const switcher = page.slice(page.indexOf("void SelectPanel("), page.indexOf("Button Tab("));
    assert.ok(switcher.includes("Ui.Show(dailyCard, daily)"));
    assert.ok(switcher.includes("Ui.Show(missions, !daily)"));
    assert.ok(switcher.includes("daily ? dailyOffset : missionOffset"));
    assert.doesNotMatch(switcher, /_missionQuery =|_missionFilter =/);
    assert.ok(page.includes('mission.Coop ? "campaign-coop-grid" : "campaign-classic-grid"'));
    assert.ok(page.includes("grid.style.flexWrap = Wrap.Wrap;"));
    assert.ok(page.includes("preview.ShowCity(daily.MapPath, _previewMaps)"));
    assert.ok(page.includes("Ui.SetEnabled(practice, classicOpen)"));
});

test("campaign study returns to the same owner's briefing and rechecks access before launch", () => {
    const page = get("Assets/CityHighways/Presentation/MainMenuView.Campaign.cs");
    const book = get("Assets/CityHighways/Presentation/PlayerBookView.cs");
    const resume = page.slice(page.indexOf("void ReturnToCampaign("), page.indexOf("bool CampaignDialogActive("));
    assert.match(resume, /owner != CampaignStorage\.Owner\(Profiles\.Active\)[\s\S]*ShowCampaignBriefing\(CampaignCatalog\.Find\(missionId\), owner\)/);
    assert.ok(book.includes("ReturnToCampaign(acknowledge && !startTraining)"));
    assert.match(page, /CampaignMenuPolicy\.CanLaunch\(mission.Id, current,[\s\S]*!ModeAccess\.Open\(Profiles.Active, mode\)[\s\S]*_app\.StartGame\(mission.CreateSetup/);
    assert.ok(page.includes("fresh.setup.campaignMission != mission.Id"));
    assert.ok(page.includes("StudyFromCampaign(mode, owner, mission.Id)"));
});

test("campaign offers a briefing shortcut without bypassing launch checks", () => {
    const page = get("Assets/CityHighways/Presentation/MainMenuView.Campaign.cs");
    assert.ok(page.includes("ShowCampaignBriefing(currentMission, owner)"));
    assert.ok(page.includes("ChapterProgress(mission.Coop, completed, medals)"));
    assert.ok(page.includes("Ui.SetEnabled(start, launch)"));
});

test("settings search keeps each category independent and the theme editor together", () => {
    const settings = get("Assets/CityHighways/Presentation/MenuSettingsPage.cs");
    assert.ok(settings.includes("_queries.TryGetValue(category"));
    assert.ok(settings.includes("editor.Add(text)") && settings.includes("editor.Add(actions)"));
    assert.ok(settings.includes("section.Insert(1, search)"));
});

test("lobby refresh detaches stale filters and lets players retry", () => {
    const online = get("Assets/CityHighways/Presentation/MenuOnlinePage.cs");
    assert.match(online, /_applyLobbyFilters = null;[\s\S]*?QueryLobbies[\s\S]*?request != _lobbyRequest/);
    assert.ok(online.includes("menu.online.retry"));
    assert.ok(online.includes("MatchesLobby(item.name, item.joinable"));
});

test("friend search precedes paging and account changes clear record queries", () => {
    const clubs = get("Assets/CityHighways/Presentation/MenuClubPage.cs");
    assert.match(clubs, /records\.Where[\s\S]*?filtered\.GroupBy[\s\S]*?shown \+ 6/);
    assert.ok(clubs.includes("_friendQuery = _localQuery ="));
    assert.ok(clubs.includes("result.enableRichText = details.enableRichText = false"));
});

test("network and local leaderboard controls have unique labels and complete counters", () => {
    const keys = [
        "online.host", "online.enter", "online.connect_lan", "online.try_lan", "online.profile_hint",
        "clubs.local", "clubs.open_local", "clubs.mine", "clubs.order_map", "clubs.order_points",
        "clubs.order_recent", "clubs.local_totals", "clubs.local_intro"
    ];
    for (const lang of [ru, en]) {
        for (const suffix of keys) {
            const key = "menu." + suffix;
            assert.equal(lang.filter(entry => entry.key === key).length, 1, key);
            assert.ok(translated(lang, key).trim(), key);
        }
        const totals = translated(lang, "menu.clubs.local_totals");
        assert.deepEqual(totals.match(/\{\d+\}/g)?.sort(), ["{0}", "{1}", "{2}"]);
        assert.match(translated(lang, "menu.online.dynamic.lan_help"), /\{0\}/);
    }
});

test("search prompts and empty states have both translations", () => {
    for (const key of ["menu.settings.search","menu.settings.search_empty","menu.online.search","menu.online.free_only","menu.online.retry","menu.clubs.find_record","menu.clubs.show_more"])
        for (const lang of [ru, en]) assert.ok(translated(lang, key), key);
});

test("setup choices keep arrow navigation and return focus to the selected control", () => {
    assert.ok(view.includes('OpenSetupChoices(key == "map")'));
    assert.ok(view.includes("BeginMenuDialog(origin, Page.NewGame)"));
    assert.ok(view.includes("group.Add(Arrow(-1))") && view.includes("group.Add(Arrow(1))"));
    assert.ok(view.includes("scroll.ScrollTo(option)"));
    assert.match(view, /_page == Page.NewGame \|\| _page == Page.Settings\)\) _dialogOrigin\?\.Focus\(\)/);
});

test("history uses the filtered selection for replay, results and paging", () => {
    const stats = get("Assets/CityHighways/Presentation/MenuStatsPage.cs");
    assert.match(stats, /IncludesGame\(_filter[\s\S]*?MatchesQuery\(game, _historyQuery\)[\s\S]*?mine.total > high/);
    assert.ok(stats.includes("HistoryFilter.Replay"));
    assert.ok(stats.includes("ShowPage(0)"));
});

test("setup and history translations keep matching parameters", () => {
    for (const key of ["menu.new_game.choose_map","menu.new_game.choose_scenario","menu.stats.has_replay","menu.stats.selection_summary","menu.stats.best_replay"]) {
        const labels = [ru, en].map(lang => translated(lang, key));
        assert.ok(labels.every(Boolean), key);
        const args = labels.map(label => (label.match(/\{\d+\}/g) || []).sort());
        assert.deepEqual(args[0], args[1], key);
    }
});

test("cooperative rules use localized labels with the same team and crisis parameters", () => {
    const rules = get("Assets/CityHighways/Presentation/MenuRulesPage.cs");
    const keys = new Set(Array.from(rules.matchAll(/LocalizationService\.Get\("(rules\.team\.[\w.]+)"\)/g), match => match[1]));
    for (const key of ["players", "target", "crisis"]) assert.ok(keys.has("rules.team." + key));
    for (const key of keys) {
        const expected = key === "rules.team.crisis" ? ["{0}", "{1}", "{2}"]
            : ["rules.team.players", "rules.team.target"].includes(key) ? ["{0}"] : [];
        for (const lang of [ru, en]) {
            const label = translated(lang, key);
            assert.ok(label, key);
            assert.deepEqual((label.match(/\{\d+\}/g) || []).sort(), expected, key);
        }
    }
});

test("rules search returns to the selected page without truncating matches", () => {
    const rules = get("Assets/CityHighways/Presentation/MenuRulesPage.cs");
    assert.ok(rules.includes("OnSearch(query, _returnIndex)"));
    assert.ok(rules.includes("Math.Max(0, restore) / pageSize"));
    assert.ok(rules.includes("Select(target, found)"));
    assert.ok(!rules.includes(".Take(30)"));
});

test("wallet filters the entire ledger before paging", () => {
    const profile = get("Assets/CityHighways/Presentation/MenuProfilePage.cs");
    assert.match(profile, /MatchesWallet\(item.entry[\s\S]*?matches.Add\(item\)[\s\S]*?pager.Show\(matches.Count, page\)/);
    assert.ok(profile.includes("_achievementQuery = _walletQuery ="));
    assert.ok(profile.includes("note.enableRichText = false"));
});

test("destructive save dialogs identify primary and backup separately", () => {
    assert.ok(view.includes("SavePreview(saved ?? SaveSystem.Load(), false)"));
    assert.ok(view.includes("SavePreview(recovery?.Preview, true)"));
    assert.ok(view.includes("home-save-comparison"));
    assert.ok(view.includes("names.enableRichText = false"));
});

test("journal and wallet pages and save summaries have matching localization arguments", () => {
    for (const key of ["menu.pager.previous","menu.pager.next","profile.wallet.find","profile.wallet.selection","menu.rules.results_back","menu.rules.found","magnate.journal.earlier","magnate.journal.later","magnate.journal.all","magnate.journal.latest","magnate.journal.round","menu.save.other_map","menu.save.current","menu.save.backup","menu.save.unavailable","menu.save.turn_time"]) {
        const labels = [ru, en].map(lang => translated(lang, key));
        assert.ok(labels.every(Boolean), key);
        const args = labels.map(label => (label.match(/\{\d+\}/g) || []).sort());
        assert.deepEqual(args[0], args[1], key);
    }
});

test("tutorial preview uses the selected mode and defers the match until confirmation", () => {
    const tutorial = get("Assets/CityHighways/Presentation/MainMenuView.Tutorial.cs");
    const shortcut = tutorial.slice(tutorial.indexOf("_nextLesson.clicked"), tutorial.indexOf("shortcuts.Add(_nextLesson)"));
    assert.match(shortcut, /ModeAccess\.Recommended\(Profiles\.Active\)/);
    assert.ok(shortcut.includes("ShowTrainingGoal(mode.Value, target)"));
    assert.doesNotMatch(shortcut, /StartTraining\(|TrainOrStudy\(/);
    assert.match(tutorial, /ReferenceEquals\(owner, Profiles\.Active\)\) TrainOrStudy\(mode\)/);
    assert.ok(tutorial.includes("config.CoopOrdersToWin(team)"));
    for (const locale of [ru, en]) {
        for (const [mode, loadArgs] of [["classic", 1], ["coop", 2], ["magnate", 2]]) {
            for (const [kind, count] of [["load", loadArgs], ["goal", mode === "coop" ? 2 : 0]]) {
                const key = "menu.learning." + kind + "_" + mode;
                const line = translated(locale, key);
                assert.ok(line, key);
                assert.deepEqual((line.match(/\{\d+\}/g) || []).sort(), ["{0}", "{1}"].slice(0, count), key);
            }
        }
    }
});

test("tutorial shortcuts navigate without starting a match and dialogs isolate input", () => {
    const tutorial = get("Assets/CityHighways/Presentation/MainMenuView.Tutorial.cs");
    assert.ok(tutorial.includes("content.ScrollTo(target)"));
    assert.equal((tutorial.match(/BeginMenuDialog\(_tutorialCards/g) || []).length, 2);
    assert.ok(tutorial.includes("ShowCoopBriefing(_coopStep)"));
    assert.ok(tutorial.includes("ShowCoopBriefing(target)"));
    assert.ok(view.includes("_page == Page.Tutorial || _page == Page.NewGame"));
});

test("style preview and purchases use distinct actions and reset across profiles", () => {
    const profile = get("Assets/CityHighways/Presentation/MenuProfilePage.cs");
    const preview = profile.slice(profile.indexOf("void Preview()", profile.indexOf("VisualElement StyleCell(")), profile.indexOf("var tryOn = Btn("));
    assert.ok(preview.includes("ToggleStyle(_stylePreview, item)"));
    assert.doesNotMatch(preview, /Profiles\.(Buy|EquipStyle)/);
    assert.match(profile, /_shownProfile != profile[\s\S]*?_stylePreview.Clear\(\)[\s\S]*?_styleQuery = ""/);
    assert.ok(profile.includes("Profiles.Buy(profile, item)"));
});

test("tutorial, fleet and style translations have matching placeholders", () => {
    const keys = ["menu.tutorial.next_lesson","menu.tutorial.resume_step","profile.style.owned","profile.style.mastery","profile.style.collection","profile.style.price","profile.style.total","profile.style.show_preview","profile.style.reset","profile.style.rewards","profile.style.worn","profile.style.by_price","profile.style.by_name","profile.style.search","profile.style.undo","profile.style.try","profile.style.equipped","profile.style.bought","profile.style.buy","magnate.fleet.assigned","magnate.fleet.available","magnate.fleet.notice","magnate.fleet.truck","magnate.fleet.blocked","magnate.fleet.pickup","magnate.fleet.send","magnate.fleet.loaded","magnate.fleet.planned","magnate.fleet.moving","magnate.fleet.unreachable","magnate.fleet.idle","magnate.fleet.clear_first","magnate.fleet.performance"];
    for (const key of keys) {
        const labels = [ru, en].map(lang => translated(lang, key));
        assert.ok(labels.every(Boolean), key);
        const args = labels.map(label => (label.match(/\{\d+\}/g) || []).sort());
        assert.deepEqual(args[0], args[1], key);
    }
});

test("timer and difficulty share the accessible setup list", () => {
    for (const id of ["new-game-timers", "new-game-difficulties", "new-game-maps", "new-game-scenarios"])
        assert.ok(view.includes('"' + id + '"'));
    assert.ok(view.includes("OpenSetupList(_timerButton") && view.includes("OpenSetupList(_difficultyButton"));
    assert.ok(view.includes("GameSetup.TurnTimerOptions") && view.includes("rules.CoopOrdersToWin(players)"));
    assert.ok(view.includes("scroll.ScrollTo(option)") && view.includes("(selected ?? back).Focus()"));
});

test("lobby separates host settings and rejects stale disconnects", () => {
    const online = get("Assets/CityHighways/Presentation/MenuOnlinePage.cs");
    for (const id of ["online-roster-summary", "online-mode", "online-world", "online-invitations"])
        assert.ok(online.includes(id));
    assert.ok(online.includes("ReferenceEquals(host, _session) && CanRemoveSeat(host.Seats, index, seat)"));
    assert.ok(online.includes("Ui.Show(_hostControls, host)") && online.includes("Ui.Show(_lobbyError, true)"));
    assert.ok(online.includes("name.enableRichText = false"));
});

test("match controls and fleet forecast have matching translation slots", () => {
    for (const key of [
        "menu.new_game.seconds",
        "menu.new_game.unlimited",
        "menu.new_game.magnate_rules",
        "menu.new_game.coop_rules",
        "menu.online.settings",
        "menu.online.confirm_disconnect",
        "menu.online.keep",
        "menu.online.need_player",
        "magnate.forecast.short",
        "magnate.forecast.title",
        "magnate.forecast.scope",
        "magnate.forecast.clear",
        "magnate.forecast.load",
        "magnate.forecast.exclusive",
        "magnate.forecast.idle"
    ]) {
        const labels = [ru, en].map(lang => translated(lang, key));
        assert.ok(labels.every(Boolean), key);
        const slots = text => (text.match(/\{\d+\}/g) || []).sort();
        assert.deepEqual(slots(labels[0]), slots(labels[1]), key);
    }
});

test("city previews read the same maps as the match and stay hidden for procedural games", () => {
    const online = get("Assets/CityHighways/Presentation/MenuOnlinePage.cs");
    assert.ok(view.includes("CityHighwaysApp.LoadMap(path)"));
    assert.ok(view.includes("Ui.Show(_cityDiagram, classic)"));
    assert.ok(view.includes("diagram.ShowCity(GameSetup.Maps[i].Path, _previewMaps)"));
    assert.ok(online.includes("_diagram.ShowCity(GameSetup.MapOf(_setup.mapResourcePath).Path, _maps)"));
    assert.ok(online.includes("settings.Add(_diagram)") && online.includes("_hostControls.Add(settings)"));
    assert.ok(view.includes("RoadPiecesFor(_setup.players.Count)"));
});

test("all built-in city diagrams have drawable locations and connected road endpoints", () => {
    const setup = get("Assets/CityHighways/Presentation/GameSetup.cs");
    const maps = [
        ["moscow", get("Assets/CityHighways/Resources/CityHighways/Maps/moscow.json")],
        ["amsterdam", get("Assets/CityHighways/Resources/CityHighways/Maps/amsterdam.json")],
        ["chongqing", get("Assets/CityHighways/Resources/CityHighways/Maps/chongqing.json")],
        ["paris", get("Assets/CityHighways/Resources/CityHighways/Maps/paris.json")],
        ["berlin", get("Assets/CityHighways/Resources/CityHighways/Maps/berlin.json")],
    ];
    for (const [city, json] of maps) {
        assert.ok(setup.includes("CityHighways/Maps/" + city), city);
        const { locations, roads } = JSON.parse(json.replace(/^\uFEFF/, ""));
        const ids = new Set(locations.map(p => p.id));
        assert.ok(ids.size > 1 && roads.length > 0, city);
        for (const p of locations) {
            assert.ok(p.x >= 0 && p.x <= 1 && p.y >= 0 && p.y <= 1, city + "/" + p.id);
        }
        for (const r of roads) assert.ok(ids.has(r.from) && ids.has(r.to), city + "/" + r.id);
    }
});

test("city and route comparisons keep localized numeric fields", () => {
    for (const key of [
        "menu.diagram.unavailable",
        "menu.diagram.stats",
        "menu.diagram.auto",
        "magnate.detour.metrics",
        "magnate.detour.compare",
        "magnate.detour.center",
        "magnate.detour.apply",
        "magnate.detour.saved",
        "magnate.detour.stale"
    ]) {
        const labels = [ru, en].map(lang => translated(lang, key));
        assert.ok(labels.every(Boolean), key);
        const slots = text => (text.match(/\{\d+\}/g) || []).sort();
        assert.deepEqual(slots(labels[0]), slots(labels[1]), key);
    }
});

test("the profile replaces wardrobe navigation with a searchable citizen gallery", () => {
    const profile = get("Assets/CityHighways/Presentation/MenuProfilePage.cs");
    const gallery = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    assert.ok(profile.includes("case Tab.Wardrobe: CitizenGallery(profile)"));
    assert.doesNotMatch(profile, /new ProfileAvatarPreviewStage|new TurntableCharacter|CharacterTab\(/);
    assert.match(profile, /var stage = CitizenStage\(selected, 126\);[\s\S]*?stage\.name = "profile-active-hero";[\s\S]*?left\.Add\(stage\)/);
    assert.ok(gallery.includes("CitizenSearch(Filter)") && gallery.includes("MenuSearchBar.Matches"));
    assert.ok(gallery.includes("Profiles.ChooseCitizen(profile, look.Id, confirming, paint: look.ColorKey, accessory: look.AccessoryKey)"));
    assert.ok(gallery.includes("if (buying && !confirming)") && gallery.includes("Profiles.Active == profile"));
    for (const match of gallery.matchAll(/CitizenText\("([a-z]+)"\)/g))
        for (const lang of [ru, en]) assert.ok(translated(lang, "citizen." + match[1]), match[1]);
});

test("citizen names and unlock conditions use stable localized catalog entries", () => {
    const catalog = get("Assets/CityHighways/Presentation/PixelCitizen.cs");
    const ids = [...catalog.matchAll(/new PixelCitizen\("([a-z]+)"/g)].map(m => m[1]);
    assert.equal(ids.length, 29);
    assert.equal(new Set(ids).size, ids.length);
    for (const id of ids)
        for (const lang of [ru, en]) assert.ok(translated(lang, "citizen.name." + id), id);
});

test("sidewalk, profile and local city pedestrian share the same character", () => {
    const appearance = get("Assets/CityHighways/Presentation/ProfileAppearance.cs");
    const walker = get("Assets/CityHighways/Presentation/City3D/CityProfileWalker.cs");
    assert.ok(road.includes("DrawSidewalk(r.width") && road.includes("DrawWalker(_mesh, Citizen,") && road.includes("actor.Draw(mesh"));
    assert.ok(road.includes("still ? -1 : PixelCitizen.Step("));
    assert.ok(view.includes("_highway.Citizen = PixelCitizen.Selected(player)"));
    assert.ok(appearance.includes("snapshot.Citizen = PixelCitizen.Selected(profile)"));
    assert.ok(walker.includes("citizen.Pixels(i - 1)") && walker.includes("FilterMode.Point"));
    assert.ok(walker.includes("RenderPipelineManager.beginCameraRendering -= FaceCamera"));
    assert.ok(walker.includes("FreePixelResource(_atlas)"));
});

test("city team news links to previews in both languages", () => {
    assert.ok(view.includes("PixelCitizen.Find(PixelCitizen.CityTeam[i])"));
    for (const lang of [ru, en])
        for (const suffix of ["", ".short", ".body"])
            assert.ok(translated(lang, "menu.news.city_team" + suffix));
});

test("style set tiles are preview only and have localized names", () => {
    const source = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    const shelf = source.slice(source.indexOf("VisualElement LookShelf("), source.indexOf("void CitizenGallery("));
    assert.ok(shelf.includes("_previewCitizen = variant"));
    assert.ok(shelf.includes("_confirmCitizen = null"));
    assert.doesNotMatch(shelf, /ChooseCitizen|Purchase\(|SetGreeting\(/);
    for (const lang of [ru, en])
        for (const key of ["looks", "looks_hint", "look.night", "look.festival", "look.winter", "look.office", "look.park"])
            assert.ok(translated(lang, "citizen." + key));
});

test("all eight colors and preview controls have translations", () => {
    const catalog = get("Assets/CityHighways/Presentation/PixelCitizen.cs");
    const keys = [...catalog.matchAll(/\("([a-z]+)", (?:0x[A-F0-9]+|0), (?:0x[A-F0-9]+|0)\)/g)].map(m => m[1]);
    assert.equal(new Set(keys).size, 8);
    for (const key of [...keys.map(k => "color." + k), "recolor_note", "apply_color", "walk", "stand", "turn", "quick", "quick_note"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "citizen." + key), key);
});

test("setup only offers unlocked citizens and cannot authorize purchases", () => {
    const dialog = view.slice(view.indexOf("void OpenSeatCitizen("), view.indexOf("static void AddSeatPortrait("));
    const catalog = get("Assets/CityHighways/Presentation/PixelCitizen.cs");
    assert.ok(dialog.includes("PixelCitizen.QuickChoices(profile)"));
    assert.ok(catalog.includes("&& item.Available(p)) yield return item.Saved(p)"));
    assert.ok(dialog.includes("Profiles.ChooseCitizen(profile, item.Id, false)"));
    assert.ok(view.includes("if (owner && citizen != null"));
    assert.ok(view.includes("_highway.BetweenCards = _page == Page.Home"));
});

test("classic and magnate portraits follow the local pedestrian policy", () => {
    const game = get("Assets/CityHighways/Presentation/GameView.cs");
    const magnate = get("Assets/CityHighways/Presentation/Magnate/MagnateView.Panel.cs");
    for (const source of [game, magnate]) {
        assert.ok(source.includes("ConstructionFleetPolicy.ResolveWalker("));
        assert.ok(source.includes("portrait.Set(citizen)"));
    }
    assert.ok(game.includes("MatchPortrait(winner.PlayerIndex"));
});

test("citizen filters and bookmarks have localized labels and empty states", () => {
    const gallery = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    for (const key of ["favorites", "ready", "star", "unstar", "star_hint", "xp_left", "no_ready", "no_stars", "next_look", "previous", "found"]) {
        assert.ok(gallery.includes('"' + key + '"'));
        for (const lang of [ru, en]) assert.ok(translated(lang, "citizen." + key), key);
    }
    assert.ok(gallery.includes("Profiles.SetCitizenFavorite("));
    assert.ok(gallery.includes("matches[target].Saved(profile)"));
});

test("citizen bulletin opens the profile gallery and only previews catalog IDs", () => {
    const catalog = get("Assets/CityHighways/Presentation/PixelCitizen.cs");
    const panel = view.slice(view.indexOf("var lineup = Ui.Row()"), view.indexOf("reader.Add(collection)"));
    assert.ok(panel.includes("_profile.OpenCitizenGallery()"));
    const featured = panel.match(/var featured = new\[\] \{([^}]+)\}/);
    assert.ok(featured, "missing character lineup");
    const ids = [...featured[1].matchAll(/"([^"]+)"/g)].map(m => m[1]);
    assert.equal(new Set(ids).size, ids.length);
    assert.ok(ids.length >= 5);
    for (const id of ids) assert.ok(catalog.includes('new PixelCitizen("' + id + '"'));
    for (const lang of [ru, en]) assert.ok(translated(lang, "menu.news.collection"));
});

test("citizen goals lead to a preview without authorizing a purchase", () => {
    const gallery = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    const open = gallery.slice(gallery.indexOf("internal void OpenCitizenGallery"), gallery.indexOf("static string CitizenText"));
    assert.ok(open.includes("target.Saved(Profiles.Active)"));
    assert.ok(open.includes("_confirmCitizen = null"));
    assert.doesNotMatch(open, /ChooseCitizen|Purchase/);
    assert.ok(view.includes("_profile.OpenCitizenGallery(target)"));
    assert.ok(view.includes("target.GoalReady(profile)"));
    assert.ok(gallery.includes("Profiles.SetCitizenGoal("));
});

test("street comparison uses the same pose and lighting for both figures", () => {
    const gallery = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    const profile = get("Assets/CityHighways/Presentation/MenuProfilePage.cs");
    assert.ok(gallery.includes("CitizenStage(selected, 58, true)"));
    assert.ok(gallery.includes("CitizenStage(look, comparing ? 58 : 80)"));
    assert.ok(gallery.includes("figure.Standing = _portraitStill"));
    assert.ok(gallery.includes("figure.FaceLeft = _portraitLeft"));
    assert.ok(profile.includes("_comparisonPreview?.Walk(_time)"));
    for (const key of ["pin", "unpin", "compare", "single", "preview", "day", "dusk", "night", "light_hint",
        "goal_hint", "goal_balance", "goal_xp", "goal_open", "goal_afford"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "citizen." + key), key);
});

test("route work is separately confirmed and requoted before dispatch", () => {
    const panel = get("Assets/CityHighways/Presentation/Magnate/MagnateView.Panel.cs");
    const plan = panel.slice(panel.indexOf("void AddConstructionSteps("), panel.indexOf("internal static bool MatchesOrder"));
    const check = plan.indexOf("if (!StillNeeded(");
    assert.ok(check > 0 && plan.indexOf("_game.BuildOrUpgrade(quote.Id)") > check);
    assert.ok(plan.includes("gamepad-route-confirm-"));
    assert.equal((plan.match(/BuildOrUpgrade\(/g) || []).length, 1);
    for (const key of ["closed", "upgrade", "build", "confirm", "free", "changed", "done"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "magnate.link." + key), key);
});

test("sidewalk and game setup open the same purchase-free look picker", () => {
    const picker = view.slice(view.indexOf("void OpenCitizenPicker("), view.indexOf("static void AddSeatPortrait("));
    assert.ok(view.includes("OpenCitizenPicker(walker, Page.Home)"));
    assert.ok(view.includes("OpenCitizenPicker(origin, Page.NewGame)"));
    assert.ok(picker.includes("Profiles.WearCitizenPreset(profile, slot, item)"));
    assert.ok(picker.includes("Profiles.ChooseCitizen(profile, item.Id, false)"));
    assert.ok(picker.indexOf("AddChoice(preset, i)") < picker.indexOf("PixelCitizen.QuickChoices(profile)"));
    assert.ok(picker.includes("if (!shown.Add(item)) return"));
    assert.doesNotMatch(picker, /Purchase\(|ChooseCitizen\([^\n]*true/);
});

test("saved looks have a separate preview and explicit replacement and clearing controls", () => {
    const gallery = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    const shelf = gallery.slice(gallery.indexOf("VisualElement PresetShelf("), gallery.indexOf("void CitizenGallery("));
    assert.ok(shelf.includes("_previewCitizen = stored"));
    assert.ok(shelf.includes("Profiles.SaveCitizenPreset(profile, slot, stored, value)"));
    assert.ok(shelf.includes("cancel.Focus()"));
    assert.doesNotMatch(shelf, /WearCitizenPreset|ChooseCitizen/);
    for (const key of ["presets", "preset_hide", "preset_changed", "preset_hint", "preset_locked", "preset_empty",
        "preset_cleared", "preset_saved", "preset_erase", "preset_replace", "preset_clear", "preset_save", "preset_swap", "quick_search", "quick_no_stars", "preset_none"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "citizen." + key), key);
});

test("cargo construction estimates are localized and do not spend points", () => {
    const panel = get("Assets/CityHighways/Presentation/Magnate/MagnateView.Panel.cs");
    const summary = panel.slice(panel.indexOf("internal readonly struct RouteBudget"), panel.indexOf("internal static int CargoPriority"));
    assert.ok(summary.includes("game.RoutePreparationCost("));
    assert.ok(summary.includes("game.OpeningRoadsLeft"));
    assert.doesNotMatch(summary, /BuildOrUpgrade\(/);
    for (const key of ["unavailable", "opening", "short", "ready", "filter", "sort", "hint"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "magnate.budget." + key), key);
});

test("accessory choices only change the preview and invalidate pending purchases", () => {
    const gallery = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    const start = gallery.indexOf("var gearRow =");
    const end = gallery.indexOf("if (look != selected && !lockedGear && (available || buying))", start);
    assert.ok(start >= 0 && end > start);
    const options = gallery.slice(start, end);
    assert.ok(options.includes("FindCaseReward(profile, PixelCitizen.GearId(look.AccessoryKey))"));
    assert.ok(options.includes("look.WithAccessory(key)"));
    assert.ok(options.includes("_previewCitizen = variant"));
    assert.ok(options.includes("_confirmCitizen = null"));
    assert.doesNotMatch(options, /ChooseCitizen|Purchase\(/);
    for (const key of ["gear.none", "gear.scarf", "gear.lantern", "gear.case", "gear.flag", "base_look", "gear_hint"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "citizen." + key), key);
});

test("quick picker previews a walk for pointer and keyboard focus", () => {
    const picker = view.slice(view.indexOf("void OpenCitizenPicker("), view.indexOf("static void AddSeatPortrait("));
    assert.ok(picker.includes("if (!Ui.ReducedMotion)"));
    assert.ok(picker.includes("figure.Walk("));
    assert.ok(picker.includes("PointerEnterEvent") && picker.includes("FocusInEvent"));
    assert.equal((picker.match(/Preview\(item\)/g) || []).length, 2);
});

test("road impact preview does not edit the game or include loaded cargo", () => {
    const panel = get("Assets/CityHighways/Presentation/Magnate/MagnateView.Panel.cs");
    const impact = panel.slice(panel.indexOf("internal static List<Cargo> NewlyConnectedCargo"), panel.indexOf("void AddConstructionSteps"));
    assert.ok(impact.includes("c.Truck < 0"));
    assert.ok(impact.includes("game.RoutePreparationCost("));
    assert.ok(impact.includes("game.Allowed(link, kind)"));
    assert.doesNotMatch(impact, /BuildOrUpgrade\(|PlanTruck\(/);
    for (const key of ["ready", "partial", "others", "row", "more", "less"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "magnate.impact." + key), key);
});

test("profile previews gestures separately from purchases and updates the home walker", () => {
    const gallery = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    const shelf = gallery.slice(gallery.indexOf("VisualElement GreetingShelf("), gallery.indexOf("void CitizenGallery("));
    assert.ok(shelf.includes("Profiles.SetGreeting(profile, pending)"));
    assert.ok(shelf.includes("_previewGreeting = Ui.ReducedMotion ? null : key"));
    assert.doesNotMatch(shelf, /ChooseCitizen|Purchase\(/);
    assert.ok(view.includes("_highway.Greeting = PixelCitizen.Greeting(player)"));
    assert.ok(road.includes("GreetingFrame(Greeting, pose.greeting, still)"));
    for (const key of ["greetings", "greeting.wave", "greeting.bow", "greeting.cheer", "greeting.off",
        "greeting_help", "greeting_still", "greeting_save", "greeting_saved"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "citizen." + key), key);
});

test("road comparison is opt-in and delegates selection without spending points", () => {
    const panel = get("Assets/CityHighways/Presentation/Magnate/MagnateView.Panel.cs");
    const compare = panel.slice(panel.indexOf("void SortLinks("), panel.indexOf("foreach (var step in work)", panel.indexOf("void SortLinks(")));
    assert.ok(compare.includes("work.Count > 1 && HumanTurn && _game.Phase == MagnatePhase.Build"));
    assert.ok(compare.includes("CompareLinks(_game, work.Select"));
    assert.ok(compare.includes("SelectLink(quote.Id)"));
    assert.doesNotMatch(compare, /BuildOrUpgrade\(/);
    for (const key of ["show", "route", "help", "reach", "cost", "urgent", "upgrade", "build", "result", "selected", "locked"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "magnate.compare." + key), key);
});

test("new street gear and quick styles have translations", () => {
    for (const key of ["citizen.gear.phones", "citizen.gear.camera", "citizen.gear.satchel",
        "citizen.look.radio", "citizen.look.reporter", "citizen.look.explorer", "citizen.quick_styles",
        "menu.news.street_gear", "menu.news.street_gear.short", "menu.news.street_gear.body"])
        for (const lang of [ru, en]) assert.ok(translated(lang, key), key);
    assert.ok(view.includes("active.WithAccessory(FeaturedGear[i])"));
    assert.ok(view.includes("Math.Max(PixelCitizen.Looks.Length, PixelCitizen.Accessories.Length)"));
});

test("quick styles can only equip the current profile without a purchase", () => {
    const picker = view.slice(view.indexOf("void OpenCitizenPicker("), view.indexOf("static void AddSeatPortrait("));
    assert.ok(picker.includes("if (profile != Profiles.Active) return;"));
    assert.ok(picker.includes("PixelCitizen.Selected(profile) != equipped"));
    assert.ok(picker.includes("Profiles.ChooseCitizen(profile, choice.Id, false"));
    assert.ok(picker.includes("equipped.TryLook(style) != choice"));
    assert.doesNotMatch(picker, /ChooseCitizen\(profile, [^,]+, true/);
});

test("fleet suggestions use the displayed truck and recheck deadlines", () => {
    const panel = get("Assets/CityHighways/Presentation/Magnate/MagnateView.Panel.cs");
    assert.ok(panel.includes("fleetView ? fleet[cargo] : -1"));
    assert.ok(panel.includes("AssignCargo(cargo, suggested, suggested >= 0)"));
    const assignment = panel.slice(panel.indexOf("void AssignCargo("), panel.indexOf("void FillCargoDetail("));
    assert.ok(assignment.includes("if (requireOnTime)"));
    assert.ok(assignment.includes("bool timely = ForecastPickup(_game, cargo, truck.Owner, toHub, delivery).OnTime"));
    assert.ok(assignment.includes("if (!timely || blocked)"));
    for (const key of ["fleet", "fleet_hint", "send", "changed"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "magnate.dispatch." + key), key);
});

test("season samples open the preview with the matching weather", () => {
    assert.ok(view.includes("active.SeasonalLook(MenuProfilePage.StreetWeather[i + 1])"));
    assert.ok(view.includes("MenuProfilePage.StreetWeather[slot + 1]"));
    for (const key of ["citizen.gear.hood", "citizen.gear.beanie", "citizen.gear.leaf",
        "citizen.look.rain", "citizen.look.snow", "citizen.look.autumn", "citizen.weather.clear",
        "citizen.weather.rain", "citizen.weather.snow", "citizen.weather.autumn", "citizen.weather.try",
        "menu.news.seasons", "menu.news.seasons.short", "menu.news.seasons.body"])
        for (const lang of [ru, en]) assert.ok(translated(lang, key), key);
});

test("street weather follows the scene clock and does not change profile data", () => {
    const source = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    const street = source.slice(source.indexOf("bool _showStreet;"), source.indexOf("internal void OpenProfile("));
    assert.ok(street.includes("float t = frozen ? 0 : time"));
    assert.ok(street.includes("WeatherPoint(i, w, time, weather)"));
    assert.ok(street.includes("animateWeather && i <"));
    assert.ok(street.includes("if (!frozen || (WeatherMoving"));
    assert.ok(street.includes("_previewCitizen = outfit"));
    assert.doesNotMatch(street, /Random\.|Time\.time|ChooseCitizen\(/);
});

test("fleet risk messages and the optional filter are available in both languages", () => {
    const panel = get("Assets/CityHighways/Presentation/Magnate/MagnateView.Panel.cs");
    assert.ok(panel.includes("PlanConflicts(_game, _game.Trucks, proposed"));
    assert.ok(panel.includes("if (risks.Count == 0) _riskOnly = false;"));
    for (const key of ["exclusive", "load", "only", "summary"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "magnate.risk." + key), key);
});

test("weather follows menu settings across pages and stays behind controls", () => {
    assert.ok(view.includes("_highway.Weather = options.Weather"));
    assert.ok(view.includes("_highway.Weather = _display.menuWeather"));
    assert.ok(view.includes("target.menuWeather = MenuHighwayOverlay.NormalizeWeather(Weather)"));
    assert.ok(view.includes('Choice("weather", options.NextWeather)'));
    assert.ok(road.includes("if (WeatherMoving) DrawWeather(_mesh, r.width, r.height, _weatherClock"));
    assert.ok(road.includes("previous != _weatherClock"));
    assert.ok(road.includes("AdvanceWeather(previous, dt, WeatherMoving, WeatherFor(Weather, Citizen))"));
    assert.doesNotMatch(road, /_still \? 0f : _weatherClock/);
    assert.ok(road.includes("WeatherFor(Weather, Citizen)"));
    assert.ok(road.includes("WeatherOnPavement(_mesh"));
    assert.ok(view.indexOf("Root.Add(_highway)") < view.indexOf("Root.Add(_legibility)"));
});

test("profile weather is applied explicitly and matching looks retain their catalog index", () => {
    const gallery = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    assert.ok(gallery.includes('Setting(_weather, "apply")'));
    assert.ok(gallery.includes('Setting("outfit", "outfit")'));
    assert.ok(view.includes("AddChoice(equipped.TryLook(seasonalIndex), -1, seasonalIndex)"));
    for (const key of ["citizen.weather.outfit", "citizen.weather.hint", "citizen.weather.match",
        "citizen.weather.apply", "menu.scenery.weather"])
        for (const lang of [ru, en]) assert.ok(translated(lang, key), key);
});

test("capacity mode checks the live truck plan again before sending", () => {
    const panel = get("Assets/CityHighways/Presentation/Magnate/MagnateView.Panel.cs");
    const assign = panel.slice(panel.indexOf("void AssignCargo("), panel.indexOf("void FillCargoDetail("));
    assert.ok(assign.includes("timely && _respectCapacity && PlanConflicts("));
    assert.ok(assign.indexOf("if (!timely || blocked)") < assign.indexOf("_game.PlanTruck("));
    for (const key of ["mode", "summary", "empty", "changed"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "magnate.capacity." + key), key);
});

test("gesture drafts survive the clip and can be reverted", () => {
    const gallery = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    assert.ok(gallery.includes("GreetingChoice(profile, _pendingGreeting)"));
    assert.ok(gallery.includes("pending = _pendingGreeting = key"));
    assert.ok(gallery.includes("gamepad-greeting-reset"));
    assert.ok(gallery.includes("_pendingGreeting ?? greeting"));
    assert.ok(view.includes("_profile.GreetingChanged = greeting => _highway.Greeting = greeting"));
    for (const key of ["greeting.salute", "greeting.heart", "gesture_current", "gesture_pending",
        "gesture_reset", "gesture_replay"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "citizen." + key), key);
});

test("quick gesture replay is optional and cannot change the equipped look", () => {
    const replay = view.slice(view.indexOf("float replayAt ="), view.indexOf("var entries =", view.indexOf("float replayAt =")));
    assert.ok(replay.includes("if (!Ui.ReducedMotion)"));
    assert.ok(replay.includes('if (greeting != "off")'));
    assert.ok(replay.includes("figure.Greet(greeting, elapsed)"));
    assert.doesNotMatch(replay, /ChooseCitizen|SetGreeting|Purchase/);
});

test("comparing fleet priorities never issues a dispatch command", () => {
    const panel = get("Assets/CityHighways/Presentation/Magnate/MagnateView.Panel.cs");
    const comparison = panel.slice(panel.indexOf("if (_comparePlans)"), panel.indexOf("var proposed = new Dictionary<int, Truck>()"));
    assert.ok(comparison.includes("FleetChoices(feasible, mode, AtHub)"));
    assert.ok(comparison.includes("Resolve(alternatives, FleetPlan(alternatives, Slack, mode), mode)"));
    assert.doesNotMatch(comparison, /AssignCargo|PlanTruck/);
    for (const key of ["value", "local", "urgent", "compare", "hint", "metrics", "none"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "magnate.priority." + key), key);
});

test("profile separates account, company, rewards, exhibit and garage", () => {
    const profile = get("Assets/CityHighways/Presentation/MenuProfilePage.cs");
    const cases = get("Assets/CityHighways/Presentation/MenuProfilePage.Containers.cs");
    assert.ok(profile.includes('ProfileSections(profile, false, "account", "company")'));
    assert.doesNotMatch(profile, /new DropdownField|Profiles\.ImportAvatar|new AvatarView/);
    assert.ok(profile.includes('gamepad-save-nickname'));
    assert.ok(profile.includes('gamepad-company-'));
    assert.ok(cases.includes('ProfileSections(profile, true, "cases", "inventory", "exhibition", "garage")'));
    assert.ok(profile.includes("ProfileRed") && profile.includes("ProfileBlue"));
    for (const key of ["summary", "company", "account", "cases", "inventory", "exhibition", "garage", "stages", "available", "requires", "mastered"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "profile.nav." + key), key);
});

test("case inspection and reward tier selection cannot spend influence", () => {
    const cases = get("Assets/CityHighways/Presentation/MenuProfilePage.Containers.cs");
    const inspect = cases.slice(cases.indexOf("void InspectCase("), cases.indexOf("void RewardGrid("));
    assert.ok(inspect.includes("_casePreview = kind"));
    assert.doesNotMatch(inspect, /Containers\.Open|OpenContainer/);
    assert.ok(cases.includes("Containers.Candidates(profile, pool, _caseTier)"));
    assert.ok(cases.includes("if (!Current()) return;"));
    assert.ok(cases.includes("Profiles.Active != profile || _casePreview != kind"));
    assert.ok(cases.includes("figure.Set(item.Citizen.Saved(profile))"));
    for (const key of ["back", "inspect", "chance", "owned", "citizen", "rules"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "profile.case." + key), key);
});

test("case reveal lasts 3.5 seconds and keeps immediate reduced motion", () => {
    const cases = get("Assets/CityHighways/Presentation/MenuProfilePage.Containers.cs");
    assert.ok(cases.includes("_spinDuration = 3.5f;"));
    assert.ok(cases.includes("if (calm) FinishSpin(false);"));
    assert.ok(cases.includes("if (_spinTime >= _spinDuration) FinishSpin(true);"));
});

test("district buildings and progress are localized in both languages", () => {
    for (const entries of [ru, en]) {
        for (const group of ["build", "logistics", "economy", "traffic"]) {
            const prefix = "mastery.district." + group;
            assert.ok(translated(entries, prefix));
            const buildings = [1, 2, 3].map(n => translated(entries, prefix + "." + n));
            assert.ok(buildings.every(Boolean));
            assert.equal(new Set(buildings).size, 3);
        }
        for (const key of ["plot", "preview", "previewing", "back", "map", "roles", "hint", "complete", "details"])
            assert.ok(translated(entries, "mastery.district." + key));
        for (const [key, count] of [["next", 3], ["total", 2], ["upgrade", 1]])
            for (let i = 0; i < count; i++)
                assert.ok(translated(entries, "mastery.district." + key).includes("{" + i + "}"));
    }
});

test("portrait stays icon-only after a quick change and the road supply stepper stays together", () => {
    assert.ok(view.includes('choose = MenuSkin.Button("", () => changeCitizen(choose)'));
    assert.ok(view.includes('origin.Q<CitizenPortrait>().Set(chosen)'));
    assert.doesNotMatch(view, /origin\.text\s*=\s*chosen\.Title/);
    for (const part of ["minus", "piecesValue", "plus"]) assert.ok(view.includes("stepper.Add(" + part + ")"));
});

test("six role emblems and five resource illustrations reach the shared match UI", () => {
    const icons = get("Assets/CityHighways/Presentation/CharacterIcon.cs");
    const cards = get("Assets/CityHighways/Presentation/CardView.cs");
    const hud = get("Assets/CityHighways/Presentation/HudWidgets.cs");
    const game = get("Assets/CityHighways/Presentation/GameView.cs");
    const picker = get("Assets/CityHighways/Presentation/MainMenuView.CharacterPicker.cs");
    for (const id of ["Lucky", "Foreman", "Insurer", "Tollman", "Official", "Bridger"])
        assert.ok(icons.includes("case CharacterKind." + id + ":"));
    for (const id of ["Asphalt", "Concrete", "Steel", "Gravel", "Machinery"])
        assert.ok(cards.includes("case Core.Resource." + id + ":"));
    assert.doesNotMatch(icons + picker, /Avatar3DCatalog\.Portrait/);
    assert.doesNotMatch(cards + hud, /CardArt\.Get/);
    assert.ok(hud.includes("new CardView("));
    assert.ok(game.includes("new ResourceChip(") && game.includes("new CardView("));
});

test("menu pages share action styles and rules provide accessible section links", () => {
    for (const name of ["MainMenuView", "MainMenuView.Tutorial", "MenuRulesPage", "MenuOnlinePage", "MenuClubPage", "MenuSettingsPage"])
        assert.ok(get("Assets/CityHighways/Presentation/" + name + ".cs").includes("MenuSkin.Button("), name);
    const modes = get("Assets/CityHighways/Presentation/ModeTabs.cs");
    assert.ok(modes.includes("GamepadSelectable.Attach(tab, Choose)"));
    for (const entries of [ru, en])
        assert.doesNotMatch(translated(entries, "menu.rules.detail.013"), /flip|перевернуть/i);
});

test("weather motion can be previewed, saved and changed separately from traffic", () => {
    const settings = get("Assets/CityHighways/Presentation/MenuSettingsPage.cs");
    const street = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    const district = get("Assets/CityHighways/Presentation/MenuProfilePage.Mastery.cs");
    assert.ok(settings.includes("_display.menuWeatherMotion = i"));
    assert.ok(view.includes("_highway.WeatherMotion = options.WeatherMotion"));
    assert.ok(view.includes("_highway.WeatherMotion = _display.menuWeatherMotion"));
    assert.ok(street.includes('MenuHighwayOverlay.WeatherFor("outfit", look)'));
    assert.ok(street.includes("gamepad-street-motion"));
    assert.ok(district.includes("MenuHighwayOverlay.DrawWeather("));
    for (const entries of [ru, en])
        for (const key of ["title", "hint", "on", "off", "auto_on", "auto_off"])
            assert.ok(translated(entries, "menu.weather_motion." + key));
});

test("exhibition links to achievement goals with a localized pin and recovery path", () => {
    const page = get("Assets/CityHighways/Presentation/MenuProfilePage.cs");
    const exhibition = get("Assets/CityHighways/Presentation/MenuProfilePage.Exhibition.cs");
    assert.ok(exhibition.includes("OpenGoal(goal)"));
    assert.ok(exhibition.includes("DrawExhibit(mesh, art.contentRect, id)"));
    assert.ok(page.includes("Profiles.SetAchievementGoal(profile, pinned ? null : achievement.Id)"));
    for (const entries of [ru, en])
        for (const key of ["pin", "unpin", "pinned", "exhibit", "failed"])
            assert.ok(translated(entries, "profile.goal." + key));
});

test("host invitations copy public codes and bound addresses instead of parsing hints", () => {
    const online = get("Assets/CityHighways/Presentation/MenuOnlinePage.cs");
    const tcp = get("Assets/CityHighways/Net/TcpTransport.cs");
    const relay = get("Assets/CityHighways/Ugs/UgsPlatform.cs");
    const invitation = online.slice(online.indexOf("void ShowInvitation("), online.indexOf("void RefreshLobby("));
    assert.match(relay, /class UgsTransport : INetTransport, ILobbyCodeSource/);
    assert.ok(tcp.includes("transport._listener.LocalEndpoint"));
    assert.ok(invitation.includes("Add(lobby.LobbyCode,"));
    assert.ok(invitation.includes("foreach (string address in tcp.HostAddresses)"));
    assert.match(invitation, /if \(!session\.IsHost\)\s*\{[^}]*return;\s*\}/);
    assert.match(invitation, /_session != session[\s\S]*?GUIUtility.systemCopyBuffer = value/);
    assert.doesNotMatch(invitation, /RelayKey|JoinCode|ConnectHint\.Split/);
});

test("pasting an invitation is separate from making a connection", () => {
    const widgets = get("Assets/CityHighways/Presentation/MenuWidgets.cs");
    const paste = widgets.slice(widgets.indexOf("internal static Button Paste"), widgets.indexOf("internal sealed class MenuSearchBar"));
    assert.match(paste, /TryValue\(GUIUtility\.systemCopyBuffer[\s\S]*?field\.value = value/);
    assert.doesNotMatch(paste, /JoinClub|JoinLan|JoinUgs|OpenNet/);
    const online = get("Assets/CityHighways/Presentation/MenuOnlinePage.cs");
    assert.ok(online.includes("MenuInvitation.Paste(_addressField, true"));
    assert.ok(online.includes("MenuInvitation.Paste(_codeField, false"));
    assert.ok(online.includes("_status.enableRichText = false"));
    assert.ok(online.includes("_connectScroll.SetEnabled(false)"));
    assert.ok(online.includes("if (_session == null) _retryConnection?.Invoke()"));
});

test("club actions check the account and display available clubs before pagination", () => {
    const clubs = get("Assets/CityHighways/Presentation/MenuClubPage.cs");
    assert.ok(clubs.includes("MenuInvitation.Paste(codeField, false, Fail, MenuInvitation.ClubLimit)"));
    assert.match(clubs, /clubs\.Where[\s\S]*?ClubFree\(c\) >= needed/);
    assert.match(clubs, /DirectoryEntries\(_found, _directoryOrder, _withSpace, _needed\)[\s\S]*?pager\.Show\(clubs\.Length\)/);
    assert.match(clubs, /!available \|\| !Current\(row\)[\s\S]*?SocialCloud\.JoinClub\(null, club\.id/);
    assert.match(clubs, /confirm = MenuSkin.Button[\s\S]*?Current\(head\)[\s\S]*?SocialCloud\.LeaveClub/);
    assert.ok(clubs.includes("gamepad-clubs-retry-search"));
    assert.ok(clubs.includes("menu.clubs.previous"));
});

test("players reach ordinary modes only through their profile progress", () => {
    const source = file => get("Assets/CityHighways/Presentation/" + file + ".cs");
    const app = source("CityHighwaysApp");
    assert.ok(app.includes("!ModeAccess.Ready(Profiles.Active, lesson)"));
    assert.ok(app.includes("!RequireMode(setup.Mode)"));
    assert.ok(app.includes("!RequireMode(file.setup.Mode)"));
    assert.ok(app.includes("!RequireMode(replay.IsCoop"));
    assert.ok(app.includes("ReferenceEquals(owner, Profiles.Active)"));
    assert.ok(source("MenuOnlinePage").includes("available && session.Seats.Count >= 2"));
    assert.ok(view.includes("TrainOrStudy(_setup.Mode)"));
    const tutorial = source("MainMenuView.Tutorial");
    assert.match(tutorial, /void TrainOrStudy\(GameMode mode\)[\s\S]*?if \(!ModeAccess\.Ready\(Profiles\.Active, mode\)\) ShowPlayerBook\(PlayerBookView\.LessonPage\(mode\)\);\s*else _app\.StartTraining\(mode\);/);
    for (const locale of ["ru", "en"]) {
        const { entries } = JSON.parse(get("Assets/CityHighways/Resources/CityHighways/Localization/" + locale + ".json"));
        for (const id of ["solve", "train", "win", "guide", "open", "closed", "hint", "play", "retry"])
            assert.ok(entries.some(row => row.key === "menu.access." + id && row.value.trim()));
    }
});

test("setup keeps retired maps out of selection and opens rules on demand", () => {
    const setup = get("Assets/CityHighways/Presentation/GameSetup.cs");
    const choices = setup.slice(setup.indexOf("MapChoice[] Maps ="), setup.indexOf("internal const string RetiredBerlin"));
    assert.deepEqual([...choices.matchAll(/Maps\/(\w+)/g)].map(m => m[1]), ["moscow", "amsterdam", "chongqing"]);
    assert.doesNotMatch(choices, /berlin|paris/i);
    assert.doesNotMatch(view, /ParisPixelBoard|Пиксельный Париж/);
    assert.doesNotMatch(view, /_scenarioHint/);
    assert.ok(view.includes("OpenRules(_modePicker.Selected, Page.NewGame)"));
    assert.ok(view.includes("PixelCitizen.BotPortrait(index)"));
});

test("settings comparison covers the saved display fields and keeps stable, distinct row ids", () => {
    const model = get("Assets/CityHighways/Presentation/SettingsReview.cs");
    const display = get("Assets/CityHighways/Presentation/DisplaySettings.cs").split("public class DisplaySettings")[1];
    const fields = [...display.matchAll(/public (?:bool|int|float|string) (\w+)\s*(?:=|;)/g)]
        .filter(m => !m[0].endsWith("=") || display[m.index + m[0].length] !== ">")
        .map(m => m[1]);
    assert.ok(fields.length > 30);
    for (const field of fields) {
        assert.ok(model.includes("d." + field + " = old." + field), "Review restore missing " + field);
    }
    const ids = [...model.matchAll(/(?:Add\(|new Change\(group, )"([^"]+)"/g)].map(m => m[1]);
    assert.equal(new Set(ids).size, ids.length);
    assert.ok(ids.includes("keys") && ids.includes("sound"));
    assert.ok(model.includes("d.CopyCameraKeys(old)"));
    assert.ok(model.includes("sound = _sound") && model.includes("quality = _quality"));
    assert.doesNotMatch(model, /PlayerPrefs\.|JsonUtility\.|\.Save\(/);
});

test("settings group captions, actions and original values are localized on both panels", () => {
    const page = get("Assets/CityHighways/Presentation/MenuSettingsPage.cs");
    const keys = new Set([...page.matchAll(/PanelText\("(\w+)"\)/g)].map(m => "menu.settings_panel." + m[1]));
    assert.ok(keys.size >= 10);
    for (const language of [ru, en]) {
        for (const key of keys) {
            assert.equal(language.filter(entry => entry.key === key).length, 1, key);
            assert.ok(translated(language, key).trim(), key);
        }
        assert.match(translated(language, "menu.settings_panel.before_hint"), /\{0\}/);
    }
});

test("each settings change has a destination in the editor", () => {
    const page = get("Assets/CityHighways/Presentation/MenuSettingsPage.cs");
    const model = get("Assets/CityHighways/Presentation/SettingsReview.cs");
    const changed = [...model.matchAll(/\bAdd\("([\w-]+)",/g)].map(m => m[1]);
    const destinations = new Set([...page.matchAll(/(?:SettingRow|CameraRow|_targets\.Add)\("([\w-]+)"/g)].map(m => m[1]));
    const shared = page.match(/new\[\] \{ ("weather"[^}]+) \}\)\s*_targets\.Add\(id, open\)/);
    assert.ok(shared);
    for (const m of shared[1].matchAll(/"(\w+)"/g)) destinations.add(m[1]);
    for (const m of page.matchAll(/"(\w+-scale)"/g)) destinations.add(m[1]);
    for (const key of [...changed, "keys"]) assert.ok(destinations.has(key), key);
});

test("settings review has both translations, including matching placeholder numbers", () => {
    const prefix = "menu.settings_review.";
    const keys = entries => entries.filter(e => e.key.startsWith(prefix)).map(e => e.key).sort();
    assert.deepEqual(keys(ru), keys(en));
    const slots = text => (text.match(/\{\d+\}/g) || []).sort();
    const page = get("Assets/CityHighways/Presentation/MenuSettingsPage.cs");
    const model = get("Assets/CityHighways/Presentation/SettingsReview.cs");
    const used = [...(page + model).matchAll(/(?:ReviewText\(|ValueLine\(|Review \+ )"(\w+)"/g)]
        .map(m => prefix + m[1]);
    for (const key of new Set([...used, ...keys(ru)])) {
        const a = translated(ru, key), b = translated(en, key);
        assert.ok(a && b, key);
        assert.deepEqual(slots(a), slots(b), key);
    }
    assert.equal(slots(translated(en, prefix + "swap_hint")).length, 4);
});

test("changing settings tabs preserves the comparison and reverts a batch in one history step", () => {
    const page = get("Assets/CityHighways/Presentation/MenuSettingsPage.cs");
    assert.ok(view.includes("_settings.RememberPosition()") && view.includes("_settings.Open()"));
    const switchTab = page.slice(page.indexOf("void SwitchCategory("), page.indexOf("void MoveIndicator("));
    assert.ok(switchTab.includes("RememberPosition()") && switchTab.includes("RestoreOffset("));
    assert.doesNotMatch(switchTab, /new SettingsReview|\.Open\(/);
    const revert = page.slice(page.indexOf("void RevertChanges("), page.indexOf("void FocusReview("));
    assert.equal((revert.match(/RecordSettings\(\)/g) || []).length, 1);
    assert.match(revert, /_review\.Revert[\s\S]*ApplyRestored\(step\)[\s\S]*Rebuild\(\)[\s\S]*FocusReview/);
    assert.ok(page.includes("if (_pendingBatch == button)") && page.includes("CancelBatch()"));
});

test("compact settings keep feedback visible and camera swaps require a fresh explicit choice", () => {
    const page = get("Assets/CityHighways/Presentation/MenuSettingsPage.cs");
    const widgets = get("Assets/CityHighways/Presentation/SettingsWidgets.cs");
    assert.ok(page.includes("middleColumn.Add(feedback)") && page.includes("Ui.Show(feedback, inline)"));
    assert.ok(page.includes("_compactNote.text = _previewNote.text"));
    assert.ok(page.includes("_dismissKeyConflict?.Invoke()"));
    assert.match(page, /pending = \(\) =>[\s\S]*?_content\.Contains\(conflict\)[\s\S]*?TrySwapCameraKeys/);
    assert.ok(page.includes('ReviewAction("key-cancel"') && page.includes('ReviewAction("key-swap"'));
    assert.match(widgets, /KeyCode.Home\) CommitStep\(0f\)[\s\S]*KeyCode.End\) CommitStep\(1f\)/);
});

test("settings restore display and sound, retain drafts and protect scroll position", () => {
    const page = get("Assets/CityHighways/Presentation/MenuSettingsPage.cs");
    const widgets = get("Assets/CityHighways/Presentation/SettingsWidgets.cs");
    assert.match(page, /_history\.Move\(redo\)[\s\S]*?FromJsonOverwrite\(step.json, _display\)[\s\S]*?_setup\.sound = step.sound[\s\S]*?_display\.Apply\(\)/);
    assert.ok(page.includes("revision == _scrollRevision && _category == category"));
    assert.ok(page.includes("text.SetValueWithoutNotify(_themeDraft)"));
    assert.ok(page.includes('Q<TextField>("settings-search-input")'));
    assert.ok(widgets.includes("PointerCaptureOutEvent"));
    assert.ok(widgets.includes("PointerCancelEvent"));
});

test("invite, club directory and undo captions have both translations", () => {
    for (const key of ["menu.invite.paste", "menu.invite.invalid_address", "menu.invite.invalid_code", "menu.invite.cancel",
        "menu.invite.disconnected", "menu.invite.copied", "menu.invite.relay_hint", "menu.invite.lan_hint",
        "menu.invite.steam_hint", "menu.invite.copy_address", "menu.invite.copy_code", "menu.clubs.confirm_leave",
        "menu.clubs.vacancies", "menu.clubs.previous", "menu.clubs.no_vacancies",
        "menu.clubs.search_failed", "menu.settings.undo", "menu.settings.redo", "menu.settings.undone",
        "menu.settings.redone", "menu.clubs.local_empty"])
        for (const lang of [ru, en]) assert.ok(translated(lang, key), key);
});

test("case previews and player wallets use the same fixed duplicate refund", () => {
    const economy = get("Assets/CityHighways/Presentation/Containers.cs");
    const cases = get("Assets/CityHighways/Presentation/MenuProfilePage.Containers.cs");
    for (const [id, value] of [["box_foreman", 2], ["box_mayor", 3], ["box_gold", 6]]) {
        const definition = economy.split("\n").find(line => line.includes('Id = "' + id + '"'));
        assert.ok(definition.includes("DuplicateRefund = " + value + ","), id);
    }
    assert.ok(economy.includes("if (drop.Duplicate) drop.Refund = kind.DuplicateRefund"));
    assert.ok(cases.includes("Containers.DuplicatePercent(profile, pool, weights)"));
    assert.ok(cases.includes('CaseText("refund_hint"), kind.DuplicateRefund, repeat'));
    assert.ok(cases.includes('LocalizationService.Get("profile.containers.refund"), result.Refund'));
    for (const lang of [ru, en])
        assert.doesNotMatch(lang.find(entry => entry.key === "profile.case.rules").value, /половин|half/i);
});

test("old city team unlocks are migrated on local load and cloud restore only", () => {
    const profiles = get("Assets/CityHighways/Presentation/Profiles.cs");
    const cloud = get("Assets/CityHighways/Presentation/CloudProfiles.cs");
    assert.ok(profiles.includes("MigrateCityTeam(primary)"));
    assert.ok(profiles.includes("new PlayerProfile { name = name, cityTeamMigrated = true, needsNickname = true }"));
    assert.match(cloud, /MigrateCityTeam\(chosen\)[\s\S]*?CommitChoice\(Profiles.Book/);
    assert.ok(profiles.includes("choice.CaseOnly || choice.Price <= 0"));
});

test("case links compare the requested character or cosmetic without opening a container", () => {
    const page = get("Assets/CityHighways/Presentation/MenuProfilePage.cs");
    const gallery = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    const cases = get("Assets/CityHighways/Presentation/MenuProfilePage.Containers.cs");
    assert.ok(page.includes("FindCaseReward(profile, item.Id)"));
    assert.ok(gallery.includes("FindCaseReward(profile, look.Ownership)"));
    const link = cases.slice(cases.indexOf("void FindCaseReward("), cases.indexOf("static string CaseText("));
    assert.match(link, /_pendingReward = id;[\s\S]*?_collectionPane = 1;/);
    assert.doesNotMatch(link, /Containers\.Open|OpenContainer\(|Profiles\.Purchase/);
    assert.ok(cases.includes("x.Id == _pendingReward"));
    assert.ok(cases.includes("OpenCitizenGallery(item.Citizen, customize: true)"));
});

test("district guests respect reduced motion and lobby portraits use local identity", () => {
    const map = get("Assets/CityHighways/Presentation/MenuProfilePage.Mastery.cs");
    const lobby = get("Assets/CityHighways/Presentation/MenuOnlinePage.cs");
    assert.ok(map.includes("walkers, Ui.ReducedMotion ? -1f : t"));
    assert.ok(map.includes("if (plot == selected) continue"));
    assert.ok(lobby.includes("local ? _localCitizen : PixelCitizen.FromNetwork(seat.outfit)"));
    assert.ok(lobby.includes("client.Outfit = _localCitizen.NetworkLook"));
    assert.ok(lobby.includes("session.Seats[0].outfit = _localCitizen.NetworkLook"));
    assert.ok(lobby.includes("SeatStyle(seat.emblem, ShopKind.Emblem)"));
    assert.ok(lobby.includes("SeatStyle(seat.title, ShopKind.Title)"));
});

test("new team, case and wardrobe labels are localized", () => {
    for (const key of ["citizen.cases", "citizen.case_hint", "citizen.goal_case", "profile.case.refund_hint", "profile.case.offer",
        "profile.case.ledger", "profile.case.team", "profile.case.accessory", "citizen.look.workshop",
        "citizen.look.control", "citizen.look.pleinair", "citizen.look.greenhouse", "citizen.look.stargazer"])
        for (const lang of [ru, en]) assert.ok(translated(lang, key), key);
});

test("statistics separates mode totals from personal results and opens recent summaries", () => {
    const stats = get("Assets/CityHighways/Presentation/MenuStatsPage.cs");
    for (const pane of ["Overview", "History", "Compare"]) assert.ok(stats.includes("Tab(Pane." + pane));
    assert.match(stats, /Recent\(mine, _window, 0\)[\s\S]*?Recent\(mine, _window, _window\)[\s\S]*?prior.count == _window/);
    assert.ok(stats.includes("OpenSummary(game, button)"));
    assert.match(stats, /HistoryFilter\.Personal\) != 0 && mine == null[\s\S]*?MatchesQuery\(game, _historyQuery\)/);
    assert.match(stats, /if \(game.coop\)[\s\S]*?menu\.stats\.team_loss/);
});

test("finding an inventory item only previews a matching case", () => {
    const cases = get("Assets/CityHighways/Presentation/MenuProfilePage.Containers.cs");
    const find = cases.slice(cases.indexOf("void ShowSources("), cases.indexOf("var candidates = kind"));
    assert.match(find, /Containers\.Candidates[\s\S]*?Containers\.DropPercent[\s\S]*?InspectCase\(option, tier\)/);
    assert.doesNotMatch(find, /Containers\.Open|OpenContainer/);
    assert.ok(cases.includes("kind == null ? _inventoryTier : _caseTier"));
    assert.ok(cases.includes("MenuSearchBar.Matches(row.text, terms)"));
});

test("network lists page only matched rows and guard stale join actions", () => {
    const online = get("Assets/CityHighways/Presentation/MenuOnlinePage.cs");
    const clubs = get("Assets/CityHighways/Presentation/MenuClubPage.cs");
    assert.match(online, /item.seats < _minimumSeats[\s\S]*?matches.Add\(item.row\)[\s\S]*?pager.Show\(matches.Count\)/);
    assert.match(online, /request == _lobbyRequest && seats > 0 && page.Contains\(row\)/);
    assert.ok(online.includes("id != 0 && _friends.Contains(page) && page.Contains(row)"));
    assert.ok(clubs.includes("MatchesRecordMode(_recordMode, r.mode)"));
    assert.ok(clubs.includes("MatchesRecordMode(_recordMode, item.entry.mode)"));
});

test("district buildings and tabs use the same guarded branch selection", () => {
    const mastery = get("Assets/CityHighways/Presentation/MenuProfilePage.Mastery.cs");
    assert.ok(mastery.includes("SelectBranch(branches[plot])"));
    assert.ok(mastery.includes("() => SelectBranch(branch)"));
    assert.match(mastery, /void SelectBranch[\s\S]*?!_content.Contains\(card\) \|\| Profiles.Active != profile/);
});

test("statistics, inventory and room controls are translated in both languages", () => {
    for (const key of ["menu.stats.overview", "menu.stats.history", "menu.stats.compare", "menu.stats.personal",
        "menu.stats.recent",
        "menu.stats.recent_values",
        "menu.stats.changes", "menu.stats.more", "menu.stats.team_win", "menu.stats.team_loss",
        "profile.case.emblem", "profile.case.title", "profile.case.frame",
        "profile.case.all", "profile.case.missing", "profile.case.search",
        "profile.case.any_tier", "profile.case.sources", "profile.case.source_hint", "profile.case.reset",
        "menu.online.seats", "menu.online.available", "menu.online.unavailable",
        "menu.online.friend_search", "menu.clubs.all_modes"])
        for (const lang of [ru, en]) assert.ok(translated(lang, key), key);
});

test("bounded pages use panel units and responsive cards retain their controls", () => {
    const widgets = get("Assets/CityHighways/Presentation/MenuWidgets.cs");
    const profile = get("Assets/CityHighways/Presentation/MenuProfilePage.cs");
    const stats = get("Assets/CityHighways/Presentation/MenuStatsPage.cs");
    assert.ok(view.includes("MenuViewport.PageWidth(Root.layout.width"));
    assert.ok(view.includes("MenuViewport.PlayerHeight(evt.newRect.height"));
    assert.ok(view.includes("MenuViewport.Columns(cards, gameCard, playersCard"));
    assert.ok(profile.includes("MenuViewport.Columns(row, left, right"));
    assert.ok(stats.includes("MenuViewport.Columns(comparison, characters, scores"));
    assert.ok(stats.includes("middle.style.left = Length.Percent(50)"));
    assert.ok(widgets.includes("scroll.contentContainer.Contains(target)"));
    assert.ok(widgets.includes("if (previous == stacked) return;"));
});

test("compact rules keep the article and search accessible in both languages", () => {
    const rules = get("Assets/CityHighways/Presentation/MenuRulesPage.cs");
    assert.ok(rules.includes("gamepad-rules-contents"));
    assert.ok(rules.includes("article.parent == _content.contentContainer"));
    assert.ok(rules.includes("if (_showingContents) ShowContents(false, false)"));
    for (const entries of [ru, en])
        for (const key of ["contents", "read", "back_search"])
            assert.ok(translated(entries, "menu.rules." + key));
});

test("home visitors reuse the district roster outside the drawing loop", () => {
    assert.ok(view.includes("SetVisitors(MenuProfilePage.DistrictTeam(player, _highway.Citizen))"));
    assert.ok(road.includes("visitor.Id == hero.Id"));
    assert.ok(road.includes("DrawVisitor(mesh, 0, left, lane, feet, rearUnit, reduced, time, visitors, hero, darkness)"));
    assert.ok(road.includes("DrawVisitor(mesh, 1, right, lane, feet, rearUnit, reduced, time, visitors, hero, darkness)"));
    assert.ok(!road.includes("DistrictTeam("));
    assert.ok(route.includes("MainMenuView.FooterWidth(width / Scale, news)"));
    assert.ok(road.includes("DrawPromenadeLayer(_mesh, path.Left, path.Right"));
});

test("footer cards anchor at opposite edges and the focus ring follows the actor", () => {
    assert.ok(view.includes("available - 2f * HomePromenade.Inset"));
    assert.ok(view.includes("_walkerTarget.style.translate = new Translate(x, 0)"));
    assert.ok(view.includes("path.ButtonLeft(_highway.HeroPosition(path).center)"));
    assert.ok(view.includes("target.style.width = HomePromenade.TargetWidth"));
    assert.ok(!view.includes("walker.style.right = BulletinWidth"));
    assert.ok(road.includes("pose = HeroPosition(path)"));
    assert.ok(road.includes("pose = StreetPosition(width, unit)"));
    assert.ok(road.includes("float clock = _heroTime * Walk.Speed"));
    assert.ok(road.includes("Walk.Frozen(Ui.ReducedMotion)"));
    assert.ok(road.includes("if (!HoldWalker) _heroTime += dt"));
    assert.ok(view.includes("PointerCaptureOutEvent"));
});

test("street preview and menu use the same pace, decor and guest rules", () => {
    const profile = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    assert.ok(profile.includes("MenuHighwayOverlay.SampleWalk("));
    assert.ok(profile.includes("MenuHighwayOverlay.DrawPromenadeLayer("));
    assert.ok(profile.includes("DistrictTeam(Profiles.Active, look)"));
    assert.ok(road.includes("options.Solo || visitors == null"));
    assert.ok(view.includes("gamepad-home-citizen-street"));
    assert.ok(view.includes("_profile.OpenStreet()"));
    assert.ok(view.includes('_walkerTarget.Q<Button>("home-citizen")'));
    assert.ok(road.includes("_visitors = value.Guests(_roster)"));
    assert.ok(profile.includes("visitors = ReadWalk().Guests(roster)"));
    const controls = profile.slice(profile.indexOf("internal static VisualElement WalkControls"), profile.indexOf("VisualElement StreetPreview("));
    assert.ok(controls.includes("if (!current()) return;"));
    assert.doesNotMatch(controls, /Purchase|ChooseCitizen|SetGreeting|wallet/);
    for (const entries of [ru, en])
        for (const key of ["open","normal","leisure","brisk","park","lights","garden","bare","alone","team","hint","reduced","unlock","reset","reset_hint","invite_list","collapse","exclude","invite","no_invites"])
            assert.ok(translated(entries, "citizen.walk." + key), key);
});

test("settings expose a two-way shortcut when preview moves below controls", () => {
    const settings = get("Assets/CityHighways/Presentation/MenuSettingsPage.cs");
    assert.ok(settings.includes("Ui.Show(goPreview, inline)"));
    assert.ok(settings.includes("Ui.Show(goBack, inline)"));
    assert.ok(settings.includes("UiGamepadFocus.FocusFirst(formats)"));
    assert.ok(settings.includes("if (AtPreview) _scrollPositions[_category] = _beforePreview.Value"));
    for (const entries of [ru, en])
        assert.ok(translated(entries, "menu.settings.preview_return"));
});

test("campaign filters do not change launch permissions and briefing maps reuse the preview cache", () => {
    const page = get("Assets/CityHighways/Presentation/MainMenuView.Campaign.cs");
    assert.ok(page.includes("map.ShowCity(mission.Map, _previewMaps)"));
    assert.ok(page.includes("MatchesMission(_missionFilter"));
    assert.ok(page.includes("Ui.Show(result.card, show)"));
    assert.ok(page.includes("MenuSearchBar.Terms(_missionQuery)"));
    assert.ok(page.includes("owner != _campaignScrollOwner"));
    assert.match(page, /CampaignDialogActive\(card\)\) return;\s*if \(!CampaignStorage.TryRead[\s\S]*?!CampaignMenuPolicy.CanLaunch[\s\S]*?_app.StartGame\(mission.CreateSetup/);
});

test("checkpoint prompts isolate navigation and give cancel the first focus", () => {
    const page = get("Assets/CityHighways/Presentation/MainMenuView.Campaign.cs");
    assert.equal((page.match(/BeginMenuDialog\(origin, Page.Campaign\)/g) || []).length, 2);
    assert.ok(page.includes("if (CampaignDialogActive(card)) cancel.Focus()"));
    assert.ok(page.includes("if (CampaignDialogActive(card)) CloseHomeDialog(true)"));
    assert.ok(!page.includes("Ui.Show(_overlay, false)"));
    assert.ok(view.includes("_campaignBody.Contains(_dialogOrigin)"));
});

test("campaign translations cover filters, time periods and navigation with matching placeholders", () => {
    const keys = ["retry","progress","hide_week","show_week","week_summary","no_scores","empty","search","all","unlocked","improve","locked","reset","missions","previous","next","to_save"];
    for (const suffix of keys) {
        const key = "menu.campaign." + suffix;
        const values = [ru, en].map(entries => translated(entries, key));
        for (const value of values) assert.ok(value?.trim(), key);
        const slots = value => (value.match(/\{\d+(?::[^}]+)?\}/g) || []).sort();
        assert.deepEqual(slots(values[0]), slots(values[1]), key);
    }
});

test("book opens a scoped reference and keeps its interactive chapter attached", () => {
    const book = get("Assets/CityHighways/Presentation/PlayerBookView.cs");
    const rules = get("Assets/CityHighways/Presentation/MenuRulesPage.cs");
    assert.ok(book.includes("Ui.Show(chapter, false)"));
    assert.ok(book.includes("_reference.BackWithinReader()"));
    assert.ok(book.includes("_positions[CurrentPage]"));
    assert.ok(book.includes("Array.Clear(_positions, 0, _positions.Length)"));
    assert.ok(view.includes("if (!_playerBook.BackFromReference()) ClosePlayerBook(true)"));
    assert.ok(rules.includes("Ui.MarkBack(close, CloseSandbox)"));
    assert.ok(rules.includes("foreach (var child in _blockedBySandbox) child.SetEnabled(true)"));
});

test("narrow tutorial exposes the selected lesson before moving keyboard focus", () => {
    const tutorial = get("Assets/CityHighways/Presentation/MainMenuView.Tutorial.cs");
    assert.ok(tutorial.includes("ModeTabs.Build(Selected, Select, Status)"));
    assert.match(tutorial, /_lessons.Select\(mode.Value\);[\s\S]*?target.Focus\(\);\s*content.ScrollTo\(target\)/);
    assert.ok(tutorial.includes("_lessons.Select(_tutorialRulesMode.Value)"));
});

test("road demo paint callback only draws the prepared frame", () => {
    const widgets = get("Assets/CityHighways/Presentation/RuleWidgets.cs");
    const demo = widgets.slice(widgets.indexOf("public sealed class RoadBuildAnimation"), widgets.indexOf("public sealed class SandboxBoard"));
    assert.match(demo, /_canvas\.generateVisualContent \+= Draw/);
    const paint = demo.slice(demo.indexOf("void Draw("));
    assert.match(paint, /context\.painter2D/);
    assert.doesNotMatch(paint, /\.text\s*=|\.style\.|MarkDirtyRepaint|SetValueWithoutNotify|Ui\.Show\(|\bPresent\(/);
    assert.match(demo, /_caption\.text = frame\.Highway/);
    assert.match(demo, /if \(!OnScreen\(\)\) return/);
});

test("road lessons have matching Russian and English format arguments", () => {
    const keys = entries => entries.map(e => e.key).filter(k => k.startsWith("menu.road_demo.")).sort();
    assert.deepEqual(keys(ru), keys(en));
    const format = value => (value.match(/\{\d+\}/g) || []).sort();
    for (const key of keys(ru)) {
        const a = translated(ru, key), b = translated(en, key);
        assert.ok(a?.trim() && b?.trim(), key);
        assert.deepEqual(format(a), format(b), key);
    }
    for (const file of ["RuleWidgets", "RuleSandbox", "MenuRulesPage"]) {
        const source = get("Assets/CityHighways/Presentation/" + file + ".cs");
        for (const [, suffix] of source.matchAll(/(?:\b(?:Control|Scenario|Format|Text)\("|ActionButton\(\w+, "|Get\("menu\.road_demo\.)([a-z_]+)"/g))
            assert.ok(translated(ru, "menu.road_demo." + suffix), suffix);
    }
});

test("mastery cards wrap and show missing prerequisites at full contrast", () => {
    const mastery = get("Assets/CityHighways/Presentation/MenuProfilePage.Mastery.cs");
    assert.ok(mastery.includes("node.Requires.Contains(n.Id)"));
    assert.ok(mastery.includes("area.style.flexWrap = Wrap.Wrap"));
    assert.ok(mastery.includes("GamepadSelectable.Attach(chip, SelectRole)"));
    assert.doesNotMatch(mastery, /box\.style\.opacity|Position\.Absolute/);
});

test("street preview uses the same outfit and pauses the entire scene", () => {
    const source = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    const street = source.slice(source.indexOf("bool _showStreet;"), source.indexOf("internal void OpenProfile("));
    assert.ok(street.includes("Frozen(Ui.ReducedMotion) || _portraitStill"));
    assert.ok(street.includes("look.Draw(mesh"));
    assert.ok(street.includes("PixelCitizen.GreetingFrame("));
    assert.doesNotMatch(street, /ChooseCitizen|Purchase\(|SetGreeting\(/);
    assert.ok(view.includes("item.Key == WalkNews ? active.TryLook(i)"));
    for (const lang of [ru, en])
        for (const key of ["citizen.street", "citizen.street_hint", "menu.news.street_preview",
            "menu.news.street_preview.short", "menu.news.street_preview.body", "menu.news.characters"])
            assert.ok(translated(lang, key), key);
});

test("archive filters live for the reader session and restore the current story", () => {
    assert.ok(view.includes("BulletinArchive(index, archiveFilter, chosen =>"));
    assert.ok(view.includes('Get("menu.news.search"), state.Query, Filter'));
    assert.ok(view.includes('archive.Q<Button>("gamepad-news-story-" + index)'));
    assert.ok(view.includes("state.Accepts(item.key, item.pinned)"));
});

test("dispatch margins and reasons are localized", () => {
    for (const key of ["order", "now", "last", "slack", "fresh", "finish", "storage"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "magnate.dispatch." + key), key);
});

test("archive searches the full article and keeps bookmarks under stable story keys", () => {
    const archive = view.slice(view.indexOf("VisualElement BulletinArchive("), view.indexOf("void BuildBulletins("));
    assert.ok(archive.includes('LocalizationService.Get(item.key + ".body")'));
    assert.ok(archive.includes("BookmarkKey(item.Key)"));
    assert.ok(view.includes("if (archive != null) return;"));
    for (const key of ["all", "saved", "search", "no_marks", "no_hits", "archive", "resume", "mark", "unmark",
        "bookmark_hint", "try_gesture", "try_look"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "menu.news." + key), key);
});

test("news samples and collection milestones can preview but cannot authorize a purchase", () => {
    const gallery = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    const trial = gallery.slice(gallery.indexOf("internal void TryNewsLook("), gallery.indexOf("static string CitizenText"));
    const track = gallery.slice(gallery.indexOf("VisualElement ProgressShelf("), gallery.indexOf("VisualElement GreetingShelf("));
    assert.ok(trial.includes("_previewCitizen = look") && trial.includes("_confirmCitizen = null"));
    assert.ok(track.includes("item.GoalProgress(profile)") && track.includes("_previewCitizen = item.Saved(profile)"));
    assert.doesNotMatch(trial + track, /ChooseCitizen|Purchase\(|SetGreeting\(/);
    for (const key of ["track", "track_ready", "track_balance", "track_rank", "track_help", "track_short"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "citizen." + key), key);
});

test("pickup estimates use indivisible road costs and only show viable delivery values", () => {
    const panel = get("Assets/CityHighways/Presentation/Magnate/MagnateView.Panel.cs");
    const forecast = panel.slice(panel.indexOf("static PickupTiming ForecastPickup("), panel.indexOf("int TruckNumber("));
    assert.ok(forecast.includes("TravelRounds(game, approach, owner, null)"));
    assert.ok(forecast.includes("TravelRounds(game, delivery, owner, cargo.Kind)"));
    assert.ok(forecast.includes("if (timing.InTime)") && forecast.includes("ValueIfDelivered("));
    for (const key of ["route", "truck", "notice", "unreachable", "expires", "blocked", "end", "rounds", "late", "sent"])
        for (const lang of [ru, en]) assert.ok(translated(lang, "magnate.timing." + key), key);
});

const shade = get("Assets/CityHighways/Presentation/MenuLegibilityVeil.cs");
const widgets = get("Assets/CityHighways/Presentation/MenuWidgets.cs");
const rhythm = get("Assets/CityHighways/Presentation/MenuHomeActionLayout.cs");
const styleType = get("Assets/CityHighways/Presentation/MainMenuStyle.cs");
const asset = get("Assets/CityHighways/Resources/CityHighways/UI/MainMenuStyle.asset");
const styleMeta = get("Assets/CityHighways/Presentation/MainMenuStyle.cs.meta");
const inspector = get("Assets/CityHighways/Editor/MainMenuStyleEditorMenu.cs");
const ru = JSON.parse(get("Assets/CityHighways/Resources/CityHighways/Localization/ru.json")).entries;
const en = JSON.parse(get("Assets/CityHighways/Resources/CityHighways/Localization/en.json")).entries;
const home = view.slice(view.indexOf("VisualElement BuildHome(SaveFile saved)"),
  view.indexOf("static Label Pill("));
const bar = view.slice(view.indexOf("VisualElement BuildTopBar()"),
  view.indexOf("void ApplyBackgroundSettings()"));
const corner = view.slice(view.indexOf("VisualElement BuildProfileCorner()"),
  view.indexOf("void RefreshProfileCorner()"));

const translated = (entries, key) => entries.find(e => e.key === key)?.value;

const wordmark = get("Assets/CityHighways/Presentation/MenuWordmark.cs");
test("home uses the ViaTopia texture and a readable fallback", () => {
  assert.match(home, /page\.Add\(MenuWordmark\.Home\(/);
  assert.match(wordmark, /Resource = "CityHighways\/UI\/ViaTopia"/);
  assert.match(wordmark, /Resources\.Load<Texture2D>\(Resource\)/);
  assert.match(wordmark, /new Image \{ image = texture, scaleMode = ScaleMode\.ScaleToFit, uv = UV \}/);
  assert.match(wordmark, /Ui\.Text\(GameIdentity\.Title, .*Theme\.Gold, true\)/);
  const png = readFileSync(new URL("../Assets/CityHighways/Resources/CityHighways/UI/ViaTopia.png", import.meta.url));
  assert.equal(png.subarray(0, 8).toString("hex"), "89504e470d0a1a0a");
  assert.deepEqual([png.readUInt32BE(16), png.readUInt32BE(20)], [1774, 887]);
});

test("New Game is always the red highlighted primary tile", () => {
  assert.match(home, /Add\(startGroup, MenuIcon\.Glyph\.Gamepad,\s*LocalizationService\.Get\("menu\.home\.new_game"\),\s*OpenNewGameWithDeparture, true\)/);
  assert.match(widgets, /_style != null \? _style\.newGameGradientStart/);
});

test("Play Now is a separate action and not a nested New Game badge", () => {
  assert.match(home, /AddSubAction\(startGroup, "menu\.home\.quick_start", StartGame\)/);
  assert.match(home, /group\.Add\(sub\)/);
  assert.doesNotMatch(home, /newGame\.Badge\.Add\(quick\)/);
  assert.equal(translated(ru, "menu.home.quick_start"), "Играть сразу");
  assert.equal(translated(en, "menu.home.quick_start"), "Play Now");
});

test("main column retains exactly the three top-level play intents", () => {
  assert.match(home, /Add\(startGroup, MenuIcon\.Glyph\.Gamepad/);
  assert.match(home, /Add\(learnGroup, MenuIcon\.Glyph\.Cap/);
  assert.match(home, /_onlineButton = Add\(onlineGroup, MenuIcon\.Glyph\.Globe/);
  assert.doesNotMatch(home, /Add\(MenuIcon\.Glyph\.Gear/);
  assert.doesNotMatch(home, /Add\(MenuIcon\.Glyph\.Chart/);
});

test("Rules is adjacent to Tutorial and Clubs is adjacent to Online", () => {
  const tutorial = home.indexOf("MenuIcon.Glyph.Cap");
  const rules = home.indexOf('AddSubAction(learnGroup, "menu.home.rules"');
  const online = home.indexOf("MenuIcon.Glyph.Globe");
  const clubs = home.indexOf('AddSubAction(onlineGroup, "menu.home.clubs"');
  assert.ok(tutorial > 0 && rules > tutorial && online > rules && clubs > online);
});

test("online cloud bans continue showing an explicit notification", () => {
  assert.match(home, /if \(Profiles\.Active\.cloudBanned\)/);
  assert.match(home, /if \(!_bellOpen\) ToggleBell\(\)/);
});

test("profile statistics stays next to the current avatar", () => {
  assert.match(corner, /var corner = Ui\.Column\(\)/);
  assert.match(corner, /_profileCard = new ProfileCard/);
  assert.match(corner, /corner\.Add\(_profileCard\)/);
  assert.match(corner, /stats\.Add\(Ui\.Text\(LocalizationService\.Get\("menu\.home\.stats"\)/);
  assert.match(corner, /MenuIcon\.Glyph\.Chart/);
  assert.match(corner, /corner\.Add\(stats\)/);
  assert.match(corner, /OpenStats\(Page\.Home\)/);
  assert.match(view, /new MenuProfilePage\(setup, \(\) => ShowPage\(Page\.Home\), Refresh, \(\) => OpenStats\(Page\.Profile\)\)/);
  assert.match(view, /new StatsView\(CloseStats, RebuildStats, personalMode\)/);
  assert.match(view, /_profile\.ReadJournal = \(\) => view\.Journal/);
  assert.match(view, /_statsOrigin = MenuProfilePage\.JournalButtonName\(mode\)/);
  assert.match(view, /ShowPage\(_statsReturn\)/);
  assert.doesNotMatch(corner, /"Влад"|"Vlad"/);
  assert.equal(translated(ru, "menu.home.stats"), "Статистика");
});

test("service actions are removed from the main stack", () => {
  assert.doesNotMatch(home, /buttons\.Add\(languageButton\)/);
  assert.doesNotMatch(home, /menu\.home\.settings/);
  assert.match(bar, /TopIcon\(MenuIcon\.Glyph\.Gear, ToggleSettingsPopup\)/);
});

test("gear popover contains both Settings and language with short RU EN labels", () => {
  assert.match(bar, /_settingsPopup = Ui\.Column\(\)/);
  assert.match(bar, /LocalizationService\.Get\("menu\.home\.settings"\)/);
  assert.match(bar, /LocalizationService\.Get\("menu\.home\.language_switch"\)/);
  assert.match(bar, /SwitchMenuLanguage/);
  assert.equal(translated(ru, "menu.home.language_switch"), "Язык: RU → EN");
  assert.equal(translated(en, "menu.home.language_switch"), "Language: EN → RU");
});

test("popover closes on page changes and cannot cover New Game setup", () => {
  assert.match(view, /if \(_settingsPopup != null\)\s*\{\s*_settingsPopupOpen = false;\s*Ui\.Show\(_settingsPopup, false\)/);
  assert.match(view, /ToggleSettingsPopup\(\);\s*ShowPage\(Page\.Settings\)/);
});

test("top icon controls are keyboard and gamepad focusable", () => {
  const top = view.slice(view.indexOf("VisualElement TopIcon("),
    view.indexOf("VisualElement BuildTopBar()"));
  assert.match(top, /button\.focusable = true;/);
  assert.match(top, /RegisterCallback<NavigationSubmitEvent>/);
  assert.match(top, /evt\.StopPropagation\(\)/);
});

test("pixel highway and veil appear after background but behind all controls", () => {
  const background = view.indexOf("Root.Add(_background)");
  const highway = view.indexOf("Root.Add(_highway)");
  const veil = view.indexOf("Root.Add(_legibility)");
  const host = view.indexOf("Root.Add(_pageHost)");
  assert.ok(background > 0 && highway > background && veil > highway && host > veil);
});

test("all menu pages keep the same horizon, pixel highway and contrast", () => {
  const sky = get("Assets/CityHighways/Presentation/MenuBackground.cs");
  const navigation = view.slice(view.indexOf("void ShowPage(Page page)"), view.indexOf("void RestoreMenuFocus("));
  assert.ok(navigation.includes("Ui.Show(pair.Value, pair.Key == page)"));
  assert.doesNotMatch(navigation, /_highway|_legibility|HighwayCovered|\.Dim\b|_keyArt/);
  assert.doesNotMatch(view, /Ui\.Show\(_(highway|legibility),/);
  assert.ok(sky.includes("float horizon = MenuRoadDeparture.RoadTopY(r.height)"));
  assert.doesNotMatch(sky, /HighwayCovered|_dim\b|roadTop \+ roadHeight/);
  assert.equal((sky.match(/DrawTraffic\(p, r,/g) || []).length, 1);
  assert.ok(view.includes("Ui.Show(_background, !on)") && view.includes("Ui.Show(_keyArt, on)"));
});

test("shared traffic clock advances outside the home-only controls", () => {
  const sky = get("Assets/CityHighways/Presentation/MenuBackground.cs");
  const tick = view.slice(view.indexOf("public void Tick(float dt)"), view.indexOf("void OpenNewGameWithDeparture()"));
  const scene = tick.indexOf("TickScenery(_background, _highway");
  assert.ok(scene > 0 && scene < tick.indexOf("if (_page == Page.Home)"));
  assert.ok(view.includes("highway.Tick(dt, pauseTraffic)"));
  assert.ok(view.includes("background.Tick(dt, highway.TrafficTime)"));
  assert.ok(sky.includes("Mathf.Repeat(OverpassTime * v"));
  assert.ok(road.includes("if (_festive == value) return;"));
  assert.ok(road.includes("float.IsNaN(dt) || float.IsInfinity(dt)"));
});

test("settings preview restores the scene and commits only through Apply", () => {
  const settings = get("Assets/CityHighways/Presentation/MenuSettingsPage.cs");
  assert.equal((settings.match(/AddSceneryButton\(s\);/g) || []).length, 2);
  const dialog = view.slice(view.indexOf("void ShowSceneryPreview("), view.indexOf("void ApplyBackgroundSettings()"));
  assert.ok(dialog.includes("BeginMenuDialog(origin, Page.Settings)"));
  assert.ok(dialog.includes("Ui.MarkBack(cancel, Cancel)"));
  assert.match(dialog, /options\.CopyTo\(_display\);\s*_display\.Save\(\);\s*CloseHomeDialog\(false\)/);
  assert.equal((dialog.match(/_display\.Save\(/g) || []).length, 1);
  const close = view.slice(view.indexOf("void CloseHomeDialog("), view.indexOf("void ConfirmQuit()"));
  for (const step of ["_pageHost.style.opacity = 1", "_overlay.style.backgroundColor = Theme.Shade",
    "_previewTrafficPaused = null", "ApplyBackgroundSettings()"]) assert.ok(close.includes(step), step);
  for (const key of dialog.matchAll(/"(menu\.scenery\.[a-z]+)"/g))
    for (const lang of [ru, en]) assert.ok(translated(lang, key[1]), key[1]);
});

test("decorative overlays never intercept gameplay or menu input", () => {
  assert.match(road, /pickingMode = PickingMode\.Ignore;/);
  assert.match(shade, /pickingMode = PickingMode\.Ignore;/);
});

test("gradient falls off horizontally and before the highway", () => {
  assert.match(shade, /float horizontal = Mathf\.Clamp01\(1f - Mathf\.Abs\(x - 0\.5f\) \/ 0\.38f\)/);
  assert.match(shade, /0\.81f - y/);
  assert.match(shade, /Mathf\.Clamp\(strength, 0f, 0\.8f\) \* ease \* vertical/);
});

test("pixel vehicles replace ambiguous headlight dots on the new signature road", () => {
  assert.match(road, /static void PixelCar\(/);
  assert.match(road, /mesh\.Rect\(new Rect\(x - w \* 0\.5f/);
  assert.match(road, /PixelCar\(_mesh, x, cy, paint, right, scale, kind, Darkness, Paver\)/);
  assert.match(road, /new Color\(0\.94f, 0\.38f, 0\.31f\)/);
  assert.match(road, /new Color\(0\.22f, 0\.69f, 0\.76f\)/);
});

test("highway exit has visible asphalt ribbon, lane markings and traffic light", () => {
  assert.match(road, /An explicit off-ramp/);
  assert.match(road, /_mesh\.Quad\(/);
  assert.match(road, /The exit signal turns green only after New Game is pressed/);
  assert.match(road, /new Color\(0\.16f, 0\.98f, 0\.42f\)/);
});

test("green-signal departure uses the highway car's actual turning path", () => {
  assert.match(road, /MenuRoadDeparture\.Position\(DepartureProgress, r\.width, r\.height\)/);
  assert.match(road, /PixelCar\(_mesh, p\.x, p\.y,/);
  assert.match(route, /public const float DurationSeconds = 0\.85f/);
  assert.match(route, /float turn = \(t - 0\.55f\) \/ 0\.45f/);
});

test("New Game controls are gated against repeated activation", () => {
  assert.match(view, /if \(_page != Page\.Home \|\| _newGameTransition >= 0f\) return;/);
  assert.match(view, /_newGameTransition = MenuRoadDeparture\.DurationSeconds;/);
  assert.match(view, /_highway\.BeginDeparture\(\)/);
});

test("reduced motion skips delays and avoids animating unrelated pages", () => {
  assert.match(view, /if \(_display\.reducedMotion\)\s*\{\s*ShowPage\(Page\.NewGame\);\s*return;/);
  assert.match(view, /TickScenery\(_background, _highway, dt, _previewTrafficPaused \?\? _display\.PauseMenuTraffic\)/);
  assert.match(view, /if \(page != Page\.Home\) CancelDeparture\(\);/);
  assert.match(view, /void CancelDeparture\(\)\s*\{\s*_newGameTransition = -1f;\s*_highway\.CancelDeparture\(\);/);
  assert.match(road, /void CancelDeparture\(\)[^}]*_departing = false;[^}]*MarkDirtyRepaint\(\);/);
  assert.match(view, /if \(back && !GamepadTextEntry\.TryExit\(Root\)\)[\s\S]*?else if \(_newGameTransition >= 0f\) CancelDeparture\(\);/);
  assert.match(road, /if \(!reducedMotion\) _trafficTime \+= dt \* _trafficSpeed;/);
});

test("two languages expose the same menu action keys without duplicate entries", () => {
  const keys = ["menu.home.new_game", "menu.home.quick_start", "menu.home.tutorial",
    "menu.home.rules", "menu.home.online", "menu.home.clubs",
    "menu.home.stats", "menu.home.settings", "menu.home.language_switch"];
  for (const lang of [ru, en]) {
    for (const key of keys) {
      assert.equal(lang.filter(e => e.key === key).length, 1, key);
      assert.ok(translated(lang, key).length > 0, key);
    }
  }
});

test("notification bell and settings cannot cover one another", () => {
  assert.match(view, /if \(!_settingsPopupOpen && _bellOpen\) ToggleBell\(\)/);
  assert.match(view, /if \(_bellOpen && _settingsPopupOpen\)/);
  assert.match(view, /Ui\.Show\(_settingsPopup, false\)/);
});

test("Escape and Steam Deck back dismiss a visible settings popover first", () => {
  const tick = view.slice(view.indexOf("public void Tick(float dt)"),
    view.indexOf("// ================================================================== Новая игра"));
  assert.match(tick, /if \(_settingsPopupOpen\) ToggleSettingsPopup\(\);\s*else if \(_page == Page\.Settings\)/);
  assert.match(tick, /if \(!_settings\.BackWithinSettings\(\)\) Ui\.GoBack\(_settings\.Root\);\s*}\s*else Ui\.GoBack\(Root\)/);
  assert.match(tick, /keyboard\.escapeKey\.wasPressedThisFrame/);
  assert.match(tick, /pad\.buttonEast\.wasPressedThisFrame/);
});


test("all six home actions share the primary New Game width", () => {
  assert.match(rhythm, /public const float DefaultWidth = 480f;/);
  assert.match(home, /buttons\.style\.width = MenuHomeActionLayout\.Width;/);
  assert.match(home, /group\.style\.width = MenuHomeActionLayout\.Width;/);
  assert.match(home, /button\.style\.width = MenuHomeActionLayout\.Width;/);
  assert.match(home, /sub\.style\.width = MenuHomeActionLayout\.Width;/);
  assert.match(home, /buttons\.style\.alignItems = Align\.Stretch;/);
  assert.match(home, /group\.style\.alignItems = Align\.Stretch;/);
  assert.match(home, /sub\.style\.alignSelf = Align\.Stretch;/);
});

test("the three main actions and three secondary actions use different but consistent heights", () => {
  assert.match(rhythm, /public const float DefaultPrimaryHeight = 58f;/);
  assert.match(rhythm, /public const float DefaultSecondaryHeight = 46f;/);
  assert.match(home, /button\.style\.height = MenuHomeActionLayout\.PrimaryHeight;/);
  assert.match(home, /button\.style\.minHeight = MenuHomeActionLayout\.PrimaryHeight;/);
  assert.match(home, /sub\.style\.height = MenuHomeActionLayout\.SecondaryHeight;/);
  assert.match(home, /sub\.style\.minHeight = MenuHomeActionLayout\.SecondaryHeight;/);
});

test("secondary labels are bigger and visibly clickable", () => {
  assert.match(rhythm, /public const float DefaultSecondaryFontSize = 17f;/);
  assert.match(home, /Theme\.Text, MenuHomeActionLayout\.SecondaryFontSize/);
  assert.match(home, /new Color\(0\.16f, 0\.23f, 0\.31f, 0\.98f\)/);
  assert.match(home, /new Color\(0\.25f, 0\.35f, 0\.45f, 1f\)/);
  assert.match(home, /group\.Add\(sub\)/);
  assert.doesNotMatch(home, /sub\.style\.marginLeft = 52f/);
});

test("exact 4px within a pair and 12px between pairs", () => {
  assert.match(rhythm, /public const float DefaultInsidePairGap = 4f;/);
  assert.match(rhythm, /public const float DefaultBetweenGroupsGap = 12f;/);
  assert.match(home, /button\.style\.marginBottom = MenuHomeActionLayout\.InsidePairGap;/);
  assert.match(home, /group\.style\.marginBottom = last \? 0f : MenuHomeActionLayout\.BetweenGroupsGap;/);
  assert.match(home, /sub\.style\.marginBottom = 0f;/);
});

test("three actual action pairs, not six unrelated buttons", () => {
  assert.match(home, /var startGroup = AddGroup\(false\)/);
  assert.match(home, /var learnGroup = AddGroup\(false\)/);
  assert.match(home, /var onlineGroup = AddGroup\(true\)/);
  assert.match(home, /AddSubAction\(startGroup, "menu\.home\.quick_start", StartGame\)/);
  assert.match(home, /AddSubAction\(learnGroup, "menu\.home\.rules"/);
  assert.match(home, /AddSubAction\(onlineGroup, "menu\.home\.clubs"/);
  assert.equal((home.match(/var (?:start|learn|online)Group = AddGroup\(/g) || []).length, 3);
});

test("regression: no narrow quick-start or offset Rules and Clubs buttons", () => {
  assert.doesNotMatch(home, /quick\.style\.width = 244f/);
  assert.doesNotMatch(home, /sub\.style\.width = 374f/);
  assert.doesNotMatch(home, /sub\.style\.marginLeft = 52f/);
  assert.doesNotMatch(home, /newGame\.Badge\.Add\(quick\)/);
});

test("all six menu labels still come from existing RU and EN translation keys", () => {
  const keys = ["menu.home.new_game", "menu.home.quick_start", "menu.home.tutorial",
    "menu.home.rules", "menu.home.online", "menu.home.clubs"];
  for (const translations of [ru, en]) {
    for (const key of keys) {
      const matches = translations.filter(e => e.key === key);
      assert.equal(matches.length, 1, key);
      assert.ok(matches[0].value.length > 0, key);
    }
  }
  assert.match(home, /AnyTutorialDone \? "menu\.home\.tutorial" : "menu\.home\.tutorial_hint"/);
});

test("home action layout exposes a bounded three-group height for smaller screens", () => {
  assert.match(rhythm, /public static float PairHeight => PrimaryHeight \+ InsidePairGap \+ SecondaryHeight;/);
  assert.match(rhythm, /public static float ThreePairsHeight => PairHeight \* 3f \+ BetweenGroupsGap \* 2f;/);
});

test("an actual editable menu-style asset is shipped in Unity Resources", () => {
  assert.match(styleType, /\[CreateAssetMenu\(/);
  assert.match(styleType, /public sealed class MainMenuStyle : ScriptableObject/);
  assert.match(styleType, /ResourcePath = "CityHighways\/UI\/MainMenuStyle"/);
  assert.match(styleType, /Resources\.Load<MainMenuStyle>\(ResourcePath\)/);
  const scriptGuid = styleMeta.match(/guid: ([0-9a-f]{32})/)?.[1];
  assert.ok(scriptGuid);
  assert.ok(asset.includes("guid: " + scriptGuid + ", type: 3"));
  for (const name of ["buttonWidth", "primaryHeight", "secondaryHeight",
      "insidePairGap", "betweenGroupsGap", "primaryFontSize",
      "secondaryFontSize", "logoFontSize", "subtitleFontSize",
      "newsWidth", "newsMinHeight", "newsBottomGap", "centerDarkening",
      "trafficSpeed", "newGameGradientStart", "newGameGradientEnd",
      "secondaryNormal", "secondaryHover"]) {
    assert.match(asset, new RegExp("^  " + name + ":", "m"));
    assert.match(styleType, new RegExp("\\b" + name + "\\b"));
  }
});

test("Unity toolbar opens the editable asset directly in Inspector", () => {
  assert.match(inspector, /\[MenuItem\("City Highways\/UI\/Edit Main Menu Style"\)\]/);
  assert.match(inspector, /AssetDatabase\.LoadAssetAtPath<MainMenuStyle>\(AssetPath\)/);
  assert.match(inspector, /Selection\.activeObject = style/);
  assert.match(inspector, /CustomEditor\(typeof\(MainMenuStyle\)\)/);
  assert.match(inspector, /DrawDefaultInspector\(\)/);
});

test("home layout reads style asset and retains a backwards-compatible fallback", () => {
  assert.match(rhythm, /public static float Width => WidthFor\(MainMenuStyle\.Current\)/);
  assert.match(rhythm, /public static float PrimaryHeight => PrimaryHeightFor\(MainMenuStyle\.Current\)/);
  assert.match(rhythm, /public static float SecondaryHeight => SecondaryHeightFor\(MainMenuStyle\.Current\)/);
  assert.match(rhythm, /public static float SecondaryFontSize => SecondaryFontSizeFor\(MainMenuStyle\.Current\)/);
  assert.match(rhythm, /style != null \? Mathf\.Clamp\(style\.buttonWidth, 320f, 640f\) : DefaultWidth/);
});

test("header and news sizes are editable without changing C# source", () => {
  assert.match(home, /MenuWordmark\.Home\(MenuHomeActionLayout\.Width, MenuHomeActionLayout\.LogoFontSize\)/);
  assert.match(wordmark, /Create\(Texture, Mathf\.Min\(width \* [\d.]+f, size \* [\d.]+f\)\)/);
  assert.doesNotMatch(home, /menu\.home\.subtitle|SubtitleFontSize/);
  assert.match(wordmark, /title\.style\.marginBottom = 12f/);
  assert.match(wordmark, /mark\.style\.height = width \/ Aspect/);
  assert.match(home, /_newsBox\.style\.width = BulletinWidth/);
  assert.match(view, /BulletinWidth => Mathf\.Clamp\(MenuHomeActionLayout\.NewsWidth/);
  assert.match(view, /tile\.style\.height = Mathf\.Max\(80f, MenuHomeActionLayout\.NewsMinHeight/);
  assert.match(home, /_newsBox\.style\.marginBottom = Mathf\.Min\(8, MenuHomeActionLayout\.NewsBottomGap/);
  assert.match(view, /box\.style\.width = MenuHomeActionLayout\.NewsWidth/);
});

test("each button reads editable primary/secondary colors", () => {
  assert.match(home, /new MenuButton\(glyph, text, onClick, primary, MainMenuStyle\.Current\)/);
  assert.match(home, /MainMenuStyle\.Current\.secondaryNormal/);
  assert.match(home, /MainMenuStyle\.Current\.secondaryHover/);
  assert.match(widgets, /_style\.newGameGradientStart/);
  assert.match(widgets, /_style\.newGameGradientEnd/);
  assert.match(widgets, /_style\.primaryFontSize/);
});

test("city veil and car speed can be tuned in Inspector", () => {
  assert.match(shade, /style\.centerDarkening/);
  assert.match(road, /style\.trafficSpeed/);
  assert.match(road, /_trafficTime \+= dt \* _trafficSpeed/);
});

test("style edits are not rejected by layout NUnit tests", () => {
  const t = get("Assets/CityHighways/Tests/MenuHomeActionLayoutTests.cs");
  assert.match(t, /WidthFor\(null\)/);
  assert.match(t, /Is\.InRange\(320f, 640f\)/);
  assert.doesNotMatch(t, /Assert\.AreEqual\(480f, MenuHomeActionLayout\.Width\)/);
  const s = get("Assets/CityHighways/Tests/MainMenuStyleTests.cs");
  assert.match(s, /IndependentEditorChangesFlowIntoRuntimeMetrics/);
  assert.match(s, /ShippedStyleCanBeOpenedAsAResourcesAsset/);
});

test("player book uses explicit RU/EN keys for all pages and training actions", () => {
    const source = get("Assets/CityHighways/Presentation/PlayerBookView.cs") +
        get("Assets/CityHighways/Presentation/MainMenuView.Tutorial.cs");
    const keys = [...new Set([...source.matchAll(/LocalizationService\.Get\(\s*"(menu\.player_book\.[^"]+)"/g)].map(match => match[1]))].sort();
    const expected = ["intro", "practice", "example", "heading", "open", "back", "next", "later", "close", "start_classic", "start_coop", "start_magnate",
        ...["welcome", "classic", "coop", "magnate", "training"].flatMap(page => [page + ".title", page + ".body"])]
        .map(key => "menu.player_book." + key).sort();
    assert.deepEqual(keys, expected);
    for (const key of keys) {
        assert.ok(translated(ru, key), "missing RU " + key);
        assert.ok(translated(en, key), "missing EN " + key);
    }
});

test("in-match rules select the active mode rather than the default menu tab", () => {
    const classic = get("Assets/CityHighways/Presentation/GameView.Panels.cs");
    const magnate = get("Assets/CityHighways/Presentation/Magnate/MagnateView.Menu.cs");
    const rules = get("Assets/CityHighways/Presentation/MenuRulesPage.cs");
    assert.match(classic, /MenuRulesPage\.BuildForGame\([\s\S]*?GameMode\.Coop : GameMode\.Classic/);
    assert.match(magnate, /MenuRulesPage\.BuildForGame\([^\n]*GameMode\.Magnate, _game\.Config\)/);
    assert.match(rules, /if \(!_lockedMode\.HasValue\) Root\.Add\(_modeTabs\)/);
});

test("settings uses a bounded vertical viewport and Screen owns camera behavior", () => {
    const source = get("Assets/CityHighways/Presentation/MenuSettingsPage.cs");
    const menu = get("Assets/CityHighways/Presentation/MainMenuView.cs");
    assert.match(source, /new ScrollView\(ScrollViewMode.Vertical\)/);
    assert.match(source, /Ui\.StyleScroller\(_content\)/);
    const bounded = menu.match(/bool\s+bounded\s*=\s*([^;]+);/);
    assert.ok(bounded, "Expected bounded page selection");
    const pages = bounded[1].split(/\s*\|\|\s*/).map(condition => {
        const match = condition.trim().match(/^page\s*==\s*Page\.(\w+)$/);
        assert.ok(match, "Unexpected viewport condition: " + condition);
        return match[1];
    });
    for (const page of ["Settings", "Tutorial", "NewGame", "Profile", "Stats"])
        assert.ok(pages.includes(page), page + " needs a bounded viewport");
    assert.ok(!pages.includes("Home"), "Home should keep its content-based height");
    assert.match(menu, /_pageHost\.style\.height\s*=\s*bounded\s*\?\s*new StyleLength\(Length\.Percent\(94f\)\)\s*:\s*new StyleLength\(StyleKeyword\.Auto\)/);
    const screen = source.slice(source.indexOf("void ScreenSection("), source.indexOf("void SoundSection("));
    assert.match(screen, /AddCameraSettings\(s\)/);
    const controls = source.slice(source.indexOf("void ControlsSection("), source.indexOf("void AddCameraBindings("));
    assert.doesNotMatch(controls, /detail\.06[2-9]|detail\.07[0-9]|detail\.08[0-2]/);
    assert.match(controls, /AddCameraBindings\(s\)/);
});

test("room and club invitations use the same service limits for paste, typing and submission", () => {
    const online = get("Assets/CityHighways/Presentation/MenuOnlinePage.cs");
    const clubs = get("Assets/CityHighways/Presentation/MenuClubPage.cs");
    for (const [source, field, limit] of [
        [online, "_codeField", "RoomLimit"], [online, "_addressField", "LanLimit"], [clubs, "codeField", "ClubLimit"]
    ]) {
        for (const method of ["Paste", "Bind"]) {
            const line = source.split("\n").find(s => s.includes("MenuInvitation." + method + "(" + field + ","));
            assert.ok(line?.includes("MenuInvitation." + limit), field + " " + method);
        }
        assert.ok(source.split("\n").some(s => s.includes("MenuInvitation.TryValue(") &&
            s.includes("MenuInvitation." + limit)), limit);
    }
});

test("stale directories never act on the old room or club listing", () => {
    const online = get("Assets/CityHighways/Presentation/MenuOnlinePage.cs");
    const clubs = get("Assets/CityHighways/Presentation/MenuClubPage.cs");
    assert.match(online, /if \(stale \|\| _session != null[\s\S]*?ReferenceEquals\(_ugs\(\), provider\)[\s\S]*?JoinUgs\(id, false\)/);
    assert.match(online, /Ui\.SetEnabled\(enter, available && !invalid && !stale\)/);
    assert.match(clubs, /bool available = !stale && ClubFree\(club\) > 0/);
    assert.match(clubs, /DirectoryRow\(clubs\[i\], stale, i\)/);
    assert.ok(view.includes("_club.CancelPendingRecord()"));
    assert.match(clubs, /ticket == _recordRequest[\s\S]*?SocialCloud\.BelongsToCurrentSession\(account, generation\)/);
});

test("social menu prompts have complete Russian and English placeholders", () => {
    const files = ["MenuWidgets", "MenuOnlinePage", "MenuClubPage"];
    const keys = new Set(["space", "active", "name", "hide", "show"]);
    for (const file of files) {
        const source = get("Assets/CityHighways/Presentation/" + file + ".cs");
        for (const [, suffix] of source.matchAll(/SocialDirectory\.(?:Text|Format)\("([a-z_]+)"/g)) keys.add(suffix);
    }
    const argumentsOf = text => (text.match(/\{\d+\}/g) || []).sort();
    for (const suffix of keys) {
        const key = "menu.social." + suffix;
        const a = translated(ru, key), b = translated(en, key);
        assert.ok(a?.trim() && b?.trim(), key);
        assert.deepEqual(argumentsOf(a), argumentsOf(b), key);
    }
});

test("profile progress and journal use matching Russian and English values", () => {
    const keys = entries => entries.map(row => row.key).filter(key => key.startsWith("profile.progress.")).sort();
    assert.deepEqual(keys(ru), keys(en));
    const args = value => (value.match(/\{\d+(?::[^}]+)?\}/g) || []).sort();
    for (const key of keys(ru)) {
        const a = translated(ru, key), b = translated(en, key);
        assert.ok(a?.trim() && b?.trim(), key);
        assert.deepEqual(args(a), args(b), key);
    }
    const files = ["MenuStatsPage", "MenuProfilePage", "MenuProfilePage.Citizens"];
    const required = new Set(["empty", "scope", "expand", "collapse", "contracts", "cargo"]);
    for (const name of files) {
        const source = get("Assets/CityHighways/Presentation/" + name + ".cs");
        for (const [, suffix] of source.matchAll(/(?:\bProgress\("|\bSource\("|"profile\.progress\.)([a-z_]+)"/g))
            required.add(suffix);
    }
    for (const suffix of required)
        assert.ok(translated(ru, "profile.progress." + suffix), suffix);
});

test("profile shortcuts reuse the journal and case previews only inspect odds", () => {
    const stats = get("Assets/CityHighways/Presentation/MenuStatsPage.cs");
    const gallery = get("Assets/CityHighways/Presentation/MenuProfilePage.Citizens.cs");
    const page = get("Assets/CityHighways/Presentation/MenuProfilePage.cs");
    assert.doesNotMatch(page + gallery, /StatsLog\.LoadAll\(/);
    assert.match(stats, /_pane = Pane\.History;\s*_filter = HistoryFilter\.Personal/);
    assert.match(stats, /ProfileJournal\.Records\(_games, _player\)/);
    assert.match(stats, /OpenSummary\(top, inspect\)/);
    assert.match(page, /JournalPanel\(journal, mode =>/);
    const cases = gallery.slice(gallery.indexOf("CitizenSource(PlayerProfile"), gallery.indexOf("void OpenProgress("));
    assert.match(cases, /Containers\.Candidates/);
    assert.match(cases, /Containers\.DropPercent\(Containers\.EffectiveOdds/);
    assert.doesNotMatch(cases, /Containers\.(?:Roll|Open)|Profiles\.ChooseCitizen|\.wallet\s*[-+]?=/);
});

test("practice covers every exercise and hint in both languages", () => {
    const model = get("Assets/CityHighways/Presentation/BookLesson.cs");
    const page = get("Assets/CityHighways/Presentation/PlayerBookView.cs");
    const view = get("Assets/CityHighways/Presentation/BookLessonView.cs");
    const tutorial = get("Assets/CityHighways/Presentation/MainMenuView.Tutorial.cs");
    const advice = model.match(/enum Advice\s*\{([^}]+)\}/)[1].split(",").map(key => key.trim());
    const keys = new Set(advice.map(member => "hint_" + member));
    for (const mode of ["classic", "coop", "magnate"])
        for (const index of [0, 1]) keys.add(mode + "_" + index);
    for (const source of [page, view, tutorial]) {
        for (const [, suffix] of source.matchAll(/(?:PracticeText|(?<!\.)Text|(?<!\.)Format)\("([a-z_]+)"/g))
            if (suffix !== "hint_") keys.add(suffix);
        for (const [, suffix] of source.matchAll(/"game\.practice\.([a-z_]+)"/g)) keys.add(suffix);
    }
    for (const key of ["round", "stopped", "pause", "resume", "hide", "hint", "begin", "continue"])
        keys.add(key);
    const placeholders = value => (value.match(/\{\d+\}/g) || []).sort();
    for (const suffix of keys) {
        const key = "game.practice." + suffix;
        const a = translated(ru, key), b = translated(en, key);
        assert.ok(a?.trim() && b?.trim(), key);
        assert.deepEqual(placeholders(a), placeholders(b), key);
    }
});

test("book drawing is read only and practice stays separate from saved game state", () => {
    const model = get("Assets/CityHighways/Presentation/BookLesson.cs");
    const lesson = get("Assets/CityHighways/Presentation/BookLessonView.cs");
    const draw = lesson.slice(lesson.indexOf("void Draw("));
    assert.match(draw, /context\.painter2D/);
    assert.doesNotMatch(draw, /\.text\s*=|\.style\.|MarkDirtyRepaint|\.AdvanceTravel\(|Ui\.Show\(/);
    assert.doesNotMatch(model + lesson, /Profiles\.|PlayerPrefs\.|SaveSystem\.|ProfileEconomy\./);
    assert.match(lesson, /_board\.RegisterCallback<ClickEvent>/);
    assert.match(lesson, /_root\.enabledInHierarchy/);
});

test("player book uses isolated interactive lessons, not the reference sandboxes", () => {
    const book = get("Assets/CityHighways/Presentation/PlayerBookView.cs");
    const lesson = get("Assets/CityHighways/Presentation/BookLessonView.cs");
    assert.match(book, /BookLessonView\.Build\(/);
    assert.doesNotMatch(book, /RuleSandbox\.BuildBookExample\(/);
    assert.match(lesson, /Ui\.ReducedMotion/);
    assert.match(lesson, /DetachFromPanelEvent/);
    const keys = [...new Set([...lesson.matchAll(/LocalizationService\.Get\(\s*"(game\.book_lesson\.[^"]+)"/g)].map(match => match[1]))];
    assert.ok(keys.length >= 30);
    for (const key of keys) {
        assert.ok(translated(ru, key), "missing RU " + key);
        assert.ok(translated(en, key), "missing EN " + key);
    }
});

test("gear popover owns controller focus until dismissed", () => {
    assert.match(view, /UiGamepadFocus\.FocusFirst\(_settingsPopup\)/);
    assert.match(view, /_settingsPopupOpen \? _settingsPopup : Root/);
    assert.match(view, /_settingsGear\?\.Focus\(\)/);
    assert.match(view, /UiGamepadFocus\.EnsureFocus\(_settings\.Root\)/);
});

test("short settings screens retain category navigation and preview after rebuild", () => {
    const source = get("Assets/CityHighways/Presentation/MenuSettingsPage.cs");
    assert.match(source, /Ui\.StyleScroller\(navigation\)/);
    assert.match(source, /navigation\.Add\(_nav\)/);
    assert.match(source, /if \(inline\) _content\.Add\(_previewCard\);\s*else body\.Add\(_previewCard\)/);
    assert.match(source, /_content\.Add\(section\);\s*if \(_inlinePreview\) _content\.Add\(_previewCard\)/);
});

test("opaque highway masks background traffic and both lamps follow each car", () => {
  for (const edge of ["asphaltTop", "asphaltBottom"])
    assert.match(road, new RegExp(edge + " = new Color\\([^\\n]+, 1f\\);"));
  const car = road.slice(road.indexOf("static void PixelCar("), road.indexOf("static void Lamp("));
  assert.match(car, /direction = faceRight \? 1f : -1f/);
  assert.match(car, /Lamp\(mesh, x \+ direction \* offset, lampY/);
  assert.match(car, /Lamp\(mesh, x - direction \* offset, lampY/);
});

test("living city follows menu time and honors manual light settings", () => {
  const sky = get("Assets/CityHighways/Presentation/MenuBackground.cs");
  assert.doesNotMatch(sky, /DateTime\.|IsNightNow/);
  assert.match(sky, /CycleHour\(_time\)/);
  assert.match(sky, /if \(!Ui.ReducedMotion\) _time/);
  assert.match(view, /_background.SkylineLevel = level/);
  assert.match(view, /_background.Awards = player.achievements/);
  assert.match(view, /FleetLivery.Read\(Profiles.Book, player, "paver"\)/);
  assert.match(road, /paint = Paver.Primary/);
  assert.match(road, /livery.Secondary/);
});

test("profile and news share the home footer and every bulletin has both translations", () => {
  assert.match(view, /_footer.Add\(_profileCorner\)/);
  assert.match(view, /_footer.Add\(_newsBox\)/);
  assert.doesNotMatch(home, /page.Add\(_newsBox\)/);
  const items = [...view.matchAll(/\("(menu\.news\.\w+)", "(\d{2}\.\d{2}\.\d{4})", MenuIcon/g)];
  assert.ok(items.length >= 2);
  for (const [, key] of items)
    for (const suffix of ["", ".short", ".body"])
      for (const lang of [ru, en]) assert.ok(translated(lang, key + suffix), key);
});

test("notification list can scroll, follows focus and restores the bell", () => {
  assert.match(view, /_bellScroll = new ScrollView\(ScrollViewMode.Vertical\)/);
  assert.match(view, /_bellScroll\.ScrollTo\(row\)/);
  assert.match(view, /_bellButton\?\.Focus\(\)/);
  assert.match(view, /_bellOpen \? _bellPanel/);
  assert.match(view, /if \(back && !GamepadTextEntry\.TryExit\(Root\)\)[\s\S]*?else if \(_bellOpen\) ToggleBell\(\);/);
});

test("menu tiles keep a static focus outline when motion is reduced", () => {
  assert.match(widgets, /_shine = _reduced \? 0f/);
  assert.match(widgets, /HighlightTarget\(_inside, _focused\)/);
  assert.match(home, /sub\.RegisterCallback<FocusInEvent>[^}]*focused = true;[^}]*face\.MarkDirtyRepaint/);
  assert.match(home, /sub\.RegisterCallback<FocusOutEvent>[^}]*focused = false;[^}]*face\.MarkDirtyRepaint/);
  assert.match(home, /MenuButton\.DrawPixelFace[\s\S]*?focused \? 1f : 0f/);
  assert.match(widgets, /DrawPixelFace\(context, _mesh, size, _sample, a, _hover\)/);
  assert.match(widgets, /Strip\(0, step, 2 \* step\)/);
  assert.match(widgets, /Strip\(w - step, w, 2 \* step\)/);
  assert.doesNotMatch(widgets, /UnityEngine\.Random\.value/);
});

test("ViaTopia logo and portrait decorations never take input", () => {
  assert.match(wordmark, /mark\.pickingMode = PickingMode\.Ignore/);
  assert.doesNotMatch(home, /MenuButton\.DrawLogoBridge/);
  assert.match(widgets, /_figure\.pickingMode = PickingMode\.Ignore/);
  assert.match(widgets, /HatLift\(_time, Ui\.ReducedMotion\)/);
});

test("home discard is explicitly confirmed and cancel receives focus first", () => {
  const confirm = view.slice(view.indexOf("void ShowHomeDialog("), view.indexOf("static void Quit()"));
  assert.match(confirm, /cancel\.Focus\(\)/);
  assert.match(confirm, /SaveSystem\.TryDiscardDisplayed\(saved\)/);
  assert.match(confirm, /Ui\.MarkBack\(cancel, Cancel\)/);
  assert.match(view, /discard\.clicked \+= \(\) => ShowHomeDialog\(discard, saved\)/);
  assert.doesNotMatch(view, /SaveSystem\.Delete\(/);
  assert.match(view, /bool back = keyboard != null && keyboard\.escapeKey\.wasPressedThisFrame/);
  assert.match(view, /if \(pad\.buttonEast\.wasPressedThisFrame\)\s*\{\s*_gamepadActive = true;\s*back = true;/);
  assert.match(view, /if \(back && !GamepadTextEntry\.TryExit\(Root\)\)/);
  assert.match(view, /else if \(_homeDialogOpen\)\s*\{\s*if \(_overlay.Q\("nickname-dialog"\) == null\) CloseHomeDialog\(true\);/);
  for (const key of ["discard_title", "discard_note", "discard_failed", "cancel"])
    for (const lang of [ru, en]) assert.ok(translated(lang, "menu.home." + key));
});

test("personal menu stories cover each five-level milestone in both languages", () => {
    for (const lang of [ru, en]) {
        for (let level = 5; level <= 50; level += 5)
            for (const suffix of ["", ".short", ".body"])
                assert.ok(translated(lang, "menu.reward." + level + suffix));
    }
    assert.ok(view.includes("_newsOwner.menuNewsSeen |= mask"));
    assert.ok(view.includes("if (Profiles.Active.needsNickname && !Profiles.ReadFailed) ChooseNickname()"));
});

test("living sky is driven by menu time and respects reduced motion", () => {
  const sky = get("Assets/CityHighways/Presentation/MenuBackground.cs");
  assert.equal((sky.match(/SkyEvent\(_time[^;]*Ui\.ReducedMotion\)/g) || []).length, 2);
  assert.match(sky, /DrawSkyEvents\(r.width, horizon, night, parallax\)/);
});

test("training, rules and online share a header and keep scrollable content", () => {
  const page = name => get("Assets/CityHighways/Presentation/" + name + ".cs");
  const tutorial = page("MainMenuView.Tutorial"), rules = page("MenuRulesPage"), net = page("MenuOnlinePage");
  for (const source of [tutorial, rules, net]) assert.match(source, /MenuSectionHeader\.Build/);
  assert.match(tutorial, /menu\.tutorial\.progress/);
  for (const element of ["head", "item", "row"]) assert.ok(rules.includes("GamepadSelectable.Attach(" + element + ","));
  assert.match(rules, /_navScroll\.ScrollTo\(targetItem\)/);
  assert.match(rules, /if \(!_lockedMode\.HasValue\) Root\.Add\(_modeTabs\)/);
  assert.match(net, /online-connect-scroll/);
  assert.match(net, /online-lobby-scroll/);
  assert.match(net, /if \(address\.Length == 0\)[\s\S]*return;[\s\S]*TcpTransport\.Connect\(address\)/);
});

test("recovery requires a preview, confirmation and localized feedback", () => {
  assert.match(home, /saved == null && SaveSystem\.HasBackup/);
  assert.ok(view.includes("recover || (discard && SaveSystem.HasBackup) ? SaveSystem.PreviewRecovery() : null"));
  assert.match(view, /confirm\.SetEnabled\(recovery != null\)/);
  assert.match(view, /confirm\.clicked[\s\S]*SaveSystem\.TryRecover\(recovery\)/);
  for (const key of ["home.restore", "home.restore_title", "home.restore_note", "home.restore_failed",
      "online.address_required", "tutorial.progress", "rules.clear_search"])
    for (const lang of [ru, en]) assert.ok(translated(lang, "menu." + key));
});

test("live sky uses a continuous light level and keeps the skyline anchored", () => {
  const sky = get("Assets/CityHighways/Presentation/MenuBackground.cs");
  assert.match(sky, /_light\.Advance\(Mode, CycleHour\(_time\), dt, Ui\.ReducedMotion\)/);
  assert.match(sky, /_from = Night;/);
  assert.match(sky, /DiscPosition\(false, night, Ui\.ReducedMotion\)/);
  assert.match(sky, /DiscPosition\(true, night, Ui\.ReducedMotion\)/);
  assert.match(sky, /Ui\.ReducedMotion \? 0f : Sway/);
  assert.match(sky, /_mesh\.SetLean\(horizon, lean\);[\s\S]*AddBuilding\(b,[\s\S]*_mesh\.SetLean\(0f, 0f\)/);
  assert.match(view, /highway\.Darkness = background\.Darkness/);
});

test("setup returns from mode rules, campaign and clubs use the same header", () => {
  const campaign = get("Assets/CityHighways/Presentation/MainMenuView.Campaign.cs");
  const clubs = get("Assets/CityHighways/Presentation/MenuClubPage.cs");
  assert.match(view, /OpenRules\(_modePicker.Selected, Page.NewGame\)/);
  assert.match(campaign, /PageTitle\(CampaignText.Title, .*MenuIcon.Glyph.Flag\)/);
  assert.match(campaign, /preview\.ApplyCampaign/);
  assert.match(campaign, /campaign-medals/);
  assert.match(clubs, /MenuSectionHeader.Build/);
  assert.match(clubs, /GamepadSelectable.Attach\(cell, ChooseLogo/);
  assert.match(clubs, /AddMenuViewport\(Root, "clubs-scroll"\)/);
  for (const lang of [ru, en]) {
    assert.ok(translated(lang, "menu.new_game.seats_summary"));
    assert.ok(translated(lang, "menu.clubs.clear"));
  }
});

test("return navigation targets the original control across rebuilt pages", () => {
  const tutorial = get("Assets/CityHighways/Presentation/MainMenuView.Tutorial.cs");
  assert.match(view, /RestoreMenuFocus\(previous, page\)/);
  assert.match(view, /revision != _navigationRevision/);
  assert.match(view, /UiGamepadFocus\.IsEligible\(target, Root\)/);
  assert.match(view, /target\.GetFirstAncestorOfType<ScrollView>\(\)\?\.ScrollTo\(target\)/);
  for (const id of ["home-new-game", "home-tutorial", "new-game-rules", "new-game-campaign"]) {
    assert.ok(view.includes('name = "' + id + '"'));
    assert.ok(view.includes('Root.Q("' + id + '")'));
  }
  assert.ok(tutorial.includes('Link("tutorial-rules-" + mode'));
  assert.ok(tutorial.includes("button.name = name;"));
  assert.match(view, /Root\.Q\("tutorial-rules-" \+ _tutorialRulesMode\.Value\)/);
});

test("profile tab offsets are isolated and old callbacks cannot cross profiles", () => {
  const profile = get("Assets/CityHighways/Presentation/MenuProfilePage.cs");
  assert.match(profile, /_tabOffsets\[_tab\] = _scroll\.scrollOffset\.y/);
  assert.match(profile, /_tabOffsets\.TryGetValue\(section/);
  assert.match(profile, /revision != _scrollRevision/);
  assert.match(profile, /if \(_shownProfile != profile\)[^}]*_tabOffsets\.Clear\(\)/);
});

test("new game uses the active Magnate configuration and both localized start variants", () => {
  assert.match(view, /_setup\.CreateMagnateConfig\(\)/);
  assert.match(view, /magnateRules\.Rounds \+ \(magnateRules\.OpeningBuildRound \? 1 : 0\)/);
  for (const entries of [ru, en])
    for (const key of ["total_rounds", "magnate_mode_help", "magnate_direct_help"])
      assert.match(translated(entries, "menu.new_game." + key), /\{0\}/);
});
