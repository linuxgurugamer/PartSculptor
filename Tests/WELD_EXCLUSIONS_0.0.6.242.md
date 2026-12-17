# KSP 1.12 editor checks

1. Select a tank and two identical animated RCS blocks with same-named sibling nozzles.
   Export with all controllers enabled. Reload and test translation and rotation.
   Check that the animation curves target the matching part and that nozzle
   positions, orientations, counts and shared EFFECTS are unchanged.
2. Set Ignore during weld to Yes for FXModuleAnimateRCS in grouped mode.
   Verify that Errors clears, Preview omits the controllers and export succeeds.
   Check that ModuleRCSFX remains functional and the ignored clips are absent.
3. Restore the group. Ignore only the first controller in Advanced mode.
   Check that the second clip is present and that the first controller is absent.
   Restore both and check that both clips return.
4. Select a functional parachute module. Check the blocking message, ignore it,
   then verify the error disappears. Restore it and verify the error returns.
5. Ignore a provider still referenced by a retained indexed module. Check that
   the dependent module reports the missing provider. Restore the provider or
   exclude the dependent module and verify the weld proceeds.
