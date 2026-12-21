using System;
using System.Collections.Generic;
using System.Globalization;
using Exporter = PartSculptor.WeldedPartExporter;
using System.Linq;

namespace PartSculptor
{
    internal static class WeldPlanValidator
    {
        // Only structural checks are possible before the exporter resolves actions.
        internal static void ValidateDraft(WeldPlan plan)
        {
            if (plan.ReferencePart == null || !plan.ReferencePart.Selected)
            {
                plan.AddDiagnostic(new WeldDiagnostic
                {
                    Severity = WeldSeverity.Error,
                    Code = "PLAN002",
                    Part = plan.ReferencePart,
                    Message = "Select a reference part from the candidates."
                });
            }

            if (plan.PartLookup.Values.Count(p => p.Selected) < WeldSettings.MinimumParts)
            {
                plan.AddDiagnostic(new WeldDiagnostic
                {
                    Severity = WeldSeverity.Error,
                    Code = "PLAN003",
                    Message = "Select at least " + WeldSettings.MinimumParts + " parts."
                });
            }
        }

        private static void Error(WeldPlan plan, string code, string message, WeldPartPlan part = null, WeldModulePlan module = null)
        {
            plan.AddDiagnostic(new WeldDiagnostic
            {
                Severity = WeldSeverity.Error,
                Code = code,
                Message = message,
                Part = part,
                Module = module,
                ModuleName = module?.ModuleName,
                CanDeselectPart = part != null && part.Selected && !part.IsReferencePart,
                CanIgnoreModule = module != null && module.ProducesModule
            });
        }

        internal static void ValidatePlan(WeldSession session, WeldPlan plan)
        {
            string nameError = PartExportPaths.NameError(plan.PartName);
            string titleError = Exporter.WeldTitleError(plan.PartTitle);
            if (!string.IsNullOrEmpty(nameError))
            {
                Error(plan, "NAME001", nameError);
            }

            if (!string.IsNullOrEmpty(titleError))
            {
                Error(plan, "TITLE001", titleError);
            }
            // A pending separator may bridge two otherwise disconnected sources.
            // The builder cannot generate a config until every decision is resolved.
            if (plan.Parts.Any(p => p.Action == WeldPartAction.PendingDecision) ||
                plan.Modules.Any(m => m.Action == WeldModuleAction.PendingDecision))
            {
                return;
            }

            var reference = plan.ReferencePart;
            if (reference == null || reference.Part == null || reference.Part != session.ReferencePart ||
                !reference.Included || !reference.Selected || !plan.Parts.Contains(reference))
            {
                Error(plan, "STRUCT001", "The reference part must remain included.", reference);
            }

            HashSet<Part> included = new HashSet<Part>();
            HashSet<WeldSource> prepared = new HashSet<WeldSource>(plan.Sources);
            foreach (var owner in plan.Parts.Where(p => p.Included))
            {
                if (owner.Part == null || !owner.Selected || !included.Add(owner.Part))
                {
                    Error(plan, "STRUCT002", "Missing, unselected or repeated source part.", owner);
                    continue;
                }
                string restriction = Exporter.WeldExclusionReason(owner.Part, session.FreezeSolarPanels);
                if (restriction != null)
                {
                    Error(plan, "STRUCT003", restriction, owner);
                }

                var source = owner.Source;
                if (source == null || source.Part != owner.Part || source.Config == null || source.Model == null ||
                    !prepared.Contains(source))
                {
                    // Preparation failures already carry the more specific reason.
                    if (prepared.Count != 0 || !plan.HasErrors)
                    {
                        Error(plan, "SOURCE002", "No valid prepared source for this part.", owner);
                    }
                }
            }
            if (included.Count < WeldSettings.MinimumParts || !Exporter.ConnectedWeldParts(session.ReferencePart, included, true).SetEquals(included))
            {
                Error(plan, "STRUCT004", "At least " + WeldSettings.MinimumParts + " parts must remain connected to the reference part.");
            }

            if (plan.Sources.Count == 0)
            {
                return;
            }

            if (plan.Parts.Any(p => p.Action == WeldPartAction.Undetermined || p.Action == WeldPartAction.Blocked) && !plan.HasErrors)
            {
                Error(plan, "STRUCT006", "Resolve all blocked or undetermined part decisions.");
            }

            if (plan.Sources.Count != included.Count || plan.Sources[0].Part != session.ReferencePart)
            {
                Error(plan, "STRUCT005", "Prepared sources do not match the reference-first selection.");
            }

            ValidateModules(plan);
            WeldRules.ValidateLimits(plan);
            ValidateBindings(plan);
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var node in plan.Attachments.Where(n => n.Include))
            {
                if (node.InternalConnection || string.IsNullOrEmpty(node.OutputId) || !ids.Add(node.ConfigKey) ||
                    !Finite(node.Position.sqrMagnitude) || !Finite(node.Orientation.sqrMagnitude))
                {
                    Error(plan, "NODE002", "Invalid or duplicate attachment " + node.ConfigKey, node.Owner);
                }
            }

            ValidateTotals(plan);
        }

        private static void ValidateModules(WeldPlan plan)
        {
            HashSet<WeldModulePlan> all = new HashSet<WeldModulePlan>(plan.Modules);
            foreach (var module in plan.Modules.Where(m => m.Owner.Included))
            {
                if (module.Action == WeldModuleAction.Undetermined || module.Action == WeldModuleAction.Blocked)
                {
                    Error(plan, "MODULE001", "Unresolved or blocked module " + module.ModuleName, module.Owner, module);
                }

                if (!module.ProducesModule && module.Action != WeldModuleAction.Merge)
                {
                    continue;
                }

                if (module.Action == WeldModuleAction.Merge)
                {
                    HashSet<WeldModulePlan> seen = new HashSet<WeldModulePlan>();
                    var target = module;
                    while (target != null && all.Contains(target) && target.Action == WeldModuleAction.Merge)
                    {
                        if (!seen.Add(target))
                        {
                            break;
                        }

                        target = target.MergeTarget;
                    }
                    if (target == null || !all.Contains(target) || !target.Owner.Included || !target.ProducesModule)
                    {
                        Error(plan, "MODULE002", target != null && seen.Contains(target)
                            ? "Circular module merge." : "Missing retained merge target.", module.Owner, module);
                    }
                }
                else if (module.OutputConfig == null || string.IsNullOrEmpty(module.OutputConfig.GetValue("name")))
                {
                    Error(plan, "MODULE003", "Missing output definition for " + module.ModuleName, module.Owner, module);
                }

                foreach (var dependency in module.Dependencies)
                {
                    if (dependency == null || dependency == module || !all.Contains(dependency) ||
                        !dependency.Owner.Included || !dependency.ProducesModule || dependency.OutputConfig == null)
                    {
                        Error(plan, "MODULE004", "Unavailable dependency for " + module.ModuleName, module.Owner, module);
                    }
                }
            }
        }

        // Third-party optional references remain advisory. Validate the explicit
        // bindings that the exporter requires for its supported controllers.
        private static IEnumerable<string> RequiredFields(ConfigNode module)
        {
            if (WeldRules.IsSolar(module.GetValue("name")))
            {
                yield return "raycastTransformName";
            }

            string name = module.GetValue("name");
            if (WeldRules.IsEngine(name) && !string.Equals(module.GetValue("nonThrustMotor"), "true", StringComparison.OrdinalIgnoreCase))
            {
                yield return "thrustVectorTransformName";
            }

            if (WeldRules.IsRcs(name))
            {
                yield return "thrusterTransformName";
            }

            if (WeldRules.IsSeat(name))
            {
                yield return "seatPivotName";
            }

            if (WeldRules.IsDocking(name))
            {
                yield return "nodeTransformName";
            }

            if (WeldRules.IsControlSurfaceGroup(name))
            {
                yield return "transformName";
                yield return "weldFrameName";
                yield return "weldLiftPointName";
                yield return "weldPressurePointName";
            }
        }

        private static void ValidateBindings(WeldPlan plan)
        {
            HashSet<WeldTransformPlan> active = new HashSet<WeldTransformPlan>(plan.Transforms.Where(t => t.Include));
            var names = active.ToLookup(t => t.OutputName, StringComparer.Ordinal);
            foreach (var source in plan.Sources)
            {
                foreach (var group in source.RcsThrusterCounts)
                {
                    if (names[group.Key].Count() != group.Value ||
                        names[group.Key].Any(t => t.Owner.Source != source))
                    {
                        Error(plan, "BIND001", "Incorrect RCS group " + group.Key, plan.PartLookup[source.Part]);
                    }
                }
            }

            foreach (var module in plan.Modules.Where(m => m.ProducesModule && m.OutputConfig != null && m.OutputConfig.name == "MODULE"))
            {
                foreach (string field in RequiredFields(module.OutputConfig))
                {
                    foreach (string name in module.OutputConfig.GetValues(field).Where(n => !string.IsNullOrWhiteSpace(n)))
                    {
                        bool unique = UniqueField(field);
                        if (!module.Transforms.Any(t => active.Contains(t) && t.OutputName == name) ||
                            (unique && names[name].Count() != 1))
                        {
                            Error(plan, "BIND002", "Missing or ambiguous " + field + " '" + name + "'.", module.Owner, module);
                        }
                    }
                }
            }

            var paths = plan.Animations.Any(a => a.Include && !a.Frozen)
                ? active.ToLookup(t => t.OutputPath, StringComparer.Ordinal) : null;
            foreach (var animation in plan.Animations.Where(a => a.Include && !a.Frozen))
            {
                foreach (var curve in animation.Curves)
                {
                    if (!active.Contains(curve.Target) || curve.Path != curve.Target.OutputPath || paths[curve.Path].Count() != 1)
                    {
                        Error(plan, "BIND003", "Missing or ambiguous animation path " + curve.Path, animation.Owner);
                        break;
                    }
                }
            }

            foreach (var effect in plan.Effects.Where(e => !e.Legacy))
            {
                foreach (string name in Exporter.WeldEffectTransforms(effect.OutputConfig).Distinct(StringComparer.Ordinal))
                {
                    List<WeldTransformPlan> emitters = effect.Emitters.Where(t => active.Contains(t) && t.OutputName == name).ToList();
                    if (emitters.Count == 0 || (effect.Independent && names[name].Any(t => t.Owner != effect.Owner)) ||
                        (effect.Shared && effect.Contributors.Any(p => !emitters.Any(t => t.Owner == p))))
                    {
                        Error(plan, "BIND004", "Unresolved emitter " + name + " for " + effect.OutputName, effect.Owner);
                    }
                }
            }

            if (!ReferenceEquals(plan.SelectedHatch, null) && (plan.SelectedHatch == null ||
                !StaticMuWriter.CanExportWeldHatch(plan.SelectedHatch) ||
                !StaticMuWriter.GetWeldHatches(plan.Sources.Select(s => s.Part)).Contains(plan.SelectedHatch)))
            {
                Error(plan, "BIND005", "The planned hatch is no longer exportable.");
            }

            if (plan.Ladders.Count != 0 && (plan.Ladders.Any(t => t == null) ||
                !new HashSet<UnityEngine.Transform>(StaticMuWriter.WeldLadders(plan.Sources, plan.SelectedHatch)).SetEquals(plan.Ladders)))
            {
                Error(plan, "BIND006", "The planned ladder transforms changed.");
            }
        }

        private static bool Finite(double value) => !double.IsInfinity(value) && !double.IsNaN(value);

        internal static void ValidateTotals(WeldPlan plan)
        {
            if (!Finite(plan.DryMass) || plan.DryMass <= 0 || !Finite(plan.WetMass) || plan.WetMass < plan.DryMass ||
                !Finite(plan.DryCost) || !Finite(plan.TotalCost) || plan.TotalCost < 0 ||
                plan.CrewCapacity < 0 || plan.InventorySlots < 0 || !Finite(plan.InventoryVolume))
            {
                Error(plan, "TOTAL002", "Invalid welded mass, cost or capacity.");
            }
        }

        internal static int Capacity(ConfigNode cfg, string field)
        {
            int value;
            return !cfg.HasValue(field)
                ? 0
                : !int.TryParse(cfg.GetValue(field), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) || value < 0
                ? throw new InvalidOperationException("Invalid welded " + field)
                : value;
        }

        internal static int ValidateAttachments(ConfigNode cfg)
        {
            Exporter.ValidateWeldStackNodeIds(cfg);
            if (cfg.GetValues("node_attach").Length > 1)
            {
                throw new InvalidOperationException("Duplicate welded surface attachment.");
            }

            int count = 0;
            foreach (ConfigNode.Value node in cfg.values)
            {
                if (node.name != "node_attach" && !node.name.StartsWith("node_stack_", StringComparison.Ordinal))
                {
                    continue;
                }

                string[] fields = node.value.Split(',');
                if (fields.Length < 6)
                {
                    throw new InvalidOperationException("Incomplete attachment " + node.name);
                }

                for (int i = 0; i < 6; ++i)
                {
                    float value;
                    if (!float.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !Finite(value))
                    {
                        throw new InvalidOperationException("Invalid coordinates for " + node.name);
                    }
                }
                int size;
                if (fields.Length > 6 && !int.TryParse(fields[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out size))
                {
                    throw new InvalidOperationException("Invalid size for " + node.name);
                }

                ++count;
            }
            return count;
        }

        internal static void ValidateEditedConfig(string text, string name, string directory)
        {
            var cfg = PartExportValidator.Validate(text, name, directory);
            Exporter.ValidateWeldGlowStripConfig(cfg);
            WeldRules.ValidateLimits(Exporter.WeldConfigModules(cfg));
            Exporter.ValidateWeldWheelConfig(cfg);
            int markers = 0;
            foreach (var module in Exporter.WeldConfigModules(cfg))
            {
                if (module.GetValue("name") == "ExcludePartSculptor")
                {
                    if (++markers > 1)
                    {
                        throw new InvalidOperationException("Use at most one ExcludePartSculptor module.");
                    }
                }
                else if (Exporter.IsWeldVisualSwitcher(module))
                {
                    throw new InvalidOperationException("Cannot re-add a module whose appearance is baked into the welded model.");
                }
            }
        }

        internal static ConfigNode ValidateConfiguration(WeldSession session, WeldPlan plan, List<Part> parts)
        {
            // Keep the existing filtered/unfiltered compatibility checks in the
            // common preview/export path, including the user's edited text.
            var cfg = PartExportValidator.Validate(plan.FinalConfigText, plan.PartName, plan.ExportDirectory);
            Exporter.ValidatePreparedWeld(cfg, plan.FinalConfigText, plan.GeneratedConfigText, plan.PartName,
                plan.PartTitle, plan.SaveAsSubassembly, parts, plan.Sources,
                plan.RemoveFunctionality, plan.IgnoredModules, session.Exclusions, plan.FuelSwitchConfig);
            var final = Exporter.CompleteWeldModuleAudit(plan.Audit, session, plan.FinalConfigText);
            if (session.EditedConfig != null)
            {
                ValidateEditedBindings(plan, final);
            }

            return final;
        }

        private static void ValidateEditedBindings(WeldPlan plan, ConfigNode final)
        {
            var names = plan.Transforms.Where(t => t.Include).ToLookup(t => t.OutputName, StringComparer.Ordinal);
            var modules = final.GetNodes("MODULE");
            foreach (var module in modules)
            {
                foreach (string field in RequiredFields(module))
                {
                    foreach (string name in module.GetValues(field))
                    {
                        if (!names.Contains(name) || (UniqueField(field) && names[name].Count() != 1))
                        {
                            throw new InvalidOperationException("Edited " + field + " cannot resolve '" + name + "'.");
                        }
                    }
                }

                if (!WeldRules.IsB9PartSwitch(module.GetValue("name")))
                {
                    continue;
                }

                string parent = module.GetValue("parentID");
                if (!string.IsNullOrEmpty(parent) && modules.Count(m => WeldRules.IsB9PartSwitch(m.GetValue("name")) &&
                    m.GetValue("moduleID") == parent) != 1)
                {
                    throw new InvalidOperationException("Missing or ambiguous edited B9 parent " + parent);
                }
            }
            foreach (var stanza in final.GetNodes("EFFECTS"))
            {
                foreach (ConfigNode group in stanza.nodes)
                {
                    var planned = plan.Effects.Where(e => e.OutputName == group.name && e.Stanza == stanza.name).ToArray();
                    if (planned.Length == 0)
                    {
                        continue;
                    }

                    foreach (string emitter in Exporter.WeldEffectTransforms(group))
                    {
                        if (!planned.Any(e => e.Emitters.Any(t => t.Include && t.OutputName == emitter)))
                        {
                            throw new InvalidOperationException("Unresolved edited emitter " + emitter + " in " + group.name);
                        }
                    }
                }
            }
        }

        private static bool UniqueField(string field)
        {
            return field.StartsWith("weld", StringComparison.Ordinal) || field == "seatPivotName" || field == "nodeTransformName" || field == "transformName";
        }
    }
}
