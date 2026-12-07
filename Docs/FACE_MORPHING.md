# Face Morphing

Face morphing lets you reshape a part's two end faces in the VAB or SPH using interactive handles or numeric tilt angles, blending smoothly between the ends while preserving craft persistence and symmetry[cite: 1].

## Selecting and Using the Morph Tool

Select the **Morph** tool (the sixth editor tool) and click a compatible part[cite: 1].

* Eight **orange** handles control one end face and eight **cyan** handles control the other[cite: 1].
* Each end has four corner handles and four smaller handles halfway along its perimeter edges[cite: 1].
* Between the two faces, the part's shape blends smoothly from one to the other[cite: 1].
* Handles and their outline are drawn on top of other parts so you can reach faces covered by neighboring parts[cite: 1].
* You can also toggle **Show face morph handles** in the part's PAW, and use **Reset face morph** to restore the original shape[cite: 1].
* Press **M** while Stretch or Morph is active to switch between the Stretch and Morph tools[cite: 1].

## Handle Gestures and Modifiers

Hold modifier keys **before** clicking a handle—the drag mode is chosen when you press the mouse button and does not change mid-drag[cite: 1].

| Gesture | Result |
| --- | --- |
| Drag a corner | Resize the face in X and Z (see **Lock X/Z** below)[cite: 1]. |
| Drag an edge midpoint | Resize only X (left/right edge) or Z (front/back edge) when **Lock X/Z** is off[cite: 1]. |
| **Alt** + drag an edge midpoint | Tilt the face on the axis perpendicular to that edge[cite: 1]. |
| **Shift** + drag | Resize, snapping to the configured increment[cite: 1]. |
| **Alt** + drag | Tilt the face[cite: 1]. |
| **Shift + Alt** + drag | Move the whole face sideways (in the part's local X/Z plane) with snapping; size and tilt are unchanged[cite: 1]. |
| **Ctrl + Alt** + drag | Grow or shrink the face evenly from its center while keeping its width-to-depth ratio[cite: 1]. |
| **Ctrl + Alt + Shift** + drag | Grow or shrink evenly with snapping[cite: 1]. |
| **Esc** or right-click while dragging | Cancel the drag and restore the previous shape[cite: 1]. |
| **M** (while Stretch or Morph is active) | Switch between the Stretch and Morph tools[cite: 1]. |

### Handle Behavior Details

* **Midpoint and resize handles:** Midpoint resize handles follow the mouse along their permitted on-screen movement direction (including at oblique camera angles). With **Lock X/Z** on they move using the common face scale factor; with **Shift** snapping they move in the configured increments. A handle will not follow mouse motion perpendicular to its axis or beyond face size limits[cite: 1].
* **Edge handles vs. curved edges:** Edge handles control the same rectangular face geometry rather than independently deformable or curved edges, and each end face is controlled independently[cite: 1]. **Shift** snapping, **Shift+Alt** translation, and **Ctrl+Alt** radial resizing also work from midpoint handles[cite: 1].
* **Help panel:** A help box below the editor toolbar summarizes controls while the Morph tool is active[cite: 1].

> **Linux users:** Many desktop environments use Alt + drag to move windows, which prevents KSP from seeing Alt-based gestures. If tilt or translate doesn't work, change or disable that shortcut in your desktop's window settings[cite: 1].

## Lock X/Z and Snapping Increment

### Lock X/Z

* **On (default):** Corner and edge-midpoint drags resize width and depth together, keeping the face's current proportions (including with **Shift** snapping)[cite: 1].
* **Off:** Corners can resize width and depth independently, and edge midpoints change only their corresponding axis[cite: 1].
* **Lock X/Z** does not affect tilt, translate, or radial resize during face morphing, and procedural ring handles retain their existing Shift-drag behavior[cite: 1].
* Saved per part with the craft and copied by symmetry; set default behavior for new parts via **Vessel Inspector → Settings → Lock X/Z by default**[cite: 1].

### Snapping Increment

In **Vessel Inspector → Settings**, choose **Face morph snap increment** (**0.01**, **0.05** default, **0.10**, or **0.25**) and click **Apply** or **Save**[cite: 1]. This affects face morphing only; the Stretch gizmo always snaps in 0.05 steps[cite: 1].

## Numeric Face Tilt and Tilt Readouts

* **Numeric face tilt:** In the part's PAW (or All Controls window), pick **Top** or **Bottom** under **Tilt face**, enter signed **Tilt X (degrees)** and **Tilt Z (degrees)**, and click **Apply face tilt**[cite: 1].
  * Angles are absolute relative to the part's own face plane (not world/editor rotation) and account for existing face width/depth and part X/Y/Z scaling while preserving other face dimensions and offsets[cite: 1].
  * Unapplied entries do not deform the part; values exceeding the configured `maxFaceTilt` slope are rejected rather than reduced automatically[cite: 1].
  * Switching Top/Bottom reloads that face's current angles, and **Apply face tilt** runs through the normal face morph path so Copy/Match, symmetry, node movement, and **Ctrl+Z** undo remain supported[cite: 1].
* **Tilt readout:** The PAW shows **Bottom face tilt** and **Top face tilt**, the Morph help box shows both, and the drag tooltip updates live[cite: 1]. The first value is total angle in degrees from a flat face, followed by signed X/Z components (for example, `12.6° (X +12.6°, Z 0.0°)`), relative to the part's own axis and reading `0.0°` when flat[cite: 1].
* **Maximum face tilt (`maxFaceTilt`):** Configured in `GameData/PartSculptor/PluginData/Settings.cfg` (default `2.5`; valid range `> 0` to `4.0`; `0.75` restores the original restrictive limit; requires KSP restart)[cite: 1]. It is a dimensionless slope limit per axis—not a fixed degree cap—and also applies to attached-face matching and **Copy attached morph steps**[cite: 1]. Extreme tilts can distort geometry, colliders, or attachments[cite: 1].

## Persistence, Symmetry, and Connected Parts

* Morph shapes (offsets, tilt, and size) are saved with the craft and kept when duplicated or mirrored by symmetry[cite: 1].
* A duplicated part has independent geometry (later Morph edits to the original do not alter an Alt-copied part), whereas genuine symmetry counterparts follow the selected part's face settings[cite: 1].
* When you tilt a face in the editor, parts attached to its stack nodes move and rotate with those nodes around their attachment points, with child assemblies following as a group[cite: 1].
* For rotated parts and live face matching/copying behavior, see [ATTACHMENT_MATCHING.md](ATTACHMENT_MATCHING.md)[cite: 1].

## Supported and Unsupported Parts

* Supported on parts with readable static meshes and supported colliders[cite: 1].
* A `ModuleAnimateGeneric` module alone no longer blocks morphing, though skinned or dynamically regenerated meshes are unsupported and animation-driven transform movement may distort deployed geometry or misalign colliders[cite: 1].
* B9 Part Switch subtypes supporting resources, `TEXTURE` blocks (including `transform` / `baseTransform`), or `transform = someModelName` for pre-existing static model variants work across both active and inactive variant meshes[cite: 1].
* Nested `SUBTYPE { NODE { ... } }` stack-node overrides (`position`, `positionOffset`, `size`) are supported (reverting to the original PART node baseline when absent), while `SUBTYPE { MODULE { ... } }` blocks are ignored by the morph compatibility check[cite: 1].
* Nested `TRANSFORM { ... }` blocks that move/rotate/scale model transforms, separate `node = ...` visibility switches, and unsupported `MATERIAL` blocks are not supported[cite: 1].

Always verify collisions, attachments, and flight behavior on heavily morphed craft[cite: 1].