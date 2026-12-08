# Weld skin scale regression (0.0.6.87)

ReStock Vector's active `DeformingPipes` and `Boot` baked meshes included the full hierarchy scale (8.5168 and 10). The old writer applied this scale again when KSP loaded the static MU. The source and loaded logs matched for all six ordinary meshes. The supplied MU contains exactly eight visual meshes, with no inactive variants.

The writer now compares the predicted world bounds of baked vertices under the full transform and the rotation/translation-only transform. If the latter clearly matches the live renderer better, it converts the vertices to actual local coordinates while retaining original transform hierarchy, normals, tangents, materials, colliders and effects. No live renderer or bone is modified. Conservative bounds can be imperfect, so this is a guarded detection rather than an unconditional division.

In-game test: weld a Mk1 pod and ReStock Vector with the 1.25m mount, restart, place welded part in VAB. Check that the pipes and boot have original dimensions (roughly 1.12m and 0.98m wide) and no additional variants. Inspect `[weld-skin]` for corrected=True on these two meshes, and `[weld-loaded]` for matching bounds. Repeat with another variant, a unit-scale skin, and a non-uniformly scaled hierarchy. Verify thrust/gimbal and collider behavior. Static Python regressions do not execute Unity skinning.
