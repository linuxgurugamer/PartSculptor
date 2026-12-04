# Piston flight travel units

Hypothesis: a stock piston consumes native travel coordinates in flight after model scaling, while the editor preview requires scaled distances. Convert the persisted target, soft limits and launch position to native units on flight startup, and back to scaled units in the editor. Hard limits are calculated from the stock prefab, not the last applied limits. This is not confirmed by a runtime test.

Use a fresh launch of the large piston at 0.5x, with zero, half and full extension. Compare physical stroke with an unscaled piston; check 2x, stacked pistons, revert to editor, quicksave/quickload and flight PAW limits. Flight PAW values may now be in native rather than physical metres. If physical travel is still wrong, enable debugLogChanges and collect `[robotics]` piston travel scene lines and actual measured stroke. No live joint rebuild or teleport is attempted.
