# Stock robotics reload

Use KSP 1.12.5 with Breaking Ground; back up the original craft and save.

1. In VAB, attach an unscaled stock hinge, rotational servo, piston or rotor to a tank. Attach a second part to its moving stack node. Record node and child positions.
2. Scale the servo to 2x uniform, then save/reload three times. Check free stack node icons and attached child positions against the model. No accumulating scale or gap should appear.
3. Repeat at 0.5x, nonuniform (1,2,1), and with a nonzero saved servo angle/extension. Actuate the servo after reload; ensure its moving nodes follow the model and fixed nodes stay fixed. Reset to 1x.
4. Repeat with a deliberate editor stack offset. The existing post-load gap restoration should preserve the offset. Verify no new offset after resaving.
5. Launch an expendable test vessel, quicksave/reload, and verify node poses and joint behavior with stock and with KSPCommunityFixes. Flight rigidbody hierarchies can differ; unsupported mappings are intentionally not guessed.
6. Repeat with ordinary nonrobotic and B9 parts. Existing node recovery must remain unchanged.

Enable `debugLogChanges` in Settings.cfg for `[robotics]` node position diagnostics. Look for `Robotic node transform mapping unavailable` if the stock moving object could not be mapped uniquely. Record the exact part internal name, saved servo angle/extension, scale, and whether the failure is in the editor or flight.

Offline tests check source paths and coordinate math, not stock servo initialization, joint anchors or actual KSP behavior. Infernal Robotics and other third-party implementations are not covered by this stock-specific change.
