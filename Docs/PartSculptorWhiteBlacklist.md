# PartSculptor lock configuration

Starting with PartSculptor 0.0.6.154, mod authors can restrict PartSculptor functionality for specific parts by supplying a configuration file anywhere under `GameData`.

## Configuration format

Use a `LOCKS` child node inside a top-level `PARTSCULPTOR` node, not a module inside a `PART` node. No PartModule needs to be added to the affected parts. The previous `MODULE` / `name = PartSculptorWhiteBlacklist` format is no longer read.

```cfg
PARTSCULPTOR
{
    LOCKS
    {
        lockScaling = partA
        lockScaling = partB
        lockVertexDeformation = partC
        lockGeometryTransforms = partD
        lockWelding = partE
        lockPart = partF
    }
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
| `ignoreModule` | Omit a named source PartModule from welds and suppress its unsupported-module warning. |

## Combining configurations

In 0.0.7.53, move custom entries from the former PartSculptorLocks.cfg
into LOCKS children of Rules.cfg or another PARTSCULPTOR root, and remove
the obsolete shipped file. Legacy top-level PARTSCULPTOR_LOCKS nodes are
no longer read.

- Repeat a key to restrict multiple parts.
- A part may appear under more than one key.
- Restrictions from all matching configuration blocks are combined, allowing multiple mods to supply their own lists.
- Duplicate entries are ignored. Part names are matched case-insensitively, with underscores and periods treated equivalently.
- `lockPart` takes precedence over individual restrictions.
- Despite its name, the current configuration supports blacklist restrictions only; there is no whitelist override.

For module-based part exclusions use `action = Exclude` in `Rules.cfg`. See [weld rules](WeldRules.md).

`ignoreModule` is global and weld-only. Repeat it for each module class name (case-insensitive exact match, not a part name or wildcard). It does not change the source part, override safety exclusions, or remove required generated weld metadata. Use it for modules whose functionality you intentionally do not need; dependent modules may require review. The shipped module rules are in `Rules.cfg`.

An example configuration is included at `GameData/PartSculptor/Rules.cfg`. Restart KSP after changing the configuration.
