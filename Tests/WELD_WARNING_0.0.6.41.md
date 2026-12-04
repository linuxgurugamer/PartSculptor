# Welding warning checks
- Weld an FL-T400 with radial monopropellant tanks. If functional modules are present, the warning should mention those only; no IVA or crew warning or toggle label unless those features are actually present. Inspect preview for no INTERNAL and CrewCapacity = 0.
- Select a crewed command part with an INTERNAL. Verify IVA and crew warnings appear, and static snapshot describes their removal.
- Select a crew-capacity-only part with no INTERNAL: expect crew warning, not IVA.
- Switch between selections, including ones with different feature categories but both requiring confirmation. Confirm acknowledgment resets. Preview/export must recheck live categories.
- Select module-free structural parts: no warning acknowledgement required. Check both modes. Confirm no FPS regression.
