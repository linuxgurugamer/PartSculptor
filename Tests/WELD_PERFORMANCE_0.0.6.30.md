# Welding window performance (manual KSP checks)

1. Load a 100–300 part craft; compare FPS with the window closed and open, first with only the reference selected, then Select all. Leave the window idle for 20 seconds and watch frame-time spikes/GC. Repeat with 0.0.6.29 for comparison.
2. Scroll, type a name, select adjacent parts, Select branch, Select all, Clear selection. Verify that removing a bridge immediately deselects the disconnected branch and the warning acknowledgement resets on actual selection changes.
3. Include stock robotics, Infernal Robotics and procedural parts; verify blocked labels and no selection through blocked parts. Preview/export must reject invalid live selections even if the cache was stale.
4. If editing the ship with the window open, detach/remove/reconnect a listed part; the cache refreshes on coalesced editor events (0.2 s minimum interval) or one-second fallback. Newly added parts require reopening. No IMGUI layout errors should appear.
5. Open preview, edit/save, return, change selection, and confirm stale edited config is rejected. Close/reopen on a different reference, then leave the editor: caches must not leak across sessions.
6. Record FPS, craft size and KSP.log if a slowdown remains. No actual FPS measurements are available in the offline regression runner.
