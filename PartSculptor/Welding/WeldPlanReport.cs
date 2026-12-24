using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PartSculptor
{
    internal static class WeldPlanReport
    {
        private static void AppendReference(StringBuilder text, string relation, WeldModulePlan module)
        {
            text.Append("    ").Append(relation).Append(" #").Append(Id(module.Owner))
                .Append(" [").Append(module.OriginalModuleIndex).Append("] ").AppendLine(module.ModuleName);
        }

        private static string Id(WeldPartPlan part) =>
            part == null ? "?" : part.SourceId.ToString("D3", CultureInfo.InvariantCulture);

        private static string PartName(WeldPartPlan entry)
        {
            var part = entry?.Part;
            return part == null ? "(missing)" : part.partInfo?.name ?? part.name;
        }

        private static string Number(double value) => value.ToString("G15", CultureInfo.InvariantCulture);

        private static string AnimationNameForReport(string Value) =>
            Value == null ? "(not set)" : Value.Length == 0 ? "(empty)" : Value;

        private static void AppendModuleAnimations(StringBuilder Text, WeldModulePlan Module)
        {
            if (WeldRules.IsLight(Module.ModuleName))
            {
                string sourceName = Module.OriginalConfig?.GetValue("animationName");
                string patchedName = Module.PatchedConfig?.GetValue("animationName");
                if (!string.IsNullOrEmpty(sourceName) || !string.IsNullOrEmpty(patchedName) || Module.Animations.Count != 0)
                {
                    Text.Append("    Source animationName = ").AppendLine(AnimationNameForReport(sourceName));
                    Text.Append("    Patched animationName = ").AppendLine(AnimationNameForReport(patchedName));
                    Text.Append("    Planned output animationName = ").AppendLine(Module.OutputConfig == null
                        ? "(no output module planned)" : AnimationNameForReport(Module.OutputConfig.GetValue("animationName")));
                }
            }

            foreach (var animation in Module.Animations)
            {
                Text.Append("    Animation ").Append(AnimationNameForReport(animation.OriginalName)).Append(" -> ")
                    .AppendLine(animation.Frozen ? "(frozen)" : !animation.Include ? "(not exported)" : animation.OutputName);
                if (animation.ResolvedName != null)
                    Text.Append("      Resolved animationName = ").AppendLine(AnimationNameForReport(animation.ResolvedName));
                if (!animation.Include && !animation.Frozen)
                {
                    Text.Append("      Reason = ").AppendLine(animation.OmissionReason ?? "Animation omitted from the weld plan.");
                    if (animation.NonAnimationFallback)
                        Text.AppendLine("      Fallback = non-animation light control");
                }

                foreach (var curve in animation.Curves)
                {
                    Text.Append("      ").Append(curve.Path).Append(" ").Append(curve.Property)
                        .Append(" keys = ").AppendLine(curve.KeyCount.ToString());
                }
            }
        }

        private static void Summary(StringBuilder text, WeldPlan plan)
        {
            text.AppendLine("PARTSCULPTOR WELD REPORT");
            text.AppendLine();
            text.AppendLine("PartSculptor = " + typeof(WeldPlanReport).Assembly.GetName().Version);
            text.AppendLine("Part Name = " + plan.PartName);
            text.AppendLine("Title = " + plan.PartTitle);
            text.AppendLine("Reference Part = " + PartName(plan.ReferencePart) + " (#" + Id(plan.ReferencePart) + ")");
            text.AppendLine("State = " + plan.State);
            text.AppendLine("Destination = " + (plan.SaveAsSubassembly ? "Subassembly" : "Catalog"));
            text.AppendLine("Remove functionality = " + plan.RemoveFunctionality);
            text.AppendLine("Keep IVA and crew when removing functionality = " + plan.KeepIVAAndCrew);
            text.AppendLine("Omit interior = " + plan.OmitInterior);
            text.AppendLine("Freeze solar panels = " + plan.FreezeSolarPanels);
            text.AppendLine("Merge inventories = " + plan.SumInventories);
            text.AppendLine("Separator choice = " + (plan.IncludeSeparators.HasValue ?
                (plan.IncludeSeparators.Value ? "Include" : "Exclude") : "Ask"));
            text.AppendLine("Compound part choice = " + (plan.IncludeCompoundParts.HasValue ?
                (plan.IncludeCompoundParts.Value ? "Include" : "Exclude") : "Ask"));
            text.AppendLine("Requested config source = " + (plan.UseOriginalConfig ? "Original" : "After ModuleManager"));
            text.AppendLine("Manual edits = " + (plan.FinalConfigText == null ? "No final configuration" :
                plan.FinalConfigText == plan.GeneratedConfigText ? "No" : "Yes"));
            if (plan.Sources.Count != 0)
            {
                text.AppendLine("Config source = " + (plan.Sources[0].UseOriginalConfig ? "Original" : "After ModuleManager"));
            }

            if (plan.FinalConfig == null)
            {
                text.AppendLine("No validated final configuration. Counts and totals may be incomplete.");
            }

            text.AppendLine().AppendLine("WELD POLICY");
            text.AppendLine("    warnModuleNotices = " + WeldSettings.WarnModuleNotices);
            text.AppendLine("    warnUnsupportedModules = " + WeldSettings.WarnUnsupportedModules);
            text.AppendLine("    warnUnmappedModules = " + WeldSettings.WarnUnmappedModules);
            text.AppendLine("    warnFilteredModules = " + WeldSettings.WarnFilteredModules);
            text.AppendLine("    warnOriginalConfig = " + WeldSettings.WarnOriginalConfig);
            text.AppendLine("    warnCrewAndIVA = " + WeldSettings.WarnCrewAndIVA);
            text.AppendLine("    requireIntroAcknowledgment = " + WeldSettings.RequireIntroAcknowledgment);
            text.AppendLine("    allowDebugIntroBypass = " + WeldSettings.AllowDebugIntroBypass);
            text.AppendLine("    requireWarningAcknowledgment = " + WeldSettings.RequireWarningAcknowledgment);
            text.AppendLine("    confirmExcludedParts = " + WeldSettings.ConfirmExcludedParts);
            text.AppendLine("    warnReStock = " + WeldSettings.WarnReStock);
            text.AppendLine("    warnFreeIVA = " + WeldSettings.WarnFreeIVA);
            text.AppendLine().AppendLine("PARTS");
            text.AppendLine("    Candidates = " + plan.Parts.Count);
            text.AppendLine("    Selected = " + plan.Parts.Count(p => p.Selected));
            text.AppendLine("    Included = " + plan.Parts.Count(p => p.Included));
            text.AppendLine("    Excluded = " + plan.Parts.Count(p => p.Action == WeldPartAction.Exclude));
            text.AppendLine("    Blocked = " + plan.Parts.Count(p => p.Action == WeldPartAction.Blocked));
            text.AppendLine("    Pending = " + plan.Parts.Count(p => p.Action == WeldPartAction.PendingDecision));
            text.AppendLine().AppendLine("EXCLUSIONS");
            var excluded = plan.Parts.Where(p => p.Action == WeldPartAction.Exclude || p.Action == WeldPartAction.Blocked)
                .OrderBy(p => p.SourceId).ToArray();
            if (excluded.Length == 0)
            {
                text.AppendLine("    None");
            }

            foreach (var part in excluded)
            {
                string title = part.Part == null ? "(missing)" : part.Part.partInfo?.title ?? PartName(part);
                text.AppendLine("    " + Id(part) + " " + title + " [" + part.Action + "]");
                text.AppendLine("        " + (part.Reason ?? "Reason unavailable"));
            }

            text.AppendLine().AppendLine("MODULES");
            text.AppendLine("    Original counts all candidate instances, including runtime-only modules.");
            foreach (var group in plan.Modules.GroupBy(m => m.ModuleName ?? "(unnamed)", StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                text.AppendLine("    " + group.Key);
                text.AppendLine("        Original = " + group.Count());
                text.AppendLine("        Retained = " + group.Count(m => m.Action == WeldModuleAction.Retain));
                text.AppendLine("        Merged = " + group.Count(m => m.Action == WeldModuleAction.Merge));
                text.AppendLine("        Removed = " + group.Count(m => m.Action == WeldModuleAction.Remove));
                foreach (var other in group.Where(m => m.Action != WeldModuleAction.Retain &&
                    m.Action != WeldModuleAction.Merge && m.Action != WeldModuleAction.Remove)
                    .GroupBy(m => m.Action).OrderBy(g => g.Key))
                {
                    text.AppendLine("        " + other.Key + " = " + other.Count());
                }
            }
            if (plan.Audit != null && plan.Audit.HasFinal)
            {
                text.AppendLine().AppendLine("FINAL CONFIG MODULES");
                foreach (var row in plan.Audit.Rows.Where(r => r.Final > 0).OrderBy(r => r.Name, StringComparer.Ordinal))
                {
                    text.AppendLine("    " + row.Name + " = " + row.Final);
                }
            }
            text.AppendLine().AppendLine("TRANSFORM GROUPS");
            var groups = plan.Transforms.Where(t => t.Include && !string.IsNullOrEmpty(t.TransformGroup))
                .GroupBy(t => t.TransformGroup, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).ToArray();
            if (groups.Length == 0)
            {
                text.AppendLine("    None resolved");
            }

            foreach (var group in groups)
            {
                text.AppendLine("    " + group.Key + " = " + group.Count() + (group.Count() == 1 ? " transform" : " transforms"));
            }

            text.AppendLine().AppendLine("EFFECTS");
            if (plan.Effects.Count == 0)
            {
                text.AppendLine("    None resolved");
            }

            foreach (var effect in plan.Effects.OrderBy(e => e.OutputName, StringComparer.Ordinal))
            {
                text.AppendLine("    " + effect.OutputName + (effect.Shared ? " [shared]" : "") +
                    (effect.Independent ? " [independent]" : "") + "  #" + Id(effect.Owner));
            }
        }

        private static void Validation(StringBuilder text, WeldPlan plan)
        {
            text.AppendLine().AppendLine("VALIDATION");
            text.AppendLine("    Errors = " + plan.ReviewErrorCount);
            text.AppendLine("    Warnings = " + plan.WarningCount);
            foreach (var item in plan.Diagnostics.OrderByDescending(d => d.Severity)
                .ThenBy(d => d.Code, StringComparer.Ordinal).ThenBy(d => d.Message, StringComparer.Ordinal))
            {
                text.Append(item.ModuleDetail ? "        Module detail " : "    " + item.Severity + " ").Append(item.Code);
                foreach (var part in item.AffectedParts.OrderBy(p => p.SourceId))
                {
                    text.Append(" #").Append(Id(part));
                }

                if (!string.IsNullOrEmpty(item.ModuleName))
                {
                    text.Append(" ").Append(item.ModuleName);
                }

                text.Append("  ").AppendLine(item.Message);
                foreach (var module in item.AffectedModules.OrderBy(m => m.SourceId).ThenBy(m => m.OriginalModuleIndex))
                {
                    AppendReference(text, "Affected module", module);
                }

                if (!string.IsNullOrEmpty(item.SuggestedAction))
                {
                    text.Append("        ").AppendLine(item.SuggestedAction);
                }
            }
            string status = plan.CanExport ? "READY TO EXPORT" :
                plan.State == WeldPlanState.PendingDecision ? "PENDING DECISION" :
                plan.State == WeldPlanState.Ready ? "NOT READY" : plan.State.ToString().ToUpperInvariant();
            text.AppendLine().AppendLine("STATUS = " + status);
        }

        internal static string Save(string report)
        {
            string folder = Path.Combine(KSPUtil.ApplicationRootPath, "Logs", "PartSculptor");
            Directory.CreateDirectory(folder);
            string stem = "WeldReport_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
            string path = Path.Combine(folder, stem + ".txt");
            for (int i = 2; File.Exists(path); i++)
            {
                path = Path.Combine(folder, stem + "_" + i + ".txt");
            }

            using (FileStream file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (StreamWriter writer = new StreamWriter(file, new UTF8Encoding(false)))
            {
                writer.Write(report);
            }

            return path;
        }

        internal static string Format(WeldPlan plan)
        {
            StringBuilder text = new StringBuilder();
            Summary(text, plan);
            text.AppendLine().AppendLine("SOURCE DETAILS");
            foreach (var part in plan.Parts.OrderBy(p => p.SourceId))
            {
                text.Append("#").Append(Id(part)).Append(" ")
                    .Append(PartName(part))
                    .Append(part.Selected ? " (selected) " : " (unselected) ")
                    .Append(part.Action).Append(" ").AppendLine(part.Reason);
                foreach (var module in part.Modules)
                {
                    text.Append("  [").Append(module.OriginalModuleIndex).Append("] ").Append(module.ModuleName)
                        .Append(" ").Append(module.Action).Append(" (").Append(module.Rule).Append(") ").AppendLine(module.Reason);
                    if (!string.IsNullOrEmpty(module.HandlerName))
                    {
                        text.Append("    Handler = ").AppendLine(module.HandlerName);
                        var rule = WeldRules.Find(module.ModuleName);
                        if (rule?.Handler == module.HandlerName)
                        {
                            foreach (var option in WeldHandlerRegistry.EffectiveOptions(rule).OrderBy(o => o.Key, StringComparer.Ordinal))
                            {
                                text.Append("    option.").Append(option.Key).Append(" = ").AppendLine(option.Value.ToString());
                            }
                        }
                    }
                    if (module.MergeTarget != null)
                    {
                        AppendReference(text, "Merged into", module.MergeTarget);
                    }

                    foreach (var provider in module.Dependencies)
                    {
                        AppendReference(text, "Requires", provider);
                    }

                    foreach (var transform in module.Transforms)
                    {
                        text.Append("    Transform ").Append(transform.OriginalPath ?? "(generated)").Append(" -> ").AppendLine(transform.OutputPath);
                    }

                    AppendModuleAnimations(text, module);
                    foreach (var effect in module.Effects)
                    {
                        text.Append("    Effect ").AppendLine(effect.OutputName);
                    }
                }
            }
            text.AppendLine().AppendLine("ATTACHMENTS");
            text.Append("Attachments retained = ").Append(plan.AttachmentCount).AppendLine();
            foreach (var node in plan.Attachments)
            {
                text.Append("  #").Append(Id(node.Owner)).Append(" ").Append(node.OriginalId)
                    .Append(node.DuplicateId ? " (repeated ID)" : "").Append(" -> ")
                    .AppendLine(node.Include ? node.ConfigKey + " size " + node.Size : node.Reason);
            }

            text.AppendLine().AppendLine("TOTALS AND RESOURCES");
            text.Append("Dry mass = ").Append(Number(plan.DryMass)).Append(", wet mass = ").Append(Number(plan.WetMass)).AppendLine();
            text.Append("Dry cost = ").Append(Number(plan.DryCost)).Append(", total cost = ").Append(Number(plan.TotalCost)).AppendLine();
            foreach (var effect in plan.UnusedEffects)
            {
                text.Append("No explicit consumer for effect ").AppendLine(effect.OutputName);
            }

            foreach (var resource in plan.Resources)
            {
                text.Append(resource.ResourceName).Append(" ").Append(Number(resource.Amount)).Append(" / ").Append(Number(resource.MaxAmount));
                if (resource.ManagedByFuelSwitcher)
                {
                    text.Append(" (switched)");
                }

                foreach (var part in resource.Contributors)
                {
                    text.Append(" #").Append(Id(part));
                }

                text.AppendLine();
            }
            foreach (var setup in plan.FuelSetups)
            {
                text.Append(setup.Name).Append(" ").Append(Number(setup.UsedLiters)).Append(" / ").Append(Number(setup.AvailableLiters)).AppendLine(" L");
            }

            if (plan.RetainedInventory != null)
            {
                AppendReference(text, "Inventory source", plan.RetainedInventory);
            }

            text.Append("Inventory slots = ").Append(plan.InventorySlots).Append(", packed volume limit = ").Append(Number(plan.InventoryVolume)).AppendLine();
            text.Append("Crew = ").Append(plan.CrewCapacity).Append(", IVA = ")
                .Append(plan.RetainedIVA == null ? "none" : plan.RetainedIVA.GetValue("name"))
                .Append(", ladders = ").Append(plan.Ladders.Count).Append(", seat pivots = ").Append(plan.SeatPivots.Count).AppendLine();
            Validation(text, plan);
            return text.ToString();
        }
    }
}
