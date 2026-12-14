### 0.0.6.36 - Equal Actions spacing

Source checks verify three flexible gaps around each pair of equally sized action buttons. In KSP, open All Controls using each skin and verify equal left, center and right spacing in all four rows; Export morphed part and Fuel Switch Configs share a row; Weld parts is absent from All Controls and remains available from the PAW.

### 0.0.6.35 — Compact All Controls layout

Source contracts verify the middle-third tilt readout, single row of preset shortcuts, equal action button sizes and paired action rows. See `Tests/CONTROLS_LAYOUT_0.0.6.35.md` for visual checks.

### 0.0.6.34 — Compact Morphing layout

Source contracts verify the shared lock/readout row, compact face selector and vertically stretched Apply button beside the three inputs. See `Tests/MORPHING_LAYOUT_0.0.6.34.md` for in-game layout checks.

### 0.0.6.32 — Weld skinned meshes

Source contracts cover weld-only baking, shared static mesh serialization, visibility, transform placement, cleanup, and unchanged collider validation. See `Tests/WELD_SKINNED_MESH_0.0.6.32.md` for runtime verification.

### 0.0.6.30 — Welding window performance

Source contracts cover cache invalidation, idle rendering, selection changes, cleanup and live export validation. See `Tests/WELD_PERFORMANCE_0.0.6.30.md` for in-game checks.

### 0.0.6.29 — Export without automatic opt-outs

Source contracts cover both exporters, legacy marker filtering, and preview validation. See `Tests/EXPORT_WITHOUT_OPTOUT_0.0.6.29.md` for runtime verification.

### 0.0.6.15 — Physical generated directory registration

Contracts cover physical directory construction, normalized GameData path, duplicate prevention, detailed identity diagnostics, and reuse of scanned UrlFile/UrlConfig entries. See `Tests/PROCEDURAL_EDITOR_PLACEMENT_0.0.6.15.md` for runtime verification.

### 0.0.6.14 — Generated editor directory registration

Source contracts check physical GameData resolution, per-segment directory registration, path/URL validation and registration order. Actual KSP runtime loading remains a manual check (see `Tests/PROCEDURAL_EDITOR_PLACEMENT_0.0.6.14.md`).

### 0.0.6.13 — Independent procedural editor placement

Shape grid sizing, independent footer actions, persistent backing files, name collision checks and matching runtime model URLs; live KSP verification is still required (see `Tests/PROCEDURAL_EDITOR_PLACEMENT_0.0.6.13.md`).

### 0.0.6.12 — Procedural generator preview and editor placement

Six new source-contract tests; live compiler, asset registration and placement require the KSP acceptance checklist in `Tests/PROCEDURAL_EDITOR_PLACEMENT_0.0.6.12.md`.

### 0.0.6.11 — Procedural structural part generator

Nine new source-contract and independent geometry-reference checks. See `Tests/PROCEDURAL_PART_GENERATOR_0.0.6.11.md` for KSP import, visual mesh and collider acceptance checks.

### 0.0.6.10 — Weld naming and combined config

See `Tests/WELD_PARTS_0.0.6.10.md` for manual acceptance checks.

### 0.0.6.9 — Connected selection and optional functional merge

See `Tests/MERGE_PARTS_0.0.6.9.md` for functional-module and IVA merge acceptance checks.

### 0.0.6.8 — Connected static part merge

See `Tests/MERGE_PARTS_0.0.6.8.md` for in-game acceptance checks.

### 0.0.6.7 — Editable export config preview

See `Tests/EDIT_EXPORT_PREVIEW_0.0.6.7.md` for the preview, validation, Save/Cancel and exact file output manual checks.

### 0.0.6.6 — Original CFG export UI and source path

See `Tests/EXPORT_ORIGINAL_CFG_0.0.6.6.md` for manual checks.

### 0.0.6.5 — Original CFG export basis

See `Tests/EXPORT_ORIGINAL_CFG_0.0.6.5.md` for source-selection and in-game checks.

### 0.0.6.4 — Export dialog footer

See `Tests/EXPORT_DIALOG_0.0.6.4.md` for manual checks of the fixed buttons and scrollable form.

### 0.0.6.2 — ExcludePartSculptor marker

Verify the empty PartModule, universal patch exclusion, one marker in both export modes, and skipping pre-existing markers when copying modules.

### 0.0.6.1 — Morphed part export

See `Tests/MORPHED_PART_EXPORT_0.0.6.1.md` for manual export/reimport checks. Python tests verify source contracts; the actual native model must be tested in KSP.

### 0.0.5.46 — Resource PAW refresh

See `Tests/PAW_RESOURCE_REFRESH_0.0.5.46.md` for the current source-contract scope and manual acceptance tests. The historical 479/480/481 Python suites now check the current deferred refresh path.

### 0.0.4.65 — Both editor gizmos stay visible in front of attached parts

See `Tests/BOTH_GIZMO_VISIBILITY_0.0.4.65.md` for a two-tank visual and drag test.
The `test_face_morph_occlusion_464.py` suite now verifies 0.0.4.65 behavior: an always-painted morph cage and on-top Stretch axis markers using the editor addon callback.

### 0.0.4.64 — Face-morph handle occlusion

Run `python Tests/run_regressions.py` and see
`Tests/FACE_MORPH_OCCLUSION_0.0.4.64.md`. This checks the above-3D
screen-space overlay, 8 hit-aligned corners, 12 cage edges, visual priorities,
raycast passthrough, cleanup and fallback behavior.

# PartSculptor regression tests (KSP 1.12.x)

These are **manual in-game tests**. They have not been run in this environment.

## Basic tank scaling
1. Add a fresh FL-T400 (180 LiquidFuel / 220 Oxidizer), scale Y from 1 to 2.
2. Confirm capacity 360 LF / 440 Ox and the reported volume multiplier is 2x.
3. Set the tank to 50% full and scale Y from 2 to 4. Confirm 720 LF / 880 Ox capacity, 50% fill.
4. Set Y back to 1. Confirm stock capacities (no cumulative rounding).
5. Save/reload craft with Y=2. Confirm capacity remains doubled, not quadrupled.

## Presets and part stats
1. From X=Y=Z=1, choose `2x uniform`: all axes should be 2 and volume 8x.
2. Choose `1x uniform` to reset; choose `Double Y`, then `Half Y`. Confirm reversible values.
3. Starting at `Custom`, click the preset **right arrow repeatedly**: confirm it advances to each of `0.5x uniform`, `1x uniform`, `2x uniform`, `4x uniform`, `Double Y`, and `Half Y`, and shows each selected name (not `Custom`). Click the **left arrow repeatedly** and confirm it moves back across the choices.
4. Select `Double Y` from an initial scale Y=1 and click **Repeat preset** twice: Y should become 2, then 4, then 8. Select `Half Y` and repeat twice to return Y to 1.
5. Edit an axis manually after selecting a preset. Confirm the selector still shows the **last chosen preset** and its arrows remain functional; the current axis values remain authoritative.
6. Verify dry mass/cost estimate increases with volume; no direct writes to `part.mass` or `part.cost`.
7. In Career Mode check reported editor total includes dry-cost and fuel-cost adjustments.

## Symmetry / children / editor performance
1. With symmetric tanks, resize one and confirm both storage values/geometry change identically.
2. Turn on Stretch children; resize a parent with multiple descendants and check scales and attachment locations.
3. Confirm Undo, craft save/reload and switching between VAB and SPH do not duplicate resource multipliers.
4. Monitor log for repeated OnPartResourceChanged and editor rebuild events when idle; stock parts should not continuously refresh resources.

## Optional mod compatibility
1. With TweakScale present, scale uniformly then stretch Y; compare displayed mass/cost and resources.
2. For each installed tank switcher, switch fuel types after stretching, then re-open the part window and compare capacities.
3. Save/reload a switched, stretched tank; verify neither old resource types nor old capacities come back.
4. Try a tank switch that changes an existing `PartResource.maxAmount` in place, not just swapping resources.

If a specialized switcher changes the capacity *after* PartSculptor applies it, a dedicated switcher integration may be required.

### 0.0.4.63 — Face-morph Lock X/Z

Run `python Tests/run_regressions.py` and see `Tests/MORPH_XZ_LOCK_0.0.4.63.md` for the in-game test checklist. Regression coverage checks per-part persistence, default-on user configuration, proportional/snap math, Alt modifier priority, and removal of the settings-path label.
