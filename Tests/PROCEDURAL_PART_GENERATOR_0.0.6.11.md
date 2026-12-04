# Procedural part generator acceptance checklist (0.0.6.11)

## Open and preview

- Open the Vessel Inspector in an empty VAB or SPH and click Generate procedural part...; no selected craft part is required. Also open via the PAW and All Controls.
- Set box width 2, height 3, depth 4, corner/chamfer zero; confirm material volume 24 m³. Change corner radius to 0.2; check rounded edges. Change end chamfer to 0.1; verify beveled ends. Box end bevel is a proportional inset based on the smaller half-width; on a non-square box the two inset distances differ.
- Set polygon prism, sides 3, bottom radius 1, height 2. Check triangle prism. Increase sides to 4, 6, 32. The radius is the circumradius, not the apothem.
- Set polygonal frustum, 4 sides, top radius 0, bottom radius 1, height 2. Verify a pyramid with no degenerate rendered end-cap triangles. Repeat for circular cone. Top/bottom stack nodes should have independent sizes.
- Set circular frustum, bottom radius 1, top radius .5, height 2, angular resolution 64. Offset top X by .3 and top Z by -.2. Check both end centers and that the side and surface attachment normal follow the sloping shape.
- Set hollow tube, outer radius 1, inner .8, height 2, angular resolution 64, both ends open. Expected polygonal material volume = 64*sin(2*pi/64)/2*(1-.8*.8)*2 ≈ 2.258 m³. Switch to wall thickness .2 and compare. Close one then both ends. Each cap is the radial wall thickness deep. Inspect the bore by changing the preview rotation.
- Set angular start/end to 0/135 or -30/210. Check that only the chosen sector exists; radial cut walls enclose the remaining material. No invisible bridge should cross the missing sector.
- Try smooth and faceted shading and more vertical/horizontal subdivisions. Verify silhouette is unchanged by extra collinear subdivisions and preview responds. Invalid numbers, zero height, negative radius, invalid sweep and excessive subdivisions must disable export and show a red error. Rounded corner resolution is distributed over four quarter arcs. Hollow tubes do not have end chamfers in this version.

## Config and export

- Enter a name with spaces/slashes; Preview/export disabled. Try a valid new name and Preview / edit config; verify geometry-derived mass/cost, nodes, scale=1, MODEL and exclusion marker. Edit description, Save; reopen and verify. Cancel a further change; export and verify exact saved config text. Change dimensions after saving; export must require a renewed review. Reset to generated to discard edited config. Names must not collide with existing loaded parts or export folders.
- Export to `GameData/PartSculptor/Exports/<name>/`. Confirm model.mu, generated.png, part.cfg all exist. Failed export must not leave a partial destination. Restart KSP and find the new part in Structural (unless category changed in config). Ensure no ModulePartSculptor is added by ModuleManager.
- Test model texture, normals, nodes, surface attachment, stack attachment and collider visibility with collider debug tools. For tubes, move a sufficiently small test part through the open bore and missing angular sector; solid collision should be confined to the wall and end caps. For beveled parts, ensure convex sections cover the surface. Launch a small test vessel to check physics and ground height. Test drag-cube generation and saving/loading generated parts.

Generated parts are static exports, not live parametric KSP editor parts. No fuel/resources or functional modules are generated automatically. The config's mass (0.1 tonnes per cubic metre, minimum .001 t) and cost (100 funds per cubic metre, minimum 1 fund) are placeholders, not a physical material model. Section count is bounded at 256; very high resolutions can require reducing subdivisions. The wireframe is a sampled isometric preview, not a shaded runtime render. Actual C# compilation, Unity collider cooking and MU import require KSP development environment.
