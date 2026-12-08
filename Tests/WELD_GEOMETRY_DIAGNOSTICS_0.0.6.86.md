# Weld geometry diagnostics — 0.0.6.86

Reproduce the reported ReStock Mk1 pod / four T400s / T800 / Vector weld. Use the live Dark pod and 1.25 m Vector mount. Keep the active-object selection behavior unchanged.

1. Weld under a fresh name. Save the `[weld-source]` and `[weld-variant]` log lines. The source inventory includes inactive variants, while the exported entries include only active enabled renderers. Compare source mesh bounds, scale and renderer type against the exported mesh bounds (especially baked skins).
2. Restart KSP and place the newly welded part. Save the `[weld-loaded]` lines for the relevant part, including the loaded MODEL URLs, scales, modules, prefab and editor instance geometry at startup and after a short settling interval. Existing welded parts can also be placed without re-exporting to obtain loaded geometry diagnostics.
3. Keep the complete export directory (`part.cfg`, `model.mu`, textures and localization). If extra geometry appears only after loading, compare the loaded hierarchy and patched MODEL entries with the export. If it appears in the MU itself, inspect the individual serialized meshes and their transforms.

Expected source entries for the report: Mk1PodDark, Tank800_A, four Tank400_A, and the Vector B_Gimbal / Var_Common / Var_125 geometry; no active Mk1PodWhite or Var_25 geometry should be exported. The diagnostics are read-only and require no debug setting. This release is diagnostic, not a confirmed geometry fix. Unity/KSP runtime verification is required.
