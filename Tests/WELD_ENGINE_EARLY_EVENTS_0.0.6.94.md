# Welded engine early activation

The reported 1.12.x IL offset 0xDD accesses the private `shutdownEvent` cache before setting `BaseEvent.active`; the nearby `activateEvent` cache is also required. Both were null in the marker OnLoad log and populated by marker OnStart. This is consistent with early activation but the exact timing is not yet proven.

The Welded marker now binds only null caches in flight OnLoad to the same engine's already registered `Shutdown` and `Activate` events, if available. It does not call either event or change staging or ignition. No config, MU or module-order edits are required for existing exports.

1. Compile and install 0.0.6.94; restart KSP and launch the existing welded command/engine craft with throttle zero.
2. Find `[weld-engine] early event bound` for both caches. If a cache is not available or binding fails, collect the entire `[weld-engine]` sequence and any exception in chronological order.
3. Verify no OnActive exception, no unexpected ignition before staging, correct staging/activation/shutdown/restart, thrust and heat, and launch/reload of an ordinary unmodified engine craft.
4. Repeat with the welded part as a non-root part. Verify loading a vessel in flight does not change ignition state.

Runtime verification requires KSP; the Python regression checks validate source contracts only.
