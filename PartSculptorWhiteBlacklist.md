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

## Combining configurations

- Repeat a key to restrict multiple parts.
- A part may appear under more than one key.
- Restrictions from all matching configuration blocks are combined, allowing multiple mods to supply their own lists.
- Duplicate entries are ignored. Part names are matched case-insensitively, with underscores and periods treated equivalently.
- `lockPart` takes precedence over individual restrictions.
- Despite its name, the current configuration supports blacklist restrictions only; there is no whitelist override.

An example configuration is included at `GameData/PartSculptor/Patches/PartSculptorWhiteBlacklist.cfg`. Restart KSP after changing the configuration.
