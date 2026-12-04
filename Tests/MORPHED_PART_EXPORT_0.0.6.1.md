# Morphed part export (0.0.6.1)

## Manual acceptance in KSP 1.12.x

1. Build the plugin and start KSP. In the VAB, attach a stock FL-T800. Stretch it, add rings at both ends and narrow/widen them, then move a side vertex. Save the craft.
2. Open the PartSculptor PAW group (or All Controls) and choose **Export morphed part...**. Enter a unique name, e.g. `T800_Custom-01`. Confirm empty names, spaces, dots, slash, non-ASCII and reserved Windows names are rejected. Confirm existing exports cannot be overwritten.
3. Export. Check GameData/PartSculptorExports/T800_Custom-01/ for model.mu, part.cfg and referenced texture files. Inspect the cfg: native scale/rescaleFactor are 1, node positions and orientations reflect the sculpted mesh, resource amounts/capacities and mass/cost reflect the snapshot. No ModulePartSculptor/TweakScale/variant module or old drag cubes. Both normal and Static snapshot exports must contain exactly one ExcludePartSculptor marker; after restart, ModuleManager must not add ModulePartSculptor.
4. Restart KSP. Confirm the new part appears, its shape/textures match the source, stack nodes and surface placement work along the entire body, and resource capacity, mass and cost are correct. Launch and check physics. Test with PartSculptor absent as well (other dependencies of the source part may still be required).
5. Test multi-ring collision sections, a tilted end face, a nonuniformly scaled part and a static stock variant. Export must not modify the original craft or other parts. Try an unsupported animated module; normal export should fail clearly; opt into Static snapshot to discard functional modules and IVA. Skinned meshes, unreadable meshes, missing texture assets, custom shaders and unsupported colliders must fail rather than publish a corrupt folder.
6. Test failure by making export directory unwritable or choosing duplicate name: no partial part.cfg or model.mu should appear in GameData.

## Scope

The writer uses the MU v5 binary record layout documented by taniwha's io_object_mu (`https://github.com/taniwha/io_object_mu/blob/master/mu.py`), implemented independently for Unity native coordinates. It writes static meshes, materials, original on-disk texture copies, and supported colliders. It does not export animation curves, bones, shader property blocks, lights or effects. Normal mode retains a limited allowlist of stock functional modules (existing config and live scalar/vector values); nested module fields/curves are not generically rebaked. Configured IVAs are references to the original IVA, not scaled copies. Static snapshot strips all functional modules and IVAs. Runtime-generated textures and non-KSP shaders are unsupported. Copied source assets remain subject to their original licenses; do not redistribute without permission. The original stock/mod assets are not bundled with this source distribution.

Offline tests are source contracts only; KSP and the C# compiler are needed for actual loading/compilation tests.
