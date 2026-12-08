# Weld thrust provider indices (0.0.6.77)

Superseded by the corrected all-module indexing in 0.0.6.78. See `WELD_THRUST_PROVIDER_0.0.6.78.md`.

In-game acceptance checks (not yet run):

- Weld two different engine parts with ModuleSurfaceFX (both source indices 0), separated by a non-engine part. In the generated preview, verify their indices are 0 and 1, ignoring every non-engine module, and their numbered thrust transforms match the engines.
- Weld two identical engines plus a different third engine. The identical engine definitions consolidate to index 0; their retained FX refers to 0 and the third engine's FX refers to 1. Check total thrust is still summed.
- Weld a two-mode engine with local indices 0 and 1 after a different engine. Verify that the two source indices remap to 1 and 2 and remain associated with the correct modes.
- Verify missing ModuleSurfaceFX indices are treated as 0 on the source part and written explicitly in the weld. Out-of-range or unparseable indices are not guessed and produce a report warning.
- Check both original and patched config modes. Indices count conditional engine definitions as present in generated CFG order; conditions which remove or reorder engines on load may require adjustment. Manual preview reordering requires reviewing provider indices as well.
- Export and restart KSP, then test surface effects on each engine. Check ordinary single-part exports and source vessel configurations are unchanged.
