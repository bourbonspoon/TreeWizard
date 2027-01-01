# Changelog

All notable changes to this package are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project uses [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- **Old Redwood** includes eight new needle sprays, a broader trunk and a canopy that varies with the seed. Its 2048 px bark and normal map are separate from the original Redwood material and leaf atlas.
- **Roots → Fuse Roots** connects the lower trunk and root ridges, including forks, on one surface. This needs positive Buttress and Ribs values. It is on for Old Redwood and off by default for existing designs.
- **Crown Variation** and **Deadwood** in Trunk shape the main limbs and the broken forks beneath them. **Upsweep** bends branch tips up toward the light. All three settings default to zero.
- **Roots → Ribs** extends each main buttress into the lower trunk. The Redwood preset has it enabled. Existing designs keep their previous shape.
- Package skeleton.
- Tree generator: trunk with flare, up to three branch levels, and leaf cards (single or crossed), all driven by a seed.
- `TreeWizardTree` component that rebuilds the mesh live as settings change.
- Leaf atlases: `LeafSheetSlicer` finds each leaf or twig on transparent sheets, cleans background fringes and packs an atlas; `LeafAtlasBuilder` writes it as a texture plus `LeafAtlas` asset. Cards take each cell's proportions and stem position.
- Leaf **Outward** setting: turns cards from facing the sky to facing away from the trunk, for fuller crowns from the side.
- **Roots**: shallow surface roots spreading from the base, low broad ridges that snake outward and sink into the ground along their length, so trees sit naturally on detailed terrain. Off by default; the presets have them. Wind no longer moves anything near the ground.
- **Flatten** setting on branch levels and leaves: spreads them flat to either side of their parent instead of spiralling around it, for layered conifer sprays and fern-like fronds.
- Leaf **Canopy Normals** setting: bends leaf lighting out from the crown's centre so canopies shade as one rounded mass. Carried through FBX export.
- Autumn setting: the share of leaves drawn from an atlas's autumn-coloured cells. Greens through blue-greens count as summer.
- **Leaf Mix**: a thumbnail and weight slider per leaf atlas cell, in the inspector and the app (`LeafMixPanel`). Weights are stored on the tree (`LeafSettings.cellWeights`), so atlases stay shared and untouched; 0 leaves a cell out.
- `SnapshotHistory`: undo/redo over whole-document snapshots, merging quick runs of changes such as a slider drag into one step. `TreeSettingsPanel` now keeps sections open or closed across rebuilds.
- `TextureImport`: loads PNG or JPG bark, normal maps and leaf sheets at runtime, for apps where people bring their own textures. Leaf atlases get mipmaps that keep the same share of solid pixels at every level, so alpha-clipped leaves don't thin out with distance.
- Oak leaf atlas preset (36 summer and autumn twigs).
- Spruce preset: conical tiered shape with flat, drooping twigs covered in small spruce tips (fishbone style), 18 spruce sprays, spruce bark.
- Beech preset: smooth grey trunk under a broad, dense dome, with layered, slightly drooping sprays. 24 beech sprigs including yellow, copper and dry autumn ones.
- Leaf **Follow Length** setting: short branches get fewer, smaller leaves (count scales with each branch's length relative to the longest, size with its square root), for crowns widest at the foot. Off by default, so existing designs are unchanged.
- Redwood preset: a 55 m giant with a 2.2 m trunk, red-brown fibrous bark, bare for the lower half, under a crown about 35 m across of long, slightly drooping limbs. The foliage is a few hundred big cards (up to about 10 m), each a whole spreading branch of small sprays with see-through gaps (8 in the atlas), so stands of them close the canopy overhead for a few hundred leaf triangles per tree. Scale `trunk.height` and `radius` for smaller ones.
- Bark textures for both presets (seamless tiles, stored as JPG), with normal maps.
- `NormalMapGenerator`: builds seamless tangent-space normal maps from colour textures (brightness as height); runs in builds too.
- FBX export includes bark normal maps (`FbxMaterial.NormalTexture`), picked up by Unity's and Blender's importers. A normal map loaded at runtime is exported as it is; imported ones are rebuilt from the bark. Opaque textures are exported without an alpha channel.
- `TreeWizard.FileBrowser`: a standalone UI Toolkit open/save/folder dialog for built players. It has places, drives and recent folders, breadcrumbs, sortable columns, search, filters and keyboard navigation, and works the same on Windows, macOS and Linux.
- Tree presets (`TreePreset`): shape settings plus bark material, leaf material and leaf atlas. Ships with an Oak preset.
- **GameObject > 3D Object > TreeWizard Tree** creates a tree from the Oak preset.
- Tree inspector: preset picker, seed randomizer, foldable sections, add/remove branch levels, live triangle counts, Save as Preset and Bake to Prefab.
- `TreeWizard.Fbx`: a standalone, engine-free binary FBX 7.4 writer (static meshes, materials, textures, model hierarchy), checked against Unity's and Blender's importers.
- Export FBX: `TreeFbxExporter` (works in the Editor and in builds) and an **Export FBX…** inspector button. Textures are saved as PNGs beside the file.
- `TreeSettingsPanel`: runtime UI Toolkit editor for tree settings, generated from the same attributes as the inspector, for building tree editing into apps.
- `TreeWizard/Tree` shader (URP Shader Graph): Lit surface plus wind (trunk sway that grows with height, branch bob, leaf flutter). Wind works from object-space position, so baked prefabs and imported FBX trees sway too. Presets use it.
- `TreeWizardWind` component (GameObject > TreeWizard > Wind): sets wind direction, strength and speed for all trees, optionally following a WindZone.
- Bake to Prefab writes a static prefab with **Bark** and **Leaves** children, each with its own mesh, so Mesh LOD generation (or anything else) can treat the trunk and branches apart from the leaf cards. The meshes are saved beside the prefab as `Name_Bark.mesh` and `Name_Leaves.mesh`, so they can go in Git LFS (`*.mesh`) while the prefab stays a few KB of text. Re-baking updates the prefab, its parts and its meshes in place, so existing references keep working; prefabs from earlier bakes (one mesh embedded on the root) are converted, keeping the root's IDs. The parts take the root's layer, tag and static flags on every bake.
- **Impostors** for distant trees (`ImpostorBaker`, `ImpostorSettings`, the **Bake Impostor** toggle beside Bake to Prefab, and **Assets > TreeWizard > Bake Impostor / Remove Impostor** for any prefab). An octahedral atlas of views over the upper hemisphere (16 x 16 at 2048 px by default) holds albedo and coverage, plus object-space normals and depth, so impostors are lit at runtime and follow a moving sun. The `TreeWizard/Impostor` shader graph turns a quad to face the camera, blends the three nearest views (reprojected by depth so they don't ghost), and casts shadows of the silhouette as the light sees it. Orthographic cameras work too. The prefab root gets a LODGroup: the full tree, then the impostor, with dithered cross-fade (not the time-based kind, which takes renderers off the GPU Resident Drawer). The files sit beside the prefab as `Name_Impostor_Albedo.png`, `Name_Impostor_Normal.png`, `Name_Impostor.mat` and `Name_Impostor.mesh`. Re-baking a prefab that has an impostor re-captures it, keeping its settings (read back from the material and LODGroup) and every ID.

### Changed
- Roots are shorter and sink sooner by default: `RootSettings.length` 6 → 4 (times the trunk's base radius) and `depth` 0.3 → 0.75, so they read as a flare into the ground rather than long snaking ridges, and stay buried better on uneven ground. The Oak, Spruce and Beech presets use the new defaults.
