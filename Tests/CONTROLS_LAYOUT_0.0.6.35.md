# All Controls layout 0.0.6.35

In-game visual checks (stock and alternate skins):

- Open All Controls in the editor. Lock X/Z should be in the left third of the first Morphing row; the combined Face Tilt readout should occupy the middle third, leaving the right third empty. Hover the readout for detailed angles. The selector and three-row-high Apply face tilt button are unchanged.
- Browse presets, Repeat preset, Reset scale and Swap X / Z should be on one row, below the existing preset selector. Verify each still invokes its original action.
- Actions should have four rows of two equal-width, equal-height buttons: face handles / reset face morph; scaling gizmo / scaled values; export / weld; generate / match face to parent. At the normal window width each button is 250 pixels wide. Narrow windows use a smaller shared width and a shared height allowing text wrapping.
- Select an ineligible welding part; only Weld parts is disabled and its reason remains below the Export/Weld row. Other actions remain enabled subject to the existing window state.
