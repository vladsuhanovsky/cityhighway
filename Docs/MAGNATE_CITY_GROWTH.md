# Magnate 2.0 — visual district development v1

The approved economy preview changes demand after 3 and 6 deliveries to a
district. Existing hub upgrades already rebuild the hub complex with warehouses,
cranes and additional facilities. This package deliberately introduces no new
economy rules, construction commands, vehicle types or player decisions.

## Visual contract

Only the opt-in Magnate 2.0 practice preview enables district growth. Stable
model demand level 0/1/2 is shown with no badge / one / two upward chevrons
near a representative non-hub node (closest to district centroid; ordinal ID
tie break), on both the main map and minimap. Gold/cream and shape encoding
do not rely on distinguishing traffic colors. The preview-only map layer
"District growth" defaults on (inverse bit 256); it hides badges, not buildings.
The model's existing hover tooltip explains the actual demand level and weight.
Visible growth is deferred until the previous round movement animation finishes;
restored games and recreated 3D scenes derive it from their existing state.

## Geometry

Reuse the collision-checked CityPlanner building layout and district mesh.
Record the vertex range of eligible ordinary procedural residential, commercial
and industrial buildings during existing batching, before adding the foundation.
Select up to 32 eligible buildings per district in deterministic planner order.
Authored/replacement prefab buildings, landmarks, stations, hubs, trees, ground,
water, props and road geometry are untouched. No extra mesh/renderers, no new
placement, no horizontal expansion. Height scales 1 / 1.22 / 1.45 relative to
the building's original individual ground base. Original selected vertices and
normals are captured lazily on first growth; each subsequent level is computed
from those originals, not from already-grown geometry. Inverse vertical normal
scaling and bounds recalculation keep lighting/culling valid. Unselected
vertices, UVs and indices stay unchanged. No mesh arrays are accessed for
unchanged levels; growth batches are cleared on scene dispose.

This is a restrained visual prototype (vertical scaling of selected geometry,
not adding independently modeled floors or new blocks). No extra save fields,
no gameplay RNG use, no changes to Classic or ordinary Magnate. Existing hub
level models remain as before. If no eligible procedural building is available,
the badge still represents the actual demand, except a district with no non-hub
location has no anchor. The current style stretches building textures vertically;
visual review may motivate true additional floor geometry later.

## Verification

17 Edit Mode cases: five height scale values, eight eligibility cases, preservation
of footprint/foundation/non-selected vertices/normals, mesh topology and UVs,
work cap, direct resume versus incremental growth. One Play Mode generated-city
smoke test checks actual district mesh reuse, height, preserved horizontal
coordinates, reversal and unchanged model fingerprint. CI pending. No new
visual captures or measured runtime cost yet.

Manual check on preview: deliver three and six cargoes to one district (growth
applies at the next round), inspect badges at each level, main map and minimap,
2D/3D, high/low graphics, day/night, Deck zoom, compare building silhouettes
and roads near rivers/hubs, save/exit/relaunch at level 2, toggle 3D and the
badge layer. Check whether taller structures obscure labels or neighboring
buildings; record actual frame-time and memory impact before enabling in normal
play. New buildings or architectural remodeling need separate placement and
navigation validation, and are not implemented here.

PR #312 exact corrected head ce7041b3ca96e689141b784341bb3ec592a057b1:
all five applicable CI workflows passed; both experiment matrices skipped.
Manual preview save/reopen is still pending. No merge performed.
