# Welding

The experimental **Weld parts...** tool combines two or more connected parts in the editor into a single new part without modifying or replacing the original vessel[cite: 1].

## Selecting Parts and Exporting a Welded Part

1. Open **Weld parts...** from the reference part's PAW or All Controls window in the editor[cite: 1].
2. Select two or more connected parts (or use **Select branch** / **Select all**)[cite: 1].
   * Only parts adjacent to the current selection can be added individually, and removing a connecting part also deselects any disconnected branch[cite: 1].
   * Detached parts are excluded[cite: 1].
   * Blocked parts—including procedural parts (such as PartSculptor-generated parts), Infernal Robotics parts, and stock Breaking Ground robotics parts—are disabled and labeled in the list even if module removal is enabled, and parts beyond a blocked joint cannot be reached through it[cite: 1].
   * Ordinary parts modified with PartSculptor remain eligible[cite: 1].
3. The reference part sets the new part's origin and orientation[cite: 1].
4. Acknowledge the warning when functional modules or crew/IVA are present, optionally inspect or edit **Preview config**, and click **Export welded part** (suggested name ends in `_Welded`)[cite: 1].
5. **Restart KSP** to use the new part from the reference part's category (or the first available category)[cite: 1].

## Geometry, Modules, Resources, and Config Basis

* **Model and colliders:** The exported MU contains each selected live mesh and collider in its original relative pose with a shared material/texture table[cite: 1]. Enabled skinned meshes are baked in their current editor pose using `SkinnedMeshRenderer.BakeMesh` (preserving materials and local transforms, skipping disabled skins/inactive objects, without bones/skin animation or automatic solid colliders)[cite: 1]. The MU remains a static model snapshot—animation clips, effects, and inactive model objects are not exported[cite: 1].
* **Nodes, mass, cost, and crew:** Internal attachment nodes are omitted; remaining stack nodes get unique IDs and reference-local poses, and at most one external/unused surface-attachment node is retained (reference preferred; multiple external surface nodes are rejected)[cite: 1]. Dry mass and cost bake enabled modifiers from non-retained modules (retained modules compute runtime modifiers), resources sum by name (disabling flow if any source had flow disabled), and the config uses the reference part's tech node, combined entry cost, mass-weighted center of mass, conservative structural limits, fresh drag settings, summed crew capacity, and one retained `INTERNAL` reference (reference preferred, else first selected IVA)[cite: 1].
* **Config source (`Original config files` vs. `After ModuleManager patches`):** Choose **Original config files** (default) to read literal `PART` blocks from disk (or **After ModuleManager patches** if a part was created/renamed by a patch)[cite: 1]. Both preserve source-file `//` comments (including inline and shared-file comments) in a file-labelled section of the Welded module once per source file and log `[weld-config]` on export; changing the config basis discards saved preview edits and regenerates the preview[cite: 1].
* **Static-snapshot toggle:** A toggle (shown only when relevant features exist in the selection) can restore geometry-only behavior[cite: 1].

## Limitations

* Retained functional modules are experimental and may need manual cleanup or repairs for named transforms, external node IDs, module dependencies, or mass/cost modifiers[cite: 1].
* Non-convex moving colliders, non-unit part-root scale, and unsupported textures remain unsupported[cite: 1].
* External surface children are not exported unless selected, and existing vessel attachments are not automatically remapped[cite: 1].
* ModuleManager still processes the exported part upon KSP restart[cite: 1].