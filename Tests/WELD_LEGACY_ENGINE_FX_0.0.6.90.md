# Legacy engine FX welding (0.0.6.90)

In KSP 1.12.5:

1. Pick a legacy `ModuleEngines` part with `fx_*` and `sound_*` definitions. Weld it to a connected tank. Preview the CFG: the engine is `ModuleEnginesFX`, its propulsion fields and curves are retained, and converted legacy values have been replaced by an `EFFECTS` stanza. Unrelated legacy groups are left alone.
2. Repeat with two identical engines attached at different positions or orientations. The preview should show one merged engine with summed thrust and heat, one shared running/power group, and independent `engine_<source index>_fx_<slot>` particle transforms in the MU. Existing non-legacy EFFECTS are preserved. Compare the new part to the original craft after restarting KSP; throttle, engage, disengage, flameout, gimbal, particle positions/directions and audio all need flight verification.
3. Try a modern ModuleEnginesFX engine: its existing EFFECTS and module stay unchanged. Try a different engine type: selection remains blocked. Try static snapshot: converted engine effects, synthetic transforms and engine modules are omitted.
4. Check both original disk and patched config modes. The conversion works on export copies, not editor objects or original configs. Generated transform names must agree between the CFG preview and MU. Unsupported custom FX groups are not automatically converted. Legacy prefab availability, direction, position scaling (loaded rescaleFactor), and generated audio/particle curves require KSP runtime verification.

Offline tests: `python -m unittest discover -s Tests/python_regressions -p test_weld_legacy_engine_fx_0690.py -v`.
