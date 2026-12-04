# Manual acceptance: connected static part merge

1. Attach two tanks and a radially attached structural part; stretch one tank, morph another, and rotate the radial part. Open Merge parts from a tank. Select only the tanks. Check the suggested unique name and confirm static merge.
2. Preview config: check combined dry mass, wet cost, resource amount/capacity, weighted center of mass, transformed external stack nodes, no joined internal nodes, a single surface node, scale 1 and ExcludePartSculptor. Save a title edit; reopen and confirm it persists. Cancel another edit. No files should exist yet.
3. Export, check model.mu/part.cfg/textures under GameData/PartSculptor/Exports/name. Restart KSP and compare original geometry, rotation and collider surface with the merged part. Check attachment at both ends. The original vessel should be unchanged. Test the same with a radial branch selected.
4. Try selection of disconnected parts, a deleted selected part, duplicate name, unsupported texture, unsupported collider, and an unconfirmed static merge. No partial directory should appear on failure. Verify multiple external surface nodes are rejected and that internal surface attachment nodes are removed.
5. Select a command pod or robotic part: confirm snapshot explicitly; verify no functional modules, IVA, animation or crew remain (except ExcludePartSculptor). Check that surface resources and attachments are correct. Do not assume functional behavior is retained.
6. Change selected parts or resource values after saving preview edits; if generated CFG differs, require Reset to generated and review. Confirm ordinary single-part export still works.

These checks require KSP and have not been executed by the offline runner.
