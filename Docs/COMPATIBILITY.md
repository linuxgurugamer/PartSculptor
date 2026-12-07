# Compatibility

PartSculptor is built for **KSP 1.12.x** and integrates with several stock systems and popular mods while enforcing exclusions and boundaries to keep parts and craft stable[cite: 1].

## Supported Mods and Part Systems

* **Fuel and part switchers:** Supported across B9 Part Switch, ModularFuelTanks, RealFuels, Firespitter, InterstellarFuelSwitch, Configurable Containers, Cryo Tanks, and Simple Fuel Switch, with custom integration code for B9 Part Switch, ModularFuelTanks, RealFuels, Firespitter, and InterstellarFuelSwitch[cite: 1].
* **B9 Part Switch:** Reconciles B9-managed `PartResource.maxAmount` in the editor and on entering flight without altering fuel amounts or refilling partially emptied tanks[cite: 1]. Scales signed `volumeAddedToParent` on child switchers (`parentID = ...`) from its original value by the part's total X/Y/Z and face-morph volume factor (including inactive subtypes)[cite: 1]. Accepts `ModuleB9PartSwitch` fields `affectFARVoxels`, `advancedTweakablesOnly`, and `parentID`, and supports repeated `transform = ...` static mesh switches across active and inactive variant meshes[cite: 1].
* **ModularFuelTanks & RealFuels:** `ModuleFuelTanks` volume tracks stretched and morphed geometry, using RealFuels 15.16.1 `ChangeTotalVolume()` with utilization-aware total volume (plus older MFT callback/message fallbacks), leaving fuel allocation to MFT/RealFuels[cite: 1].
* **TweakScale:** Coexists with TweakScale, supporting `TWEAKSCALEEXPONENTS` and `TWEAKSCALEBEHAVIOR`, and ships `Patches/ScaleExponents.cfg` as fallback definitions when TweakScale is absent[cite: 1].
* **Other integrations:** Works with docking ports and engine effects (including optional Waterfall effects)[cite: 1].

## Crewed Parts and Presets

### Crewed Parts

* The single ModuleManager patch adds `ModulePartSculptor` to eligible parts—including command pods and cockpits—without requiring PatchManager or an opt-in step[cite: 1].
* Crew capacity only increases up to the seats available in the part's IVA; stock pods do not gain extra usable seats simply by growing[cite: 1].
* EVA Kerbals (`KerbalEVA`, `kerbalEVA*`), planted flags (`FlagSite`, `flag`), and standalone flag panels (`FlagDecalBackground`, `flagPart*`) are excluded both by the patch and at runtime, while regular crewed parts and parts with flag decals remain eligible[cite: 1].
* Test crewed parts—especially IVAs, hatches, EVA, and crew assignment—carefully[cite: 1].

### Presets

* **Absolute** presets set X/Y/Z to fixed values; **Relative** presets multiply current X/Y/Z values[cite: 1].
* The PAW's **Scale preset** dropdown shows absolute presets and displays **Custom** when manually edited (or when older craft scales do not match an absolute preset); loading a preset label never reapplies the preset[cite: 1].
* **Browse presets** shows all presets, and **Repeat preset** reapplies the last preset used (including relative presets)[cite: 1].
* Create or duplicate presets via **Vessel Inspector → Edit presets** (`New from current scale` or `Duplicate selected`)[cite: 1]. Built-in presets live in `GameData/PartSculptor/PluginData/Presets.cfg`; custom presets save to `GameData/PartSculptor/PluginData/CustomPresets.cfg` so they persist across updates and craft[cite: 1].

## Limitations and Exclusions

* **Excluded by ModuleManager patch:** Parts that already have `ModulePartSculptor` or contain `ProceduralPart`, `WingProcedural`, `SmartTankPart`, `DiameterMatcher`, or `TextureDefaulter` are skipped[cite: 1].
* **Modular Segmented SRBs:** Automatic injection skips parts with a `MODEL` path under `ModularSegmentedSRBs/`; for legacy `mesh =` parts, check the loaded ModuleManager cache and add an explicit part-name exclusion if needed[cite: 1].
* **B9 face-morph boundaries:** Nested `SUBTYPE { NODE { ... } }` stack-node modifiers (`position`, `positionOffset`, `size`, with exact/glob/regex names) and `SUBTYPE { MODULE { ... } }` blocks (ignored by the morph safety check) are supported, whereas `TRANSFORM { ... }` blocks that reposition/rotate/scale model geometry, separate `node = ...` visibility switches, and `MATERIAL` blocks are unsupported for face morphing[cite: 1]. Numeric scalar/vector unrecognized B9 fields are rejected while unknown nonnumeric fields pass the compatibility-value filter and unrecognized nested nodes are rejected[cite: 1].
* **General cautions:** PartSculptor does not automatically alter engine thrust or unrelated module stats[cite: 1]. Always back up craft and test collisions, attachments, docking alignment, animations, and mod combinations before flight[cite: 1].