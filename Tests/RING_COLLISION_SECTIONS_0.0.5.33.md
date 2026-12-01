# Procedural ring collision test

1. Put a stock cylindrical fuel tank in the VAB and select PG Ring mode.
2. Add a ring, move it near the bottom (10%), and Shift-drag it out to 2x.
3. Add an unchanged 1x ring near the top (90%), then a third at 50%.
4. With collision visualization or a radially attached part, check the side at the lower, middle and upper heights. The middle and top should have the original radius, not a convex envelope from the wide ring to the top. Four solid hull sections are expected for a body collider spanning the full height. With debugLogChanges enabled, inspect `PG ring collision:` entries.
5. Move the middle ring, remove it, clear all rings, and undo/redo. Check for stale or duplicate colliders. At reset the original collider/proxy path should be restored.
6. Save/reload, Alt-copy, and use symmetry. Check that each instance has private collision meshes and that KSP's editor trigger/enabled flags are preserved. Switch B9 alternatives, if applicable.
7. Launch a fresh craft, test collision/ground contact and quicksave/reload. Test additional individual vertex edits and their undo. Test both the normal model-body mesh and primitive proxy paths.

Offline tests check source wiring and a numerical reference profile. They do not exercise Unity PhysX, KSP collider caches, or joint behavior. Segment hulls approximate concavity within each band and may overlap if extreme tilts or individual vertex edits fold the shape. Hull generation errors are rejected during preflight. No change to the analytical ring volume multiplier; the individual vertex correction uses the sum of section hull volumes.
