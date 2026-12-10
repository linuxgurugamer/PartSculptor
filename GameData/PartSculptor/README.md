# PartSculptor

**PartSculptor** is a part-scaling and face-morphing mod for **KSP 1.12.x**. In the VAB and SPH, you can stretch a part independently along its local X, Y, and Z axes, or reshape its two end faces using interactive handles. Your changes are saved with the craft and restored when it is loaded.

PartSculptor is more than a visual resize: it also updates supported attachment geometry, mass, cost, resource capacities, and other scale-dependent properties.

This started as a derivative of a mod uploaded to Spacedock called StretchScale (https://spacedock.info/mod/4718/StretchScale). Changes made via StretchScale do not affect parts' stats or aero models like TweakScale does, only changing the visible model and its collision.

The mod is currently in an alpha test with a few users. I do welcome more people who would be willing to test and provide feedback.

Forum page is located here:  https://forum.kerbalspaceprogram.com/topic/232076-112x-linuxgurugamers-part-sculptor/

## Features

- **Procedural part generator:** open **Generate procedural part...** from the editor Vessel Inspector, PAW or All Controls. In the Vessel Inspector the button is above the Current craft header, separated by a horizontal line. Opening the generator closes the Vessel Inspector, including when opened from the PAW or All Controls. Drag the generator or its config editor from any unused window area. Create boxes/rounded boxes, regular polygonal prisms/frustums (including pyramids), cylinders, circular frustums/cones, open/capped hollow tubes or angular sectors, solid or open-bottom hollow hemispheres, and rectangular-section arcs with independent horizontal and vertical bend angles. Arc length, width, thickness and segments are configurable; end nodes follow the curve tangent. Both dome shapes offer an optional faceted geodesic surface with selectable 4, 16, 36, 64, 100, 144, 196 or 256 triangles per curved surface (frequency 1–8). A separate Doors section generates circular, triangular (2 or 3 petals), dome (2 or 3 petals), square, octagonal, and quarter/half cylindrical doors. Each triangular or dome door generates only one selected petal (choose its number in the 2- or 3-petal arrangement); instantiate complementary petals separately. Set door thickness, opening angle and speed. Generated doors require PartSculptor for their Open / Close door PAW action; moving meshes and colliders share hinge transforms. Doors use surface mounting at the first hinge and omit stack nodes; do not attach parts to moving petals. Door drag cubes, motion under contact loads and collider behavior require in-game validation. Hemispheres have a radius-controlled height, independent angular and latitude resolution, and optional hollow wall thickness or inner radius. The curved shell uses convex wall cells without filling its opening; angular resolution times latitude subdivisions must not exceed 256 for hollow hemispheres. The dialog exposes applicable dimensions, radii, side/resolution counts, subdivisions, offsets, end chamfer, corner radius and shading; it includes a cached selected-shape illustration sized to the shape-button rows at the upper right, a rotatable wireframe immediately below the shape buttons with an optional Auto-rotate toggle (12 degrees per second, off by default), solid-material volume, and editable config preview. Click **Instantiate in editor** (experimental) to compile and place the grey static structural part directly. Newly instantiated parts include ModulePartSculptor in their saved configuration, without baked-export opt-out markers, so they can be sculpted immediately and after restart. Existing generated files are not migrated. Procedural parts remain excluded from welding. The generator no longer has a standalone Export part button; use the normal part exporter for separate exports. Persistent backing files are saved separately in `GameData/PartSculptor/GeneratedParts/<name>/` so craft can reload after restart. Live registration resolves the physical GameData branch, constructs missing directories using the physical DirectoryInfo scanner, and reuses scanned model/config entries. Directory mismatch errors report expected and actual URL, path and parent. If live loading fails, restart KSP to use those files. Names must be unique across both destinations. Existing craft parts are untouched until the new part is placed. Hollow bores use exact convex collision sections rather than a filled hull. Mass/cost are editable illustrative defaults. Optional Resource / fuel switch configuration is adapted from FuelSwitchConfigurator 0.1.2.18. The generator starts with resources disabled. Click Add Resources to enable Normal resources, B9 Part Switch, Firespitter and Interstellar on one line. Disable any unwanted output formats, or uncheck all four to return to the Add Resources button and generate a structural part. Existing setups are retained when disabled. B9-specific guidance is only shown when B9 is selected. Add/remove named setups using the setup list. Click Add resources or Change resources for a searchable multi-select picker; retained rows preserve their values. Capacity is entered in resource units (not a percent), with initial fill in percent. Entering a capacity above remaining space clamps it; new resources receive up to 100 units each within remaining space. If geometry or utilization changes, existing capacities stay fixed and over-capacity setups must be corrected before generation. Apply tank ratio opens a searchable list of deduplicated engine mixtures from the separate EngineRatioScanner project; applying replaces the selected setup, allocates available tank space in the propellant unit ratio, and sets fill to 100%. IntakeAir and ElectricCharge are excluded from scanned tank ratios. Explicit resource volumes take priority; omitted volumes default to 5 L/unit for LiquidFuel, Oxidizer, MonoPropellant, SolidFuel and Ore, or an editable estimated 1 L/unit for other resources. Verify estimates for mod resources. Usable volume defaults to 85% of the geometry-derived storage volume; doors and open shells have no tank budget. A small rounding guard protects against single-precision switcher amounts. Stock resources use setup 1 and appear only if Normal resources is selected and no requested switcher is active; B9 > Firespitter > Interstellar are mutually exclusive even if not installed at generation time. B9 retains inline subtype RESOURCE definitions for live compilation, and both array switchers receive the setup names and initial amounts. The generator retains its own full PART preview and live instantiation; existing-part import, replacement and standalone patch-writing code are not included. Edit fuel fields through the configuration panel rather than the CFG preview. Arbitrary later ModuleManager patches are not volume-checked. EngineRatioScanner.dll is built and packaged alongside PartSculptor.dll; if also using FuelSwitchConfigurator, keep only one compatible copy of EngineRatioScanner.dll in GameData (same assembly identity). Generated switcher operation still needs in-game testing.

- **Independent X/Y/Z scaling**, or **Lock proportions** to resize uniformly. Use numeric fields, built-in or custom presets, or the three-axis editor gizmo.
- **Procedural Geometry (seventh editor widget, PG):** add interior cross-section rings or individual vertices that actually split mesh triangles. Adjust each ring's Y height and X/Z multipliers; edit multiple rings, remove them, or reset the mesh. Craft saves store the profile parameters, not generated mesh data. This works with compatible readable static meshes and supported colliders, including B9 mesh alternatives. Interior ring edits keep end faces and attachment nodes in place; individual vertex edits can move affected attachment nodes. This is an experimental editor feature: see collision-mesh limits below.
- **Face morphing** with sixteen handles (four corners and four edge midpoints on each end face). Create tapered, tilted, offset, and radially expanded or contracted shapes. The PAW and Morph tool show each face's tilt in degrees (overall angle and signed X/Z components), updating while you drag.
- **Craft persistence and symmetry** for part scales and morph settings. Optional **Stretch children** also scales attached descendant parts.
- **Mass, cost, and resource capacity scaling** from the part's original values, so repeated edits never compound. Fuel fill levels are kept as capacities change.
- **Attachment handling** for stack and surface nodes: node size tiers, repositioning of attached parts, attach nodes that follow tilted morph faces, and optional automatic stack-node size matching.
- **Copy attached morph steps** additionally rotates and repositions the connected child through the editor rotation path after both touching faces morph. This retains mirrored local face changes and refreshes editor rotation events/gizmos. Actual edge-to-edge flushness still depends on compatible geometry.
- **Modular Fuel Tanks / RealFuels volumes:** `ModuleFuelTanks` tank volume follows stretched and morphed geometry. The optional adapter uses RealFuels 15.16.1 `ChangeTotalVolume()` with utilization-aware total volume; older MFT callback/message variants remain as fallbacks, and MFT/RealFuels retains responsibility for fuel allocation. Validate individual installations in the editor and flight.
- **Mod and part compatibility**: docking ports, B9 Part Switch, supported fuel-switcher modules, and engine visual effects (including optional Waterfall effects).
- **TweakScale coexistence**, including support for `TWEAKSCALEEXPONENTS`, `TWEAKSCALEBEHAVIOR`, and compatible part/module scaling rules. PartSculptor includes `Patches/ScaleExponents.cfg` with fallback `TWEAKSCALEEXPONENTS` and `TWEAKSCALEBEHAVIOR` definitions when TweakScale is not installed.
- **Vessel Inspector** with per-part reports of scaled values, change filtering, highlighting, and access to presets and settings in the editor. Inspection is also available in flight.
- **Career Mode scale limits** based on VAB/SPH upgrade level, plus configurable safety limits.
- **Crewed parts included by default**, with crew-capacity increases limited by the seats actually available in the part's IVA.

**Maximum face tilt:** Edit `maxFaceTilt = 2.5` in
`GameData/PartSculptor/PluginData/Settings.cfg` and restart KSP to change
the maximum magnitude of **each** tilt-axis slope. The new default is `2.5`;
set `0.75` to restore the original, more restrictive limit (valid values are
greater than 0 and at most 4.0). This is a dimensionless slope **not** a
degree limit: the PAW/Morph tool degree displays depend on the face width,
depth and part stretching, and two-axis tilt produces a combined angle.
The same setting applies to attached-face matching **and Copy attached
morph steps** (including the copied child face). Extreme tilts can
distort mesh geometry, colliders or attachment behavior.

**Diagnostic logging:** `debugLogChanges` in `GameData/PartSculptor/PluginData/Settings.cfg` controls `ScaleDebug` messages and the logger level selected at startup. Restart KSP after changing it. `ScaleDebug` uses the shared KSP_Log logger: diagnostic messages use `Log.Info` when enabled, and restoration warnings use `Log.Warning` without checking the setting. The settings path and effective diagnostic/fallback values use `Log.Info`. Output is subject to the logger level, including during startup.

**Troubleshooting screen messages:** Every PartSculptor message shown on screen is also logged to `KSP.log` as `[ScreenMessage]` with the exact message, code source, part title/name/instance, and its `GameData` asset path (`partUrl`) and exact config filename (`configFileFullName`) where available. These entries are written even when `debugLogChanges = false`, making it easier to identify the mod supplying a problematic part.

**B9 attachment reloads:** When a B9PartSwitch length subtype has been stretched, PartSculptor restores stack-connected parts to the saved attachment location after loading an editor craft. This includes late subtype node updates, and preserves intentional saved connection offsets. The correction is restricted to initial craft loading, not normal editor resizing.

## Requirements

- KSP **1.12.x**
- **ModuleManager**: a single patch adds `ModulePartSculptor` to eligible parts (including crewed parts), but skips parts containing `ProceduralPart` from the Procedural Parts mod and parts that already have `ModulePartSculptor`.
- **ClickThroughBlocker**, **ToolbarController** and **SpaceTuxLibrary**: used by the inspector and other windows.

**Optional integrations:** TweakScale, B9 Part Switch, supported fuel-switching mods, and Waterfall. None of these are needed for basic stretching or morphing.

## Installation

1. Install the required mods listed above.
2. Copy the `GameData/PartSculptor` folder from the release into your KSP `GameData` folder.
3. Start (or restart) KSP.

Restart KSP whenever you install, update, or change ModuleManager patches.

### Crewed parts

The single ModuleManager patch adds `ModulePartSculptor` to **eligible parts**, including command pods and cockpits, without requiring PatchManager or an opt-in step. It excludes Procedural Parts components (`ProceduralPart`) and parts that already contain `ModulePartSculptor`. Crew-capacity scaling remains limited by available IVA seats. EVA Kerbals (`KerbalEVA`, `kerbalEVA*`), planted flags (`FlagSite`, `flag`) and standalone flag panels (`FlagDecalBackground`, `flagPart*`) are excluded both by the patch and at runtime. Regular crewed parts and ordinary parts with flag decals remain eligible.

Test crewed parts carefully, especially IVAs, hatches, EVA, and crew assignment. 

**Morph tool on rotated parts:** After an attached part has been rotated by face morphing, its Morph handles use its current orientation when a new drag starts. During one drag, the starting frame stays fixed so automatic child rotations cannot change the control direction.

## Quick start: stretching a part

1. Open the **VAB** or **SPH** and place a part that has PartSculptor (for example, a stock fuel tank).
2. **Right-click** the part and expand **Stretch Scale** in its Part Action Window (PAW).
3. Adjust **Scale X (width)**, **Scale Y (height)**, and **Scale Z (depth)**. Turn on **Lock proportions** to resize all three axes together, or use **Lock X/Z** to link width and depth only. Turn both off for independent X/Y/Z scaling.
4. Or select the **Stretch** tool (the fifth editor tool, next to KSP's four stock tools), click a part, and drag the **red (X)**, **green (Y)**, or **blue (Z)** gizmo handle.
5. Use **Reset scale** to return to the original size, or **Swap X / Z** to exchange those two axes.

While dragging a Stretch handle:

- Hold **Shift** to snap in 0.05 steps.
- Hold **Alt** to temporarily lock X/Y/Z proportions.
- Hold **Shift+Alt** to lock all proportions and snap.
- Hold **Ctrl** to lock X/Z together while leaving Y unchanged (when dragging X or Z). Dragging Y still changes only Y.
- Hold **Shift+Ctrl** to lock X/Z together and snap.
- **Alt takes precedence over Ctrl** if both are held. These modifiers do not change the part's saved **Lock proportions** setting; Ctrl temporarily overrides it with X/Z-only locking. **Wheel parts:** Parts containing stock `ModuleWheel*` or `KSPWheel*` modules/components (including `KSPWheelCollider`) always require proportional XYZ scaling. The lock cannot be disabled or overridden by Ctrl. Non-proportional presets are rejected; non-proportional inherited child scaling stops at the wheel. Automatic node-size matching uses a common factor. Existing saved shapes are preserved; use **Revert part to stock** to restore a previously distorted wheel. This restriction concerns XYZ scaling, not a guarantee of wheel physics compatibility.
- Press **Esc** or right-click to cancel the drag.

The Stretch tool displays a help panel below the editor tool buttons, similar to the Morph help panel, listing all modifier combinations. Stretch, Face Morph and Procedural Geometry use the same help label font and solid background (at 100% opacity). Stretch and Face Morph color X red, Y green and Z blue; PG retains its yellow X/Z corner label.

To leave the Stretch tool, select another editor tool, press **Esc** (when not dragging), or click the Stretch tool again.

**Undo / redo:** In the editor, **Ctrl+Z** undoes a Stretch or Morph handle drag, and **Ctrl+Y** redoes it. Each gesture is recorded as a single editor undo step. Undo or redo exits the active Stretch/Morph tool and hides its handles so they cannot remain attached to a part KSP has restored or replaced; choose the tool and part again to keep editing.

Gizmo handles are always drawn on top, so neighboring parts never hide them.

**All-controls window:** Click **Show PartSculptor controls window** in a part's PAW for a movable, scrollable window mirroring its complete PartSculptor control group. Drag the window from its title or unused interior areas (including text labels); buttons, fields, and scrollbars continue working normally. The selected part name is displayed in **bold**. Calculated values stay visible above the scroll view. The scrollable area contains boxed Scaling, Attachment options, Morphing, Presets and Actions sections. Enter any combination of X/Y/Z scale values on the single Scale row, then click **Apply** on the next row (right-aligned). Existing proportion and X/Z locks still apply; conflicting linked values are rejected before changing the part. Morphing displays **Lock X/Z** on the left and both total face tilt angles in the middle third of the same row. A compact Bottom/Top selector and the X/Z degree fields occupy three rows beside a full-height **Apply face tilt** button. Browse presets, Repeat preset, Reset scale and Swap X / Z share one row. The action buttons have equal dimensions in four pairs, including Export/Weld and Generate/Match face to parent, plus a centered Revert to stock button. Each row is evenly spaced using flexible space. **Revert to stock** is also available in the PAW: it restores PartSculptor XYZ scaling to 1x, clears both face morphs, rings and vertex edits, and restores native capacity and geometry for the selected part and its symmetry counterparts with a single undo backup. Attached parts are re-seated without resizing them or copying morphs. Current variants, fuel selections and any independent TweakScale sizing are retained; generated parts revert to their generated baseline, not a different stock part. Close it using the window's **Close** button or the PAW toggle. The window follows the **selected editor part**, including the Vessel Inspector or another part's PAW. Parts without PartSculptor show an informational message. Staged inputs reset on selection.

**Compact PAW option (enabled by default):** Change **Hide PartSculptor PAW controls (keep window and weld buttons)** in **Vessel Inspector → Settings**, or toggle it directly at the top of the All Controls window. This keeps the **Show/Hide PartSculptor controls window** and **Weld parts...** PAW buttons; the other controls remain available in the window. Saved in `PluginData/UserSettings.cfg`, default `hidePartSculptorPAWControls = true` in `Settings.cfg`. Other modules are unaffected.

The PAW also offers **Show scaling gizmo** and **Show scaled values**. The scaled-values window compares original and current values, including resources and attachment data.

### Other PAW options

- **Stretch children:** Also stretch attached descendant parts that support PartSculptor.
- **Match node sizes:** Automatically fit a newly attached stack part to the cross-section of the node it attaches to.
- **Match attached faces:** When enabled, newly placed stack parts automatically attempt to match their connecting face to the morphed parent. **Morphing the end of an already connected part now also updates its attached neighbor's touching end live**, whether you edit the parent or the child. Only the matching end is reshaped; the opposite face stays as it was. Supports different native sizes, quarter-turn rotations and small deviations caused by tilted nodes. Unsupported, side/surface and unsafe matches are skipped.
- **Copy attached morph steps (opposite-side mirror):** During live Morph edits, duplicate the *incremental* change onto the neighbor's touching end. The same **visible side** is used (including rolled parts), but the **Y/tilt movement is reversed across the joint**: drag the primary's right side down and the connected part's right side moves up. Width/depth and X/Z offsets follow the matching visible directions. The neighbor's existing shape differences and its opposite end are preserved. This is intentionally different from absolute **Match attached faces**, which makes the two touching surfaces geometrically coincide. If both modes are enabled, **Copy** takes priority for live edits; new placements still use Match.
- **Match face to parent now:** Retry a face match from the newly attached child's PAW, even when automatic matching is disabled. An on-screen message explains why a match is unavailable.
- **Scale preset:** Apply an **absolute** preset. **Browse presets** opens the full list of absolute and relative presets.
- **Repeat preset:** Reapply the last preset used, including relative presets.

**Stretch children**, **Match node sizes**, **Match attached faces**, and **Copy attached morph steps** apply to the whole editor session, not to one part. Changing them in the PAW lasts until you leave the editor; their starting values come from **Vessel Inspector → Settings**.

### Matching faces on attached parts

Enable **Match attached faces** in any PartSculptor PAW before you attach a new part. It is **off by default**, independently of **Match node sizes**. To enable it automatically in future editor sessions, use **Vessel Inspector → Settings → Match attached faces by default**.

After morphing one end of a tank, attach another compatible PartSculptor tank **by a stack node** to that end. The new tank's touching face is reshaped (width, depth and tilt) to fit the four corners of the parent face; the new tank's other end stays as it was. A small closest-fit tolerance accommodates tilted node orientations that rotate a placed part slightly. Existing craft are never automatically re-morphed merely by opening them.

**Live face matching (0.0.4.109):** With **Match attached faces** enabled, select the Morph tool and drag an end-face handle of an already attached part. Its stack-connected neighbor automatically attempts to fit its own touching face to the edited face, during the drag. This works both from parent to child and child to parent; it also runs when you reset the face or cancel a drag, so the neighbor can return to its previous shape. The opposite face of each neighbor is preserved, and matching never propagates beyond the immediate neighbor. Parts that share symmetry are handled independently at each physical join. This option applies to both new placements and subsequent face edits; disable it if you want to edit faces independently. Already-loaded craft are unchanged **until you actually edit a face**.

**Mirrored copy mode (reworked in 0.0.4.113):** Enable **Copy attached morph steps** in a PartSculptor PAW and drag a connected end-face handle. The module records the source and neighbor face values and relative axes *before* moving anything. The neighbor receives the corresponding **relative** width/depth/offset change on the same visible X/Z side, while face tilt is **reversed along the stack's Y direction**. For example, lowering the right side of the primary face raises the right side of the connected face relative to that part. The other end is left unchanged; this is not a geometric Match. The orientation is captured before KSP moves an attached child, so the mapping stays stable during a drag.

If both connecting faces were flush before the edit, this mode attempts to keep them flush as width, depth, tilt, and offset change. If they already differed, their original physical differences are preserved where the new shape is representable, rather than forcing the child to match the parent's absolute shape. For different native part sizes, the copied *physical* dimension may correspond to a different normalized width/depth factor on the neighbor. The neighbor's far end stays unchanged, changes do not cascade to grandchildren, and undo/cancel/reset apply their reverse physical motion. If the geometry cannot be mirrored to within 0.5% of the smaller native face span (or 1 mm), or would exceed Career, volume or morph limits, that neighbor is skipped instead of leaving a visible gap. Use **Match face to parent now** first when the two faces were not flush initially. New part placement continues to use the separate **Match attached faces** option. This mode is off by default and its starting value can be set in Vessel Inspector → Settings.

If a part did not match when attached, right-click **the newly attached child** and choose **Match face to parent now**. This tries again with the current geometry, regardless of the automatic toggle, and displays a reason if matching is not possible. It can also be used after editing an already attached parent.

The **Match attached faces** option is a **geometry match**, not generic mesh welding or a surface-attach feature. **Copy attached morph steps** now mirrors incremental morph-control changes on the same visible sides, reversing local longitudinal tilt; it does not force different starting faces into an absolute match. For live updates, only an end face that actually changes is considered, and only its directly attached stack neighbor is modified. Other ends and other parts are not automatically changed. Both nodes must be near the model's Y end faces, with compatible planar geometry. The **Match** mode permits at most 7.5% closest-fit corner mismatch. **Copy** is deliberately a mirrored step, not a face fit; it can create an angled joint or gaps on some models, even when the two faces started flush. Use Match when flush contact is the priority. Arbitrary rotations or major skew, joint offsets that cannot be reproduced, unsupported colliders, large size differences outside the 0.25–4 face limits, and Career/volume-restricted changes are left unchanged. If both matching toggles are enabled, node-size scaling is applied first, then the new face fit is attempted. Test tilted/offset joins in the editor before launch.

## Face morphing

**Numeric face tilt:** Open the part's PAW, choose **Top** or **Bottom** under **Tilt face**, enter signed **Tilt X (degrees)** and **Tilt Z (degrees)**, then click **Apply face tilt**. Both inputs are absolute angles relative to the part's own face plane (not its world/editor rotation). The face's existing width/depth and part X/Y/Z scaling are accounted for; other face dimensions and offsets are preserved. Unapplied entries do not deform the part. The Apply action uses the normal face morph path, so Copy/Match, symmetry, node movement, and Ctrl+Z undo remain available. Values beyond the configured `maxFaceTilt` slope are rejected rather than reduced automatically. Switching Top/Bottom reloads that face's current angles. The original Morph gizmos remain fully supported.

**Tilt readout:** The PartSculptor PAW shows **Bottom face tilt** and **Top face tilt**. The Morph tool's instruction box shows both values, and the tooltip while dragging shows the edited face's value live. The first number is the total angle in degrees from a flat end face; X and Z are signed component angles (for example, `12.6° (X +12.6°, Z 0.0°)`). Values account for face width/depth and independent X/Y/Z stretching. This measures the face relative to the part's own axis, **not** the rotation of the entire part in the editor. A face with no tilt reads `0.0°`.


Select the **Morph** tool (the sixth editor tool) and click a compatible part. Eight **orange** handles control one end face and eight **cyan** handles control the other. Each end has four corner handles and four smaller handles halfway along its perimeter edges. Between the two faces, the part's shape blends smoothly from one to the other. Handles and their outline are drawn on top of other parts, so you can still reach a face that a neighboring part covers.

You can also use **Show face morph handles** in the part's PAW. **Reset face morph** restores the original shape.

| Gesture | Result |
| --- | --- |
| Drag a corner | Resize the face in X and Z. See **Lock X/Z** below. |
| Drag an edge midpoint | Resize only X (left/right edge) or Z (front/back edge), when Lock X/Z is off. |
| **Alt** + drag an edge midpoint | Tilt the face on the axis perpendicular to that edge. |
| **Shift** + drag | Resize, snapping to the configured increment. |
| **Alt** + drag | Tilt the face. |
| **Shift + Alt** + drag | Move the whole face sideways (in the part's local X/Z plane), with snapping. Size and tilt are unchanged. |
| **Ctrl + Alt** + drag | Grow or shrink the face evenly from its center, keeping its width-to-depth ratio. |
| **Ctrl + Alt + Shift** + drag | Grow or shrink evenly, with snapping. |
| **Esc** or right-click while dragging | Cancel the drag and restore the previous shape. |
| **M** (while Stretch or Morph is active) | Switch between the Stretch and Morph tools. |

**Hold modifier keys before clicking a handle.** The drag mode is chosen when you press the mouse button and does not change mid-drag.

**Attached-child tilt handle direction:** With **Copy attached morph steps** enabled, Alt-dragging the face of a child that connects to its parent compensates for the child-body rotation so the handle follows the mouse. The projected drag direction is held constant for each gesture, even as the child rotates. Parent faces, free child faces, and non-Copy modes retain their previous behavior.

Midpoint resize handles follow the mouse along their permitted on-screen movement direction, including at oblique camera angles. With **Lock X/Z** enabled they move using the common face scale factor; when Shift snapping is active they move in the configured increments. A handle will not follow mouse motion perpendicular to the axis it controls, or beyond the face size limits.

The extra edge handles control the same rectangular face geometry, not independently deformable or curved edges. **Shift** snapping, **Shift+Alt** translation, and **Ctrl+Alt** radial resizing also work from the midpoint handles. Each end face is controlled independently. A help box below the editor toolbar summarizes these controls while the Morph tool is active.

Morph shapes, including face offsets, tilt, and size, are saved with the craft and kept when a part is duplicated or mirrored by symmetry. A duplicated part keeps its own independent geometry: subsequent Morph changes to the original do not alter an Alt-copied part. Genuine symmetry counterparts still follow the selected part's face settings.

When you tilt a face in the editor, parts connected to its attach nodes move and rotate with those nodes, pivoting around their attachment points. Connected child assemblies follow as a group.

> **Linux users:** Many desktop environments use Alt + drag to move windows, which prevents KSP from seeing Alt-based gestures. If tilt or translate doesn't work, change or disable that shortcut in your desktop's window settings.

### Lock X/Z

**Lock X/Z** (in the part's PAW) links the Scale X and Scale Z fields, the scaling gizmo and the All Controls window. Changing either X or Z applies the same proportional factor to both, leaving Y unchanged. Existing unequal X/Z values keep their ratio. Lock proportions takes priority when both locks are on; explicit presets and undo are unchanged.

For ordinary face-morph corner or edge-midpoint drags:

- **On** (default): width and depth change together, keeping the face's current proportions. This also applies with Shift snapping.
- **Off**: corners can resize width and depth independently; edge midpoints change only their corresponding axis.

For face morphing it does not affect tilt, translate, or radial resize. Procedural ring handles retain their existing Shift-drag behavior.

Lock X/Z is saved per part with the craft and copied by symmetry. To change the default for newly placed parts, set **Lock X/Z by default** in **Vessel Inspector → Settings**; existing parts keep their current setting.

### Snapping increment

In **Vessel Inspector → Settings**, choose the **Face morph snap increment**: **0.01**, **0.05** (default), **0.10**, or **0.25**, then click **Apply** or **Save**. This affects face morphing only; the Stretch gizmo always snaps in 0.05 steps.

### Which parts can be morphed

Face morphing works on parts with readable static meshes and supported colliders. A `ModuleAnimateGeneric` module alone no longer blocks morphing: the part still undergoes normal mesh/collider validation. Skinned or dynamically regenerated meshes are not supported, and animation-driven transform movement may produce distorted deployed geometry or misaligned colliders; test animated parts carefully. B9 Part Switch subtypes can change resources, use `TEXTURE` blocks (including `transform` / `baseTransform` texture targets), or use `transform = someModelName` to show/hide **pre-existing static model variants**. PartSculptor captures both active and inactive variant meshes, so they remain morphed when the subtype changes. Nested `SUBTYPE { NODE { name = ... position = ... } }` stack-node modifiers (including `positionOffset` and `size`) are supported. A subtype without a NODE override returns to the original PART node baseline. B9 still controls node visibility via the separate `node = ...` selector, which PartSculptor does not override. Nested `SUBTYPE { MODULE { ... } }` blocks are ignored by the face-morph compatibility check (B9PartSwitch retains responsibility for applying them). Nested `TRANSFORM { ... }` blocks that reposition, rotate, or scale model transforms, separate node-visibility switches, and unsupported `MATERIAL` blocks are not supported.

Always check collisions, attachments, and flight behavior before relying on a heavily morphed craft.

## Presets

Click **Browse presets** in a part's PAW to see the full catalog:

- **Absolute** presets set X/Y/Z to fixed values.
- **Relative** presets multiply the current X/Y/Z.

The PAW's **Scale preset** selector lists only absolute presets. It shows **Custom** when a part's scale has been edited by hand. The selected preset and last repeat command are saved with the craft. Older craft recover a matching absolute preset from saved X/Y/Z values; unmatched scales display **Custom**. Loading a preset label never reapplies the preset.

To create your own presets:

1. Open **Vessel Inspector** from its toolbar button in the VAB or SPH.
2. Select a part with PartSculptor and click **Edit presets**.
3. Use **New from current scale** or **Duplicate selected**, choose absolute or relative, enter values, and save.
4. Select a preset to apply it to the part.

Built-in presets can't be edited, but you can duplicate and change them. Built-in presets are in `GameData/PartSculptor/PluginData/Presets.cfg`; your own are saved separately in `GameData/PartSculptor/PluginData/CustomPresets.cfg`, so they survive updates. Presets are shared across all craft.

## Vessel Inspector and settings

Click the **PartSculptor** toolbar button to open **Vessel Inspector** (VAB, SPH, and flight). Select a part in the list to compare its original and scaled values. Options include **Scaled parts only** (on by default), hover highlighting, and a resizable window. In the editor, it also provides **Edit presets**, **Settings**, and an inspect-only selection mode.

To find a particular part, type its full or partial name in **Filter by name** above the part list. The search is case-insensitive and matches both the displayed part title and its internal part name. You can combine it with **Scaled parts only**, and use **Clear** to show all matching parts again. Clicking a part directly on the craft clears any filter that would otherwise hide that part. The **Show unchanged values** toggle in the right-hand report stays selected (or cleared) when you switch parts in the Vessel Inspector.

**Vessel Inspector → Settings** saves your defaults for:

- Match node sizes
- Match attached faces
- Copy attached morph steps
- Stretch children
- Lock proportions
- Lock X/Z
- Face morph snap increment
- Morph tip opacity (10–100%)
- Alternate skin (host IMGUI instead of KSP skin)

These preferences are stored in `GameData/PartSculptor/PluginData/UserSettings.cfg`. The Morph tip opacity slider adjusts only the **background transparency** of the Stretch, Face Morph and Procedural Geometry help panels under the editor toolbar and the tip shown while dragging; its text remains fully opaque. At 100%, tip backgrounds are completely solid even if the selected KSP skin uses translucent box textures. The alternate-skin checkbox changes the appearance of PartSculptor windows without changing KSP's own UI. The Settings window keeps **Save**, **Apply**, and **Cancel** accessible in a fixed footer: Save commits and closes; Apply saves without closing; Cancel restores all settings to their values when the window opened, even if Apply was clicked, and rolls back those changes in `UserSettings.cfg`. The settings list scrolls if necessary on smaller screens. Drag any unoccupied area of the Settings window to move it; buttons, sliders and scrollbars remain interactive.

Advanced options are in `GameData/PartSculptor/PluginData/Settings.cfg`: per-axis limits and UI steps, mass and volume safety caps, compatibility and effects toggles, debug logging, and Career Mode limits. Changes to this file usually require a KSP restart. The All Controls window uses the supplied compact input layout and centers its scale-preset label between the preset arrows.

## Career Mode limits

In Career Mode, the scales you can set depend on the upgrade level of the building you're in (VAB or SPH):

| Facility level | Minimum per axis | Maximum per axis | Volume limit (X × Y × Z) |
| --- | ---: | ---: | ---: |
| 1 | 0.75x | 1.5x | 3x |
| 2 | 0.5x | 3x | 27x |
| 3+ | 0.25x | 10x | 1,000x |

Both limits apply at once, so the volume limit may stop you before an axis reaches its maximum. For example, at level 1, scaling all three axes to 1.5x would exceed 3x volume.

Science and Sandbox modes ignore these limits. Saved craft are never resized when loaded, even if they exceed the current limits. You can change or disable the career limits in `Settings.cfg`; the general mass and volume safety limits still apply.

## Compatibility and cautions

- Dry mass and cost are recalculated from the part's original values. Resource capacities are updated, keeping fill levels where possible. PartSculptor does **not** automatically change engine thrust or other unrelated module stats.
- **Part volume** in the editor and flight PAW reports the volume in cubic metres of the currently rendered, deformed model. It integrates closed mesh surfaces (welding exact coincident seam vertices), subtracts enclosed inner shells, and accounts for hollow tubes with modeled inner walls. Open, non-manifold, unreadable or skinned surfaces are not assigned a solid volume; partial readings are marked, and no closed shell means Unavailable. Multiple shells are marked approximate: overlapping solids are not Boolean-unioned, and nested shells are interpreted as alternating material and void. An interior absent from the model cannot be inferred (for example, an exterior-only fuel tank model); the value is a mesh-based estimate, not guaranteed physical material volume. This readout is independent of the existing resource, mass and cost scaling multipliers. It refreshes while the PAW is open, including after deformation and subtype changes.
- Where scaling rules or module integrations exist, other values are adjusted too. Test B9 Part Switch, ModularFuelTanks/RealFuels, Firespitter, InterstellarFuelSwitch, docking ports, and engine effects with your particular craft and mod combination.
- Crew capacity only increases if the part's IVA has enough seats. Stock pods do **not** gain usable seats just by growing.
- Scaling and morphing can affect attachment placement, collisions, docking alignment, and animations. Back up important craft before major edits.


**Mirrored face inclination:** With **Copy attached morph steps** enabled, the
attached face now copies each change in physical face slope (tilt angle) rather
than copying only raw tilt parameters. This accounts for face width/depth and
individual part X/Y/Z stretch, while preserving pre-existing angle differences.
The child's separate rigid rotation still moves it to follow the attachment.
If in-game angles disagree, set `debugLogChanges = true` in
`GameData/PartSculptor/PluginData/Settings.cfg` and compare the `mirrored face
inclination` entries in `KSP.log`.

### B9 mesh-switch attachment node modifiers (0.0.4.145)

When a B9PartSwitch subtype changes a stack attachment node using `SUBTYPE { NODE { name = ... position = ... } }`, PartSculptor reads the selected subtype's immutable `position`, optional `positionOffset`, and `size` as its native node data. Selectors support exact names, `*`/`?` wildcards, and B9 `/regex/` patterns. A subtype without a matching `NODE` override restores the original PART node position and size, instead of inheriting the prior stretched subtype. PartSculptor then applies its X/Y/Z stretch and any face morph without multiplying those changes on repeated switches or craft loads. B9 still owns node visibility (`node = ...`) and mesh selection (`transform = ...`): a `NODE` modifier moves/resizes an existing stack node, it does not create or enable it. Unlike older PartSculptor versions, valid NODE modifiers no longer disqualify otherwise morph-safe static mesh variants. Ambiguous or invalid NODE modifiers, and mesh-repositioning `TRANSFORM { ... }` blocks, remain unsupported for face morphing.

For example, ORANGES `oranges_NLSUS_interstage` has a stock `top` Y of `2.4885` in NLSUS-A and an override of `1.208` in NLSUS-B. With a PartSculptor Y stretch of 1.5 and no TweakScale, the expected positions are Y=3.73275 (A) and Y=1.812 (B). Both nodes should remain visible where B9's active mesh expects them. Test both switch directions, with and without a part attached to `top`.

### External attachment-node updates (0.0.4.138)

PartSculptor now remembers the native positions supplied by other part modules as
well as its own pre-morph and final deformed attachment-node positions. When a
compatible stock variant or B9 switch changes a node, it reapplies the current
stretch and face morph without treating its own previous morph as a new base.
The history is written into craft files and supports existing craft files that
pre-date the feature. Normal editor changes and load/flight startup repairs use
different movement rules to avoid moving a saved craft during initialization.
See `Tests/EXTERNAL_NODE_RECOVERY_0.0.4.138.md` for an in-game test plan.

## Troubleshooting

### Morph handles don't appear

Select the Morph tool and click the part. If the part can't be morphed, PartSculptor shows the reason, such as:

- the part doesn't have PartSculptor,
- its mesh can't be read,
- its collider type isn't supported, or
- a robotic or transform-switching module is present, or its part-switcher configuration is incompatible with face morphing.

The reason is also written to `KSP.log`.

If no reason appears but you still can't see handles, they may be behind the camera. Orbit or zoom until the part is in view; handles on long or offset parts appear even when the part's center is off-screen.

### In-flight fuel display shows the original upper limit

For a stretched tank, PartSculptor now refreshes the in-flight Part Action Window when it opens so the displayed maximum matches the live `PartResource.maxAmount`, including vessels launched with an already-correct saved capacity. Ordinary fuel consumption does not trigger UI rebuilds. If the number remains wrong, note whether you are viewing the part's right-click menu or a separate resource-monitor mod, and include the tank name and fuel-switcher modules in your report.

## License

- [License.md](License.md)

## Fuel/Part Switchers
There is support for the following part/fuel switchers:

- B9 Part Switch
- ModularFuelTanks
- RealFuels
- Firespitter
- InterstellarFuelSwitch
- Configurable Containers
- Cryo Tanks
- Simple Fuel Switch

There is custom code to work with the following:
- B9 Part Switch
- ModularFuelTanks
- RealFuels
- Firespitter
- InterstellarFuelSwitch

### B9PartSwitch and stretched tank capacities

PartSculptor uses B9PartSwitch's selected tank type and scaled `baseVolume` to
calculate the actual resource capacity. In the editor and on entering flight,
it reconciles B9-managed `PartResource.maxAmount` without changing the fuel
amount or refilling a partially emptied tank. Non-B9 tanks use the normal
resource-scaling path.

B9 `ModuleB9PartSwitch` fields `affectFARVoxels`, `advancedTweakablesOnly`
and `parentID` are accepted by the face-morph compatibility check. Repeated
`transform = ...` fields inside `SUBTYPE` may select between pre-existing static
meshes. B9 still owns which transform group is active; PartSculptor only deforms
the independently cloned mesh vertices and supported colliders.

### B9 `volumeAddedToParent` and face morphing

B9PartSwitch child switchers (`parentID = ...`) can set a signed
`volumeAddedToParent` on each `SUBTYPE`. PartSculptor scales this contribution
from its **original** value by the part's total X/Y/Z and face-morph volume
factor, just as it scales B9 `baseVolume`. For example, a subtype with
`volumeAddedToParent = -200` becomes `-250` at 1.25× volume, or `-100`
at 0.5× volume. Zero remains zero, and inactive subtypes are updated too.

Parent B9 tank resources are recalculated in the editor without changing their
fill percentage; in flight, capacities are reconciled without refilling or
emptying tanks. Values return to their native amounts at 1× geometry and are
preserved across subtype switches, undo, symmetry, and craft reloads. B9 remains
the owner of parent/child tank allocation.

### Procedural Geometry (experimental)

In the VAB or SPH, click the seventh editor tool marked **PG**, next to Stretch and Morph, then click a PartSculptor-enabled part. The Procedural Geometry panel appears beneath the editor widgets. Select **Add ring** to insert real vertices at a cross-section of the existing mesh. The panel shows the number of inserted visual vertices. Use the ring selector and enter **Height (%)** from 0 to 100 (measured along part-local Y; 0/100 resize the end faces), **X multiplier**, and **Z multiplier** (each 0.1–4.0). Select **Apply ring changes** to change that ring; **Remove ring** or **Clear all** to restore an earlier profile. Add up to six rings; changes are mirrored to symmetry counterparts and can be undone with Ctrl+Z. Ring errors, including a failed insertion or reaching the six-ring limit, appear in bold bright red in the PG panel.

All rings are displayed at once; the selected ring is highlighted, with smaller handles and a muted outline on other rings. Drag any ring handle to select and edit that ring directly, or use the panel selector. Each ring displays nine draggable handles: red X-side handles, blue Z-side handles, a green center handle for Y height, and four yellow corner handles for simultaneous independent X/Z resizing. Rotate the camera to see the ring plane at an angle if a corner cannot be dragged edge-on. Drag a handle to preview the outline; release to rebuild the mesh and collider as one undoable edit. Hold **Alt** before dragging a red, blue or yellow ring handle to tilt the planar ring about its center, like the Morph tool. A side handle tilts along one axis; a corner handle tilts along both. The green center handle moves the entire ring along local Y, with or without Alt. Hold **Shift** before dragging any red, blue or yellow handle to resize all eight perimeter handles together, preserving the ring’s X/Z aspect ratio, height and tilt. Both dimensions stop when either reaches its 0.1–4.0 limit. Alt takes precedence if both modifiers are held; Shift does not change the green center handle. The drag mode stays fixed until release. Escape or right-click cancels the preview. Rotate the editor camera if an axis is viewed end-on. Ring-center drags cannot cross neighboring rings.

**Individual vertices:** choose **Vertices** in the PG panel, click **Add vertex**, then click directly on a visible triangle of the selected part. A face insertion splits the triangle into three. Use **Add edge/ring vertex** and click within 14 screen pixels of a visible edge, including edges generated by procedural ring cuts, to snap the insertion onto that edge. Both adjoining triangles are split and separate material/UV seam attributes are preserved within the same mesh. Click between existing endpoints. The new vertex appears as a yellow handle with a white border when selected. Repeat Add vertex to insert more (up to 64 per part). Select a yellow vertex to display a red X, green Y and blue Z axis gizmo (84 pixels long per axis). Drag an arrow for single-axis movement, or drag the yellow handle in the part-local X/Z plane (Alt for Y). Hold Ctrl and click yellow handles to add or remove them from the selection. Selected vertices have white borders; the shared gizmo is centered at their average position. Drag any selected handle or the group center to translate the entire selection, or use the shared arrows to constrain movement. Click an unselected handle without Ctrl to replace the selection. **Select all visible** selects editable vertices on the current part (not inactive mesh variants); **Deselect all** or Esc clears the selection. Esc/right-click during a drag cancels it instead. Each group drag creates one undo checkpoint. Group motion solves for offset increments that account for overlapping soft influence and inherited subdivision movement, so selected handles translate equally. Ill-conditioned groups are rejected; reduce the radius or select fewer vertices. Enable **Soft selection**, enter a radius in part-local metres or use the synchronized slider, then click **Apply influence radius**. Radius entry and slider use at most three decimal places (0.001 m). The label, slider and compact numeric entry share one row, with the field sized for 0.000; larger values remain supported. Hover over the mode buttons, mirror choices, Soft selection or collision fallback toggle for help. The slider spans at least the part diagonal or 1 m and expands for larger typed values. Nearby vertices on the same visual mesh follow a smooth falloff; zero or disabled restores hard selection. The radius is saved with each vertex and applies to its total offset, so changing it can reshape an existing edit. Applying a radius with a group selected sets it on all selected vertices; the panel indicates mixed radii. Selection is editor-only and is cleared on part or vertex-topology changes. The handle previews the change; mesh, collider, affected attachment nodes and calculated volume update on release. Use **Delete selected** to remove the selected added vertices and rebuild topology from the native mesh, replaying remaining edits. **Clear vertices** restores ring-only topology; remove rings separately to restore native topology. Ctrl+Z restores deleted edits. Retained anchors keep their stored offsets but may change position when a supporting vertex is removed. Switch back to **Rings** for the existing ring tools. The two modes share a part's editable geometry but show different handles to avoid ambiguous clicks.

**Mirrored vertices:** in Vertices mode choose Off, X, Y or Z under Mirror plane (one plane at a time; off by default). X reflects across the plane perpendicular to local X, through the center of the active undeformed visual bounds; Y and Z work likewise. Insertion creates a corresponding editable vertex on the opposite native surface in the same undo operation, including edge/ring insertions. Select existing vertices and click **Create missing mirrors** to add counterparts (copies reflected stored offsets and radius). Dragging reflects the movement component normal to the plane and preserves tangential components; on-plane vertices are constrained to the plane. If both members are selected, the last-selected member drives the pair. Radius application and deletion include paired vertices. Mirror mode is an editor control, not saved; the individual edits are saved normally. Existing asymmetric offsets are not automatically equalized. Missing or nonmatching surfaces reject the operation; disable mirroring to edit asymmetric geometry. The normal 64-vertex limit includes counterparts. Ring controls are unchanged.

Individual vertex offsets now deform the collision meshes as well as the visual surface. Existing collider vertices sample the nearby edited surface; additional projected support points refine coarse colliders. Attachment nodes sample displacement and normal rotation from the nearest visible triangle; stack-connected parts follow moved nodes. The calculated volume uses the ratio of enclosed collision-mesh volume before and after individual edits, multiplied by the existing ring/face/axis volume factors. Mass, cost, stock resources, and supported tank switchers use the resulting multiplier. For convex colliders, PartSculptor builds a closed convex hull from the baseline and edited point clouds, independent of the native triangle winding or count. Dense hulls may be simplified to fit the convex budget. The volume ratio uses those hulls; nonconvex colliders retain signed tetrahedral volume. Inward dents that do not change a convex hull may not change capacity. Overlapping collider volumes are still approximate. Invalid or degenerate hulls are rejected before committing. Rejections and unexpected drag cancellations display a reason and log it to KSP.log. The ring tools retain their previous behavior. Edge insertion splits incident triangles within one mesh, including coincident indexed seam copies. Separate mesh objects are not welded. Original native vertices and ring-generated endpoints are not individually deletable. Retained anchors are reclassified after topology changes; ambiguous overlapping surfaces and invalid geometry are rejected. Each edit is associated with its original visual mesh, including the B9 variant where it was created; inactive variant handles are hidden. Vertex edits are propagated to compatible symmetry counterparts in their corresponding mesh-local coordinates. Test asymmetric mirrored parts separately.

**Surface-attached parts:** When editing supported mesh geometry in the editor, surface-attached children follow the closest point on the original visible mesh through face morphs, ring insertion/removal/movement and individual vertex changes (including soft selection). Their descendants follow the translation; child rotation and intentional offsets are preserved. This does not resize the child or require the face/node matching options. Regular scaling of sculpted parts uses the same mapping, with the existing XYZ movement as a fallback. Hidden mesh variants are excluded. Complex overlapping meshes or anchors far from the visible surface can be ambiguous; unsupported surfaces may remain unchanged. Loading a saved craft does not reapply these translations.

**Individual vertex collision fallback:** PartSculptor first searches usable colliders with matching activation/variant, choosing the nearest valid triangle. If none works, it searches other active colliders on the same part. Distinct B9 transform selectors are allowed in this second pass only when both objects are active and no common switch defines them as mutually exclusive. Inactive edits never affect an active alternative; unmatched inactive edits are deferred until that variant is activated. Disabled colliders, interaction triggers, surface-attachment helper colliders, invalid triangles and convex candidates without a valid closed baseline are excluded. Native body MeshColliders can be temporarily marked as triggers in the editor: matching enabled solid prefab colliders, or readable convex model meshes with conventional collider names (COL, Collider, Collision, MeshCollider), are retained for geometry deformation without changing their trigger or enabled state. Arbitrary trigger meshes are not promoted to physical colliders. On failure, search `KSP.log` for `PG collision fallback` and `PG collision inventory` to see the visual mesh, candidate paths, variant, activation, distance and rejection reasons, including colliders not registered for deformation.

An experimental last resort can be enabled using **Generate vertex collision fallback (experimental)** in the PartSculptor Settings window. The same toggle is available in the Vertices panel below **Apply influence radius**, even with no vertex selected. It saves immediately and updates the Settings window if open. Apply or Save in Settings updates the preference for subsequent geometry operations without restarting; Cancel restores the opening preference, including any PG toggle changes made while the Settings window was open. The default is false, or the value of `generateVertexCollisionFallback` in `GameData/PartSculptor/PluginData/Settings.cfg` when no user override has been saved. Changes made in either location are saved in `UserSettings.cfg` and take precedence over the shipped configuration. If no usable native collider matches an active edited visual mesh, a bounded convex hull is built from that mesh before and after deformation. Only a successful preflight can create a private collider; flat/degenerate meshes are rejected. The volume ratio includes the generated hull, and attachment nodes use the same edited visual surface. The fallback collider is removed when no longer needed, including clearing edits and rebuilding clones. It does not replace or enable disabled native colliders. Generated hulls may overlap existing colliders or fill holes, and the volume ratio is approximate; verify physics and keep the setting enabled when loading a craft that relies on it. Unsupported collider types and unreadable native meshes remain rejected. This setting is not required for the automatic native-collider fallback.

Cross-sections interpolate linearly between the specified rings and any unmodified end face. A ring at exactly 0% or 100% replaces the corresponding implicit end profile, so shrinking or widening that ring changes the actual cap without leaving a lip. Existing interior rings, including older 99% rings, retain their saved heights; drag to the endpoint or enter 100% to reshape the cap. Triangle intersections create additional vertices, preserving UV channels, colors, tangents, normals, and submesh/material assignments. This is not full arbitrary topology editing: it cannot add or remove holes, change the number of sides in a surface, or edit animated/skinned/blend-shape meshes. For B9 switchers with exact, named static mesh alternatives, cross-section height is measured relative to each alternative's own Y bounds, avoiding deformation of a shorter variant's end. Regex/wildcard transform selectors and independent collision objects may require manual testing.

Generated visual and collision meshes are private to the part; originals and prefabs are never edited. Mesh collision proxies are recalculated; **convex body colliders use a separate closed convex hull for each interval between procedural rings and the end faces**, so a widened lower ring cannot bridge across a narrower middle ring. The first section retains the native collider; additional sections have separate child GameObjects with matching local frame, tag, layer, enabled and trigger states. With debugLogChanges enabled, search KSP.log for `PG ring section bounds` to check section extents, physics bounds and stock collider enumeration. Unchanged rings (X/Z = 1, no tilt, no individual vertex edits) only subdivide the visual topology; collision meshes remain unsliced until the profile actually changes. Very thin collision sections retry hull construction in normalized coordinates before point sampling. Each hull is bounded to 252 triangles (below Unity’s 255 limit); the total raw subdivided body triangle count no longer limits the number of rings. Individual vertex edits use the same section boundaries and their collision-volume correction uses the sum of section volumes. Nonconvex native mesh colliders retain their subdivided triangle surfaces. Each convex section still approximates concave geometry within that section; auxiliary colliders retain their original handling. Subdivided meshes must stay below 65,000 vertices. Some highly detailed or non-readable parts may reject this mode entirely. The ring shape-volume multiplier is approximated by integrating cross-section multipliers; the individual-vertex correction is calculated from signed tetrahedral volumes of the collision hulls or nonconvex meshes. On-screen volume/mass/fuel calculations use these factors, but unusual geometry requires in-game verification. Interior rings leave the end faces and their attach nodes unchanged. Endpoint rings also update the corresponding axial stack-node pose and size; only interior rings introduce collision section boundaries.

Ring parameters are saved as `PARTSCULPTOR_PROCEDURAL_RING` and individual vertex anchors and offsets as `PARTSCULPTOR_PROCEDURAL_VERTEX` in the craft. On editor or flight load, topology is rebuilt from the immutable native mesh before the existing face morph is applied. Test save/load, stock drag cubes/FAR, B9 subtype switching, symmetry and flight collision carefully.


### Launch placement diagnostics

Supported static parts restore saved mesh and collision geometry during `OnInitialize` in flight, before normal part initialization finishes, and recheck at OnStart and before part attachment joints. During the first 120 frames a maximum of four retries can restore missing or replaced procedural geometry. Saved ring and vertex edits remain intact on failure. B9, robotics, TweakScale, animated/deployable, wheel and launch-clamp geometry retain their existing initialization paths. This is a preventive change for incorrect stock ground placement, not a vessel teleport. Enable `debugLogChanges` and look for `[launch geometry]` in KSP.log; compare collider bounds and altitude before/after early restoration and at post-start, frame+10 and frame+60.

### Directional Stretch Y handle

The green Y handle points toward the mouse along the projected local Y axis. Dragging it stretches from that end while holding the opposite axial end in place. The selected direction is fixed until release or cancellation. Existing scale locks, limits and attachment movement still apply. A connected craft may translate along that axis to keep its joints intact; symmetry counterparts retain their normal scaling and attachment behavior.

### Export morphed parts (experimental)

In the editor PAW or All Controls, choose **Export morphed part...** and accept or edit the suggested `<original-name>_Morphed` internal name (a numbered suffix is used if needed). Use a unique internal name using only ASCII letters, digits, underscores and dashes (no spaces). The exporter saves a native `model.mu`, `part.cfg` and source texture copies under `GameData/PartSculptor/Exports/<name>/`. The Preview config, Export and Close buttons remain at the bottom of the dialog; scroll the form to review all module choices and messages. Export is disabled until required choices and the name are valid. Restart KSP to load the new part. Current visual geometry, active colliders, transforms, resource quantities/capacities, attachment nodes and baked mass/cost are exported at native scale 1. Existing export folders are never overwritten.

**Use original part cfg as the basis** reads the matching literal `PART` block from the original on-disk config instead of the loaded (patched) config. The default remains the loaded config. The original source is located using `part.GetPartFilePath()`. Original-CFG mode hides module removal and IVA removal controls, copies original functional MODULE definitions unchanged, and omits baked scaling/sculpting modules. Patch-only modules are not copied. Switching back to the loaded config restores module review. Live geometry, nodes, resources, mass and cost are still baked. Model-effect and unsupported-section confirmations remain available. Original modules may refer to animations or transforms not included in the static model; test their behavior after export. If the original file is missing or has no unique matching PART block, the dialog reports the problem and retains the previous source. ModuleManager patches can still match the new part at restart. Original comments and formatting are not copied.

**Preview config** opens an editable, scrollable in-game window containing the generated `part.cfg` for either config source. **Save** retains the text for the current export session without writing files; **Cancel** discards only the current preview changes. Reopening the preview shows previously saved edits. **Reset to generated** restores the current generated config in the editor; Save accepts that reset. Export writes the saved text, including comments, unchanged. Keep the generated internal name, MODEL path, native scale, and positive mass. If the generated config changes after saving edits, export requires a fresh review/reset rather than silently replacing the edits. Changes to module definitions do not automatically recalculate mass/cost or change the exported model. Full functional validation requires KSP.

New morphed and welded exports no longer include `ExcludePartSculptor` or `PartSculptorBakedExport = true`. Baked sculpting state is not copied; eligible exported parts receive a fresh `ModulePartSculptor` from ModuleManager on restart. To opt out manually, add `MODULE { name = ExcludePartSculptor }` (with normal ConfigNode line breaks). Older exported configs are not rewritten, and the legacy flag remains supported.

Normal mode supports static parts and a limited set of stock modules. If any module cannot be exported, the dialog automatically shows a list of individual module instances with reasons. Unsupported modules are initially checked for removal and must be removed before exporting. Supported modules are retained unless checked. Use Review modules to make optional removals; freezing model effects, omitting unsupported config sections and removing IVA/crew capacity are separate choices. The original part is unchanged. Retained modules may depend on removed features; test the new part. Animations, skinning, effects, custom shaders and runtime-only textures are not exported. See `Tests/MORPHED_PART_EXPORT_0.0.6.3.md` for scope and manual testing. Only redistribute source textures/models if their licenses allow it.

### Weld parts (experimental)

**Choose a hatch:** If the reference part has an eligible hatch, it is retained automatically (prefer its supported stock primary airlock), and no hatch list is shown. Otherwise the welding window lists eligible hatches on other selected parts. A single hatch is selected automatically; multiple hatches require a choice before preview or export. Each entry has a compact checkbox and a plain wrapping label identifying the source part by its vessel-list number, title and hatch hierarchy path. If there are no hatches, none is added. The other airlock trigger colliders and tags are omitted from the new MU, while visual meshes and ladders remain intact. Changing the available hatch list invalidates the previous selection and saved preview. Static snapshots omit EVA triggers as before. Source vessel hatches are never modified. Re-weld older parts to apply the change, and test EVA access and hatch clearance in flight. New welded parts are saved to `GameData/PartSculptor/ExportedPart/VAB/<name>/` or `GameData/PartSculptor/ExportedPart/SPH/<name>/`, depending on the editor used. Both locations and legacy `Exports` welds are available in Manage welded parts; all part names must remain globally unique. Existing exports are not moved. Single-part morphed exports still use `Exports`. Experimental insertion and subassembly export use the actual new weld directory. The first **Weld parts...** attempt of each KSP session opens a centered modal experimental-welding notice. Read the notice, check **Select this toggle to acknowledge reading this**, and click **OK** to proceed. Acknowledgment lasts only until KSP exits; it is not written to disk. For development, create an empty `GameData/PartSculptor/debug.txt` to bypass the first-use notice. Remove the marker to restore normal behavior; it does not record acknowledgment or bypass separate per-weld warnings. Switching editor scenes does not reset it. The separate per-weld functionality warnings still apply. Localized text is in `GameData/PartSculptor/Localization/en-us.cfg`. Every newly welded `part.cfg` includes a PART-level `modVersion` field and a `version` field in its `Welded` module, both recording the four-component AssemblyVersion of the running PartSculptor DLL. The current version replaces inherited or manually edited values; existing exports are unchanged.

Invalid weld names are shown in bright red. Open **Manage welded parts...** from the welding window or Vessel Inspector to list verified welded exports and permanently delete their folders after confirmation. Ordinary exports are not listed. Deleted parts remain loaded until restart; craft and saves using them may become unloadable. After welding, the completion screen shows a large amber restart message and **Restart game...** / **Close**. Restart requires confirmation; save your craft first. The restart helper waits for KSP to exit before launching the current executable directly (launcher arguments are not carried over). Welded descriptions append the GURU tools warning and issue URL.

The static MU exporter compares live colliders to the original part prefab using the transform path (including duplicate sibling names) and collider type/ordinal. An enabled solid prefab match can restore a temporary editor trigger to solid in the output, using the live geometry. If no active solid remains, supported disabled colliders on active model objects with solid prefab matches may be recovered; inactive variants and replaced native morph primitives are not revived. Interaction volumes are never promoted to solids, and surface attachment helpers are omitted. A missing visible mesh and a missing solid collider now produce separate errors. On geometry/collider validation failure (or with debugLogChanges enabled), search KSP.log for `Export collider:` to inspect every owned collider's path, type, state, prefab match and export decision. This work runs at export, not during GUI rendering. Ordinary colliders outside the model hierarchy are not exported; functional welded EVA triggers are an exception. The exporter does not synthesize an arbitrary hull when no reliable body collider can be identified. **Welded EVA access:** Functional welds preserve Airlock and Ladder tags and trigger colliders on KSP layer 21 (Part Triggers). Editor-disabled EVA triggers can be recovered using explicit live trigger tags, the stock primary hatch reference, or an enabled matching prefab trigger. A separate owned-collider pass captures active triggers outside the model hierarchy, or the stock-selected inactive hatch if no active hatch was found. Only its collider and transform chain are written; inactive visual geometry remains excluded. The Welded module checks the stock Part.airlock reference after startup and repairs it only from an active, enabled Airlock trigger belonging to that part. Static welds omit EVA triggers. Search KSP.log for `[weld-eva]` and re-export older welds to regenerate their MU. EVA still requires an unobstructed hatch. Verify the FL-T400 on a Mk1-3 in-game.

Welding caches the connected-part list, eligibility, row labels and selection adjacency. Editor changes trigger a coalesced refresh; a one-second fallback catches silent changes. Selection changes are handled immediately. Reopen the dialog to include newly added parts. Preview and export still validate live parts.

In the editor, open **Weld parts...** from the reference part's PAW or All Controls. Select two or more connected parts, or use Select branch / Select all. Only parts adjacent to the selection can be added individually. Removing a connecting part also deselects any disconnected branch. Detached parts are excluded. Procedural parts (including PartSculptor-generated parts), Infernal Robotics parts and stock Breaking Ground robotics parts are not weldable, even with Remove functional modules enabled. Blocked parts are disabled and labeled in the selection list; parts beyond a blocked joint cannot be included through it. Ordinary parts edited with PartSculptor remain eligible. The reference part defines the new part's origin and orientation. Acknowledge the warning for functional parts, optionally edit Preview config, then Export welded part. The suggested unique name ends in `_Welded`. Restart KSP to use the new part from the reference part’s category (or the first available category); the original vessel is not replaced or modified.

**Save as subassembly instead of a regular catalog part (experimental):** select this option in the welding dialog, export, then click **Insert subassembly (experimental)** before restarting. The underlying exported PART remains in GameData with `category = none` and `Welded.subassemblyOnly = True`; the stock Subassemblies menu in the current save receives a one-part `.craft` file. Keep the export folder: subassemblies reference the part definition and are not independent models. The temporary one-part craft is initialized through stock ShipConstruct.LoadShip before saving; the current editor vessel is not replaced. Existing subassembly names are not overwritten. Look for `[weld-live] subassembly phase:` to identify a failing step. If the save fails, the export is retained; change the category to a regular category and set `subassemblyOnly = False` in `part.cfg` before restarting to recover the part as a normal catalog entry. Janitor’s Closet compatibility indexes new runtime parts using its existing scanner (no dependency or filter bypass), so they can pass its mod, size, resource and module filters if enabled. See `[weld-live] JanitorsCloset indexed` and `[weld-live] subassembly saved` in the log.

The exported model contains each selected live mesh and collider in its original relative pose, with one shared material/texture table. Dry mass and cost bake enabled modifiers whose modules are not retained; retained modules compute their own modifiers at runtime; resources are summed by name, with flow disabled if any source of that resource had flow disabled. The new config uses the reference part's tech node, combined entry cost, dry-mass-weighted center of mass, conservative structural limits from the source configs, and fresh drag settings. Internal attachment nodes are omitted; remaining stack nodes have unique IDs and reference-local positions/orientations. One external or unused surface-attachment node is retained (reference preferred); multiple external surface nodes are rejected.

Functional module definitions from the loaded source configs are retained by default, except baked scaling/sculpting/variant modules; unmapped runtime modules are omitted. Crew capacity is summed, and one original INTERNAL reference is retained (reference part preferred, otherwise first selected IVA). Other IVAs are not welded; seat counts or IVA placement may not match. A warning requires acknowledgment for parts with functional modules or crew/IVA. Warnings and the static-snapshot toggle list only features actually present in the selection; IVA is mentioned only when an INTERNAL reference exists. The static-snapshot toggle restores geometry-only behavior. The MU is mostly a static model snapshot: supported ModuleAnimateGeneric transform clips are exported experimentally, but other animation clips, embedded model effects and inactive model objects are not exported, and named transforms, external node IDs, module dependencies and mass/cost modifiers may need manual repairs. Retained functionality is experimental, not guaranteed. Enabled skinned meshes are baked in their current editor pose during welding using Unity’s `SkinnedMeshRenderer.BakeMesh`, with their materials and local transforms preserved in the static MU. Disabled skins and inactive objects are skipped. Bones and skin animation are not preserved; retained functional modules that depend on them may require removal. Baking does not create a solid collider. Non-convex moving colliders, non-unit part-root scale, and unsupported textures remain unsupported. External surface children are not exported unless selected; existing vessel attachments are not automatically remapped. Review the generated configuration before exporting. The existing single-part export workflow is unchanged.


Welding builds the PART configuration from all selected loaded configs. The reference part supplies title and description; other textual/repeated fields use the first supplying config. Numeric fields use the lowest supplied value, including entryCost; mass, cost, crew and live resource amounts/capacities remain additive. Missing fields are ignored except standard safety defaults. MODEL, attachment nodes and center of mass are regenerated, and stale geometry-specific config sections are omitted. Resource metadata comes from the first matching RESOURCE config.

### Limitations
- B9PartSwitch resource and `TEXTURE` changes are supported. `transform`/`baseTransform` inside `TEXTURE` select renderers; `transform = ...` directly inside `SUBTYPE` toggles pre-existing static model variants and is also supported. All existing variant meshes, including inactive ones, are morphed. Nested `NODE` modifiers that move/resize existing stack nodes are now supported (position, positionOffset, size, exact/glob/regex node names). Nested `MODULE` blocks under B9 subtypes are ignored by the face-morph safety checker and left to B9. Nested `TRANSFORM` blocks that move/rotate/scale model geometry, separate `node = ...` visibility switches, and `MATERIAL` blocks remain unsupported for face morphing. Unrecognized B9 fields with numeric scalar or numeric-vector values are rejected, while unknown nonnumeric fields are allowed by the compatibility-value filter; unrecognized nested nodes remain rejected. For variant models with different geometry, verify the full set of meshes, collision shapes, attachment placement, and flight behavior in-game.
- Procedural Parts (`ProceduralPart`) are not supported.  The ModuleManager patch that adds `ModulePartSculptor` skips any part that already has `ModulePartSculptor` or contains `ProceduralPart`.
- The automatic ModuleManager patch also skips parts containing `WingProcedural`, `SmartTankPart`, `DiameterMatcher`, or `TextureDefaulter`. These parts do not receive `ModulePartSculptor` automatically.

- Modular Segmented SRBs: automatic injection skips parts with a `MODEL` path under `ModularSegmentedSRBs/`. Existing module-based exclusions remain. For parts using legacy `mesh =` rather than `MODEL`, verify the loaded ModuleManager cache and add an explicit part-name exclusion if necessary.


**Animated welds (experimental):** Compatible `ModuleAnimateGeneric` definitions with matching clip names, settings, durations and wrap modes are consolidated into one controller and one native MU clip driving all matching source models. Different definitions retain independent controllers, unique clip names and animation layers. The registered live animation state name is kept unless an independent clip collides or the name is unsafe for a CFG value; the same final name is written to the MU clip and ModuleAnimateGeneric.animationName. Experimental insertion checks actual native MU animation state names before compiling, and normal part startup logs the same check. Clip resolution uses the unambiguously matched live ModuleAnimateGeneric controller, stock animator lookup and registered state names (including renamed clips). [weld-animation] logs configured and live names and clip candidates. The exporter samples the live legacy clips on temporary transform-only hierarchies, writes position, quaternion rotation and scale curves relative to the welded model root, and preserves eligible active moving colliders. Source parts and animations are never changed. Each linked `ModuleCargoBay` retains its own shielding region and radius; its lookup center is rotated/translated into the welded part frame, its surviving attachment-node IDs are remapped, and its zero-based `DeployModuleIndex` is recalculated after module consolidation. A bay using a named container requires an active, unambiguous exported collider. Unsupported or unresolved animation bindings fail export rather than produce missing clip names. Sampling approximates original keyframes and is intended for rigid door/transform animations; skinned, material/light/audio curves, animation events and activation-dependent inactive geometry are not supported. Mixed transform/material clips lose their non-transform channels. Inspect the generated config and test deployed geometry, drag cubes, and each bay’s shielding in KSP; other animation modules and post-export ModuleManager changes are not automatically repaired. Static welds and ordinary single-part exports are unchanged.

**Welded variants and engine effects:** Each source model is wrapped in `welded_part_<partName>_<index>` (zero-based index, internal part name); child transform names remain intact except for necessary binding collision remaps. Welding uses only the actual active GameObjects of each live editor model (`activeInHierarchy`), with enabled renderers. Inactive objects and all descendants of inactive parents are omitted. No stock variant or B9 subtype definition overrides live visibility or substitutes a material template. Materials come from the live renderer, including supported texture/UV property-block overrides. Each source has its own material snapshot cache. `KSP.log` records `[weld-variant]` entries identifying actual exported meshes, vertex counts, materials and textures. Stock variants and recognized visual B9/Firespitter/Textures Unlimited switches are baked rather than retained, so they cannot select a different model on reload. B9 resource-only switchers remain subject to the existing module-retention rules. Texture-only property-block overrides are supported; arbitrary custom shader/color overrides and unsupported runtime textures are not guaranteed. With functionality retained, the selected source config's `EFFECTS` stanzas are copied, combining matching headers; colliding effect names and effect transforms are remapped along with module references, while identical definitions from repeated engines are retained once. Static welds omit these stanzas. Embedded MU particles, other animation types, legacy effects and custom effect modules may still require manual repair. Test the welded part after restarting KSP.

**Experimental welded-part insertion:** Successful runtime registrations, including the compiled part and editor icon, are retained for the KSP session. On return to the VAB/SPH (including revert), PartSculptor checks the registered entries and refreshes the new editor catalog. Research and purchase restrictions still apply. If a part remains missing, include `[weld-live]` lines from Player.log with the zipped export in a bug report. Restarting KSP loads the disk export normally.

**Parachute welding limitation:** Functional welds containing stock ModuleParachute or RealChute modules are blocked because the static MU exporter does not preserve deployment animation clips or inactive canopy geometry. Keep working parachutes separate from the welded selection, or explicitly choose a static snapshot without functional modules. Preview edits cannot add a parachute module to a static weld. For existing welded parts, `[weld-parachute]` reports named canopy/cap transforms, deployment clips, null fields and the KSP IL around ModuleParachute.OnStart offset 0x1DE; with HarmonyKSP it also reports the actual call boundary and preserves stock exceptions. No deployment repair is performed. Existing welded parts can collect diagnostics without re-export.
