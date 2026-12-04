# All Controls layout and shared Set button

1. In VAB and SPH, open All Controls on a stock tank. Scroll to Actions; verify the six calculated values remain visible above the scroll area. Test both window skins, including 1280x720 resolution.
2. Verify boxed Scaling, Attachment options, Morphing, Presets, Actions appear in that order. Scaling has one horizontal Scale row (X width, Y height, Z depth, Set) and Lock proportions. Scrollbars, buttons, typing and window dragging remain usable.
3. Disable Lock proportions and Lock X/Z. Enter X=1.2, Y=1.3, Z=1.4, click Set. Verify the three values are applied together and the readouts refresh. Undo once. Check symmetry, children, attachment positions and limits.
4. Stage a valid X and invalid Y; Set must leave all values unchanged and show a visible error. Correct Y and retry. Enter NaN, infinity and out-of-range values. Confirm that unedited rounded fields do not change exact scales.
5. Enable Lock proportions. Change one axis; confirm the others follow proportionally. Stage inconsistent linked values; verify Set rejects them. Disable Lock proportions and enable Lock X/Z. Change X and Y together; confirm X/Z remain linked while Y is applied separately. Test both growing and shrinking against volume/Career limits. Undo once after the shared Set action.
6. Morph each face independently. Verify one Face Tilt row shows Bottom and Top totals with one decimal, and the numeric tilt fields and Apply face tilt still work. The PAW retains the detailed X/Z readouts.
7. Check presets, existing reset/swap, gizmos, export, welding, procedural generator, attachment actions and part selection. No previous welding or export restrictions should change.
