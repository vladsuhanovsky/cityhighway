# Profile wardrobe foundation V2

This iteration prepares existing profile data and render consumers for modular Scenario art. It is independent of the still-unverified clothing crossing audit (#187), based on merged main #186. No experimental GLB is registered as a purchasable item.

## Data contract and migration

The original seven serialized slot keys and order remain unchanged: body, hair, hat, top, bottom, shoes, accessory. Append five optional keys: beard, moustache, glasses, gloves, outer. Missing keys mean unequipped. Existing semicolon-separated slot=id saves do not require a format migration, old IDs stay valid, and optional new slots never inherit the legacy accessory default. Outfit.Parse accepts known slots and real matching catalog IDs only; Outfit.With ignores unknown keys; Profiles.Wear rejects unknown slots, wrong-slot IDs and unknown items before saving, retaining existing ownership and gender checks. The original five required categories stay required. Bot looks retain the existing selection order; empty extension slots are skipped before any random draws.

The current catalog.json and its prices, ownership, unlocks, PNG art and item IDs are unchanged. Existing ProfileAppearance / ProfileAvatarRig consumers already iterate CharacterCatalog.Slots, so they can handle the extension when real catalog items and validated visual bindings exist. A missing visible binding still falls back through the established preview mechanism rather than installing incomplete art.

## UI and render compatibility

The live shop displays extended tabs only when the catalog contains a compatible item for the displayed gender. Switching gender resets an unavailable tab to body. English and Russian labels are supplied. Existing legacy 2D layer order is preserved; missing extension layers are inserted at deterministic anchors, with outerwear above top and bottom, gloves before accessory, and facial items before hat. The compatibility socket APIs map face items to Head, outerwear to Chest and gloves to Hand. These are legacy 2D/placeholder anchors, not a bilateral hand skinning solution. Production gloves still need two fitted skinned meshes and shared bones.

## Scenario source preflight

The source IDs (MH02, B01-v2, ST01, RW01, etc.) are not catalog IDs. ProfileScenarioIntake.CatalogSlot maps all 11 source kinds to the 12-slot catalog (accessory is legacy and has no separate Scenario source yet). Headwear -> hat; footwear -> shoes; outer -> outer. TryCheckCatalogMapping checks existing catalog ID, source gender, body gender and matching slot. Gender-specific sources must be assigned to gender-specific catalog items. Universal sources still require physical fit per body.

In City Highways > Profile > Scenario V2 Intake choose a source and base avatar, enter an existing catalog ID and click Check source / catalog compatibility. This is read-only structural validation: it neither saves a mapping nor approves visual fit, enables an item, assigns a price, or transfers ownership. TryCheckCatalogCandidate permits tests/authoring preflight with candidate metadata; it never registers it.

## Release gates

1. Review the actual corrected Humanoid motions in Unity and obtain deformation/crossing diagnostics for both bodies.
2. Finish garment and head accessory fit and independent variants, including paired gloves, body coverage, hair/helmet behavior and materials; do not activate unreviewed sources.
3. Add approved catalog entries and appropriate 2D fallback art; create explicit per-gender bindings outside the shared skeleton and validate coverage rules.
4. Verify outfit round-trip, purchase/ownership, cloud profile, fallback, complete catalog bindings and profile preview; then reuse approved visuals for the city walker.
5. Measure geometry/animation costs before LOD decisions.

CI additions cover optional slots, legacy defaults/serialization, layer order, legacy anchors, invalid wear operations, and source mapping. They do not prove actual new-item round-trip against published catalog data, actual binary import, real animation quality, or garment fit. No new GLB, production prefab or asset-store data added.

## Live wardrobe UI iteration

The existing Profile > Wardrobe tab now groups available slots into Appearance, Headwear, Clothing and Accessories. Empty extension slots remain hidden. Filters show All, Owned (including free catalog items), Affordable (unowned and within current wallet), or Not owned. Empty result text and equipped/trying/owned/unowned labels are provided. The existing try-on and drag/drop workflows remain. Comparison toggles the preview between the committed outfit and the pending outfit without changing either; the change count and apply action continue to refer to the pending outfit. Rotation, zoom and reset buttons use the existing 3D preview camera; they are disabled when 2D fallback is active. New labels have Russian and English entries.

ProfileWardrobePolicy validates the complete outfit against catalog, gender, ownership and current wallet before applying. Missing items are charged once with existing clothing wallet history records; the full outfit is applied in memory and the UI invokes existing Profiles.Save once. This prevents partial purchases on rejected preflight, not a distributed transaction or guarantee of disk/cloud persistence. Existing individual purchases remain unchanged. Gender switching remains explicit. No economy price, ownership schema, profile save format, Scenario model or production asset changes. Existing 3D fallback rules remain; this is not yet a production Scenario-powered 3D wardrobe.

Added 11 unit test cases for grouping, filtering, total affordability, ownership, idempotent application and gender rejection. Actual UI layout, preview behavior and existing art need manual Unity verification.

## Scenario V2 catalog binding plan

Open City Highways > Profile > Scenario V2 Catalog Binding Plan. Add a row, choose the body, the Scenario source ID and a compatible existing catalog item. The dropdown restricts choices to matching source slot and gender; sources and targets must be unique within each body. A gender-neutral source may be mapped separately for both bodies. The editor does not assume that two items with the same slot look alike. A source may represent several eventual fitted color/shape variants, but the draft deliberately disallows reusing one source for multiple items on the same body until a separate reviewed variant contract exists.

Save local plan stores a structurally valid draft in EditorPrefs; incomplete drafts are allowed. Reload saved plan discards unsaved edits. Copy plan and missing-ID report copies draft JSON and diagnostics. Missing counts include all compatible catalog IDs, not just selected or purchased items. The current catalog contains 29 items per body (3 body, 4 hair, 5 top, 4 bottom, 4 shoes, 4 hat, 5 accessory); no published entries yet exist for the five additional slots. The draft begins empty. It is not a production binding table, fit approval, skin-tone mapping, catalog registration, or authorization to substitute an unrelated item. Catalog prices and ownership remain unchanged.

The same window accepts an existing ProfileAvatarRig prefab for a separate, read-only structural audit. It reports missing catalog visual IDs and the optional Humanoid contract result. Even a complete draft plus a valid prefab is not proof of source provenance or visual fit. Actual per-item variant roots, matching bones, materials, coverage, LODs, animation and visual review remain necessary before using a new prefab in the normal profile. Existing fallback remains unchanged.

Ten new NUnit cases cover empty plans, per-body mappings, JSON round-trip, duplicate source/target rejection, incompatible gender/slot/unknown IDs, and missing rows. Test fixtures use existing catalog IDs as structural examples only; they do not approve those source-to-item substitutions.

## Unity metadata CI preflight

Before either Unity test workflow launches Unity, run `python3 Tools/unity_meta_audit.py --self-test` and `python3 Tools/unity_meta_audit.py`. The latter checks all Git-tracked .meta files under Assets for exactly one top-level 32-hex GUID and case-insensitive duplicates. Unreadable tracked files also fail the check. Ignored local licensed art is not scanned. This catches the malformed GUID class of import failure observed in PR #195 without consuming a Unity license. It does not validate all YAML, missing .meta companions, file references, or successful Unity imports. Six Python unit tests cover valid, malformed, missing, duplicate and nested-reference cases.

## Review the selected catalog outfit on the expanded local bank

Save an explicit draft in City Highways > Profile > Scenario V2 Catalog Binding Plan. With the existing HeadVariants archive installed, enter Play Mode, choose an outfit in Profile > Wardrobe, activate Scenario V2 and click **Preview catalog mapping**. This projects the current appearance snapshot (including try-on if active), not necessarily the owned outfit. Every equipped catalog ID, including hidden ones, must have an explicit structurally valid mapping for the chosen body; no default source, skin tone or item substitution is inferred. A partial mapping plan can be used if it covers the complete selected outfit. Any invalid draft, missing required item or unmapped item is reported before changing selection. Source B01-v2 maps to the fitted B01 node; other head variants use exact source IDs. RW01 refers to the extracted vest shell, not the original full outfit. The fitted helmet/hair and vest/jacket visibility rules must match the catalog snapshot; otherwise the preview is rejected rather than hiding or adding items silently. An existing accessory cannot be implicitly relabeled as the glasses slot.

The preview changes only the disposable local bank renderer visibility/tint, with original tint for mapped items. In mapped mode the free-selection controls are hidden; **Return to local selection** restores the previous local wear, tint and variant choices without touching EditorPrefs, the wallet, inventory, profile saves or purchase state. Existing actual outfit changes exit the local demo. A valid structural projection is not a visual equivalence or approval: for example a T-shirt and RW02 jacket share a slot but need not look alike. The tests use deliberately explicit structural fixture mappings only. Production catalog currently remains unchanged; no new paid/free items, prices, PNG fallbacks or approved prefab bindings were added. Actual Unity import, visible fit and motion quality remain required. The bank does not provide every existing catalog variant; complete production rig coverage remains unresolved.

15 NUnit cases cover source aliases, compatibility, explicit mapped outfits for both bodies, missing mappings, accessory rejection, invalid plans and visibility parity. No new archive or Scenario generation.

## Catalog release coverage audit

In City Highways > Profile > Scenario V2 Catalog Binding Plan, choose Audit catalog coverage. The read-only audit distinguishes existing catalog IDs, structurally compatible fitted-source IDs, valid explicit draft mappings, and sources without a catalog candidate. Per body and slot, maximum matching uses the existing compatibility checks and one-source-per-item contract, not the number of compatible pairs. Remaining capacity respects the existing valid draft; invalid drafts contribute no mapped rows. The default outfit projection reports its exact blockers using the same rules as the local preview. The item candidate list is optional; Copy catalog coverage JSON copies the report, and is disabled after draft edits until a new audit. No mappings are inferred or saved by the audit.

Current inventory snapshot: 29 existing items per body; structural capacity 9 per body (body 1/3, hair 4/4, hat 1/4, top 1/5, bottom 1/4, shoes 1/4, accessory 0/5). Minimum structural gap 20 per body, 40 total. Capacity is only an upper bound: a source jacket can be structurally compatible with a T-shirt but is not a visual substitute. Existing accessory IDs cannot be silently reclassified as glasses. The new beard/moustache/outer/gloves/glasses sources need explicit reviewed catalog entries and fallbacks; old items require equivalent fitted visuals or a separately approved migration plan. No item IDs, prices, ownership, assets or saves changed. Seven NUnit cases check the current catalog snapshot (update intentional count expectations when the catalog changes), unmatched extended slots, remaining capacity, invalid draft rejection and default outfit structural projection. Actual licensed model presence, fit, texture appearance, animation and visual equivalence are outside this audit.

Next release gate: inspect both local expanded models in Unity, review each intended catalog/source pairing, check Idle/Walk and clothing intersections, and capture city performance. Only publish reviewed entries with explicit 2D fallback, ownership and migration behavior; do not mark the entire catalog as covered from this structural report.
