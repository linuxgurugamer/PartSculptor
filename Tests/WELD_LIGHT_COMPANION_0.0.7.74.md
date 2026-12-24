# Illuminator Mk2: authored animation target and named lens

The supplied stock and welded MU models were parsed to compare their hierarchy,
renderer material indices and animation keyframes. They establish the following
difference (no ReStock replacement was used):

| | Stock model | Welded model |
|---|---|---|
| Authored emissive target | spotLightMk2 (646 vertices) | welded_part_spotLight2.v2_19/model/spotLightMk2 |
| ModuleLight renderer | lightMesh (32 vertices) | weld_anim_path_19_lightMesh |
| Material indices | 0, 0 (shared) | 111, 112 (independent) |
| Shader | KSP/Emissive/Bumped Specular | same |
| Emissive texture | shared | same texture index 19 for both |
| LightAnimation | four emissive curves and two lamp curves | same six curves and keys, remapped paths |

The previous runtime diagnostic shows an emissive refresh on spotLightMk2
as the lamp intensity changes; it never binds the separate named lightMesh.
The new runtime binds that companion only if it is uniquely named in the
same verified source wrapper, has the matching shader/emissive texture and
UV mapping, and is not claimed by another light or color controller. It
keeps independent material instances and the original animation. It uses
the actual lamp signal to refresh the separate lens even when not
highlighted, preserving all other renderer property-block values.

## In-game regression

1. Install the rebuilt 0.0.7.74 DLL and restart KSP. The supplied existing
   0.0.7.73 welded part already contains the lightEmissionRefresh marker
   and does not need to be re-welded. Do not change its cfg or MU for this test.
2. Load the two-part comparison craft and launch. Keep the cursor away from
   both parts, press U, wait through the fade, and verify both the stock
   and welded lenses illuminate. Turn them off and verify both extinguish.
3. Repeat with the cursor motionless over the welded part.
4. Hover in/out during transitions and verify the visible glow does not wait
   for a hover change; the surrounding surfaces must remain illuminated as
   expected and highlighting itself must continue to work.
5. Check the log for:
   - authored emissive refresh bound ... lens=spotLightMk2
   - named lens companion bound ... lens=weld_anim_path_19_lightMesh; authored=spotLightMk2
   - named lens companion applied ... emission=...; highlight=...
6. Test independent lights, a linked ModuleColorChanger, stock single-renderer
   lights and the existing missing-animation fallback. Ensure no cross-source
   color changes, and verify color, dimming, blinking and power loss.
7. If the issue remains, retain the companion bound/applied lines and settled
   switch lines for diagnosis. No Unity/KSP render test was performed here.

The uploaded model binaries are not included in the source distribution.
