# PartSculptor

**PartSculptor** is a part-scaling and face-morphing mod for **KSP 1.12.x**. In the VAB and SPH, you can stretch a part independently along its local X, Y, and Z axes, or reshape its two end faces using interactive handles. Your changes are saved with the craft and restored when it is loaded[cite: 1].

PartSculptor is more than a visual resize: it also updates supported attachment geometry, mass, cost, resource capacities, and other scale-dependent properties[cite: 1].

This started as a derivative of a mod uploaded to Spacedock called StretchScale (https://spacedock.info/mod/4718/StretchScale). Changes made via StretchScale do not affect parts' stats or aero models like TweakScale does, only changing the visible model and its collision[cite: 1].

The mod is currently in an alpha test with a few users. More testers and feedback are welcome[cite: 1].

Forum page: https://forum.kerbalspaceprogram.com/topic/232076-112x-linuxgurugamers-part-sculptor/[cite: 1]

## Features

* **Independent X/Y/Z scaling** or **Lock proportions** to resize uniformly, using numeric fields, built-in or custom presets, or the three-axis editor gizmo[cite: 1].
* **Procedural Geometry (seventh editor widget, PG)**: add interior cross-section rings or individual vertices that split mesh triangles, adjust ring Y height and X/Z multipliers, edit/remove rings or reset the mesh, and save profile parameters in craft files[cite: 1].
* **Face morphing** with sixteen handles (four corners and four edge midpoints on each end face) to create tapered, tilted, offset, and radially expanded or contracted shapes, with live degree tilt readouts[cite: 1].
* **Craft persistence and symmetry** for part scales and morph settings, plus optional **Stretch children** for attached descendant parts[cite: 1].
* **Mass, cost, and resource capacity scaling** from the part's original values so repeated edits do not compound, while preserving fuel fill levels[cite: 1].
* **Attachment handling** for stack and surface nodes, including node size tiers, repositioning of attached parts, attach nodes following tilted morph faces, optional automatic stack-node size matching, and **Copy attached morph steps**[cite: 1].
* **Modular Fuel Tanks / RealFuels volumes**: `ModuleFuelTanks` tank volume follows stretched and morphed geometry[cite: 1].
* **Mod and part compatibility**: docking ports, B9 Part Switch, supported fuel-switcher modules, and engine visual effects (including optional Waterfall effects)[cite: 1].
* **TweakScale coexistence**, including support for `TWEAKSCALEEXPONENTS`, `TWEAKSCALEBEHAVIOR`, and fallback definitions in `Patches/ScaleExponents.cfg` when TweakScale is not installed[cite: 1].
* **Vessel Inspector** (VAB, SPH, and flight) with per-part reports of scaled values, change filtering, highlighting, and access to presets and settings[cite: 1].
* **Career Mode scale limits** based on VAB/SPH upgrade level, plus configurable safety limits[cite: 1].
* **Crewed parts included by default**, with crew-capacity increases limited by available IVA seats[cite: 1].
* **Procedural part generator**: create boxes, polygonal prisms/frustums, cylinders, cones/frustums, tubes/sectors, hemispheres, arcs, and doors directly from the editor[cite: 1].
* **Morphed part export and part welding**: export sculpted parts or weld connected parts into new parts[cite: 1].

## Requirements & Installation

### Requirements

* KSP **1.12.x**[cite: 1]
* **ModuleManager**: a single patch adds `ModulePartSculptor` to eligible parts (including crewed parts), skipping parts containing `ProceduralPart` from Procedural Parts and parts that already have `ModulePartSculptor`[cite: 1].
* **ClickThroughBlocker**, **ToolbarController**, and **SpaceTuxLibrary**: used by the inspector and other windows[cite: 1].

**Optional integrations:** TweakScale, B9 Part Switch, supported fuel-switching mods, and Waterfall. None of these are required for basic stretching or morphing[cite: 1].

### Installation

1. Install the required mods listed above[cite: 1].
2. Copy the `GameData/PartSculptor` folder from the release into your KSP `GameData` folder[cite: 1].
3. Start (or restart) KSP[cite: 1].

Restart KSP whenever you install, update, or change ModuleManager patches[cite: 1].

## Quick Start: Stretching a Part

1. Open the **VAB** or **SPH** and place a part that has PartSculptor (for example, a stock fuel tank)[cite: 1].
2. **Right-click** the part and expand **Stretch Scale** in its Part Action Window (PAW)[cite: 1].
3. Adjust **Scale X (width)**, **Scale Y (height)**, and **Scale Z (depth)**. Turn on **Lock proportions** to resize all three axes together, or use **Lock X/Z** to link width and depth only. Turn both off for independent X/Y/Z scaling[cite: 1].
4. Or select the **Stretch** tool (the fifth editor tool, next to KSP's four stock tools), click a part, and drag the **red (X)**, **green (Y)**, or **blue (Z)** gizmo handle[cite: 1].
5. Use **Reset scale** to return to the original size, or **Swap X / Z** to exchange those two axes[cite: 1].

While dragging a Stretch handle:

* Hold **Shift** to snap in 0.05 steps[cite: 1].
* Hold **Alt** to temporarily lock X/Y/Z proportions[cite: 1].
* Hold **Shift+Alt** to lock all proportions and snap[cite: 1].
* Hold **Ctrl** to lock X/Z together while leaving Y unchanged (when dragging X or Z). Dragging Y still changes only Y[cite: 1].
* Hold **Shift+Ctrl** to lock X/Z together and snap[cite: 1].
* **Alt takes precedence over Ctrl** if both are held. These modifiers do not change the part's saved **Lock proportions** setting; Ctrl temporarily overrides it with X/Z-only locking[cite: 1].
* Press **Esc** or right-click to cancel the drag[cite: 1].

The Stretch tool displays a help panel below the editor tool buttons, similar to the Morph help panel, listing all modifier combinations. Stretch, Face Morph, and Procedural Geometry use the same help label font and solid background (at 100% opacity). Stretch and Face Morph color X red, Y green, and Z blue; PG retains its yellow X/Z corner label[cite: 1].

To leave the Stretch tool, select another editor tool, press **Esc** (when not dragging), or click the Stretch tool again[cite: 1].

**Undo / redo:** In the editor, **Ctrl+Z** undoes a Stretch or Morph handle drag, and **Ctrl+Y** redoes it. Each gesture is recorded as a single editor undo step. Undo or redo exits the active Stretch/Morph tool and hides its handles so they cannot remain attached to a part KSP has restored or replaced; choose the tool and part again to keep editing[cite: 1].

Gizmo handles are always drawn on top, so neighboring parts never hide them[cite: 1].

## PAW Controls, All-Controls Window, and Vessel Inspector

### All-Controls Window

Click **Show PartSculptor controls window** in a part's PAW for a movable, scrollable window mirroring its complete PartSculptor control group[cite: 1].

* Drag the window from its title or unused interior areas (including text labels); buttons, fields, and scrollbars continue working normally[cite: 1].
* The selected part name is displayed in **bold**, and calculated values stay visible above the scroll view[cite: 1].
* The scrollable area contains boxed **Scaling**, **Attachment options**, **Morphing**, **Presets**, and **Actions** sections[cite: 1].
* Enter any combination of X/Y/Z scale values on the single Scale row, then click **Apply** on the Lock proportions row (right-aligned). Existing proportion and X/Z locks still apply; conflicting linked values are rejected before changing the part[cite: 1].
* Morphing displays both total face tilt angles on the left half and **Lock X/Z** on the right half of the same row, with a compact Bottom/Top selector and X/Z degree fields on three rows beside a full-height **Apply face tilt** button[cite: 1].
* Browse presets, Repeat preset, Reset scale, and Swap X / Z share one row, with the scale-preset label centered between the preset arrows[cite: 1].
* Action buttons have equal dimensions in four pairs—including Export/Weld and Generate/Match face to parent—plus a centered **Revert to stock** button[cite: 1].
* **Revert to stock** (also in the PAW) restores PartSculptor XYZ scaling to 1x, clears both face morphs, rings, and vertex edits, and restores native capacity and geometry for the selected part and its symmetry counterparts with a single undo backup. Attached parts are re-seated without resizing or copying morphs; current variants, fuel selections, and independent TweakScale sizing are retained; generated parts revert to their generated baseline rather than a different stock part[cite: 1].
* Close it using the window's **Close** button or the PAW toggle. The window follows the **selected editor part** (including from Vessel Inspector or another part's PAW), shows an informational message for parts without PartSculptor, and resets staged inputs on selection[cite: 1].

### Compact PAW Option & Additional PAW Controls

* **Compact PAW option (enabled by default):** Toggle **Hide PartSculptor PAW controls (keep window and weld buttons)** in **Vessel Inspector → Settings** or at the top of the All Controls window. This keeps **Show/Hide PartSculptor controls window** and **Weld parts...** in the PAW while leaving other modules unaffected (`hidePartSculptorPAWControls = true` default in `PluginData/Settings.cfg`, saved in `PluginData/UserSettings.cfg`)[cite: 1].
* Additional PAW options include **Show scaling gizmo**, **Show scaled values** (comparing original and current values, including resources and attachment data), **Stretch children**, **Match node sizes**, **Match attached faces**, **Copy attached morph steps**, **Match face to parent now**, **Scale preset**, **Browse presets**, and **Repeat preset**[cite: 1].

### Vessel Inspector and Settings

Click the **PartSculptor** toolbar button to open **Vessel Inspector** (VAB, SPH, and flight). Select a part to compare original and scaled values, toggle **Scaled parts only** (on by default), use hover highlighting, or resize the window. In the editor, it also provides **Edit presets**, **Settings**, and an inspect-only selection mode[cite: 1].

* **Filter by name:** Case-insensitive search above the part list matching displayed part title and internal part name; works with **Scaled parts only**, with **Clear** to reset. Clicking a part on the craft clears filters hiding that part, and **Show unchanged values** persists across part switches in the right-hand report[cite: 1].
* **Vessel Inspector → Settings** saves defaults in `GameData/PartSculptor/PluginData/UserSettings.cfg` for: Match node sizes, Match attached faces, Copy attached morph steps, Stretch children, Lock proportions, Lock X/Z, Face morph snap increment, Morph tip opacity (10–100%), and Alternate skin (host IMGUI instead of KSP skin)[cite: 1].
* **Morph tip opacity** adjusts only the background transparency of Stretch, Face Morph, and Procedural Geometry help panels and drag tips while text stays fully opaque (solid at 100% even with translucent KSP skin box textures)[cite: 1].
* **Settings footer:** **Save** commits and closes; **Apply** saves without closing; **Cancel** restores opening values and rolls back `UserSettings.cfg` changes even after Apply. The list scrolls on smaller screens and the window can be dragged from unoccupied areas[cite: 1].
* Advanced options live in `GameData/PartSculptor/PluginData/Settings.cfg` (per-axis limits/steps, mass/volume safety caps, compatibility/effects toggles, debug logging, and Career Mode limits) and generally require a KSP restart[cite: 1].

## Documentation Map

* [FACE_MORPHING.md](FACE_MORPHING.md) — End-face handles, modifiers, numeric face tilt, tilt readouts, and morphable parts[cite: 1].
* [PROCEDURAL_GEOMETRY.md](PROCEDURAL_GEOMETRY.md) — Procedural Geometry (PG) rings, individual vertices, soft selection, mirroring, collision/volume updates, and launch placement[cite: 1].
* [PART_GENERATOR.md](PART_GENERATOR.md) — Procedural part generator shapes, doors, preview/live instantiation, and resource/fuel switch configuration[cite: 1].
* [EXPORTING.md](EXPORTING.md) — Exporting morphed parts, config sources, preview editing, and export rules[cite: 1].
* [WELDING.md](WELDING.md) — Welding connected parts, config basis selection, comments, and limitations[cite: 1].
* [COMPATIBILITY.md](COMPATIBILITY.md) — Mod/part compatibility, crewed parts, B9 Part Switch, fuel/part switchers, TweakScale, presets, and limitations[cite: 1].
* [TROUBLESHOOTING.md](TROUBLESHOOTING.md) — Diagnostic logging, screen messages, missing morph handles, and in-flight fuel display issues[cite: 1].
* [ATTACHMENT_MATCHING.md](ATTACHMENT_MATCHING.md) — Stack/surface attachment behavior, node size/face matching, mirrored copy steps, B9 reload fixes, and external node updates[cite: 1].
* [SCALE_AND_MASS.md](SCALE_AND_MASS.md) — Scaling formulas, directional stretch Y, presets, Career Mode limits, and mass/cost/volume/resource behavior[cite: 1].

## License

* [License.md](License.md)[cite: 1]