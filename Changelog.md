Changelog

Unreleased
	Merge SystemHeat radiators with matching operating temperatures, summing radiated heat, convective area, energy transfer, resource rates and coolant volume. Previously repeated module IDs left only one welded radiator working. Use active B9PartSwitch values, give remaining SystemHeat controllers unique IDs, and limit radiator glow to the original panels.

0.0.7.78 (2026-12-24)
	Cache opaque tooltip GUIStyles by source instance and reuse prepared styles.

0.0.7.77 (2026-12-24)
	Use opaque backgrounds for hover and drag tooltips throughout the mod; retain adjustable opacity for persistent gizmo help panels.

0.0.7.76 (2026-12-24)
	Add localized hover tooltips for all five weld diagnostic logging settings.

0.0.7.75 (2026-12-24)
	Route remaining Unity Debug logging through the shared KSP_Log logger, except InstallChecker.cs.

0.0.7.74 (2026-12-24)
	Refresh the separately named ModuleLight lens when its authored emissive animation targets another renderer with the same emissive material. Scope the companion to the verified source wrapper; preserve other light and color controllers. Works with existing 0.0.7.73 weld metadata.

0.0.7.73 (2026-12-23)
	Refresh verified animated light lens emissive overrides from actual lamp output while preserving authored clips and stock highlighting. Record exact welded renderer paths and highlight-aware diagnostics.

0.0.7.72 (2026-12-23)
	Accept bare authored MU material bindings such as _EmissiveColor.r on stock lights, preserving the original property. Show omitted and unsupported animation reasons under each source module in the weld report.

0.0.7.71 (2026-12-23)
	Preserve ModuleLight animation names and authored MU light, material and transform curves using managed reading; keep native light sampling disabled and report any fallback.

0.0.7.70 (2026-12-23)
	Omit independent generic animations with demonstrated inactive-only transform motion; log empty animation targets and variant.

0.0.7.69 (2026-12-23)
	Temporarily bypass native light animation sampling using existing light control fallback; identify unsupported deployable parts and modules.

0.0.7.68 (2026-12-23)
	Guard animation bindings and sample material ownership; log sample frames; exclude visual-only animation groups and identify remaining deployable controllers.

0.0.7.67 (2026-12-23)
	Exclude visual-only solar sources from functional deployable checks; defer bulk deselection refresh and return to Part Selection.

0.0.7.66 (2026-12-23)
	Add visual-only solar inclusion, filter excluded-part errors, and guard bulk deselection.

0.0.7.65 (2026-12-23)
	Allow identical nonblank duplicate MODULE names during export validation; retain detailed errors for conflicting or missing names.

0.0.7.64 (2026-12-23)
	Temporarily include complete malformed MODULE details in export validation errors and KSP.log.

0.0.7.63 (2026-12-21)
	Bold fuel capacity errors and add eight pixels above the resource list.

0.0.7.62 (2026-12-21)
	Move fuel configurator operation feedback to the footer status line; retain full messages in hover tooltips.

0.0.7.61 (2026-12-21)
	Improve fuel editor pane spacing, field tooltips, mass formatting and capacity overflow warnings.

0.0.7.60 (2026-12-21)
	Increase fuel editor height, enable whole-window dragging, fix hover layout instability, widen fill slider toggle and add field tooltips.

0.0.7.59 (2026-12-21)
	Use a fixed 750x825 fuel editor, remove resize and dimension display, space preset actions, hide disabled utilization and retain stock tank resources.

0.0.7.58 (2026-12-21)
	Place resource and preset actions on one compact row and widen the fuel editor resize grip.

0.0.7.57 (2026-12-21)
	Adjust fuel editor heading heights, center welded save, use triple-slash resize grip and temporarily display window dimensions.

0.0.7.56 (2026-12-21)
	Remove duplicate setup toolbar, consolidate welded capacity summary, add slim capacity meter, rename copied setups and simplify volume header.

0.0.7.55 (2026-12-21)
	Enlarge and resize welded fuel editor, compact setup metrics, label history scope and protect unsaved edits on explicit close.

0.0.7.54 (2026-12-21)
	Reorganize fuel switch setup editor into Part/Capacity and Setups panes with a persistent save footer, dirty indicator, fill slider toggle and actual fill amount column.

0.0.7.53 (2026-12-21)
	Consolidate part locks and weld rules into Rules.cfg under PARTSCULPTOR, with LOCKS and WELD_RULES child nodes.
	Replace legacy top-level node loading with direct nested node loading; maintain rule precedence and additive locks.

0.0.7.52 (2026-12-21)
	Add configurable welding session defaults for config source, destination, functionality, inventory, special parts, crew/IVA, solar and report/logging preferences.
	Use the same profile for new sessions and both reset actions; preserve existing default behavior and compatibility restrictions.
	Record effective session options in weld reports and document the final hardcoded-policy audit.

0.0.7.51 (2026-12-21)
	Add validated handler-specific boolean options for Inventory, SolarPanel, RCS, RCSAnimation and Light, with documented defaults and report entries.
	Consolidate global warning categories and introduction, weld and excluded-parts acknowledgment policies in WeldSettings; retain error validation and live consistency checks.
	Honor warn=true on filtered rules without duplicating dedicated GlowStrip notices.

0.0.7.50 (2026-12-21)
	Register the eleven general merge algorithms and their grouping/finalization policies in WeldHandlerRegistry; remove the module-name switch.
	Use named merge handlers in WeldRules.cfg and preserve legacy General and implicit handler inference, existing merge formulas and engine-copy isolation.

0.0.7.49 (2026-12-21)
	Introduce WeldHandlerRegistry for centralized handler registration, selector/action validation and legacy handler inference. Preserve existing processors.

0.0.7.48 (2026-12-21)
	Extend ControlSurface handler to previously welded surfaces, grouped exclusions, aerodynamic marker validation and configurable limits.
	Consolidate SolarPanel eligibility and instance matching, record frozen solar conversions and detect live binding changes.
	Add partName, partNamePattern, partClass and partConfig selectors. Move compound class, fuelLine name and PART module-value fallback policies to WeldRules.cfg.

0.0.7.47 (2026-12-21)
	Route inventory consolidation and variant snapshots through explicit welding handlers, including inventory Retain defaults and live-state invalidation.
	Add SurfaceFX thrust-provider remapping and GlowStrip visual baking handlers to WeldRules.cfg. Restore the dedicated GlowStrip warning and preserve preview rejection.

0.0.7.46 (2026-12-20)
	Add global welding settings for minimum connected parts, ReStock configuration policy and mod advisories.

0.0.7.45 (2026-12-20)
	Use configured control surface limits during selection and source preparation; centralize final module limit validation.

0.0.7.44 (2026-12-20)
	Consolidate ordinary welding warning gates in WeldRules, including report and RCS fallback notices. Preserve blocking validation.

0.0.7.43 (2026-12-20)
	Select drill and fuel switch processing through WeldRules.cfg, including B9 resource processing.
	Install updated rules alongside the plugin.

0.0.7.42 (2026-12-20)
	Select animation, animation group, docking, light, cargo bay and seat processors through WeldRules.cfg.
	Install updated rules alongside the plugin.

0.0.7.41 (2026-12-20)
	Select engine, gimbal, RCS and RCS animation processors through WeldRules.cfg.
	Install the updated rules alongside the plugin.

0.0.7.40 (2026-12-20)
	Move explicit supported-module recognition and metadata warning suppression into WeldRules.cfg.
	Preserve specialized processors and compatibility checks. Install the updated rules with the plugin.

0.0.7.39 (2026-12-20)
	Move mandatory source omissions into WeldRules.cfg and apply the selected rules to preview cleanup.
	Install the updated WeldRules.cfg alongside the plugin.

0.0.7.38 (2026-12-20)
	Move wheel, parachute, deployable, solar panel and compound controller matching to WeldRules.cfg.
	Install the updated rules with the plugin to retain the default compatibility checks.

0.0.7.37 (2026-12-20)
	Group export and welding sources by responsibility. See Docs/ExportLayout.md for the source map.
	Archive the unused engine converter and disabled category code outside the build.

0.0.7.36 (2026-12-20)
	Separate single-part and welded export windows, including ownership, preview edits and cleanup.
	Share configuration editor controls and restrict fuel edits to the original weld session.

0.0.7.35 (2026-12-20)
	Organize StaticMuWriter into dedicated partial files in MuWriter for shared serialization, single, generated and welded models.

0.0.7.34 (2026-12-20)
	Route welding callers and processing methods through WeldedPartExporter.
	Share the generated field filter in PartExportUtilities.

0.0.7.33 (2026-12-20)
	Move plan-based model, localized configuration and fuel tank file output to WeldedPartExporter.
	Keep the final live-state and reviewed-plan checks before export.

0.0.7.32 (2026-12-20)
	Move welding data types into Welding and use them directly in the plan, window and model writer.
	Keep grouped and per-instance module exclusion checks together in WeldInstanceIgnores.

0.0.7.31 (2026-12-20)
	Use weld rules for module diagnostics and edited appearance validation.
	Separate weld cargo and inventory cleanup from individual part export policy.

0.0.7.30 (2026-12-20)
	Separate shared configuration validation from sculpted, generated and welded part checks.
	Validate final weld structure against the planned model directory.

0.0.7.29 (2026-12-20)
	Share original part configuration loading through PartConfigLoader and OriginalPartConfig.
	Remove the single-part export plan dependency from weld preparation, diagnostics and the file cache.
	Keep original file comments available for patch-created parts without requiring a matching PART node.

0.0.7.28 (2026-12-20)
	Extract shared localization, VABOrganizer classification and search tagging into PartExportLocalization.
	Use the shared localization reader for runtime insertion, generated editor parts and welded part management.

0.0.7.27 (2026-12-20)
	Extract export destinations, name suggestions, validation and collision checks into PartExportPaths.
	Use PartExportKind for sculpted, welded, generated and fuel-configured parts. Preserve legacy weld discovery and generated editor placement paths.

0.0.7.26 (2026-12-20)
	Move shared numeric formatting, configuration copying and serialization, original PART parsing and display field editing into PartExportUtilities.
	Update export, welding and fuel configuration callers to use the shared methods.

0.0.7.25 (2026-12-20)
	Extract the existing individual part export module lists into PartExportPolicy.
	Preserve existing export behavior and migrate the shared welding diagnostics to the policy methods pending their separate migration.

0.0.7.24 (2026-12-19)
	Move the 11 automatic General merges into WeldRules.cfg. Retain or omit the rule to keep separate definitions.
	Use configured module, namespace and directory exclusions and remove duplicate separator and visual switch policies.
	Install the updated WeldRules.cfg with this version.

0.0.7.23 (2026-12-19)
	Add VisualOnly part rules and the Separator handler for the existing include/remove choice.
	Strip functional controllers and effects from visual-only sources before processing.

0.0.7.22 (2026-12-19)
	Add wildcard, inherited class, namespace and directory selectors to WeldRules.cfg.
	Cache resolved module rules and apply broad output limits.

0.0.7.21 (2026-12-19)
	Rename the lock configuration to PartSculptorLocks.cfg. Use PARTSCULPTOR_LOCKS for all custom lock nodes and patches.

0.0.7.20 (2026-12-19)
	Add Exclude to WeldRules.cfg and migrate the five whole-part module exclusions from the blacklist.

0.0.7.19 (2026-12-19)
	Consolidate source module rules in WeldRules.cfg and silently ignore LaunchClamp.
	Add Remove, Bake, Convert and Block actions and optional commented source definitions.
	Keep legacy ignoreModule support, visual B9 handling and control surface limits.

0.0.7.18 (2026-12-19)
	Sample animated renderer property blocks for RCS glow and lights.
	Warn and omit empty RCS animations while retaining thrusters and running effects.

0.0.7.17 (2026-12-19)
	Load module rules from WeldRules.cfg. Support Retain, Ignore, Merge, optional warnings and module limits.
	Default to merging inventories, with the existing selection available in Weld Settings.
	Check limits on planned and final modules, including edited configurations.

0.0.7.16 (2026-12-18)
	Move Preview Weld Report to the Weld tab. Review the report before saving it or close without writing a file.

0.0.7.15 (2026-12-18)
	Add Save Weld Report under Weld Settings > Advanced settings.
	Save timestamped text reports in Logs/PartSculptor, including blocked and pending welds.

0.0.7.14 (2026-12-18)
	Reuse original configuration files and parsed PART definitions during welding.
	Skip repeated eligibility and warning scans on unchanged vessels. Check for file changes and silent vessel updates.
	Group rapid editor notifications and defer rebuilding while typing names and titles.
	Keep independent warning checks and force fresh source reads before export.

0.0.7.13 (2026-12-18)
	Fix live insertion after welding. Keep the exported part name, folder and subassembly setting when clearing the welding window.

0.0.7.12 (2026-12-17)
	Generate the PART configuration from the weld plan and preserve the generated baseline for manual edits.
	Export the validated model, configuration, localization and optional fuel tank definitions together.
	Reuse prepared sources, transform mappings and sampled animation curves during model export.
	Check fuel changes with a temporary plan before accepting them.

0.0.7.11 (2026-12-17)
	Connect selection, settings, module decisions and diagnostics to the cached weld plan.
	Show consolidated resources, fuel setup volumes, dry and wet mass, costs, crew, inventory and attachment counts.
	Open the final configuration in Preview and retain the generated basis for reset and stale edit recovery.
	Require plan approval and warning acknowledgment before export. Allow rechecking after an operation error.

0.0.7.10 (2026-12-17)
	Cache the weld plan, module audit, preview and review checks across tabs and window redraws.
	Invalidate the plan on vessel edits and check the live model, scaling, deployment, variants, B9 subtypes and resources.
	Rebuild and validate before export. Stop for review if the vessel or final configuration changed.

0.0.7.9 (2026-12-17)
	Use the same resolved attachment nodes for module references, the weld plan and exported PART.
	Report internal, duplicate and retained nodes with scaled sizes and transformed positions.
	Calculate wet mass and total cost from the initial fuel loadout, including saved switcher setups.
	Validate sources, merges, dependencies, bindings, attachments and totals before export and check edited configurations.

0.0.7.8 (2026-12-17)
	Record engine and RCS effect consumers, shared emitters, independent running groups and unreferenced effects.
	Consolidate resources by source and validate saved fuel setups against their individual volume limits.
	Track retained, merged and removed inventories with the largest inventory supplying the remaining settings.
	Resolve scaled crew capacity independently of IVA selection and record hatches, ladders and seat pivots.

0.0.7.7 (2026-12-17)
	Share transform mapping between the weld plan and MU writer, including aliases and animated sibling wrappers.
	Track active and inactive nodes, module references, shared groups and missing targets.
	Resolve retained clip names, consumers and sampled transform, emissive and light paths during planning.
	Report frozen poses separately without emitting animation clips.

0.0.7.6 (2026-12-17)
	Apply the first matching weld exclusion rule and show the reason for each module.
	Filter configured and user exclusions together before remapping provider indices.
	Record merge targets, module dependencies, animation clips and effects in the weld plan.
	Skip functional checks on static welds and remove orphaned RCS drivers.

0.0.7.5 (2026-12-17)
	Resolve weld choices and disconnected branches consistently in the plan, preview and export.
	Wait for explicit compound and separator choices and record exclusion reasons.
	Snapshot source geometry, active variant, config, mass and cost before filtering.
	Track repeated, unmatched and patched modules with separate config and live indices.

0.0.7.4 (2026-12-17)
	Record every weld candidate with stable source IDs, selection and reference status.
	Report missing, destroyed, detached and duplicate candidates before module processing.

0.0.7.3 (2026-12-17)
	Build the weld plan during the editor module audit. Reuse prepared sources for module decisions, bindings, resource totals and configuration validation.
	Keep independent checks available on incomplete selections and retain builder diagnostics across window redraws.

0.0.7.2 (2026-12-17)
	Consolidate weld plan data and track readiness against the session revision and final PART configuration.
	Keep generated configuration separate from manual edits. Count all errors while grouping module details in the review window.

0.0.7.1 (2026-12-17)
	Consolidate welding options and selection in WeldSession. Keep part IDs stable across selection changes.
	Record candidate decisions and individual module slots with independent config copies.
	Share source-linked diagnostics across the module list, warnings, errors and status bar.

0.0.7.0 (2026-12-17)
	Add welding session and plan data structures, action and state enums, draft validation and diagnostic reporting. Existing export behavior is unchanged.

0.0.6.253 (2026-12-17)
	Fix compilation by moving DrawPartSelection into the window partial class that owns the selection state.

0.0.6.252 (2026-12-17)
	Split welding into 14 source files by responsibility and update the project and regression tests.

0.0.6.251 (2026-12-17)
	Narrow the fuel configurator buttons by one third and use matching indented rows with flexible spacing for the fuel and reset actions.

0.0.6.250 (2026-12-17)
	Show live part, module, error and warning counts and readiness along the bottom of the welding window.
	Use three mutually exclusive functional module toggles and align the fuel editor and refresh buttons on one indented row.

0.0.6.249 (2026-12-17)
	Fix the premature closing brace in WriteWeldWarningComments and keep the warning option in WeldReport.

0.0.6.248 (2026-12-17)
	Combine weld options, module inspection and fuel configuration in eight collapsible Weld Settings sections.
	Show current fuel configuration and open the configurator at the welding window position within screen bounds.
	Add IVA selection, capacity summaries, warning navigation, export report controls and opt-in RCS diagnostics.

0.0.6.247 (2026-12-17)
	Place the Part Selection checkbox and its separate label on the same row.

0.0.6.246 (2026-12-17)
	Open welding on Part Selection and move instructions to the upper-left ? button.
	Identify the reference, highlight included parts, mark appearance-only parts and show exclusions with reasons.

0.0.6.245 (2026-12-17)
	Capture all welded RCS nozzle forces together on rotation, translation and firing changes, including a baseline and held samples.

0.0.6.244 (2026-12-17)
	Log welded RCS nozzle positions, axes, controller settings and all nozzle forces at the start of each translation command and after it is held. Limit logging to 48 snapshots per part.

0.0.6.243 (2026-12-17)
	Report unmapped live modules as warnings. Isolate running effects and emitter bindings for repeated ModuleRCSFX controllers. Log loaded RCS bindings and first observed thrust.

0.0.6.242 (2026-12-17)
	Apply grouped and per-instance module exclusions before weld validation, warnings and animation planning. Give animated siblings with duplicate names distinct MU paths while preserving RCS nozzle groups.

0.0.6.241 (2026-12-17)
	Restore visible Ignore during weld switches in grouped and advanced module lists. Keep omission warnings separate from blocking errors.

0.0.6.240 (2026-12-17)
	Give each FXModuleAnimateRCS its own animationName and MU clip with source-specific transform and emissive curves.

0.0.6.239 (2026-12-17)
	Give animated ModuleRCS and ModuleRCSFX controllers unique clip names in the welded model and config. Preserve shared EFFECTS.

0.0.6.238 (2026-12-17)
	Share identical EFFECTS across copies of the same part. Keep separate RCS thruster groups and preserve each emitter location.

0.0.6.237 (2026-12-17)
	Give each welded ModuleRCS and ModuleRCSFX its own thruster transform group, preserve nozzle placement and independent modules, and isolate RCS-only effect groups.

0.0.6.236 (2026-12-16)
	Make Instructions the first welding tab. Add a persistent hide option in the tab and Settings, applied on the next opening of the welding window.

0.0.6.235 (2026-12-16)
	Add a scrollable Instructions tab loading the editable PluginData/WeldingInstructions.md guide. Keep Mod Warnings first when present.

0.0.6.234 (2026-12-16)
	Add a blank line above and below the advanced Modules show/hide-all buttons.

0.0.6.233 (2026-12-16)
	Add spacing, per-part module visibility toggles and show/hide-all buttons in the Modules advanced mode.

0.0.6.232 (2026-12-16)
	Rename the per-part Modules toggle to Advanced mode, left-align part headings, and indent module sections.

0.0.6.231 (2026-12-16)
	Add an optional per-selected-part Modules view with individual module instance ignore toggles, pre-merge exclusion, inventory filtering, and dependency index remapping.

0.0.6.230 (2026-12-16)
	Hide the redundant ReStock patched-config status line on the Mod Warnings tab only.

0.0.6.229 (2026-12-16)
	Show a first Mod Warnings tab when ReStock or FreeIVA is installed, require patched configs for every weld when ReStock is installed, and capitalize the Modules config-source message.

0.0.6.228 (2026-12-16)
	Add a case-insensitive module-name filter to the weld Modules tab; identify the source part of omitted runtime modules in warnings and exported reports.

0.0.6.227 (2026-12-16)
	Color module errors red in the Modules tab; add per-type ignore toggles, preserve required weld metadata and remap known module indices.

0.0.6.226 (2026-12-16)
	Add a Modules tab showing selected source, additional loaded/live, excluded and final module counts, including generated, conditional and omitted modules.

0.0.6.225 (2026-12-15)
	Merge separator inclusion and wheel-module removal into one static inclusion option.

0.0.6.224 (2026-12-15)
	Preserve static stock landing-leg foot colliders independently of other body colliders; fall back to a solid sphere at the wheel transform when explicit geometry is available. Functional wheel welding remains blocked.

0.0.6.223 (2026-12-15)
	Add independent wheel-module removal and a static weld option retaining crew capacity, one IVA and EVA access colliders.

0.0.6.222 (2026-12-15)
	Block functional wheel and landing-leg welds until native wheel collider and controller bindings are supported; allow explicit static snapshots and validate edited configurations.

0.0.6.221 (2026-12-15)
	Report intentionally baked visual-switcher functionality as a yellow warning instead of a red error; retain the existing omission policy.

0.0.6.220 (2026-12-15)
	Suppress redundant visual-only module errors for included engine plates, decouplers and separators; retain their general weld choice notice and other validation.

0.0.6.219 (2026-12-15)
	Suppress functional module errors and warnings for visual-only compound parts; retain the compound choice notice and actual geometry validation.

0.0.6.218 (2026-12-15)
	Recognize CModuleLinkedMesh alone on live parts, prefabs or patched configs as a compound controller; label compound parts in the selection list and log visual-only export.

0.0.6.217 (2026-12-15)
	Recognize CompoundPart classes, prefab and patched declarations (including External Fuel Duct) for the shared visual-only/removal options; resolve cloned normal maps using an unambiguous qualified GameData asset URL when identity checks fail.

0.0.6.216 (2026-12-15)
	Resolve verified textures using GameDatabase TextureInfo file records and registered normal-map variants before URL reconstruction; log unresolved normal candidates and preserve encoded source assets.

0.0.6.215 (2026-12-15)
	Disable dynamic airlock crew capacity when another welded part has crew capacity; preserve PART capacity. Retain unique animation names and resolve docking deployment controller indices against final module order.

0.0.6.214 (2026-12-15)
	Preserve verified solid prefab colliders even under auxiliary-looking model names (e.g. InflatableAirlock/Top). Retain explicit EVA, moving drill, and solid-collider validation rules.

0.0.6.213 (2026-12-15)
	Keep moving drill colliders non-solid during functional welding; do not revive disabled moving drill colliders. Preserve stationary housing collisions and whole-weld validation. Experimental; terrain contact needs KSP testing.

0.0.6.212 (2026-12-15)
	Preserve native MU skinned meshes for sources with retained animations, including drill deployment and running clips. Export unique bone names, original bind poses and weights; retain static baking for snapshots. Experimental; KSP playback not verified.

0.0.6.211 (2026-12-15)
	Export ModuleAnimationGroup deployment and running clips with globally unique names and matching config fields; retain separate controllers and validate edited and loaded bindings. Drill harvesting and heat controllers remain experimental.

0.0.6.210 (2026-12-15)
	Allow verified prefab-authored trigger-only sources (such as the MiniDrill) in a weld without inventing a solid collider. Keep visible geometry and whole-weld solid collider validation.

0.0.6.209 (2026-12-15)
	Use the shared PartSculptor logger instead of Unity Debug logging in FuelSwitchConfigurator and ModuleWeldedControlSurface.

0.0.6.208 (2026-12-15)
	Restore mandatory proportional XYZ stretching for ordinary wheel parts, including loaded wheel MODULE definitions. Preserve the landing-leg and locked-brake exceptions, user lock preferences, and shared restrictWheels policy.

0.0.6.207 (2026-12-15)
	Use the same wheel editing restriction for stretching and face morphing; remove the additional mandatory wheel-only proportional scaling lock and retain normal user locks and limits.

0.0.6.206 (2026-12-15)
	Re-evaluate wheel scaling exceptions before enforcing the mandatory proportions lock; keep that lock separate from the saved user preference.

0.0.6.205 (2026-12-15)
	Move welder category icons into PluginData/Icons and update file-based loading paths.

0.0.6.204 (2026-12-15)
	Allow unlocked XYZ scaling for configured locked-brake KSPWheel parts and stock landing legs; keep ordinary wheel safety locks and other restrictions.

0.0.6.203 (2026-12-15)
	Replace the Fuel Switch Configurator editor widget icon with the supplied 38x38 image.

0.0.6.202 (2026-12-15)
	Use the EngineRatioScanner assembly supplied by SpaceTuxLibrary; remove the bundled scanner project and build/deployment entries. Replace PartSculptor.csproj with the supplied project file.

0.0.6.201 (2026-12-14)
	Distribute DefaultFuelPresets.cfg separately from the user FuelPresets.cfg library; load defaults only if the user file is absent and always save the complete library to the user file.

0.0.6.200 (2026-12-14)
	Store the Fuel Switch Configurator library in PartSculptor/PluginData/FuelPresets.cfg using KSP ConfigNode syntax; distribute stock defaults in the file instead of code. Preserve JSON sharing.

0.0.6.199 (2026-12-14)
	Require unique entered names for fuel presets and groups, rename the current setup save action, and add confirmed persistent deletion of presets and groups.

0.0.6.198 (2026-12-14)
	Add a shared upper-right X close button to all custom IMGUI windows and modal/picker views, using their existing Close or Cancel actions.

0.0.6.197 (2026-12-14)
	Add a Switchers shortcut to Presets and save the selected live tank as a reusable resource-ratio/fill preset without changing its configuration.

0.0.6.196 (2026-12-14)
	Allow moving the welding window by dragging anywhere not occupied by an interactive control; preserve the resize grip.

0.0.6.195 (2026-12-14)
	Display warnings without deselection toggles above toggleable warnings on both welding warning tabs. Add an Advanced toggle (off by default) to Warnings to show informational/non-deselectable warnings; always display all red errors.

0.0.6.194 (2026-12-14)
	Display summed crew capacity and warnings involving the fixed reference part without deselection toggles; keep informational warnings boxed.

0.0.6.193 (2026-12-14)
	Display the original mesh notice without a checkbox, list unmapped runtime modules by name, and warn about retained IVA references only when multiple are present.

0.0.6.192 (2026-12-14)
	Classify disabled jettison functionality as a yellow welding warning, not a red error.

0.0.6.191 (2026-12-14)
	Add explanatory text to Errors, display the saved welded fuel config, and classify experimentally retained module definitions as yellow warnings instead of red.

0.0.6.190 (2026-12-14)
	Split Weld parts into six tabs, keep Close in a fixed footer, and use a single unchecked-by-default engine plate/separator inclusion toggle.

0.0.6.189 (2026-12-14)
	Use the default GUI toggle style for the weld separator removal option.

0.0.6.188 (2026-12-14)
	Move the default blacklist to GameData/PartSculptor/PartSculptorBlacklist.cfg; keep the existing configuration node syntax.

0.0.6.187 (2026-12-14)
	Exclude parts containing SmartTankPart, DiameterMatcher, or ModuleCarnationVariablePart from welding via the default module blacklist.

0.0.6.186 (2026-12-14)
	Exclude parts containing WingProcedural from welding via the default module blacklist.

0.0.6.185 (2026-12-14)
	Force the patched configuration source and hide Original config files when a selected weld contains a ReStock model.

0.0.6.184 (2026-12-14)
	Rename the welding inventory options to Use largest single inventory and Merge welded cargo volumes.

0.0.6.183 (2026-12-14)
	Preserve one KerbalSeat module per external seat, with unique seatPivotName bindings and matching renamed model pivots when welding.

0.0.6.182 (2026-12-14)
	Reduce empty crewed-part capacity in proportion to remaining sculpted volume, rounding down to a minimum of one seat; preserve existing growth and occupied-pod safeguards.

0.0.6.181 (2026-12-14)
	Remove the legacy ModuleEngines-to-ModuleEnginesFX welding conversion; preserve native engine types and raw legacy effect fields without synthesizing EFFECTS.

0.0.6.180 (2026-12-14)
	Add Fuel Switch Configs to the welding window; save fuel setups for the pending weld, using combined resource/switcher capacities and including generated B9 tank definitions in the export.

0.0.6.179 (2026-12-14)
	Remove Weld parts from All Controls; place Fuel Switch Configs beside Export morphed part. Welding remains available from the PAW.

0.0.6.178 (2026-12-14)
	Export full fuel-configured PART definitions to ExportedParts; save ModuleManager patches to Exported_Patches; add per-instance Fuel Switch Configs editing and saved fuel configurations for individual morphed-part exports.

0.0.6.177 (2026-12-14)
	Remove Generate procedural part from All Controls; pair Match face to parent now with Revert to stock. The dedicated PG widget, Vessel Inspector and PAW entry points remain available.

0.0.6.176 (2026-12-14)
	Prefer existing fuel capacities for welded parts in Fuel Switch Configurator, and supply four stock fuel presets.

0.0.6.175 (2026-12-14)
	Close the fuel switch configurator and release its editor lock whenever editor widgets are hidden; require a craft to open it and preserve unfinished edits on automatic closure.

0.0.6.174 (2026-12-14)
	Stop exporting the obsolete ModuleInventoryPart.allowedKerbalEvaDistance field; use KSP's global EVA inventory range behavior.

0.0.6.173 (2026-12-14)
	Always place all four editor tools below the stock tools; select fuel configuration parts directly, confirm unsaved changes when switching, and use shared asynchronous part volume measurement instead of manual shape/dimension inputs.

0.0.6.172 (2026-12-14)
	Merge FuelSwitchConfigurator 0.1.2.45 into PartSculptor; add its original toolbar icon as the fourth custom editor widget, preserve saved fuel configurations and presets, and build the shared EngineRatioScanner as a separate project.

0.0.6.171 (2026-12-14)
	Rename lockWeldingModule to excludePartsWithModule in the blacklist configuration; migrate existing entries to the new key.

0.0.6.170 (2026-12-14)
	Add additive lockWeldingModule blacklist entries to exclude whole parts by module name; block ProceduralPart by default.

0.0.6.169 (2026-12-14)
	Replace welding warning bullets with checked-by-default toggles and boxed text; deselect only parts associated with checked warnings of each severity.

0.0.6.168 (2026-12-14)
	Ignore ModulePartVariants by default when welding; suppress baked appearance warnings.

0.0.6.167 (2026-12-14)
	Ignore ModuleTripLogger by default when welding.

0.0.6.166 (2026-12-14)
	Record final red and yellow welding warnings as comments inside the Welded module, including grouped unsupported-module reasons.

0.0.6.165 (2026-12-14)
	Resize the welding window using its lower-right grip. Add separate red and yellow warning deselection buttons, preserving the reference and connected selection.

0.0.6.164 (2026-12-14)
	Group unsupported welding module warnings by part and reason. Add additive ignoreModule blacklist entries and omit cargo, PAW info and drag modifier source modules by default.

0.0.6.163 (2026-12-14)
	Show red, part-specific module functionality warnings before welding; separate red and yellow warning types into bulleted lines and revalidate warnings when exporting.

0.0.6.162 (2026-12-13)
	Limit each weld to one control-surface module, including previously welded modules; block preview and export of invalid selections and reject duplicate control-surface definitions in config edits.

0.0.6.161 (2026-12-13)
	Experimental welded control-surface module retains each original aerodynamic frame and lift/pressure application points while using stock control and force calculations; preserve live axis settings and validate bindings.

0.0.6.160 (2026-12-13)
	Isolate each welded stock control surface by assigning a unique model transform and retaining its own module; resolve live transform names and reject ambiguous bindings.

0.0.6.159 (2026-12-13)
	Preserve live engine propellant names and ratios with loaded propellant definitions during welding, including original config mode.

0.0.6.158 (2026-12-13)
	Fall back to closed solid collision meshes and a bounded convex hull when visual geometry has no measurable shell; label estimates and report topology diagnostics.

0.0.6.157 (2026-12-13)
	Retry unmeasurable visual meshes with micrometre seam quantization and duplicate triangle removal; log volume failure details.

0.0.6.156 (2026-12-13)
	Measure PAW volume on a single managed worker without a machine-speed-dependent deadline; retain complexity limits and discard invalidated snapshots.

0.0.6.155 (2026-12-13)
	Bound PAW volume measurement work, cache unchanged stock readings per window opening, skip unused ring collider synchronization, and expose a profiler sample for volume measurement.

0.0.6.154 (2026-12-11)
	Use dedicated top-level PARTSCULPTORWHITEBLACKLIST nodes instead of named MODULE nodes; update configuration examples and documentation.

0.0.6.153 (2026-12-11)
	Load additive per-part feature restrictions from top-level PartSculptorWhiteBlacklist MODULE nodes across GameData.

0.0.6.152 (2026-12-11)
	Show animated solar panels even when blocked, explain the static conversion requirement, and recover animation names from matching loaded configs when the live field is empty.

0.0.6.151 (2026-12-11)
	Add optional fixed-pose welding of fully extended animated stock solar panels, with independent power generation and no deployment or tracking.

0.0.6.150 (2026-12-11)
	Recover missing fixed solar raycast references using a unique active source-local suncatcher (including ReStock models); preserve independent MU aliases.

0.0.6.149 (2026-12-11)
	Recover fixed non-tracking solar raycast references from the live controller/model with unique empty MU aliases when the active name is missing or duplicated. Log unresolved bindings; never export inactive variant geometry.

0.0.6.148 (2026-12-11)
	Allow non-tracking stock solar panels in welds, preserving independent controllers and remapping model transforms and usable deployment animation clips. Keep tracking panels excluded.

0.0.6.147 (2026-12-11)
	Remove IVA independently of crew capacity, category and interaction colliders in selective part export.

0.0.6.146 (2026-12-11)
	Persist parent-local surface attachment contacts on editor save and restore them during bounded editor reload/revert recovery. Preserve intentional offsets; older craft need a correctly positioned resave.

0.0.6.145 (2026-12-11)
	Add editor recovery and saved stack-gap diagnostics, including skipped and aligned connections, to investigate revert spacing. No attachment behavior changes.

0.0.6.144 (2026-12-11)
	Recheck actual stack-node gaps during bounded editor reload/revert recovery even when local node coordinates are unchanged. Preserve saved offsets and stop on mouse editing or topology changes.

0.0.6.143 (2026-12-11)
	Add a saved option to place the three editor tool buttons below the stock tools; force the second row when KSPShipyard is installed.

0.0.6.142 (2026-12-11)
	Merge the All Controls preset controls into the top of the Scaling section, above manual XYZ scaling.

0.0.6.141 (2026-12-11)
	Clarify the engine plate, decoupler and separator removal option and its disconnected-branch behavior; wrap the longer option label.

0.0.6.140 (2026-12-11)
	Allow engine plates and decouplers to be included as nonfunctional structural geometry or removed by explicit choice. Preserve solid colliders and attachment nodes, omit their functional modules, and retain the config validation against separation and dynamic-node controllers.

0.0.6.139 (2026-12-11)
	Require a compound-part choice for struts and fuel lines: freeze their visible live model without compound controllers or colliders, or omit them entirely from the weld, including mass and cost. Removed parts appear in the exclusion confirmation.

0.0.6.138 (2026-12-11)
	Recover editor-hidden hatch ladder triggers from matching authored prefab colliders, preserve their live transform chains, restore active ladder trigger layers in flight, and log exported/loaded ladder counts. Inactive visual variants and static snapshots remain excluded.

0.0.6.137 (2026-12-10)
	Skip the weld omission confirmation if no connected parts are excluded. Functional welds can retain the largest stock inventory or combine all inventory slots and volume limits into one empty inventory; static snapshots still omit inventories.

0.0.6.136 (2026-12-10)
	Require confirmation before welding, listing all omitted connected parts and reasons, including hidden solar panels and Conformal Decals. Cancel preserves the selection; changed exclusions require a fresh review.

0.0.6.135 (2026-12-10)
	Hide solar panels and Conformal Decals from the weld candidate list and reject them as reference or source parts, including static snapshots.

0.0.6.134 (2026-12-10)
	Skip ConformalDecals/SelectionGlow selection overlays in MU exports and welds. Preserve non-overlay material/submesh correspondence, including extra selection-only material passes; retain shader validation for all other materials.

0.0.6.133 (2026-12-10)
	Exclude parts containing ModuleDecouple from all welding, including static snapshots. Reject decouplers in original configs, edited previews, final exports and experimental insertion of older exports.

0.0.6.132 (2026-12-10)
	Prevent unsafe functional welds containing ModuleDeployablePart controllers (including solar panels, deployable antennas and radiators, and installed subclasses). The static MU lacks their deployment/tracking contract, which can cause ModuleDeployablePart.AssumeDragCubePosition to throw during stock drag cube generation. Block preview/export, manual config re-addition and experimental insertion of older exports. Explicit static snapshots remain available; keep working deployables separate and remove affected older exports from GameData before restart.

0.0.6.131 (2026-12-10)
	For welded ModuleLight controllers missing their original dimming animation, explicitly bind an independent emissive lens fallback to the actual lamp output. Preserve stock switching, resource use and blinking. Scope the fallback to an unambiguous source lens without a separate color controller; log light type, range, direction, color and culling mask.

0.0.6.130 (2026-12-10)
	Scope each ModuleColorChanger to explicit original renderer names, combining scopes for identical retained controllers and isolating material instances. Preserve live light castLight and local colorChanger bindings, recover cached authored brightness, and log settled light switch state. Keep stack-node physics fix. Re-weld affected light assemblies.

0.0.6.129 (2026-12-10)
	Fix welded stack node IDs: KSP truncates IDs at underscores, causing duplicate loaded node names and a Part.CheckBodyLiftAttachment startup exception before rigidbody creation. Generate unique alphanumeric IDs and remap references through the shared node plan. Reject invalid or duplicate stack node IDs in edited previews. Re-weld older parts and recreate affected craft attachments.

0.0.6.128 (2026-12-10)
	Allow ModuleLight welds with stale or missing animation clips (including domeLight1/LightAnimation). Clear the missing animation name and disable animation dimming; fall back to stock automatic dimming when replacing animation dimming. Retain real light components and controllers, preserve valid animation clips, and keep strict ModuleAnimateGeneric validation. Log fallback decisions.

0.0.6.127 (2026-12-10)
	Generate a full-physics welded PART (PhysicsSignificance = 0), rather than inheriting physicsless flags from constituent parts. Canonicalize edited configs. Add unconditional bounded weld physics diagnostics covering source colliders and packed/unpacked flight startup; keep legitimate colliders intact. GlowStrip and ModuleLight launch instability still requires in-game confirmation. Export native Light components, use live registered ModuleLight animation names with collision-safe suffixes, remap light and renderer references, sample supported light and emissive curves, and validate loaded bindings.

0.0.6.126 (2026-12-10)
	Omit GlowStripX from new welded parts before module-index planning; warn that the strip is a visual snapshot without interactive GlowStrips controls, and reject manual re-addition in preview or final export. Preserve ordinary light modules, texture export and original source parts.

0.0.6.125 (2026-12-10)
	Number duplicate animation PAW and action group labels using the exported clip suffix. Resolve texture asset aliases by database identity; snapshot otherwise unidentifiable welded color/emissive Texture2D objects as RGBA PNG, including unreadable GPU textures. Keep verified original-file copying and strict normal-map handling.

0.0.6.124 (2026-12-10)
	Retain independent ModuleAnimateGeneric controllers when welding; number every duplicate live animation name with _1, _2, etc., reserving existing names. Keep MU clip names and module bindings identical and remap each cargo bay to its own controller.

0.0.6.123 (2026-12-10)
	Preserve registered animation state names unless independent welded clips collide; use one final name for MU clips and ModuleAnimateGeneric, canonicalize duplicate animationName fields, and verify exact loaded animation states before experimental part compilation and after normal part initialization.

0.0.6.122 (2026-12-10)
	Resolve welded animation bindings through the live ModuleAnimateGeneric controller and registered animation states, including renamed clips and root-level Animation components; log configured/live names and candidate clips without exporting inactive variant geometry.

0.0.6.121 (2026-12-10)
	Experimentally export sampled rigid transform animations for ModuleAnimateGeneric; consolidate compatible controllers, assign unique animation names/layers, and retain individual linked ModuleCargoBay shielding regions with remapped deployment indices, lookup centers and surviving node IDs. Preserve eligible active animated solid colliders; block invalid bindings and unsupported animation types. Refresh version-file modification dates whenever bumping the version.

0.0.6.120
	Allow developers to skip the first-use welding acknowledgment while GameData/PartSculptor/debug.txt exists. The marker is checked on demand; ordinary acknowledgment remains session-only and per-weld warnings still apply.

0.0.6.119
	Automatically retain the reference part hatch (prefer the stock primary airlock); show the other-part hatch list only if the reference has no hatch. Separate a fixed-size checkbox from a background-free wrapping label to avoid distorted toggle textures. Apply the same priority during preview and export.

0.0.6.118
	Require a single hatch selection for functional welds containing multiple eligible airlocks. Identify each source by vessel row and hatch path, revalidate the choice before export, omit unselected airlock tags/colliders, retain ladders, and verify that only the chosen hatch was written.

0.0.6.117
	Route new welds into ExportedPart/VAB or ExportedPart/SPH according to the current editor. Update MODEL URLs, previews, runtime registration and weld management; keep legacy exports and globally unique part names.

0.0.6.116
	Recover owned EVA trigger colliders outside the active model subtree, including an explicitly selected inactive primary hatch when no active hatch exists. Preserve live transform chains without exporting inactive visual meshes. Check and repair the stock Part.airlock reference after startup and log source, loaded and flight hatch state.

0.0.6.115
	Preserve functional welded Airlock and Ladder triggers with their canonical tags and KSP Part Triggers layer 21. Recover editor-disabled triggers only with an enabled matching prefab trigger; preserve active-only geometry, omit EVA triggers in static welds, and log [weld-eva] export decisions.

0.0.6.114
	Stamp the Welded module with version from the running DLL AssemblyVersion in previews and final exports; keep the existing PART-level modVersion and correct stale or duplicate module version values.

0.0.6.113
	Block functional welds containing stock/RealChute parachutes until deployment animation and canopy export is supported. Validate final config and preview edits; retain explicit static snapshots and normal parachutes. Log actual ModuleParachute.OnStart IL, model bindings and null fields on existing welds without suppressing exceptions.

0.0.6.112
	Initialize temporary welded subassemblies through stock craft loading rather than serializing an inactive prefab clone. Preserve default resources, restore ship globals, clean up temporary objects, and report the failed subassembly phase. Protect both force_activate overloads for welded engines and stock/RealChute parachutes, including early config-based detection.

0.0.6.111
	Index live-loaded welded parts in Janitor's Closet using its existing scanner and current config references; preserve user filters and refresh on editor return. Add an experimental subassembly destination: export a hidden registered PART, insert it, save a one-part stock subassembly in the current save, and refresh the subassembly list.

0.0.6.110
	Extend the staging-only force_activate guard to welded stock parachutes and RealChute modules. Recheck the Welder category registration and refresh the catalog after editor startup settles; restore missing live weld search tags and log actual visible icons and rejecting filters to diagnose runtime insertion after revert.

0.0.6.109
	Keep experimentally inserted welded part and icon prefabs alive across scene changes, retain successful registrations in memory, restore missing registrations and refresh the catalog when returning to the editor. Log part availability and R&D status without unlocking research.

0.0.6.108
	Require proportional scaling for stock ModuleWheel and KSPWheel modules/components, including KSPWheelCollider. Lock PAW and controls, override Ctrl, reject nonproportional presets and child scaling, and preserve ratios at safety limits.

0.0.6.107
	After successful experimental insertion, tell the user to select the part from the Welder category or search for "weld".

0.0.6.106
	Stamp every welded PART config with modVersion from the running PartSculptor assembly; replace stale or manually edited values in previews and exports.

0.0.6.105
	Show bug-report instructions on experimental welded-part insertion errors (including catalog refresh failures), requesting the zipped export folder and Player.log. Preserve error details and restart fallback.
	Include Changelog.md and Version.md in the source and installed mod, and copy both during release packaging and deployment.

0.0.6.104
	Make experimental welded-part insertion a texture-first database operation: register all exported textures under their model-relative URLs, validate texture and normal-map lookups before MU loading, then register the PART config. Keep published assets alive on failure if lookups may have cached them; restart is the fallback.

0.0.6.103
	Add an experimental Insert part button after welding: register only the new exported textures, MU and PART config, compile it into the live editor catalog, refresh the Welder filter, and retain restart as the fallback. No full ModuleManager pass is performed.

0.0.6.102
	Require scrolling to the bottom of the experimental-welding notice before enabling acknowledgment when text overflows; fitting text can be acknowledged immediately.

0.0.6.101
	Reduce the experimental-welding notice body font to twice the base label size (minimum 32).

0.0.6.100
	Increase the experimental-welding notice body font fourfold; give its acknowledgment a full-width clickable row above the centered OK button.

0.0.6.99
	Show a centered modal experimental-welding notice on the first Weld parts attempt. Require acknowledgment before continuing; keep it in memory only until KSP exits, and localize the notice and controls.

0.0.6.98
	Omit all ModulePartInfo definitions from welded parts, including conditional modules and edited previews; exclude them from weld warnings and module-index planning. Ordinary exports are unchanged.

0.0.6.97
	Restrict Part.force_activate(bool) on welded engine parts throughout flight to calls within StageManager.ActivateStage. Track staging scope with Harmony prefix/finalizer and exact stack fallback; log and discard all other activation requests.

0.0.6.96
	Guard Part.force_activate(bool) against NE_Science.Lab.OnStart on unstarted welded engine parts. Keep normal staging and other activation calls unchanged; do not replay the blocked startup request. Retain Kemini modules; science functionality requires flight testing.

0.0.6.95
	Install an optional HarmonyKSP hook at ModuleEngines.Activate to repair null event caches on the actual welded engine instance, correlate instance IDs, and log activation exceptions without suppressing them. Existing exports can be tested without re-welding.

0.0.6.94
	Bind missing stock engine Activate/Shutdown event caches in flight OnLoad on welded parts, before possible early activation. Preserve existing event objects, staging and stock engine initialization; log binding results.

0.0.6.93
	Diagnose welded engine activation failures with read-only startup field and Activate IL-offset logging. Validate explicitly named thrust transforms; disable stale ModuleLiftingSurface attachment restrictions; retain distinct ModuleColorChanger definitions.

0.0.6.92
	Warn that original-config welding still uses loaded meshes, which may differ from the original config when mods such as ReStock replace models.

0.0.6.91
	Merge compatible resource-only ModuleB9PartSwitch definitions when welding: sum live baseVolume and additive subtype fields, preserve the common selected subtype, avoid baking merged B9 mass/cost twice, and reject overlapping incompatible switches or ambiguous parent links.

0.0.6.90
	Convert legacy ModuleEngines to ModuleEnginesFX in retained weld configs; convert engine sound/particle groups into EFFECTS with per-source MU emitter transforms, preserving existing engine consolidation, thrust and heat totals.

0.0.6.89
	Disable incompatible engine rows as soon as an engine is selected for welding. Select all/branch respect the same engine identity and connectivity rules; removing the last selected engine unlocks other types.

0.0.6.88
	Sum heatProduction when consolidating identical engines. Reject mixed engine types/configurations/live propulsion values in weld preview and export, including static snapshots; non-engine parts remain allowed.

0.0.6.87
	Correct double scaling of baked skinned meshes during welding (ReStock Vector DeformingPipes and Boot). Compare live and predicted world bounds, remove already-baked hierarchy scaling without changing source objects, preserve normals/tangents and log [weld-skin] decisions.

0.0.6.86
	Add read-only welded geometry diagnostics: source inventory (including skipped variants), exported mesh bounds, and loaded prefab/editor geometry and patched MODEL configuration. Keep the live-only exporter unchanged while investigating oversized or duplicate geometry.

0.0.6.85
	Remove variant-definition visibility and material overrides; weld only live active GameObjects with enabled renderers, and log actual exported geometry. Preserve engine EFFECTS and source wrapper naming.

0.0.6.84
	Capture selected stock variants and B9 subtypes per live source instance; use consistent variant visibility for mesh/collider/engine transform export, snapshot selected materials separately, and log selected variants and exported textures.

0.0.6.83
	Name welded model wrappers with the source part name and index; bake active visual variants and renderer texture overrides; preserve EFFECTS stanzas with collision-safe effect and transform bindings.

0.0.6.82
	Clear invalid body-lift attachment references in welded configs (including edited previews), disable the associated attachment-only lift restriction, normalize surviving node IDs, and log early welded marker startup.

0.0.6.81
	Leave untouched baked welded parts passive during flight startup; add bounded, debug-gated welded flight physics and collider diagnostics.

0.0.6.80
	Prefix the initial welded part title with Welded, while retaining manual title editing.

0.0.6.79
	Remap welded attachment-node references, write per-part title/description localization files, always use the morphed organizer subcategory, and fix the weld disclaimer typo.

0.0.6.78
	Count all retained MODULE definitions when remapping welded thrustProviderModuleIndex values; resolve source indices against the complete source module list and recalculate after all module merges.

0.0.6.77
	Remap welded thrustProviderModuleIndex values to zero-based retained engine order, including duplicate and multi-mode engines.

0.0.6.76
	Consolidate identical FXModuleAnimateThrottle definitions and merge ModuleAlternator output rates by resource and condition when welding.

0.0.6.75
	Merge command, SAS, reaction wheel, science container, duplicate transmitter, lifting surface, color changer and flag modules when welding; partition colliding thrust and gimbal transform names by engine configuration.

0.0.6.74
	Consolidate identical module definitions across repeated copies of the same engine part, sum configured engine thrust, preserve distinct engine modes and report duplicate removals.

0.0.6.73
	Set the generated welded part author to PartSculptorWelder instead of inheriting the source part author.

0.0.6.72
	Open the selected part controls from Vessel Inspector; preserve welded ModuleJettison definitions as disabled comments and report them.

0.0.6.71
	Always omit ModuleCargoPart and ModuleInventoryPart from exported and welded configs, including edited previews.

0.0.6.70
	Add a required editable welded-part title, independent of the internal name; preserve titles containing CFG syntax.

0.0.6.69
	Highlight invalid weld names in red; manage and delete verified welded exports; center the amber restart message and add confirmed restart; append the GURU tools disclaimer to welded descriptions.

0.0.6.68
	Omit patch-added live-only module diagnostics and live instance counts from original-config weld reports; preserve patched-mode diagnostics and original comments.

0.0.6.67
	Use original disk config snapshots explicitly; invalidate stale previews on source changes, preserve original scalar values in single-part export, and clarify weld config diagnostics.

0.0.6.66
	Omit generated comments about omitted live module instances from weld reports.

0.0.6.65
	Default welding to original config files before ModuleManager patches.

0.0.6.64
	Choose original or ModuleManager-patched weld configs; preserve original source comments in the weld report.

0.0.6.63
	Add welded source-part provenance and functional module warnings as comments in preview and exported configs.

0.0.6.62
	Add weld and welded search tags to exported and welded part configs, preserving existing tags.

0.0.6.61
	Register the Welded category earlier with an editor readiness fallback and diagnostics; mark welded exports with the Welded module.

0.0.6.60
	Keep Weld parts visible in the editor PAW even when other PartSculptor controls are hidden.

0.0.6.59
	Add 10 pixels of spacing after the scaling controls.

0.0.6.58
	Allow the DepthMask shader (case-insensitive) for exported and welded models while preserving its original name.

0.0.6.57
	Place scaling Apply on the Lock proportions row; move Face Tilt readout to the left half of its row.

0.0.6.56
	Rename scaling Set to Apply and right-align on a separate row; hide other PartSculptor PAW controls by default.

0.0.6.55
	Restore guarded piston midpoint correction only after a constrained parent joint exists; preserve passive stock servo initialization and flight diagnostics.

0.0.6.54
	Preserve stock runtime mass/cost on untouched flight parts; bypass startup geometry writes for untouched standalone servos and log base and moving rigidbody masses.

0.0.6.53
	Revert live piston anchor correction after base penetration report; log fixed base attachment gap and pose, including unscaled piston controls.

0.0.6.52
	Correct the recognizable double-scaled stock piston flight joint center without changing travel limits; retain diagnostics.

0.0.6.51
	Revert unsuccessful native flight travel-unit experiment; add bounded automatic piston flight joint and moving-body diagnostics.

0.0.6.50
	Separate stock piston editor travel units from flight startup units to avoid suspected double scaling; log travel conversions and limits.

0.0.6.49
	Synchronize pending proportion-locked scale fields; disable Set without valid changes; scale stock piston travel limits and saved target distances by local longitudinal scale.

0.0.6.48
	Add minus/plus scale controls for X/Y/Z with 0.05 increments and narrower entry fields; retain staged Set validation.

0.0.6.47
	Replace VABOrganizerCategories.cfg with updated supplied configuration.

0.0.6.46
	Move VABOrganizer.cfg into Patches and add supplied VABOrganizerCategories.cfg.

0.0.6.45
	Exclude generated B9 fuel switch modules when CryoTanks is installed; preserve fallback switchers and normal resources in saved configs and live compilation.

0.0.6.44
	Add persistent independent export and weld name prefixes. Show only the export result and Close after successful welding.

0.0.6.43
	Classify exported, generated and welded parts with VABOrganizerHelper; use morphed as fallback and refresh edited export configs.

0.0.6.42
	Add optional VABOrganizer subcategory definition and landers assignment to generated, morphed and welded part configs.

0.0.6.41
	Make weld warnings and static-snapshot labels reflect actual selected functional modules, IVA and crew capacity; omit irrelevant IVA warnings. Preserve cached selection analysis and revalidate warning categories before preview/export.

0.0.6.40
	Add Revert to stock to PAW and All Controls. Restore PartSculptor scaling, face morphs and procedural topology in one undo checkpoint, including symmetry; retain native variants and fuel setup.

0.0.6.39
	Start procedural generator with resource output disabled; Add Resources enables all four output formats. Show priority and B9-specific guidance only for selected switchers.

0.0.6.38
	Place the four generated fuel configuration toggles on one row, shorten the Normal resources label, and enable all formats by default.

0.0.6.37
	Integrate FuelSwitchConfigurator 0.1.2.18 controls and tank ratio application into procedural generator; independent switcher choices, named setups, capacity in resource units, volume clamps, and separate EngineRatioScanner project. No existing-part import or patch replacement functionality.

0.0.6.36
	Distribute Actions buttons evenly with flexible space at both ends and between each pair.

0.0.6.35
	Center the face tilt readout in the middle third of the Morphing row; place all four preset shortcuts on one row and arrange Actions as four pairs of equally sized buttons.

0.0.6.34
	Align Lock X/Z and both total face tilt readouts on one row; narrow the Bottom/Top selector and place a full-height Apply face tilt button beside the three numeric tilt input rows.

0.0.6.33
	Pin calculated values above the All Controls scroll view; box Scaling, Attachment options, Morphing, Presets and Actions. Combine XYZ scale inputs and one Set button, respecting existing locks and limits; show both total face tilt angles on one line.

0.0.6.32
	Bake enabled skinned meshes in their current pose during welded part export. Serialize static geometry with existing materials and transforms; release temporary meshes. Preserve collider requirements, welding exclusions and single-part export behavior.

0.0.6.31
	Match live export colliders against solid prefab components by transform path and component ordinal. Recover disabled native body shapes only when no active solid exists, keep interaction volumes non-solid, preserve morph proxies/ring sections, and log per-collider export decisions. Report missing visible geometry separately from missing solid colliders.

0.0.6.30
	Cache welding eligibility, row labels, selection adjacency and warnings. Refresh on coalesced editor changes or a one-second fallback, and prune only on selection changes or cache refresh. Keep live preview/export validation.

0.0.6.29
	Stop adding ExcludePartSculptor and the legacy baked-export opt-out flag to morphed and welded exports; allow unmarked configs in preview and retain manual opt-outs and compatibility with existing exports.

0.0.6.28
	Include ModulePartSculptor directly in newly generated parts before live compilation and persist it in the backing cfg. Keep baked morph/weld export opt-outs and procedural welding restrictions.

0.0.6.27
	Remove the Output path label from the procedural generator window; retain generated part storage and other exporters.

0.0.6.26
	Block welding of procedural parts, Infernal Robotics and stock robotics parts, including the reference part and static snapshots. Excluded joints break the connected selection; show reasons and validate again before preview or export.

0.0.6.25
	Redesign generated tank setups with a searchable multi-select resource picker, editable volume/fill rows, stock-only output and portable conditional configs for any or all three fuel switchers, including uninstalled switchers. Resolve mutually exclusive switcher conditions for immediate editor placement.

0.0.6.24
	Add optional generated resource tank configurations for B9PartSwitch, Firespitter and InterstellarFuelSwitch with multiple loadouts, installed resource selection, volume/fill percentages and capacity checks. Closed modeled cavities and virtual solid tank envelopes set the storage budget.

0.0.6.23
	Add rectangular-section arcs with independent horizontal/vertical bends, segmented collision geometry and tangent end nodes. Generate one selected triangular or dome door petal per part.

0.0.6.22
	Add optional faceted geodesic hemispheres and a Doors generator category with hinged panels and two/three-petal triangle and dome doors. Persist door movement through a dedicated PartModule; export moving visual meshes and colliders under individual hinge transforms.

0.0.6.21
	Remove the standalone Export part button from the procedural generator; retain config preview and immediate editor instantiation, with a three-button footer and GeneratedParts output label.

0.0.6.20
	Add solid and hollow hemispheres to the procedural generator with adjustable radius, wall thickness, angular/latitude resolution, smooth/faceted shading, and open-bore convex wall sections; size the thumbnail to the expanded shape grid

0.0.6.19
	Add an optional slow wireframe auto-rotation toggle to the procedural generator; retain manual rotation when disabled

0.0.6.18
	Close the Vessel Inspector through its normal close routine whenever the procedural generator is opened in the editor

0.0.6.17
	Allow dragging the procedural generator and its config editor from unused window areas; place the 250-pixel generator button above the current craft header with a horizontal separator

0.0.6.16
	Rename the procedural generator window name field to exportPartName to avoid hiding Unity Object.name (CS0108); no behavior change

0.0.6.15
	Register generated editor directories with the physical DirectoryInfo constructor, reuse scanned file/config entries, and report actual directory identity when validation fails

0.0.6.14
	Fix generated editor part registration by resolving the physical GameData directory instead of creating directories on the virtual database root; validate each directory URL and filesystem path

0.0.6.13
	Fit the shape image to three button rows; separate immediate editor instantiation from explicit export, with persistent generated-part backing files in GeneratedParts

0.0.6.12
	Place a 128x128 shaded shape illustration beside shape controls and move the live wireframe above parameters; optionally export and compile a generated grey structural part for immediate editor placement, retaining restart fallback

0.0.6.11
	Add independent procedural structural part generator with parametric prism/frustum, box and tube/sector geometry, bounded exact convex collision sections, live wireframe and editable config export

0.0.6.10
	Rename Merge parts to Weld parts; combine selected PART config fields, retain reference title and description, use lowest numeric properties and combine live tank capacities and amounts by resource

0.0.6.9
	Restrict merge selection to physically connected parts; retain configured functional modules and a single IVA by default with explicit compatibility warning and optional static-only export

0.0.6.8
	Add connected multi-part static merge export with selectable vessel parts, shared MU assets, transformed external nodes, aggregated resources and dry mass/cost, and editable config preview

0.0.6.7
	Add editable pre-export part.cfg preview with Save, Cancel and Reset to generated; validate saved edits and use exact saved text for atomic export

0.0.6.6
	Use GetPartFilePath to locate the original CFG; hide module and IVA removal controls in original-CFG mode and retain literal original functional modules; keep model export checks

0.0.6.5
	Add optional original on-disk PART config as the export basis; rebuild module review from the selected source, validate unique source identity and preserve live geometry baking

0.0.6.4
	Keep the export dialog on-screen with a scrollable form and fixed Export/Close footer, including long module lists and validation messages

0.0.6.3
	Suggest unique original-name_Morphed export names; review and selectively remove incompatible or optional functional module instances, with explicit model/config/IVA snapshot choices; export to GameData/PartSculptor/Exports

0.0.6.2
	Add empty ExcludePartSculptor opt-out PartModule; exclude marked parts from automatic injection and add the marker to every morphed export, retaining legacy baked-export compatibility

0.0.6.1
	Add editor morphed-part export dialog and native MU v5 static mesh, collider, material and texture export; generate standalone PART config with live nodes, capacities and baked mass/cost; validate unique ASCII names and publish atomically

0.0.5.46
	Rewrite obsolete editor/flight resource PAW and callback regression contracts for the current deferred stock refresh; add a manual acceptance plan; no runtime logic changes

0.0.5.45
	Point Stretch Y handle toward the mouse in projected local Y; anchor the opposite axial end during resizing and cancellation while preserving connected joints

0.0.5.44
	Move surface-attached child subtrees with face morphs, procedural rings and vertex edits using old-to-new visual surface mapping across topology changes; preserve offsets and rotation, including scaling sculpted parts

0.0.5.43
	Use the PG label font for Stretch and Face Morph help, color local axis letters, and share the solid help background and opacity setting across all three gizmos

0.0.5.42
	Honor the PAW Lock X/Z in ordinary axis scaling and Stretch controls; preserve the X/Z ratio and independent Y through career and volume limits

0.0.5.41
	Color procedural ring help axis letters to match their handles; preserve sentence breaks and wrapping

0.0.5.40
	Display each sentence of the procedural ring help text on its own line

0.0.5.39
	Use the shared KSP_Log Info and Warning methods for ScaleDebug and settings diagnostics, as requested

0.0.5.38
	Restore complete saved procedural geometry in flight, retry incomplete or overwritten meshes during bounded startup; recheck early restoration before attachment joints
	Use part-relative hierarchy matrices for ring/vertex mesh and collision calculations to avoid world-coordinate precision loss; rebind owned visual meshes if stock replaces them
	Write enabled diagnostic logging directly to Unity/KSP.log and log effective settings and failed flight restoration regardless of diagnostic level; avoid querying stock collider cache during early flight

0.0.5.37
	Restore supported static-part scale and sculpted colliders before flight initialization finishes; synchronize physics bounds and keep attachment/resource initialization separate
	Log launch collider bounds and altitude before/after early restoration and during bounded flight startup diagnostics

0.0.5.36
	Allow procedural rings at exact 0% and 100% height; endpoint profiles resize and tilt the actual caps, update axial attach nodes and volume, and do not introduce zero-height collision bands

0.0.5.35
	Keep neutral ring insertion and movement independent of collider subdivision; rebuild collision sections when the ring profile actually changes
	Retry thin end-band hulls in normalized coordinates before sampling; log detailed ring commit failures

0.0.5.34
	Put each additional procedural ring collider on its own child GameObject; synchronize layer, tag and collision state; clean up generated objects on copy/reset
	Synchronize physics transforms and log section bounds and stock collider enumeration; avoid premature convex-hull simplification

0.0.5.33
	Build separate closed convex collision sections between procedural rings; validate each section before commit and rebuild private colliders on reload, copy and reset
	Apply the convex triangle budget per cooked section instead of the full raw subdivided body mesh

0.0.5.32
	Shift-drag any procedural ring perimeter handle to resize the entire ring proportionally, preserving aspect ratio and tilt

0.0.5.31
	Show procedural ring errors in bold bright red with word wrapping

0.0.5.30
	Recognize native model-body mesh colliders temporarily marked as triggers; exclude interaction and surface-attach helpers from individual vertex physics

0.0.5.29
	Restore saved downstream servo child placement before flight attachment joint creation; preserve root-relative position and log pre/post-start alignment

0.0.5.28
	Recover downstream stock servo joins after loading resized robotic chains, including unscaled rotors; refresh both ends before saving and before flight joint creation

0.0.5.27
	Restore resized stock piston model scale before flight joint creation and resolve moving nodes from stock-owned detached servo transforms; retain editor behavior

0.0.5.26
	Show all procedural rings and allow direct selection/dragging of any ring handle
	Keep moving servo anchors native; resolve piston node positions from the posed model and repair late stock writes without relative rescaling

0.0.5.25
	Fix robotic surface-node guard scope; restore original B9 baseline condition

0.0.5.24
	Restore stock robotic attach nodes from their scaled moving transform and immutable prefab geometry; avoid adopting servo poses as unscaled baselines

0.0.5.23
	Persist and restore selected scale preset and repeat command; recover matching absolute presets from older craft without rescaling

0.0.5.22
	Move PartVolumeCore and PartVolumeResult into existing FaceMorphCore.cs to avoid missing new source-file references

0.0.5.21
	Add read-only Part volume PAW field in editor and flight, measured from live visual mesh shells rather than collider hulls or resource multipliers
	Subtract modeled hollow interiors, identify open/non-manifold geometry and refresh visible PAWs after geometry changes

0.0.5.20
	Exclude EVA Kerbals, planted flags and standalone flag panels from the ModuleManager patch and ModulePartSculptor runtime initialization
	Return zero mass and cost adjustments for excluded parts

0.0.5.19
	Use Settings.screenMessageTime for all screen messages

0.0.5.18
	Put the influence radius label, slider and compact numeric entry on one row
	Add visible hover tooltips for PG mode, mirror, soft-selection and collision fallback toggles

0.0.5.17
	Limit soft-selection radius entry and slider to three decimal places
	Allow dragging Settings from anywhere not occupied by interactive controls
	Add immediate vertex collision fallback toggle below the radius controls

0.0.5.16
	Added a Settings window toggle for experimental vertex collision fallback, with immediate Apply/Save and Cancel rollback

0.0.5.15
	Added synchronized soft-selection radius slider and numeric entry
	Added optional X/Y/Z within-part mirrored vertex insertion, movement, radius editing and deletion

0.0.5.14
	Move ProceduralConvexHull into FaceMorphSupport.cs to avoid missing source-file compilation errors

0.0.5.13
	Search nearest usable native collider first, then compatible active B9 collision surfaces
	Add opt-in visual-derived convex collision fallback, with volume and cleanup
	Log collider paths, activation, eligibility and rejection reasons

0.0.5.12
	Fix individual vertex edits rejected by raw convex collider subdivision limits or inconsistent collider winding
	Build bounded convex collision hulls and calculate their enclosed volume
	Show and log the exact vertex edit rejection or unexpected drag cancellation

0.0.5.11
	Added Ctrl-click multiple vertex selection and shared centroid movement gizmo
	Group drag compensates for inherited and overlapping soft-selection displacement; commits once
	Added select all visible, deselect all, group deletion and group influence radius editing

0.0.5.10
	Doubled selected vertex gizmo length
	Added edge and procedural ring vertex insertion, splitting adjoining triangles and preserving seam attributes
	Delete selected vertices and rebuild topology from native geometry while preserving remaining edits

0.0.5.9
	Added a three-axis drag gizmo to selected PG vertices
	Added per-vertex soft selection with a configurable influence radius and smooth falloff

0.0.5.8
	Individual vertex edits now deform collision meshes and move affected attachment nodes
	Calculated volume, resources, mass and cost reflect the changed collision surface
	Validate collision subdivision and volume limits before committing an edit

0.0.5.7
	Changed PG ring tilt modifier from Shift to Alt
	Added individual surface vertex insertion and yellow draggable handles in a separate PG Vertices mode
	Individual vertex edits are saved, undoable and visual-only; ring collision and volume calculations remain unchanged

0.0.5.6
	Shift-drag side and corner procedural ring handles now tilts the selected ring like face morphing instead of moving the entire ring vertically
	Shift-drag the green center handle still moves the whole procedural ring in Y
	Procedural ring tilt values are now persisted with the craft and applied during procedural geometry deformation

0.0.5.5
	Added vertical ring movement using Shift-drag

0.0.5.4
	Added four yellow corner handles for independent two-axis X/Z procedural ring resizing

0.0.5.3
	Added draggable X, Z and height handles for procedural rings, with preview, snapping and native undo

0.0.5.2
	Fixed static TryGetCareerLimits invocation in procedural geometry

0.0.5.1
	Version change only

0.0.4.149
	Added Procedural Geometry mode via a seventh editor widget; inserts new mesh vertices and editable interior cross-sections
	Saved geometry profiles restore in the editor and flight, with symmetry, undo and collision geometry support

0.0.4.148
	Fixed post-load attachment alignment for stretched B9PartSwitch parts, including late node updates and one-sided stack links

0.0.4.147
	Improved support for B9partSwitch, now supports NODE and MODULE stanza

0.0.4.142
	Improved logging support
	Added logging of all screen messages
	Added wordwrap to the onscreen messages under the widgets

0.0.4.139
	Fixed B9 issue with nodes being lost when switching between different B9PS meshes

0.0.4.137
	Added window containing all controls in the PAW for easier access to all controls.
	Added ability to hide the PAW window and controls when not needed.
	Added ability to specify face tilt in PAW instead of dragging
	Fixed issue with morphing not working correctly when the attached part is a child of another part.
	Fixed issue when moving handle quickly and the morphing would not update correctly.
	Added attached part morphing for parts that have morphing enabled. This allows the attached part to morph along with the parent part.
	Added option to settings to have this morphing option enabled or disabled.
	Added face morphing for attached parts which adjusts the face of the attached part to match the morphed face.
	Improved support for B9partSwitch

0.0.4.134
	Added window containing all controls in the PAW for easier access to all controls.
	Added ability to hide the PAW window and controls when not needed.

0.0.4.133
	Added ability to specify face tilt in PAW instead of dragging

0.0.4.131
	Fixed issue with morphing not working correctly when the attached part is a child of another part.
	Fixed issue when moving handle quickly and the morphing would not update correctly.

0.0.4.130
	Added attached part morphing for parts that have morphing enabled. This allows the attached part to morph along with the parent part.
	Added option to settings to have this morphing option enabled or disabled.

0.0.4.109 
	Added face morphing for attached parts which adjusts the face of the attached part to match the morphed face.

0.0.4.106 
	Improved support for B9partSwitch

0.0.4.101
	Initial release
