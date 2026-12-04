# In-game checks: export without automatic opt-outs

- Export a morphed stock part with each config source and with static snapshot options. Preview and save without adding markers. Verify the saved cfg contains neither ExcludePartSculptor nor PartSculptorBakedExport, and no copied sculpting state.
- Weld eligible stock parts with and without functional modules. Verify the same cfg requirements and that the existing procedural/robotic welding restrictions remain.
- Restart KSP with ModuleManager. Verify eligible exports receive one fresh ModulePartSculptor, retain baked geometry at scale 1, and can be sculpted again. Check save/reload and resource values.
- Export a previously marked source (if eligible). Verify the old markers are not copied. Manually adding one ExcludePartSculptor in the preview remains valid; old marked parts remain excluded by the existing patch.
- Instantiate a generated part and verify it still has exactly one explicit ModulePartSculptor and no opt-outs.
