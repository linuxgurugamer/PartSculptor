# B9PartSwitch welding — in-game test plan

Use two connected resource-only B9 tanks, with the same SUBTYPE names/order, settings, tankType and resource overrides; differing baseVolume and additive subtype values are permitted. Set the same subtype on both. If modules are supplied by ModuleManager, choose After ModuleManager patches.

1. Example base volumes 100 and 250, subtype volumeAdded 2 and 3, addedMass 0.1 and 0.2, addedCost 10 and 20. Preview must contain one MODULE with baseVolume 350 and corresponding subtype values 5, 0.3 (within float tolerance), and 30. A matching volumeMultiplier must remain unchanged. Inline RESOURCE unitsPerVolume and fill settings must not be multiplied.
2. Reload the welded part, verify capacities for every subtype, and compare dry mass/cost with the originals. Removed B9 modifiers must not be baked on top of the merged B9 module. Verify the shared selected subtype is initially active. Try two parts with different active subtypes; preview and export must refuse.
3. Repeat with a PartSculptor-scaled tank: verify the live baseVolume is used in the sum. Test original and patched config modes independently. In-game verification is required for externally scaled B9 volume factors and patch expressions.
4. Combine incompatible definitions managing the same resource: preview/export must refuse; with disjoint resource sets, independent modules must have distinct IDs. Check a parent/child pair from a single part survives; ambiguous parent IDs must refuse.
5. Include a visual-only B9 switch: only live geometry should be exported, no visual B9 definition. Static welding should omit all B9 modules and preserve live resource snapshots.
6. Check engine thrust/heat/effects and ModuleSurfaceFX indices on a weld that also contains merged B9 tanks. Indices must reflect the final MODULE order.

Offline source checks are not a substitute for running these tests with KSP and B9PartSwitch installed. Mixed fixed and switched tanks sharing resources, third-party references to moduleID, and other fuel-switch modules need manual review.
