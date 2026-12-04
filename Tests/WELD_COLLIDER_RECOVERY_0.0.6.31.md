# Manual KSP regression checklist

- Stock Mk1-3 with FL-T400 above it: start Weld parts from the pod, select both, acknowledge functional warning, export. Repeat with the tank as reference and with static snapshot enabled. Confirm the tank and pod each have solid collision on the new part after restart; retained airlock/ladder volumes must remain triggers.
- On geometry/collider validation failure (or with debugLogChanges enabled), search KSP.log for `Export collider:` if export fails; record the tank's paths, component types, active/enabled/trigger states, prefab states and reasons. Missing visible geometry and missing solid collision should be distinguishable.
- Try a stock primitive collider and a mesh collider with an unconventional name whose prefab is solid. Compare live and prefab flags before/after export. No flags or meshes may change.
- Check inactive B9 alternatives, surface-attach helpers, multiple same-name transforms and multiple collider components. Do not export inactive variants or promote interaction triggers.
- Morph a primitive and a multi-ring mesh, then export. Ensure the proxy replaces the native primitive and all enabled ring bands survive. At identity do not export the disabled proxy.
- Verify disabled solid-prefab recovery only when no active solid exists. A genuinely unsupported or unidentified body must still fail rather than invent physics.
- Verify the welding window remains responsive and procedural/robotics restrictions are unchanged.

Offline Python checks are static contracts only. Compile and run with KSP 1.12 to validate physics and actual tank behavior.
