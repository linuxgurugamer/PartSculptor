# PartSculptor welding rules

Edit `GameData/PartSculptor/Rules.cfg` and restart KSP. The loader reads `PARTSCULPTOR` root nodes and their direct `WELD_RULES` children after ModuleManager. Other mods may patch these nodes or provide new ones in GameData outside PluginData. Each `WELD_RULES` child contains exactly one rule. The last valid node for an exact module name replaces the earlier node. Check KSP.log for duplicate or rejected rules.

## Upgrading from the separate files (0.0.7.53)

The shipped `Rules.cfg` replaces `PartSculptorLocks.cfg` and `WeldRules.cfg`.
Move any customized entries into the corresponding `LOCKS` or `WELD_RULES`
children before removing the two obsolete files. Other mods may supply
their own `PARTSCULPTOR` roots or use ModuleManager to patch the new
children. The former top-level `PARTSCULPTOR_LOCKS` and
`PARTSCULPTOR_WELD_RULE` nodes are no longer loaded. Duplicate and
overlapping weld selectors retain the existing precedence; locks remain
additive. Do not keep old shipped copies alongside the new file.

## Export policy

Welding uses its own rules for module warnings, baked appearance checks and preview cleanup. Explicit support recognition uses the resolved rule: `Retain`, `Merge`, `Convert`, or a conditional `Bake` with a handler. A retained module without such a rule receives the experimental-support warning. `warn = false` suppresses ordinary notices, including omission notices; the default supported rules keep warnings enabled so genuine omissions and unmapped live modules remain visible. Recognition alone does not select specialized processing or bypass compatibility validation. The Engine, Gimbal, RCS and RCSAnimation handlers select existing propulsion processors for exact module names. Engine live-value sampling still requires a ModuleEngines-compatible runtime type. Legacy engine effects and flight-time safeguards retain their format/type-specific checks. Assign these handlers only to modules with compatible fields and behavior. Conditional B9 switches are checked against their subtype contents.

Welding removes source cargo and handler-managed inventory definitions before inserting the inventory selected by the plan. This also applies to conditional MODULE nodes in edited configurations. The Inventory handler is specific to the stock ModuleInventoryPart runtime and output schema. Use Merge for summed capacities by default or Retain for the largest inventory by default (Retain without a handler is also accepted for this stock module). Weld Settings can switch between either mode or remove inventory functionality; per-instance omissions still apply. No stored cargo is exported.

The Variant handler captures the active variant identity from the live controller during source preparation and checks it for plan invalidation. The model writer preserves the active geometry and materials; the original controller is omitted. GlowStrip is also an unconditional Bake handler. It keeps the current strip appearance, warns when enabled, and rejects attempts to reinsert the incompatible controller into a preview or final config, even with warnings disabled. Neither handler changes individual-part export behavior. SurfaceFX retains supported effects modules and remaps their original zero-based thrust provider indices through module filtering, engine consolidation and conditional live loading. An omitted index defaults to zero. Explicit thrustProviderModuleIndex fields on other modules still use the existing generic remapping. Use specialized handlers only with compatible controllers.

## Examples

```cfg
PARTSCULPTOR
{
    WELD_RULES
    {
        module = LaunchClamp
        action = Ignore
        warn = false
    }

    WELD_RULES
    {
        module = ModuleJettison
        action = Remove
        warn = true
        preserveAsComment = true
    }

    WELD_RULES
    {
        module = ModuleB9PartSwitch
        action = Bake
        handler = B9PartSwitch
        warn = true
    }
}
```

The LaunchClamp rule keeps eligible geometry and removes the launch clamp controller. To prevent welding the entire selection whenever it contains a particular module, add a Block rule. Replace the example module name with its exact internal name.

```cfg
PARTSCULPTOR
{
    WELD_RULES
    {
        module = ExampleUnsupportedModule
        action = Block
    }
}
```

## Actions

| Action | Effect |
| --- | --- |
| Ignore | Omit all instances silently by default. Keep the source part eligible. |
| Remove | Omit the controller. Warn by default and optionally preserve the source definition as comments. |
| Bake | Keep the current appearance without the functional controller. Record known frozen animations in the plan. |
| Retain | Preserve eligible definitions separately for modules with registered merge handlers. For inventory, default to the largest inventory. |
| Merge | Combine compatible definitions using an available handler. |
| Convert | Run a supported conversion and verify its output type. |
| VisualOnly | Keep a selected matching part as a static model. Without a handler this happens automatically. With the Separator handler, the existing include/remove choice applies. |
| Exclude | Drop the entire source part before connectivity checks, even for a static weld. The remaining selection must include the reference and at least one connected part. |
| Block | Stop the weld if an included part has this module in the selected config, patched config or live modules. Deselect the part to continue. |

## Settings

Use exactly one matching setting per node.

| Setting | Matches |
| --- | --- |
| module | Exact internal module name. Case-sensitive except for Exclude. |
| modulePattern | Whole module name, with `*` for zero or more characters and `?` for one character. |
| baseClass | Simple or fully qualified class name, including the module class itself and its ancestors. |
| namespace | Exact namespace or child namespace of the module class. |
| path | Whole directory segments in the part URL, configuration filename or MODEL path. Use with Exclude only. |
| partName | Exact internal part name, not the localized title. |
| partNamePattern | Whole internal part name, using `*` and `?` wildcards. |
| partClass | Live or prefab Part class, including base classes; simple or fully qualified name. |
| partConfig | Exact top-level PART value, written `key:value`, such as `module:CompoundPart`. The key is case-sensitive and the value is case-insensitive. |

Broad selectors are case-insensitive. The type-based selectors use loaded PartModule classes, including configured modules which failed to instantiate when their class is available. Unavailable classes cannot match by class or namespace. Exact module rules take precedence over broad module rules. Among overlapping broad rules, the last valid rule wins. A matching Exclude rule always excludes the whole part, regardless of a module handling rule. The last duplicate selector replaces the earlier one. All applicable maximum limits are enforced on the output, including broad limits counted across matching modules.

Merge, Convert and specialized module handlers require an exact module name, except that Wheel and Deployable also support modulePattern and baseClass. Action and handler names are case-insensitive.

### Part-level selectors

The four `part*` selectors apply to the entire source part. Use Exclude or VisualOnly. As with existing module-based Exclude rules, an Exclude match wins over appearance-only rules and removes disconnected branches, even in a static weld. A matching reference part must be replaced before welding.

Part selectors use the live part and its loaded, patched definition, independent of the Original Config option. They never match a MODULE node, output definition, nested config value, or localized title. `partNamePattern` is a wildcard, not a regular expression. `partConfig` matches any literal value with the specified top-level key. The class selector checks the live Part type and prefab Part type and their Part-derived base classes. Last valid duplicate selectors replace previous ones. Part selectors do not accept maximum, mandatory or preserveAsComment.

VisualOnly without a handler automatically includes appearance only. VisualOnly with Compound or Separator uses the corresponding existing include/remove choice. Compound additionally omits the source's colliders. The prompt remains necessary regardless of `warn`. The shipped configuration uses the following independent rules to preserve compound detection even if another mod removes or replaces its controllers:

```cfg
PARTSCULPTOR
{
    WELD_RULES
    {
        partClass = CompoundPart
        action = VisualOnly
        handler = Compound
    }
    WELD_RULES
    {
        partName = fuelLine
        action = VisualOnly
        handler = Compound
    }
    WELD_RULES
    {
        partConfig = module:CompoundPart
        action = VisualOnly
        handler = Compound
    }
}
```

For example, to omit a family of source parts by internal name:

```cfg
PARTSCULPTOR
{
    WELD_RULES
    {
        partNamePattern = MyModExperimental*
        action = Exclude
    }
}
```

Examples (add these to your configuration as needed):

```cfg
PARTSCULPTOR
{
    WELD_RULES
    {
        modulePattern = ModuleConformal*
        action = Exclude
    }
    WELD_RULES
    {
        baseClass = Expansions.Serenity.BaseServo
        action = Exclude
    }
    WELD_RULES
    {
        namespace = InfernalRobotics
        action = Exclude
    }
    WELD_RULES
    {
        path = ProceduralParts
        action = Exclude
    }
}
```
- **warn** defaults to false for Ignore and true otherwise. It controls ordinary module notices. Errors and compatibility limits remain active.
- **preserveAsComment** applies only to Remove. It defaults to false except for ModuleJettison. Source definitions are copied as comments into the generated weld report in the part config. Jettison keeps its existing separate comment section. Rebuilding the preview regenerates these sections.
- **maximum** counts output definitions after merging across the whole weld. It must be a nonnegative integer. Zero prohibits output. Limits also apply to edited configs. Stock and welded control surfaces share the same count. Their exact-rule limits also apply during selection and source preparation. Removing the maximum removes that numeric restriction; increasing it is experimental and does not bypass transform or runtime compatibility checks. Other module limits are evaluated after merging.
- **handler** selects built-in logic. Unsupported combinations are logged and skipped. A handler name cannot load arbitrary code.

## Supported handlers

| Action | Handler | Behavior |
| --- | --- | --- |
| Retain | Engine | Engine identity, compatible consolidation, live propulsion values and thrust transforms. |
| Retain | Gimbal | Engine compatibility and gimbal transform mapping. |
| Retain | RCS | Independent thruster mappings, running effects and required bindings. |
| Retain | RCSAnimation | Independent RCS animation bindings and controller dependencies. |
| Retain | SurfaceFX | Map the original engine provider index to the retained engine definition, including the default index of zero. |
| Retain | Inventory | Use the largest stock inventory by default; Weld Settings can override this. |
| Retain | Wheel | Block functional wheels. Weld Settings can strip wheel controllers while keeping static geometry and other eligible modules. |
| Retain | Parachute | Reject active parachutes. A static snapshot can keep the model. |
| Retain | Deployable | Reject unsupported deployment controllers in functional welds and edited output. |
| Retain | SolarPanel | Handle the stock solar controller. Non-tracking panels can retain generation. Freezing an animated panel requires full extension. Unsupported tracking panels are excluded. |
| VisualOnly | Compound | Ask whether to include struts and fuel lines for appearance or remove them. Check downstream connectivity after removal. |
| VisualOnly | Separator | Include the part without functionality or remove it and disconnected branches according to Weld Settings. |
| Bake | Variant | Capture active variant identity and bake the current appearance without the variant controller. |
| Bake | GlowStrip | Bake the strip appearance, optionally warn about lost controls, and reject the original controller in edited output. |
| Bake | B9PartSwitch | Bake visual ModuleB9PartSwitch instances. Leave resource-only switches to the fuel processor. Omitting this handler on a Bake rule bakes every instance. |
| Merge | Inventory | Combine ModuleInventoryPart slots and volumes by default. Weld Settings can select the largest inventory or remove inventories. |
| Merge | Registered module-specific handler | Combine compatible definitions using the specified handler (see Automatic merging). |
| Retain | SystemHeat | Keep the SystemHeat interface and radiator glow controllers linked by unique IDs. Those used only by merged radiators follow the radiator (see SystemHeat). |
| Convert | ControlSurface | Convert ModuleControlSurface to ModuleWeldedControlSurface, preserving its original aerodynamic frame. |
| Retain | ControlSurface | Rebase previously welded control-surface frames, lift points and pressure points. The default shared maximum is one surface. |

### Conditional controller rules

Install the matching Rules.cfg with the DLL. Retain with a handler runs eligibility checks before allowing any controller into the output. Block is unconditional and would prevent even a static snapshot. The exact SolarPanel rule takes precedence over ModuleDeployable* and the ModuleDeployablePart base class. An exact Ignore rule can omit an individual controller matched by a broader rule.

The ControlSurface handler is limited to the stock source schema and the PartSculptor output schema. Stock Retain rules without a handler are normalized to Convert for compatibility. A previously welded surface retains its controller type and regenerates its aerodynamic markers relative to the new weld. The configured maximum is shared across both names, including editor checks, manual previews and final validation; ignoring either group name ignores both. Removing the handler does not permit an unconverted stock definition to escape validation.

The SolarPanel handler still requires a compatible stock runtime controller. Retain without a handler on the stock solar module also selects SolarPanel. Selection, source preparation and output processing use the same tracking eligibility check. The static solar option requires full extension and an animation on the actual matching panel instance; it does not permit a different panel's animation to qualify an unsupported controller. Frozen panels retain power generation, remove tracking and deployment bindings and are recorded as Convert in the weld plan. Fixed/non-tracking panels otherwise retain their existing behavior.

Wheel wildcard matches also recognize inherited wheel types. Wheel, Parachute and Compound checks inspect inherited controller names. The shipped partClass, partName and partConfig Compound rules preserve compound handling even when a patch removes the original controller. The separate flight activation guard for previously welded parachutes and the scaling tool's wheel detection do not depend on these editor rules.

### Automatic merging

Install the updated Rules.cfg alongside the plugin. An older file lacks the new defaults. To combine compatible reaction wheels, use

```cfg
PARTSCULPTOR
{
    WELD_RULES
    {
        module = ModuleReactionWheel
        action = Merge
        handler = ReactionWheel
    }
}
```

The handler adds pitch, yaw and roll torque and combines resource rates. To keep each wheel independent, remove this rule or replace it with `action = Retain` and remove the handler line. The same opt-in policy applies to all eleven registered general-merge types. Inventory uses the Inventory handler and Weld Settings. Engine copies and B9 resource switches retain their specialized processing.

Merge and Convert infer the handler when omitted for supported exact module names.
Legacy `handler = General` on a supported Merge rule is normalized to its
module-specific handler. Explicit incompatible handler/module combinations are
rejected. The canonical handler names are recorded in the weld plan.

| Module | Handler |
| --- | --- |
| ModuleCommand | Command |
| ModuleSAS | SAS |
| ModuleProbeControlPoint | ProbeControlPoint |
| ModuleReactionWheel | ReactionWheel |
| ModuleColorChanger | ColorChanger |
| ModuleScienceContainer | ScienceContainer |
| ModuleDataTransmitter | DataTransmitter |
| ModuleLiftingSurface | LiftingSurface |
| FlagDecal | FlagDecal |
| FXModuleAnimateThrottle | AnimateThrottle |
| ModuleAlternator | Alternator |
| ModuleSystemHeatRadiator | SystemHeatRadiator |
 
Grouping still respects ModuleManager node conditions, controller-specific
compatibility signatures, and remapped provider bindings. ColorChanger retains
its renderer isolation even when its Merge rule is removed or replaced by
Retain. Inventory, engine and B9 processing remain separate.

### SystemHeat

SystemHeat links its controllers by ID and stores radiated heat by radiator ID. Copies with
repeated IDs overwrite each other, so only one welded radiator would work. The planner handles
`ModuleSystemHeatRadiator`, `ModuleSystemHeat` and `ModuleSystemHeatColorAnimator` together:

- Radiators merge if their `temperatureCurve` keys use the same temperatures and their other
  settings match. Radiated heat, convective area, energy transfer and resource rates are summed.
  Radiators for different temperatures remain separate, with unique IDs.
- Live values are used, including the active B9PartSwitch subtype.
- Interfaces used only by radiators merge within a coolant loop and sum their volume. Other
  interfaces (reactors, converters, engines) stay separate and their references are updated.
- Radiator glow is limited to the original panels.

Remove the radiator rule, or use `action = Retain`, to keep radiators separate. Their IDs are
still made unique, so all of them work. Parts welded earlier must be welded again.

## Compatibility and migration

`WELD_RULES` children in Rules.cfg define the shipped module exclusions. Existing customized `ignoreModule` entries in `LOCKS` children still apply alongside these rules. Part-name locks are also in `LOCKS` children. Move any custom module-based part exclusions to Rules.cfg using one rule per module, for example

```cfg
PARTSCULPTOR
{
    WELD_RULES
    {
        module = SmartTankPart
        action = Exclude
    }
}
```

Exclude checks live module names, inherited class names and loaded config names case-insensitively, including disabled modules. An excluded part cannot be the reference. Its exclusion reason names the matching module. The shipped rules cover procedural parts, robotics and decals through module names, patterns, namespaces and directories. Pattern and namespace exclusions also inspect inherited types. Review all matching exclusions when changing a policy. Remove any duplicate legacy overrides before testing a changed rule.

**mandatory = true** gives Ignore, Remove and unconditional Bake decisions priority over appearance-only options. The shipped rules use it for ModuleCargoPart, ModulePartInfo, ModuleJettison, Welded and GlowStripX. The action comes from the winning rule. Changing the action to Retain disables the omission. Removing only the mandatory flag leaves normal source filtering in place.

Preview cleanup strips mandatory Ignore and Remove entries. Removed ModuleJettison definitions use the separate comment path. GlowStripX is rejected in an edited config while its Bake rule applies because its original controller can fail on a static model. Keep the Welded removal rule so old metadata cannot conflict with the generated marker.

Rules cannot restore user exclusions or bypass required conversions or visual-only handling of separators and compound parts. The exporter regenerates its own Welded and ExcludePartSculptor markers. Unlisted modules use existing welding behavior. Preview Weld Report shows each source decision and its reason.

## In-game checks

1. Weld a clamp and a tank. Verify the model, absence of an active LaunchClamp and absence of a clamp warning.
2. Weld a part with ModuleJettison. Verify one commented definition per source, including after editing the preview. Set preserveAsComment to false, restart and verify the definitions disappear.
3. Try a visual B9 switch and a fuel-only switch. Check the active appearance and the fuel configuration.
4. Weld two inventories and switch between summed and largest capacity. Try two control surfaces and exclude one to clear the limit.
5. Add a Block rule for a test module. Confirm the error identifies its source even with functionality disabled. Deselect the part and verify the weld can proceed if two connected parts remain.


## Visual-only part rules

```cfg
PARTSCULPTOR
{
    WELD_RULES
    {
        module = ModuleDecouple
        action = VisualOnly
        handler = Separator
    }
}
```

The four default separator and engine-plate rules use this handler. The handler also matches inherited separator types. A VisualOnly rule without a handler retains the whole selected part as an appearance-only source automatically, even in a functional weld. The original controllers are omitted before functional processing, including animated modules, engines, effects and inventories. Existing separator behavior preserves mass, cost, stored resources, solid colliders and attachment nodes. Crew and IVA contributions are removed. Other part exclusions take precedence. The chosen part must still be connected and otherwise eligible to weld.

A modulePattern, baseClass or namespace selector may use VisualOnly without a handler. The Separator handler requires an exact module name. If the original-file configuration contains a visual-only controller absent from the live/loaded config, validation rejects the mismatch. Review the loaded config or exclude that part.

### Animation, docking, lighting and seat handlers

Exact module rules with `action = Retain` select the existing processors: `Animation` (generic clip), `AnimationGroup` (deploy and active clips), `Docking` (node and animation links), `Light` (lamp and clip bindings), `CargoBay` (deployment controller index), and `Seat` (unique seat pivot). Assign only to compatible controllers; generic animation and light live sampling still requires the corresponding stock runtime type. Removing a handler disables its specialized recognition, not the general structural validation.

### Drill and fuel switch handlers

`Drill` selects impact-based mining processing only when `ImpactTransform` is present. `FuelSwitch` recognizes resourceNames lists for Firespitter and Interstellar. The existing `B9PartSwitch` Bake handler continues to bake visual switches and retain fuel-only switches, and now selects B9 resource processing and live-state tracking. Removing these handlers disables their specialized recognition.

### Ordinary warning policy

Module notices use the resolved rule’s `warn` value and the existing ignore list. Unknown modules warn by default. Filtered definitions, unsupported retained modules, unmapped live modules and report risk entries share this policy. Dedicated omission notices avoid generic unmapped duplicates. RCS animation fallback still executes when its notice is disabled. Blocking validation and compatibility limits are not suppressed.

### Handler registry (0.0.7.50)

`Welding/WeldHandlerRegistry.cs` is the central allowlist for handler names,
accepted actions and selector scopes. Names are matched case-insensitively and
stored in canonical form. Unknown or incompatible handler assignments are
rejected by the existing rule loader. Legacy implicit Inventory, general merge,
ControlSurface and SolarPanel assignments remain supported. Stock control
surface Retain rules still normalize to Convert. Wheel and Deployable accept
exact names, module patterns and base classes; Compound and Separator also
accept part selectors with VisualOnly. Other specialized handlers require
exact module names. No arbitrary reflection-based handler instantiation is
supported.

The eleven general merge handlers now register their actual merge callbacks,
optional compatibility-key callbacks, binding-remapping requirements and
optional definition-finalization callbacks. The general merge planner selects
the registration from the resolved rule, rather than switching on module names.
Engine-copy isolation uses the registry's separate capability index so Retain
does not accidentally enable merging. All existing aggregation formulas and
source exclusions remain unchanged. Other specialized processors still use
their existing dispatch paths.

## Handler-specific configuration options (0.0.7.51)

A registered handler may declare additional typed options. Add the option to
the same rule using the literal, case-sensitive key `option.<name>`. For
example, disallow the otherwise supported static conversion of solar panels:

```cfg
PARTSCULPTOR
{
    WELD_RULES
    {
        module = ModuleDeployableSolarPanel
        action = Retain
        handler = SolarPanel
        option.allowFreeze = false
    }
}
```

The handler registry resolves explicit and inferred handler names before
validating the options. All initial options are booleans. Unknown options,
duplicate options, invalid values, or options assigned to the wrong handler
reject that rule with a log message. Options are optional (defaults below);
the shipped rules include commented settings that can be uncommented.
Exact option names are case-sensitive. Restart KSP after editing.

| Handler | Option | Default | Effect |
| --- | --- | --- | --- |
| Inventory | defaultMerge | true for Merge, false for Retain | Override the initial inventory choice; the user can still choose either mode. |
| SolarPanel | allowFreeze | true | Permit freezing a compatible, fully extended animated panel. False disables the static conversion and its UI toggle; non-tracking panels can still be retained normally. |
| RCS | allowEmptyAnimation | true | Permit the existing omission of a non-exportable empty inline RCS animation while retaining propulsion. False raises a blocking animation error. |
| RCSAnimation | allowEmptyAnimation | true | Same policy for an independent animation-driver module. |
| Light | allowMissingAnimationFallback | true | Permit the existing automatic-dimming fallback for a missing legacy light animation. False rejects a missing required clip. |

No option relaxes the required transform, deployment, dependency, or
configuration validation. In particular, the RCS option does not catch
sampling failures or invalid paths: it only controls the empty-sample fallback.
The effective handler options appear in the detailed weld report.

## Global warning and acknowledgment policies (0.0.7.51)

Set these booleans in `WeldSettings.cfg` in a
`PARTSCULPTOR_WELD_SETTINGS` node. All default to true; missing settings
retain their defaults, and an invalid or repeated value within a node keeps
the preceding value and logs a warning. Restart KSP after editing.

| Setting | Effect when false |
| --- | --- |
| warnModuleNotices | Suppress ordinary module notices, including feature, fallback and unsupported-module warnings. |
| warnUnsupportedModules | Suppress notices for definitions retained experimentally. |
| warnUnmappedModules | Suppress notices for unmapped runtime controllers. |
| warnFilteredModules | Suppress generic notices for modules filtered by rule; dedicated GlowStrip notices use warnModuleNotices and the rule's warn value. |
| warnOriginalConfig | Suppress the original-config/loaded-mesh yellow notice. |
| warnCrewAndIVA | Suppress crew/IVA feature notices and airlock crew-capacity warning comments. |
| warnReStock | Hide the ReStock advisory. The patched-config requirement is separate. |
| warnFreeIVA | Hide the FreeIVA advisory. |
| requireIntroAcknowledgment | Skip the experimental-welding introduction modal. |
| allowDebugIntroBypass | Do not honor the existing debug.txt introduction bypass. |
| requireWarningAcknowledgment | Do not require the per-weld acknowledgment checkbox before preview/export. |
| confirmExcludedParts | Skip the excluded-parts confirmation dialog; the omission list is still collected and the weld revalidated. |

The ordinary module gates combine the global values with the rule's `warn`
value and explicit legacy lock-file ignores. Generic filtered notices now
honor `warn = true` even though the source is filtered out. A dedicated
GlowStrip notice is not duplicated. Red review rows, validation errors,
compatibility restrictions, and required compound/separator choices cannot be
disabled by these global settings.

The UI and action-time checks use the same acknowledgment predicate, based on
original config, detected functionality and existing module-warning strings.
Hiding feature warnings does not remove detection of underlying functionality.
The acknowledgment stays session-local and resets on relevant changes.
Skipping any prompt does not disable live consistency checks or the fresh
export plan. Policy settings are included in the weld report for troubleshooting.

## Welding session defaults (0.0.7.52)

Set these preferences in the existing `PARTSCULPTOR_WELD_SETTINGS` node in
`WeldSettings.cfg`. They initialize every newly opened weld and are restored
by **Reset all weld settings**. The advanced report/logging preferences are
also restored by **Reset advanced settings**. The advanced section's
Defaults/Custom indicator compares against this configured profile.

| Setting | Shipped default | Allowed values |
| --- | --- | --- |
| defaultConfigSource | Original | Original, Patched |
| defaultDestination | Catalog | Catalog, Subassembly |
| defaultFunctionality | Retain | Retain, RemoveKeepCrew, Static |
| defaultInventory | Rule | Rule, Largest, Merge |
| defaultSeparators | Ask | Ask, Include, Exclude |
| defaultCompoundParts | Ask | Ask, Include, Exclude |
| defaultFreezeSolarPanels | false | true, false |
| defaultOmitInterior | false | true, false |
| defaultReportSources | true | true, false |
| defaultReportWarnings | true | true, false |
| defaultReportComments | true | true, false |
| defaultLogDetails | false | true, false |
| defaultLogRcs | false | true, false |
| defaultLogAnimations | false | true, false |
| defaultLogSolar | false | true, false |
| defaultLogColliders | false | true, false |

- Retain preserves supported functionality; RemoveKeepCrew removes functional
  modules but preserves crew/IVA; Static removes functional modules and crew/IVA.
  OmitInterior is independent and removes the IVA without removing crew capacity
  when crew is retained.
- Rule uses the Inventory handler's `option.defaultMerge` or its rule action;
  Largest and Merge explicitly override that initial choice. They do not
  override a rule that excludes inventory functionality.
- Ask leaves the associated separator/compound decision unanswered; Include
  keeps eligible geometry without the conditional functionality; Exclude omits
  those parts and still applies connectivity rules.
- ReStock's patched-config requirement and SolarPanel's allowFreeze option
  take precedence over these defaults. Freezing still requires a supported
  panel and the appropriate deployment state. A preference cannot bypass
  validation or mandatory exclusions.
- Choice values are case-insensitive. Missing settings retain the preceding
  value; invalid or duplicated values in a node log a warning and retain the
  preceding valid value. Configuration is read from the patched database.
  Restart KSP after editing.

The preferences remain editable in the session; changing tabs, scrolling or
refreshing the plan does not reapply them. Reset all retains names, title and
eligible selections while clearing module overrides, fuel setup and preview
edits as before. Per-craft selections, hatch/IVA choices and fuel definitions
are deliberately not global defaults. The weld report shows effective session
choices alongside policy and actual config source.

See [WeldPolicyAudit.md](WeldPolicyAudit.md) for the remaining hardcoded
policies and implementation constraints.
