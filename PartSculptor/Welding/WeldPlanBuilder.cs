using System;
using System.Collections.Generic;
using System.Linq;

using Exporter = PartSculptor.WeldedPartExporter;
using Window = PartSculptor.WeldedPartExportWindow;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    // Runs on the editor thread. The draft is also used by the existing source audit.
    internal static class WeldPlanBuilder
    {
        internal static WeldPlan Build(WeldSession session)
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            WeldPlan plan = new WeldPlan
            {
                State = WeldPlanState.Building,
                Configs = session.Configs,
                SessionRevision = session.Revision,
                PartName = session.PartName,
                PartTitle = session.PartTitle,
                ExportDirectory = PartExportPaths.WeldExportDirectory,
                SaveAsSubassembly = session.SaveAsSubassembly,
                RemoveFunctionality = session.RemoveFunctionality,
                UseOriginalConfig = session.UseOriginalConfig,
                KeepIVAAndCrew = session.KeepIVAAndCrew,
                OmitInterior = session.OmitInterior,
                FreezeSolarPanels = session.FreezeSolarPanels,
                SumInventories = session.SumInventories,
                IncludeSeparators = session.IncludeSeparators,
                IncludeCompoundParts = session.IncludeCompoundParts,
                StripCrew = session.RemoveFunctionality && !session.KeepIVAAndCrew,
                LogRcs = session.LogRcs,
                ReportSources = session.ReportSources,
                ReportWarnings = session.ReportWarnings,
                ReportComments = session.ReportComments,
                FuelSwitchConfig = session.FuelSwitchConfig,
                Description = session.Description
            };
            plan.IgnoredModules.UnionWith(session.IgnoredModules);
            session.Plan = plan;
            try
            {
                CreatePartEntries(session, plan);
                ResolvePartSelection(session, plan);
                PrepareSources(session, plan);
                CreateModuleEntries(session, plan);
                ApplyModuleExclusions(session, plan);
                ProcessModules(session, plan);
                ProcessTransforms(session, plan);
                ProcessAnimations(session, plan);
                ProcessEffects(session, plan);
                ProcessResources(session, plan);
                ProcessInventory(session, plan);
                UpdateModuleAudit(plan);
                ProcessCrew(session, plan);
                ProcessAttachments(session, plan);
                CalculateTotals(session, plan);
                ValidatePlan(session, plan);

                if (HasPendingDecisions(plan))
                {
                    plan.State = WeldPlanState.PendingDecision;
                }
                else if (plan.HasErrors)
                {
                    plan.State = WeldPlanState.Invalid;
                }
                else
                {
                    GenerateConfiguration(session, plan);
                    ValidateConfiguration(session, plan);
                    plan.State = plan.HasErrors ? WeldPlanState.Invalid : WeldPlanState.Ready;
                }
                if (session.Revision != plan.SessionRevision)
                {
                    plan.State = WeldPlanState.Stale;
                }
            }
            catch (Exception ex)
            {
                plan.State = WeldPlanState.Failed;
                plan.FinalConfigText = null;
                Error(plan, "PLAN001", ex.Message);
                Log.Error(ex.ToString());
            }
            plan.BuildDiagnostics.AddRange(plan.Diagnostics);
            return plan;
        }

        private static void Error(WeldPlan plan, string code, string message, WeldPartPlan part = null)
        {
            plan.AddDiagnostic(new WeldDiagnostic
            {
                Severity = WeldSeverity.Error,
                Code = code,
                Message = message,
                Part = part,
                CanDeselectPart = part != null && part.Selected && !part.IsReferencePart && part.Part != null &&
                    plan.PartLookup.ContainsKey(part.Part)
            });
        }

        // Expected input errors should leave the other independent stages usable.
        private static void Check(WeldPlan plan, string code, Action action)
        {
            try
            {
                action();
            }
            catch (InvalidOperationException ex) { Error(plan, code, ex.Message); }
            catch (ArgumentException ex) { Error(plan, code, ex.Message); }
            catch (FormatException ex) { Error(plan, code, ex.Message); }
        }

        private static bool HasPendingDecisions(WeldPlan plan) =>
            plan.Parts.Any(p => p.Action == WeldPartAction.PendingDecision) ||
            plan.Modules.Any(m => m.Action == WeldModuleAction.PendingDecision);

        private static void CreatePartEntries(WeldSession session, WeldPlan plan)
        {
            // Check membership once. A part can leave the ship before Unity destroys it.
            var editor = EditorLogic.fetch;
            var ship = editor?.ship;
            var vessel = ship == null || ship.parts == null ? null : new HashSet<Part>(ship.parts);
            HashSet<Part> seen = new HashSet<Part>();
            for (int i = 0; i < session.Candidates.Count; i++)
            {
                var part = session.Candidates[i];
                // A true null has no identity. A destroyed Unity object still has a
                // managed identity and can be matched to its session ID without
                // touching the destroyed object's model, modules or partInfo.
                bool missing = ReferenceEquals(part, null);
                bool duplicate = !missing && !seen.Add(part);
                WeldPartPlan entry = new WeldPartPlan { Part = part };
                plan.Parts.Add(entry);
                if (missing || duplicate)
                {
                    // Negative row IDs are reserved for malformed slots. They never
                    // consume a source ID or replace the first occurrence in PartLookup.
                    entry.SourceId = -(i + 1);
                    entry.Action = WeldPartAction.Blocked;
                    entry.Reason = missing ? "Missing candidate at position " + (i + 1) :
                        "Duplicate candidate at position " + (i + 1) + " for source #" + session.RegisterSource(part);
                    Error(plan, missing ? "PLAN004" : "PLAN009", entry.Reason, entry);
                    continue;
                }

                entry.SourceId = session.RegisterSource(part);
                entry.Selected = session.SelectedParts.Contains(part);
                entry.IsReferencePart = ReferenceEquals(part, session.ReferencePart) ||
                    (part != null && part == session.ReferencePart);
                if (entry.IsReferencePart)
                {
                    plan.ReferencePart = entry;
                }

                bool destroyed = part == null;
                if (destroyed || (vessel != null && !vessel.Contains(part)))
                {
                    entry.Action = WeldPartAction.Blocked;
                    entry.Reason = "Source #" + entry.SourceId +
                        (destroyed ? " has been destroyed." : " is no longer on the editor vessel.");
                    Error(plan, destroyed ? "PLAN010" : "PLAN011", entry.Reason, entry);
                    continue;
                }
                plan.PartLookup.Add(part, entry);
            }
            WeldPlanValidator.ValidateDraft(plan);
        }

        internal static WeldSelection ResolveSelection(WeldSession session, IEnumerable<Part> candidates,
            HashSet<Part> eligible = null)
        {
            WeldSelection result = new WeldSelection();
            HashSet<Part> allowed = new HashSet<Part>();
            foreach (var part in candidates)
            {
                if (part == null)
                {
                    continue;
                }

                string reason = eligible == null || !eligible.Contains(part)
                    ? Exporter.WeldExclusionReason(part, session.FreezeSolarPanels) : null;
                if (reason == null && eligible != null && !eligible.Contains(part))
                {
                    reason = "Not connected through eligible parts";
                }

                if (reason == null && !session.SelectedParts.Contains(part))
                {
                    reason = "Not selected";
                }

                if (reason == null && (part.partInfo == null || part.partInfo.partConfig == null))
                {
                    reason = "Selected part has no loaded configuration.";
                }

                if (reason == null && Exporter.HasWeldCompound(part))
                {
                    result.Compounds.Add(part);
                    if (session.IncludeCompoundParts == false)
                    {
                        reason = "Compound part removed by choice";
                    }
                }
                if (reason == null && Exporter.HasWeldSeparator(part))
                {
                    result.Separators.Add(part);
                    if (session.IncludeSeparators == false)
                    {
                        reason = "Engine plate, decoupler or separator removed by choice";
                    }
                }
                if (reason == null)
                {
                    allowed.Add(part);
                }
                else
                {
                    result.Excluded[part] = reason;
                }
            }
            result.Connected = Exporter.ConnectedWeldParts(session.ReferencePart, allowed, true);
            foreach (var part in allowed)
            {
                if (!result.Connected.Contains(part))
                {
                    result.Excluded[part] = "Disconnected from the reference part after exclusions";
                }
            }

            result.NeedCompound = !session.IncludeCompoundParts.HasValue && result.Compounds.Overlaps(result.Connected);
            result.NeedSeparator = !session.IncludeSeparators.HasValue && result.Separators.Overlaps(result.Connected);
            return result;
        }

        private static void ResolvePartSelection(WeldSession session, WeldPlan plan)
        {
            var selection = plan.Selection = ResolveSelection(session, plan.PartLookup.Keys);
            foreach (var entry in plan.Parts)
            {
                if (entry.Action == WeldPartAction.Blocked)
                {
                    continue;
                }

                var part = entry.Part;
                string reason;
                if (selection.Excluded.TryGetValue(part, out reason))
                {
                    entry.Action = WeldPartAction.Exclude;
                    entry.Reason = reason;
                    if (entry.Selected && (part.partInfo == null || part.partInfo.partConfig == null))
                    {
                        entry.Action = WeldPartAction.Blocked;
                        Error(plan, "PLAN005", reason, entry);
                    }
                    continue;
                }
                string pending = selection.PendingReason(part);
                if (pending != null)
                {
                    entry.Action = WeldPartAction.PendingDecision;
                    entry.Reason = pending;
                    continue;
                }
                entry.Action = session.RemoveFunctionality || selection.Compounds.Contains(part) ||
                    selection.Separators.Contains(part) || Exporter.HasWeldVisualOnlyPart(part) ? WeldPartAction.VisualOnly : WeldPartAction.Include;
                plan.IncludedParts.Add(part);
                entry.Reason = session == Window.session ? Window.WeldInclusionLabel(part).Trim() : "";
                bool warnVisual;
                string visual = WeldRules.VisualOnlyReason(part, out warnVisual);
                if (visual != null && entry.Action == WeldPartAction.VisualOnly)
                {
                    entry.Reason = "Appearance only by Rules.cfg: " + visual;
                    plan.AddDiagnostic(new WeldDiagnostic
                    {
                        Severity = warnVisual ? WeldSeverity.Warning : WeldSeverity.Information,
                        Part = entry,
                        Code = "VISUAL001",
                        CanDeselectPart = !entry.IsReferencePart,
                        Message = entry.Reason
                    });
                }
            }
            plan.HasWheels = plan.Parts.Any(p => p.Selected && p.Part != null && Exporter.HasWeldWheel(p.Part, session.Exclusions));
            plan.HasAnimatedSolar = plan.PartLookup.Keys.Any(Exporter.HasAnimatedWeldSolar);
            if (session.SelectedParts.Count != plan.Parts.Count(p => p.Selected))
            {
                Error(plan, "PLAN006", "Selection changed. Reopen Weld parts.");
            }

            if (plan.ReferencePart != null && plan.ReferencePart.Selected && !selection.Connected.Contains(session.ReferencePart))
            {
                Error(plan, "PLAN008", "The reference part cannot be excluded. " + plan.ReferencePart.Reason, plan.ReferencePart);
            }

            if (!plan.HasErrors && selection.Connected.Count < WeldSettings.MinimumParts)
            {
                Error(plan, "PLAN007", "Select at least " + WeldSettings.MinimumParts + " connected parts after exclusions, including the reference.");
            }
        }

        private static List<Part> OrderedParts(WeldPlan plan, bool includePending = false) =>
            plan.Parts.Where(p => p.Included || (includePending && p.Action == WeldPartAction.PendingDecision))
            .OrderByDescending(p => p.IsReferencePart).Select(p => p.Part).ToList();

        private static void PrepareSources(WeldSession session, WeldPlan plan)
        {
            // Pending parts can bridge the reference and other candidates. Capture
            // their inputs for the audit without committing them to export.
            if (plan.ReferencePart == null || (!plan.ReferencePart.Included &&
                plan.ReferencePart.Action != WeldPartAction.PendingDecision))
            {
                return;
            }

            var parts = OrderedParts(plan, includePending: true);
            Check(plan, "SOURCE001", () =>
            {
                var sources = Exporter.PrepareWeld(session.ReferencePart, parts, false,
                    session.RemoveFunctionality, session.UseOriginalConfig, session.FreezeSolarPanels,
                    session.KeepIVAAndCrew, session.KeepSeparators, session.Exclusions, plan);
                foreach (var source in sources)
                {
                    plan.PartLookup[source.Part].Source = source;
                }

                if (plan.HasErrors || HasPendingDecisions(plan))
                {
                    return;
                }

                plan.Sources.AddRange(sources);
            });
        }

        private static void CreateModuleEntries(WeldSession session, WeldPlan plan)
        {
            // Keep excluded and pending rows visible even when preparation was blocked.
            HashSet<Part> effective = new HashSet<Part>(plan.Parts.Where(p => p.Included ||
                p.Action == WeldPartAction.PendingDecision).Select(p => p.Part));
            plan.Audit = Exporter.GetWeldModuleAudit(session.Candidates.Where(p => session.SelectedParts.Contains(p)),
                effective, session.UseOriginalConfig, null, null, session);
        }

        private static void ResolveModuleActions(WeldSession session, WeldPlan plan)
        {
            Dictionary<Part, Dictionary<string, string>> states = new Dictionary<Part, Dictionary<string, string>>();
            Dictionary<Tuple<Part, string>, WeldModuleAction> actions = new Dictionary<Tuple<Part, string>, WeldModuleAction>();
            Exporter.DescribeWeldModules(plan.Sources, OrderedParts(plan), session.RemoveFunctionality,
                session.SumInventories, session.IgnoredModules, session.Exclusions, states,
                (part, key, action) => actions[Tuple.Create(part, key)] = action);
            foreach (var item in plan.Modules.Where(m => m.Action == WeldModuleAction.Undetermined))
            {
                string key = WeldInstanceIgnores.Key(item.ModuleName, item.Occurrence);
                WeldModuleAction action;
                if (actions.TryGetValue(Tuple.Create(item.Owner.Part, key), out action))
                {
                    item.RecommendedAction = action;
                }

                Dictionary<string, string> bySlot;
                string state;
                if (states.TryGetValue(item.Owner.Part, out bySlot) &&
                    bySlot.TryGetValue(key, out state))
                {
                    item.Reason = state;
                }
            }
        }

        private static void Decide(WeldModulePlan item, WeldModuleRule rule, WeldModuleAction action, string reason)
        {
            item.Rule = rule;
            item.Action = item.RecommendedAction = action;
            item.Reason = reason;
            item.UserOverride = rule == WeldModuleRule.Group || rule == WeldModuleRule.Instance;
        }

        private static void ApplyModuleExclusions(WeldSession session, WeldPlan plan)
        {
            foreach (var item in plan.Modules)
            {
                var owner = item.Owner;
                var rule = WeldRules.Find(item.ModuleName);
                if (rule?.Handler != null)
                {
                    item.HandlerName = rule.Handler;
                }
                // First match wins. Never let an override hide a blocked source.
                if (!owner.Included)
                {
                    var action = owner.Action == WeldPartAction.PendingDecision ? WeldModuleAction.PendingDecision :
                        owner.Action == WeldPartAction.Blocked ? WeldModuleAction.Blocked : WeldModuleAction.Remove;
                    Decide(item, WeldModuleRule.Compatibility, action, owner.Reason);
                }
                else if (rule?.Action == WeldModuleAction.Blocked)
                {
                    Decide(item, WeldModuleRule.Compatibility, WeldModuleAction.Blocked,
                        item.ModuleName + " is blocked by Rules.cfg. Deselect its source part.");
                    plan.AddDiagnostic(new WeldDiagnostic
                    {
                        Code = "RULE002",
                        Severity = WeldSeverity.Error,
                        Part = owner,
                        Module = item,
                        ModuleName = item.ModuleName,
                        CanDeselectPart = !owner.IsReferencePart,
                        Message = "Source #" + owner.SourceId + " — " + item.Reason
                    });
                }
                else if (rule?.MandatoryOmission == true)
                {
                    Decide(item, WeldModuleRule.Compatibility, rule.Action,
                        "Mandatory Rules.cfg action: " + rule.Action + ".");
                }
                else if (Exporter.HasWeldCompound(owner.Part) || Exporter.HasWeldVisualOnlyPart(owner.Part))
                {
                    Decide(item, WeldModuleRule.VisualOnly, WeldModuleAction.Bake, "Keep only the part's appearance.");
                }
                else if (session.KeepSeparators && Exporter.StaticWheelModule(item))
                {
                    Decide(item, WeldModuleRule.VisualOnly, WeldModuleAction.Bake, "Keep wheel or landing gear geometry only.");
                }
                else if (session.RemoveFunctionality)
                {
                    Decide(item, WeldModuleRule.RemoveFunctionality, WeldModuleAction.Bake, "Remove functional modules and preserve the current pose.");
                }
                else if (rule?.Action == WeldModuleAction.Ignore)
                {
                    Decide(item, WeldModuleRule.Configuration, WeldModuleAction.Ignore, "Ignored by Rules.cfg.");
                }
                else if (rule?.Action == WeldModuleAction.Remove)
                {
                    Decide(item, WeldModuleRule.Configuration, WeldModuleAction.Remove, "Removed by Rules.cfg.");
                }
                else if (rule?.Action == WeldModuleAction.Bake && (rule.UnconditionalBake ||
                    (item.OriginalConfig != null && Exporter.IsBakedWeldModule(owner.Part, item.OriginalConfig))))
                {
                    Decide(item, WeldModuleRule.Configuration, WeldModuleAction.Bake, "Current appearance baked by Rules.cfg.");
                    item.HandlerName = rule.Handler;
                }
                else if (PartSculptorWhiteBlacklist.IgnoreModule(item.ModuleName) ||
                    (item.OriginalConfig != null && Exporter.IsIgnoredWeldModule(item.OriginalConfig)))
                {
                    Decide(item, WeldModuleRule.Configuration, WeldModuleAction.Ignore, "Excluded by ignoreModule in Rules.cfg.");
                }
                else if (WeldInstanceIgnores.IsTypeIgnored(item.ModuleName, session.IgnoredModules))
                {
                    Decide(item, WeldModuleRule.Group, WeldModuleAction.Ignore, "User excluded this module group.");
                }
                else if (session.Exclusions.Omits(owner.Part, item.InstanceKey))
                {
                    Decide(item, WeldModuleRule.Instance, WeldModuleAction.Ignore, "User excluded this module instance.");
                }
                else if (item.OriginalConfig != null && !WeldRules.IsInventory(item.ModuleName) &&
                    Exporter.IsBakedWeldModule(owner.Part, item.OriginalConfig))
                {
                    Decide(item, WeldModuleRule.Default, WeldModuleAction.Bake, "Preserve the current appearance without a controller.");
                }

                if (owner.Source != null && item.Action == WeldModuleAction.Ignore)
                {
                    owner.Source.ExcludedSlots.Add(item.InstanceKey);
                }
            }
        }

        private static void ProcessModules(WeldSession session, WeldPlan plan)
        {
            if (plan.Modules.Any(m => m.Owner.Included && m.Action == WeldModuleAction.Blocked))
            {
                plan.Sources.Clear();
            }

            if (plan.Sources.Count == 0)
            {
                return;
            }

            Check(plan, "SOURCE003", () => Exporter.CompleteWeldSources(plan.Sources, false,
                session.RemoveFunctionality, session.FreezeSolarPanels));
            RecordLightAnimationOmissions(plan);
            if (plan.HasErrors)
            {
                // Preserve per-part snapshots but keep incomplete mappings out of later stages.
                plan.Sources.Clear();
                return;
            }
            ResolveModuleActions(session, plan);
            foreach (var item in plan.Modules.Where(m => m.Action == WeldModuleAction.Undetermined))
            {
                if (item.Owner.Source.OrphanedDrivers.Contains(item.InstanceKey))
                {
                    item.Reason = "The corresponding RCS controller was excluded.";
                }

                item.Action = item.RecommendedAction != WeldModuleAction.Undetermined
                    ? item.RecommendedAction : WeldModuleAction.Remove;
                item.RecommendedAction = item.Action;
                if (item.Reason == null)
                {
                    item.Reason = item.UnmappedRuntime
                    ? "No matching module in the selected configuration." : "No retained output from this module.";
                }
            }
            foreach (var item in plan.Modules.Where(m => m.ProducesModule || m.Action == WeldModuleAction.Merge))
            {
                var rule = WeldRules.Find(item.ModuleName);
                if (rule == null || item.UserOverride || rule.Action == WeldModuleAction.Bake)
                {
                    continue;
                }

                item.HandlerName = rule.Handler;
                item.Rule = WeldModuleRule.Configuration;
                if (rule.Action == WeldModuleAction.Retain && item.Action == WeldModuleAction.Retain)
                {
                    item.Reason = "Retained by Rules.cfg.";
                }
            }
            Exporter.RecordModuleBindings(plan);
        }

        private static void RecordLightAnimationOmissions(WeldPlan Plan)
        {
            foreach (var module in Plan.Modules)
            {
                var source = module.Owner.Source;
                if (source == null || !source.InstanceModules.TryGetValue(module.InstanceKey, out var node) ||
                    !source.LightAnimationOmissions.TryGetValue(node, out var animation))
                    continue;

                animation.Owner = module.Owner;
                animation.Consumers.Add(module);
                module.Animations.Add(animation);
                Plan.Animations.Add(animation);
            }
        }

        private static void UpdateModuleAudit(WeldPlan plan)
        {
            foreach (var row in plan.Audit.Parts)
            {
                Dictionary<string, WeldModulePlan> modules = plan.PartLookup[row.Part].Modules.ToDictionary(m => m.InstanceKey);
                foreach (var instance in row.Modules)
                {
                    WeldModulePlan match;
                    if (!modules.TryGetValue(WeldInstanceIgnores.Key(instance.Name, instance.Ordinal), out match))
                    {
                        continue;
                    }

                    instance.Decision = match;
                    if (!string.IsNullOrEmpty(match.Reason))
                    {
                        instance.State = match.Reason;
                    }
                }
            }
        }

        private static void ProcessTransforms(WeldSession session, WeldPlan plan)
        {
            for (int i = 0; i < plan.Sources.Count; i++)
            {
                Exporter.BuildWeldTransformMap(plan.Sources[i], i, plan);
            }

            var names = plan.Transforms.Where(t => t.Include).ToLookup(t => t.OutputName, StringComparer.Ordinal);
            var contributors = plan.Modules.Where(m => m.MergeTarget != null).ToLookup(m => m.MergeTarget);
            foreach (var module in plan.Modules.Where(m => m.ProducesModule && m.OutputConfig != null))
            {
                // CopyWeldEngineModule has already applied the writer's transform,
                // RCS and provider remaps to this private output definition.
                HashSet<WeldPartPlan> owners = new HashSet<WeldPartPlan> { module.Owner };
                foreach (var contributor in contributors[module])
                {
                    owners.Add(contributor.Owner);
                }

                foreach (string name in Exporter.WeldModuleTransformTargets(module.OutputConfig).Distinct(StringComparer.Ordinal))
                {
                    var targets = names[name].Where(t => owners.Contains(t.Owner)).ToArray();
                    if (targets.Length == 0)
                    {
                        // Required bindings have stricter checks in the specialized
                        // planners. Optional third-party references remain advisory.
                        plan.AddDiagnostic(new WeldDiagnostic
                        {
                            Severity = WeldSeverity.Advisory,
                            Code = "TRANSFORM001",
                            Advanced = true,
                            Part = module.Owner,
                            Module = module,
                            ModuleName = module.ModuleName,
                            Message = module.ModuleName + " has no active source transform named '" + name + "'.",
                            CanIgnoreModule = true,
                            CanDeselectPart = !module.Owner.IsReferencePart
                        });
                    }
                    foreach (var target in targets)
                    {
                        target.TransformGroup = name;
                        target.Consumers.Add(module);
                        module.Transforms.Add(target);
                    }
                }
            }
        }

        private static void ProcessAnimations(WeldSession session, WeldPlan plan)
        {
            HashSet<ConfigNode> removedDrivers = new HashSet<ConfigNode>();
            foreach (var source in plan.Sources)
            {
                var owner = plan.PartLookup[source.Part];
                if (!owner.Included || owner.Action == WeldPartAction.VisualOnly)
                {
                    source.OwnedAnimationGroups.Clear();
                    continue;
                }
                foreach (var fallback in source.LightAnimationOmissions.Values.Where(a => a.NonAnimationFallback))
                {
                    var controller = fallback.Consumers.FirstOrDefault(m => m.ProducesModule);
                    if (controller == null || !WeldRules.WarnNotice(controller.ModuleName))
                        continue;
                    plan.AddDiagnostic(new WeldDiagnostic
                    {
                        Severity = WeldSeverity.Warning,
                        Code = "LIGHTANIM001",
                        Part = owner,
                        Module = controller,
                        ModuleName = controller.ModuleName,
                        CanDeselectPart = !owner.IsReferencePart,
                        Message = "Source #" + owner.SourceId + " — light animation replaced by non-animation light control: " + fallback.OmissionReason
                    });
                }
                foreach (var group in source.OwnedAnimationGroups.ToArray())
                {
                    WeldAnimationPlan animation = new WeldAnimationPlan
                    {
                        Owner = owner,
                        OriginalName = group.OriginalName,
                        OutputName = group.Name,
                        ConfigField = group.ConfigField,
                        Duration = group.Duration,
                        Wrap = group.Wrap,
                        SourceClip = group.Bindings.Select(b => b.Clip).FirstOrDefault(),
                        Include = true
                    };
                    animation.SourceClips.AddRange(group.Bindings.Select(b => b.Clip).Distinct());
                    WeldModulePlan controller = null;
                    foreach (var item in owner.Modules.Where(m => m.ProducesModule))
                    {
                        ConfigNode node;
                        if (!source.InstanceModules.TryGetValue(item.InstanceKey, out node))
                        {
                            continue;
                        }

                        if (node == group.Module)
                        {
                            controller = item;
                        }
                        else if (!item.Dependencies.Any(d => d.Owner == owner &&
                            source.InstanceModules.TryGetValue(d.InstanceKey, out var provider) && provider == group.Module))
                        {
                            continue;
                        }

                        animation.Consumers.Add(item);
                    }
                    if (controller == null)
                    {
                        Error(plan, "ANIM003", "No retained controller for animation " + group.Name, owner);
                        continue;
                    }
                    foreach (var consumer in animation.Consumers)
                    {
                        consumer.Animations.Add(animation);
                    }

                    plan.Animations.Add(animation);
                    try
                    {
                        // Keep the exact validated keyframes for the model writer.
                        bool inactiveOnly;
                        bool allowInactive = controller.ModuleName == "ModuleAnimateGeneric" &&
                            animation.Consumers.All(c => c == controller) &&
                            !plan.Modules.Any(m => m != controller && m.ProducesModule && m.Dependencies.Contains(controller));
                        var samples = StaticMuWriter.SampleWeldGroup(plan.Sources, group, allowInactive, out inactiveOnly);
                        if (inactiveOnly && samples.Count == 0)
                        {
                            source.OwnedAnimationGroups.Remove(group);
                            animation.Include = false;
                            animation.OmissionReason = "Animation affects only inactive variant geometry.";
                            removedDrivers.Add(group.Module);
                            controller.Action = controller.RecommendedAction = WeldModuleAction.Remove;
                            controller.Reason = "Animation affects only inactive variant geometry.";
                            controller.OutputConfig = null;
                            continue;
                        }
                        // Only omit the optional visual when every binding was empty.
                        // Sampling errors and invalid targets still block the weld.
                        if (samples.Count == 0 && Exporter.IsAnimatedWeldRcs(group.Module))
                        {
                            if (!WeldRules.AllowEmptyRcsAnimation(controller.ModuleName))
                            {
                                throw new InvalidOperationException("RCS animation has no exportable curves; the handler's allowEmptyAnimation option is disabled.");
                            }

                            source.OwnedAnimationGroups.Remove(group);
                            animation.Include = false;
                            animation.OmissionReason = "RCS animation has no exportable curves.";

                            if (Exporter.IsRcsAnimationDriver(controller.ModuleName))
                            {
                                removedDrivers.Add(group.Module);
                                controller.Action = controller.RecommendedAction = WeldModuleAction.Remove;
                                controller.Reason = "RCS animation has no exportable curves.";
                                controller.OutputConfig = null;
                                foreach (var consumer in owner.Modules.Where(m => WeldRules.IsRcs(m.ModuleName)))
                                {
                                    consumer.Dependencies.Remove(controller);
                                }
                            }
                            else
                            {
                                while (controller.OutputConfig.HasValue("animationName"))
                                {
                                    controller.OutputConfig.RemoveValue("animationName");
                                }
                            }
                            if (WeldRules.WarnNotice(controller.ModuleName))
                            {
                                plan.AddDiagnostic(new WeldDiagnostic
                                {
                                    Severity = WeldSeverity.Warning,
                                    Code = "RCSGLOW001",
                                    Part = owner,
                                    Module = controller,
                                    ModuleName = controller.ModuleName,
                                    CanDeselectPart = !owner.IsReferencePart,
                                    Message = "Source #" + owner.SourceId + " — RCS animation '" + group.Name +
                                    "' has no exportable curves. The weld will omit this animation and keep the RCS thrusters."
                                });
                            }

                            continue;
                        }
                        plan.AnimationCurves.Add(group, samples);
                        foreach (var curve in samples)
                        {
                            if (!animation.Targets.Contains(curve.Target))
                            {
                                animation.Targets.Add(curve.Target);
                            }

                            animation.Curves.Add(new WeldCurvePlan
                            {
                                Target = curve.Target,
                                Path = curve.Path,
                                Property = curve.Property,
                                BindingType = curve.BindingType,
                                KeyCount = curve.Times.Length
                            });
                        }
                    }
                    catch (InvalidOperationException ex)
                    {
                        animation.Include = false;
                        animation.OmissionReason = ex.Message;
                        plan.AddDiagnostic(new WeldDiagnostic
                        {
                            Severity = WeldSeverity.Error,
                            Code = "ANIM001",
                            Part = owner,
                            Module = controller,
                            ModuleName = controller.ModuleName,
                            CanIgnoreModule = true,
                            CanDeselectPart = !owner.IsReferencePart,
                            Message = group.Name + " on source #" + owner.SourceId + " — " + ex.Message
                        });
                    }
                }
                Exporter.AddWeldAnimationParents(source, plan);
                RecordFrozenAnimations(session, plan, owner);
            }
            if (removedDrivers.Count > 0)
            {
                Exporter.RemapAfterRcsDriverRemoval(plan, removedDrivers);
            }

            foreach (var animation in plan.Animations.Where(a => a.Include))
            {
                foreach (var curve in animation.Curves)
                {
                    if (curve.Path != curve.Target.OutputPath)
                    {
                        Error(plan, "ANIM002", "Unresolved animation path " + curve.Path, animation.Owner);
                        animation.Include = false;
                        animation.OmissionReason = "Unresolved animation path " + curve.Path;
                        break;
                    }
                }
            }
        }

        private static void RecordFrozenAnimations(WeldSession session, WeldPlan plan, WeldPartPlan owner)
        {
            foreach (var item in owner.Modules)
            {
                // Frozen poses are part of the geometry. They do not emit clips
                // or require a usable animation asset to remain on the part.
                bool solar = session.FreezeSolarPanels && WeldRules.IsSolar(item.ModuleName) &&
                    item.Action == WeldModuleAction.Convert && item.OutputConfig != null;
                if ((!solar && item.Action != WeldModuleAction.Bake) || item.Animations.Count != 0)
                {
                    continue;
                }

                var config = item.PatchedConfig ?? item.OriginalConfig;
                if (config == null)
                {
                    continue;
                }

                List<string> names = Exporter.WeldConfiguredAnimationNames(config).ToList();
                ModuleDeployableSolarPanel panel = item.RuntimeModule as ModuleDeployableSolarPanel;
                if (panel != null && !string.IsNullOrEmpty(panel.animationName))
                {
                    names = new List<string> { panel.animationName };
                }
                else if (WeldRules.IsSolar(item.ModuleName) && names.Count == 0)
                {
                    names.Add(config.GetValue("animationName"));
                }

                foreach (string name in names.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal))
                {
                    var clip = Exporter.FrozenWeldClip(owner.Source, name);
                    WeldAnimationPlan frozen = new WeldAnimationPlan
                    {
                        Owner = owner,
                        OriginalName = name,
                        SourceClip = clip,
                        Include = false,
                        Frozen = true
                    };
                    if (clip != null)
                    {
                        frozen.SourceClips.Add(clip);
                    }

                    frozen.Consumers.Add(item);
                    item.Animations.Add(frozen);
                    plan.Animations.Add(frozen);
                }
            }
        }

        private static void ProcessEffects(WeldSession session, WeldPlan plan)
        {
            if (session.RemoveFunctionality || plan.Sources.Count == 0)
            {
                return;
            }
            // Use the writer's exact sharing and private emitter rules.
            Check(plan, "EFFECT001", () => Exporter.CopyWeldEffects(plan.EffectStanzas, plan.Sources, plan));
            Check(plan, "EFFECT002", () => Exporter.RecordLegacyWeldEffects(plan));
        }

        private static void ProcessResources(WeldSession session, WeldPlan plan)
        {
            Check(plan, "RESOURCE001", () => Exporter.PlanWeldResources(session, plan));
        }

        private static void ProcessInventory(WeldSession session, WeldPlan plan)
        {
            List<WeldModulePlan> entries = plan.Modules.Where(m => WeldRules.IsInventory(m.ModuleName)).ToList();
            // Keep both choices visible even if the whole group is disabled.
            var available = Exporter.WeldInventories(OrderedParts(plan), session.IgnoredInstances).ToArray();
            plan.HasInventory = available.Length > 0;
            plan.LargestInventory = Exporter.InventorySummary(available, false);
            plan.CombinedInventory = Exporter.InventorySummary(available, true);
            if (entries.Count == 0)
            {
                return;
            }

            Check(plan, "INV001", () =>
            {
                ModuleInventoryPart largest = null;
                var inventory = session.RemoveFunctionality || plan.Sources.Count == 0 ? null :
                    Exporter.CreateWeldInventory(OrderedParts(plan), session.SumInventories, session.Exclusions,
                        selected => largest = selected);
                var target = largest == null ? null : entries.FirstOrDefault(m => m.RuntimeModule == largest);
                if (inventory != null && target == null)
                {
                    throw new InvalidOperationException("Cannot identify the retained inventory source.");
                }

                plan.RetainedInventory = target;
                plan.InventoryConfig = inventory;
                foreach (var other in entries)
                {
                    if (other == target)
                    {
                        continue;
                    }

                    if (target != null && session.SumInventories && other.Action == WeldModuleAction.Merge)
                    {
                        other.MergeTarget = target;
                        plan.MergedInventories.Add(other);
                    }
                    else
                    {
                        plan.RemovedInventories.Add(other);
                        if (other.Owner.Included && other.Action == WeldModuleAction.Remove && other.RuntimeModule != null)
                        {
                            other.Reason = "A larger or equally large inventory was retained.";
                        }
                    }
                }
                if (target == null)
                {
                    return;
                }

                target.Action = target.RecommendedAction = WeldModuleAction.Convert;
                target.OutputConfig = inventory;
                target.Reason = session.SumInventories ? "Combined inventory capacities." : "Used the largest available inventory.";
                plan.InventorySlots = WeldPlanValidator.Capacity(inventory, "InventorySlots");
                plan.InventoryVolume = PartExportUtilities.ConfigNumber(inventory, "packedVolumeLimit", 0);
            });
        }

        private static void ProcessCrew(WeldSession session, WeldPlan plan)
        {
            plan.Hatches.AddRange(StaticMuWriter.GetWeldHatches(OrderedParts(plan, includePending: true)));
            plan.ReferenceHatch = StaticMuWriter.ReferenceWeldHatch(session.ReferencePart, plan.Hatches);
            if (plan.Sources.Count == 0)
            {
                return;
            }

            Check(plan, "CREW001", () => Exporter.ResolveWeldCrew(plan.Sources, session.RemoveFunctionality,
                session, out plan.CrewCapacity, out plan.RetainedIVA, plan));
            if (!session.RemoveFunctionality)
            {
                foreach (var seat in plan.Modules.Where(m => m.ProducesModule && m.OutputConfig != null && WeldRules.IsSeat(m.ModuleName)))
                {
                    plan.SeatPivots.AddRange(seat.Transforms.Where(t => t.OutputName == seat.OutputConfig.GetValue("seatPivotName")));
                }
            }

            if (session.RemoveFunctionality && !session.KeepIVAAndCrew)
            {
                return;
            }

            Check(plan, "HATCH001", () =>
            {
                plan.SelectedHatch = StaticMuWriter.ResolveWeldHatch(session.ReferencePart,
                    OrderedParts(plan), false, session.SelectedHatch);
                plan.Ladders.AddRange(StaticMuWriter.WeldLadders(plan.Sources, plan.SelectedHatch));
            });
        }

        private static void ProcessAttachments(WeldSession session, WeldPlan plan)
        {
            foreach (var source in plan.Sources)
            {
                foreach (var node in source.Attachments)
                {
                    node.Owner = plan.PartLookup[source.Part];
                    plan.Attachments.Add(node);
                }
            }

            plan.AttachmentCount = plan.Attachments.Count(n => n.Include);
            if (Exporter.MultipleWeldSurfaces(plan.Sources))
            {
                Error(plan, "NODE001", "A welded part can have only one external surface-attachment node.");
            }
        }

        private static void CalculateTotals(WeldSession session, WeldPlan plan)
        {
            // Prepared mass and cost include baked modifiers. Visual-only
            // parts still contribute their physical mass and dry cost.
            plan.DryMass = plan.Sources.Sum(s => s.Mass);
            plan.DryCost = plan.Sources.Sum(s => s.DryCost);
            Check(plan, "TOTAL001", () =>
            {
                Exporter.WeldResourceTotals(plan.Resources, out plan.ResourceMass, out plan.ResourceCost);
                plan.WetMass = plan.DryMass + plan.ResourceMass;
                plan.TotalCost = Math.Max(0, plan.DryCost + plan.ResourceCost);
            });
        }

        private static void ValidatePlan(WeldSession session, WeldPlan plan)
        {
            WeldPlanValidator.ValidatePlan(session, plan);
        }

        private static void GenerateConfiguration(WeldSession session, WeldPlan plan)
        {
            Check(plan, "CFG001", () =>
            {
                var definition = Exporter.BuildWeldedConfig(plan);
                if (plan.FuelSwitchConfig != null)
                {
                    plan.FuelBasis = Exporter.WeldedTextWithFuel(plan, definition, false);
                    if (plan.RemoveFunctionality || !string.Equals(session.FuelBasis, plan.FuelBasis, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException("Saved welded fuel config is out of date. Reopen Fuel Switch Configurator or remove the saved setup.");
                    }
                }
                string finalText = Exporter.WeldedTextWithFuel(plan, definition, true);
                plan.GeneratedConfigText = finalText;
                if (!session.RemoveFunctionality && session.FuelSwitchConfig == null)
                {
                    plan.FuelBasis = finalText;
                }

                ConfigNode generated = ConfigNode.Parse(finalText);
                plan.GeneratedConfig = (generated == null ? null :
                    generated.name == "PART" ? generated : generated.GetNode("PART")) ?? throw new InvalidOperationException("Missing generated PART config.");

                if (session.EditedConfig != null)
                {
                    if (session.SavedRevision != session.Revision || !string.Equals(finalText, session.EditBaseline, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException("Saved config edits are out of date. Reopen Preview config and reset to generated.");
                    }

                    finalText = Exporter.FinalWeldModuleAuditText(session.EditedConfig, plan);
                    finalText = Exporter.NormalizeWeldPreview(finalText, plan);
                }
                plan.Description = Exporter.FinalWeldDescription(finalText);
                plan.FinalConfigText = finalText;
            });
        }

        // Switchers and manual edits can replace the original live resource list.
        // Use the final static PART values and retain contributor links by resource name.
        private static void ReadFinalTotals(WeldPlan plan, ConfigNode final)
        {
            plan.DryMass = PartExportUtilities.ConfigNumber(final, "mass", double.NaN);
            plan.TotalCost = PartExportUtilities.ConfigNumber(final, "cost", double.NaN);
            plan.CrewCapacity = WeldPlanValidator.Capacity(final, "CrewCapacity");
            var interiors = final.GetNodes("INTERNAL");
            if (interiors.Length > 1)
            {
                throw new InvalidOperationException("A welded part may contain only one INTERNAL.");
            }

            if (plan.RetainedIVA != null && (interiors.Length == 0 ||
                interiors[0].GetValue("name") != plan.RetainedIVA.GetValue("name")))
            {
                plan.IVAOwner?.RemovedInternals.Add(plan.RetainedIVA);

                plan.IVAOwner = null;
            }
            plan.RetainedIVA = interiors.FirstOrDefault();
            var inventories = final.GetNodes("MODULE").Where(m => WeldRules.IsInventory(m.GetValue("name"))).ToArray();
            if (inventories.Length > 1)
            {
                throw new InvalidOperationException("Duplicate welded inventory module.");
            }

            var inventory = inventories.FirstOrDefault();
            if (inventory == null && plan.RetainedInventory != null)
            {
                throw new InvalidOperationException("The retained inventory is missing from the final configuration.");
            }

            plan.InventoryConfig = inventory;
            if (plan.RetainedInventory != null)
            {
                plan.RetainedInventory.OutputConfig = inventory;
            }

            plan.InventorySlots = inventory == null ? 0 : WeldPlanValidator.Capacity(inventory, "InventorySlots");
            plan.InventoryVolume = inventory == null || !inventory.HasValue("packedVolumeLimit") ? 0 : PartExportUtilities.ConfigNumber(inventory, "packedVolumeLimit", double.NaN);
            Exporter.ResolveWeldResources(plan, final);
            Exporter.WeldResourceTotals(plan.Resources, out plan.ResourceMass, out plan.ResourceCost);
            plan.WetMass = plan.DryMass + plan.ResourceMass;
            // Preserve baked dry cost across the nonnegative catalog cost clamp.
            if (plan.TotalCost != PartExportUtilities.ConfigNumber(plan.GeneratedConfig, "cost", double.NaN) ||
                (plan.TotalCost > 0 && !ReferenceEquals(final, plan.GeneratedConfig)))
            {
                plan.DryCost = plan.TotalCost - plan.ResourceCost;
            }

            plan.AttachmentCount = WeldPlanValidator.ValidateAttachments(final);
        }

        private static void ValidateConfiguration(WeldSession session, WeldPlan plan)
        {
            if (plan.HasErrors)
            {
                return;
            }

            if (string.IsNullOrEmpty(plan.FinalConfigText))
            {
                Error(plan, "CFG002", "Missing final PART config.");
                return;
            }
            Check(plan, "CFG003", () =>
            {
                var final = WeldPlanValidator.ValidateConfiguration(session, plan, OrderedParts(plan));
                ReadFinalTotals(plan, final);
                plan.FinalConfig = final;
                plan.ResourceCapacityLiters = FuelSwitchConfigurator.EditorWindow.WeldResourceCapacity(plan.Resources);
                WeldPlanValidator.ValidateTotals(plan);
            });
            if (plan.HasErrors)
            {
                plan.FinalConfigText = null;
            }
        }
    }
}
