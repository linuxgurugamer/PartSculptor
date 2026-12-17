# Animated RCS runtime checks

1. Weld two copies of an animated RCS block with a clip called Deploy. Check
   that the preview and MU contain Deploy_1 and Deploy_2. Each clip should
   target its own source wrapper. Check both controllers after reloading.
2. Include an unrelated clip named Deploy_1 and verify the two new names
   skip that suffix. Verify shared non-RCS effects and unique thrusterTransformName.
3. Test two RCS controllers sharing one source clip on one part. Verify
   separate names. The original animated geometry remains shared.
4. Test ModuleRCS and ModuleRCSFX without animationName, advanced instance
   omission and static welding. No extra animation should be created.
5. Swap the two animation names in the preview and confirm export rejects
   the changed pairing. A named but missing clip should identify the part.

6. Weld two identical parts with ModuleRCSFX and a separate FXModuleAnimateRCS
   using the same animationName. Check for two independent FX controllers,
   each with a matching MU clip. Each curve path must start with its own part
   wrapper and follow the exported transform names. Test a glow-only clip
   and a moving part. Check both after reload. Verify that the FX controllers
   do not acquire thrusterTransformName and unrelated effects stay shared.
