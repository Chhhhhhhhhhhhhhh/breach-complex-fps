# Third-party asset provenance

The MIT license covers project code and original project assets. Third-party components and content retain their respective licenses, including when distributed as part of the Windows player.

## Summit Line, Last Ferry and Blackout

[Poly Haven](https://polyhaven.com/license) supplies 22 material sets and three environment panoramas under CC0 1.0. [The source ledger](ArtSource/EncoreMaps/SurfaceProvenance.json) lists the asset pages, creators, original download addresses, dimensions and checksums. [The build manifest](ArtSource/EncoreMaps/SurfaceBuild.json) identifies the derived texture files.

Each material uses diffuse colour, displacement, OpenGL normals, roughness and ambient occlusion. The local builder resamples the source maps to 2048 pixels per side, packs them into two BC7 arrays and generates mipmaps. The three 4096 × 2048 lighting sources are [Lago d'Isola](https://polyhaven.com/a/lago_disola), [Festival Island Dusk](https://polyhaven.com/a/festival_island_dusk) and [Shanghai Bund](https://polyhaven.com/a/shanghai_bund). The player loads the processed assets from disk.

The modeled environments, interactive prop meshes and 64 print designs are local project assets. The print sheet uses the project's Rajdhani Bold font. Scene previews are Unity renders.

## KINEMATION Tactical FPS Animations 4.1.1

The Windows build uses licensed first-person arms, ten weapon models, materials, sights, grips, suppressors, a weapon light, animations, procedural recoil components and profiles, shell meshes, muzzle effects and audio. The derived resources include viewmodels, display and pickup models, equipment portraits, the kill feed atlas, workshop thumbnails, particle variants, gunshot mixes and handling sounds. These resources are excluded from the public source tree.

The package and derived resources remain subject to the original package terms. The project MIT license does not cover them.

## FPS butterfly knife (model, textures and animations)

The butterfly knife model, textures and animations come from [FPS butterfly knife](https://sketchfab.com/3d-models/fps-butterfly-knife-fc1dcc17f9434540a7165255dfa7f66a) by BURNER (@Alexander_Ovelar) on Sketchfab, licensed under [Creative Commons Attribution 4.0 International (CC BY 4.0)](https://creativecommons.org/licenses/by/4.0/).

We split the mesh from the official GLB into four parts (blade, two handles and latch), adjusted the dimensions and hinge positions, and rebuilt the materials for the game. We retargeted the motion to the game's tactical gloves and adapted it for gameplay, including separate inspections for forward and reverse grips. The source GLB and converted assets are excluded from the public repository.

The project generates its own butterfly knife sound effects with `Tools/BakeButterflyFoley.py`.

## Knife FPS Animations (karambit)

The Windows build uses the karambit from [Knife FPS Animations](https://www.fab.com/listings/ccff0d84-8219-4daf-9859-348b393b3d83) by Artem Dubinin’s Projects. The original models, textures and animations are stored locally in `Assets/KINEMATION/KarambitSource/`. The build uses `Rig.prefab` and `Moves.bytes` generated in `Assets/Resources/TacticalFPS/Karambit/`. The package's demo sounds and scripts are unused.

The source assets and generated resources are excluded from the public source tree and remain under their separate license, outside the project's MIT license.

## Menu artwork

The original fictional operator image in Assets/Resources/EncoreOperator.png was generated with OpenAI ImageGen for the game. Weapon portraits are rendered from the user-supplied KINEMATION models.

## Encore weapon and impact audio

The 37 mono effects in `Assets/TacOps/Audio/FieldMix` combine six original Sound generations (three firearm reports, a mechanical action, metal impacts and concrete impacts) with the project’s existing sound effects. The mixes use edited attacks, filtering, resampling, transient shaping and short fades. Existing room and distance effects run in the game mixer.

## Newly added in the Containment upgrade

### Poly Haven material textures

License: **CC0 1.0**. Official license: https://polyhaven.com/license

- Concrete Floor Worn 001: https://polyhaven.com/a/concrete_floor_worn_001
- Brick Wall 001: https://polyhaven.com/a/brick_wall_001
- Rusty Metal 02: https://polyhaven.com/a/rusty_metal_02

Downloaded diffuse, OpenGL normal and roughness maps at 1K resolution from the official `api.polyhaven.com` / `dl.polyhaven.org` endpoints. Each downloaded file was checked against the official MD5. Exact file URLs, checksums and byte sizes are in `Assets/Containment/Textures/provenance.json`.

Adaptations: URP material setup; Unity normal-map import; roughness converted to smoothness and packed into generated metallic/smoothness maps; per-material tinting and tiling. Generated derived maps are in `Assets/Containment/Generated`.

### Male City Zombie

Author: **Rikindle3D**.
Title: *Male City Zombie, Ready for use in Game Engines.*
Source / license declaration: https://opengameart.org/content/male-city-zombie-ready-for-use-in-game-engines
License: **CC0 1.0**, https://creativecommons.org/publicdomain/zero/1.0/
Download: https://opengameart.org/sites/default/files/Male%20City%20Zombie.7z
Archive SHA-256: `2858C0C4968740B372108AFC64BA009EF4D0E0425EDBB5DC3DC50D46F4D0A661`.

Imported model and texture files plus supplied animations into `Assets/Containment/Infected`. Adaptations: Unity Humanoid rig generation and retargeting, root-motion locking, loop configuration, URP materials, an animator controller, height normalization and gameplay hitboxes. No claim of authorship over the source assets.

## Assets already present in the user's project

The M4A1, FPSArms, original character models, Rajdhani font, and other original assets were supplied in the existing project. Their original source/licensing records were not provided in the project. This upgrade reuses them; it does not relicense them or assert CC0 status for those inherited assets.

## Locally authored additions

The Containment scene layout, modular scene geometry, gameplay/UI changes, and synthesized ambient/footstep sounds were authored for this upgrade. No paid asset purchase or paid model-generation service was used.

## Operator and weapon realism update — 2026-11-02

### FPS arms (rigged only)

Author: **para; mesh originally produced using MakeHuman**. License: **CC0-1.0**.

Source: https://opengameart.org/content/fps-arms-rigged-only

Download: https://opengameart.org/sites/default/files/fps%20arms.7z

Archive/model SHA-256: `31f6c7bd5caea8856c4aafca8461f38a3c8bfdd3d8f05c898e403b9475e54562`.

Adaptations: Original Blend source reposed with anatomical bone lengths; glove/sleeve partition, continuous tapered sleeve profile, localized wrist thickening, overlapping wrist coverage, individual finger contact around the handguard, clean rest pose and skinned FBX export. Disconnected cuff and knuckle accessories removed in the grip revision.

### Soldier (rigged variant)

Author: **Grab3D**. License: **CC0-1.0**.

Source: https://grab3d.com/models/characters/soldier/

Download: https://grab3d.com/dl/soldier-rigged/soldier-rigged.glb

Archive/model SHA-256: `b1f32017868a6f951c21c45b84646696431e6b4c813d563af37944123f673a59`.

Adaptations: Mesh reduced from 278969 to 61373 triangles; normalized skeleton and retargeted walk/run; authored idle; first-person torso/legs plus head/arms shadow section; URP PBR setup.

Origin disclosure: Publisher discloses Meshy-assisted base mesh/textures cleaned up in Blender. The original license and publisher manifest are retained in `ArtSource/Operator/Provenance/`.

### The Free Firearm Sound Library

Author: **Ben Jaszczak et al.; submitted by bart**. License: **CC0-1.0**.

Source: https://opengameart.org/content/the-free-firearm-sound-library

Download: https://opengameart.org/sites/default/files/Prepared%20SFX%20Library.7z

Archive/model SHA-256: `cc1ab5a99a0a365105c7c5dd783f4b0b1fe90938114d3ceec53856bfe005f7d6`.

Adaptations: AR-15/D_24P.wav and D_32P.wav: four isolated shots, mono 48 kHz, 70 Hz high-pass, normalized peaks and tail fades. Each processed clip is 1.35 seconds.

The reflex sight, digital fabric maps, grip/reload IK, recoil tuning and impact effects were authored locally. The original M4A1 remains an inherited project asset with no newly asserted license. The new rifle shots use recorded audio; ancillary mechanical, impact and ambient sounds remain synthesized.

Editable Blender sources: `ArtSource/Operator/`. Runtime FBX, textures, WAV files and Unity materials: `Assets/Containment/Operator/`. File hashes and source URLs: `ArtSource/Operator/Provenance/provenance.json`.

Hand/wrist revision hashes and geometry validation: `ArtSource/Operator/Provenance/grip-provenance.json`. Latest runtime screenshots and regression checks: `QA/grip-final/`. No new third-party assets were introduced for this revision.

## Comic edition — 2026-11-03

This edition reuses the previously recorded character, rifle, texture, animation and audio sources; their original licensing status is unchanged. No new external asset packages, paid purchases or remote generation services were used.

Locally authored additions under `Assets/ComicEdition/`: cel-shaded materials; depth/normal ink outlines and halftone print; procedural blood-moon sky; skyline blocks and warning signs; comic cover, HUD and menu vector geometry; muzzle burst and impact lettering. Existing models/textures were adapted with a unified comic palette. The runtime brass now uses the scene-referenced comic shader, avoiding a stripped Lit-shader dependency in the standalone build.

Impact / Arial Black and Microsoft YaHei / SimHei are requested from the user's installed operating-system fonts at runtime; no copies of those OS font files are redistributed. Existing world labels continue using the project's Rajdhani font, with a depth-tested font material so lettering is correctly occluded by geometry.

Source hashes and build information: `QA/comic-final/comic-release-manifest.json`. Standalone captures and validation records: `QA/comic-final/`.


## Ashwood survival edition — 2026-11-03

This edition reuses the source assets and licenses recorded above. No new third-party asset packages, paid assets or remote generation services were used. The inherited M4's original licensing status remains unspecified; this revision makes no new licensing claim for it.

The para / MakeHuman CC0 arm mesh was adapted locally in Blender: wrist cross-sections were enlarged without scaling bones, continuous long work-glove cuffs were skinned with blended hand/forearm weights, and sleeve faces inside the cuff were removed to eliminate visible intersections. The new blue workwear and ochre gloves use locally authored cel-shaded materials. Editable source, FBX, adaptation script and geometry validation are in `ArtSource/Survival/`.

Locally authored additions in `Assets/SurvivalEdition/`: Ashwood street/building/furniture geometry and layout; enterable interiors; container/door interactions; survivor needs, inventory, crafting, barricades and save system; sight/hearing-driven infected AI; procedural gait and sprint weapon motion; survivor HUD, inventory/map panels; daylight-aware toon and sky shaders. The body, rifle and recorded shots retain the previously documented source assets. Gun animations remain procedural.

The runtime requests installed operating-system fonts; those fonts are not copied into the distribution. Source/build hashes and validation scope are recorded in `QA/survival-final/survival-release-manifest.json` and `QA/survival-final/VALIDATION.md`.

## Street equipment and infected patrol (2026-11-04)

The infected patrol adapts the previously credited Grab3D soldier mesh and its texture. The new prefab uses its own Humanoid import, printed uniform and injured skin materials, and the existing infected animations. The original source credits for the soldier and movement clips apply. The four additional weapon models, loose supplies and their materials were authored locally in `Assets/SurvivalEdition/Editor/FieldGearModels.cs`. Gun reports reuse the previously credited recorded samples with different playback pitches. Melee swings use locally synthesized audio.

## Ward Seven infected replacement (2026-11-04)

The second Ashwood appearance uses **Horror Monster** by **EmoPreben**, published under **CC0 1.0**. [Author and source release](https://opengameart.org/content/horror-monster-0) · [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)

The new FBX derives from the author's independently sculpted skinned creature and skeleton. Local additions include fitted blue patient linen with a sewn number, wrist identification band, a comic pigment atlas and an independently painted cloth pattern. The humanoid plays the previously credited infected animations. The earlier soldier-based patrol is superseded.

The existing city resident retains Rikindle3D's model. Its source colour maps are adapted into separate skin, workshirt and trouser palettes. The runtime preserves each material's painted colours through the cel shading.

Editable character source and the original download URL, archive digest, derived FBX digest and texture hashes are in `ArtSource/Survival/Infected/`.

## Ashwood County landscape

The county uses [Kloofendal 48d Partly Cloudy](https://polyhaven.com/a/kloofendal_48d_partly_cloudy) for its photographed sky. Road, woodland floor and plank surfaces use [Asphalt 04](https://polyhaven.com/a/asphalt_04), [Forest Ground 04](https://polyhaven.com/a/forest_ground_04) and [Weathered Planks](https://polyhaven.com/a/weathered_planks). The locally built conifer meshes use bark from [Pine Tree 01](https://polyhaven.com/a/pine_tree_01) and branch cards assembled from the needle and opacity textures of [Fir Tree 01](https://polyhaven.com/a/fir_tree_01). Poly Haven distributes these assets under [CC0](https://polyhaven.com/license). The county also reuses the project's credited concrete, brick, corroded metal, character and equipment assets.

County road furniture uses [Concrete Road Barrier](https://polyhaven.com/a/concrete_road_barrier) and [Barrel 03](https://polyhaven.com/a/barrel_03). The work gloves combine the existing seam atlas with grain and normals from [Brown Leather](https://polyhaven.com/a/brown_leather). These Poly Haven assets use CC0.
