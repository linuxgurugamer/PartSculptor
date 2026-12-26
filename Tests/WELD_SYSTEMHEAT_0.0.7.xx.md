# SystemHeat welding

Requires SystemHeat. Use the loaded configs after ModuleManager, not Original Config:
SystemHeat patches parts by name and adds its modules there.

1. Weld four radiator-microchannel-fixed-1 panels. Expect one ModuleSystemHeatRadiator,
   ModuleSystemHeat and ModuleSystemHeatColorAnimator, with 8500 kW at 1300 K.
2. Repeat with its B9PartSwitch size set to Double. Expect the active 4250 kW per panel.
3. Weld stock and Heat Control static panels together. Expect one radiator for each
   operating temperature, with every radiator contributing to the loop.
4. Weld panels assigned to loops 0 and 1. Expect separate interfaces in their loops.
5. Weld radiators with another emissive part. Only the panels should glow with heat.
6. Weld two reactors or converters. Each must keep its own interface and flux.
7. Launch, switch radiators on and compare loop flux with the unwelded panels.
8. Save and reload; repeat in the editor simulation.
