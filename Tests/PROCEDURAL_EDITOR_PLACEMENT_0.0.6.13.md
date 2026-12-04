# Manual acceptance: independent procedural placement

1. Open the generator in VAB and SPH using stock and alternate skins. Verify the square image is the same height as the three shape-button rows and changes with shape; the live wireframe remains immediately below the grid.
2. Click Instantiate in editor with a unique name, without clicking Export. Confirm grey visual geometry, colliders, normal root placement or held-part placement, and no files in Exports for that name. Verify model.mu, generated.png and part.cfg under GeneratedParts/name and the MODEL URL there.
3. Save/reload the craft, launch, restart KSP and reload the saved craft. Verify geometry, mass, attachment nodes, and hollow bore collisions. Do not delete the backing files while a craft uses this part.
4. Click Export part with another name. Confirm Exports files are written and no part is placed. Check duplicate names across both directories and the loaded part database are refused, including case and underscores normalized by KSP.
5. Edit config mass/title and save; instantiate with that edited config. Confirm the retained values; the backing config is reserialized to change the MODEL URL. Export separately with another name to preserve manually edited comments. Stale edited configurations must be rejected for both actions.
6. Test a held part, invalid geometry, unsupported compiler and scene change. Confirm no unexpected placement and release of editor locks; if live compilation fails but backing files were saved, restart KSP to load them. Check the log for runtime compiler errors.
