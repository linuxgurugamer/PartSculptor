# Editor revert stack spacing

1. In VAB, scale three tanks to 0.5 Y independently and stack them end to end.
2. Launch and verify the joins, then revert to VAB. Wait for editor startup to finish before clicking. Verify both joins remain aligned.
3. Repeat with different Y scales, intentional offset-tool gaps, and save/reload.
4. Verify ordinary editing after recovery, radial attachments, and B9 variants are unaffected.
5. With debug logging enabled, inspect `load attach` / `stack position` messages for corrections.

The Python regression covers coordinate math and source wiring only; runtime verification requires KSP.
