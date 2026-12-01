# Ring near end face regression (0.0.5.35)

Manual KSP 1.12.5 test (not executed in the offline environment):

1. In the VAB, attach an FL-T800 above a Mk1-3 Command Pod. Disable Match node sizes and Match attached faces; do not morph either face.
2. Add a ring to the tank and drag its green center handle down to the minimum height (about 1.501%). Repeat at 99%. Confirm the ring moves and the tank profile, stack node and attachment remain unchanged.
3. Shift-drag a perimeter handle to widen the lower ring. Confirm the collision hull follows the deformed body, including the short end band. Attach a small radial part to the lower and upper sections and inspect alignment.
4. Restore X/Z to 1 and tilt to zero; confirm the extra collision objects disappear when there are no individual vertex edits. Repeat resize, save/reload, clone and reset.
5. Repeat with a parent face morph, then an individual vertex edit. Confirm normal geometry validation still applies.
6. If rejected, capture the complete `ProceduralGeometryTool.Commit` screen-message line and any `PG ring collision rejected` lines from KSP.log. These are logged even without debugLogChanges. For accepted shapes, enable debugLogChanges to inspect section bounds.

A neutral profile only subdivides rendered meshes, not native collision topology. Non-neutral or individual-edit profiles retain collision validation. Thin-band affine conditioning retries hull construction before point sampling; true degenerate sections can still be rejected. The parent matching action is not part of the ring commit.
