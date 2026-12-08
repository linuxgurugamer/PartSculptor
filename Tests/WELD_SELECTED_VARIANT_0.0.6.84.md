> Superseded by [live active object welding](WELD_ACTIVE_OBJECTS_0.0.6.85.md). The variant-inference behavior below was reverted in 0.0.6.85.

# Selected variant welding (0.0.6.84)

1. Use two stock parts of the same type with different GAMEOBJECTS variants; weld them in both orders. Restart KSP and compare the geometry and colliders to each respective source. Repeat with a texture-only variant (including default and non-default colors).
2. Repeat using two B9 mesh subtypes, including different instances of the same part and a common transform. Repeat after applying a face morph. Verify no live source part changes when previewing or exporting.
3. Test a mixed stock/B9 switcher, with conflicts falling back to the visible editor state. Test a part with no variants, including skinned mesh and engines with effects.
4. Test both original-config and patched-config modes. Confirm retained engine transform names and EFFECTS match the exported geometry. Re-export using a new internal part name and restart to avoid using the earlier baked .mu.
5. Search KSP.log for `[weld-variant]`. Each source records its selected variant and corrected hierarchy states; subsequent records identify the exported renderer, material slot and main texture. If the welded model differs, supply these records, the original part names and the chosen variants. The log is unconditional for variant sources, independent of debug settings.

Static source contracts do not verify KSP's actual variant/material behavior. No Unity runtime or KSP assemblies are available here.
