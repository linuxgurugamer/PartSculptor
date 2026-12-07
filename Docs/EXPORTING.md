# Exporting

PartSculptor includes an experimental exporter (**Export morphed part...**) in the editor PAW or All Controls window that writes a standalone part (`model.mu`, `part.cfg`, and copied source textures) under `GameData/PartSculptor/Exports/<name>/`[cite: 1].

## Export Workflow

1. Select **Export morphed part...** in the editor PAW or All Controls window[cite: 1].
2. Keep or enter a unique internal name using only ASCII letters, digits, underscores, and dashes—no spaces (a numbered suffix is suggested if needed, and existing export folders are never overwritten)[cite: 1].
3. Scroll the form to review module choices and messages; **Export** remains disabled until the name and required choices are valid[cite: 1].
4. Click **Export** to write the files, then **restart KSP** to load the new part[cite: 1].

Current visual geometry, active colliders, transforms, resource quantities/capacities, attachment nodes, and baked mass/cost are exported at native scale `1`[cite: 1].

## Config Basis and Preview Config

### Config Sources

* **Loaded (patched) config (default):** Builds from the loaded part configuration[cite: 1].
* **Use original part cfg as the basis:** Reads the matching literal `PART` block from disk via `part.GetPartFilePath()`, hiding module and IVA removal controls, copying original functional `MODULE` definitions unchanged while omitting patch-only modules and baked scaling/sculpting modules, and reading ordinary numeric part fields from the original file (comments and formatting are not copied, and a missing or non-unique PART block is reported while keeping the prior source)[cite: 1]. Live geometry, nodes, resources, mass, and cost are still baked, and model-effect and unsupported-section confirmations remain available[cite: 1].

### Preview Config

* **Preview config** opens an editable, scrollable window showing the generated `part.cfg`[cite: 1].
* **Save** keeps edits for the current export session without writing files; **Cancel** discards only unsaved preview edits; **Reset to generated** restores the current generated config (with **Save** confirming that reset)[cite: 1].
* **Export** writes the saved preview text (including comments) unchanged, provided the generated internal name, `MODEL` path, native scale, and positive mass are preserved; if the generated config changes after saving edits, a fresh review or reset is required[cite: 1]. Editing module definitions in the preview does not automatically recalculate mass/cost or alter the exported mesh[cite: 1].

## Module, Model, and Opt-Out Rules

* **Opt-out behavior:** New morphed and welded exports no longer write `ExcludePartSculptor` or `PartSculptorBakedExport = true` and do not copy baked sculpting state, so eligible exported parts receive a fresh `ModulePartSculptor` from ModuleManager on restart (older exports are not rewritten and the legacy flag remains supported)[cite: 1]. Add `MODULE { name = ExcludePartSculptor }` manually with standard `ConfigNode` line breaks to opt out[cite: 1].
* **Modules and IVA:** In normal mode, unsupported modules are listed with reasons and checked for removal by default (must be removed before export), while supported modules stay unless unchecked via **Review modules**[cite: 1]. Freezing model effects, omitting unsupported config sections, and removing IVA/crew capacity are separate choices[cite: 1].
* **Model and collider limits:** Animations, skinning, effects, runtime-only textures, and custom shaders (except case-insensitive `DepthMask`, which must be available in KSP on load) are not exported[cite: 1]. Colliders outside the model hierarchy are not exported, and the exporter does not synthesize arbitrary hulls when no reliable body collider is found (search `KSP.log` for `Export collider:` on failure or with `debugLogChanges` enabled)[cite: 1].
* **Licensing and testing:** Test exported parts in KSP (see `Tests/MORPHED_PART_EXPORT_0.0.6.3.md` for manual test scope) and only redistribute source textures/models when licenses allow[cite: 1].