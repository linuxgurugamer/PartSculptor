# Weld variants and effects runtime checks

1. Attach two identical variant-bearing parts, choose different geometry/texture variants on them, weld with original configs and repeat with patched configs. Inspect the MU wrappers (`welded_part_<internalName>_0`, `_1`). Restart KSP and verify that each selected variant remains visible, inactive meshes do not appear, and attachment nodes/colliders agree with the chosen geometry. Repeat with reversed selection and both variants. Repeat with a B9 texture/transform switch and a resource-only B9 switch; inspect the preview for omitted visual switches and retained resource-only switches.
2. Weld an engine with `EFFECTS`; verify all nested sound, particle and curve definitions in the preview/export. Weld two identical engines (one shared definition; combined thrust) and two distinct engines with identical effect/transform names (separate definitions and matching renamed references). Restart KSP, test ignition, throttle, flameout and shutdown in flight. Test multi-mode engines and conditional configs. Embedded MU animations/particle components are not serialized.
3. Repeat with Remove functional modules selected: no `EFFECTS` blocks should appear in the generated config. Verify the source vessel remains unchanged.

Offline tests check source contracts only; runtime tests need a KSP installation.
