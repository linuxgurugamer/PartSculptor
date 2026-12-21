# Weld cache checks in the KSP editor

Set a debugger breakpoint on WeldPlanBuilder.Build and watch the session revision and plan reference. Use a stable vessel with at least two included parts. Allow two seconds for the initial refresh.

1. Switch through Settings, Warnings and Weld. Scroll, move and resize the window and toggle Advanced. The same plan should remain current through repeated timed checks.
2. Select and deselect parts. Change the title, name, config source, inventory mode, a module exclusion and a fuel setup separately. Name and title edits wait for 200 ms of quiet. Other changes rebuild on the next eligible layout. Check that the preview agrees with the audit.
3. Change a B9 subtype, scale a part, deploy a panel and move a connected part. After each change settles, the plan should refresh and then remain stable. Check both the part list and geometry.
4. Save a manual config edit. Use Refresh modules without changing the ship. The saved edit should still be valid. Change the vessel while the preview is open. Saving the old preview should require resetting to generated first.
5. Try exporting with and without excluded parts. Expect a fresh build before file creation on both paths. Change the ship during the exclusion confirmation and verify that the previous confirmation cannot write files.
6. Open a different reference part and check that the previous plan, review state and live model snapshot have been discarded.

## Performance and invalidation checks for 0.0.7.14

1. Profile a large craft with repeated tanks and animated modules. Monitor WeldPlanBuilder.Build, RefreshWeldCache, ParseOriginalFile and SampleWeldGroup. After initial setup, idle for 30 seconds. Expect one-second live checks and a full fallback scan every ten seconds. Unchanged checks should neither rebuild the plan nor resample the clips.
2. Type a new title rapidly. Verify export is unavailable until the plan catches up. Confirm the last character appears in the preview. Drag a part and check that notifications between vessel scans do not each cause a plan build.
3. In a test installation, use two different PART definitions from the same file and several instances of each. Confirm one parse per file per cache lifetime and independent module exclusions. Check that changes in one instance do not propagate to others.
4. Update a source file, then remove and restore it. Check for invalidation, an unavailable-source error in original mode and recovery. Replace a file with equal size and timestamp and use Refresh modules. Check that export independently detects a changed output even before the next poll.
5. Verify that changing config source, switching B9 subtypes and previewing a subassembly retain their expected results. Repeat the live insertion test after export.
