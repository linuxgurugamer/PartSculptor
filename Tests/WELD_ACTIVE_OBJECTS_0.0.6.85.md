# Live active object welding (0.0.6.85)

- Weld an engine with its first variant selected. Confirm the engine bell is present and no inactive second-variant geometry is visible after restarting KSP.
- Repeat with the second variant selected, and two copies of the same engine using different variants. Compare each welded wrapper with its live source.
- Check a nested inactive parent with an activeSelf child, and active objects with disabled renderers. Neither should export visual geometry. Active mesh and skinned mesh renderers should export normally.
- Verify active model colliders, engine thrust transforms, EFFECTS and live material/texture selection. Existing disabled-body collider recovery is limited to active objects.
- Repeat after morphing, and in both original and patched config modes. Check that live objects are not activated, deactivated or assigned new materials during welding.
- Use a new export name and restart KSP. Search KSP.log for `[weld-variant]` and compare `exportedMesh=` paths and texture names against the visible source.

Source contracts are not a substitute for KSP runtime tests.
