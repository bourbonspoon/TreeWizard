# TreeWizard

A free, open-source procedural tree generator, in the spirit of SpeedTree.

- **Unity package**: build trees inside the Unity Editor from a stack of trunk, branch and leaf generators, then bake meshes, materials and LODs.
- **Standalone app**: the same generator as a desktop app that exports trees to FBX for any engine or DCC tool.

> Early development: usable, but expect changes.

## Features

- Trunk, up to three branch levels and leaf cards, all driven by a seed. Forked surface roots, fluted trunks and broken limbs. Oak, Spruce, Beech, Redwood and Old Redwood presets.
- Leaf atlases sliced automatically from leaf or twig sheets, with summer/autumn mixing.
- Bark textures with generated normal maps.
- `TreeWizard/Tree` URP shader with wind (sway, branch bob, leaf flutter). Add **GameObject > TreeWizard > Wind** to a scene.
- Unity: **GameObject > 3D Object > TreeWizard Tree**, live inspector, Bake to Prefab (bark and leaves as separate meshes), Export FBX.
- Impostors for distant trees: lit at runtime from albedo and normal atlases, cast shadows, and switch in through a LODGroup with dithered cross-fade.
- Standalone app: design trees, use your own bark and leaf sheet images and choose the leaf mix, save/open designs with undo/redo and unsaved-change prompts, export FBX with textures. The UI follows the display scale (Retina, Windows scaling); Cmd/Ctrl + and - resize it, 0 resets.
- FBX export checked in Unity, Blender, Unreal Engine 5.8 and Godot 4.7: one mesh with bark and leaf materials, textures and bark normal maps hooked up, real-world scale. Unreal imports leaves as Masked; in Godot, switch the leaf material's transparency to Alpha Scissor for cutout leaves.
- Reusable pieces with their own assemblies and no dependency on the rest of TreeWizard: a binary FBX writer (`Fbx/`) and a UI Toolkit file browser for built players (`FileBrowser/`).

## Install (Unity package)

Package Manager → **+** → *Install package from git URL…*

```
https://github.com/bourbonspoon/TreeWizard.git?path=/TreeWizard/Packages/com.treewizard.core
```

Requires Unity 6000.7 or newer.

## Inspecting a design

Drag to orbit, middle-drag to pan and scroll to zoom. **Tree** (F) fits the tree beside the sidebar. **Roots** (R) looks down at the trunk flare. **Crown** (C) brings the upper branches closer. **Turn** rotates the view continuously. The fine grid marks metres and the heavier lines mark ten metres. The height readout includes the highest leaf above the ground.

- **Trunk → Stubs** adds snapped, leafless limbs between **Stub Start** and the lowest live branch level. **Stub Length** is measured in trunk radii. If the crown begins below the selected start, there is no room for stubs.
- **Old Redwood** has a thicker trunk, weathered bark, eight fine sprays of needles and bare forks below the live canopy. Select **Redwood** for the original shape, bark and leaves.
- **Trunk → Crown Variation** gives each seed a fuller side, a shorter side and a different outline below the lowest branches. The control changes how far the first level of branches reaches. **Trunk → Deadwood** lets some upper stubs keep a much longer, forked limb. Set **Stubs** above zero and leave a gap below the live crown.
- **Branches → Upsweep** lifts the tips of that level without changing the length of the limbs. For a hanging bough, try Gravity at 0.35 and Upsweep at 0.5. All three new controls default to zero in earlier designs.
- **Roots → Buttress** raises tapered ridges at the trunk. **Fork Chance** is the probability of a side root on each main root. Both default to zero for existing designs. All three additions use random streams separate from the living branches and foliage.
- **Roots → Ribs** carries each main root up the trunk and pulls the flare inward between roots. Start with Redwood, press R and set Ribs to zero to compare the original shape. Raise Buttress and Ribs together for a deep fold. Try 20 or more radial segments for close views. The extra sides stop above the roots. Existing designs default to zero and the crown stays the same at any setting.
- **Roots → Fuse Roots** joins the base, main roots and forks in one continuous surface. Old Redwood uses it by default. Enable **Buttress** and **Ribs**, then try 24 to 32 radial segments. The outer edge sits below the ground plane. Turn it off to model each root separately. Older designs leave this off.
- **Slope (°)** previews how the ground weights react to a hillside. Choose Redwood or a design with roots and a positive Buttress value. Press R and drag the slope from −30° to +30°. Enter zero to level it. The preview leaves the seed, saved design and FBX unchanged.
- **Baked Unity meshes** with buttresses store ground fitting data in the bark mesh's fourth UV set (`TEXCOORD3`). X is the displacement weight, 1 on roots and fading to 0 up the trunk. Y is the unflared trunk radius in model units. A host shader can use these to follow uneven terrain. The stock material and FBX export use the generated geometry.

## Repository layout

| Path | What |
|---|---|
| `TreeWizard/` | Unity host project (URP), which also builds the standalone app |
| `TreeWizard/Packages/com.treewizard.core/` | The UPM package: runtime generator, editor tooling, tests |

## Building the standalone app

Open `TreeWizard/` in Unity 6000.7 or newer, then use **TreeWizard > Dev > Build macOS App** or **Build Windows App**. Builds go to `TreeWizard/Builds/`.

For automated captures without a display, add `-batchmode` and keep graphics enabled. The test renders the scene and the interface into separate targets and checks both for empty output.

To smoke-test a build, run it with `-smokeTest <folder>`. It screenshots each preset, saves a design and exports FBX into the folder, then quits with exit code 0 (pass) or 1 (fail):

```
# macOS
TreeWizard.app/Contents/MacOS/TreeWizard -smokeTest ~/Desktop/tw-smoke
# Windows
TreeWizard.exe -smokeTest %USERPROFILE%\Desktop\tw-smoke
```

## License

[MIT](LICENSE)
