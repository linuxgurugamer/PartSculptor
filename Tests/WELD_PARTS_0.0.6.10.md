# Weld parts acceptance checks

- Open Weld parts from the PAW; verify it is absent from All Controls. Confirm the default name has `_Welded` suffix and unique names are suggested. Check only connected selections are accepted.
- Weld two fuel tanks with different temperatures, crash tolerances, entry costs and drag properties. Preview the config and compare the title and description with the reference part. Numeric properties should use the lower configured value; unique fields should be retained. Mass, cost and crew capacity (if retained) should add. Missing common safety values use the previous defaults.
- Use two tanks with different fill levels, including a morphed tank. For each resource, expect one RESOURCE node with the sum of live amounts and maxAmounts, not prefab capacities. Add a tank with a different resource; expect its separate RESOURCE node. Flow state is false if any contributing tank has flow disabled.
- Confirm internal stack nodes are absent; external nodes are transformed; new MODEL path and exclusion marker appear once. Functional modules and one IVA are retained by default, with warning; static-only removes them. Unsupported geometry-specific sections are not copied.
- Edit and save preview, export, restart KSP, and inspect loaded part. Test attached geometry, tank capacity, resource flow, mass, cost, category and functional modules. No source part is modified by export.

These checks require KSP; Python tests inspect source contracts, not KSP runtime behavior.
