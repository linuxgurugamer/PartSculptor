# Welding policy audit — 0.0.7.53

Scope: the welded-part editor, plan builder, configuration and model writers,
validation, and runtime insertion/compatibility code. This is a source audit,
not a claim of in-game validation. The independent single-part export policy
(`Export/Morphed/PartExportPolicy.cs`) is intentionally outside this audit.

## Policy now externalized

| Configuration | Responsibilities |
| --- | --- |
| Rules.cfg / WELD_RULES | Module/part selectors, retain/merge/convert/bake/remove/ignore/exclude/visual-only actions, mandatory precedence, warning flags, compatibility maxima and handler-specific options. |
| WeldSettings.cfg | Global minimum-part requirement, ReStock source policy, warning and acknowledgment policy, new-session and reset preferences. |
| Rules.cfg / LOCKS | Part/module-based locks and explicit legacy module ignores. |

`WeldHandlerRegistry` registers 35 named handlers, including 11 general merge
algorithms with registered grouping/finalization callbacks. General merge
dispatch no longer switches on module name. The rule selects an implementation;
it cannot define a new algorithm or guarantee that arbitrary module fields
or runtime types conform to that implementation's schema.

## Remaining hardcoded policy or behavior

Locations below are relative to the `PartSculptor` source directory.

| Area | Remaining hardcoded behavior | Location | Recommendation |
| --- | --- | --- | --- |
| Jettison | Special treatment of removed ModuleJettison definitions as comments; preserveAsComment is configurable but the dedicated preservation path is tied to Jettison. | Welding/WeldRules.cs, Processing/WeldConfigWriter.cs, Processing/WeldDiagnostics.cs | Candidate for a generic, explicitly opt-in removed-definition comment handler. Preserve current output and validation until migrated. |
| Part-level numeric aggregation | Weakest/minimum crash, thermal, breaking and entry-cost values; additional numeric fields take minima. Fixed fallback values and mass/cost calculations. | Welding/Processing/WeldConfigWriter.cs | Candidate for a separate, allowlisted property aggregation policy. Do not apply arbitrary arithmetic to unknown fields without schema checks. |
| Attachment behavior | Stack/surface attachment flags derived from resolved geometry, remaining attachRules flags fixed. Internal connections removed. | Welding/Processing/WeldConfigWriter.cs, WeldPlanBuilder.cs | Internal node removal and unique IDs are invariants; optional attachment flags could be configurable if validated. |
| Crew / IVA / hatch | One retained IVA, reference hatch preferred, otherwise one available or user-selected hatch; nonretained internal/hatch references removed. | Welding/WeldPlanBuilder.cs, Welding/UI/WeldPartSelector.cs, MuWriter/StaticMuWriter.Welded.cs | Keep one-IVA and valid-hatch constraints. A future selectable default priority could alter which eligible interior/hatch wins. |
| Saved sculpted fuel | A part with an unexported sculpted fuel setup is not weldable; export it individually first. | Welding/UI/WeldPartSelector.cs | Retain until source preparation can transfer the saved setup correctly. |
| Selection and UI | Reference must remain selected; initially only reference is selected; connections must be reciprocal. Unsupported nonanimated solar panels hidden. | Welding/UI/WeldPartSelector.cs, WeldedPartExportWindow.cs, Welding/WeldPlanValidator.cs | Keep reference/connectivity invariants; initial selection and hidden-row display could be future UI preferences, not automatic weld eligibility changes. |
| Special diagnostics | Feature-specific descriptions for merged alternators, throttle animation and lifting surfaces; specialized warning/comment text. | Welding/Processing/WeldDiagnostics.cs | Optional future handler-owned diagnostic callbacks, not a compatibility-policy duplication. |

## Necessary implementation-specific restrictions

These still contain type or module names. They should not be turned into
arbitrary rules that can bypass validation.

| Area | Reason | Location |
| --- | --- | --- |
| Handler contracts | Exact schemas for merge algorithms, stock Inventory, B9PartSwitch, SolarPanel and stock/welded ControlSurface. Registered handlers have compatible selector/action requirements. | Welding/WeldHandlerRegistry.cs, Welding/WeldRules.cs |
| Wheel, parachute and deployable modules | Functional behavior cannot be safely recreated by the current static writer. A Retain family rule identifies the feature for compatibility processing; it is not permission to retain unsupported functionality. Wheel collider serialization also has a concrete ModuleWheelBase check. | Welding/Processing/WeldValidator.cs, WeldModuleProcessor.cs, MuWriter/StaticMuWriter.WeldColliders.cs |
| Solar panels | Exact supported runtime type, tracking/animation constraints, valid deployment state and transform bindings; allowFreeze only permits an otherwise supported conversion. | Welding/Processing/WeldValidator.cs, WeldModuleProcessor.cs |
| Control surfaces | Stock-to-welded conversion and mirrored-axis handling use stock and ModuleWeldedControlSurface schemas; final raw/converted module checks remain. Maximum is configurable. | Welding/Processing/WeldValidator.cs, WeldModuleProcessor.cs, Welding/Runtime/ModuleWeldedControlSurface.cs |
| Engines / RCS / effects / animation | Engine configuration identity compatibility; stock vs FX schemas; unique independent thruster bindings; supported clips, emitter and transform paths; written names must resolve. | Welding/Processing/WeldValidator.cs, WeldEffectsProcessor.cs, WeldAnimationProcessor.cs, WeldTransformMapper.cs |
| Module schema processing | Field-level handling such as ModuleLiftingSurface node references, ModuleColorChanger renderers, inventory capacity and empty output inventory, B9 resource switch definitions, and animation binding rewrites. | Welding/Processing/WeldConfigWriter.cs, WeldModuleProcessor.cs, WeldResourceProcessor.cs |
| Runtime compatibility | Flight engine activation/parachute guard recognizes native engine/parachute types and legacy RealChute names; runtime loader knows B9/ModuleManager behavior. Already exported parts must keep working independently of later edits to editor rules. | Welding/Runtime/WeldEngineActivationHook.cs, WeldedRuntimeLoader.cs |
| Format ownership | Welded and ExcludePartSculptor markers, unique source IDs, naming, serialization, prefab identity and validation, resource uniqueness, valid capacity and dependency resolution. | Welding/WeldRules.cs, WeldInstanceIgnores.cs, Welding/Processing/WeldConfigWriter.cs, Welding/WeldPlanValidator.cs, Welding/Runtime/KBFilter.cs, WeldedRuntimeLoader.cs |
| Numerical and cache constants | Geometry tolerances, UI refresh/debounce intervals, serialization limits and sampling details are implementation constants rather than module policy. | Welding/Processing, Welding/UI, MuWriter |

The numerical aggregation, attachment flag defaults, Jettison-specific
comment preservation, and optional UI/crew preference items are remaining
potential configuration work. No new overrides for these were introduced by
this audit. The audit intentionally preserves required validation and runtime
contracts rather than equating "hardcoded" with "wrong." The shipped session
profile preserves the preceding defaults; manual session overrides remain
subject to current rule and compatibility validation.
