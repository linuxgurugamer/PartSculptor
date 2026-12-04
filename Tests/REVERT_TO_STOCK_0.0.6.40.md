# In-game checks

- Stretch an FL-T400, taper/tilt/offset both faces, add rings and vertices. Revert using PAW. Compare geometry, node positions, colliders, capacity, mass and cost against a fresh part of the same variant; expect 1x uniform and no saved procedural edits.
- Repeat via All Controls with pending numeric scale and tilt inputs; confirm input fields and calculated values reset, and button is centered and same size as other actions.
- Repeat with symmetry counterparts, attached stack and surface children, and Stretch children/Copy attached morph steps enabled. Counterparts revert together, children re-seat but retain their own shapes.
- Ctrl-Z and redo, save/reload and launch after reverting. Check all baseline geometry and node placements.
- Test scale-only part that cannot morph; test B9 variant/fuel selection and TweakScale base size retained. Generated part returns to its generated shape, not an unrelated Squad part.
- Test reverting an existing deformation after enabling an edit restriction; native restoration is allowed.
