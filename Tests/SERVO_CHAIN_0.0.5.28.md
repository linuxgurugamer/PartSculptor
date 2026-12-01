# Stock robotic chain reload and launch

1. Create a fresh craft with a base, stock piston stretched 2x, stock rotor at 1x on its moving end, and a probe core at 1x on the rotor's top stack node. Save while both joints are aligned. Reload repeatedly, without interacting until the recovery window completes (150 frames). Inspect both joints. Repeat with 0.5x and 3x pistons, different extensions/rotor angles, and resized rotors. An entirely unscaled chain is a control.
2. Test deliberately offset stack joins, additional rotor descendants, and ordinary B9/stock parts. User offsets should survive reload. Mouse interaction ends active recovery.
3. Launch a freshly aligned craft. Inspect the actual physical attachment and both node markers before moving either servo, then extend/retract and rotate. Repeat after quicksave/quickload. No live rigidbody teleport or joint rebuilding is performed.
4. If a craft already saved an unintended gap, detach and reattach the probe in the VAB to establish a new intended gap; the recovery preserves previously saved offsets instead of silently removing intentional offsets.
5. If the gap persists enable debugLogChanges. Capture KSP.log entries `[robotics]` `flight pre-joint servo restore`, `pre-joint node`, `flight chain join`, and `[load attach]` with `servo chain=True`. Include the exact piston/rotor part names, scales, starting extension, and whether the node marker or attached probe is displaced. This distinguishes unresolved transforms and already-incorrect joint anchors.

Offline tests verify source paths and reference coordinate calculations only. Stock robotics runtime, joint timing and compilation against KSP assemblies still require testing.
