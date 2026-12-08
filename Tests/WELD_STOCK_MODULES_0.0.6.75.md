# Weld module consolidation — in-game checks

Use fresh exports, restart KSP and review the generated config before flight. Run in both original and patched config modes. The Python checks are source contracts, not Unity or KSP execution.

- Weld two command pods and a probe core. Check summed PART CrewCapacity, one ModuleCommand per conditional header, first configured CONTROLPOINT, minimumCrew = 0 if the probe is crewless, and highest configured ModuleSAS SASServiceLevel. The retained IVA is still only the first source IVA. Check crewed and uncrewed control, CommNet and SAS.
- Weld aligned reaction wheels (e.g. 5/5/5 and 10/10/10); expect 15/15/15, summed RESOURCE rate by resource name. Check torque and EC use.
- Weld science containers; expect one, greatest storage range, and permissive storage/recovery flags. Collect, store and recover data.
- Weld matching combinable transmitters, with power P and exponent e; expect one module at P*n^e (e.g. two identical 1M antennas at 0.75 exponent => 1,681,792.83). Non-combinable duplicates retain a single antenna's power. Different transmitter definitions remain separate. Check transmission, signal range and deploy dependencies.
- Weld lifting surfaces; expect summed deflectionLiftCoeff and first transform/orientation. Check center of lift, drag and lift in flight; this is an approximation rather than separate forces at each original surface.
- Weld duplicate color changers and flag decals; identical shader property / flag texture quad keys collapse, distinct keys remain. Verify lights and flags.
- Weld two different engines that both use thrustTransform and gimbal (and optionally another copy of the first). Expect numbered transform names in config and MU (one numbered group per distinct engine configuration, same group for identical copies), matching gimbal targets, no collisions with existing suffixes, and combined thrust for identical engines. Verify both engine types, gimbal direction, propellant flow, throttle and distinct modes. Live editor objects must retain their original names. Custom references and multi-mode engine IDs may need manual repair.
- Repeat preview generation and export; numbering must remain stable. Test static-only mode and ordinary exports; neither should receive these merge rules.
- Conditional MODULE headers that differ are deliberately not merged; ModuleManager can still modify the resulting part after restart.
