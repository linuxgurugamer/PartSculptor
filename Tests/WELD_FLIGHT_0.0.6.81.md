# Welded launch vibration diagnostic

1. Enable `debugLogChanges = true` in `GameData/PartSculptor/PluginData/Settings.cfg`, rebuild/install the DLL and restart KSP.
2. Launch a stock Mk1 pod plus FL-T400 and compare it to an existing welded equivalent (no re-export required). Use SAS off, no thrust, and the Surface navball mode. Approximately 175 m/s in Orbit mode at KSC is normal; Surface speed should be near zero.
3. Check whether the camera still vibrates. Compare the welded part alone with the welded part plus a separate stock part; try holding it above the pad with launch clamps to isolate ground contacts.
4. Inspect KSP.log for `[weld-flight]`. Confirm `passive startup: baked geometry retained` for the untouched weld. Compare situation, surface speed, orbital speed, altitude, angular velocity, mass, center of mass, inertia tensor and collider ownership. Missing or misowned solid colliders require investigation.
5. Confirm an explicitly stretched or morphed weld restores normally on launch, and ordinary stock parts and scaled piston chains remain unchanged.
6. If vibration persists, provide KSP.log, the generated part folder (`part.cfg`, `Localization.cfg`, `model.mu` and textures), and the craft file. A collider/model problem cannot be diagnosed conclusively from the navball reading alone.

This is a targeted preventive startup change plus read-only diagnostics, not a confirmed fix for the reported vibration. Unity/KSP runtime validation is required.
