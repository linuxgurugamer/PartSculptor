// Eligible parts, connected selections, exclusions and editor highlights.
using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;
using ClickThroughFix;
using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    internal static partial class MorphedPartExportWindow
    {
        // Rebuild only on open, after an editor modification, or a slow fallback
        // refresh for mods that change modules/attachments without sending an event.
        // Keep the physical list for omissions, including parts hidden from selection.
        static void RefreshWeldCache()
        {
            var previousSelection = new HashSet<Part>(weldSelection);
            var vesselParts = EditorLogic.fetch != null && EditorLogic.fetch.ship != null
                ? new HashSet<Part>(EditorLogic.fetch.ship.parts) : new HashSet<Part>();
            var physical = MorphedPartExporter.ConnectedWeldParts(weldAnchor, vesselParts, true);
            weldDisplayRevision = -1;
            weldPhysicalParts.Clear();
            if (EditorLogic.fetch != null && EditorLogic.fetch.ship != null)
                weldPhysicalParts.AddRange(EditorLogic.fetch.ship.parts.Where(p => p != null && physical.Contains(p)));
            weldCandidates.Clear();
            if (EditorLogic.fetch != null && EditorLogic.fetch.ship != null)
                foreach (Part candidate in EditorLogic.fetch.ship.parts)
                    if (candidate != null && physical.Contains(candidate) &&
                        !MorphedPartExporter.HideWeldCandidate(candidate, freezeWeldSolar)) weldCandidates.Add(candidate);
            var allowed = new HashSet<Part>();
            var indices = new Dictionary<Part, int>();
            var exclusions = new Dictionary<Part, string>();
            for (int i = 0; i < weldCandidates.Count; ++i)
            {
                Part p = weldCandidates[i];
                if (p == null || !vesselParts.Contains(p)) continue;
                indices[p] = i;
                string exclusion = MorphedPartExporter.WeldExclusionReason(p, freezeWeldSolar);
                if (exclusion == null) allowed.Add(p);
                else exclusions[p] = exclusion;
            }
            // 'allowed' is already filtered. Do not run module/config checks again
            // while traversing the attachment graph.
            weldEligible = MorphedPartExporter.ConnectedWeldParts(weldAnchor, allowed, true);
            // Cache the same live/loaded-config identity used by final weld validation.
            weldEngineIdentities.Clear();
            foreach (Part candidate in weldEligible)
            {
                string identity = MorphedPartExporter.WeldEngineConfigIdentity(candidate,
                    candidate.partInfo != null ? candidate.partInfo.partConfig : null, WeldExclusions);
                if (identity != null) weldEngineIdentities[candidate] = identity;
            }
            weldRowLabels.Clear();
            for (int i = 0; i < weldCandidates.Count; ++i)
            {
                Part p = weldCandidates[i];
                if (p == null || !vesselParts.Contains(p))
                {
                    weldRowLabels.Add("(Removed part; reopen dialog)");
                    continue;
                }
                string title = p.partInfo != null ? p.partInfo.title : p.name;
                int parentIndex;
                string parentLabel = p.parent != null && indices.TryGetValue(p.parent, out parentIndex)
                    ? " (parent #" + (parentIndex + 1) + ")" : " (root)";
                string exclusion;
                string blockedLabel = exclusions.TryGetValue(p, out exclusion) ? " [Cannot weld: " + (exclusion == "Solar panel" && MorphedPartExporter.HasAnimatedWeldSolar(p) ? (freezeWeldSolar ? "unsupported solar controller or missing animation binding" : "enable static solar conversion") : exclusion) + "]" :
                    (!weldEligible.Contains(p) ? " [Not connected through eligible parts]" : "");
                string compoundLabel = MorphedPartExporter.HasWeldCompound(p) ? " [Compound part]" : "";
                weldRowLabels.Add((i + 1) + ". " + title + parentLabel + (p == weldAnchor ? " [reference]" : "") + compoundLabel + blockedLabel);
            }
            UpdateWeldSelection(previousSelection);
            weldCacheDirty = false;
            float now = Time.realtimeSinceStartup;
            nextWeldRefresh = now + WeldRefreshInterval;
            nextWeldDirtyRefresh = now + WeldDirtyRefreshInterval;
        }
        static string SelectedWeldEngineIdentity()
        {
            // Prefer the fixed reference, otherwise use the stable vessel row order.
            string identity;
            if (weldAnchor != null && weldSelection.Contains(weldAnchor) &&
                weldEngineIdentities.TryGetValue(weldAnchor, out identity)) return identity;
            foreach (Part candidate in weldCandidates)
                if (candidate != null && weldSelection.Contains(candidate) &&
                    weldEngineIdentities.TryGetValue(candidate, out identity)) return identity;
            return null;
        }
        static bool CompatibleWeldEngine(Part p, string selectedIdentity)
        {
            string identity;
            return selectedIdentity == null || !weldEngineIdentities.TryGetValue(p, out identity) ||
                string.Equals(selectedIdentity, identity, StringComparison.Ordinal);
        }
        static void SelectBranch(Part p, HashSet<Part> eligible)
        {
            SelectConnectedWeldParts(p, eligible, true);
        }
        static void SelectConnectedWeldParts(Part p, HashSet<Part> eligible, bool descendantsOnly)
        {
            if (p == null || !eligible.Contains(p)) return;
            // Keep the existing engine choice. With no engine selected, the first
            // reachable engine in traversal order establishes the restriction.
            if (weldEngineError != null) return;
            string identity = SelectedWeldEngineIdentity();
            var visited = new HashSet<Part>();
            var queue = new Queue<Part>();
            visited.Add(p);
            queue.Enqueue(p);
            while (queue.Count != 0)
            {
                Part current = queue.Dequeue();
                if (!CompatibleWeldEngine(current, identity)) continue;
                weldSelection.Add(current);
                if (identity == null) weldEngineIdentities.TryGetValue(current, out identity);
                // An incompatible engine cuts the traversal; do not jump over it
                // to select otherwise disconnected parts on its far side.
                Part parent = current.parent;
                if (!descendantsOnly && parent != null && eligible.Contains(parent) &&
                    parent.children.Contains(current) && visited.Add(parent)) queue.Enqueue(parent);
                foreach (Part child in current.children)
                    if (child != null && child.parent == current && eligible.Contains(child) &&
                        visited.Add(child)) queue.Enqueue(child);
            }
        }
        static void UpdateWeldSelection(HashSet<Part> previousSelection)
        {
            // A previously detached reference may have returned to the vessel.
            if (weldAnchor != null && weldEligible.Contains(weldAnchor)) weldSelection.Add(weldAnchor);
            weldSelection.IntersectWith(weldEligible);
            weldSelection.IntersectWith(MorphedPartExporter.ConnectedWeldParts(weldAnchor, weldSelection, true));
            string selectedEngine = SelectedWeldEngineIdentity();
            weldIncompatibleEngines.Clear();
            foreach (Part candidate in weldEngineIdentities.Keys)
                if (!CompatibleWeldEngine(candidate, selectedEngine)) weldIncompatibleEngines.Add(candidate);
            weldFrontier.Clear();
            foreach (Part p in weldSelection)
            {
                if (p.parent != null && weldEligible.Contains(p.parent) && p.parent.children.Contains(p))
                    weldFrontier.Add(p.parent);
                foreach (Part child in p.children)
                    if (child != null && child.parent == p && weldEligible.Contains(child)) weldFrontier.Add(child);
            }
            RefreshWeldHatches();
            string engineError = MorphedPartExporter.WeldEngineSelectionError(EffectiveWeldSelection(), WeldExclusions);
            if (!previousSelection.SetEquals(weldSelection) || engineError != weldEngineError)
            {
                ++weldRevision; confirmWeldWarning = false;
            }
            weldEngineError = engineError;
            RefreshWeldConfigRequirement();
            RefreshWeldModuleWarnings();
        }

        static void RefreshWeldHatches()
        {
            var effective = EffectiveWeldSelection();
            var live = StaticMuWriter.GetWeldHatches(weldCandidates.Where(p => p != null && effective.Contains(p)));
            Collider preferred = StaticMuWriter.ReferenceWeldHatch(weldAnchor, live);
            if (!weldHatches.SequenceEqual(live) || referenceWeldHatch != preferred)
            {
                weldHatches = live;
                referenceWeldHatch = preferred;
                // The reference hatch takes priority. Otherwise a changed list
                // invalidates the manual choice (except for an unambiguous single hatch).
                selectedWeldHatch = referenceWeldHatch != null ? referenceWeldHatch :
                    (live.Count == 1 ? live[0] : null);
                ++weldRevision;
                confirmWeldWarning = false;
            }
        }

        sealed class WeldHighlight
        {
            internal Part.HighlightType Type;
            internal Color Color;
            internal bool Active;
        }
        static readonly Dictionary<Part, WeldHighlight> weldHighlights = new Dictionary<Part, WeldHighlight>();
        static readonly Dictionary<Part, string> weldRowStates = new Dictionary<Part, string>();
        static readonly List<string> weldExcludedRows = new List<string>();
        static readonly List<Part> weldPhysicalParts = new List<Part>();
        static int weldDisplayRevision = -1;

        static void RestoreWeldHighlights(HashSet<Part> keep = null)
        {
            foreach (Part p in weldHighlights.Keys.ToArray())
            {
                if (p != null && keep != null && keep.Contains(p)) continue;
                var saved = weldHighlights[p];
                weldHighlights.Remove(p);
                if (p == null) continue;
                try
                {
                    p.SetHighlightType(saved.Type);
                    p.SetHighlightColor(saved.Color);
                    p.SetHighlight(saved.Active, false);
                }
                catch (Exception ex) { UnityEngine.Debug.LogWarning("PartSculptor: Unable to restore weld highlight " + ex.Message); }
            }
        }

        static string WeldOmissionReason(Part p, HashSet<Part> reachable)
        {
            string reason = MorphedPartExporter.WeldExclusionReason(p, freezeWeldSolar);
            if (reason != null) return reason;
            if (!reachable.Contains(p)) return "Not connected through eligible parts";
            if (weldIncompatibleEngines.Contains(p)) return "Incompatible engine";
            if (!weldSelection.Contains(p)) return "Not selected";
            if (!includeWeldSeparators && MorphedPartExporter.HasWeldSeparator(p))
                return "Engine plate, decoupler or separator removed by choice";
            if (includeWeldCompounds == false && MorphedPartExporter.HasWeldCompound(p))
                return "Compound part removed by choice";
            if (includeWeldCompounds == false && includeWeldSeparators) return "Disconnected by compound removal";
            if (includeWeldCompounds != false) return "Disconnected by removal of engine plate, decoupler or separator";
            return "Disconnected by removal of a compound part or separator";
        }

        static string WeldInclusionLabel(Part p)
        {
            if (MorphedPartExporter.HasWeldCompound(p))
                return includeWeldCompounds == true ? " [Appearance only]" : " [Choose in Weld Settings]";
            if (removeWeldFunctionality)
                return keepWeldIVAAndCrew ? " [Static, IVA and crew retained where applicable]" : " [Appearance only]";
            if (MorphedPartExporter.HasWeldSeparator(p)) return " [Appearance only]";
            if (MorphedPartExporter.HasWeldWheel(p))
                return includeWeldSeparators || !MorphedPartExporter.HasWeldWheel(p, WeldExclusions)
                    ? " [Appearance only — static gear]" : " [Wheel functionality blocks weld]";
            if (freezeWeldSolar && MorphedPartExporter.HasAnimatedWeldSolar(p)) return " [Fixed solar panel]";
            return "";
        }

        // Rebuild on Layout after a selection, option or vessel change. Keep the
        // control count stable during mouse events, including branch deselection.
        static void RefreshWeldDisplay()
        {
            if (weldDisplayRevision == weldRevision) return;
            var included = EffectiveWeldSelection();
            RestoreWeldHighlights(included);
            weldRowStates.Clear();
            weldExcludedRows.Clear();
            var listedParts = new HashSet<Part>(weldCandidates);
            int index = 0;
            foreach (Part p in weldPhysicalParts)
            {
                if (p == null) continue;
                bool listed = listedParts.Contains(p);
                if (listed) ++index;
                if (!included.Contains(p))
                {
                    string reason = WeldOmissionReason(p, weldEligible);
                    if (weldSelection.Contains(p)) weldRowStates[p] = " [Excluded — " + reason + "]";
                    string title = p.partInfo != null ? p.partInfo.title : p.name;
                    weldExcludedRows.Add((listed ? index + ". " : "") + title + " — " + reason);
                    continue;
                }
                weldRowStates[p] = WeldInclusionLabel(p);
                if (weldHighlights.ContainsKey(p)) continue;
                try
                {
                    weldHighlights[p] = new WeldHighlight { Type = p.highlightType, Color = p.highlightColor, Active = p.HighlightActive };
                    p.SetHighlightType(Part.HighlightType.AlwaysOn);
                    p.SetHighlightColor(p == weldAnchor ? Color.cyan : Color.green);
                    p.SetHighlight(true, false);
                }
                catch (Exception ex) { UnityEngine.Debug.LogWarning("PartSculptor: Unable to highlight weld selection " + ex.Message); }
            }
            weldDisplayRevision = weldRevision;
        }

        // Re-scan the physical vessel, not the filtered candidate list: hidden
        // tracking solar panels and decals must appear in the confirmation as omissions.
        static Dictionary<Part, string> CollectWeldOmissions()
        {
            if (EditorLogic.fetch == null || EditorLogic.fetch.ship == null)
                throw new InvalidOperationException("No editor vessel is available.");
            var vessel = new HashSet<Part>(EditorLogic.fetch.ship.parts);
            var connected = MorphedPartExporter.ConnectedWeldParts(weldAnchor, vessel, true);
            if (!connected.Contains(weldAnchor) || !weldSelection.IsSubsetOf(connected) || weldSelection.Count < 2)
                throw new InvalidOperationException("Weld selection changed. Review the selected parts.");
            var allowed = new HashSet<Part>(connected.Where(p => MorphedPartExporter.WeldExclusionReason(p, freezeWeldSolar) == null));
            var reachable = MorphedPartExporter.ConnectedWeldParts(weldAnchor, allowed, true);
            var effective = new HashSet<Part>(SelectedWeldParts());
            var omitted = new Dictionary<Part, string>();
            foreach (Part p in EditorLogic.fetch.ship.parts)
            {
                if (p == null || !connected.Contains(p) || effective.Contains(p)) continue;
                string reason = WeldOmissionReason(p, reachable);
                string title = p.partInfo != null ? p.partInfo.title : p.name;
                omitted[p] = title + " — " + reason;
            }
            return omitted;
        }

        static void DrawPartSelection(GUIStyle wrap)
        {
            if (Event.current.type == EventType.Layout) RefreshWeldDisplay();
            int referenceIndex = weldCandidates.IndexOf(weldAnchor);
            GUILayout.Label(referenceIndex >= 0 && referenceIndex < weldRowLabels.Count
                ? "Reference part — " + weldRowLabels[referenceIndex] : "Reference part unavailable", wrap);
            GUILayout.Label("Cyan marks the reference. Green marks other included parts. Checked parts excluded by Weld Settings are listed below.", wrap);
            var eligible = weldEligible;
            var selectionStyle = new GUIStyle(GUI.skin.toggle) { wordWrap = true, fixedHeight = 0f };
            GUILayout.BeginHorizontal();
            bool branch = GUILayout.Button("Select branch");
            bool all = GUILayout.Button("Select all");
            bool clear = GUILayout.Button("Clear selection");
            GUILayout.EndHorizontal();
            if (branch || all || clear)
            {
                var previousSelection = new HashSet<Part>(weldSelection);
                if (branch) SelectBranch(weldAnchor, eligible);
                if (all) SelectConnectedWeldParts(weldAnchor, eligible, false);
                if (clear) weldSelection.Clear();
                UpdateWeldSelection(previousSelection);
            }
            for (int i = 0; i < weldCandidates.Count; ++i)
            {
                Part p = weldCandidates[i];
                bool anchor = p == weldAnchor;
                bool oldEnabled = GUI.enabled;
                bool wasSelected = p != null && weldSelection.Contains(p);
                bool incompatible = p != null && weldIncompatibleEngines.Contains(p);
                // An engine which became incompatible after a live change must
                // still be removable; never allow a new incompatible selection.
                GUI.enabled = oldEnabled && p != null && !anchor && eligible.Contains(p) &&
                    (wasSelected || (!incompatible && weldFrontier.Contains(p)));
                // Always draw the same control type, even for a removed part.
                string rowLabel = i < weldRowLabels.Count ? weldRowLabels[i] : "(Unavailable; reopen dialog)";
                if (incompatible) rowLabel += " [Different engine]";
                string state;
                if (p != null && weldRowStates.TryGetValue(p, out state)) rowLabel += state;
                using (new GUILayout.HorizontalScope())
                {
                    bool selected = GUILayout.Toggle(wasSelected, "", selectionStyle);
                    GUILayout.Label(rowLabel);
                    bool changed = GUI.enabled && selected != wasSelected;
                    GUI.enabled = oldEnabled;
                    if (changed)
                    {
                        var previousSelection = new HashSet<Part>(weldSelection);
                        if (selected) weldSelection.Add(p); else weldSelection.Remove(p);
                        // Prune only after a real selection change, not for every row.
                        UpdateWeldSelection(previousSelection);
                    }
                }
            }
            GUILayout.Label("Selected parts: " + weldSelection.Count + " (minimum 2). Only parts attached to the selection can be added; removing a bridge deselects its disconnected branch. Procedural parts, Infernal Robotics and stock robotics parts cannot be welded, even as static snapshots. Engine plates, decouplers, separators, wheels and landing gear may be included without functionality. Animated solar panels are listed; enable static solar conversion to select eligible tracking panels. Unsupported tracking panels remain excluded; Conformal Decals cannot be welded.", wrap);
            if (weldIncompatibleEngines.Count != 0)
                GUILayout.Label("Only identical engines can be selected. Deselect all selected engines to choose a different engine type (unless the reference is an engine).", wrap);
        }
    }

    internal static partial class MorphedPartExporter
    {
        // Detect the actual module, not the part's title. No optional mod or DLC
        // assembly reference is required. Config checks also cover disabled or
        // unloaded modules; source/model paths cover static parts from these packs.
        internal static bool HideWeldCandidate(Part p, bool freezeSolar = false)
        {
            string reason = WeldExclusionReason(p, freezeSolar);
            return reason == "Conformal Decal" || (reason == "Solar panel" && !HasAnimatedWeldSolar(p));
        }
        internal static bool IsWeldCompoundModule(string name)
        {
            // CModuleLinkedMesh alone is sufficient (e.g. a patched External Fuel Duct).
            name = name == null ? null : name.Trim();
            return string.Equals(name, "CModuleStrut", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "CModuleLinkedMesh", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "CModuleFuelLine", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "CompoundPartModule", StringComparison.OrdinalIgnoreCase);
        }
        static bool IsWeldCompoundPartClass(Part p)
        {
            if (p == null) return false;
            for (Type type = p.GetType(); type != null; type = type.BaseType)
                if (string.Equals(type.Name, "CompoundPart", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        static bool HasWeldCompoundController(Part p)
        {
            if (p == null || p.Modules == null) return false;
            foreach (PartModule module in p.Modules)
            {
                if (module == null) continue;
                if (IsWeldCompoundModule(module.moduleName)) return true;
                for (Type type = module.GetType(); type != null; type = type.BaseType)
                    if (IsWeldCompoundModule(type.Name)) return true;
            }
            return false;
        }
        internal static bool HasWeldCompound(Part p)
        {
            if (p == null) return false;
            // Stock struts and External Fuel Duct are CompoundPart objects. A
            // patched config can replace/remove their original controller names.
            if (IsWeldCompoundPartClass(p)) return true;
            if (p.partInfo != null && (IsWeldCompoundPartClass(p.partInfo.partPrefab) ||
                string.Equals(p.partInfo.name, "fuelLine", StringComparison.OrdinalIgnoreCase))) return true;
            if (HasWeldCompoundController(p)) return true;
            if (p.partInfo != null && HasWeldCompoundController(p.partInfo.partPrefab)) return true;
            ConfigNode cfg = p.partInfo == null ? null : p.partInfo.partConfig;
            return cfg != null && (string.Equals(cfg.GetValue("module"), "CompoundPart", StringComparison.OrdinalIgnoreCase) ||
                WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(IsWeldCompoundModule)));
        }

        static string WeldModuleExclusion(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (name.StartsWith("ModuleConformal", StringComparison.OrdinalIgnoreCase))
                return "Conformal Decal";
            
            if (name.StartsWith("ModuleRobotic", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("ModuleRobotArmScanner", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("BaseServo", StringComparison.OrdinalIgnoreCase))
                return "Stock robotics part";
            if (name.StartsWith("ModuleIRServo", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("ModuleIRRobotic", StringComparison.OrdinalIgnoreCase))
                return "Infernal Robotics part";
            if (name.Equals("MuMechToggle", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("MuMechServo", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("IRServo", StringComparison.OrdinalIgnoreCase))
                return "Infernal Robotics part";
            if (name.StartsWith("Procedural", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("ModuleProcedural", StringComparison.OrdinalIgnoreCase) ||
                name.IndexOf("WingProcedural", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("ProceduralWing", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.Equals("WingManipulator", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("StretchyTanks", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("StretchySRB", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("ModulePartSculptorDoor", StringComparison.OrdinalIgnoreCase))
                return "Procedural part";
            return null;
        }

        static string WeldPathExclusion(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string normalized = "/" + path.Replace('\\', '/').Trim('/') + "/";
            if (normalized.IndexOf("/ConformalDecals/", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Conformal Decal";
            foreach (string folder in new[] { "MagicSmokeIndustries", "InfernalRobotics", "InfernalRoboticsNext", "InfernalRobotics-Next" })
                if (normalized.IndexOf("/" + folder + "/", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "Infernal Robotics part";
            if (normalized.IndexOf("/SquadExpansion/Serenity/Parts/Robotics/", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Stock robotics part";
            foreach (string folder in new[] { GeneratedPartsDirectory, "ProceduralParts", "ProceduralFairings", "B9_Aerospace_ProceduralWings", "ProceduralDynamics", "StretchyTanks", "StretchySRB", "StretchySRBs" })
                if (normalized.IndexOf("/" + folder + "/", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "Procedural part";
            return null;
        }

        internal static string WeldExclusionReason(Part p, bool freezeSolar = false)
        {
            if (p == null) return "Part is no longer available";
            var savedFuel = p.FindModuleImplementing<ModulePartSculptor>();
            if (savedFuel != null && !string.IsNullOrEmpty(savedFuel.sculptedFuelBlocks))
                return "Saved sculpted fuel configuration; export the individual part first";
            string blacklistReason = PartSculptorWhiteBlacklist.WeldingLockReason(p);
            if (blacklistReason != null) return blacklistReason;
            if (p.Modules != null)
                foreach (PartModule module in p.Modules)
                {
                    if (module == null) continue;
                    if (module is ModuleDeployableSolarPanel panel &&
                        (panel.GetType() != typeof(ModuleDeployableSolarPanel) || (panel.isTracking && !(freezeSolar && CanFreezeWeldSolar(panel))))) return "Solar panel";
                    string reason = WeldModuleExclusion(module.moduleName);
                    if (reason != null) return reason;
                    for (Type type = module.GetType(); type != null; type = type.BaseType)
                    {
                        if (type.FullName == "Expansions.Serenity.BaseServo") return "Stock robotics part";
                        string ns = type.Namespace ?? "";
                        if (ns.Equals("ConformalDecals", StringComparison.OrdinalIgnoreCase) ||
                            ns.StartsWith("ConformalDecals.", StringComparison.OrdinalIgnoreCase))
                            return "Conformal Decal";
                        if (ns.Equals("InfernalRobotics", StringComparison.OrdinalIgnoreCase) ||
                            ns.StartsWith("InfernalRobotics.", StringComparison.OrdinalIgnoreCase) ||
                            ns.Equals("InfernalRobotics_v3", StringComparison.OrdinalIgnoreCase) ||
                            ns.StartsWith("InfernalRobotics_v3.", StringComparison.OrdinalIgnoreCase))
                            return "Infernal Robotics part";
                        reason = WeldModuleExclusion(type.Name);
                        if (reason != null) return reason;
                    }
                }
            if (p.partInfo == null) return null;
            string pathReason = WeldPathExclusion(p.partInfo.partUrl) ?? WeldPathExclusion(p.partInfo.configFileFullName);
            if (pathReason != null) return pathReason;
            ConfigNode config = p.partInfo.partConfig;
            if (config == null) return null;
            foreach (ConfigNode module in config.GetNodes("MODULE"))
            {
                if (module.GetValues("name").Any(n => n == "ModuleDeployableSolarPanel") && !IsWeldNonTrackingSolar(module) && !FrozenSolarConfig(p, module, freezeSolar)) return "Solar panel";
                string reason = WeldModuleExclusion(module.GetValue("name"));
                if (reason != null) return reason;
            }
            foreach (ConfigNode model in config.GetNodes("MODEL"))
            {
                string reason = WeldPathExclusion(model.GetValue("model"));
                if (reason != null) return reason;
            }
            return null;
        }
        // Only reciprocal, live editor parent/child links count as connected.
        // includeExcluded is for displaying the physical vessel graph only.
        internal static HashSet<Part> ConnectedWeldParts(Part anchor, HashSet<Part> allowed, bool includeExcluded = false)
        {
            var reached = new HashSet<Part>();
            if (anchor == null || !allowed.Contains(anchor) ||
                (!includeExcluded && WeldExclusionReason(anchor) != null)) return reached;
            var queue = new Queue<Part>();
            reached.Add(anchor); queue.Enqueue(anchor);
            while (queue.Count != 0)
            {
                Part p = queue.Dequeue();
                if (p.parent != null && !reached.Contains(p.parent) && p.parent.children.Contains(p) && allowed.Contains(p.parent) &&
                    (includeExcluded || WeldExclusionReason(p.parent) == null) && reached.Add(p.parent)) queue.Enqueue(p.parent);
                foreach (Part child in p.children)
                    if (child != null && !reached.Contains(child) && child.parent == p && allowed.Contains(child) &&
                        (includeExcluded || WeldExclusionReason(child) == null) && reached.Add(child)) queue.Enqueue(child);
            }
            return reached;
        }
    }
}
