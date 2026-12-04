# PartSculptor

Advanced procedural scaling, face morphing, geometry editing, and procedural part generation for **Kerbal Space Program 1.12.x**.

PartSculptor allows you to resize, reshape, and even create parts directly inside the VAB and SPH. Unlike mods that only stretch a model visually, PartSculptor also updates supported attachment geometry, mass, cost, resource capacities, and other scale-dependent systems.

Originally inspired by StretchScale, PartSculptor expands the concept into a complete geometry-editing toolkit for KSP.

> Looking for advanced documentation?
>
> See **ADVANCED_FEATURES.md** for:
>
> - Face matching internals
> - Copy Attached Morph Steps
> - Procedural Geometry implementation details
> - B9 Part Switch integration
> - Fuel-switch integrations
> - Export Morphed Parts
> - Weld Parts
> - Diagnostic logging
> - Advanced configuration options

---

## Table of Contents

- #features
- #requirements
- #installation
- #quick-start
- #stretch-tool
- #face-morphing
- #procedural-geometry
- #procedural-part-generator
- #presets
- #vessel-inspector
- #crewed-parts
- #career-mode-limits
- #compatibility
- #troubleshooting
- #advanced-documentation
- #license

---

# Features

## Independent XYZ Scaling

Scale parts independently along their local:

- X axis (width)
- Y axis (height)
- Z axis (depth)

Additional scaling options include:

- Lock Proportions
- Lock X/Z
- Numeric entry
- Presets
- Interactive editor gizmos

Scaling changes are saved with the craft and restored automatically when loaded.

---

## Face Morphing

Face Morphing allows each end of a part to be reshaped independently using interactive editor handles.

Create:

- Tapered tanks
- Offset shapes
- Angled faces
- Expanded profiles
- Contracted profiles
- Custom transitions

Features include:

- Width adjustment
- Depth adjustment
- Face offset
- Face tilt
- Radial resize

See **ADVANCED_FEATURES.md → Face Matching Systems** for automatic face matching and Copy Attached Morph Steps.

---

## Procedural Geometry

Procedural Geometry (PG) extends PartSculptor beyond scaling and face morphing by allowing direct modification of supported mesh geometry.

The system provides two editing modes:

### Ring Editing

Insert editable cross-sections into a mesh.

Features:

- Adjustable height
- Independent width and depth scaling
- Ring tilt
- Symmetry support
- Persistent craft storage

Ring editing is useful for:

- Bulges
- Tapers
- Profile transitions
- Custom cross-sections

### Vertex Editing

Insert and manipulate individual vertices.

Features:

- Single-vertex movement
- Group editing
- Soft selection
- Mirroring
- Collider updates
- Volume updates

This allows mesh modifications that would not be possible through scaling or face morphing alone.

> Procedural Geometry is experimental and should be tested thoroughly before flight.

See **ADVANCED_FEATURES.md → Procedural Geometry** for detailed documentation.

---

## Procedural Part Generator

Create entirely new parts directly within the editor.

Generated parts are stored separately, survive game restarts, and can immediately be edited with PartSculptor.

### Available Shape Types

#### Structural Shapes

- Boxes
- Rounded boxes
- Prisms
- Frustums
- Pyramids
- Cylinders
- Cones

#### Hollow Shapes

- Tubes
- Hollow sectors
- Hollow hemispheres

#### Curved Shapes

- Arc sections

#### Doors

- Circular
- Triangular
- Dome
- Square
- Octagonal
- Cylindrical

### Additional Features

- Live preview
- Configuration preview
- Resource generation
- Fuel-switch generation
- Immediate editor instantiation

The generator can create both simple structural parts and resource-bearing tanks using supported fuel-switch systems.

See **ADVANCED_FEATURES.md → Procedural Part Generator** for complete technical documentation.

---

## Automatic Scaling Systems

PartSculptor recalculates supported values using a part's original configuration rather than repeatedly scaling already-modified values.

Supported systems include:

- Mass
- Cost
- Resource capacities
- Attachment geometry
- Supported fuel-switch integrations

Repeated edits never compound previous scaling calculations.

---

## Attachment Management

PartSculptor includes support for:

- Stack nodes
- Surface attachment nodes
- Node matching
- Node repositioning
- Face-aware attachment updates

Available options include:

- Stretch Children
- Match Node Sizes
- Match Attached Faces
- Copy Attached Morph Steps

See **ADVANCED_FEATURES.md → Attachment Handling** for detailed behavior.

---

## Compatibility Integrations

PartSculptor includes integration support for:

- B9 Part Switch
- RealFuels
- ModularFuelTanks
- Firespitter
- InterstellarFuelSwitch
- Configurable Containers
- Cryo Tanks
- Simple Fuel Switch
- Waterfall
- TweakScale

See **ADVANCED_FEATURES.md → Fuel Switch Integrations** and **B9 Part Switch Integration** for implementation details.

---

## Vessel Inspector

The Vessel Inspector provides:

- Original vs. modified values
- Resource reporting
- Preset management
- Settings management
- Scaled-part filtering
- Flight-mode inspection

Available in:

- VAB
- SPH
- Flight

---

# Requirements

## Required

- Kerbal Space Program 1.12.x
- ModuleManager
- ClickThroughBlocker
- ToolbarController
- SpaceTuxLibrary

## Optional

- TweakScale
- B9 Part Switch
- Waterfall
- Supported fuel-switching mods

None of the optional integrations are required for basic stretching or morphing.

---

# Installation

1. Install all required dependencies.
2. Copy the `GameData/PartSculptor` folder into your KSP `GameData` directory.
3. Launch KSP.

> Restart KSP whenever installing, updating, or changing ModuleManager patches.

---

# Quick Start

## Stretching a Part

1. Place a PartSculptor-enabled part.
2. Open the part's PAW.
3. Expand **Stretch Scale**.
4. Adjust:
   - Scale X
   - Scale Y
   - Scale Z

Alternatively:

1. Select the Stretch Tool.
2. Click a compatible part.
3. Drag the axis handles.

---

# Stretch Tool

Axis colors:

| Axis | Color |
|--------|--------|
| X | Red |
| Y | Green |
| Z | Blue |

## Keyboard Modifiers

| Input | Action |
|---------|---------|
| Shift | Snap scaling |
| Alt | Temporary proportional scaling |
| Ctrl | Temporarily lock X/Z |
| Shift + Alt | Proportional scaling with snapping |
| Shift + Ctrl | X/Z lock with snapping |
| Esc | Cancel drag |

## Undo and Redo

PartSculptor integrates with:

- Ctrl+Z
- Ctrl+Y

Each drag operation is stored as a single undo step.

---

# Face Morphing

Select the Morph Tool and click a compatible part.

Each editable face contains:

- Four corner handles
- Four edge handles

Each end of the part is fully independent.

## Face Tilt

Tilt can be adjusted:

- Interactively
- Numerically

The PAW displays both total tilt and individual axis contributions.

Example:

```text
12.6° (X +12.6°, Z 0.0°)
```

This represents the tilt relative to the part itself, not its orientation within the editor.

## Lock X/Z

Lock X/Z maintains the width-to-depth ratio of a face during resizing.

It affects:

- Face scaling
- Stretch scaling
- Scaling gizmos

It does not affect:

- Face tilt
- Face translation
- Radial resize

See **ADVANCED_FEATURES.md → Advanced Face Morphing** for complete details.

---

# Procedural Geometry

Procedural Geometry allows localized mesh editing.

## Ring Editing

Features:

- Height control
- Width control
- Depth control
- Tilt control
- Symmetry support

Maximum:

```text
6 rings per part
```

## Vertex Editing

Features:

- Direct vertex manipulation
- Group selection
- Soft selection
- Mirroring
- Collider updates
- Attachment-node updates

Maximum:

```text
64 inserted vertices
```

See **ADVANCED_FEATURES.md → Procedural Geometry** for complete technical documentation.

---

# Procedural Part Generator

Available from:

- Vessel Inspector
- PAW
- All Controls Window

Supports:

### Solid Shapes

- Box
- Rounded Box
- Prism
- Frustum
- Pyramid
- Cylinder
- Cone

### Hollow Shapes

- Tube
- Sector
- Hemisphere

### Curved Shapes

- Arc Sections

### Doors

- Circular
- Triangular
- Dome
- Square
- Octagonal
- Cylindrical

See **ADVANCED_FEATURES.md → Procedural Part Generator** for shape-specific behavior, fuel systems, and technical limitations.

---

# Presets

Two preset types are available.

## Absolute Presets

Set fixed X/Y/Z values.

Example:

```text
X = 2.0
Y = 1.0
Z = 2.0
```

## Relative Presets

Multiply existing values.

Example:

```text
X × 1.25
Y × 1.25
Z × 1.25
```

Custom presets survive updates and are shared across all craft.

---

# Vessel Inspector

Open Vessel Inspector using the PartSculptor toolbar button.

Features:

- Part filtering
- Hover highlighting
- Resource reporting
- Preset editing
- Settings management
- Flight inspection

## Configurable Defaults

- Match Node Sizes
- Match Attached Faces
- Copy Attached Morph Steps
- Stretch Children
- Lock Proportions
- Lock X/Z
- Face Morph Snap Increment

User settings are stored in:

```text
GameData/PartSculptor/PluginData/UserSettings.cfg
```

---

# Crewed Parts

Crewed parts are supported by default.

PartSculptor automatically includes compatible crewed parts while excluding:

- EVA Kerbals
- Flags
- Flag-only components

Crew-capacity increases remain limited by available IVA seating.

Always test:

- IVA functionality
- Hatches
- EVA access
- Crew assignments

after modifying crewed parts.

---

# Career Mode Limits

By default:

| Facility Level | Minimum | Maximum | Volume Limit |
|----------------|----------|----------|--------------|
| 1 | 0.75x | 1.5x | 3x |
| 2 | 0.5x | 3x | 27x |
| 3+ | 0.25x | 10x | 1000x |

Science and Sandbox modes ignore these restrictions.

---

# Compatibility

PartSculptor works with a wide variety of stock and modded parts.

Supported systems include:

- B9 variants
- Fuel-switch systems
- Docking ports
- Waterfall effects
- TweakScale

Always verify:

- Collision behavior
- Attachments
- Docking alignment
- Fuel-switching behavior
- Significant geometry edits

before flight.

---

# Troubleshooting

## Morph Handles Do Not Appear

Common causes include:

- Unsupported meshes
- Unsupported colliders
- Incompatible switching systems
- Missing PartSculptor module

Consult:

```text
KSP.log
```

for additional information.

---

## Fuel Capacity Appears Incorrect

Open the PAW after launch.

If the issue persists:

- Record the part name.
- List installed fuel-switching mods.
- Include any resource-monitor mods in bug reports.

---

# Advanced Documentation

See:

**ADVANCED_FEATURES.md**

Includes:

- Face Matching Systems
- Copy Attached Morph Steps
- Advanced Face Morphing
- Procedural Geometry Internals
- B9 Integration
- Fuel-Switch Integrations
- Export Morphed Parts
- Weld Parts
- Diagnostic Logging
- Configuration Reference
- Technical Limitations

---

# License

See:

- License.md