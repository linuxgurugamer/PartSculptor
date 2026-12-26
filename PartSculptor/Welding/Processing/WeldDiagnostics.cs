// Warning and error groups, module audits, weld reports and flight diagnostics.
using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using static PartSculptor.PartExportUtilities;
using System.Reflection.Emit;
using System.Collections;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    internal static partial class WeldedPartExportWindow
    {
        private static void RefreshWeldModuleWarnings()
        {
            weldYellowWarningParts.Clear();
            weldYellowWarningGroups.Clear();
            weldUnmappedModules.Clear();
            var features = WeldedPartExporter.GetWeldFeatures(EffectiveWeldSelection(), weldYellowWarningParts, weldYellowWarningGroups,
                session.RemoveFunctionality, session.UseOriginalConfig, weldUnmappedModules, session.KeepIVAAndCrew, session.KeepSeparators, WeldExclusions, session.Configs);
            string retainWarning = WeldedPartExporter.WeldWarning(features, false, weldUnmappedModules);
            string removeWarning = WeldedPartExporter.WeldWarning(features, true, weldUnmappedModules, session.KeepIVAAndCrew);
            if (features != weldFeatures || retainWarning != weldRetainWarning || removeWarning != weldRemoveWarning)
            {
                session.Invalidate();
                confirmWeldWarning = false;
            }
            weldFeatures = features;
            weldRetainWarning = retainWarning;
            weldRemoveWarning = removeWarning;
            weldRemoveLabel = WeldedPartExporter.WeldRemoveLabel(features);
            weldRedWarningParts.Clear();
            weldRedWarningGroups.Clear();
            weldExperimentalWarningGroups.Clear();
            List<string> experimental = new List<string>();
            string current = WeldedPartExporter.GetWeldModuleWarnings(EffectiveWeldSelection(), session.UseOriginalConfig, session.RemoveFunctionality, weldRedWarningParts, weldRedWarningGroups, experimental, weldExperimentalWarningGroups, session.KeepSeparators, WeldExclusions, session.Configs);
            string currentExperimental = string.Join("\n", experimental.ToArray());
            if (!string.Equals(current, weldModuleWarnings, StringComparison.Ordinal) ||
                !string.Equals(currentExperimental, weldExperimentalModuleWarnings, StringComparison.Ordinal))
            {
                weldModuleWarnings = current;
                weldExperimentalModuleWarnings = currentExperimental;
                session.Invalidate();
                confirmWeldWarning = false;
            }
        }
        // Buttons operate on actual Part instances, including grouped identical rows.
        // Defer selection changes to Layout so the warning controls remain stable.
        private static void DrawWarningDeselection(string label, HashSet<Part> affected, GUIStyle wrap)
        {
            var effective = EffectiveWeldSelection();
            HashSet<Part> removable = new HashSet<Part>(affected.Where(p => p != null && p != session.ReferencePart && session.SelectedParts.Contains(p) && effective.Contains(p)));
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && removable.Count != 0;
            if (GUILayout.Button(label + " (" + removable.Count + ")", Styles.buttonWrap))
            {
                requestedWarningDeselection = removable;
            }

            GUI.enabled = enabled;
            if (affected.Count == 0)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_No_checked_warnings_ident"), wrap);
            }

            if (affected.Contains(session.ReferencePart))
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_The_reference_part_has_th"), wrap);
            }
        }
        private static void ApplyWarningDeselection()
        {
            if (requestedWarningDeselection == null)
            {
                return;
            }

            var requested = requestedWarningDeselection;
            requestedWarningDeselection = null;
            var previous = new HashSet<Part>(session.SelectedParts);
            try
            {
                Log.Info("PartSculptor: bulk deselection begin; requested=" + requested.Count);
                session.SelectedParts.ExceptWith(requested.Where(p => p != null && p != session.ReferencePart).ToArray());
                if (previous.SetEquals(session.SelectedParts)) return;
                // Do not rebuild the warning tree or plan from the deselection handler.
                selectionView = null;
                session.Invalidate();
                ClearPreview();
                confirmWeldWarning = false;
                failed = false;
                requestedWeldTab = WeldTab.PartSelection;
                weldModulesDirty = weldCacheDirty = true;
                nextWeldDirtyRefresh = Time.realtimeSinceStartup + WeldDirtyRefreshInterval;
                nextWeldRefresh = nextWeldDirtyRefresh;
                DeferWeldTextBuild();
                status = "Deselected " + (previous.Count - session.SelectedParts.Count) + " part(s). Review the connected selection.";
                Log.Info("PartSculptor: bulk deselection queued refresh; remaining=" + session.SelectedParts.Count);
            }
            catch (Exception ex)
            {
                session.SelectedParts.Clear();
                session.SelectedParts.UnionWith(previous.Where(p => p != null));
                selectionView = null;
                weldModulesDirty = weldCacheDirty = true;
                session.Invalidate();
                status = "Bulk deselection failed; selection restored. See KSP.log.";
                Log.Error("PartSculptor: bulk deselection failed: " + ex);
            }
        }

        // The checkbox selects a warning for bulk deselection; it is not an acknowledgment
        // and never changes whether a warning blocks export. Warnings remain visible.
        private static void DrawWeldWarning(string key, string message, GUIStyle style,
            IEnumerable<Part> affected = null, HashSet<Part> toggledParts = null, bool allowDeselection = true,
            List<Action> deferredToggles = null, bool showNonToggleable = true)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }
            // Informational warnings and warnings involving the fixed reference cannot
            // participate in bulk deselection, including grouped warnings.
            var effective = EffectiveWeldSelection();
            affected = affected?.Where(p => p != null && effective.Contains(p)).ToArray();
            if (!allowDeselection || affected == null || toggledParts == null ||
                affected.Contains(session.ReferencePart) || !affected.Any(p => p != null && session.SelectedParts.Contains(p)))
            {
                if (showNonToggleable)
                {
                    using (new GUILayout.VerticalScope(GUI.skin.box, GUILayout.ExpandWidth(true)))
                    {
                        WarningLink(key, message, style);
                    }
                }

                return;
            }
            // Render informational rows immediately, but defer toggleable rows until
            // every warning for the current tab has been classified. The same
            // eligibility check determines both the ordering and the actual toggle.
            if (deferredToggles != null)
            {
                deferredToggles.Add(() => DrawWeldWarning(key, message, style, affected, toggledParts, allowDeselection));
                return;
            }
            bool selected = !uncheckedWeldWarnings.Contains(key);
            using (new GUILayout.HorizontalScope())
            {
                selected = GUILayout.Toggle(selected, GUIContent.none, HatchCheckboxStyle(),
                    GUILayout.Width(24f), GUILayout.Height(24f), GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(false));
                using (new GUILayout.VerticalScope(GUI.skin.box, GUILayout.ExpandWidth(true)))
                {
                    WarningLink(key, message, style);
                }
            }
            if (selected)
            {
                uncheckedWeldWarnings.Remove(key);
            }
            else
            {
                uncheckedWeldWarnings.Add(key);
            }

            if (selected && affected != null && toggledParts != null)
            {
                toggledParts.UnionWith(affected.Where(p => p != null && session.SelectedParts.Contains(p) && effective.Contains(p)));
            }
        }
        private static string WarningPanelText(string message)
        {
            // Report comments retain their existing bullet format; only the UI changes.
            return string.Join("\n", message.Split('\n').Select(line =>
            {
                string text = line.TrimStart();
                return text.StartsWith("* ", StringComparison.Ordinal) ? text.Substring(2) : text;
            }).ToArray());
        }

        private static void RecordDiagnostic(string code, string message, IEnumerable<Part> affected = null,
            bool allowDeselection = true)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            WeldDiagnostic item = new WeldDiagnostic
            {
                Code = code,
                Message = message,
                Severity = code.StartsWith("red:", StringComparison.Ordinal) ? WeldSeverity.Error : WeldSeverity.Warning
            };
            if (code.EndsWith("-reference", StringComparison.Ordinal) || (code == "red:hatch" && referenceWeldHatch != null))
            {
                affected = new[] { session.ReferencePart };
            }

            if (code == "red:compound-choice" || code == "red:separator-choice")
            {
                affected = code == "red:compound-choice" ? session.Plan.Selection.Compounds : session.Plan.Selection.Separators;
                allowDeselection = false;
            }
            if (affected != null)
            {
                foreach (var part in affected)
                {
                    WeldPartPlan entry;
                    if (part == null || !session.Plan.PartLookup.TryGetValue(part, out entry) ||
                        (!entry.Included && !entry.IsReferencePart && code.StartsWith("red:", StringComparison.Ordinal) && code != "red:compound-choice" && code != "red:separator-choice"))
                    {
                        continue;
                    }

                    item.AffectedParts.Add(entry);
                    foreach (var module in entry.Modules)
                    {
                        if (module.ParticipatesInValidation && !string.IsNullOrEmpty(module.ModuleName) &&
                            Regex.IsMatch(message, @"(?<![\w.])" + Regex.Escape(module.ModuleName) + @"(?![\w.])"))
                        {
                            item.AffectedModules.Add(module);
                        }
                    }
                }
            }

            if (affected != null && affected.Any() && item.AffectedParts.Count == 0 && item.Severity == WeldSeverity.Error &&
                code != "red:compound-choice" && code != "red:separator-choice")
            {
                return;
            }
            if (item.AffectedParts.Count == 1)
            {
                item.Part = item.AffectedParts[0];
            }

            if (item.AffectedModules.Count == 1)
            {
                item.Module = item.AffectedModules[0];
            }

            item.CanDeselectPart = allowDeselection && !item.AffectedParts.Any(p => p.IsReferencePart) &&
                item.AffectedParts.Any(p => p.Selected);
            item.Advanced = item.Severity == WeldSeverity.Warning && !item.CanDeselectPart;
            item.CanIgnoreModule = item.Module != null;
            session.Plan.AddDiagnostic(item);
        }

        // Per-module detail supplements the review rows without inflating status counts.
        private static void RecordModuleDiagnostics()
        {
            // Detail rows are hidden on the Errors tab. Give each distinct
            // blocking message a visible row if the review did not add one.
            HashSet<string> visible = new HashSet<string>(session.Plan.Diagnostics.Where(d => d.Severity == WeldSeverity.Error)
                .Select(d => d.Message), StringComparer.Ordinal);
            foreach (var error in weldModuleErrors)
            {
                if (!session.Plan.Modules.Any(m => m.Owner.Included && m.ParticipatesInValidation && m.ModuleName == error.Key))
                {
                    continue;
                }
                if (visible.Add(error.Value))
                {
                    RecordDiagnostic("red:module-error:" + error.Key, error.Value,
                        session.Plan.Modules.Where(m => m.ParticipatesInValidation && m.ModuleName == error.Key)
                            .Select(m => m.Owner.Part).Distinct());
                }

                session.Plan.AddDiagnostic(new WeldDiagnostic
                {
                    Severity = WeldSeverity.Error,
                    Code = "module:group",
                    ModuleDetail = true,
                    ModuleName = error.Key,
                    Message = error.Value,
                    CanIgnoreModule = true
                });
            }
            foreach (var row in weldModules.Parts)
            {
                WeldPartPlan part;
                if (!session.Plan.PartLookup.TryGetValue(row.Part, out part) || !part.Included)
                {
                    continue;
                }

                foreach (var module in part.Modules)
                {
                    string message;
                    if (!module.ParticipatesInValidation || !row.Errors.TryGetValue(module.ModuleName, out message))
                    {
                        continue;
                    }

                    session.Plan.AddDiagnostic(new WeldDiagnostic
                    {
                        Severity = WeldSeverity.Error,
                        Code = "module:instance",
                        ModuleDetail = true,
                        Part = part,
                        Module = module,
                        ModuleName = module.ModuleName,
                        Message = message,
                        CanDeselectPart = !part.IsReferencePart,
                        CanIgnoreModule = true
                    });
                }
            }
        }

        private static void RefreshWeldModules()
        {
            weldModulesDirty = false;
            weldModulesError = null;
            var draft = session.GetPlan(forceWeldRefresh);
            forceWeldRefresh = false;
            reviewedPlan = null;
            weldDisplayRevision = -1;
            ReadSettingsSources(draft);
            // A removed IVA choice can invalidate the just-built draft once.
            if (draft.SessionRevision != session.Revision)
            {
                draft = session.GetPlan();
                ReadSettingsSources(draft);
            }
            weldModulesRevision = draft.SessionRevision;
            var included = draft.IncludedParts;
            weldModulesError = draft.BuildDiagnostics.FirstOrDefault(d => d.Severity == WeldSeverity.Error)?.Message;
            ReadWeldOutput(draft);
            // Preserve rows for ignored generated-only definitions so they can be restored.
            foreach (string type in session.IgnoredModules)
            {
                if (!weldModules.Rows.Any(r => r.Name == type))
                {
                    weldModules.Rows.Add(new WeldModuleAuditRow { Name = type });
                }
            }

            weldModules.Rows.Sort((a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
            string sharedControlError = session.RemoveFunctionality ? null : WeldedPartExporter.WeldControlSurfaceSelectionError(included, WeldExclusions);
            foreach (var partRow in weldModules.Parts)
            {
                if (!partRow.Effective)
                {
                    continue;
                }

                WeldedPartExporter.CollectWeldModuleErrors(new[] { partRow.Part },
                    session.RemoveFunctionality, session.KeepSeparators, session.FreezeSolarPanels, weldEngineError, partRow.Errors, WeldExclusions);
                if (sharedControlError != null)
                {
                    foreach (var instance in partRow.Modules.Where(m => m.Decision != null && m.Decision.ParticipatesInValidation &&
                        WeldRules.IsControlSurfaceGroup(m.Name)))
                    {
                        partRow.Errors[instance.Name] = sharedControlError;
                    }
                }

                string reason = weldModulesError ?? (failed ? status : null);
                if (!string.IsNullOrEmpty(reason))
                {
                    foreach (var instance in partRow.Modules)
                    {
                        if (instance.Decision != null && instance.Decision.ParticipatesInValidation &&
                            instance.Name != "(unnamed)" && !session.IgnoredInstances.Contains(partRow.Part, instance.Name, instance.Ordinal) &&
                            Regex.IsMatch(reason, @"(?<![\w.])" + Regex.Escape(instance.Name) + @"(?![\w.])"))
                        {
                            partRow.Errors[instance.Name] = reason;
                        }
                    }
                }
            }
            weldModuleErrors.Clear();
            WeldedPartExporter.CollectWeldModuleErrors(included,
                session.RemoveFunctionality, session.KeepSeparators, session.FreezeSolarPanels, weldEngineError, weldModuleErrors, WeldExclusions);
            // Preview/export errors may explicitly identify a module in addition to the structured checks.
            foreach (var row in weldModules.Rows)
            {
                string reason = weldModulesError ?? (failed ? status : null);
                if (!string.IsNullOrEmpty(reason) && row.Name != "(unnamed)" &&
                    draft.Modules.Any(m => m.ModuleName == row.Name && m.ParticipatesInValidation) &&
                    !WeldInstanceIgnores.IsTypeIgnored(row.Name, session.IgnoredModules) &&
                    Regex.IsMatch(reason, @"(?<![\w.])" + Regex.Escape(row.Name) + @"(?![\w.])"))
                {
                    weldModuleErrors[row.Name] = reason;
                }
            }
        }

        private static void WarningLink(string key, string message, GUIStyle style)
        {
            if (!GUILayout.Button(message, style, GUILayout.ExpandWidth(true)))
            {
                return;
            }

            if (key == "red:selection" || key == "red:engine")
            {
                requestedWeldTab = WeldTab.PartSelection;
                return;
            }
            string hint = (key + " " + message).ToLowerInvariant();
            var target = key == "red:name" || key == "red:title" ? Section.General :
                hint.Contains("solar") ? Section.Solar :
                hint.Contains("hatch") || hint.Contains("crew") || hint.Contains("iva ") ? Section.Crew :
                hint.Contains("inventory") ? Section.Inventory :
                hint.Contains("fuel config") || hint.Contains("fuel switch") ? Section.Fuel :
                hint.Contains("compound") || hint.Contains("wheel") || hint.Contains("separator") || hint.Contains("decoupl") ? Section.Special :
                Section.Modules;
            requestedWeldTab = WeldTab.Settings;
            focusSection = target;
            nextExpanded.Add(target);
            if (target == Section.Modules)
            {
                nextExpanded.Add(Section.ModuleList);
            }
        }
    }

    internal static partial class WeldedPartExporter
    {
        internal static WeldFeatures GetWeldFeatures(IEnumerable<Part> parts, HashSet<Part> warningParts = null,
            Dictionary<WeldFeatures, HashSet<Part>> warningGroups = null, bool removeFunctionality = false,
            bool useOriginalConfig = false, SortedSet<string> unmappedModules = null, bool keepIVAAndCrew = false, bool removeWheelModules = false, WeldInstanceIgnores ignores = null, WeldConfigCache configsCache = null)
        {
            var result = WeldFeatures.None;
            Dictionary<Part, ConfigNode> configs = new Dictionary<Part, ConfigNode>();
            Dictionary<AvailablePart, ConfigNode> originals = new Dictionary<AvailablePart, ConfigNode>();
            foreach (var p in parts)
            {
                if (p == null || p.partInfo == null || p.partInfo.partConfig == null || HasWeldVisualOnlyPart(p) || HasWeldCompound(p))
                {
                    continue;
                }

                var config = p.partInfo.partConfig;
                if (useOriginalConfig && !originals.TryGetValue(p.partInfo, out config))
                {
                    try
                    {
                        config = (configsCache == null ? PartConfigLoader.LoadOriginal(p) : configsCache.Original(p)).Config;
                    }
                    catch (Exception) { config = null; } // Export separately rejects missing originals.
                    originals.Add(p.partInfo, config);
                }
                if (config != null)
                {
                    configs[p] = config;
                }
            }
            int ivaCount = configs.Values.Sum(config => config.GetNodes("INTERNAL").Length);
            foreach (var entry in configs)
            {
                var p = entry.Key;
                var config = entry.Value;
                var partFeatures = WeldFeatures.None;
                if (p.CrewCapacity > 0)
                {
                    partFeatures |= WeldFeatures.Crew;
                }

                if (HasWeldGlowStrip(p))
                {
                    partFeatures |= WeldFeatures.GlowStrip;
                }

                if (((removeFunctionality && !keepIVAAndCrew) || ivaCount > 1) && config.GetNodes("INTERNAL").Length > 0)
                {
                    partFeatures |= WeldFeatures.IVA;
                }

                foreach (var m in ActiveWeldModules(p, config, ignores))
                {
                    if (WeldRules.WarnModule(m.GetValue("name")) && !IsIgnoredWeldModule(m) && !IsBakedWeldModule(p, m))
                    {
                        partFeatures |= WeldFeatures.ConfigModules;
                    }
                }
                // Match against the chosen source. Intentional jettison omissions have their own warning.
                var retained = RetainedWeldModules(p, false, config, ignoredInstances: ignores);
                foreach (var m in WeldInstanceLiveModules(p, ignores))
                {
                    if (m != null && !(removeWheelModules && IsWeldWheelModule(m)) && WeldRules.WarnUnmapped(m.moduleName) && !IsWeldManagedSource(m.moduleName) && !retained.Contains(m) && !IsWeldGlowStrip(m.moduleName) && !IsWeldCompoundModule(m.moduleName))
                    {
                        partFeatures |= WeldFeatures.RuntimeModules;
                        if (unmappedModules != null)
                        {
                            // Retain the source identity in the warning and live validation set.
                            // Identical module/part-type pairs are grouped by the sorted set.
                            string title = string.IsNullOrEmpty(p.partInfo.title) ? p.name : p.partInfo.title;
                            unmappedModules.Add(m.moduleName + " — " + title + " (" + p.partInfo.name + ")");
                        }
                    }
                }

                if (partFeatures != WeldFeatures.None && warningParts != null)
                {
                    warningParts.Add(p);
                }

                if (warningGroups != null)
                {
                    foreach (WeldFeatures feature in Enum.GetValues(typeof(WeldFeatures)))
                    {
                        if (feature == WeldFeatures.None || (partFeatures & feature) == 0)
                        {
                            continue;
                        }

                        HashSet<Part> group;
                        if (!warningGroups.TryGetValue(feature, out group))
                        {
                            warningGroups.Add(feature, group = new HashSet<Part>());
                        }

                        group.Add(p);
                    }
                }

                result |= partFeatures;
            }
            return result;
        }
        // The warning follows the export policy, not the single-part export allowlist.
        // Unknown config modules are still passed through experimentally; do not claim
        // that their definitions were removed. Never report merged inventories as lost.
        private static bool IsWeldWarningMetadata(string type)
        {
            return !WeldRules.WarnModule(type);
        }
        private static bool HasExplicitWeldSupport(string type)
        {
            return WeldRules.HasExplicitSupport(type);
        }
        internal static string GetWeldModuleWarnings(IEnumerable<Part> parts, bool useOriginalConfig, bool removeFunctionality, HashSet<Part> warningParts = null,
            SortedDictionary<string, List<Part>> warningGroups = null, List<string> experimentalWarnings = null,
            SortedDictionary<string, List<Part>> experimentalGroups = null, bool removeWheelModules = false, WeldInstanceIgnores ignores = null, WeldConfigCache configsCache = null)
        {
            var selected = parts.ToArray();
            if (useOriginalConfig)
            {
                if (WeldSettings.RequirePatchedConfigForReStock && (ReStockInstalled || selected.Any(UsesReStockWeldModel)))
                {
                    useOriginalConfig = false;
                }
            }
            SortedDictionary<string, int> warnings = new SortedDictionary<string, int>(StringComparer.Ordinal);
            SortedDictionary<string, int> experimental = new SortedDictionary<string, int>(StringComparer.Ordinal);
            // Read each distinct original PART once per refresh, never per IMGUI draw.
            Dictionary<AvailablePart, ConfigNode> originals = new Dictionary<AvailablePart, ConfigNode>();
            foreach (var part in selected)
            {
                // Compound sources are always visual-only when included. Their
                // controllers are deliberately stripped, not unsupported functionality.
                // The separate Weld Settings choice still explains the loss of function.
                if (part == null || part.partInfo == null || part.partInfo.partConfig == null || HasWeldCompound(part))
                {
                    continue;
                }

                var loaded = part.partInfo.partConfig;
                var source = loaded;
                string title = part.partInfo.title ?? part.name;
                if (useOriginalConfig)
                {
                    if (!originals.TryGetValue(part.partInfo, out source))
                    {
                        try
                        {
                            source = (configsCache == null ? PartConfigLoader.LoadOriginal(part) : configsCache.Original(part)).Config;
                        }
                        catch (Exception) { source = null; } // Export independently rejects missing originals.
                        originals.Add(part.partInfo, source);
                    }
                    if (source == null)
                    {
                        continue;
                    }
                }
                bool separator = HasWeldVisualOnlyPart(part);
                var configured = ActiveWeldModules(part, source, ignores).ToArray();
                var retained = RetainedWeldModules(part, removeFunctionality, source, ignoredInstances: ignores);
                SortedDictionary<string, SortedSet<string>> reasons = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
                SortedDictionary<string, SortedSet<string>> experimentalReasons = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
                // Read pre-filter names so ignored definitions can produce a single
                // optional warning even when both live and configured slots exist.
                if (WeldRules.WarnFiltered && !removeFunctionality && !separator)
                {
                    var names = WeldConfigModules(source).Select(m => m.GetValue("name"));
                    if (part.Modules != null)
                    {
                        names = names.Concat(part.Modules.Cast<PartModule>().Where(m => m != null).Select(m => m.moduleName));
                    }

                    foreach (string name in names.Distinct(StringComparer.Ordinal))
                    {
                        if (WeldRules.WarnFilteredModule(name))
                        {
                            AddWeldWarningReason(experimentalReasons, WeldRules.WarningReason(name), name);
                        }
                    }
                }
                HashSet<string> omitted = new HashSet<string>(StringComparer.Ordinal);
                bool inventory = !removeFunctionality && !separator && WeldInventories(new[] { part }).Any();
                foreach (var module in configured)
                {
                    string type = module.GetValue("name");
                    if (IsIgnoredWeldModule(module) || IsWeldWarningMetadata(type) || (WeldRules.IsInventory(type) && inventory))
                    {
                        continue;
                    }
                    // Jettison is intentionally disabled, not an unsupported-module error.
                    if (IsWeldJettison(module))
                    {
                        omitted.Add(type);
                        if (WeldRules.WarnNotice(type))
                        {
                            AddWeldWarningReason(experimentalReasons, "Jettison disabled: functionality will not be part of the welded part", type);
                        }

                        continue;
                    }
                    if (!removeFunctionality && removeWheelModules && IsWeldWheelDefinition(part, module))
                    {
                        omitted.Add(type);
                        if (WeldRules.WarnNotice(type))
                        {
                            AddWeldWarningReason(experimentalReasons, "Wheel modules removed: wheels and landing legs will be static", type);
                        }

                        continue;
                    }
                    string reason = null;
                    if (removeFunctionality)
                    {
                        reason = "Static snapshot: functionality will not be part of the welded part";
                    }
                    else if (separator)
                    {
                        omitted.Add(type);
                        continue;
                    } // Already covered by the separator choice notice.
                    else if (IsWeldCompoundModule(type) || HasWeldCompound(part))
                    {
                        reason = "Visual-only part: functionality will not be part of the welded part";
                    }
                    else if (IsWeldVisualSwitcher(module))
                    {
                        omitted.Add(type);
                        if (WeldRules.WarnNotice(type))
                        {
                            AddWeldWarningReason(experimentalReasons, "Current appearance baked: switching functionality will not be part of the welded part", type);
                        }

                        continue;
                    }
                    else if (IsBakedWeldModule(part, module) || IsWeldManagedModule(module))
                    {
                        reason = "Unsupported or baked module: functionality will not be part of the welded part";
                    }

                    if (reason != null)
                    {
                        omitted.Add(type);
                        AddWeldWarningReason(reasons, reason, type);
                    }
                    else if (WeldRules.IsWheel(type))
                    {
                        continue; // Dedicated blocking wheel error.
                    }
                    else if (WeldRules.WarnUnsupported(type))
                    {
                        AddWeldWarningReason(experimentalReasons, "No explicit welding support: definition is retained experimentally, but functionality is not guaranteed", type);
                    }
                }
                foreach (var module in WeldInstanceLiveModules(part, ignores))
                {
                    if (module == null)
                    {
                        continue;
                    }

                    string type = module.moduleName;
                    if (IsWeldWarningMetadata(type) || (WeldRules.IsInventory(type) && inventory) || omitted.Contains(type))
                    {
                        continue;
                    }

                    if (WeldRules.RemovesJettison(type))
                    {
                        if (WeldRules.WarnNotice(type))
                        {
                            AddWeldWarningReason(experimentalReasons, "Jettison disabled: functionality will not be part of the welded part", type);
                        }

                        continue;
                    }
                    // Included separators deliberately omit their functional controllers.
                    // The dedicated separator choice notice already explains this.
                    if (separator && !removeFunctionality)
                    {
                        continue;
                    }

                    if (!removeFunctionality && removeWheelModules && IsWeldWheelModule(module))
                    {
                        if (WeldRules.WarnNotice(type))
                        {
                            AddWeldWarningReason(experimentalReasons, "Wheel modules removed: wheels and landing legs will be static", type);
                        }

                        continue;
                    }
                    if (removeFunctionality || !retained.Contains(module))
                    {
                        if (removeFunctionality)
                        {
                            AddWeldWarningReason(reasons, "Static snapshot: functionality will not be part of the welded part", type);
                        }
                        else if (IsWeldCompoundModule(type) || HasWeldCompound(part))
                        {
                            AddWeldWarningReason(reasons, "Visual-only part: functionality will not be part of the welded part", type);
                        }
                        else if (WeldSettings.WarnUnmappedModules && WeldRules.WarnNotice(type))
                        {
                            AddWeldWarningReason(experimentalReasons, "Unmapped live module: functionality will not be part of the welded part", type);
                        }
                    }
                }
                string heading = title + " (" + part.partInfo.name + ")";
                if (reasons.Count != 0)
                {
                    warningParts?.Add(part);

                    AddWeldWarningGroup(heading, reasons, part, warnings, warningGroups);
                }
                if (experimentalReasons.Count != 0)
                {
                    AddWeldWarningGroup(heading, experimentalReasons, part, experimental, experimentalGroups);
                }
            }
            string experimentalText = FormatWeldWarningGroups(experimental);
            if (experimentalWarnings != null && !string.IsNullOrEmpty(experimentalText))
            {
                experimentalWarnings.Add(experimentalText);
            }

            return FormatWeldWarningGroups(warnings);
        }
        // Group identical part types and reasons independently for each severity.
        private static void AddWeldWarningGroup(string heading, SortedDictionary<string, SortedSet<string>> reasons,
            Part part, SortedDictionary<string, int> warnings, SortedDictionary<string, List<Part>> warningGroups)
        {
            string group = heading + "\n" + string.Join("\n", reasons.Select(pair =>
                "  * " + pair.Key + ": " + string.Join(", ", pair.Value.ToArray())).ToArray());
            int count;
            warnings.TryGetValue(group, out count);
            warnings[group] = count + 1;
            if (warningGroups != null)
            {
                List<Part> groupParts;
                if (!warningGroups.TryGetValue(group, out groupParts))
                {
                    warningGroups.Add(group, groupParts = new List<Part>());
                }

                groupParts.Add(part);
            }
        }
        private static string FormatWeldWarningGroups(SortedDictionary<string, int> warnings)
        {
            return string.Join("\n", warnings.Select(pair =>
            {
                int newline = pair.Key.IndexOf('\n');
                return "* " + pair.Key.Substring(0, newline) + (pair.Value > 1 ? " (" + pair.Value + " parts)" : "") + pair.Key.Substring(newline);
            }).ToArray());
        }
        private static void AddWeldWarningReason(SortedDictionary<string, SortedSet<string>> reasons, string reason, string type)
        {
            SortedSet<string> modules;
            if (!reasons.TryGetValue(reason, out modules))
            {
                reasons.Add(reason, modules = new SortedSet<string>(StringComparer.Ordinal));
            }

            modules.Add(type);
        }

        internal static string WeldRemoveLabel(WeldFeatures features)
        {
            List<string> items = new List<string>();
            if ((features & (WeldFeatures.ConfigModules | WeldFeatures.RuntimeModules)) != 0)
            {
                items.Add("functional modules");
            }

            if ((features & WeldFeatures.IVA) != 0)
            {
                items.Add("IVA");
            }

            if ((features & WeldFeatures.Crew) != 0)
            {
                items.Add("crew capacity");
            }

            return items.Count == 0 ? "Static snapshot (geometry and resources only)" :
                "Remove " + string.Join(", ", items.ToArray()) + " (static snapshot)";
        }
        internal const string WeldOriginalMeshWarning = "Meshes are using the loaded meshes.  If a mod replaces the meshes, then you may run into problems using the new mesh with the old config";
        internal const string WeldCompoundChoiceWarning = "There are compound parts (struts and/or fuel lines, including External Fuel Duct) included in the weld. Do you want to include them for show, or remove them from the weld?";
        internal const string WeldSeparatorChoiceWarning = "Engine plates, decouplers and/or separators are included without functionality. Uncheck their inclusion in Weld Settings to remove them and any disconnected downstream parts from the weld.";

        internal static string WeldWarning(WeldFeatures features, bool removeFunctionality, IEnumerable<string> unmappedModules, bool keepIVAAndCrew = false)
        {
            features = WeldSettings.VisibleWarningFeatures(features);
            if (features == WeldFeatures.None)
            {
                return null;
            }

            List<string> messages = new List<string>();
            if ((features & WeldFeatures.ConfigModules) != 0)
            {
                messages.Add(removeFunctionality ? "Functional module definitions will be removed." :
                    "Functional module definitions are retained (duplicate engine-part modules and selected stock modules are consolidated), but may not work. EFFECTS config definitions are copied; ModuleAnimateGeneric transform clips and linked cargo bays are experimental. Light animations are copied from the original model when supported; otherwise automatic dimming is used. Other animation clips and embedded effects are not exported; named transforms, node IDs, module dependencies and mass/cost modifiers may need manual fixes.");
            }

            if ((features & WeldFeatures.RuntimeModules) != 0)
            {
                messages.Add("Unmapped runtime modules are omitted:\n  " + string.Join("\n  ", unmappedModules.ToArray()));
            }

            if ((features & WeldFeatures.GlowStrip) != 0)
            {
                messages.Add(WeldGlowStripWarning);
            }

            if ((features & WeldFeatures.IVA) != 0)
            {
                messages.Add(removeFunctionality && !keepIVAAndCrew ? "IVA will be removed." :
                    "One IVA reference is retained (reference part preferred); any additional IVAs are omitted. IVA placement may need manual fixes.");
            }

            if ((features & WeldFeatures.Crew) != 0)
            {
                messages.Add(removeFunctionality && !keepIVAAndCrew ? "Crew capacity will be removed." :
                    "Crew capacity is summed; seat counts may need manual fixes.");
            }

            return string.Join("\n", messages.Select(message => "* " + message).ToArray());
        }

        // Attribute errors by actual module type, not by matching a part title.
        internal static void CollectWeldModuleErrors(IEnumerable<Part> parts,
            bool removeFunctionality, bool removeWheelModules, bool freezeSolar, string engineError,
            Dictionary<string, string> errors, WeldInstanceIgnores ignores)
        {
            if (removeFunctionality)
            {
                return;
            }

            var selected = parts.Where(p => p != null && !HasWeldVisualOnlyPart(p) && !HasWeldCompound(p)).ToArray();
            // Omission warnings (including static snapshots) are informational.
            // Keep failing modules selectable so the user can exclude them.
            string controlError = WeldControlSurfaceSelectionError(selected, ignores);
            foreach (var part in selected)
            {
                if (part == null || HasWeldCompound(part))
                {
                    continue;
                }

                var cfg = part.partInfo?.partConfig;
                var definitions = cfg == null ? new ConfigNode[0] : ActiveWeldModules(part, cfg, ignores).ToArray();
                var live = WeldInstanceLiveModules(part, ignores).ToArray();
                if (controlError != null && CountWeldControlSurfaces(part, ignores) != 0)
                {
                    foreach (string name in WeldRules.ControlSurfaceGroupNames())
                    {
                        errors[name] = controlError;
                    }

                    foreach (var m in live.Where(m => m is ModuleControlSurface || WeldRules.IsControlSurfaceController(m)))
                    {
                        errors[m.moduleName] = controlError;
                    }
                }
                if (engineError != null && (live.Any(m => WeldRules.IsEngine(m.moduleName)) || definitions.Any(IsWeldEngine)))
                {
                    foreach (var m in live.Where(m => WeldRules.IsEngine(m.moduleName) || WeldRules.IsGimbal(m.moduleName)))
                    {
                        errors[m.moduleName] = engineError;
                    }

                    foreach (var m in definitions.Where(m => IsWeldEngine(m) || WeldRules.IsGimbal(m.GetValue("name"))))
                    {
                        errors[m.GetValue("name")] = engineError;
                    }
                }
                if (!removeFunctionality && HasWeldParachute(part, ignores))
                {
                    foreach (var m in live.Where(m => WeldRules.Controller(m) == "Parachute"))
                    {
                        errors[m.moduleName] = WeldParachuteError;
                    }

                    foreach (var m in definitions.Where(m => IsWeldParachuteModule(m.GetValue("name"))))
                    {
                        errors[m.GetValue("name")] = WeldParachuteError;
                    }
                }
                if (!removeFunctionality && !removeWheelModules && HasWeldWheel(part, ignores))
                {
                    foreach (var m in live.Where(IsWeldWheelModule))
                    {
                        errors[m.moduleName] = WeldWheelError;
                    }

                    foreach (var m in definitions.Where(m => IsWeldWheelDefinition(part, m)))
                    {
                        errors[m.GetValue("name")] = WeldWheelError;
                    }
                }
                if (!removeFunctionality && HasWeldDeployable(part, freezeSolar, ignores))
                {
                    foreach (var m in definitions.Where(m => IsUnsupportedWeldDeployable(m) && !FrozenSolarConfig(part, m, freezeSolar)))
                    {
                        errors[m.GetValue("name")] = "Unsupported deployable on " + part.partInfo.name + ": " + m.GetValue("name") + "\n" + m.ToString();
                    }

                    foreach (var m in live.Where(m => UnsupportedLiveDeployable(m, freezeSolar)))
                    {
                        errors[m.moduleName] = "Unsupported live deployable on " + part.partInfo.name + ": " + m.moduleName;
                    }
                }
                string solarError = freezeSolar ? FrozenSolarError(part, ignores) : null;
                if (solarError != null)
                {
                    foreach (var panel in live.Where(WeldRules.IsSolarController))
                    {
                        errors[panel.moduleName] = solarError;
                    }
                }
            }
        }

        private static Dictionary<string, int> WeldModuleCounts(IEnumerable<string> names)
        {
            return names.Select(n => string.IsNullOrEmpty(n) ? "(unnamed)" : n)
                .GroupBy(n => n, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        }
        private static Dictionary<string, int> WeldModuleCounts(ConfigNode cfg)
        {
            return WeldModuleCounts(cfg == null ? Enumerable.Empty<string>() : WeldConfigModules(cfg).Select(m => m.GetValue("name")));
        }
        private static int WeldModuleCount(Dictionary<string, int> counts, string name)
        {
            int count;
            return counts.TryGetValue(name, out count) ? count : 0;
        }
        // Name and occurrence identify the same instance in each representation.
        // Keep absolute source and live indices independent of later removals.
        private static void RecordWeldModules(WeldSession context, WeldPartPlan owner, ConfigNode basis,
            ConfigNode loaded)
        {
            Dictionary<string, WeldModulePlan> slots = new Dictionary<string, WeldModulePlan>(StringComparer.Ordinal);
            int extra = -1;
            Func<string, WeldModulePlan> get = key =>
            {
                WeldModulePlan entry;
                if (slots.TryGetValue(key, out entry))
                {
                    return entry;
                }

                entry = new WeldModulePlan
                {
                    Owner = owner,
                    ModuleName = WeldInstanceIgnores.Name(key),
                    Occurrence = int.Parse(key.Substring(key.LastIndexOf('\u001f') + 1), CultureInfo.InvariantCulture)
                };
                slots.Add(key, entry);
                owner.Modules.Add(entry);
                context.Plan.Modules.Add(entry);
                return entry;
            };

            int index = 0;
            if (basis != null)
            {
                foreach (var slot in WeldInstanceSlots(owner.Source == null ? WeldConfigModules(basis) : owner.Source.OriginalModuleSlots, n => n.GetValue("name")))
                {
                    var entry = get(slot.Key);
                    entry.OriginalModuleIndex = index++;
                    entry.OriginalConfig = slot.Value;
                    entry.OutputConfig = Copy(slot.Value);
                }
            }

            if (loaded != null)
            {
                foreach (var slot in WeldInstanceSlots(WeldConfigModules(loaded), n => n.GetValue("name")))
                {
                    var entry = get(slot.Key);
                    entry.PatchedConfig = slot.Value;
                    if (entry.OriginalConfig != null)
                    {
                        continue;
                    }

                    entry.OriginalModuleIndex = extra--;
                    entry.OriginalConfig = slot.Value;
                    entry.OutputConfig = Copy(slot.Value);
                }
            }

            if (owner.Part.Modules != null)
            {
                foreach (var slot in WeldInstanceSlots(owner.Part.Modules.Cast<PartModule>()
                    .Select((module, indexInPart) => new { module, indexInPart }).Where(x => x.module != null),
                    x => x.module.moduleName))
                {
                    var entry = get(slot.Key);
                    if (entry.OriginalConfig == null)
                    {
                        entry.OriginalModuleIndex = extra--;
                    }

                    entry.RuntimeModule = slot.Value.module;
                    entry.RuntimeModuleIndex = slot.Value.indexInPart;
                }
            }
        }

        internal static WeldModuleAudit GetWeldModuleAudit(IEnumerable<Part> selected, HashSet<Part> effective, bool useOriginalConfig, string finalText, Dictionary<Part, Dictionary<string, string>> instanceStates = null, WeldSession context = null)
        {
            WeldModuleAudit report = new WeldModuleAudit();
            SortedDictionary<string, WeldModuleAuditRow> rows = new SortedDictionary<string, WeldModuleAuditRow>(StringComparer.Ordinal);
            Func<string, WeldModuleAuditRow> getRow = name =>
            {
                name = string.IsNullOrEmpty(name) ? "(unnamed)" : name;
                WeldModuleAuditRow row;
                if (!rows.TryGetValue(name, out row))
                {
                    rows.Add(name, row = new WeldModuleAuditRow { Name = name });
                }

                return row;
            };
            Dictionary<AvailablePart, ConfigNode> originals = new Dictionary<AvailablePart, ConfigNode>();
            if (WeldSettings.RequirePatchedConfigForReStock && (ReStockInstalled || effective.Any(UsesReStockWeldModel)))
            {
                useOriginalConfig = false;
            }
            // Preserve candidate order, but never audit a missing, destroyed or duplicate slot.
            var candidates = context == null ? selected : context.Plan.Parts
                .Where(p => p.Action != WeldPartAction.Blocked).Select(p => p.Part);
            foreach (var part in candidates)
            {
                if (part == null)
                {
                    continue;
                }

                var loaded = part.partInfo?.partConfig;
                var basis = loaded;
                var prepared = context?.Plan.PartLookup[part].Source;
                if (prepared != null)
                {
                    basis = prepared.InputConfig;
                }
                else if (useOriginalConfig && part.partInfo != null)
                {
                    if (!originals.TryGetValue(part.partInfo, out basis))
                    {
                        try
                        {
                            basis = (context == null ? PartConfigLoader.LoadOriginal(part) : context.Configs.Original(part)).Config;
                        }
                        catch (Exception ex)
                        {
                            basis = null;
                            if (context == null || context.SelectedParts.Contains(part))
                            {
                                report.Notes.Add("Original config unavailable for " + part.partInfo.title + ": " + ex.Message + ". Loaded/live modules are still listed as additional.");
                            }
                        }
                        originals.Add(part.partInfo, basis);
                    }
                }
                if (context != null)
                {
                    context.Plan.PartLookup[part].ConfigBasis = basis;
                    RecordWeldModules(context, context.Plan.PartLookup[part], basis, loaded);
                    if (!context.SelectedParts.Contains(part))
                    {
                        continue;
                    }
                }
                WeldModulePartAudit partRow = new WeldModulePartAudit
                {
                    Part = part,
                    Effective = effective.Contains(part),
                    Label = "Part #" + (context == null ? report.Parts.Count + 1 : context.SourceId(part)) + " — " + (part.partInfo == null ? part.name : part.partInfo.title + " (" + part.partInfo.name + ")")
                };
                report.Parts.Add(partRow);
                Dictionary<string, string> states = null;
                instanceStates?.TryGetValue(part, out states);

                var basisSlots = basis == null ? new Dictionary<string, ConfigNode>() :
                    WeldInstanceSlots(WeldConfigModules(basis), m => m.GetValue("name")).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
                var configured = WeldModuleCounts(basis);
                var patched = WeldModuleCounts(loaded);
                var live = WeldModuleCounts(part.Modules == null ? Enumerable.Empty<string>() : part.Modules.Cast<PartModule>().Where(m => m != null).Select(m => m.moduleName));
                // The same module commonly occurs in all three representations.
                // Count maximum multiplicity per part rather than summing duplicates.
                foreach (string name in configured.Keys.Union(patched.Keys).Union(live.Keys).OrderBy(n => n, StringComparer.Ordinal))
                {
                    int chosen = WeldModuleCount(configured, name);
                    int total = Math.Max(chosen, Math.Max(WeldModuleCount(patched, name), WeldModuleCount(live, name)));
                    for (int i = 0; i < total; ++i)
                    {
                        string state;
                        if (states == null || !states.TryGetValue(WeldInstanceIgnores.Key(name, i), out state))
                        {
                            state = "Not included in generated weld";
                        }

                        ConfigNode definition;
                        string detail = null;
                        if (basisSlots.TryGetValue(WeldInstanceIgnores.Key(name, i), out definition))
                        {
                            detail = string.Join("; ", new[] { "moduleID", "engineID", "animationName", "experimentID", "transformName", "seatPivotName" }
                                .Where(field => !string.IsNullOrEmpty(definition.GetValue(field))).Select(field => field + ": " + definition.GetValue(field)).ToArray());
                        }

                        string mismatch = i >= WeldModuleCount(live, name) ? "No matching runtime module"
                            : i >= chosen ? "Runtime module without a chosen config slot" : null;
                        if (mismatch != null)
                        {
                            detail = string.IsNullOrEmpty(detail) ? mismatch : detail + "; " + mismatch;
                        }

                        partRow.Modules.Add(new WeldModuleInstanceRow { Name = name, Ordinal = i, Configured = i < chosen, State = state, Detail = detail });
                    }
                    var row = getRow(name);
                    if (effective.Contains(part))
                    {
                        row.Source += chosen;
                        row.Additional += total - chosen;
                    }
                    else
                    {
                        row.Excluded += total;
                    }
                }
            }
            report.Rows.AddRange(rows.Values);
            if (finalText != null)
            {
                CompleteWeldModuleAudit(report, context, finalText);
            }

            return report;
        }

        internal static ConfigNode CompleteWeldModuleAudit(WeldModuleAudit report, WeldSession context, string finalText)
        {
            var root = context != null && ReferenceEquals(finalText, context.Plan.GeneratedConfigText)
                ? context.Plan.GeneratedConfig : ConfigNode.Parse(finalText);
            var cfg = (root == null ? null : root.name == "PART" ? root : root.GetNode("PART")) ?? throw new InvalidOperationException("Missing final PART config.");

            Dictionary<string, WeldModuleAuditRow> lookup = report.Rows.ToDictionary(r => r.Name, StringComparer.Ordinal);
            foreach (var module in WeldConfigModules(cfg))
            {
                string type = module.GetValue("name");
                if (string.IsNullOrEmpty(type))
                {
                    type = "(unnamed)";
                }

                WeldModuleAuditRow row;
                if (!lookup.TryGetValue(type, out row))
                {
                    row = new WeldModuleAuditRow { Name = type };
                    lookup.Add(type, row);
                    report.Rows.Add(row);
                }
                ++row.Final;
                if (module.name != "MODULE")
                {
                    ++row.Conditional;
                }
            }
            report.HasFinal = true;
            return cfg;
        }
        internal static string FinalWeldModuleAuditText(string edited, WeldPlan plan)
        {
            WeldPlanValidator.ValidateEditedConfig(edited, plan.PartName, plan.ExportDirectory);
            ValidateWeldTitleConfig(edited, plan.PartName, plan.PartTitle);
            string text = RestoreWeldInventory(PartExportLocalization.EnsureExportOrganizer(edited, RemoveWeldManagedModules), plan.InventoryConfig);
            ValidateUserIgnoredWeldModules(text, plan.IgnoredModules);
            return text;
        }

        // Comments are emitted as text, not ConfigNode values: KSP discards comments when parsing.
        private const string WeldCommentBegin = "// PartSculptor weld report begin";
        private const string WeldCommentEnd = "// PartSculptor weld report end";
        private static string WeldCommentSafe(string value)
        {
            return (value ?? "(unknown)").Replace('\r', ' ').Replace('\n', ' ');
        }
        private static bool IsWeldRisk(string type)
        {
            return WeldSettings.WarnModuleNotices &&
                (WeldRules.IsGlowStrip(type) ? WeldRules.WarnGlowStrip(type) : WeldRules.WarnModule(type)) &&
                !IsWeldManagedSource(type) && !IsWeldCompoundModule(type);
        }
        private static bool IsWeldJettison(ConfigNode module)
        {
            return (module.name == "MODULE" || module.name.StartsWith("MODULE:", StringComparison.Ordinal)) &&
                module.GetValues("name").Any(WeldRules.RemovesJettison);
        }
        private const string WeldJettisonBegin = "// PartSculptor commented ModuleJettison begin";
        private const string WeldJettisonEnd = "// PartSculptor commented ModuleJettison end";
        private static string WeldJettisonDefinition(ConfigNode module)
        {
            StringBuilder text = new StringBuilder();
            WriteConfigNode(text, module, 0);
            return text.ToString();
        }
        // The complete definitions are comments at PART scope, not children of the marker.
        // Regenerate the source definitions rather than depending on ConfigNode preserving comments.
        private static string WeldJettisonComments(List<WeldSource> sources, List<ConfigNode> previewModules)
        {
            StringBuilder text = new StringBuilder();
            Action<ConfigNode> appendModule = module =>
            {
                using (StringReader reader = new StringReader(WeldJettisonDefinition(module)))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        text.Append("\t// ").AppendLine(line);
                    }
                }
            };
            text.Append("\t").AppendLine(WeldJettisonBegin);
            for (int i = 0; i < sources.Count; ++i)
            {
                var source = sources[i];
                foreach (var module in WeldConfigModules(source.Config).Where(IsWeldJettison))
                {
                    text.Append("\t// Source #").Append(i + 1).Append(": ")
                        .AppendLine(WeldCommentSafe(source.Config.GetValue("name") ?? source.Part.partInfo.name));
                    appendModule(module);
                }
            }
            foreach (var module in previewModules)
            {
                text.AppendLine("\t// ModuleJettison from edited preview (disabled)");
                appendModule(module);
            }
            text.Append("\t").AppendLine(WeldJettisonEnd);
            return text.ToString();
        }
        // Use the same warning builders as the welding window, but only for
        // the final included parts. Blocking validation errors cannot be exported.
        private static void WriteWeldWarningComments(Action<string> comment, List<WeldSource> sources, bool removeFunctionality, WeldConfigCache cache)
        {
            var parts = sources.Select(source => source.Part).ToArray();
            bool useOriginalConfig = sources[0].UseOriginalConfig;
            List<string> yellow = new List<string>();
            if (useOriginalConfig && WeldSettings.WarnOriginalConfig)
            {
                yellow.Add("* " + WeldOriginalMeshWarning);
            }

            if (parts.Any(HasWeldCompound))
            {
                yellow.Add("* " + WeldCompoundChoiceWarning + " Choice: Include them for show.");
            }

            if (parts.Any(HasWeldSeparator))
            {
                yellow.Add("* " + WeldSeparatorChoiceWarning + " Choice: Include engine plates, decouplers, seperators, wheels and landing gear without functionality.");
            }

            SortedSet<string> unmappedModules = new SortedSet<string>(StringComparer.Ordinal);
            var features = GetWeldFeatures(parts, removeFunctionality: removeFunctionality,
                useOriginalConfig: useOriginalConfig, unmappedModules: unmappedModules, keepIVAAndCrew: sources[0].KeepIVAAndCrew, removeWheelModules: sources[0].RemoveWheelModules, ignores: sources[0].InstanceIgnores, configsCache: cache);
            string functional = WeldWarning(features, removeFunctionality, unmappedModules, sources[0].KeepIVAAndCrew);
            if (!string.IsNullOrEmpty(functional))
            {
                yellow.Add(functional);
            }

            foreach (var source in sources)
            {
                foreach (var airlock in source.FixedAirlockCrewModules)
                {
                    if (WeldSettings.WarnCrewAndIVA)
                    {
                        yellow.Add("* " + source.Part.partInfo.name + ": dynamic airlock crew capacity disabled for " + source.AnimationProviders[airlock].Name + "; welded PART crew capacity is unchanged.");
                    }
                }
            }

            string red = GetWeldModuleWarnings(parts, useOriginalConfig, removeFunctionality, experimentalWarnings: yellow, removeWheelModules: sources[0].RemoveWheelModules, ignores: sources[0].InstanceIgnores, configsCache: cache);
            comment("Welding warnings (final included parts):");
            if (yellow.Count == 0 && string.IsNullOrEmpty(red))
            {
                comment("  None.");
                return;
            }
            // Emit every line as a separate comment, retaining grouped module reasons.
            Action<string, string> writeLines = (severity, message) =>
            {
                using (StringReader reader = new StringReader(message))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (!string.IsNullOrWhiteSpace(line))
                        {
                            comment("[" + severity + "] " + line);
                        }
                    }
                }
            };
            foreach (string message in yellow)
            {
                writeLines("YELLOW", message);
            }

            if (!string.IsNullOrEmpty(red))
            {
                writeLines("RED", red);
            }
        }
        private static string WeldReport(WeldPlan plan, ConfigNode finalConfig, int previewJettisonCount)
        {
            var sources = plan.Sources;
            bool removeFunctionality = plan.RemoveFunctionality;
            var ignoredModules = plan.IgnoredModules;
            StringBuilder report = new StringBuilder();
            const string indent = "\t\t";
            Action<string> comment = line => report.Append(indent).Append("// ").AppendLine(WeldCommentSafe(line));
            report.Append(indent).AppendLine(WeldCommentBegin);
            if (plan.ReportSources)
            {
                comment("Marker for a welded part; original source parts:");
                foreach (var group in sources.GroupBy(source => new
                {
                    Name = source.Config.GetValue("name") ?? source.Part.partInfo.name,
                    Title = source.Part.partInfo.title
                }))
                {
                    comment(group.Count() + " x " + group.Key.Name + " - " + group.Key.Title);
                }
            }
            // Store definitions from the original slots, before source filtering.
            // This block is regenerated on each preview edit along with the report.
            foreach (var item in plan.Modules.Where(m => m.Owner.Included && m.OriginalModuleIndex >= 0 &&
                m.OriginalConfig != null && !WeldRules.RemovesJettison(m.ModuleName) &&
                WeldRules.Find(m.ModuleName)?.PreserveAsComment == true))
            {
                comment("Removed " + item.ModuleName + " from source #" + item.SourceId);
                using (StringReader reader = new StringReader(WeldJettisonDefinition(item.OriginalConfig)))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        comment(line);
                    }
                }
            }
            comment("Config basis: " + (sources[0].UseOriginalConfig ? "Original files before ModuleManager" : "Loaded configs after ModuleManager"));
            if (plan.ReportWarnings)
            {
                WriteWeldWarningComments(comment, sources, removeFunctionality, plan.Configs);
            }

            if (ignoredModules != null && ignoredModules.Count != 0)
            {
                comment("User-ignored module types: " + string.Join(", ", ignoredModules.OrderBy(n => n, StringComparer.Ordinal).ToArray()));
            }

            foreach (var item in sources.Select((source, index) => new { source, index }))
            {
                if (item.source.InstanceIgnores != null)
                {
                    foreach (string key in item.source.InstanceIgnores.ForPart(item.source.Part).OrderBy(k => k, StringComparer.Ordinal))
                    {
                        comment("User-ignored source #" + plan.PartLookup[item.source.Part].SourceId + " " + item.source.Part.partInfo.name + ": " +
                            WeldInstanceIgnores.Name(key) + " (occurrence " + (int.Parse(key.Substring(key.LastIndexOf('\u001f') + 1), CultureInfo.InvariantCulture) + 1) + ")");
                    }
                }
            }

            if (plan.ReportComments)
            {
                comment("Original source file comments (including inline comments; grouped by file):");
                foreach (var group in sources.GroupBy(source => source.OriginalPath ?? source.Part.partInfo.name))
                {
                    var source = group.First();
                    comment("Source file: " + group.Key + " (" + string.Join(", ", group.Select(x => x.Part.partInfo.name).Distinct().ToArray()) + ")");
                    if (source.OriginalText == null)
                    {
                        comment("Original comments unavailable: " + source.OriginalReadError);
                        continue;
                    }
                    using (StringReader reader = new StringReader(source.OriginalText))
                    {
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            int start = line.IndexOf("//", StringComparison.Ordinal);
                            if (start >= 0)
                            {
                                comment("  " + line);
                            }
                        }
                    }
                }
            }
            if (plan.ReportWarnings)
            {
                bool useOriginalConfig = sources[0].UseOriginalConfig;
                if (useOriginalConfig)
                {
                    comment("Potentially problematic modules (original config definitions):");
                }
                else
                {
                    comment("Potentially problematic modules (selected config and live diagnostics):");
                    comment("Configured counts refer to the selected config basis; live counts refer to the current vessel.");
                    comment("Live-only diagnostics are not config definitions. See final config counts below.");
                }
                bool any = false;
                for (int i = 0; i < sources.Count; ++i)
                {
                    var part = sources[i].Part;
                    var original = sources[i].Config;
                    Dictionary<string, int> configured = WeldConfigModules(original).Select(m => m.GetValue("name"))
                        .Where(IsWeldRisk).GroupBy(n => n).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
                    // Original-config exports must not report modules introduced only by patches,
                    // including extra live instances of a module that is also in the original file.
                    var runtime = useOriginalConfig ? new Dictionary<string, int>(StringComparer.Ordinal) :
                        part.Modules.Cast<PartModule>().Where(m => m != null && IsWeldRisk(m.moduleName))
                        .GroupBy(m => m.moduleName).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
                    foreach (string type in configured.Keys.Union(runtime.Keys).OrderBy(n => n, StringComparer.Ordinal))
                    {
                        any = true;
                        int configCount, runtimeCount;
                        configured.TryGetValue(type, out configCount);
                        runtime.TryGetValue(type, out runtimeCount);
                        string counts = useOriginalConfig ? " (configured: " + configCount + ")" :
                            " (configured: " + configCount + ", live: " + runtimeCount + ")" +
                            (configCount == 0 ? " [live-only diagnostic]" : "");
                        comment("  Source #" + (i + 1) + " " + (original.GetValue("name") ?? part.partInfo.name) +
                            ": " + type + counts);
                        if (configCount > 0)
                        {
                            int duplicates = sources[i].DuplicateEngineModules.Count(m => m.GetValue("name") == type);
                            if (WeldRules.RemovesJettison(type))
                            {
                                comment("    " + configCount + (WeldRules.PreserveJettison
                                    ? " ModuleJettison definition(s) commented out; not active in the welded part."
                                    : " ModuleJettison definition(s) removed."));
                            }
                            else if (IsWeldGlowStrip(type))
                            {
                                comment("    " + WeldGlowStripWarning);
                            }
                            else if (removeFunctionality)
                            {
                                comment("    Removed by static weld option.");
                            }
                            else if (sources[i].RemovedWheelModules.Any(m => m.GetValue("name") == type))
                            {
                                comment("    Removed by wheel-module removal option.");
                            }
                            else if (WeldConfigModules(original).Where(m => m.GetValue("name") == type).All(m => IsBakedWeldModule(part, m)))
                            {
                                comment("    Baked visual variant switch; not active in the welded part.");
                            }
                            else
                            {
                                if (duplicates > 0)
                                {
                                    comment("    " + duplicates + " duplicate engine-part module definition(s) removed; matching definition retained from an earlier source.");
                                }

                                int mergedCount = sources[i].MergedModules.Count(m => m.GetValue("name") == type);
                                if (mergedCount > 0)
                                {
                                    comment("    " + mergedCount + " definition(s) merged/deduplicated into the retained " + type + ".");
                                }

                                int baked = WeldConfigModules(original).Count(m => m.GetValue("name") == type && IsBakedWeldModule(part, m));
                                if (baked > 0)
                                {
                                    comment("    " + baked + " visual variant switch(es) baked and omitted.");
                                }

                                if (configCount > duplicates + mergedCount + baked)
                                {
                                    comment("    Configured instances retained by generated weld.");
                                }

                                foreach (var retained in WeldConfigModules(original).Where(m => m.GetValue("name") == type))
                                {
                                    int copies;
                                    if (sources[i].GeneralModuleCopies.TryGetValue(retained, out copies))
                                    {
                                        comment("    Retained " + type + " combines " + copies + " source definitions." +
                                            (type == "ModuleAlternator" ? " Output resource rates summed by resource and condition." :
                                            type == "FXModuleAnimateThrottle" ? " Identical throttle animation definitions retained once." :
                                            type == SystemHeatRadiatorName ? " Radiated heat, convective area and resource rates summed." :
                                            type == SystemHeatName ? " Coolant volume summed." :
                                            WeldRules.IsB9PartSwitch(type) ? " Base volume and additive subtype mass/cost/volume summed." : ""));
                                    }

                                    if (sources[i].EngineModuleCopies.TryGetValue(retained, out copies) && copies > 1)
                                    {
                                        comment("    Retained definition represents " + copies + " identical source copies" +
                                            (IsWeldEngine(retained) ? "; configured thrust summed. Heat production summed." : "; other module parameters retained once."));
                                    }
                                }
                            }
                        }
                    }
                }
                if (!any)
                {
                    comment(useOriginalConfig ? "  None detected in original configs." : "  None detected in source configs or live modules.");
                }

                if (previewJettisonCount > 0 && WeldRules.PreserveJettison)
                {
                    comment(previewJettisonCount + " additional ModuleJettison definition(s) from edited preview commented out.");
                }

                foreach (var source in sources)
                {
                    foreach (var rename in source.TransformNames.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    {
                        comment("Engine/gimbal transform: " + source.Part.partInfo.name + ": " + rename.Key + " -> " + rename.Value);
                    }
                }

                foreach (var source in sources)
                {
                    foreach (var binding in source.RcsThrusterNames.OrderBy(pair => pair.Value, StringComparer.Ordinal))
                    {
                        comment("RCS thruster group: " + source.Part.partInfo.name + ": " +
                            (binding.Key.GetValue("thrusterTransformName") ?? "(live default)") + " -> " + binding.Value);
                    }
                }

                foreach (var source in sources)
                {
                    foreach (var rename in source.EffectNames.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    {
                        comment("Effect group: " + source.Part.partInfo.name + ": " + rename.Key + " -> " + rename.Value);
                    }
                }

                foreach (var source in sources)
                {
                    foreach (var rename in source.AttachmentNodeNames.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    {
                        comment("Attachment node: " + source.Part.partInfo.name + ": " + rename.Key + " -> " + rename.Value);
                    }
                }

                foreach (var source in sources)
                {
                    foreach (string warning in source.ThrustProviderWarnings)
                    {
                        comment("Thrust provider warning: " + source.Part.partInfo.name + ": " + warning);
                    }
                }

                if (!finalConfig.HasValue("bodyLiftOnlyAttachName") &&
                    sources.Any(source => source.Config.HasValue("bodyLiftOnlyAttachName")))
                {
                    comment("Body lift attachment restriction cleared: the original node is not retained by this weld.");
                }

                if (sources.Any(source => source.ThrustProviderIndices.Count > 0))
                {
                    comment("Thrust provider indices refer to zero-based order of all MODULE definitions in the generated config. Review if conditional patches or preview edits change module order.");
                }

                foreach (var source in sources)
                {
                    foreach (var group in source.OwnedAnimationGroups)
                    {
                        comment("Weld animation: " + group.OriginalName + " -> " + group.Name + "; source clips=" + group.Bindings.Count);
                    }

                    foreach (var dock in source.DockingAnimationProviders)
                    {
                        comment("Docking node: " + source.Part.partInfo.name + "; animation=" + dock.Value + "; deployAnimationController refers to final MODULE order.");
                    }

                    foreach (var bay in source.CargoAnimationProviders)
                    {
                        comment("Cargo bay: " + source.Part.partInfo.name + "; animation=" + bay.Value.Name +
                            "; DeployModuleIndex=" + source.MergedDefinitions[bay.Key].GetValue("DeployModuleIndex"));
                    }
                }
                comment("Final config functional module counts (after any preview edits):");
                var finalModules = finalConfig.nodes.Cast<ConfigNode>()
                    .Where(n => n.name == "MODULE" || n.name.StartsWith("MODULE:", StringComparison.Ordinal))
                    .Select(n => n.GetValue("name")).Where(IsWeldRisk).GroupBy(n => n).OrderBy(g => g.Key, StringComparer.Ordinal);
                bool finalAny = false;
                foreach (var group in finalModules)
                {
                    finalAny = true;
                    comment("  " + group.Count() + " x " + group.Key);
                }
                if (!finalAny)
                {
                    comment("  None.");
                }

                if (sources.Any(source => source.MergedModules.Any(m => m.GetValue("name") == "ModuleLiftingSurface")))
                {
                    comment("Merged lifting surfaces use the first lift transform/orientation and summed lift; review aerodynamic center and drag.");
                }

                comment("Retained modules are experimental: verify transforms, animations, effects, node IDs,");
                comment("module dependencies, resource use and mass/cost modifiers before flight.");
            }
            report.Append(indent).AppendLine(WeldCommentEnd);
            return report.ToString();
        }
    }

    public partial class Welded
    {
        // Read-only, bounded samples of the first seconds of active flight.
        // Keep these on the marker so existing welded exports also diagnose
        // correctly when ModulePartSculptor takes its passive startup path.
        private int launchSamples;
        // Separate unconditional startup diagnostics, including packed frames.
        private int physicsSamples;
        private float nextPhysicsSample;
        private bool physicsReadyLogged;
        private float nextLaunchSample;

        private bool launchSettingsLoaded;
        private bool editorGeometryPending;
        private float editorGeometryTime;
        private static readonly KSP_Log.Log GeometryLog = new KSP_Log.Log("PartSculptor", KSP_Log.Log.LEVEL.DETAIL);

        // Diagnostics only: never change activation, renderer state, meshes or scale.
        internal static string GeometryPath(Transform t, Transform root)
        {
            string path = t.name;
            while (t != root && t.parent != null)
            {
                t = t.parent;
                path = t.name + "/" + path;
            }
            return path;
        }

        internal static string GeometryBounds(Bounds b)
        {
            return "center=" + b.center.ToString("F4") + "; size=" + b.size.ToString("F4");
        }

        internal static void LogGeometryInventory(Part owner, Transform root, string category, string phase)
        {
            if (owner == null || root == null)
            {
                return;
            }

            try
            {
                string prefix = "[" + category + "] " + phase + "; part=" + owner.partInfo.name;
                GeometryLog.Info(prefix + "; root=" + root.name + "; rootLocalScale=" + root.localScale.ToString("F4") +
                    "; rootLossyScale=" + root.lossyScale.ToString("F4"));
                int active = 0, inactive = 0;
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))
                    {
                        continue;
                    }

                    var t = renderer.transform;
                    // Walk ownership explicitly; diagnostic includes inactive ancestors/prefabs.
                    Part nearest = null;
                    for (var ancestor = t; ancestor != null && nearest == null; ancestor = ancestor.parent)
                    {
                        nearest = ancestor.GetComponent<Part>();
                    }

                    if (nearest != owner)
                    {
                        continue;
                    }

                    SkinnedMeshRenderer skin = renderer as SkinnedMeshRenderer;
                    var filter = t.GetComponent<MeshFilter>();
                    var mesh = skin != null ? skin.sharedMesh : filter?.sharedMesh;
                    bool visible = renderer.enabled && t.gameObject.activeInHierarchy;
                    if (visible)
                    {
                        ++active;
                    }
                    else
                    {
                        ++inactive;
                    }

                    GeometryLog.Info(prefix + "; renderer=" + GeometryPath(t, root) +
                        "; type=" + renderer.GetType().Name + "; activeSelf=" + t.gameObject.activeSelf +
                        "; active=" + t.gameObject.activeInHierarchy + "; enabled=" + renderer.enabled +
                        "; localScale=" + t.localScale.ToString("F4") + "; lossyScale=" + t.lossyScale.ToString("F4") +
                        "; partRelativePosition=" + owner.transform.InverseTransformPoint(t.position).ToString("F4") +
                        "; vertices=" + (mesh == null ? 0 : mesh.vertexCount) +
                        (mesh == null ? "" : "; meshBounds " + GeometryBounds(mesh.bounds)) +
                        "; worldBounds " + GeometryBounds(renderer.bounds));
                }
                GeometryLog.Info(prefix + "; totals: active=" + active + "; inactiveOrDisabled=" + inactive);
                // EVA interaction volumes are often invisible (no Renderer),
                // so include a separate inventory for the source and loaded MU.
                int evaCount = 0;
                foreach (var c in root.GetComponentsInChildren<Collider>(true))
                {
                    if (c == null)
                    {
                        continue;
                    }

                    Part nearest = null;
                    for (var ancestor = c.transform; ancestor != null && nearest == null; ancestor = ancestor.parent)
                    {
                        nearest = ancestor.GetComponent<Part>();
                    }

                    if (nearest != owner)
                    {
                        continue;
                    }

                    string tag = c.gameObject.tag;
                    if (!string.Equals(tag, "Airlock", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(tag, "Ladder", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    ++evaCount;
                    GeometryLog.Info("[weld-eva] " + phase + "; part=" + owner.partInfo.name +
                        "; path=" + GeometryPath(c.transform, root) + "; tag=" + tag +
                        "; layer=" + c.gameObject.layer + "; trigger=" + c.isTrigger +
                        "; enabled=" + c.enabled + "; active=" + c.gameObject.activeInHierarchy);
                }
                GeometryLog.Info("[weld-eva] " + phase + "; part=" + owner.partInfo.name + "; taggedColliders=" + evaCount);

            }
            catch (Exception ex) { GeometryLog.Info("[" + category + "] inventory unavailable: " + ex.Message); }
        }

        private void LogLoadedWeldGeometry(string phase, bool includeConfig)
        {
            if (part == null || part.partInfo == null)
            {
                return;
            }

            if (includeConfig)
            {
                try
                {
                    var cfg = part.partInfo.partConfig;
                    if (cfg != null)
                    {
                        GeometryLog.Info("[weld-loaded] " + part.partInfo.name + "; scale=" + cfg.GetValue("scale") +
                            "; rescaleFactor=" + cfg.GetValue("rescaleFactor") + "; mesh=" + cfg.GetValue("mesh"));
                        foreach (var model in cfg.GetNodes("MODEL"))
                        {
                            GeometryLog.Info("[weld-loaded] " + part.partInfo.name + "; MODEL=" + model.GetValue("model") +
                                "; scale=" + model.GetValue("scale") + "; position=" + model.GetValue("position") + "; rotation=" + model.GetValue("rotation"));
                        }

                        List<string> modules = new List<string>();
                        foreach (var module in part.Modules)
                        {
                            if (module != null)
                            {
                                modules.Add(module.moduleName);
                            }
                        }

                        GeometryLog.Info("[weld-loaded] " + part.partInfo.name + "; live modules=" + string.Join(",", modules.ToArray()));
                    }
                }
                catch (Exception ex) { GeometryLog.Info("[weld-loaded] config unavailable: " + ex.Message); }
                var prefab = part.partInfo.partPrefab;
                if (prefab != null)
                {
                    LogGeometryInventory(prefab, prefab.transform, "weld-loaded", "prefab");
                }
            }
            LogGeometryInventory(part, part.transform, "weld-loaded", phase);
        }

        // Read-only diagnostics for activation failures before flight readiness.
        // The exception offset is an IL offset; resolve the actual instruction in this KSP build.
        private static bool activationILLogged;
        private static void LogActivationIL()
        {
            if (activationILLogged)
            {
                return;
            }

            activationILLogged = true;
            try
            {
                var method = typeof(ModuleEngines).GetMethod("Activate", Type.EmptyTypes);
                LogMethodIL(method, 0xdd - 48, 0xdd + 32, "weld-engine", "ModuleEngines.Activate");
            }
            catch (Exception ex) { GeometryLog.Info("[weld-engine] IL unavailable: " + ex.Message); }
        }

        private static bool parachuteILLogged;
        private static void LogParachuteIL()
        {
            if (parachuteILLogged)
            {
                return;
            }

            parachuteILLogged = true;
            try
            {
                var method = typeof(ModuleParachute).GetMethod("OnStart", new[] { typeof(PartModule.StartState) });
                LogMethodIL(method, 0x1de - 64, 0x1de + 48, "weld-parachute", "ModuleParachute.OnStart");
            }
            catch (Exception ex) { GeometryLog.Info("[weld-parachute] IL unavailable: " + ex.Message); }
        }

        private static void LogMethodIL(MethodInfo method, int startOffset, int endOffset, string category, string label)
        {
            try
            {
                if (method == null || method.GetMethodBody() == null)
                {
                    return;
                }

                byte[] il = method.GetMethodBody().GetILAsByteArray();
                Dictionary<ushort, OpCode> codes = new Dictionary<ushort, System.Reflection.Emit.OpCode>();
                foreach (var field in typeof(System.Reflection.Emit.OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    if (field.FieldType == typeof(System.Reflection.Emit.OpCode))
                    {
                        OpCode op = (System.Reflection.Emit.OpCode)field.GetValue(null);
                        codes[unchecked((ushort)op.Value)] = op;
                    }
                }

                GeometryLog.Info("[" + category + "] " + label + " IL; MVID=" + method.Module.ModuleVersionId);
                for (int i = 0; i < il.Length;)
                {
                    int offset = i;
                    ushort key = il[i++];
                    if (key == 0xfe)
                    {
                        key = (ushort)(0xfe00 | il[i++]);
                    }

                    System.Reflection.Emit.OpCode op;
                    if (!codes.TryGetValue(key, out op))
                    {
                        break;
                    }

                    int size = 0;
                    bool member = false;
                    switch (op.OperandType)
                    {
                        case System.Reflection.Emit.OperandType.InlineNone:
                            break;
                        case System.Reflection.Emit.OperandType.ShortInlineBrTarget:
                        case System.Reflection.Emit.OperandType.ShortInlineI:
                        case System.Reflection.Emit.OperandType.ShortInlineVar:
                            size = 1;
                            break;
                        case System.Reflection.Emit.OperandType.InlineVar:
                            size = 2;
                            break;
                        case System.Reflection.Emit.OperandType.InlineI8:
                        case System.Reflection.Emit.OperandType.InlineR:
                            size = 8;
                            break;
                        case System.Reflection.Emit.OperandType.InlineSwitch:
                            size = 4 + 4 * BitConverter.ToInt32(il, i);
                            break;
                        case System.Reflection.Emit.OperandType.InlineField:
                        case System.Reflection.Emit.OperandType.InlineMethod:
                        case System.Reflection.Emit.OperandType.InlineType:
                        case System.Reflection.Emit.OperandType.InlineTok:
                            member = true;
                            size = 4;
                            break;
                        default:
                            size = 4;
                            break;
                    }
                    if (i + size > il.Length || size < 0)
                    {
                        break;
                    }

                    if (offset >= startOffset && offset <= endOffset)
                    {
                        string operand = size == 0 ? "" : BitConverter.ToString(il, i, size);
                        if (member)
                        {
                            try
                            {
                                var target = method.Module.ResolveMember(BitConverter.ToInt32(il, i));
                                operand = target.DeclaringType + "::" + target;
                            }
                            catch (Exception) { /* keep the raw token */ }
                        }
                        GeometryLog.Info("[" + category + "] IL_" + offset.ToString("x4") + " " + op.Name + " " + operand);
                    }
                    i += size;
                }
            }
            catch (Exception ex) { GeometryLog.Info("[" + category + "] IL unavailable: " + ex.Message); }
        }

        // Read only: inspect the actual loaded model, including inactive transforms.
        // Never manufacture placeholder clips/canopies or suppress a stock exception.
        internal static void LogParachuteStartup(ModuleParachute chute, string phase)
        {
            if (!HighLogic.LoadedSceneIsFlight || chute == null || chute.part == null)
            {
                return;
            }

            try
            {
                LogParachuteIL();
                var owner = chute.part;
                string prefix = "[weld-parachute] " + phase + "; part=" + owner.name + "#" + owner.GetInstanceID() +
                    "; chute=" + chute.GetInstanceID() + "; started=" + owner.started + "; packed=" + owner.packed;
                GeometryLog.Info(prefix);
                var model = owner.transform.Find("model");
                var transforms = model == null ? new Transform[0] : model.GetComponentsInChildren<Transform>(true);
                var animations = model == null ? new Animation[0] : model.GetComponentsInChildren<Animation>(true);
                GeometryLog.Info(prefix + "; model=" + (model == null ? "missing" : "present") + "; animationComponents=" + animations.Length);
                var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                foreach (string name in new[] { "capName", "canopyName", "semiDeployedAnimation", "fullyDeployedAnimation" })
                {
                    var field = typeof(ModuleParachute).GetField(name, flags);
                    string value = field == null ? null : field.GetValue(chute) as string;
                    GeometryLog.Info(prefix + "; " + name + "=" + (value ?? "<missing field or null>"));
                    if (string.IsNullOrEmpty(value))
                    {
                        continue;
                    }

                    int matches = 0;
                    if (name.EndsWith("Animation", StringComparison.Ordinal))
                    {
                        foreach (var animation in animations)
                        {
                            if (animation != null && animation.GetClip(value) != null)
                            {
                                ++matches;
                                GeometryLog.Info(prefix + "; clip=" + value + "; path=" + GeometryPath(animation.transform, model));
                            }
                        }
                    }
                    else
                    {
                        foreach (var transform in transforms)
                        {
                            if (transform != null && transform.name == value)
                            {
                                ++matches;
                                GeometryLog.Info(prefix + "; transform=" + GeometryPath(transform, model) + "; active=" + transform.gameObject.activeInHierarchy);
                            }
                        }
                    }
                    GeometryLog.Info(prefix + "; binding=" + name + "; matches=" + matches);
                }
                foreach (var field in typeof(ModuleParachute).GetFields(flags | BindingFlags.DeclaredOnly))
                {
                    if (field.FieldType.IsValueType)
                    {
                        continue;
                    }

                    object value = field.GetValue(chute);
                    if (value == null || (value is UnityEngine.Object && (UnityEngine.Object)value == null))
                    {
                        GeometryLog.Info(prefix + "; null field=" + field.Name);
                    }
                }
            }
            catch (Exception ex) { GeometryLog.Info("[weld-parachute] diagnostic failed: " + ex); }
        }

        private void LogWeldParachuteStartup(string phase)
        {
            if (!HighLogic.LoadedSceneIsFlight || part == null || part.Modules == null)
            {
                return;
            }

            foreach (var module in part.Modules)
            {
                if (module is ModuleParachute chute)
                {
                    LogParachuteStartup(chute, phase);
                }
            }
        }

        private void LogWeldEngineStartup(string phase)
        {
            if (!HighLogic.LoadedSceneIsFlight || part == null || part.Modules == null)
            {
                return;
            }

            try
            {
                foreach (var module in part.Modules)
                {
                    ModuleEngines engine = module as ModuleEngines;
                    if (engine == null)
                    {
                        continue;
                    }

                    LogActivationIL();
                    GeometryLog.Info("[weld-engine] " + phase + "; part=" + part.name +
                        "; partInstance=" + part.GetInstanceID() + "; engineInstance=" + engine.GetInstanceID() +
                        "; engine=" + engine.moduleName + "; root=" + (part.parent == null) +
                        "; vessel=" + (part.vessel == null ? "null" : "present") +
                        "; stackIcon=" + (part.stackIcon == null ? "null" : "present") +
                        "; partStarted=" + part.started + "; packed=" + part.packed);
                    // Inspect fields only, not property getters, and never modify engine state.
                    for (var type = engine.GetType(); type != null && typeof(ModuleEngines).IsAssignableFrom(type); type = type.BaseType)
                    {
                        foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        {
                            if (field.FieldType.IsValueType)
                            {
                                continue;
                            }

                            object value = field.GetValue(engine);
                            UnityEngine.Object unityObject = value as UnityEngine.Object;
                            if (value == null || (value is UnityEngine.Object && unityObject == null))
                            {
                                GeometryLog.Info("[weld-engine] " + phase + "; null field=" + type.Name + "." + field.Name);
                            }
                            else if (value is System.Collections.ICollection)
                            {
                                GeometryLog.Info("[weld-engine] " + phase + "; " + field.Name + ".Count=" + ((System.Collections.ICollection)value).Count);
                            }
                            else if (value is string && field.Name.IndexOf("TransformName", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                GeometryLog.Info("[weld-engine] " + phase + "; " + field.Name + "=" + value);
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { GeometryLog.Info("[weld-engine] startup diagnostic unavailable: " + ex.Message); }
        }

        // Log before the ready/unpacked checks: stock Part.Start can fail before
        // late flight samples are possible. Do not mutate nodes during OnLoad.
        private void LogWeldStartup(string phase)
        {
            if (!HighLogic.LoadedSceneIsFlight || part == null)
            {
                return;
            }

            Settings.Load();
            if (!ScaleDebug.Enabled)
            {
                return;
            }

            List<string> ids = new List<string>();
            if (part.attachNodes != null)
            {
                foreach (var node in part.attachNodes)
                {
                    if (node != null)
                    {
                        ids.Add(node.id);
                    }
                }
            }

            ScaleDebug.Info(part, "weld-flight", phase +
                "; bodyLiftOnlyAttachName=" + ScaleDebug.Format(part.bodyLiftOnlyAttachName) +
                "; bodyLiftOnlyUnattachedLift=" + part.bodyLiftOnlyUnattachedLift +
                "; stackNodes=" + string.Join(",", ids.ToArray()));
        }

        private void SampleWeldFlight()
        {
            if (!HighLogic.LoadedSceneIsFlight)
            {
                return;
            }

            if (!launchSettingsLoaded)
            {
                Settings.Load();
                launchSettingsLoaded = true;
            }
            if (!ScaleDebug.Enabled || launchSamples >= 4 ||
                part == null || part.vessel == null || !FlightGlobals.ready ||
                part.vessel != FlightGlobals.ActiveVessel || part.vessel.packed || part.packed ||
                Time.realtimeSinceStartup < nextLaunchSample)
            {
                return;
            }

            var v = part.vessel;
            var body = part.rb;
            ++launchSamples;
            nextLaunchSample = Time.realtimeSinceStartup + 0.75f;
            ScaleDebug.Info(part, "weld-flight", "sample=" + launchSamples +
                "; situation=" + v.situation + "; landed=" + v.Landed +
                "; altitude=" + ScaleDebug.Format(v.altitude) +
                "; terrainAltitude=" + ScaleDebug.Format(v.terrainAltitude) +
                "; surfaceSpeed=" + ScaleDebug.Format(v.GetSrfVelocity().magnitude) +
                "; orbitalSpeed=" + ScaleDebug.Format(v.obt_speed) +
                "; verticalSpeed=" + ScaleDebug.Format(v.verticalSpeed) +
                "; partMass=" + ScaleDebug.Format(part.mass) +
                "; CoMOffset=" + ScaleDebug.Format(part.CoMOffset) +
                (body == null ? "; rigidbody=missing" :
                    "; rigidbodyMass=" + ScaleDebug.Format(body.mass) +
                    "; rigidbodyVelocity=" + ScaleDebug.Format(body.velocity) +
                    "; angularVelocity=" + ScaleDebug.Format(body.angularVelocity) +
                    "; centerOfMass=" + ScaleDebug.Format(body.centerOfMass) +
                    "; inertiaTensor=" + ScaleDebug.Format(body.inertiaTensor) +
                    "; kinematic=" + body.isKinematic));
            if (launchSamples != 1)
            {
                return;
            }

            int solid = 0, triggers = 0, inactive = 0;
            foreach (var c in part.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || c.GetComponentInParent<Part>() != part)
                {
                    continue;
                }

                if (!c.enabled || !c.gameObject.activeInHierarchy)
                {
                    ++inactive;
                    continue;
                }
                if (c.isTrigger)
                {
                    ++triggers;
                }
                else
                {
                    ++solid;
                }

                var b = c.bounds;
                if (solid + triggers <= 64)
                {
                    ScaleDebug.Info(part, "weld-flight", "collider=" + c.name +
                        "; type=" + c.GetType().Name + "; trigger=" + c.isTrigger +
                        "; bodyMatchesPart=" + (body != null && c.attachedRigidbody == body) +
                        "; centerRelative=" + ScaleDebug.Format(part.transform.InverseTransformPoint(b.center)) +
                        "; worldBoundsSize=" + ScaleDebug.Format(b.size));
                }
            }
            ScaleDebug.Info(part, "weld-flight", "collider totals: solid=" + solid +
                "; triggers=" + triggers + "; inactive=" + inactive);
        }

        // Read-only: do not force unpacking, reset velocities, or change collision state.
        private void LogWeldPhysicsSnapshot(string phase, bool includeColliders)
        {
            if (!HighLogic.LoadedSceneIsFlight || part == null)
            {
                return;
            }

            try
            {
                var v = part.vessel;
                var body = part.rb;
                var cfg = part.partInfo?.partConfig;
                string prefix = "[weld-physics] " + phase + "; part=" + part.name + "#" + part.GetInstanceID();
                GeometryLog.Info(prefix + "; configPhysics=" + (cfg == null ? "unknown" : cfg.GetValue("PhysicsSignificance") ?? "(default)") +
                    "; livePhysics=" + part.PhysicsSignificance + "; partMass=" + ScaleDebug.Format(part.mass) +
                    "; CoMOffset=" + ScaleDebug.Format(part.CoMOffset) + "; partPacked=" + part.packed +
                    "; flightReady=" + FlightGlobals.ready +
                    (body == null ? "; rigidbody=missing" : "; rigidbodyMass=" + ScaleDebug.Format(body.mass) +
                        "; rigidbodyVelocity=" + ScaleDebug.Format(body.velocity) + "; angularVelocity=" + ScaleDebug.Format(body.angularVelocity) +
                        "; inertiaTensor=" + ScaleDebug.Format(body.inertiaTensor) + "; centerOfMass=" + ScaleDebug.Format(body.centerOfMass) +
                        "; kinematic=" + body.isKinematic));
                if (v != null)
                {
                    GeometryLog.Info(prefix + "; situation=" + v.situation + "; vesselPacked=" + v.packed +
                        "; landed=" + v.Landed + "; root=" + (v.rootPart == part) + "; altitude=" + ScaleDebug.Format(v.altitude) +
                        "; surfaceSpeed=" + ScaleDebug.Format(v.GetSrfVelocity().magnitude) + "; orbitalSpeed=" + ScaleDebug.Format(v.obt_speed) +
                        "; verticalSpeed=" + ScaleDebug.Format(v.verticalSpeed));
                }

                if (!includeColliders)
                {
                    return;
                }

                int solid = 0, trigger = 0, inactive = 0, wrongBody = 0;
                foreach (var c in part.GetComponentsInChildren<Collider>(true))
                {
                    if (c == null || c.GetComponentInParent<Part>() != part)
                    {
                        continue;
                    }

                    if (!c.enabled || !c.gameObject.activeInHierarchy)
                    {
                        ++inactive;
                        continue;
                    }
                    if (c.isTrigger)
                    {
                        ++trigger;
                    }
                    else
                    {
                        ++solid;
                        if (body == null || c.attachedRigidbody != body)
                        {
                            ++wrongBody;
                        }
                    }
                    if (solid + trigger <= 64)
                    {
                        GeometryLog.Info(prefix + "; collider=" + GeometryPath(c.transform, part.transform) +
                            "; type=" + c.GetType().Name + "; trigger=" + c.isTrigger + "; layer=" + c.gameObject.layer +
                            "; tag=" + c.gameObject.tag + "; bodyMatchesPart=" + (body != null && c.attachedRigidbody == body) +
                            "; relativeCenter=" + ScaleDebug.Format(part.transform.InverseTransformPoint(c.bounds.center)) +
                            "; worldSize=" + ScaleDebug.Format(c.bounds.size));
                    }
                }
                GeometryLog.Info(prefix + "; solid=" + solid + "; triggers=" + trigger + "; inactive=" + inactive + "; solidWrongBody=" + wrongBody);
            }
            catch (Exception ex) { GeometryLog.Info("[weld-physics] snapshot unavailable: " + ex.Message); }
        }

        private void SampleWeldPhysicsStartup()
        {
            if (!HighLogic.LoadedSceneIsFlight || part == null || part.vessel == null ||
                part.vessel != FlightGlobals.ActiveVessel)
            {
                return;
            }

            if (!physicsReadyLogged && FlightGlobals.ready && !part.packed && !part.vessel.packed)
            {
                physicsReadyLogged = true;
                LogWeldPhysicsSnapshot("first unpacked flight-ready", true);
            }
            if (physicsSamples >= 8 || Time.realtimeSinceStartup < nextPhysicsSample)
            {
                return;
            }

            ++physicsSamples;
            nextPhysicsSample = Time.realtimeSinceStartup + 0.75f;
            LogWeldPhysicsSnapshot("startup sample " + physicsSamples, physicsSamples == 1);
        }

        private readonly Dictionary<ModuleLight, bool> weldLightStates = new Dictionary<ModuleLight, bool>();
        private readonly Dictionary<ModuleLight, float> weldLightPending = new Dictionary<ModuleLight, float>();
        private float nextWeldLightSample;
        private void SampleWeldLightStates()
        {
            if ((!HighLogic.LoadedSceneIsFlight && !HighLogic.LoadedSceneIsEditor) || part == null || part.Modules == null ||
                Time.realtimeSinceStartup < nextWeldLightSample)
            {
                return;
            }

            float now = Time.realtimeSinceStartup;
            nextWeldLightSample = now + 0.25f;
            foreach (var module in part.Modules)
            {
                ModuleLight light = module as ModuleLight;
                if (light == null)
                {
                    continue;
                }

                bool previous;
                if (!weldLightStates.TryGetValue(light, out previous) || previous != light.isOn)
                {
                    weldLightStates[light] = light.isOn;
                    weldLightPending[light] = now + 1.0f;
                }
                float due;
                if (!weldLightPending.TryGetValue(light, out due) || now < due)
                {
                    continue;
                }

                weldLightPending.Remove(light);
                List<string> details = new List<string>();
                if (light.lights != null)
                {
                    foreach (var lamp in light.lights)
                    {
                        if (lamp != null)
                        {
                            details.Add(lamp.name + ":enabled=" + lamp.enabled + ":intensity=" + lamp.intensity +
                            ":active=" + lamp.gameObject.activeInHierarchy + ":type=" + lamp.type + ":range=" + lamp.range +
                            ":angle=" + lamp.spotAngle + ":color=" + lamp.color + ":mask=" + lamp.cullingMask +
                            ":forward=" + lamp.transform.forward.ToString("F4") + ":position=" + part.transform.InverseTransformPoint(lamp.transform.position).ToString("F4"));
                        }
                    }
                }

                GeometryLog.Info("[weld-light] settled switch; part=" + part.name + "; moduleID=" + light.moduleID +
                    "; isOn=" + light.isOn + "; castLight=" + light.castLight + "; useAutoDim=" + light.useAutoDim +
                    "; useAnimationDim=" + light.useAnimationDim + "; animationName=" + light.animationName +
                    "; highlight=" + part.HighlightActive +
                    "; colorChanger=" + light.colorChanger + "; renderer=" + light.lightMeshRendererName +
                    "; lights=" + string.Join(", ", details.ToArray()));
            }
        }

        // Keep observing all controllers together. A single nonzero nozzle
        // does not establish that its opposite pair responds to translation.
        private sealed class RcsProbe
        {
            internal PartModule Module;
            internal MemberInfo Forces;
            internal string Name;
            internal bool Fired;
            internal readonly List<double> Values = new List<double>();
        }
        private readonly List<RcsProbe> rcsProbes = new List<RcsProbe>();
        private float nextRcsSample, rcsHeldSince;
        private int rcsCommand, rcsSnapshots;
        private bool rcsSettled;
        private static object RcsField(PartModule m, string field)
        {
            return ExponentBinding.Read(ExponentBinding.FindMember(m.GetType(), field), m);
        }
        private static string RcsSettings(PartModule m)
        {
            StringBuilder settings = new System.Text.StringBuilder();
            foreach (string field in new[] { "rcsEnabled", "enableX", "enableY", "enableZ", "enablePitch",
                "enableYaw", "enableRoll", "useZaxis", "thrusterPower", "thrustPercentage", "isJustForShow" })
            {
                object value = RcsField(m, field);
                if (value != null)
                {
                    settings.Append("; ").Append(field).Append('=').Append(value);
                }
            }
            return settings.ToString();
        }
        private void InspectWeldRcs()
        {
            foreach (var m in part.Modules)
            {
                if (m == null || (m.moduleName != "ModuleRCSFX" && m.moduleName != "ModuleRCS"))
                {
                    continue;
                }

                try
                {
                    ICollection transforms = RcsField(m, "thrusterTransforms") as System.Collections.ICollection;
                    var forces = ExponentBinding.FindMember(m.GetType(), "thrustForces");
                    string name = RcsField(m, "thrusterTransformName") as string ?? m.moduleName;
                    if (forces != null)
                    {
                        rcsProbes.Add(new RcsProbe { Module = m, Forces = forces, Name = name });
                    }

                    GeometryLog.Info("[weld-rcs] part=" + part.name + "; instance=" + m.GetInstanceID() +
                        "; thrusterTransformName=" + name + "; runningEffectName=" + RcsField(m, "runningEffectName") +
                        "; nozzleCount=" + (transforms == null ? "unknown" : transforms.Count.ToString()) +
                        "; isEnabled=" + m.isEnabled + "; forceField=" + (forces != null) + RcsSettings(m));
                    if (transforms == null)
                    {
                        continue;
                    }

                    int index = 0;
                    foreach (object entry in transforms)
                    {
                        Transform nozzle = entry as Transform;
                        string prefix = "[weld-rcs] geometry group=" + name + "; nozzle=" + index++;
                        GeometryLog.Info(nozzle == null ? prefix + "; missing" : prefix +
                            "; partPosition=" + part.transform.InverseTransformPoint(nozzle.position).ToString("F4") +
                            "; partUp=" + part.transform.InverseTransformDirection(nozzle.up).ToString("F4") +
                            "; partForward=" + part.transform.InverseTransformDirection(nozzle.forward).ToString("F4") +
                            "; active=" + nozzle.gameObject.activeInHierarchy);
                    }
                }
                catch (Exception ex) { GeometryLog.Info("[weld-rcs] inspection unavailable: " + ex.Message); }
            }
        }
        private static int RcsAxis(float value)
        {
            return value > 0.02f ? 1 : value < -0.02f ? -1 : 0;
        }
        private void SampleWeldRcs()
        {
            if (rcsProbes.Count == 0 || rcsSnapshots >= 48 || Time.realtimeSinceStartup < nextRcsSample)
            {
                return;
            }

            float now = Time.realtimeSinceStartup;
            nextRcsSample = now + 0.1f;
            if (!HighLogic.LoadedSceneIsFlight || part == null || part.packed || part.vessel == null ||
                part.vessel != FlightGlobals.ActiveVessel)
            {
                return;
            }

            var input = part.vessel.ctrlState;
            if (input == null)
            {
                return;
            }

            int translation = RcsAxis(input.X) + 3 * RcsAxis(input.Y) + 9 * RcsAxis(input.Z);
            int rotation = RcsAxis(input.pitch) + 3 * RcsAxis(input.yaw) + 9 * RcsAxis(input.roll);
            int command = translation + 27 * rotation;
            bool changed = command != rcsCommand;
            bool patternChanged = false, anyThrust = false;
            // Capture every controller in the same frame. An active nozzle on
            // another block must also trigger a record of the silent nozzles.
            for (int i = rcsProbes.Count - 1; i >= 0; --i)
            {
                var probe = rcsProbes[i];
                try
                {
                    IEnumerable values = ExponentBinding.Read(probe.Forces, probe.Module) as System.Collections.IEnumerable;
                    int index = 0;
                    if (values != null)
                    {
                        foreach (object value in values)
                        {
                            double force;
                            if (!ExponentBinding.Number(value, out force))
                            {
                                force = double.NaN;
                            }

                            bool active = Math.Abs(force) >= 1e-5;
                            if (index == probe.Values.Count)
                            {
                                probe.Values.Add(0d);
                            }

                            if (active != (Math.Abs(probe.Values[index]) >= 1e-5))
                            {
                                patternChanged = true;
                            }

                            probe.Values[index] = force;
                            anyThrust |= active;
                            if (!probe.Fired && active)
                            {
                                probe.Fired = true;
                                GeometryLog.Info("[weld-rcs] first observed thrust; instance=" + probe.Module.GetInstanceID() +
                                    "; group=" + probe.Name + "; nozzle=" + index + "; force=" + force);
                            }
                            ++index;
                        }
                    }

                    if (index < probe.Values.Count)
                    {
                        probe.Values.RemoveRange(index, probe.Values.Count - index);
                        patternChanged = true;
                    }
                }
                catch (Exception ex)
                {
                    GeometryLog.Info("[weld-rcs] force unavailable for " + probe.Name + ": " + ex.Message);
                    rcsProbes.RemoveAt(i);
                }
            }
            if (changed || patternChanged)
            {
                rcsCommand = command;
                rcsHeldSince = now;
                rcsSettled = false;
            }
            bool settled = (command != 0 || anyThrust) && !rcsSettled && now - rcsHeldSince >= 0.4f;
            if (!changed && !patternChanged && !settled && rcsSnapshots != 0)
            {
                return;
            }

            if (settled)
            {
                rcsSettled = true;
            }

            ++rcsSnapshots;
            string phase = settled ? " held" : changed ? " input" : patternChanged ? " force-change" : " baseline";
            string controls = "; XYZ=" + new Vector3(input.X, input.Y, input.Z).ToString("F3") +
                "; pitchYawRoll=" + new Vector3(input.pitch, input.yaw, input.roll).ToString("F3");
            foreach (var probe in rcsProbes)
            {
                if (probe.Module == null)
                {
                    continue;
                }

                StringBuilder row = new System.Text.StringBuilder();
                for (int index = 0; index < probe.Values.Count; ++index)
                {
                    if (index != 0)
                    {
                        row.Append(", ");
                    }

                    double force = probe.Values[index];
                    row.Append(index).Append('=').Append(double.IsNaN(force) ? "?" : force.ToString("G6", CultureInfo.InvariantCulture));
                }
                GeometryLog.Info("[weld-rcs] sample=" + rcsSnapshots + phase + "; instance=" + probe.Module.GetInstanceID() +
                    "; group=" + probe.Name + controls + "; forces=[" + (row.Length == 0 ? "unavailable" : row.ToString()) +
                    "]; isEnabled=" + probe.Module.isEnabled);
            }
        }
    }
}
