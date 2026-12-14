# Welding exclusions (KSP 1.12 manual checks)

1. Attach several ordinary parts. Open Weld parts from an ordinary reference. Select all and export; the old functionality still works. Stretch or face-morph an ordinary part and repeat.
2. Attach a Procedural Parts tank, stock procedural fairing, B9 procedural wing, a PartSculptor-generated shape and a generated door. Verify each excluded row is disabled and says Cannot weld: Procedural part. Repeat after save/reload.
3. Attach Infernal Robotics Next and (where available) legacy Infernal Robotics parts; test a servo and a static part in the IR pack. Verify exclusion even when the module is disabled.
4. Attach Breaking Ground hinges, pistons, rotors, rotation servos and a KAL controller. Verify disabled rows and the stock robotics reason. On any excluded part with a PartSculptor PAW, invoking Weld parts posts a reason rather than opening a weld. All Controls does not contain a welding button.
5. Build a chain A-B-C-D, where C is excluded and A, B and D are ordinary. Start at A: Select branch and Select all may include only A and B, not C or D. Start at D: neither C nor A/B can be selected. Check that a second normal branch remains selectable when attached on the eligible side.
6. Try the same with Remove functional modules and IVA checked; it must not override exclusions. Preview and export must reject any stale or disallowed selection. Original parts remain unchanged.
7. Test a stock-only install with no robotics DLC and no IR or procedural mods. No optional assembly dependencies should be required. Ordinary welds should continue working.
