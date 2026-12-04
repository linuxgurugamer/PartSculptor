# Generator fuel configurator and scanner integration

Based on PartSculptor 0.0.6.36 and the supplied FuelSwitchConfigurator 0.1.2.18 source. EngineRatioScanner retains its own assembly identity, version and static API. Only one copy of the scanner DLL should be installed in GameData if both mods are used.

## Manual KSP 1.12 verification

1. Build the solution; confirm `EngineRatioScanner.dll` and `PartSculptor.dll` are copied into `GameData/PartSculptor/Plugins`. At main menu, check `[EngineRatioScanner]` log for the deduplicated engine/variant ratio summary. Verify no IntakeAir or ElectricCharge appears in tank mixtures.
2. Open the generator: all four formats initially off. Generate a structural part. Enable Normal resources, select a closed shape and select multiple resources. Verify resource-unit entry, one decimal display, fill percentage, remaining space clamp, and retained entries when changing resources. Cancel should leave them unchanged.
3. Enable multiple switchers; add named setups, switch between them, remove a setup, check duplicate and unsafe names fail validation. Apply a scanned ratio to a setup; confirm the old resource list is replaced, ratios preserved, fill 100%, and no excess volume. Test a ratio with unequal unit volumes. Reduce geometry/utilization and confirm an overfull setup blocks generation until corrected.
4. Preview the part config with each combination of selected formats and switchers installed/uninstalled. Normal resources use setup 1 only and are an optional fallback; no selected format means no fuel config. B9 takes precedence over FS, which takes precedence over IFS. The file must contain all selected switcher alternatives even if absent. Verify a single active switcher in the live compiled part and after restart. Confirm FS/IFS setup names, capacities and initial fills, and B9 inline subtype resources, dry/full cost and mass. Try B9-only empty structural setup. Test absent switchers with stock disabled (no resource module or fallback).
5. Confirm no import, replacement, patch-name or existing-part picker controls; generated part preview and immediate placement continue to work, as do scaling/morphing and welding exclusions. Check alternate GUI skin and editor input lock for both pickers.

Offline checks are source-contract checks and independent numerical reference tests; KSP integration/compilation not executed in the offline environment.
