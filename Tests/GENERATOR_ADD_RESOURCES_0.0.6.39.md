# Generator resource activation (0.0.6.39)

1. In a fresh editor scene, open the generator. Verify only Add Resources is shown under Resource / fuel switch configuration, with no tank setup fields or warnings. Preview a structural part and confirm no generated resource or switcher nodes.
2. Click Add Resources. Verify all four output toggles appear checked on a single row, with the existing setup editor. Select resources and confirm the existing conditional config generation.
3. Uncheck B9. Verify the priority text omits B9, and an empty setup error does not mention B9. Recheck B9 with another switcher selected and confirm the relevant empty setup guidance returns.
4. Uncheck all four; confirm Add Resources returns and structural generation works. Click Add Resources again; confirm the previous setups and capacities are retained and all four formats are checked.
5. In both GUI skins check for clipping and IMGUI layout errors during transitions. Test preview and editor instantiation.
