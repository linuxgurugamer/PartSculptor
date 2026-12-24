# 0.0.7.71 — ModuleLight authored animation regression

## Offline checks

From the project root:

- `python -m unittest discover -s Tests/python_regressions -p test_weld_light_authored_0771.py`
- `python -m unittest discover -s Tests/python_regressions -p test_weld_light_missing_animation_06128.py`
- `dotnet run --project Tests/MuAnimationReaderTests` (requires .NET 8 SDK; no Unity or KSP required).

The binary fixture tests compile the actual MU reader and exercise nested animation roots, several MU versions, legacy missing binding types, material and transform bindings, exact tangents and wrapping, and truncated/unknown records.

## In KSP 1.12.x

1. Use a stock reference part, two spotLight1 lights, a spotLight3, a spotLight2.v2 and a cabin with Mk2Doors. Weld with functionality retained.
2. Open Preview Config. For each light with a supported authored clip, check that its ModuleLight has a nonempty animationName, unique for repeated clips, and that useAnimationDim/useAutoDim match the original controller. Inspect the Weld Report's animation records and matching paths.
3. Export and insert the new part. Test each light independently, including toggling, dimming, color, flashing and the lens emissive appearance. Reopen the vessel and repeat in flight.
4. Repeat with the same vessel as the crash report. Deselect toggled parts and revisit the Modules, Warnings and Errors tabs. Verify that no native light sampling is performed and the Mk2Doors inactive-variant behavior is unchanged.
5. Try a ReStock replacement (patched config) and a light with a missing or unsupported clip. The successful case should use the loaded model's authored data. In the unsupported case the existing automatic-dimming fallback should be logged and LIGHTANIM001 should appear when warnings are enabled. Setting option.allowMissingAnimationFallback = false on the ModuleLight rule must reject the unsupported clip instead.
6. If two clips have identical original names, swap their generated animationName values in the config preview. Validation must reject the mismatched moduleID/clip binding.

KSP.log: look for `[weld-light] preserving authored animation without native sampling` on supported clips, or `[weld-light] no usable authored animation` with a reason on fallback. There must not be a native `[weld-sample]` call for a ModuleLight group.

The reader uses on-disk MU records and validates against each live component's registered clip name, duration, and target hierarchy. It cannot reconstruct runtime-modified or dynamically supplied clips that have no matching on-disk record. Unsupported bindings fall back according to the existing rule rather than invoking Unity's native sampling.
