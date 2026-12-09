# First-use experimental welding warning

In-game verification (VAB and SPH):

1. Start KSP and create a vessel with two eligible connected parts.
2. Choose Weld parts... from the PAW. Verify a centered modal at least half of the display width and height, with the full warning text in the current skin, bold heading phrases, paragraph breaks, complete GitHub URL and export path. Resize the display or try 1280x720 and 1920x1080; the body scrolls if necessary and the toggle/OK remain at the bottom.
3. Verify OK is disabled initially. Attempt picking parts, changing camera, interacting with underlying editor UI and other IMGUI windows. None should be usable while the modal is open. Check and uncheck the toggle; OK must follow its state. Check again and click OK.
4. Verify the modal closes, the input lock is released, and the original reference part opens the normal weld selector. The existing per-weld warnings are still required when applicable.
5. Close/reopen welding and switch between VAB/SPH: the notice must not recur during the same KSP session. Restart KSP and verify the first welding attempt shows the notice again with an unchecked toggle. No acknowledgment file is created. The normal non-weld export is unaffected.
6. Repeat step 1, then leave/destroy the reference part or editor via an external scene transition while the notice is open. The modal and its unique input lock must be cleaned up without accepting an acknowledgment. On the next weld attempt the notice should reappear.
7. Check the English localization renders correctly and can be translated with the same tags and slash tokens. No acknowledgment is loaded or saved, regardless of settings-directory permissions.
