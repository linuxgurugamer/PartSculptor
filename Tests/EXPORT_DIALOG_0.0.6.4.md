# Export dialog footer — manual acceptance

In both VAB and SPH, open Export morphed part from the PAW and from All Controls. The Export and Close buttons should remain visible at the bottom of the window.

1. Open a simple FL-T800 export, validate the suggested name, then export and check the model/config/texture files.
2. Open a part with many unsupported modules and long warnings. Scroll the form to see all options. Both footer buttons must remain visible when toggling review and scrolling.
3. Uncheck a required removal, or enter an invalid/empty name. Export must be disabled but still visible; Close must work. Correct the selections and name and confirm Export becomes enabled.
4. Confirm success or a duplicate-name failure is shown in the form; no partial export should be published on failure.
5. Drag the title toward each screen edge, and repeat at a smaller resolution (e.g. 800x600) with both stock and Unity skins. The dialog must stay within the screen, and the fixed footer must remain usable. Scrolling or clicking in the body must not drag the window.

Offline checks verify source structure, not actual Unity IMGUI rendering. KSP runtime acceptance is required.
