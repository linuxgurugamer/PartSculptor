# Weld window checks in the KSP editor

1. Select a tank as reference. Add a separator, a fuel tank beyond it, a crew pod and two inventory parts. Toggle the separator choice. Check that the highlighted parts, excluded reasons and included count agree across the window. Hidden parts must still appear in the omission confirmation.
2. Switch inventory modes and compare final slots and volume. Omit the IVA and check that the final crew count remains unchanged. Verify reference hatch priority.
3. Use a craft with repeated RCS modules. Ignore one occurrence, then a group. Check individual reasons and the final grouped counts. Restore the exclusions.
4. Trigger a blocking incompatibility. Check that the Errors tab explains why export is disabled. Advanced must filter warnings only. Check bulk deselection and reference part protection.
5. Save alternative fuel setups. Check initial amounts, capacities and free liters for each setup. Compare wet mass and cost to the initial loadout. Confirm that alternatives are not added together.
6. Edit the config, save and reopen Preview. Verify totals and final module counts. Reset to generated and cancel to preserve the edits. Reset again and save to remove the override and reopen fuel editing.
7. Change the craft with saved edits. Confirm export is disabled until stale edits are reviewed. Check warning acknowledgment and both export paths, including confirmation of omitted parts.

## Plan-based output in 0.0.7.12

1. Weld a tank, repeated RCS controllers and a crewed part. Ignore the first controller on one source. Preview, then export. Compare the ordered modules, nozzle names, effect groups, crew, inventory, resources, mass, cost and attachment nodes against the preview. Resolve title and description through Localization.cfg.
2. Save a manual description and an allowed config edit. Reopen Preview and export. Verify the edit, one versioned Welded marker and the selected warning and source comments. Reset and verify the original generated text returns.
3. Test a fuel setup that produces B9 tank definitions. Check FuelTankTypes.cfg and the switcher's tank references after restarting. Reject an over-volume edit and verify the last accepted setup remains. Verify a subassembly cannot introduce new tank types.
4. Export deployed and frozen panels, animated RCS and a sculpted ring. Reload and check clip paths, independent effects, frozen pose and collision. Check hatch selection and ladder reach with a Kerbal.
5. Change the vessel before confirmation. Check that stale export is blocked. Try an occupied name and check that the old files remain intact. Verify VAB and SPH MODEL paths independently.

## Preview Weld Report (0.0.7.16)

1. On the Weld tab, open Preview Weld Report and press Save for a report with a pending separator choice, then save another after excluding it. Verify that the paths under Logs/PartSculptor differ and the first report remains intact. Check the downstream exclusion reasons and stable source IDs.
2. Try an invalid name and a weld with errors. Saving should work without creating an export directory. Compare warning and error totals against the window with Advanced enabled. Check that hiding advanced warnings does not change the file contents.
3. Use several RCS controllers, including a repeated module with one ignored instance. Compare group sizes, effect names, original module slots and final counts to the preview. Confirm a valid plan ends with STATUS = READY TO EXPORT.
4. Save twice without editing. Compare the contents. Saving should leave the selection, revision, warning acknowledgment and preview unchanged. Check that a write error only produces a message in the report preview.
5. Open a long report. Scroll to the final status, then close without saving. Verify no new file appears, the Weld tab returns and any manual config edits are intact. Reopen, press Save and compare the file to the displayed snapshot.

## Switching export windows

1. Open a sculpted part export, edit the generated config and save it. Cancel a second edit and confirm that reopening the preview restores the first save.
2. Open welding on another part. Confirm the single-part dialog closes and the weld starts with its own name, options and preview. Check that the introductory notice blocks switching until dismissed.
3. Resize the weld window, open the report, then close the report. Confirm that the saved weld edits survive. Change selection and check that a stale preview requires a reset.
4. Switch back to single-part export. Verify that weld highlights clear and the single-part dialog retains its own size and position. Change configuration source and verify that prior edits clear.
5. Close each window with the title-bar X. Remove its owner or leave the editor while a preview is open and check that no dialog or input lock remains.
