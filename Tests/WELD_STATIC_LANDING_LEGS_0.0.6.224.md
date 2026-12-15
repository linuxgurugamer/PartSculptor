# Static landing leg flight regression

1. Attach three or four stock LT-05, LT-1 or LT-2 landing legs to a tank; extend them in the editor before welding.
2. Select Include engine plates, decouplers, seperators, wheels and landing gear without functionality (or either Remove functional modules option). Export and insert the welded part. Check KSP.log for `[weld-leg]` diagnostics (authored foot or solid sphere proxy).
3. Launch on the pad and land on level terrain at low speed. Verify each extended foot contacts the ground, not only the tank/body collider. Repeat with mirrored legs, rotated legs and sculpted legs.
4. Reload the craft and save/reload in flight. Check that static foot contacts remain and wheel deployment/suspension are not available.
5. Repeat with legs retracted; the frozen pose must not acquire an extended foot. Check a ReStock model and a part with missing or ambiguous wheel transform; invalid geometry must fail explicitly rather than silently export a missing contact.
6. With neither removal option selected, functional wheel welding must remain blocked.

The sphere fallback approximates a static contact at the active wheel transform; it does not implement suspension, and mesh-fitted radii without a native collider are rejected. Mod-specific KSPWheel contacts are outside this change. Source-contract tests are not an in-game validation.
