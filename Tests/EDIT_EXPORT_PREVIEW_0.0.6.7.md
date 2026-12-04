# Editable export config preview

Manual KSP 1.12.5 checks (not run by the source-contract suite):

1. Morph a static tank. Open Export morphed part, accept the suggested name, and click Preview config. Check all fields, the model path, nodes, resources and absence of automatic exclusion markers. Verify no export directory or part.cfg was created by Preview.
2. Change the title and description, add a comment and adjust a resource capacity. Scroll through long config text, select/copy/paste and confirm the footer remains visible. Click Save. Reopen the preview and confirm the exact edits remain. Make another edit and Cancel; reopen and confirm the previously saved content remains.
3. Export. Compare the output part.cfg with the saved preview text including comments. Confirm the .mu and textures exist and the original part was unchanged. Restart KSP and check the exported part.
4. Repeat with original-CFG mode selected. Verify original modules are shown in the preview and the removal list remains hidden in the main dialog.
5. Try a missing brace, a second PART, wrong internal name, wrong model path, duplicate exclusion module, re-added sculpting module, nonunit scale or nonpositive mass. Save should fail with a useful message; no files should be created. Restore the text and save.
6. Save edits, return to the main export window, change the export name or change module choices so the generated config differs. Export should reject the stale saved config. Reopen Preview config, copy any edits to keep, Reset to generated, reapply edits and Save. Export again.
7. Close the main dialog or select/export another part. No edits from the previous session should carry over. Test with a small screen, stock and alternate skins, and long config files.

Validation is limited to config structure and required export invariants; arbitrary retained/added functional modules, their parameters, resources, and edited attachment geometry still need testing in KSP. The preview does not regenerate model geometry or recompute mass/cost from manual config changes.
