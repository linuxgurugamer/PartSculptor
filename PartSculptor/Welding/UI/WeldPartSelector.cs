// Eligible parts, connected selections, exclusions and editor highlights.
using System.Linq;
using System;
using System.Collections.Generic;

using UnityEngine;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    internal static partial class WeldedPartExportWindow
    {
        private static void PollWeldCache(float now)
        {
            // Most one-second checks require no graph, config or warning rebuild.
            // Keep a slower full scan for third-party changes outside WeldLiveState.
            if (!weldCacheDirty && now < nextWeldFullCheck && !session.RefreshLiveState() &&
                !InvalidateChangedWeldFiles())
            {
                nextWeldRefresh = now + WeldRefreshInterval;
                return;
            }
            RefreshWeldCache();
        }

        private static bool InvalidateChangedWeldFiles()
        {
            if (!session.Configs.EvictChanged())
            {
                return false;
            }

            session.Invalidate();
            confirmWeldWarning = false;
            return true;
        }

        // Rebuild only on open, after an editor modification, or a slow fallback
        // refresh for mods that change modules/attachments without sending an event.
        // Keep the physical list for omissions, including parts hidden from selection.
        private static void RefreshWeldCache()
        {
            // Direct actions (preview, fuel and export) bypass the poll timer.
            InvalidateChangedWeldFiles();
            if (session.Plan != null && session.Plan.SessionRevision != session.Revision)
            {
                confirmWeldWarning = false;
            }

            HashSet<Part> previousSelection = new HashSet<Part>(session.SelectedParts);
            var vesselParts = EditorLogic.fetch != null && EditorLogic.fetch.ship != null
                ? new HashSet<Part>(EditorLogic.fetch.ship.parts) : new HashSet<Part>();
            var physical = WeldedPartExporter.ConnectedWeldParts(session.ReferencePart, vesselParts, true);
            weldDisplayRevision = -1;
            weldPhysicalParts.Clear();
            if (EditorLogic.fetch != null && EditorLogic.fetch.ship != null)
            {
                weldPhysicalParts.AddRange(EditorLogic.fetch.ship.parts.Where(p => p != null && physical.Contains(p)));
            }

            var previousCandidates = session.Candidates.ToArray();
            session.Candidates.Clear();
            if (EditorLogic.fetch != null && EditorLogic.fetch.ship != null)
            {
                foreach (var candidate in EditorLogic.fetch.ship.parts)
                {
                    if (candidate != null && physical.Contains(candidate) &&
                        !WeldedPartExporter.HideWeldCandidate(candidate, session.FreezeSolarPanels))
                    {
                        session.AddCandidate(candidate);
                    }
                }
            }

            if (!session.Candidates.SequenceEqual(previousCandidates))
            {
                session.Invalidate();
                weldModulesDirty = true;
            }
            HashSet<Part> allowed = new HashSet<Part>();
            Dictionary<Part, int> indices = new Dictionary<Part, int>();
            Dictionary<Part, string> exclusions = new Dictionary<Part, string>();
            for (int i = 0; i < session.Candidates.Count; ++i)
            {
                var p = session.Candidates[i];
                if (p == null || !vesselParts.Contains(p))
                {
                    continue;
                }

                indices[p] = session.SourceId(p);
                string exclusion = WeldedPartExporter.WeldExclusionReason(p, session.FreezeSolarPanels);
                if (exclusion == null)
                {
                    allowed.Add(p);
                }
                else
                {
                    exclusions[p] = exclusion;
                }
            }
            // 'allowed' is already filtered. Do not run module/config checks again
            // while traversing the attachment graph.
            weldEligible = WeldedPartExporter.ConnectedWeldParts(session.ReferencePart, allowed, true);
            // Cache the same live/loaded-config identity used by final weld validation.
            weldEngineIdentities.Clear();
            foreach (var candidate in weldEligible)
            {
                string identity = session.RemoveFunctionality ? null : WeldedPartExporter.WeldEngineConfigIdentity(candidate,
                    candidate.partInfo?.partConfig, WeldExclusions);
                if (identity != null)
                {
                    weldEngineIdentities[candidate] = identity;
                }
            }
            weldRowLabels.Clear();
            for (int i = 0; i < session.Candidates.Count; ++i)
            {
                var p = session.Candidates[i];
                if (p == null || !vesselParts.Contains(p))
                {
                    weldRowLabels.Add("(Removed part; reopen dialog)");
                    continue;
                }
                string title = p.partInfo != null ? p.partInfo.title : p.name;
                int parentIndex;
                string parentLabel = p.parent != null && indices.TryGetValue(p.parent, out parentIndex)
                    ? " (parent #" + parentIndex + ")" : " (root)";
                string exclusion;
                string blockedLabel = exclusions.TryGetValue(p, out exclusion) ? " [Cannot weld: " + (exclusion == "Solar panel" && WeldedPartExporter.HasAnimatedWeldSolar(p) ? (!WeldRules.AllowSolarFreeze ? "static solar conversion disabled by Rules.cfg" :
                    session.FreezeSolarPanels ? "unsupported solar controller or missing animation binding" : "enable static solar conversion") : exclusion) + "]" :
                    (!weldEligible.Contains(p) ? " [Not connected through eligible parts]" : "");
                string compoundLabel = WeldedPartExporter.HasWeldCompound(p) ? " [Compound part]" : "";
                weldRowLabels.Add(session.SourceId(p) + ". " + title + parentLabel + (p == session.ReferencePart ? " [reference]" : "") + compoundLabel + blockedLabel);
            }
            UpdateWeldSelection(previousSelection);
            weldCacheDirty = false;
            float now = Time.realtimeSinceStartup;
            nextWeldRefresh = now + WeldRefreshInterval;
            nextWeldDirtyRefresh = now + WeldDirtyRefreshInterval;
            nextWeldFullCheck = now + WeldFullCheckInterval;
        }
        private static string SelectedWeldEngineIdentity()
        {
            // Prefer the fixed reference, otherwise use the stable vessel row order.
            string identity;
            if (session.ReferencePart != null && session.SelectedParts.Contains(session.ReferencePart) &&
                weldEngineIdentities.TryGetValue(session.ReferencePart, out identity))
            {
                return identity;
            }

            foreach (var candidate in session.Candidates)
            {
                if (candidate != null && session.SelectedParts.Contains(candidate) &&
                    weldEngineIdentities.TryGetValue(candidate, out identity))
                {
                    return identity;
                }
            }

            return null;
        }
        private static bool CompatibleWeldEngine(Part p, string selectedIdentity)
        {
            string identity;
            return selectedIdentity == null || !weldEngineIdentities.TryGetValue(p, out identity) ||
                string.Equals(selectedIdentity, identity, StringComparison.Ordinal);
        }
        private static void SelectBranch(Part p, HashSet<Part> eligible)
        {
            SelectConnectedWeldParts(p, eligible, true);
        }
        private static void SelectConnectedWeldParts(Part p, HashSet<Part> eligible, bool descendantsOnly)
        {
            if (p == null || !eligible.Contains(p))
            {
                return;
            }
            // Keep the existing engine choice. With no engine selected, the first
            // reachable engine in traversal order establishes the restriction.
            if (weldEngineError != null)
            {
                return;
            }

            string identity = SelectedWeldEngineIdentity();
            HashSet<Part> visited = new HashSet<Part>();
            Queue<Part> queue = new Queue<Part>();
            visited.Add(p);
            queue.Enqueue(p);
            while (queue.Count != 0)
            {
                var current = queue.Dequeue();
                if (!CompatibleWeldEngine(current, identity))
                {
                    continue;
                }

                session.SelectedParts.Add(current);
                if (identity == null)
                {
                    weldEngineIdentities.TryGetValue(current, out identity);
                }
                // An incompatible engine cuts the traversal; do not jump over it
                // to select otherwise disconnected parts on its far side.
                var parent = current.parent;
                if (!descendantsOnly && parent != null && eligible.Contains(parent) &&
                    parent.children.Contains(current) && visited.Add(parent))
                {
                    queue.Enqueue(parent);
                }

                foreach (var child in current.children)
                {
                    if (child != null && child.parent == current && eligible.Contains(child) &&
                        visited.Add(child))
                    {
                        queue.Enqueue(child);
                    }
                }
            }
        }
        private static void UpdateWeldSelection(HashSet<Part> previousSelection)
        {
            // A previously detached reference may have returned to the vessel.
            if (session.ReferencePart != null && weldEligible.Contains(session.ReferencePart))
            {
                session.SelectedParts.Add(session.ReferencePart);
            }

            session.SelectedParts.IntersectWith(weldEligible);
            session.SelectedParts.IntersectWith(WeldedPartExporter.ConnectedWeldParts(session.ReferencePart, session.SelectedParts, true));
            string selectedEngine = SelectedWeldEngineIdentity();
            weldIncompatibleEngines.Clear();
            foreach (var candidate in weldEngineIdentities.Keys)
            {
                if (!CompatibleWeldEngine(candidate, selectedEngine))
                {
                    weldIncompatibleEngines.Add(candidate);
                }
            }

            weldFrontier.Clear();
            foreach (var p in session.SelectedParts)
            {
                if (p.parent != null && weldEligible.Contains(p.parent) && p.parent.children.Contains(p))
                {
                    weldFrontier.Add(p.parent);
                }

                foreach (var child in p.children)
                {
                    if (child != null && child.parent == p && weldEligible.Contains(child))
                    {
                        weldFrontier.Add(child);
                    }
                }
            }
            selectionView = null;
            // This also establishes a new baseline immediately when the checked set changes.
            if (session.RefreshLiveState())
            {
                confirmWeldWarning = false;
            }

            RefreshWeldHatches();
            string engineError = session.RemoveFunctionality ? null : WeldedPartExporter.WeldEngineSelectionError(EffectiveWeldSelection(), WeldExclusions);
            if (!previousSelection.SetEquals(session.SelectedParts) || engineError != weldEngineError)
            {
                session.Invalidate();
                confirmWeldWarning = false;
            }
            weldEngineError = engineError;
            RefreshWeldConfigRequirement();
            RefreshWeldModuleWarnings();
        }

        private static void RefreshWeldHatches()
        {
            var effective = EffectiveWeldSelection();
            var live = StaticMuWriter.GetWeldHatches(session.Candidates.Where(p => p != null && effective.Contains(p)));
            var preferred = StaticMuWriter.ReferenceWeldHatch(session.ReferencePart, live);
            if (!weldHatches.SequenceEqual(live) || referenceWeldHatch != preferred)
            {
                weldHatches = live;
                referenceWeldHatch = preferred;
                // The reference hatch takes priority. Otherwise a changed list
                // invalidates the manual choice (except for an unambiguous single hatch).
                session.SelectedHatch = referenceWeldHatch ?? (live.Count == 1 ? live[0] : null);
                session.Invalidate();
                confirmWeldWarning = false;
            }
        }

        private sealed class WeldHighlight
        {
            internal Part.HighlightType Type;
            internal Color Color;
            internal bool Active;
        }
        private static readonly Dictionary<Part, WeldHighlight> weldHighlights = new Dictionary<Part, WeldHighlight>();
        private static readonly Dictionary<Part, string> weldRowStates = new Dictionary<Part, string>();
        private static readonly List<string> weldExcludedRows = new List<string>();
        private static readonly List<Part> weldPhysicalParts = new List<Part>();
        private static int weldDisplayRevision = -1;

        private static void RestoreWeldHighlights(HashSet<Part> keep = null)
        {
            foreach (var p in weldHighlights.Keys.ToArray())
            {
                if (p != null && keep != null && keep.Contains(p))
                {
                    continue;
                }

                var saved = weldHighlights[p];
                weldHighlights.Remove(p);
                if (p == null)
                {
                    continue;
                }

                try
                {
                    p.SetHighlightType(saved.Type);
                    p.SetHighlightColor(saved.Color);
                    p.SetHighlight(saved.Active, false);
                }
                catch (Exception ex) { Log.Warning("PartSculptor: Unable to restore weld highlight " + ex.Message); }
            }
        }

        private static string WeldOmissionReason(Part p, HashSet<Part> reachable)
        {
            string reason;
            return CurrentSelection().Excluded.TryGetValue(p, out reason)
                ? reason
                : WeldedPartExporter.WeldExclusionReason(p, session.FreezeSolarPanels) ??
                (!reachable.Contains(p) ? "Not connected through eligible parts" :
                weldIncompatibleEngines.Contains(p) ? "Incompatible engine" : "Not selected");
        }

        internal static string WeldInclusionLabel(Part p)
        {
            if (WeldedPartExporter.HasWeldCompound(p))
            {
                return session.IncludeCompoundParts == true ? " [Appearance only]" : " [Choose in Weld Settings]";
            }

            if (WeldRules.VisualOnlyReason(p) != null || WeldedPartExporter.SolarForShow(p))
            {
                return " [Appearance only]";
            }

            if (session.RemoveFunctionality)
            {
                return session.KeepIVAAndCrew ? " [Static, IVA and crew retained where applicable]" : " [Appearance only]";
            }

            return WeldedPartExporter.HasWeldSeparator(p)
                ? session.KeepSeparators ? " [Appearance only]" : " [Choose in Weld Settings]"
                : WeldedPartExporter.HasWeldWheel(p)
                ? session.KeepSeparators || !WeldedPartExporter.HasWeldWheel(p, WeldExclusions)
                    ? " [Appearance only — static gear]" : " [Wheel functionality blocks weld]"
                : session.FreezeSolarPanels && WeldedPartExporter.HasAnimatedWeldSolar(p) ? " [Fixed solar panel]" : "";
        }

        // Rebuild on Layout after a selection, option or vessel change. Keep the
        // control count stable during mouse events, including branch deselection.
        private static void RefreshWeldDisplay()
        {
            if (weldDisplayRevision == session.Revision)
            {
                return;
            }

            var draft = session.Plan;
            var included = draft.IncludedParts;
            RestoreWeldHighlights(included);
            weldRowStates.Clear();
            weldExcludedRows.Clear();
            foreach (var p in weldPhysicalParts)
            {
                if (p == null)
                {
                    continue;
                }

                WeldPartPlan entry;
                bool listed = draft.PartLookup.TryGetValue(p, out entry);
                if (!included.Contains(p))
                {
                    string reason = listed ? entry.Reason : WeldOmissionReason(p, weldEligible);
                    if (listed && entry.Selected)
                    {
                        weldRowStates[p] = entry.Action == WeldPartAction.PendingDecision
                        ? " [Choose in Weld Settings]" : " [Excluded — " + reason + "]";
                    }

                    string title = p.partInfo != null ? p.partInfo.title : p.name;
                    if (!listed || entry.Action != WeldPartAction.PendingDecision)
                    {
                        weldExcludedRows.Add((listed ? entry.SourceId + ". " : "") + title + " — " + reason);
                    }

                    continue;
                }
                weldRowStates[p] = string.IsNullOrEmpty(entry.Reason) ? "" : " " + entry.Reason;
                if (weldHighlights.ContainsKey(p))
                {
                    continue;
                }

                try
                {
                    weldHighlights[p] = new WeldHighlight { Type = p.highlightType, Color = p.highlightColor, Active = p.HighlightActive };
                    p.SetHighlightType(Part.HighlightType.AlwaysOn);
                    p.SetHighlightColor(p == session.ReferencePart ? Color.cyan : Color.green);
                    p.SetHighlight(true, false);
                }
                catch (Exception ex) { Log.Warning("PartSculptor: Unable to highlight weld selection " + ex.Message); }
            }
            weldDisplayRevision = session.Revision;
        }

        // Re-scan the physical vessel, not the filtered candidate list: hidden
        // tracking solar panels and decals must appear in the confirmation as omissions.
        private static Dictionary<Part, string> CollectWeldOmissions()
        {
            if (EditorLogic.fetch == null || EditorLogic.fetch.ship == null)
            {
                throw new InvalidOperationException("No editor vessel is available.");
            }

            HashSet<Part> vessel = new HashSet<Part>(EditorLogic.fetch.ship.parts);
            var connected = WeldedPartExporter.ConnectedWeldParts(session.ReferencePart, vessel, true);
            if (!connected.Contains(session.ReferencePart) || !session.SelectedParts.IsSubsetOf(connected) || session.SelectedParts.Count < WeldSettings.MinimumParts)
            {
                throw new InvalidOperationException("Weld selection changed. Review the selected parts.");
            }

            var resolved = WeldPlanBuilder.ResolveSelection(session, connected);
            HashSet<Part> effective = new HashSet<Part>(SelectedWeldParts(resolved));
            Dictionary<Part, string> omitted = new Dictionary<Part, string>();
            foreach (var p in EditorLogic.fetch.ship.parts)
            {
                if (p == null || !connected.Contains(p) || effective.Contains(p))
                {
                    continue;
                }

                string reason = resolved.Excluded[p];
                string title = p.partInfo != null ? p.partInfo.title : p.name;
                omitted[p] = title + " — " + reason;
            }
            return omitted;
        }

        private static void DrawPartSelection(GUIStyle wrap)
        {
            if (Event.current.type == EventType.Layout)
            {
                RefreshWeldDisplay();
            }

            var draft = session.Plan;
            int referenceIndex = draft.Parts.IndexOf(draft.ReferencePart);
            GUILayout.Label(referenceIndex >= 0 && referenceIndex < weldRowLabels.Count
                ? "Reference part — " + weldRowLabels[referenceIndex] : global::KSP.Localization.Localizer.Format("#PartSculptor_Reference_part_unavailabl"), wrap);
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Cyan_marks_the_reference_"), wrap);
            var eligible = weldEligible;
            var selectionStyle = Styles.selectionStyle;
            GUILayout.BeginHorizontal();
            bool branch = GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Select_branch"));
            bool all = GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Select_all"));
            bool clear = GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Clear_selection"));
            GUILayout.EndHorizontal();
            if (branch || all || clear)
            {
                HashSet<Part> previousSelection = new HashSet<Part>(session.SelectedParts);
                if (branch)
                {
                    SelectBranch(session.ReferencePart, eligible);
                }

                if (all)
                {
                    SelectConnectedWeldParts(session.ReferencePart, eligible, false);
                }

                if (clear)
                {
                    session.SelectedParts.Clear();
                }

                UpdateWeldSelection(previousSelection);
            }
            for (int i = 0; i < draft.Parts.Count; ++i)
            {
                var entry = draft.Parts[i];
                var p = entry.Part;
                bool anchor = entry.IsReferencePart;
                bool oldEnabled = GUI.enabled;
                bool wasSelected = p != null && entry.Selected;
                bool incompatible = p != null && weldIncompatibleEngines.Contains(p);
                // An engine which became incompatible after a live change must
                // still be removable; never allow a new incompatible selection.
                GUI.enabled = oldEnabled && p != null && !anchor && eligible.Contains(p) &&
                    (wasSelected || (!incompatible && weldFrontier.Contains(p)));
                // Always draw the same control type, even for a removed part.
                string rowLabel = i < weldRowLabels.Count ? weldRowLabels[i] : "(Unavailable; reopen dialog)";
                if (incompatible)
                {
                    rowLabel += " [Different engine]";
                }

                string state;
                if (p != null && weldRowStates.TryGetValue(p, out state))
                {
                    rowLabel += state;
                }

                using (new GUILayout.HorizontalScope())
                {
                    bool selected = GUILayout.Toggle(wasSelected, "", selectionStyle);
                    GUILayout.Label(rowLabel);
                    bool changed = GUI.enabled && selected != wasSelected;
                    GUI.enabled = oldEnabled;
                    if (changed)
                    {
                        HashSet<Part> previousSelection = new HashSet<Part>(session.SelectedParts);
                        if (selected)
                        {
                            session.SelectedParts.Add(p);
                        }
                        else
                        {
                            session.SelectedParts.Remove(p);
                        }
                        // Prune only after a real selection change, not for every row.
                        UpdateWeldSelection(previousSelection);
                    }
                }
            }
            GUILayout.Label("Selected parts: " + session.SelectedParts.Count + " (minimum " + WeldSettings.MinimumParts +
                "). Only parts attached to the selection can be added; removing a bridge deselects its disconnected branch. " +
                "Part exclusions and compatible static geometry are governed by Rules.cfg and Weld Settings. " +
                (WeldRules.AllowSolarFreeze ? "Animated solar panels are listed; enable static solar conversion to select eligible tracking panels. " :
                    "Static solar conversion is disabled by Rules.cfg. ") + "Unsupported tracking panels remain excluded.", wrap);
            if (weldIncompatibleEngines.Count != 0)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Only_identical_engines_ca"), wrap);
            }
        }
    }

    internal static partial class WeldedPartExporter
    {
        // Detect the actual module, not the part's title. No optional mod or DLC
        // assembly reference is required. Config checks also cover disabled or
        // unloaded modules; source/model paths cover static parts from these packs.
        internal static bool HideWeldCandidate(Part p, bool freezeSolar = false)
        {
            string reason = WeldExclusionReason(p, freezeSolar);
            return reason == "Solar panel" && !HasAnimatedWeldSolar(p);
        }
        internal static bool IsWeldCompoundModule(string name)
        {
            return WeldRules.Find(name?.Trim())?.Handler == "Compound";
        }
        internal static bool HasWeldCompound(Part p)
        {
            return WeldRules.IsCompound(p);
        }

        internal static string WeldExclusionReason(Part p, bool freezeSolar = false)
        {
            if (p == null)
            {
                return "Part is no longer available";
            }

            var savedFuel = p.FindModuleImplementing<ModulePartSculptor>();
            if (savedFuel != null && !string.IsNullOrEmpty(savedFuel.sculptedFuelBlocks))
            {
                return "Saved sculpted fuel configuration; export the individual part first";
            }

            string blacklistReason = PartSculptorWhiteBlacklist.WeldingLockReason(p);
            if (blacklistReason != null)
            {
                return blacklistReason;
            }

            string excludedRule = WeldRules.ExcludedModule(p);
            return excludedRule != null
                ? "Excluded by Rules.cfg: " + excludedRule
                : !SolarForShow(p) && HasUnsupportedWeldSolar(p, freezeSolar) ? "Solar panel" : null;
        }
        // Only reciprocal, live editor parent/child links count as connected.
        // includeExcluded is for displaying the physical vessel graph only.
        internal static HashSet<Part> ConnectedWeldParts(Part anchor, HashSet<Part> allowed, bool includeExcluded = false)
        {
            HashSet<Part> reached = new HashSet<Part>();
            if (anchor == null || !allowed.Contains(anchor) ||
                (!includeExcluded && WeldExclusionReason(anchor) != null))
            {
                return reached;
            }

            Queue<Part> queue = new Queue<Part>();
            reached.Add(anchor);
            queue.Enqueue(anchor);
            while (queue.Count != 0)
            {
                var p = queue.Dequeue();
                if (p.parent != null && !reached.Contains(p.parent) && p.parent.children.Contains(p) && allowed.Contains(p.parent) &&
                    (includeExcluded || WeldExclusionReason(p.parent) == null) && reached.Add(p.parent))
                {
                    queue.Enqueue(p.parent);
                }

                foreach (var child in p.children)
                {
                    if (child != null && !reached.Contains(child) && child.parent == p && allowed.Contains(child) &&
                        (includeExcluded || WeldExclusionReason(child) == null) && reached.Add(child))
                    {
                        queue.Enqueue(child);
                    }
                }
            }
            return reached;
        }
    }
}
