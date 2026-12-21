# Inventory, Variant, SurfaceFX and GlowStrip handlers (0.0.7.47)

Install the updated rules with the plugin and restart KSP. Offline tests check
rule values and integration points. The following require an actual KSP editor
and, where applicable, flight; they are manual regression scenarios.

- Inventory: weld two stock inventories with different capacities. Check both
  largest and merge modes against live slot/packed-volume values, then remove
  the group and ignore one instance. No stored cargo should be copied. Preview,
  report and output should all agree. Check an unlimited-volume inventory and
  that the largest inventory's mass limit is preserved. Change the rule to
  Retain with Inventory and restart; the initial setting should be largest.
- Variant: use a stock part with multiple variants. Change the active variant
  before reopening the weld preview and verify that the active appearance is
  preserved, the plan refreshes, and ModulePartVariants is not emitted.
  Verify a single-part export still behaves as before.
- SurfaceFX: weld identical engine parts containing ModuleSurfaceFX with both
  explicit and implicit thrust provider indices. Verify the remapped index
  refers to the retained engine, including after preceding module omissions
  and conditional-module resolution during live insertion. Observe the
  surface effect in flight. Removing a required provider should retain the
  previous validation or diagnostic behavior.
- GlowStrip: weld a part using GlowStripX with its light enabled and its color
  changed. Confirm the warning and snapshot appearance; no interactive
  controller should be emitted. Try to re-add GlowStripX in Preview Config and
  verify rejection. Repeat with warn = false; no dedicated warning should
  appear, but the preview must still reject the controller. Ordinary
  ModuleLight controllers must not be omitted because of the GlowStrip rule.

## Extended control surfaces, solar panels and part selectors (0.0.7.48)

- Control surfaces: verify the default limit of one on a two-fin weld, including
  one previously welded surface. Ignore either grouped controller name and
  verify both are removed; clear the group and confirm it restores both. Test
  one retained fin and then weld it again, verifying its unique aerodynamic frame,
  lift and pressure markers and pitch/roll/yaw response in flight. Increase the
  rule maximum only experimentally; the remapping and validation still apply.
  Verify a manually inserted raw ModuleControlSurface is rejected.
- Solar panels: compare fixed, non-tracking animated, and tracking panels.
  Tracking panels require the static option and a fully extended pose. Check
  a two-panel part (one animated and one fixed) to ensure only the animated
  instance is frozen and the other cannot borrow its animation. Inspect the
  plan report for Convert and verify power generation, no deployment animation,
  and retained individual raycast references. Change the deploy state or a
  live binding and verify the plan refreshes. Check ignored modules, an unknown
  deployable controller and unsupported subclasses still cannot leak into output.
- Part selectors: install temporary Exclude rules targeting a specific internal
  name, a wildcard family, a real Part-derived class, and a top-level PART
  key:value. Verify they affect the intended sources, not MODULE names or
  similarly named parts. Test case-insensitive names/values, distinct exact
  config keys, and the precedence of Exclude over VisualOnly. Check an excluded
  reference is rejected and downstream parts are disconnected. Test bare
  VisualOnly and the Compound/Separator choices. Confirm ordinary struts and
  External Fuel Duct still prompt even if their controller is patched away.
  Invalid combinations (e.g. partName + Retain, or partConfig with no colon)
  should be logged and skipped. Restart KSP between rule changes.

### Registry (0.0.7.49)

- Load the unmodified shipped rules and verify no invalid-handler log messages.
- Change handler casing and verify canonical names appear in the weld report.
- Test an unknown handler and an incompatible action/selector; verify the rule
  loader logs and rejects each invalid rule without affecting valid rules.
- Test legacy Retain rules for stock control surfaces, solar panels and inventory,
  and Merge without an explicit handler for a supported general merge module.
- Repeat representative wheel, compound, engine, RCS, solar and inventory welds
  from 0.0.7.48 and compare diagnostics and output configurations.

### Registered merge algorithms (0.0.7.50)

- Compare generated configs for each of the eleven shipped merge modules
  against 0.0.7.49 using the same craft and selections. Verify command/crew
  flags and resource rates, SAS level, probe relay flags, reaction-wheel
  torque, science storage, antenna combining exponent, additive lift,
  flag bindings, throttle animation definitions and alternator rates.
- Repeat with legacy General and omitted handlers; the output must match and
  the plan must report the canonical named handler. Use different handler
  casing, then deliberately assign a wrong handler/module pair, broad Merge
  selector and unknown merge module; invalid rules must log and be skipped.
- Retain or remove each merge rule and verify engine-copy consolidation does
  not merge those modules; test ignored instances and visual-only sources.
- Weld differing ModuleManager conditional nodes and ensure they stay
  separate. Test distinct color-changer properties, antennas and flag quads.
  Retained color changers must still have source-local renderers. Throttle
  animations with different remapped bindings or engine providers must stay
  separate. Verify preview, report and saved configuration agree.
- Confirm inventory, engine/RCS and B9 behavior did not change.

### Handler options and warning policies (0.0.7.51)

- Test each option with omitted, true and false values, including a legacy
  inferred handler. Invalid/duplicate/wrong-handler options must log and
  reject the rule. Restart KSP between config changes.
- Inventory: verify Retain defaults to largest, Merge to combined, then
  override each initial mode with option.defaultMerge. Check the user can
  still choose either mode and report values agree.
- Solar: disable allowFreeze; tracking panels must not regain eligibility,
  while a normal supported non-tracking panel remains weldable. Re-enable
  and verify full extension is still required for static conversion.
- RCS: compare a known empty visual clip with allowEmptyAnimation true and
  false. True preserves RCS and omits the unusable visual; false reports
  an animation error. Invalid transform paths must still block either way.
  Repeat for an inline RCS animation and a separate driver. With a missing
  legacy light clip, compare the Light fallback setting in the same way.
- Disable each optional warning category separately and verify the review
  and generated warning comments agree; red diagnostics and compatibility
  errors must remain. A filtered rule with warn=true should produce a
  notice, warn=false should not. GlowStrip should not be duplicated.
- Independently toggle intro, debug marker bypass, per-weld acknowledgment
  and omitted-parts confirmation. Confirm cached-plan invalidation, live
  checks, rejection of stale edits and required choices are unchanged.
- Save a report and confirm its policy and effective handler options match
  the loaded configuration.

### Configurable session defaults (0.0.7.52)

- With shipped settings, open a weld, change options, and reset all. Verify
  the initial and restored behavior matches 0.0.7.51. Repeat with every choice
  value and both values of the booleans, including all three functionality
  modes, explicit inventory preferences, and both preanswered part decisions.
- Test Rule with Inventory Retain, Merge and option.defaultMerge overrides;
  then explicitly select Largest or Merge in the global defaults. Rules that
  filter the inventory module still win.
- With ReStock installed, request Original and verify the forced patched
  configuration and explanatory status. Reset all and verify patched remains.
- Test defaultFreezeSolarPanels with a compatible fully extended animated
  tracker as reference, with retracted/unsupported panels, and with
  allowFreeze=false. Eligibility and deployment validation must remain.
- Set nonstandard advanced preferences; confirm the advanced label starts at
  Defaults, changes to Custom after a manual toggle, and returns to Defaults
  after resetting advanced only. General settings and module choices must
  remain unchanged. Reset all clears overrides, fuel and edits as before.
- Change tabs, scroll, refresh or select another part; options must retain
  manual changes. Opening a new session restores the profile. Save a weld
  report and compare its session choices and actual config source.
- Remove keys; enter invalid and duplicate choice/boolean values; verify
  previous valid settings are retained and invalid values are logged.

### Unified config (0.0.7.53)

- Install Rules.cfg; migrate customized entries first and remove obsolete
  copies of PartSculptorLocks.cfg and WeldRules.cfg. Restart KSP.
- Verify the shipped weld rules behave as before. Add two PARTSCULPTOR roots
  in different mod cfg files with several LOCKS and WELD_RULES children.
  Verify repeated lock keys are additive and duplicate rule selectors use
  the last valid rule (and exact module rules still win over broad ones).
- Add a legacy top-level lock or weld rule: verify neither is loaded.
  ModuleManager patches to nested children must be visible after the
  database is ready. Remove obsolete files after migration.
- Check no change to WeldSettings.cfg processing.
