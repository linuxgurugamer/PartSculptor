# Weld thrust provider indices (0.0.6.78)

In-game acceptance checks (not yet run):

- For final modules in this order: ModuleCommand, ModuleEnginesFX, ModuleGimbal, ModuleEngines, ModuleAlternator, ModuleEnginesFX, verify engine provider indices 1, 3, 5. Count all MODULE nodes, starting at 0; ignore non-module nodes and comments.
- Weld engines whose source engine is preceded by a command or other module. Verify the explicit source index is resolved in the complete source MODULE list, not an engine-only list.
- Place ModuleCargoPart, ModuleInventoryPart, or ModuleJettison before an engine in the source config. Verify the original slot still resolves correctly but the omitted module consumes no output slot.
- Weld repeated engines and verify their provider references use the retained engine's final absolute module index. Verify a later distinct engine's index accounts for preceding consolidated non-engine modules.
- Weld a multi-mode engine and verify each mode is referenced using its actual final module position. Test both original and patched config selection.
- Verify missing ModuleSurfaceFX indices default to source module zero; invalid or non-engine references produce a report warning rather than guessing.
- Conditional MODULE nodes count in generated CFG order. Review the indices after ModuleManager removes, adds or reorders modules, or if preview edits change module order.
- Ordinary single-part exports and original vessel configurations remain unchanged.
