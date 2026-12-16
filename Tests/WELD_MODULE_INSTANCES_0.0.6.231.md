# Per-part module selection (0.0.6.231)

Editor smoke tests (requires KSP 1.12.x and this mod's dependencies):

1. Select a connected assembly with two identical parts containing a reaction wheel or another mergeable module. Open Modules. Confirm the default is the existing grouped view.
2. Enable **Advanced mode (show modules for each selected part)**. Each selected physical part has its own numbered heading. Each occurrence of a module name has a separate numbered row. Use the filter by module or part title and clear it again.
3. Ignore one reaction wheel on only one part. Check that the other part's row remains unignored. Preview the part config; its consolidated torque should reflect only the retained source module. Disable the display toggle and verify the grouped final totals. Re-enable and verify the individual selection persists.
4. Use a part containing two same-name, distinct module definitions (e.g., distinct experiments). Ignore the second. Check that the first config definition is still present, and restore the second. Confirm that the source craft's modules are not changed.
5. Select two inventories and choose Merge welded cargo volumes. Ignore only one inventory. Preview, check the remaining inventory slots and volume, save the preview and export. Repeat using Use largest single inventory.
6. Use a supported animated cargo bay or docking port. Ignore a preceding nondependent module; verify the retained module index still addresses the correct controller. Ignore the dependent module before ignoring its provider, or restore the provider if the weld reports a missing reference. Confirm that no invalid provider index is silently accepted.
7. Verify red module errors are shown without new ignore toggles; an already ignored entry remains restorable. Required Welded metadata cannot be ignored. Confirm Clear ignored modules clears both per-type and per-instance ignores.
8. Try switching between original and patched config sources. Individual choices are cleared to avoid selecting the wrong occurrence after ModuleManager adds or reorders modules. Recheck source selections.
9. Try a saved manual preview. Changing an ignore choice invalidates the preview, and a changed definition of an individually ignored type cannot be accepted until the generated definitions are restored.
10. Export and reload a simple weld; verify retained module functionality in flight. The welded report should identify each ignored source part and occurrence. Existing welding eligibility rules still apply.

For 0.0.6.233 and later, verify each part starts expanded, its left-hand checkbox collapses only its module rows, and the Show/Hide modules for all parts buttons affect every selected part, including those hidden by the filter. Verify that expanding or collapsing sections does not alter individual module exclusions or invalidate a saved preview.
