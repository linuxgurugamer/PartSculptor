# Attachment Matching

PartSculptor manages stack and surface attachment nodes, automatic stack-node size and face matching, mirrored morph steps, and post-load attachment restoration[cite: 1].

## Session Toggles and Defaults

Four editor-session toggles apply across the editor until you leave it, with initial values set in **Vessel Inspector → Settings**[cite: 1]:

* **Stretch children:** Also stretches attached descendant parts that support PartSculptor[cite: 1].
* **Match node sizes:** Automatically fits a newly attached stack part to the cross-section of the stack node it attaches to[cite: 1].
* **Match attached faces:** Off by default (independent of **Match node sizes**); when enabled, newly attached stack parts attempt to match their connecting face to a morphed parent, and live face-morph drags also update the touching end of an already-attached stack neighbor[cite: 1].
* **Copy attached morph steps:** Off by default; during live Morph edits, mirrors incremental changes onto the connected neighbor's touching end using matching visible sides while reversing tilt along the stack's Y direction[cite: 1].

## Face Matching and Mirrored Copy Behavior

### Match Attached Faces

* After morphing an end face, attaching a compatible PartSculptor part by a stack node reshapes the new part's touching face (width, depth, and tilt) to fit the four corners of the parent face within a `7.5%` closest-fit corner mismatch tolerance while leaving the far end unchanged[cite: 1].
* Existing craft are never re-morphed merely by loading them[cite: 1].
* **Live face matching:** With **Match attached faces** on, dragging an end-face handle (or resetting/canceling a drag) on an already-attached part updates its directly connected stack neighbor's touching face during the drag in either direction (parent-to-child or child-to-parent)[cite: 1]. Only the changed end face and its immediate stack neighbor are affected (never propagating to grandchildren), and symmetry counterparts are handled independently at each physical join[cite: 1].
* **Match face to parent now:** Available in a child part's PAW to retry a face match with current geometry even when automatic matching is off (and shows an on-screen explanation if unavailable)[cite: 1]. If both **Match node sizes** and **Match attached faces** are active, node-size scaling runs first, followed by face fitting[cite: 1].

### Copy Attached Morph Steps (Opposite-Side Mirror)

* Captures source and neighbor face values, relative axes, and orientation *before* movement so child rotation during a drag does not skew the mapping[cite: 1].
* Applies **relative** width/depth/offset increments on the same visible X/Z side (including rolled parts) while **reversing tilt along the stack's Y direction** (for example, lowering the right side of the primary face raises the right side of the connected face relative to that part)[cite: 1].
* Preserves pre-existing differences between the two faces and leaves the opposite end untouched (unlike geometric **Match attached faces**, which makes touching surfaces coincide and takes priority for new placements if both toggles are enabled)[cite: 1].
* Skips a neighbor—instead of leaving a gap—if mirroring cannot stay within `0.5%` of the smaller native face span (or `1 mm`), or would exceed Career, volume, or morph limits; undo, cancel, and reset apply reverse physical motion without cascading to grandchildren[cite: 1].
* **Alt-dragging on rotated children:** With **Copy attached morph steps** enabled, Alt-dragging a connected child's face compensates for child-body rotation so the drag direction stays consistent throughout the gesture[cite: 1].

### Matching Constraints

* Both nodes must sit near the model's Y end faces with compatible planar geometry[cite: 1].
* Surface/side attachments, unsupported colliders, major skew/rotations, un-reproducible joint offsets, large size differences outside `0.25–4` face limits, and Career/volume-restricted changes are skipped or left unchanged[cite: 1].

## B9 Subtypes, External Node Updates, and Surface Children

* **B9 mesh-switch attachment nodes:** For `SUBTYPE { NODE { name = ... position = ... } }` (supporting exact names, `*`/`?` wildcards, and `/regex/`), PartSculptor reads the selected subtype's `position`, optional `positionOffset`, and `size` as native node data, restores the original PART node position/size on subtypes without a matching override, and applies X/Y/Z stretch and face morphs without compounding across switches or reloads[cite: 1]. B9 retains ownership of node visibility (`node = ...`) and mesh selection (`transform = ...`)[cite: 1].
* **B9 attachment reloads:** When a B9PartSwitch length subtype was stretched, PartSculptor restores stack-connected parts to their saved attachment position after loading an editor craft (including late subtype node updates and intentional saved offsets), limited to initial craft loading[cite: 1].
* **External attachment-node updates:** PartSculptor stores native positions from other modules alongside pre-morph and deformed positions in craft data so compatible stock variant or B9 switches reapply current stretch and face morphs without treating prior morphs as a new base, using distinct movement rules for editor edits versus load/flight startup repairs (see `Tests/EXTERNAL_NODE_RECOVERY_0.0.4.138.md`)[cite: 1].
* **Surface-attached children:** In the editor, surface-attached children track the closest point on the original visible mesh across face morphs, PG ring/vertex edits, and part scaling (preserving rotation and intentional offsets, and following descendant translations without reapplying on craft load)[cite: 1].