# In-game verification: generated sculptor module

- Generate a box with no resources and instantiate into an empty editor. Confirm exactly one ModulePartSculptor is present in the part and its saved GeneratedParts config; confirm the PAW sculpting controls work.
- Instantiate a second generated shape onto an existing craft. Scale and morph it, save the craft, restart KSP, reload, and confirm the module is not duplicated and geometry restores.
- Repeat with stock resources, each installed fuel switcher, all-switcher mode, and a generated door. Check the door retains its own module and the fuel setup remains intact.
- In the generator config preview, remove or duplicate ModulePartSculptor; Save must reject the edit. Reset to generated and confirm it can be instantiated.
- Generated parts must still be excluded from welding. As of 0.0.6.29, normal morphed and welded exports no longer add opt-out markers.
- Previously generated part configs are not rewritten.
