# Model-body collider recognition (0.0.5.30)

1. In a fresh VAB session with Generate vertex collision fallback disabled, add a stock Mk1-3 pod. Enter PG Vertices, insert a vertex on the main shell, and drag it outwards. The edit should commit rather than snap back. Check the log for a selected collision surface under M1-3/COL; an active trigger body is allowed when identified by the prefab or conventional body name.
2. Inspect the main collider using a collider visualizer before and after the edit. Verify its trigger and enabled flags have not changed. Airlock, ladder and Surface Attach Collider helpers must not receive localized vertex edits. Check volume, undo, and deletion of the edit.
3. Repeat on a cube and cylindrical tank. Save/reload the craft and launch; verify the physical surface and node alignment. Verify the original collider geometry returns when vertex edits are removed.
4. Repeat with a B9 part with alternate geometry; ensure inactive alternatives are not selected for active edits. A disabled native collider must not be force-enabled. A genuinely unsupported part may still require the opt-in visual hull fallback.

Conventional collider names are a heuristic when prefab evidence is unavailable. The actual in-game states and physics behavior require testing in KSP; the offline Python checks do not run Unity.
