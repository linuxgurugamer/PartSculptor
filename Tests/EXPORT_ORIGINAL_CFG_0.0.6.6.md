# Original CFG export mode

Manual KSP checks:

1. Open export on a sculpted tank. Loaded CFG mode still shows module review, required removals and optional IVA removal. Set a removal, then select original CFG. The original path is displayed; all module and IVA removal controls disappear. Verify Export/Close remain visible.
2. Export from original CFG. Compare each original functional MODULE, including duplicate modules and nested nodes, against the exported CFG. They should be unchanged. Patch-only modules must not appear; baked modules are omitted and exactly one ExcludePartSculptor marker is included. Verify live dimensions, nodes, resources, mass/cost and model path.
3. Switch back to loaded CFG. The removal list returns with fresh defaults, rather than carrying choices over between sources.
4. Test a part with animations or unsupported sections. Original CFG still shows static-model warnings and requires applicable confirmations. Retained modules may not work with a static model.
5. Test an original file with multiple PART blocks, a missing file, and a modified file after selection. The source must be unique and stable. Check path resolution for absolute and GameData-relative source filenames.
6. Restart KSP and verify the exported part loads. Actual animation, module behavior and IVA compatibility are not guaranteed by retaining original module definitions.
