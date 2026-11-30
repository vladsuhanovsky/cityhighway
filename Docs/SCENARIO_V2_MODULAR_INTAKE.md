# Scenario V2 — modular wardrobe intake

Status: first technical integration, local editor trial only. Existing V4–V13 trials, profile storage, catalog IDs, ownership and production preview are unchanged. No vendor or generated binaries are committed.

## Asset sources and import

The [Scenario intake manifest](../Assets/CityHighways/Presentation/ProfileScenarioIntake.cs) lists two approved bodies (M03-3 and F01-B3 v2), ten hairstyles, four beards, two moustaches and seven Road Worker modules. These are intake IDs, not live wardrobe item IDs.

1. Open City Highways > Profile > Scenario V2 Intake. Select each required source and use **Open source in Scenario**.
2. Download accessories as GLB. For the two rigged bodies download/export as FBX with one armature, skinning, materials and bone hierarchy preserved. If the Scenario FBX export does not preserve the rig, export the original rigged GLB from Blender with Add Leaf Bones disabled. Do not use the separately generated female Idle as the canonical base (it has a different skeleton).
3. Use **Choose downloaded GLB/FBX** to copy each file into `Assets/CityHighwaysLicensedArt/ScenarioV2/Source/`. The tool refuses overwrite. glTFast 6.15.0 is already installed. Any external FBX textures must also be copied into the ignored local art tree; inspect URP materials and orientation.
4. For each base FBX choose **Configure FBX Humanoid**, then inspect Rig > Configure. Verify Avatar validity, T-pose, required bones and finger mapping. **Audit base Avatar and finger mapping** inspects an isolated clone and reports mapped human bones and mapped fingers (30 possible), not raw joint count. The male rig had 66 bones and the corrected female rig 67 in Scenario metadata; identical hierarchy is not established.
5. Acquire [Human Basic Motions FREE](https://marketplace.unity.com/packages/3d/animations/human-basic-motions-free-154271) under your Unity account. Review the license and import into a separate local Unity project first; move the needed animations and their dependencies using Unity with preserved .meta GUIDs into the ignored local art directory in City Highways. Do not commit the Asset Store package or dependencies into the public repo. Configure Humanoid on the source animation FBXs as appropriate. Set Loop Time and bake root translation/rotation into pose as required for in-place locomotion; verify each clip in Inspector and visually. Assign Idle, Walk, Run in the intake window. Generic or legacy clips, non-looping clips and clips outside the ignored local art directory are rejected.
6. Select a base and click **Create local socket trial prefab**. The generated unique prefab and Animator Controller live under the ignored `ScenarioV2/Trials/` directory. The controller's Speed parameter blends idle (0), walk (1), and run (2), with root motion and animation events disabled. Open in Prefab Mode or instantiate in a disposable local scene. This is a separate trial, not the live profile.

## Fitting rules

- Hair, beard, moustache, hardhat and glasses have separate sockets under the mapped Head. Select an imported compatible rigid item, enable **Add selected rigid item (inactive)**, and create a trial. The object starts inactive because generated dimensions, orientation and inner contours are not calibrated. Fit scale/rotation/position in Prefab Mode before enabling. Long hair and facial expression movement may require skinning; helmet needs fitted hair variants or a hiding rule.
- Jacket, vest, trousers and gloves need separate male/female geometry fit, shared skeleton bone references and copied/painted weights. Boots and gloves are single-side source models: author opposite-side copies in Blender, correct normals and UV/material orientation, fit each side. Do not use a rigid attachment to pretend that deformation works.
- Validate RW01 isolation: its generated description suggests a complete outfit, so separate or regenerate the vest if needed. RW07 needs a separate transparent lens material. Baked gray base clothing must be masked or removed without exposing holes.
- Skinning, masks, fitting and animation acceptance are prerequisites, not implemented by this importer.

## Production integration sequence

1. Fit one representative hair and road-worker outfit per body. Validate skin deformation in rest/idle/walk/run and helmet combinations.
2. Define explicit mapping from reviewed Scenario intake IDs to existing catalog IDs. Extend the existing catalog and Outfit serialization in a backwards-compatible migration for independent beard/moustache, gloves, glasses and outerwear slots; preserve ownership/unlocks, old saves, cloud sync, default outfits, localization, and 2D fallback. No duplicate catalog or profile persistence.
3. Build production visual-only prefabs using existing ProfileAvatarRig, ProfileBodyCoverage and ProfileHumanoidArt; keep shared bones outside toggled variant roots. Current professional validation requires complete catalog bindings. Do not register dummy objects or enable incomplete production prefabs.
4. Keep current profile PlayableGraph preview separate from the trial controller; map equipped items and reuse the appearance snapshot for city avatars. Add city LOD and measured animation/mesh budgets before using high-detail assets on the map.
5. Manual acceptance: both avatars valid, finger motion, correct scale and floor contact, no visible clipping in motion, transparent glasses, independent beard/moustache, safe helmet behavior, unchanged old profiles and fallback without local art.

## Verification

Public CI can run synthetic ProfileScenarioIntakeTests (manifest, compatibility, socket whitelist, rejection of missing Avatar and invalid clips). Real import, Avatar mapping, animation retargeting, rendering and skinning require the locally downloaded binaries and Unity Editor; this change does not certify those results.

## Batch intake and rest-pose fitting

Use **Import folder (exact filenames)** to copy missing source files in one operation. Name each download exactly as the intake manifest (e.g. M03-3.fbx, F01-B3-v2.fbx, MH02.glb, FH01.glb, B01-v2.glb, RW04.glb). Existing files are not replaced; the counter reports actual imported GameObjects, not the number of copies. For the initial test use **Rest-pose fitting (no clips required)**, configure the base as Humanoid and choose **Add all imported compatible head items**. A new local trial prefab contains inactive ID-named children of the five head sockets (up to 13 male and 7 female variants). Open the prefab in Prefab Mode, enable one variant per slot and calibrate its parent transform. Do not edit the imported model or shared skeleton. Disable rest-pose fitting when all three verified Humanoid clips are assigned. This is a manual fitting workbench, not an automatic fit or production wardrobe. Clothing, masks, skinning, animation acceptance and profile migration remain pending.

## Uploaded GLB source archive and initial fitting trials (2026-11-30)

The second user archive contains 25 GLBs: both rigged bodies and 23 independent source items (RW01 is an entire outfit, not an isolated vest). Both bodies have one skin, 30 named finger joints, finite normalized weights and valid joint indices; M03-3 has 66 joints / 31,099 triangles, F01-B3 v2 has 67 / 41,245. No embedded animations. These offline checks do not certify deformation or Unity Avatar mapping.

Extract the prepared local `CityHighways_ScenarioV2_Fitting.zip` archive. Copy only its `ScenarioV2` directory into `Assets/CityHighwaysLicensedArt/`, preserving existing local assets. Source has all original GLBs (canonical names, including F01-B3-v2.glb, B01-v2.glb and RW06.glb; RW06 is LEFT hand). FittedTrials has four separately calibrated GLBs: M03-3_HairFit, M03-3_HardhatFit, F01-B3-v2_HairFit and F01-B3-v2_HardhatFit. Body skin and original skeleton are unchanged; new rigid item nodes are children of Head. FitAudit.json and FittingPreview.png are offline diagnostics, not Unity screenshots. No binary art is committed.

Open **City Highways > Profile > Road Worker V4 Trial** and choose the Scenario V2 Base, Hair & facial hair, or Hardhat asset set and gender; Load / Reload. Use orbit and zoom to review. These are isolated rest-pose trials, not equipable production prefabs. The hair trial uses MH02/B01/ST01 on male and FH01 on female. The hardhat trial uses RW04 on bare head; fitted hair under hardhat is not provided. Beard cheek alignment, moustache depth and hair contact still require visual review. The inspector's triangle number counts skinned geometry, not static accessories.

Use **City Highways > Profile > Audit Scenario V2 GLB Humanoid** for a temporary AvatarBuilder mapping audit of the two source GLBs. This is separate from the FBX intake and does not create permanent Avatars or import Human Basic Motions. The existing FBX intake remains the production preparation path; convert source GLBs to FBX separately if necessary. Remaining work: validate actual imports and Humanoid retargeting, isolate or replace RW01, fit and skin clothes per body, construct body masks, and extend live equipment slots.
