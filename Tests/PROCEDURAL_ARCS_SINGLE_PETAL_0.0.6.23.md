# Manual acceptance: arcs and individual door petals

- Select Arc in Shapes. Default: 2 m centerline, 0.5 m width, 0.1 m thickness, 90° horizontal bend, 0° vertical bend, 24 segments. Verify thumbnail, preview, material volume, and that only arc-specific fields appear.
- Instantiate a horizontal arc. Inspect both end nodes (outward tangents), collision surfaces and grey material. Repeat with horizontal=0 and vertical=90, then both angles nonzero. Negative angles reverse direction. Zero angles produce a straight rectangular strip. Connect end nodes of two arc parts, save/reload and launch.
- Try an overly thick strip or too few segments for a large bend. Confirm a descriptive error and disabled instantiation. Check combined curves for possible self-intersections before use; arbitrary collision between nonadjacent cells is not detected.
- Select triangle doors with 2 and 3 petals and generate each petal number as a separate named part. Verify one hinge and one moving mesh per part. Repeat for dome petals. Preview/edit config; ensure one hinge axis is saved. Assemble complementary petals manually and verify their hinge movement and colliders in editor/flight. Save/reload and test the generated model after restarting KSP.
- Check circle, square, octagon, quarter/half-cylinder doors and ordinary hemisphere stack-node directions remain unchanged.

Arc combined bends use midpoint-integrated yaw/pitch, so centerline length is approximate for compound curves; pure single-axis bends have exact circular stations. Arc collision sections are convex and visuals use the same hull faces. The generator does not perform global self-intersection tests. Unity/KSP runtime tests and compilation require the local development installation.
