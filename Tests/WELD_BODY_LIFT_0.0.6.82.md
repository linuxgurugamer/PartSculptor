# Welded body-lift startup regression

1. Weld a Mk1 command pod above a T400 tank; inspect both original and patched config modes. If the pod's `bodyLiftOnlyAttachName` refers to the consumed bottom node, the preview and saved part.cfg must omit the name and contain `bodyLiftOnlyUnattachedLift = False`.
2. Weld a pod with its body-lift node still exposed. Confirm the reference remains and points to its exact renamed stack node ID (without `node_stack_`). Confirm the flag is preserved.
3. Add an invalid `bodyLiftOnlyAttachName` to the editable preview; export and confirm the invalid reference is removed and the flag disabled. Valid edited IDs should survive. Confirm source parts and single-part exports are unchanged.
4. Existing weld: back up part.cfg; remove the invalid top-level name and set the flag false. Restart KSP. Launch with debugLogChanges enabled and SAS off. Confirm no `Part.CheckBodyLiftAttachment` exception and check Surface speed and vibration.
5. Check KSP.log for `[weld-flight] marker OnLoad` and/or `marker OnStart` (before readiness), then late physics samples. If neither marker entry is present, verify the installed DLL version and the `Welded` MODULE in ModuleManager.ConfigCache.

The fix changes the original attachment-dependent body-lift restriction when its attachment is gone. It does not alter collider geometry or repair existing files automatically. In-game verification remains required.
