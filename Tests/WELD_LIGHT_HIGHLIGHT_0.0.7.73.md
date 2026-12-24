# Welded lights: highlighted lens refresh

The reported defect is limited to visible lens glow: the actual lamp illuminates the scene and turns off correctly while the pointer remains over the welded part. A stale renderer material property block is the suspected masking override.

1. Re-weld the vessel using 0.0.7.73 (existing exports lack the new exact renderer-path metadata).
2. Check the output config: the ModuleLight retains its animationName and useAnimationDim; the Welded marker includes lightEmissionRefresh for an eligible authored emissive curve. The marker encodes the module ID and exact remapped renderer path.
3. Launch the vessel. Keep the cursor over the welded part. Switch lights on and off using an action group or PAW. Check that lens glow follows lamp output promptly **without** moving the cursor. Verify the projected illumination still works.
4. Repeat with cursor away from the part and then hover in/out during a transition. Verify normal stock highlighting remains visible. Check independent spotlights, different colors, dimming, blinking and loss of ElectricCharge. Emissive override uses the actual lamp output; the authored clip is retained and remains authoritative when no override is present and the part is not highlighted.
5. Keep a ModuleColorChanger lens or a light without a uniquely resolved single-material emissive renderer in a separate test. The refresh must not alter that renderer.
6. Check a prior missing-animation fallback weld still glows correctly; it uses lightEmissionFallback as before.
7. If the defect persists, collect the [weld-light] authored emissive refresh bound/applied and settled switch lines. They show exact scoped module/lens, animation name, highlight flag, emitted glow and lamp state. No per-frame log is produced during ordinary fades.

The Python regression checks metadata and source-level runtime constraints. A KSP/Unity flight test is needed to verify rendering order and appearance.
