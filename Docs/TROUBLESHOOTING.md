# Troubleshooting

Use these steps and log checks to diagnose PartSculptor issues in the VAB/SPH and in flight[cite: 1].

## Morph Handles Don't Appear

Select the **Morph** tool and click the part[cite: 1]. If the part cannot be morphed, PartSculptor displays an on-screen reason and writes it to `KSP.log`, such as[cite: 1]:

* The part does not have `ModulePartSculptor`[cite: 1].
* Its mesh cannot be read[cite: 1].
* Its collider type is not supported[cite: 1].
* A robotic or transform-switching module is present, or its part-switcher configuration is incompatible with face morphing[cite: 1].

If no error appears and handles are still not visible, they may be behind the camera[cite: 1]. Orbit or zoom until the part is in view; handles on long or offset parts still appear even when the part's center is off-screen[cite: 1].

## In-Flight Fuel Display Shows the Original Upper Limit

For a stretched tank, PartSculptor refreshes the in-flight PAW when opened so the displayed maximum matches live `PartResource.maxAmount` (including vessels launched with an already-correct saved capacity), while ordinary fuel consumption does not rebuild the UI[cite: 1].

If the number still looks wrong, note whether you are checking the part's right-click menu or a separate resource-monitor mod, and include the tank name and fuel-switcher modules in your report[cite: 1].

## Diagnostic Logging and Screen Messages

* **`debugLogChanges` (`GameData/PartSculptor/PluginData/Settings.cfg`):** Controls `ScaleDebug` messages and startup logger level; requires a KSP restart after editing[cite: 1]. Diagnostic messages use `Log.Info` when enabled, restoration warnings use `Log.Warning` regardless of `debugLogChanges`, and settings path plus effective diagnostic/fallback values log via `Log.Info` subject to the logger level[cite: 1].
* **`[ScreenMessage]` in `KSP.log`:** Every PartSculptor screen message is logged to `KSP.log` as `[ScreenMessage]` with the exact message, code source, part title/name/instance, `partUrl`, and `configFileFullName` (when available) even when `debugLogChanges = false`, helping pinpoint the mod providing a part[cite: 1].
* **Specialized log tags:** Search `KSP.log` for `mirrored face inclination` (with `debugLogChanges = true`) when checking **Copy attached morph steps** tilt angles, `PG collision fallback` / `PG collision inventory` / `PG ring section bounds` for Procedural Geometry diagnostics, `[launch geometry]` for in-flight procedural restoration, and `Export collider:` during part export[cite: 1].