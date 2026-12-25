# Advanced Features

> Looking for installation instructions, setup, or basic usage?
>
> Start with **README.md**.
>
> This document covers advanced systems, integrations, implementation details, experimental features, and technical reference information.

---

## Quick Navigation

## Table of Contents

- [Face Matching Systems](#face-matching-systems)
  - [Match Attached Faces](#match-attached-faces)
  - [Match Face To Parent Now](#match-face-to-parent-now)
  - [Face Matching Limitations](#face-matching-limitations)

- [Copy Attached Morph Steps](#copy-attached-morph-steps)
  - [Mirrored Behavior](#mirrored-behavior)
  - [Skip Conditions](#skip-conditions)

- [Advanced Face Morphing](#advanced-face-morphing)
  - [Numeric Face Tilt](#numeric-face-tilt)
  - [Face Tilt Displays](#face-tilt-displays)
  - [Maximum Face Tilt](#maximum-face-tilt)
  - [Lock X/Z](#lock-xz)

- [Procedural Geometry](#procedural-geometry)
  - [Ring Editing](#ring-editing)
  - [Vertex Editing](#vertex-editing)
  - [Soft Selection](#soft-selection)
  - [Vertex Mirroring](#vertex-mirroring)
  - [Collision Handling](#collision-handling)
  - [Surface Attachment Tracking](#surface-attachment-tracking)

- [Procedural Part Generator](#procedural-part-generator)
  - [Shape Categories](#shape-categories)
  - [Generated Doors](#generated-doors)
  - [Resource Generation](#resource-generation)
  - [EngineRatioScanner Integration](#engineratioscanner-integration)

- [Fuel-Switch Integrations](#fuel-switch-integrations)
  - [RealFuels / ModularFuelTanks](#realfuels--modularfueltanks)

- [B9 Part Switch Integration](#b9-part-switch-integration)
  - [B9 Attachment Node Modifiers](#b9-attachment-node-modifiers)
  - [Volume Scaling](#volume-scaling)

- [TweakScale Integration](#tweakscale-integration)

- [Attachment Handling](#attachment-handling)
  - [External Attachment Node Updates](#external-attachment-node-updates)

- [Export Morphed Parts](#export-morphed-parts)
  - [Export Capabilities](#export-capabilities)
  - [Configuration Preview](#configuration-preview)
  - [Export Limitations](#export-limitations)

- [Weld Parts](#weld-parts)
  - [Supports](#supports)
  - [Not Weldable](#not-weldable)
  - [Welding Notes](#welding-notes)

- [Configuration Reference](#configuration-reference)
  - [maxFaceTilt](#maxfacetilt)
  - [debugLogChanges](#debuglogchanges)

- [Logging and Diagnostics](#logging-and-diagnostics)
  - [Launch Placement Diagnostics](#launch-placement-diagnostics)

- [Advanced Troubleshooting](#advanced-troubleshooting)

- [Technical Limitations](#technical-limitations)

- [Compatibility Notes](#compatibility-notes)

- [Return to README](#return-to-readme)

---

# Face Matching Systems

**Back to:** [README.md → Face Morphing](README.md#face-morphing)

PartSculptor includes two distinct systems for synchronizing geometry between attached stack-connected parts.

These systems are often used together but solve different problems:

1. Match Attached Faces
2. Copy Attached Morph Steps

---

## Match Attached Faces

Match Attached Faces attempts to make the touching surfaces of two connected stack parts geometrically compatible.

Supported corrections include:

- Face width
- Face depth
- Face tilt
- Face offsets

Supported requirements:

- Compatible stack attachment
- Supported geometry
- Supported colliders
- Matching node placement

The opposite end of each part remains unchanged.

### Live Face Matching

When enabled:

- Newly attached parts are automatically matched.
- Existing neighbors update while morphing.
- Parent-to-child matching is supported.
- Child-to-parent matching is supported.

Matching is always limited to the directly connected neighbor.

Changes do not propagate through an entire craft.

---

## Match Face To Parent Now

If a face could not be matched automatically:

1. Open the child's PAW.
2. Select **Match Face To Parent Now**.

The operation:

- Uses current geometry.
- Ignores automatic matching settings.
- Displays a reason if matching is unavailable.

---

## Face Matching Limitations

Face matching is not:

- Mesh welding
- Surface attachment correction
- General-purpose geometry merging

Unsupported situations include:

- Major skew
- Incompatible geometries
- Unsupported colliders
- Extreme size differences
- Career-limit violations

---

# Copy Attached Morph Steps

**Back to:** [README.md → Face Morphing](README.md#face-morphing)

Copy Attached Morph Steps mirrors editing operations rather than forcing geometric equality.

Unlike Match Attached Faces:

- Existing differences remain intact.
- Width changes are copied.
- Depth changes are copied.
- Offsets are copied.
- Tilt changes are mirrored.

The system attempts to preserve the appearance and behavior of the existing joint.

---

## Mirrored Behavior

Example:

```text
Primary face:
Right side moved downward

Neighbor:
Right side moved upward
```

The movement is mirrored relative to the attachment axis.

The resulting faces may remain flush but are not guaranteed to become perfectly identical.

---

## Skip Conditions

Copy operations may be skipped when:

- Morph limits would be exceeded.
- Career limits would be exceeded.
- Geometry cannot be mirrored accurately.
- The resulting gap exceeds tolerance limits.

Recommended workflow:

```text
1. Match attached faces
2. Enable Copy Attached Morph Steps
3. Continue sculpting
```

---

# Advanced Face Morphing

**Back to:** [README.md → Face Morphing](README.md#face-morphing)

---

## Numeric Face Tilt

Tilt can be entered directly through the PAW.

Available controls:

- Tilt X
- Tilt Z

Values are interpreted relative to:

- The face itself
- Current dimensions
- Current XYZ scaling

not the editor camera orientation.

---

## Face Tilt Displays

Face tilt values are presented as:

```text
12.6° (X +12.6°, Z 0.0°)
```

Displays include:

- Total angle
- X contribution
- Z contribution

---

## Maximum Face Tilt

Configured using:

```cfg
maxFaceTilt = 2.5
```

Location:

```text
GameData/PartSculptor/PluginData/Settings.cfg
```

Notes:

- Represents slope rather than degrees.
- Applies to face matching.
- Applies to Copy Attached Morph Steps.
- Extreme values may distort geometry.

---

## Lock X/Z

Lock X/Z links width and depth changes together.

Effects:

### Stretching

Changing X:

```text
X changes
Z changes proportionally
```

Changing Z:

```text
Z changes
X changes proportionally
```

### Face Morphing

When enabled:

- Corner handles preserve proportions.
- Width and depth remain linked.

Not affected:

- Tilt
- Translation
- Radial scaling

---

# Procedural Geometry

**Back to:** [README.md → Procedural Geometry](README.md#procedural-geometry)

Procedural Geometry (PG) is the most advanced editing system in PartSculptor.

Capabilities:

- Ring insertion
- Vertex insertion
- Mesh subdivision
- Collider modification
- Surface remapping
- Volume recalculation

---

# Ring Editing

Maximum:

```text
6 rings per part
```

Rings create real mesh topology changes.

Stored values:

- Height
- X multiplier
- Z multiplier
- Tilt information

Saved as:

```text
PARTSCULPTOR_PROCEDURAL_RING
```

inside craft files.

---

## Ring Controls

Available handles:

| Handle | Function |
|----------|----------|
| Red | Width |
| Blue | Depth |
| Green | Height |
| Yellow Corner | Combined Adjustment |

---

## Ring Tilt

Ring tilt behaves similarly to face morph tilt.

Supported:

- Single-axis tilt
- Dual-axis tilt
- Symmetry propagation

---

## Ring Collision Behavior

Collider subdivision occurs automatically when required.

Characteristics:

- Convex sections use separate convex hulls.
- Interior rings preserve end faces.
- Endpoint rings may affect stack nodes.

---

# Vertex Editing

Maximum:

```text
64 inserted vertices
```

per part.

Vertices can be added:

- On mesh faces
- Along edges
- Along ring-generated geometry

Stored as:

```text
PARTSCULPTOR_PROCEDURAL_VERTEX
```

---

## Selection Features

Supported:

- Single selection
- Multi-selection
- Group movement
- Shared gizmos
- Undo support

---

## Soft Selection

Soft Selection applies weighted influence to nearby vertices.

Controls:

- Radius
- Enable/Disable
- Group application

Useful for:

- Smoothing
- Organic contours
- Large mesh modifications

---

## Vertex Mirroring

Supported planes:

- X
- Y
- Z

Capabilities:

- Mirrored insertions
- Mirrored deletions
- Mirrored movement
- Mirrored soft-selection application

Mirror configuration itself is not saved.

Only resulting geometry changes are stored.

---

# Collision Handling

Procedural Geometry attempts to update:

- Visual meshes
- Collision meshes
- Attachment nodes
- Volume calculations

Affected systems include:

- Mass
- Cost
- Resource volume
- Tank-switching integrations

---

## Individual Vertex Collision Fallback

Fallback order:

1. Native collider search
2. Compatible collider search
3. Generated convex hull fallback

Generated hulls are experimental.

Verify all edited parts before flight.

---

## Surface Attachment Tracking

Surface-attached children attempt to follow:

- Face morphs
- Ring edits
- Vertex edits
- Soft-selection deformation

Preserved:

- Child rotation
- Child offset
- Child hierarchy

---

# Procedural Part Generator

**Back to:** [README.md → Procedural Part Generator](README.md#procedural-part-generator)

The Procedural Part Generator creates entirely new parts directly within the editor.

Generated parts are stored under:

```text
GameData/PartSculptor/GeneratedParts/
```

and survive KSP restarts.

---

## Shape Categories

### Structural

- Box
- Rounded Box
- Prism
- Frustum
- Pyramid
- Cylinder
- Cone

### Hollow

- Tube
- Angular Sector
- Hollow Hemisphere

### Curved

- Arc Sections

### Doors

- Circular
- Triangular
- Dome
- Square
- Octagonal
- Quarter-cylinder
- Half-cylinder

---

## Generated Doors

Door configuration includes:

- Thickness
- Opening angle
- Opening speed

Restrictions:

- Use surface attachment.
- Do not attach parts to moving petals.
- Validate collider behavior.

---

## Resource Generation

Supports:

- Structural parts
- Resource tanks
- Fuel-switched tanks

Supported systems:

- Stock Resources
- B9 Part Switch
- Firespitter
- InterstellarFuelSwitch

---

## EngineRatioScanner Integration

Engine ratio support uses the external assembly supplied by SpaceTuxLibrary:

```text
GameData/SpaceTuxLibrary/Plugins/EngineRatioScanner.dll
```

PartSculptor no longer builds or packages this assembly. Remove obsolete copies from PartSculptor/Plugins when upgrading.

Capabilities:

- Tank-ratio generation
- Engine-mixture templates
- Automatic resource allocation

---

# Fuel-Switch Integrations

**Back to:** [README.md → Compatibility](README.md#compatibility)

Supported systems:

- B9 Part Switch
- ModularFuelTanks
- RealFuels
- Firespitter
- InterstellarFuelSwitch
- Configurable Containers
- Cryo Tanks
- Simple Fuel Switch

---

## RealFuels / ModularFuelTanks

PartSculptor updates:

- Tank volume
- Resource capacities
- Geometry-derived volume

while allowing MFT and RealFuels to remain responsible for allocation and switching behavior.

---

# B9 Part Switch Integration

**Back to:** [README.md → Compatibility](README.md#compatibility)

Supported:

```text
Static mesh variants
TEXTURE blocks
RESOURCE blocks
NODE modifiers
```

Unsupported:

```text
Geometry-moving TRANSFORM blocks
Some MATERIAL systems
Transform-driven geometry replacement
```

---

## B9 Attachment Node Modifiers

PartSculptor supports:

```cfg
SUBTYPE
{
    NODE
    {
        ...
    }
}
```

Supported fields:

- position
- positionOffset
- size

Supported selectors:

- Exact name
- Wildcards
- Regex

---

## Volume Scaling

The following B9 values scale with geometry:

```text
baseVolume
volumeAddedToParent
```

Scaling always references original values.

Repeated switching does not compound volume calculations.

---

# TweakScale Integration

PartSculptor can coexist with:

- TWEAKSCALEEXPONENTS
- TWEAKSCALEBEHAVIOR

Fallback definitions are included for installations that do not use TweakScale.

---

# Attachment Handling

Stack-node support includes:

- Node resizing
- Node repositioning
- Geometry-aware matching
- Tilt-aware matching

---

## External Attachment Node Updates

PartSculptor tracks:

- Native node positions
- Pre-morph positions
- Final positions

This allows geometry updates without repeatedly applying previously calculated offsets.

---

# Export Morphed Parts

**Back to:** [README.md → Procedural Part Generator](README.md#procedural-part-generator)

Experimental feature.

Exports:

```text
model.mu
part.cfg
textures
```

Location:

```text
GameData/PartSculptor/Exports/                 (single-part exports and legacy welds)
GameData/PartSculptor/ExportedPart/VAB/        (new VAB welds)
GameData/PartSculptor/ExportedPart/SPH/        (new SPH welds)
```

---

## Export Capabilities

Supported:

- Geometry
- Nodes
- Resources
- Mass
- Cost
- Selected modules

Geometry is baked at:

```text
Scale = 1.0
```

---

## Configuration Preview

The exporter includes:

- Editable preview
- Configuration review
- Validation
- Saved edits

Exports require manual validation in KSP.

---

## Export Limitations

Not exported:

- Skinning
- Runtime effects
- Animation clips
- Unsupported shaders

---

# Weld Parts

Functional welding supports experimental `ModuleAnimateGeneric` rigid transform clips and linked `ModuleCargoBay` modules. See the **Animated welds (experimental)** section of README.md for independent animation controllers, numbered duplicate names, clip sampling, shielding and limitations. The preceding single-part export limitations remain unchanged.

**Collider classification:** An enabled solid collider matched to the loaded prefab takes precedence over auxiliary-looking ancestor names such as InflatableAirlock. Explicit EVA interaction bindings and the moving-drill collision policy still take precedence; the whole weld must retain physical collision.

**Drill / animation group clips (experimental):** The weld exporter resolves `ModuleAnimationGroup` deployment and running clips from the loaded model, gives duplicate clip names unique suffixes, and writes the same names to `deployAnimationName` and `activeAnimationName`. Each retained controller stays separate. Both fields are checked against the generated configuration and the loaded MU. Native skeletal skinning is experimental for sources with retained clips: the exporter preserves original weights, bind poses, bone transforms and unique bone names. Static snapshots still bake skins. Blend shapes, missing/inactive bones, ambiguous bone names and activation-dependent clips remain unsupported. Moving drill colliders beneath transforms animated by retained deployment/running clips are exported as triggers (disabled moving colliders are omitted), so they do not obstruct terrain penetration. Stationary housing collision is unchanged. Harvesting, impact transforms, thermal controllers and independent drill operation have not been validated; animation-name support does not guarantee functional mining.

**Back to:** [README.md → Compatibility](README.md#compatibility)

Experimental feature.

Combines multiple selected parts into a single exported part.

---

## Supports

- Mesh merging
- Collider export
- Resource merging
- Cost merging
- Mass merging

---

## Not Weldable

- Procedural Parts
- Generated procedural parts
- Infernal Robotics parts
- Breaking Ground robotics parts

Engine plates, decouplers and separators can be included as nonfunctional structural geometry using the single inclusion checkbox in Weld Options. Unchecked (the default) excludes them and disconnected branches. Their separation and dynamic-node controllers cannot be retained.

---

## Welded control surfaces (experimental)

Starting with 0.0.6.162, a weld may contain at most one `ModuleControlSurface` (including `ModuleWeldedControlSurface` and live derived modules). Deselect additional winglets/control surfaces before preview or export. This selection limit also applies to static snapshots. Existing multi-surface exports are not modified. Re-weld single-surface assemblies exported before 0.0.6.161. Stock `ModuleControlSurface` definitions become `ModuleWeldedControlSurface` definitions, one per original surface. Each retains its own hinge, aerodynamic reference frame, center of lift, and center of pressure. The module delegates to the stock KSP actuator and aerodynamic routines and scopes the shared part offsets to each surface during those routines. Pitch/roll/yaw enable settings and authority are copied from the live module. Leave the surfaces neutral (not deployed) when welding. Check actual flight response, not just visual deflection. Search KSP.log for `[weld-control-surface]` to verify the independent frame bindings. KSP runtime and third-party aerodynamic mods have not been verified.

## Welded external command seats

Functional welds retain independent `KerbalSeat` modules. Each seat's live `seatPivotName` is resolved within its original model and mapped to a unique exported pivot name (for example, `weld_seat_1_0`). The pivot's position, rotation, scale and hierarchy are preserved in the MU. Missing, shared or ambiguous pivots stop the weld rather than creating a broken binding. Static snapshots omit the seat controllers. The config preview must preserve all generated seat bindings. Search KSP.log for `[weld-seat]` to inspect the mappings. Re-weld older exports to obtain the new bindings; test boarding and leaving each seat in KSP.

## Welding Notes

The original vessel is never modified.

The exported part becomes a new standalone part.

Functional modules require validation after export.

The welding window lists red, part-specific warnings for module definitions or live module instances that will be omitted (including modules absent from the chosen config source). Modules without explicit welding support that are copied experimentally are identified separately; their functionality is not guaranteed. Warnings and errors with deselectable affected parts have checked-by-default toggles beside boxed warning text, except that the crew-capacity-summed warning and any warning involving the fixed reference part have no toggle. On both Warnings and Errors, rows without toggles appear first, followed by toggleable rows. On Warnings, enable **Advanced** (off by default for each weld) to display rows without toggles. All Errors remain visible. Advanced affects display only, not export validation, acknowledgment, or the recorded warning report. The warnings reflect the effective selection and static snapshot/config source choices; review them again if the module warnings change. Existing module retention rules remain unchanged.

The generated `part.cfg` includes the final included parts' red and yellow welding warnings as `//` comments inside the `Welded` module. Warnings are regenerated in the config preview and when exporting edited configurations; transient blocking errors and warnings for deselected parts are not recorded.

The welding window opens to Mod Warnings when ReStock or FreeIVA is detected, otherwise to Part Selection. Mod Warnings describes the installed mods, recommends removing them and restarting KSP before welding, and warns that retained ModuleFreeIVA definitions are experimental and FreeIVA B9PartSwitch configurations cannot be transferred. Weld Options, Modules, Warnings (yellow), Errors (red), Fuel Switch Configs and Weld are separate tabs, with independent scrolling and Close always in the footer. Modules compares source module counts with the actual pending PART configuration, including additional loaded/live modules, excluded parts, generated definitions, conditional nodes, and saved fuel or manual config edits. Missing final definitions are listed separately; if configuration generation fails, final status is unknown. Counts are by type rather than a one-to-one mapping of merged instances. Refresh modules rereads current data. Name/title, warning acknowledgment, preview and export are on Weld. Drag the lower-right grip of the welding window to resize it; drag anywhere in the window not occupied by an interactive control to move it. The scrollable body expands with the window, and footer buttons remain visible. Use **Deselect toggled parts with red warnings** or **Deselect toggled parts with yellow warnings** to remove only currently selected parts associated with checked warnings of that severity. Clearing a warning toggle does not hide the warning, acknowledge it, suppress export validation, or remove its report comments. A part associated with several warnings is deselected if any applicable warning of the chosen severity remains checked. The fixed reference cannot be deselected; disconnected branches are removed automatically. Yellow warnings include parts contributing functional modules, crew, IVA, or visual-only choices. General config-source warnings cannot be removed by deselecting parts. The original-config mesh notice, crew-capacity-summed notice, and warnings involving the reference part have no deselection checkbox. If a grouped warning includes the reference part, the entire row is informational for deselection purposes. The unmapped runtime warning lists distinct module names. A single retained IVA does not trigger an IVA warning; multiple IVAs or removal in static snapshot mode do. Deselecting parts clears edited preview data and requires renewed acknowledgement when applicable.

---

# Configuration Reference

## maxFaceTilt

```cfg
maxFaceTilt = 2.5
```

Controls maximum allowable tilt slope.

---

## debugLogChanges

```cfg
debugLogChanges = true
```

Enables:

- Geometry diagnostics
- Face-matching diagnostics
- Collision diagnostics
- Launch restoration diagnostics

Restart KSP after changing this setting.

---

# Logging and Diagnostics

Logged information includes:

- Screen messages
- Face-matching operations
- Procedural Geometry operations
- Export information
- Launch restoration

Location:

```text
KSP.log
```

Useful search terms:

```text
ScaleDebug
PG collision fallback
launch geometry
Export collider
ScreenMessage
```

---

# Launch Placement Diagnostics

PartSculptor includes geometry-restoration logic during flight initialization.

Goals:

- Restore saved geometry
- Correct collider placement
- Recover procedural modifications

Search:

```text
[launch geometry]
```

inside:

```text
KSP.log
```

for diagnostics.

---

# Advanced Troubleshooting

## Morph Handles Missing

Check:

- Mesh readability
- Collider support
- Variant compatibility
- Procedural restrictions

---

## Fuel Capacity Mismatch

Verify:

- Fuel switcher
- Resource monitor mods
- B9 configuration

---

## Export Failures

Verify:

- Supported modules
- Collider availability
- Export configuration review

---

## Collision Fallback Issues

Search:

```text
PG collision fallback
```

inside KSP.log.

---

# Technical Limitations

Unsupported systems include:

- Procedural Parts
- Unsupported collider types
- Certain robotics
- Certain transform-driven mesh systems
- Some skinned meshes

---

# Compatibility Notes

Always validate:

- Variant switching
- Resource switching
- Attachments
- Docking
- Procedural edits
- Exported parts
- Welded parts

before using them in flight.

---

# Return to README

For installation, setup, and everyday usage instructions, see:

**README.md**

## B9PartSwitch welding

**B9PartSwitch consolidation:** Compatible nonvisual B9 switchers in the chosen config source are combined into one definition, even across different source part types. Module and subtype definitions must match except for moduleID, baseVolume, and additive subtype values (`volumeAdded`, `addedMass`, `addedCost`); subtype order, conditions, resource definitions, multipliers and other settings are preserved. The merged module sums live baseVolume when available (otherwise the configured value), plus the configured additive subtype values. Select the same active subtype on all merging tanks; the common live subtype is prioritized as the new default. The removed B9 modules' mass/cost modifiers are not baked again. Different compatible groups may remain separate only when their managed resources and global part-property controls do not overlap; duplicate IDs are renamed if unlinked. Parent/child switchers are not consolidated, and missing/ambiguous parent links or incompatible overlapping resource sets reject functional welding with a message. Use static welding to bake instead. Visual switches remain baked because only active geometry is exported. If B9 is added by ModuleManager, select **After ModuleManager patches**. Mixed switched and fixed tanks sharing a resource, other fuel-switch mods, and third-party moduleID references require manual review.

## Per-part compatibility restrictions

Mods can supply their own `LOCKS` children in their own top-level `PARTSCULPTOR` nodes in any GameData `.cfg` file (not inside a `PART` node). All such blocks are merged; repeat a key to list multiple internal part names. Duplicates are ignored. Names are matched case-insensitively with KSP underscore/dot normalization.

```cfg
PARTSCULPTOR
{
    LOCKS
    {
        lockScaling = examplePartA
        lockScaling = examplePartB
        lockVertexDeformation = examplePartC
        lockGeometryTransforms = examplePartD
        lockWelding = examplePartE
        lockPart = examplePartF
    }
}
```

`lockScaling` blocks new scaling operations; `lockVertexDeformation` blocks individual procedural vertex editing; `lockGeometryTransforms` blocks face morph and procedural ring editing; `lockWelding` excludes the part from welds; `lockPart` applies all locks and blocks individual export. Restrictions are additive, not overrides; there is no unlock key. Existing saved geometry is restored normally. Restart KSP after editing lists. Use `action = Exclude` in `Rules.cfg` to exclude entire parts by module, or `action = Ignore` to omit only the module. Unsupported module warnings group each part type and identical warning set by reason. See `Docs/PartSculptorWhiteBlacklist.md`.

### Fuel configuration for a pending weld

In the welding window, **Fuel Switch Configs** opens the combined fuel setup for the selected functional weld. **Save for Welded part** returns to welding and stores the setup for that pending export, not for the reference craft part. Generate and Export are hidden in this mode. The existing stock capacities or the largest supported imported switcher setup determine available volume; when no capacity is available, enter a manual limit. Preview and final export use the saved setup. The Fuel Switch Configs tab displays the saved configuration, including generated B9 tank definitions. Modules retained experimentally without explicit welding support appear on Warnings (yellow) and are recorded as yellow comments in the weld report. Disabled jettison functionality also appears as a yellow warning, including in the exported weld report. If the weld changes, reopen the configurator and review/save again, or remove the saved setup. Closing the welding window discards its pending fuel setup. Multiple independent fuel switchers and replacements that would disturb index-bound cargo bays or thrust providers are not supported. New B9 tank types are written in `FuelTankTypes.cfg`; restart KSP to use those exports (subassembly-only export is not supported for new B9 tank types). Static snapshots do not support this fuel editing mode.

### ReStock welding configuration source

For welding, if ReStock is installed or any included part has a model path under `ReStock/`, **After ModuleManager patches** is mandatory for the entire weld and the Original config files option is hidden. When ReStock is not detected as installed, removing the last ReStock-model part restores the choice, keeping patched mode selected.

### Welded airlocks and docking animation controllers

When a retained `ModuleAnimateGeneric` changes crew capacity (positive `CrewCapacity`) and another included functional part has positive crew capacity, the weld sets the animation module's `CrewCapacity` to zero. The combined PART-level crew capacity remains unchanged. The exported report records this change. Animation clips retain unique names across the complete weld, with duplicate names numbered in the MU and configuration together. Ambiguous same-source animation bindings remain unsupported.

A retained `ModuleDockingNode` with `deployAnimationController` is resolved from the original module slots of the selected configuration source, before ignored modules are removed. The target must be a retained `ModuleAnimateGeneric`. The exporter then uses the target's final unique animation name to calculate its zero-based index after module consolidation and saved fuel changes. Missing controller fields and the explicit `-1` no-controller sentinel are preserved. Invalid indices and preview changes that break the binding are rejected. Subsequent external ModuleManager patches that reorder modules may require adjustment; actual docking and deployment behavior requires KSP testing.


In Weld Options, **Remove functional modules, leave IVA and crew** removes functional source modules and effects while preserving the summed crew capacity, one original INTERNAL reference (reference part preferred), and retained hatch/ladder interaction colliders. It is mutually exclusive with the full static snapshot option that removes IVA and crew. A static weld does not retain command or other functional controllers. **Remove all wheel modules** can instead be selected independently to omit stock ModuleWheel and KSPWheel controllers (including detected derived classes), retaining the current visual pose and other supported functionality. Wheels and landing legs will not operate. Wheel controllers remain prohibited in edited weld configurations. Both options apply to original and patched configuration sources; recheck preview after changing options.


### Weld diagnostic logging

All five options default to off in `GameData/PartSculptor/WeldSettings.cfg`. They control additional diagnostic output, subject to logger filtering; they do not enable or disable welding functionality.

- **Enable RCS diagnostic logging on export and in flight** (`defaultLogRcs`): Log RCS nozzle positions, orientations and transform mappings during export. Also enable RCS diagnostics in flight for the exported part.
- **Detailed welding logging** (`defaultLogDetails`): Log detailed source geometry, meshes, materials, textures and variant information during welding. Useful for diagnosing incorrect or missing geometry.
- **Animation diagnostic logging** (`defaultLogAnimations`): Log animation discovery, clip resolution, exported curves and module bindings. Useful for diagnosing missing or incorrect animations.
- **Solar panel diagnostic logging** (`defaultLogSolar`): Log solar panel processing, frozen deployment states and sunlight raycast transform mappings.
- **Collider diagnostic logging** (`defaultLogColliders`): Log collider geometry, trigger states, scaling, mass and physics significance during export.

RCS logging also persists `rcsDiagnostics = True` in the exported Welded module for flight inspection and thrust sampling.
