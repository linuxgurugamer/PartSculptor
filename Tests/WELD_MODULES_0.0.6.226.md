# Weld Modules tab — 0.0.6.226

Manual KSP checks (not executed by the offline regression runner):

1. Select two or more connected parts including a command pod, tank and engine. Open Modules. Check that all source types are present and the final counts agree with Preview config, including generated marker modules.
2. Select identical engines or multiple inventories. Verify reduced final counts are reported as merged, replaced or omitted, rather than asserting that every source instance was retained.
3. Enable either static snapshot option. Verify functional module types disappear from the included list while the source types remain visible. Include wheels and separators without functionality; verify their removed controllers appear in the omitted section. Exclude a separator branch and check excluded counts.
4. Compare Original config files and After ModuleManager patches. Check additional loaded/live counts, repeated modules and conditional MODULE nodes. ReStock must still force the patched source.
5. Save a welded fuel setup, then open Modules; compare final counts to Preview config. Save a valid manual edit adding/removing a module; return to Modules and check counts. Reset to generated and verify the previous edit is no longer reflected.
6. Try an incomplete selection or a blocked functional wheel weld. Source modules should remain visible; final status should be unknown, not falsely omitted.
7. Change selection or options and return to Modules; verify refreshed counts. Use Refresh modules after a live module change. Resize to minimum window size and confirm all tabs, scrolling and Close remain usable.

Counts compare module names, not exact individual instance identities. Conditional definitions depend on ModuleManager and final config definitions do not guarantee runtime behavior.
