# Welded engine activation call-boundary diagnostic

0.0.6.94 successfully populated event caches during marker OnLoad, but the reported activation exception persisted. These logs did not correlate individual engine instances or inspect the failing call itself. This build uses the installed Harmony 2 library to attach a void prefix and an exception-preserving finalizer to stock ModuleEngines.Activate. The prefix applies only to welded engine instances, identified by the live marker or the PART config. It binds only missing cached references to the registered PAW events, using the same helper as the OnLoad fallback. It neither cancels nor retries stock activation. The finalizer reports any engine activation exception (including non-welded engines) and returns the original exception.

1. Ensure HarmonyKSP is installed (CKAN Harmony2, https://github.com/KSPModdingLibs/HarmonyKSP/releases). No compile-time reference is needed. Restart KSP after installing the compiled PartSculptor DLL.
2. Check for `[weld-engine] activation hook installed` at the main menu. If unavailable or installation failed, the new hook is not running.
3. Launch the existing welded craft without re-exporting. Set throttle to zero. Check whether ignition happens before staging, then verify staging, shutdown/restart and flight behavior.
4. If the exception persists, send the complete chronological `[weld-engine]` entries, particularly `Activate entry`, `Activate after binding` (including its multiline caller stack), and `Activate exception` with the original error. Compare part and engine instance IDs to the marker OnLoad/OnStart logs. Include any earlier exceptions in KSP.log, not only those containing the prefix.
5. Test a non-welded engine craft and saved flight reload. The prefix should not modify non-welded engines; the finalizer only logs their activation errors.

This is not a confirmed runtime fix. No stock exceptions are suppressed. No generated config, effects, thrust or model geometry is changed. The source tests check contracts, not Harmony installation or KSP runtime behavior.
