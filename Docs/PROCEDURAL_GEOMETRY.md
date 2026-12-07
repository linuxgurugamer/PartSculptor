# Procedural Geometry

Procedural Geometry (**PG**) is the seventh editor widget (next to Stretch and Morph) in the VAB and SPH[cite: 1]. It lets you insert cross-section rings and individual vertices that split mesh triangles, deform visual and collision meshes, and save profile parameters in craft files[cite: 1].

## Opening PG and Cross-Section Rings

Click the **PG** editor tool and select a PartSculptor-enabled part to display the Procedural Geometry panel below the editor widgets[cite: 1].

### Adding and Editing Rings

* Choose **Add ring** to insert vertices at a cross-section of the existing mesh; the panel displays how many visual vertices were inserted[cite: 1].
* Select a ring in the panel and configure **Height (%)** along part-local Y from `0` to `100` (`0` and `100` modify the end faces), **X multiplier** (`0.1–4.0`), and **Z multiplier** (`0.1–4.0`)[cite: 1].
* Use **Apply ring changes** to commit edits for the selected ring, or **Remove ring** / **Clear all** to revert earlier profile changes[cite: 1].
* You can add up to **six rings**; edits mirror to symmetry counterparts and support **Ctrl+Z** undo[cite: 1].
* Ring errors (such as failed insertion or reaching the six-ring limit) appear in bold bright red in the PG panel[cite: 1].

### Ring Gizmo Handles and Modifiers

All rings render simultaneously, highlighting the active ring while showing smaller handles and a muted outline on other rings[cite: 1]. Each ring provides nine handles:

* Red handles for X sides[cite: 1]
* Blue handles for Z sides[cite: 1]
* One green center handle for Y height (which cannot cross neighboring rings)[cite: 1]
* Four yellow corner handles for simultaneous X/Z adjustments[cite: 1]

Drag a handle to preview the outline and release to rebuild the mesh and collider as one undoable step (or press **Esc** / right-click to cancel the preview)[cite: 1]. Modifiers when starting a drag:

* **Alt** + red, blue, or yellow handle: tilts the planar ring around its center (one axis for side handles, both for corner handles); green center handle moves along local Y with or without **Alt**[cite: 1].
* **Shift** + red, blue, or yellow handle: resizes all eight perimeter handles together while preserving X/Z aspect ratio, height, and tilt (stopping at the `0.1–4.0` bounds)[cite: 1].
* **Alt** takes precedence over **Shift** if both are held; **Shift** does not alter the green center handle[cite: 1].
* Rotate the camera if a plane or axis is viewed edge-on/end-on[cite: 1].

## Individual Vertices, Soft Selection, and Mirroring

### Adding and Selecting Vertices

Switch to **Vertices** in the PG panel[cite: 1]:

* Click **Add vertex** and click a visible triangle on the part to split it into three triangles[cite: 1].
* Click **Add edge/ring vertex** and click within 14 screen pixels of a visible edge (including procedural ring edges) to snap onto the edge and split both adjoining triangles while preserving material/UV seam attributes within the same mesh[cite: 1].
* Up to **64 vertices** can be added per part; selected vertices appear as yellow handles with white borders and an 84-pixel red/green/blue X/Y/Z axis gizmo[cite: 1].
* Drag an axis arrow for single-axis movement, or drag a yellow handle in local X/Z (**Alt** for Y)[cite: 1].
* Use **Ctrl+click** to add/remove handles in a multi-selection (centered at average position; dragging any selected handle or group center moves the group together, solving for overlapping soft influence and inherited subdivision offsets), **Click** without **Ctrl** on an unselected handle to replace selection, **Select all visible** for active-variant editable vertices, and **Deselect all** or **Esc** to clear selection (**Esc** or right-click during a drag cancels the drag)[cite: 1].
* Use **Delete selected** to remove selected added vertices and rebuild topology from the native mesh while replaying remaining edits, or **Clear vertices** to return to ring-only topology[cite: 1].

### Soft Selection

* Enable **Soft selection**, enter a radius in part-local metres (up to three decimal places, `0.001 m`) or use the synchronized slider (spanning at least the part diagonal or `1 m`, expanding for larger values), and click **Apply influence radius**[cite: 1].
* Zero or disabled soft selection uses hard selection; radius is saved per vertex and applies to its total offset (with the panel noting mixed radii across a selection)[cite: 1].
* Selection state is editor-only and clears on part or topology changes[cite: 1].

### Mirrored Vertices

* In **Vertices** mode, choose **Off**, **X**, **Y**, or **Z** under **Mirror plane** (one plane at a time, off by default; X/Y/Z reflect across the plane through the center of the active undeformed visual bounds)[cite: 1].
* Inserting a vertex creates its counterpart on the opposite native surface in the same undo step; **Create missing mirrors** adds reflected counterparts for selected vertices (counting toward the 64-vertex limit)[cite: 1].
* Dragging reflects movement normal to the mirror plane, preserves tangential movement, constrains on-plane vertices to the plane, and lets the last-selected member drive the pair if both are selected[cite: 1].
* Mirror mode is an editor control (not saved), and missing/nonmatching surfaces reject the operation[cite: 1].

## Colliders, Volumes, Attachment Nodes, and Craft Persistence

* **Ring interpolation and sections:** Cross-sections interpolate linearly between rings and unmodified end faces (`0%` or `100%` replaces the end profile; existing interior rings such as `99%` keep their saved heights)[cite: 1]. Convex body colliders split into separate convex hulls (capped at 252 triangles each) per interval between rings so widened lower rings do not bridge across narrower middle rings[cite: 1]. Unchanged rings only subdivide visual topology; subdivided meshes must stay below 65,000 vertices[cite: 1].
* **Individual vertex collision and volume:** Vertex offsets deform matching colliders (building convex hulls for convex colliders and using signed tetrahedral volume for nonconvex colliders) and update attachment nodes from the nearest visible triangle[cite: 1]. Volume ratios multiply existing scale/morph/ring volume factors for mass, cost, stock resources, and supported switchers[cite: 1].
* **Collision fallback:** PartSculptor checks matching active/variant colliders first, then other compatible active colliders (avoiding mutually exclusive B9 switches, disabled colliders, triggers, or surface-attachment helpers), and logs diagnostics under `PG collision fallback` and `PG collision inventory` in `KSP.log`[cite: 1]. **Generate vertex collision fallback (experimental)** (in Settings or the Vertices panel, controlled by `generateVertexCollisionFallback` in `Settings.cfg` and saved in `UserSettings.cfg`) can generate a bounded convex hull fallback when no usable native collider matches an edited visual mesh[cite: 1].
* **Surface-attached parts:** Surface-attached children follow the closest point on the original visible mesh across face morphs, ring edits, and vertex edits (including soft selection) in the editor, preserving child rotation and intentional offsets (not reapplied on craft load)[cite: 1].
* **Save/load and launch placement:** Rings save as `PARTSCULPTOR_PROCEDURAL_RING` and vertices as `PARTSCULPTOR_PROCEDURAL_VERTEX`, rebuilt from the immutable native mesh before face morphs on load[cite: 1]. In flight, supported static parts restore procedural geometry during `OnInitialize`, recheck at `OnStart` and before attachment joints, and allow up to four retries within the first 120 frames (log `[launch geometry]` with `debugLogChanges` enabled)[cite: 1].

## Limitations

* Cannot add or remove holes, change the number of sides in a surface, or edit animated, skinned, or blend-shape meshes[cite: 1].
* For B9 switchers with exact named static mesh variants, ring height is measured relative to each variant's own Y bounds; regex/wildcard selectors and independent collision objects may need manual verification[cite: 1].
* Complex overlapping meshes, anchors far from the surface, or non-readable/high-detail parts may reject or limit PG edits[cite: 1].