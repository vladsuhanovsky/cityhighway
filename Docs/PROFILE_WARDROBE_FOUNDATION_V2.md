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
