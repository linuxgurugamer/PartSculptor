# Engine-aware weld selection

Manual KSP editor checks (both config sources, including static snapshots):

1. Begin on a tank with two identical engines A and another engine B connected through tanks. Select A. B must immediately be greyed out and marked [Different engine]; the other A and connected non-engine parts remain selectable. Deselect both A engines; B becomes selectable. Select B; both A rows are disabled.
2. Begin on an engine A as reference. B must already be disabled; Clear selection keeps reference A and the restriction. Reopen on a non-engine reference to change type.
3. With A selected, use Select all and Select branch. Both skip B and cannot reach a new part through B; matching A and otherwise connected non-engine parts are selected. With no engine selected, both choose the first reachable engine in breadth-first traversal order and skip incompatible engines thereafter. Select branch traverses descendants only; Select all also traverses reciprocal parent connections.
4. Remove a bridge to the last selected engine; disconnected selections are pruned and other engine types unlock. Clear selection on a tank similarly unlocks other types.
5. Change live thrust/heat values on a selected engine via an external editor operation. After cache refresh, any newly incompatible selected engine remains removable and final validation blocks preview/export until resolved. Unselected incompatible engines cannot be added.
6. Cosmetic variants/orientations remain compatible per the 0.0.6.88 identity rules. Confirm summed thrust and heat in preview for matching engines, and ordinary non-engine weld behavior unchanged.
