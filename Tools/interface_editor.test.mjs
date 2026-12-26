import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";

const get = path => readFileSync(new URL("../" + path, import.meta.url), "utf8");
const names = {
  theme: "Assets/CityHighways/Presentation/InterfaceTheme.cs",
  themeMeta: "Assets/CityHighways/Presentation/InterfaceTheme.cs.meta",
  themeAsset: "Assets/CityHighways/Resources/CityHighways/UI/InterfaceTheme.asset",
  layout: "Assets/CityHighways/Presentation/InterfaceLayout.cs",
  editor: "Assets/CityHighways/Editor/InterfaceEditorWindow.cs",
  main: "Assets/CityHighways/Presentation/MainMenuView.cs",
  ui: "Assets/CityHighways/Presentation/Ui.cs",
  online: "Assets/CityHighways/Presentation/MenuOnlinePage.cs",
  rules: "Assets/CityHighways/Presentation/MenuRulesPage.cs",
  settings: "Assets/CityHighways/Presentation/MenuSettingsPage.cs",
  stats: "Assets/CityHighways/Presentation/MenuStatsPage.cs",
  profile: "Assets/CityHighways/Presentation/MenuProfilePage.cs",
  hud: "Assets/CityHighways/Presentation/GameView.cs",
  tests: "Assets/CityHighways/Tests/InterfaceThemeTests.cs"
};
const s = Object.fromEntries(Object.entries(names).map(([key, path]) => [key, get(path)]));

test("Interface Editor is available as a real Unity EditorWindow", () => {
  assert.match(s.editor, /public sealed class InterfaceEditorWindow : EditorWindow/);
  assert.match(s.editor, /\[MenuItem\("City Highways\/UI\/Interface Editor"\)\]/);
  assert.match(s.editor, /GetWindow<InterfaceEditorWindow>/);
  assert.match(s.editor, /EditorGUILayout\.BeginScrollView/);
});

test("editor offers all eight meaningful style sections", () => {
  for (const section of ["Theme", "Main Menu", "New Game", "Online",
      "Rules", "Settings", "Stats & Profile", "Game HUD"]) {
    assert.ok(s.editor.includes('"' + section + '"'), section);
  }
  assert.match(s.editor, /GUILayout\.Toolbar\(_tab, Tabs\)/);
});

test("edits are serialized through Unity SerializedObject with undo support", () => {
  assert.match(s.editor, /new SerializedObject\(target\)/);
  assert.match(s.editor, /serialized\.FindProperty\(name\)/);
  assert.match(s.editor, /EditorGUILayout\.PropertyField\(property, true\)/);
  assert.match(s.editor, /serialized\.ApplyModifiedProperties\(\)/);
  assert.match(s.editor, /AssetDatabase\.SaveAssets\(\)/);
});

test("editor reuses shipped MainMenuStyle, never creates conflicting menu assets", () => {
  assert.match(s.editor, /MainMenuStyleEditorMenu\.AssetPath/);
  assert.match(s.editor, /_tab == 1 \? \(Object\)_mainMenu : _theme/);
  assert.match(s.editor, /Selection\.activeObject = _tab == 1/);
});

test("editor has schematic visual preview rather than claiming exact game rendering", () => {
  assert.match(s.editor, /SCHEMATIC STYLE PREVIEW/);
  assert.match(s.editor, /EditorGUI\.DrawRect/);
  assert.match(s.editor, /not a UXML\/UI Builder scene preview/);
  assert.match(s.editor, /_theme\.panel/);
  assert.match(s.editor, /_mainMenu\.buttonWidth/);
});

test("global theme Resources asset exists and its script reference GUID matches", () => {
  assert.match(s.theme, /\[CreateAssetMenu\(/);
  assert.match(s.theme, /Resources\.Load<InterfaceTheme>\(ResourcePath\)/);
  assert.match(s.theme, /CityHighways\/UI\/InterfaceTheme/);
  const guid = s.themeMeta.match(/guid: ([0-9a-f]{32})/)?.[1];
  assert.ok(guid, "missing C# meta GUID");
  assert.ok(s.themeAsset.includes("guid: " + guid + ", type: 3"));
});

test("every editable theme field is persisted in the real YAML asset", () => {
  const fields = [...s.theme.matchAll(/public (?:float|Color) (\w+) =/g)].map(x => x[1]);
  assert.ok(fields.length >= 30, "the theme should cover multiple screens");
  for (const name of fields) {
    assert.match(s.themeAsset, new RegExp("^  " + name + ":", "m"), name);
    assert.match(s.editor, new RegExp("\\b" + name + "\\b"), name);
  }
});

test("theme drives shared palette of menus and HUD", () => {
  assert.match(s.ui, /static InterfaceTheme Style => InterfaceTheme\.Current/);
  for (const [property, field] of [["Panel", "panel"], ["Text", "text"],
      ["Accent", "accent"], ["Gold", "gold"], ["Success", "success"],
      ["PanelLight", "panelLight"], ["TextDim", "textDim"]]) {
    assert.match(s.ui, new RegExp("public static Color " + property +
      " => Style != null \\? Style\\." + field));
  }
});

test("existing palette defaults remain available without the theme asset", () => {
  assert.match(s.ui, /Style\.panel : Hex\(0x2C3E50\)/);
  assert.match(s.ui, /Style\.text : Hex\(0xECF0F1\)/);
  assert.match(s.ui, /Style\.accent : Hex\(0xE74C3C\)/);
});

test("shared UI helper uses configurable buttons, cards and section gap", () => {
  assert.match(s.ui, /button\.style\.minHeight = InterfaceLayout\.CommonButtonHeight/);
  assert.match(s.ui, /Radius\(button, InterfaceLayout\.CommonButtonRadius\)/);
  assert.match(s.ui, /Radius\(e, InterfaceLayout\.CardRadius\)/);
  assert.match(s.ui, /label\.style\.marginBottom = InterfaceLayout\.SectionGap/);
});

test("layout clamps edited sizes and rejects NaN/Infinity", () => {
  assert.match(s.layout, /public static float Resolve\(float\? value, float fallback, float min, float max\)/);
  assert.match(s.layout, /float\.IsNaN\(value\.Value\)/);
  assert.match(s.layout, /float\.IsInfinity\(value\.Value\)/);
  assert.match(s.tests, /RangeLimiterRejectsNonFiniteValues/);
});

test("New Game screen responds to card and help widths", () => {
  assert.match(s.main, /characterHint\.style\.maxWidth = InterfaceLayout\.NewGameHelpMaxWidth/);
  assert.match(s.main, /gameCard\.style\.width = InterfaceLayout\.NewGameOptionsCardWidth/);
});

test("Online screen responds to input width and input height", () => {
  assert.match(s.online, /_nameField\.style\.width = InterfaceLayout\.OnlineNameFieldWidth/);
  assert.match(s.online, /input\.style\.minHeight = InterfaceLayout\.OnlineInputMinHeight/);
});

test("Rules screen responds to sidebar, search and reader viewport sizes", () => {
  assert.match(s.rules, /_nav\.style\.width = InterfaceLayout\.RulesNavigationWidth/);
  assert.match(s.rules, /searchBox\.style\.width = InterfaceLayout\.RulesSearchWidth/);
  assert.match(s.rules, /_reader\.style\.height = InterfaceLayout\.RulesContentHeight/);
  assert.match(s.rules, /_navScroll\.style\.height = InterfaceLayout\.RulesContentHeight/);
  assert.match(s.rules, /_reader\.Add\(_content\)[\s\S]*?_reader\.Add\(_navigation\)/);
});

test("Settings screen responds to sidebar and preview width", () => {
  const sidebar = s.settings.match(/(\w+)\.style\.width\s*=\s*InterfaceLayout\.SettingsNavigationWidth\s*;/);
  assert.ok(sidebar, "The settings sidebar must use the theme width");
  const container = sidebar[1];
  assert.ok(s.settings.includes(container + ".Add(_nav)"), "The themed container must own the category list");
  assert.ok(s.settings.includes("body.Add(" + container + ")"), "The sidebar must be attached to the settings body");
  assert.match(s.settings, /previewCard\.style\.width = InterfaceLayout\.SettingsPreviewWidth/);
});

test("statistics and profile screens use their own layout controls", () => {
  assert.match(s.stats, /scroll\.style\.height = InterfaceLayout\.StatsHistoryHeight/);
  assert.match(s.stats, /characters\.style\.width = InterfaceLayout\.StatsCharactersWidth/);
  assert.match(s.profile, /ContentHeight => InterfaceLayout\.ProfileContentHeight/);
  assert.match(s.profile, /left\.style\.width = InterfaceLayout\.ProfileSidebarWidth/);
});

test("classic game HUD uses adjustable bars, drawer and player panel", () => {
  assert.match(s.hud, /TopBarHeight => InterfaceLayout\.HudTopBarHeight/);
  assert.match(s.hud, /BottomBarHeight => InterfaceLayout\.HudBottomBarHeight/);
  assert.match(s.hud, /DrawerWidth => InterfaceLayout\.HudDrawerWidth/);
  assert.match(s.hud, /PlayersPanelWidth => InterfaceLayout\.HudPlayersPanelWidth/);
});

test("theme editing never replaces localized menu actions or their callbacks", () => {
  assert.match(s.main, /OpenNewGameWithDeparture/);
  assert.match(s.main, /AddSubAction\(startGroup, "menu\.home\.quick_start", StartGame\)/);
  assert.match(s.main, /AddSubAction\(learnGroup, "menu\.home\.rules"/);
  assert.match(s.main, /AddSubAction\(onlineGroup, "menu\.home\.clubs"/);
});

test("menu editor remains independent from gameplay rules and server deployments", () => {
  assert.doesNotMatch(s.theme, /CityHighways\.Core|Supabase|NetSession|Steam/);
  assert.doesNotMatch(s.editor, /NetSession|GameCommand|Supabase|HTTP/);
});

test("screens do not need custom inspector scripts to take theme edits", () => {
  for (const key of ["main", "online", "rules", "settings", "stats", "profile", "hud"])
    assert.ok(s[key].includes("InterfaceLayout."), key);
});


test("profile has five primary routes and retains wallet, style, account management and canonical statistics", () => {
  const tabs = [...s.profile.matchAll(/AddTab\(tabs, Tab\.(\w+),/g)].map(m => m[1]);
  assert.deepEqual(tabs, ["Overview", "Wardrobe", "Collection", "Achievements", "Mastery"]);
  assert.match(s.profile, /_walletButton = Btn\("", \(\) => Navigate\(Tab\.Wallet\)/);
  assert.match(s.profile, /case Tab\.Wallet: AddOverviewReturn\(\); WalletTab\(profile\)/);
  assert.match(s.profile, /case Tab\.Style: AddOverviewReturn\(\); StyleTab\(profile\)/);
  assert.match(s.profile, /case Tab\.Collection: ContainersTab\(profile\)/);
  assert.match(s.profile, /NicknameEditor\(identity, profile\);/);
  assert.match(s.profile, /Profiles\.SetNickname\(profile, field.value, _setup\)/);
  assert.match(s.profile, /"profile\.v2\.full_stats"\), _showStats/);
  assert.doesNotMatch(s.profile, /void StatsTab\(|StatsLog\.LoadAll\(/);
  assert.match(s.profile, /_lastResult = null;/);
});

test("profile and statistics shrink scroll areas before clipping navigation", () => {
  assert.match(s.profile, /tabs\.style\.flexWrap = Wrap\.Wrap/);
  assert.match(s.profile, /_scroll\.style\.minHeight = 0f/);
  assert.match(s.profile, /_scroll\.style\.flexShrink = 1f/);
  assert.match(s.profile, /search\.style\.maxWidth = Length\.Percent\(100f\)/);
  assert.match(s.stats, /scroll\.style\.minHeight = 0f/);
  assert.match(s.stats, /scroll\.style\.flexShrink = 1f/);
});

test("history details support submit, back, focus return and independent table scrolling", () => {
  assert.match(s.stats, /GamepadSelectable\.Attach\(row, Inspect/);
  assert.match(s.stats, /Ui\.MarkBack\(close, CloseSummary\)/);
  assert.match(s.stats, /_historyFocus\?\.Focus\(\)/);
  assert.match(s.stats, /window\.Add\(head\)[\s\S]*window\.Add\(details\)/);
  assert.match(s.stats, /columns\.Add\(table\);\s*details\.Add\(columns\)/);
  for (const control of ["_header", "_tabs", "_history"]) {
    assert.ok(s.stats.includes(control + ".SetEnabled(false)"));
    assert.ok(s.stats.includes(control + ".SetEnabled(true)"));
  }
});

test("turn controls wrap and Magnate popups stay scrollable after resize", () => {
  const panel = get("Assets/CityHighways/Presentation/Magnate/MagnateView.Panel.cs");
  const actions = s.hud.slice(s.hud.indexOf("var actionsRow ="), s.hud.indexOf("_contractsSheet = Sheet("));
  assert.match(actions, /firstRow\.style\.flexWrap = Wrap\.Wrap/);
  assert.match(actions, /secondRow\.style\.flexWrap = Wrap\.Wrap/);
  assert.match(actions, /button\.style\.whiteSpace = WhiteSpace\.Normal/);
  assert.match(panel, /GeometryChangedEvent[\s\S]*Execute\(PositionOpenPopup\)/);
  assert.match(panel, /_popupHead\.style\.flexShrink = 0f/);
  assert.match(panel, /scroll\.style\.minHeight = 0f/);
  const rightPanel = panel.slice(panel.indexOf("static bool RightPanel"), panel.indexOf("void PlaceCoach"));
  for (const kind of ["cargo", "cargoDetail", "contracts", "players", "menu", "log"])
    assert.ok(rightPanel.includes('kind == "' + kind + '"'), kind);
  const position = panel.slice(panel.indexOf("void PositionOpenPopup()"), panel.indexOf("VisualElement Pad("));
  assert.match(position, /if \(RightPanel\(_popupKind\)\)[\s\S]*PlaceCoach\(true\)[\s\S]*_popup\.style\.maxHeight = PopupHeightLimit\(height, underLayers \+ 14f/);
  assert.match(position, /PlaceCoach\(false\)[\s\S]*_popup\.style\.maxHeight = PopupHeightLimit\(height, 16f/);
  assert.match(panel, /_cargoListOffset = _popupScroll\.scrollOffset/);
});

test("profile, settings and stats use the same section header", () => {
  for (const page of [s.settings, s.profile, s.stats])
    assert.match(page, /MenuSectionHeader\.Build\(backButton,/);
  assert.match(s.profile, /_title\.tooltip = _title\.text/);
});

test("settings presets accept submit and category focus scrolls into view", () => {
  assert.match(s.settings, /GamepadSelectable\.Attach\(card, ApplyPreset\)/);
  assert.match(s.settings, /_navigation\.ScrollTo\(item\)/);
  assert.match(s.settings, /_scrollPositions\[_category\] = _content\.scrollOffset/);
});

test("player selection can reach all archived results", () => {
  assert.doesNotMatch(s.stats, /_humans\.Take\(8\)/);
  assert.match(s.stats, /Show\(start \+ PlayersPerPage\)/);
  assert.match(s.stats, /Show\(start - PlayersPerPage\)/);
});
