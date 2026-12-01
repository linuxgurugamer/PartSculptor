# Endpoint rings — 0.0.5.36

Manual KSP 1.12.5 checks (not executed in offline regression suite):

1. Put an FL-T800 above a Mk1-3 pod. Open PG Rings. Add a ring, drag green handle upward until Height (%) is 100, then Shift-drag a perimeter handle inward. The existing cap must shrink with no stock-diameter disk above it. Try X/Z = 0.5 numerically. The top attachment node should retain its center and update its size tier.
2. Set height 0 and resize the bottom; the attached pod must not translate for an untilted centered ring. Tilt the ring and inspect stack-node pose and child-follow behavior. Automatic face matching is not added by PG.
3. Add a neutral middle ring and a second endpoint ring. Interior rings create collision sections; endpoint rings do not create thin cap bands. Test surface attachment at several heights, save/reload and launch. Reset rings and confirm stock mesh, nodes and colliders return.
4. Load an older 99% ring: its original shape must be preserved until explicitly moved to 100%. Drag it to the top or type 100 and Apply ring changes.
5. Test undo, symmetry and supported B9 alternatives. Check the volume multiplier for a simple straight cylinder with a 0.5x top and unmodified bottom (7/12 of its original ideal volume). Actual irregular shapes remain approximate.
