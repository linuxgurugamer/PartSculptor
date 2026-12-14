# PartSculptor White/Blacklist Configuration

Starting with PartSculptor 0.0.6.154, mod authors can restrict PartSculptor functionality for specific parts by supplying a configuration file anywhere under `GameData`.

## Configuration format

Use a top-level `PARTSCULPTORWHITEBLACKLIST` node, not a module inside a `PART` node. No PartModule needs to be added to the affected parts. The previous `MODULE` / `name = PartSculptorWhiteBlacklist` format is no longer read.

```cfg
PARTSCULPTORWHITEBLACKLIST
{
    lockScaling = partA
    lockScaling = partB
    lockVertexDeformation = partC
    lockGeometryTransforms = partD
    lockWelding = partE
    lockPart = partF
    excludePartsWithModule = ProceduralPart
    excludePartsWithModule = WingProcedural
    excludePartsWithModule = SmartTankPart
    excludePartsWithModule = DiameterMatcher
    excludePartsWithModule = ModuleCarnationVariablePart
    ignoreModule = ModuleCargoPart
    ignoreModule = ModulePartInfoInPaw
    ignoreModule = ModuleDragModifier
    ignoreModule = ModuleTripLogger
    ignoreModule = ModulePartVariants
}
```

Replace the example names with the internal part names (`name` in the part configuration), not their display titles.

## Available restrictions

| Key | Description |
| --- | --- |
| `lockScaling` | Disable scaling for the specified part. |
| `lockVertexDeformation` | Disable individual vertex deformation. |
| `lockGeometryTransforms` | Disable geometry transformations, such as face morphing and procedural ring transformations. |
| `lockWelding` | Prevent the part from being welded. |
| `lockPart` | Disable all PartSculptor functionality for the part. |
| `excludePartsWithModule` | Prevent welding any part containing the named module, even in static snapshot mode. |
| `ignoreModule` | Omit a named source PartModule from welds and suppress its unsupported-module warning. |

## Combining configurations

- Repeat a key to restrict multiple parts.
- A part may appear under more than one key.
- Restrictions from all matching configuration blocks are combined, allowing multiple mods to supply their own lists.
- Duplicate entries are ignored. Part names are matched case-insensitively, with underscores and periods treated equivalently.
- `lockPart` takes precedence over individual restrictions.
- Despite its name, the current configuration supports blacklist restrictions only; there is no whitelist override.

`excludePartsWithModule` is global and weld-only. Starting with 0.0.6.171, use this key instead of the former `lockWeldingModule` key, which is no longer read. Repeat it for each module class name. It checks live module names, inherited class names and loaded `MODULE` config names case-insensitively, even for disabled modules. The entire part is excluded and cannot be the reference part. Branches disconnected by an excluded part are also ineligible. It takes precedence over `ignoreModule`. `ProceduralPart`, `WingProcedural`, `SmartTankPart`, `DiameterMatcher`, and `ModuleCarnationVariablePart` are blocked by default; built-in procedural-part safeguards still apply. Other editing operations are unaffected by this key.

`ignoreModule` is global and weld-only. Repeat it for each module class name (case-insensitive exact match, not a part name or wildcard). It does not change the source part, override safety exclusions, or remove required generated weld metadata. Use it for modules whose functionality you intentionally do not need; dependent modules may require review. The five example ignore entries are enabled by default.

An example configuration is included at `GameData/PartSculptor/PartSculptorBlacklist.cfg`. Restart KSP after changing the configuration.
