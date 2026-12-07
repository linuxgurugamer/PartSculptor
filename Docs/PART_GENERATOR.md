# Procedural Part Generator

PartSculptor includes a procedural part generator that builds structural shapes and doors in the editor, previews them, saves backing files under `GameData/PartSculptor`, and can instantiate them directly in the editor[cite: 1].

## Opening and Navigating the Generator

* Open **Generate procedural part...** from the editor **Vessel Inspector**, **PAW**, or **All Controls** (in the Vessel Inspector it sits above **Current craft** separated by a horizontal line, and opening the generator closes the Vessel Inspector)[cite: 1].
* Drag the generator or its config editor from any unused window area[cite: 1].
* The dialog includes a cached shape illustration sized to the shape-button rows at upper right, a rotatable wireframe immediately below the shape buttons with an **Auto-rotate** toggle (`12°/s`, off by default), calculated solid-material volume, and an editable config preview[cite: 1].

## Available Shapes and Doors

### Structural Shapes

* Boxes and rounded boxes[cite: 1]
* Regular polygonal prisms/frustums (including pyramids)[cite: 1]
* Cylinders and circular frustums/cones[cite: 1]
* Open or capped hollow tubes and angular sectors[cite: 1]
* Solid or open-bottom hollow hemispheres (radius-controlled height, independent angular and latitude resolution, and optional hollow wall thickness or inner radius; curved shell uses convex wall cells without filling the opening, with angular resolution × latitude subdivisions capped at `256` for hollow hemispheres)[cite: 1]
* Rectangular-section arcs with independent horizontal and vertical bend angles, configurable length, width, thickness, and segments, and end nodes aligned to curve tangents[cite: 1]
* Both dome/hemisphere shapes support an optional faceted geodesic surface with `4, 16, 36, 64, 100, 144, 196`, or `256` triangles per curved surface (frequency `1–8`)[cite: 1]

Applicable dimensions, radii, side/resolution counts, subdivisions, offsets, end chamfer, corner radius, and shading options appear in the dialog[cite: 1].

### Doors

A separate **Doors** section generates circular, triangular (2 or 3 petals), dome (2 or 3 petals), square, octagonal, and quarter/half cylindrical doors[cite: 1].

* Each triangular or dome door generates a single selected petal (choose its index in the 2- or 3-petal layout; instantiate complementary petals separately)[cite: 1].
* Configure door thickness, opening angle, and speed[cite: 1].
* Doors require PartSculptor for their **Open / Close door** PAW action, share hinge transforms across moving meshes and colliders, use surface mounting at the first hinge without stack nodes, and should not have parts attached to moving petals[cite: 1]. Door drag cubes, contact-load motion, and collider behavior still need in-game validation[cite: 1].

## Resource and Fuel Switch Configuration

The generator starts with resources disabled[cite: 1].

* Click **Add Resources** to enable **Normal resources**, **B9 Part Switch**, **Firespitter**, and **Interstellar** on one row; uncheck unwanted formats (or all four to return to **Add Resources** and build a structural-only part) while retaining existing setups when disabled[cite: 1].
* B9-specific guidance appears only when **B9 Part Switch** is selected[cite: 1].
* Add or remove named setups in the setup list, and use **Add resources** or **Change resources** to open a searchable multi-select picker while preserving existing row values[cite: 1].
* Enter capacity in resource units (not percent) and initial fill in percent; capacities above remaining space clamp, new resources receive up to `100` units each within remaining space, and geometry/utilization changes keep existing capacities fixed while requiring over-capacity setups to be fixed before generation[cite: 1].
* **Apply tank ratio** opens a searchable list of deduplicated engine mixtures from `EngineRatioScanner`, replacing the selected setup, allocating available tank space in the propellant unit ratio, and setting fill to `100%` (`IntakeAir` and `ElectricCharge` are excluded)[cite: 1].
* Explicit resource volumes take priority; omitted volumes default to `5 L/unit` for `LiquidFuel`, `Oxidizer`, `MonoPropellant`, `SolidFuel`, and `Ore`, or an editable estimated `1 L/unit` for other resources (verify estimates for mod resources)[cite: 1].
* Usable volume defaults to `85%` of geometry-derived storage volume; doors and open shells have no tank budget, and a rounding guard protects single-precision switcher amounts[cite: 1].
* Stock resources use setup 1 and appear only when **Normal resources** is selected with no requested switcher active; **B9 > Firespitter > Interstellar** are mutually exclusive even if not installed at generation time[cite: 1].
* B9 retains inline subtype `RESOURCE` definitions for live compilation, and array switchers receive setup names and initial amounts[cite: 1]. Edit fuel fields through the configuration panel rather than the CFG preview (arbitrary later ModuleManager patches are not volume-checked)[cite: 1].

## Instantiation, Backing Files, and Notes

* Click **Instantiate in editor** (experimental) to compile and place the grey static structural part directly without touching existing craft parts until placed[cite: 1].
* Instantiated parts include `ModulePartSculptor` without baked-export opt-out markers so they can be sculpted immediately and after restart (existing generated files are not migrated)[cite: 1].
* Backing files are written to `GameData/PartSculptor/GeneratedParts/<name>/` and must have unique names across destinations; live registration resolves the physical `GameData` branch and uses the physical `DirectoryInfo` scanner (reporting expected and actual URL, path, and parent on mismatch, or requiring a KSP restart if live loading fails)[cite: 1].
* Hollow bores use convex collision sections rather than a filled hull; mass/cost start as editable illustrative defaults[cite: 1].
* Procedural parts remain excluded from welding, no longer have a standalone Export part button (use the normal part exporter for separate exports), and require in-game testing for generated switcher behavior[cite: 1].
* Keep only one compatible copy of `EngineRatioScanner.dll` in `GameData` if also running `FuelSwitchConfigurator`[cite: 1].