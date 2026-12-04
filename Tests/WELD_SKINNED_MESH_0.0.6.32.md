# Welding skinned meshes — 0.0.6.32

Offline source-contract checks do not run Unity or load MU files. Verify in KSP 1.12:

1. Select a non-excluded part containing an enabled skinned renderer and a valid solid collider, with another connected part. Pose its bones or blend shapes away from their rest values, then export a weld. Restart and compare the baked shape, local placement, normals, materials, and submeshes to the source. Repeat with non-unit model-child scale and a rotated child. The part-root scale requirement is unchanged.
2. Repeat with a mixed static/skinned model, including disabled renderers and inactive variants; only active enabled visuals should be present. Where multiple renderers coexist on a single transform, verify each is serialized exactly once.
3. Verify both normal weld mode and Remove functional modules and IVA mode capture the same current skin pose. No bone/animation data is exported. Check retained functional modules manually.
4. Confirm the original vessel's meshes, bones and materials remain unchanged, including on a failed export. Repeat exports and watch for temporary baked mesh accumulation.
5. A skinned visual without a valid solid collider must still fail the per-source collider validation. The previous prefab collider recovery and procedural/robotics exclusions must still apply.
6. Confirm a single-part morph export retains the previous skinned-mesh restriction. Opening the weld window and previewing config must not invoke baking.
