# Experimental animated welds — KSP 1.12.x manual tests

1. Weld two identical stock cargo bays with functionality retained. Preview should have two ModuleAnimateGeneric controllers with animation names suffixed `_1` and `_2`, and two ModuleCargoBay definitions with distinct transformed lookupCenter values and DeployModuleIndex pointing to their respective controllers in the full zero-based MODULE order. Test each door independently. Also test an existing clip named `<name>_1`: numbering must skip the reserved name.
2. Weld two different door types: the controllers should have unique clip names/layers and each bay should point to the appropriate controller. Test both doors independently.
3. Try a translated/rotated bay and an editor-open door. Export, insert/restart, open/close, save/load, launch/revert; check both the meshes and moving colliders. Place cargo in each bay; check shielding separately open/closed and drag cubes. Try stock and ReStock with the correct config source.
4. A bay using a named collider container must preserve that collider with an unambiguous remapped name. A consumed attachment node must not remain in a bay reference.
5. A missing clip, incompatible controller, invalid deployment index, unsupported skinned or activation-dependent animation must fail with a clear error, not publish a broken part. Material/light/audio channels and original animation events are not copied; mixed clips retain transform channels only.
6. Static welding should contain no animation/cargo modules or animation records. Single-part export should not change.
7. Reordering modules manually in preview without correcting the cargo index must fail validation. Original live craft must remain unchanged throughout.
8. Check [weld-animation] in KSP.log for clip name, duration, source count and transform-curve count.

The Python regression tests inspect source contracts only; the above tests require a real KSP installation. Animations are sampled (linear interpolation), not a lossless copy of the original curve bindings.

## 0.0.6.122 clip lookup tests

- Weld the 2.5m Service Bay with stock assets, then with ReStock and both config sources. Confirm `[weld-animation] resolve` shows the configured name, live name and a nonzero binding count. Verify generated ModuleAnimateGeneric.animationName matches the MU clip and the bay opens/closes and shields normally.
- Try multiple ModuleAnimateGeneric controllers with ambiguous IDs; a renamed clip must not be guessed from an unrelated controller. Inactive variant geometry and child parts must remain excluded.
- If no clip resolves, record all `[weld-animation]` messages and the selected config source.
