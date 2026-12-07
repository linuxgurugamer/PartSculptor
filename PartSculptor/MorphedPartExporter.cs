using System.Linq;
// Native KSP .mu v5 writer for static snapshots of the live editor model.
// File-format reference: https://github.com/taniwha/io_object_mu/blob/master/mu.py
// Independent implementation: Unity coordinates are already the native MU coordinates.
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
    public partial class ModulePartSculptor
    {
        [KSPEvent(guiActiveEditor = true, guiName = "Export morphed part...",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void ExportMorphedPart()
        {
            if (initialized && !IgnoreKerbalOrFlag && HighLogic.LoadedSceneIsEditor)
                MorphedPartExportWindow.Open(this);
        }

        [KSPEvent(guiActiveEditor = true, guiName = "Weld parts...",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void WeldParts()
        {
            if (!initialized || IgnoreKerbalOrFlag || !HighLogic.LoadedSceneIsEditor) return;
            string reason = MorphedPartExporter.WeldExclusionReason(part);
            if (reason != null)
            {
                PartSculptorScreenMessages.Post(part, "Cannot weld: " + reason,
                    Settings.screenMessageTime, ScreenMessageStyle.UPPER_CENTER, "WeldParts");
                return;
            }
            MorphedPartExportWindow.OpenWeld(this, part);
        }

        internal FaceMorphSupport GetWeldMorph(Transform liveModel, bool syncColliders)
        {
            if (!initialized || model != liveModel || IgnoreKerbalOrFlag)
                throw new InvalidOperationException("PartSculptor model is not ready for welding: " + part.name);
            if (syncColliders && faceMorph != null) faceMorph.SyncRingColliderStates();
            return faceMorph;
        }

        internal MorphedPartExporter.ExportPlan GetExportPlan(bool useOriginalConfig = false)
        {
            return MorphedPartExporter.CreatePlan(part, model, useOriginalConfig);
        }

        internal string PreviewExportConfig(string name, MorphedPartExporter.ExportPlan plan)
        {
            double mass, cost;
            PrepareExport(plan, out mass, out cost);
            return MorphedPartExporter.BuildConfigText(part, name, plan, mass, cost);
        }

        internal string ExportCurrentPart(string name, MorphedPartExporter.ExportPlan plan,
            string editedConfig = null, string editBaseline = null)
        {
            double mass, cost;
            PrepareExport(plan, out mass, out cost);
            if (faceMorph != null) faceMorph.SyncRingColliderStates();
            return MorphedPartExporter.Export(part, model, name, plan, mass, cost, faceMorph, editedConfig, editBaseline);
        }

        // Preview and export share the same mass/cost and config preparation.
        void PrepareExport(MorphedPartExporter.ExportPlan plan, out double mass, out double cost)
        {
            if (!initialized || IgnoreKerbalOrFlag || !HighLogic.LoadedSceneIsEditor || part == null || model == null)
                throw new InvalidOperationException("Select an initialized part in the editor.");
            plan.Validate(part, model);
            float baseMass = NativeDryMass(part.mass);
            float baseCost = BaseDryCost(0f);
            var situation = default(ModifierStagingSituation);
            // Bake only modifiers that will NOT exist on the exported part.
            mass = baseMass + GetModuleMass(baseMass, situation);
            cost = baseCost + GetModuleCost(baseCost, situation);
            foreach (PartModule m in part.Modules)
            {
                if (m == null || m == this || !m.isEnabled || plan.Keep(m)) continue;
                var mm = m as IPartMassModifier;
                var cm = m as IPartCostModifier;
                if (mm != null) mass += mm.GetModuleMass(baseMass, situation);
                if (cm != null) cost += cm.GetModuleCost(baseCost, situation);
            }
        }
    }

    internal static class MorphedPartExportWindow
    {
        const int WindowId = 0x514347;
        static ModulePartSculptor owner;
        const float PreferredWidth = 600f, PreferredHeight = 480f;
        const float ScreenMargin = 8f, Padding = 12f, TitleHeight = 28f, FooterHeight = 44f;
        static Rect window = new Rect(180, 160, PreferredWidth, PreferredHeight);
        static string name = "";
        static string status = "";
        static MorphedPartExporter.ExportPlan plan;
        static bool review;
        static bool? requestedOriginalConfig;
        static Vector2 bodyScroll;
        static bool failed;
        const int PreviewWindowId = 0x514348;
        static Rect previewWindow = new Rect(150, 100, 760, 600);
        static bool previewOpen;
        static bool? requestedPreview;
        static Vector2 previewScroll;
        static string previewText, previewBaseline, previewStatus;
        static string savedConfig, savedBaseline;
        static bool welding, removeWeldFunctionality, confirmWeldWarning, weldUseOriginalConfig;
        static bool weldCompleted, weldCompletionPending;
        static int weldRevision, previewWeldRevision, savedWeldRevision;
        static Part weldAnchor;
        static readonly List<Part> weldCandidates = new List<Part>();
        static readonly HashSet<Part> weldSelection = new HashSet<Part>();
        // The original row order remains fixed for the life of the dialog. IMGUI
        // runs multiple times per frame; expensive eligibility checks are not UI work.
        static readonly List<string> weldRowLabels = new List<string>();
        static HashSet<Part> weldEligible = new HashSet<Part>();
        static readonly HashSet<Part> weldFrontier = new HashSet<Part>();
        static bool weldCacheDirty;
        static MorphedPartExporter.WeldFeatures weldFeatures;
        static string weldRetainWarning, weldRemoveWarning, weldRemoveLabel;
        static float nextWeldRefresh, nextWeldDirtyRefresh;
        const float WeldRefreshInterval = 1f, WeldDirtyRefreshInterval = 0.2f;

        internal static void MarkWeldDirty()
        {
            if (owner != null && welding) weldCacheDirty = true;
        }
        static void ClearWeldCache()
        {
            weldAnchor = null;
            weldCandidates.Clear();
            weldSelection.Clear();
            weldRowLabels.Clear();
            weldEligible.Clear();
            weldFrontier.Clear();
            weldCacheDirty = true;
            weldFeatures = MorphedPartExporter.WeldFeatures.None;
            weldRetainWarning = weldRemoveWarning = null;
            weldRemoveLabel = "Static snapshot (geometry and resources only)";
            nextWeldRefresh = nextWeldDirtyRefresh = 0f;
        }
        internal static void OpenWeld(ModulePartSculptor module, Part anchor)
        {
            owner = module;
            ClearPreview();
            welding = true;
            weldCompleted = weldCompletionPending = false;
            removeWeldFunctionality = false;
            weldUseOriginalConfig = true;
            confirmWeldWarning = false;
            weldRevision = 0;
            ClearWeldCache();
            weldAnchor = anchor;
            plan = null;
            name = "";
            status = "";
            failed = false;
            bodyScroll = Vector2.zero;
            requestedOriginalConfig = null;
            try
            {
                if (EditorLogic.fetch == null || EditorLogic.fetch.ship == null || anchor == null)
                    throw new InvalidOperationException("No editor vessel is available.");
                var vesselParts = new HashSet<Part>(EditorLogic.fetch.ship.parts);
                string exclusion = MorphedPartExporter.WeldExclusionReason(anchor);
                if (exclusion != null) throw new InvalidOperationException("Cannot weld reference part: " + exclusion);
                // Include blocked rows for explanation only; selection uses the eligible graph.
                var connected = MorphedPartExporter.ConnectedWeldParts(anchor, vesselParts, true);
                if (!connected.Contains(anchor)) throw new InvalidOperationException("Reference part is no longer attached to the vessel.");
                foreach (Part candidate in EditorLogic.fetch.ship.parts)
                    if (candidate != null && connected.Contains(candidate)) weldCandidates.Add(candidate);
                weldSelection.Add(anchor);
                name = MorphedPartExporter.SuggestName(anchor.partInfo.name, true);
                RefreshWeldCache();
            }
            catch (Exception ex) { failed = true; status = ex.Message; }
            FitWindowToScreen();
        }
        static List<Part> SelectedWeldParts()
        {
            var selected = new List<Part>();
            // Anchor first for a stable coordinate system and node IDs.
            if (weldAnchor != null) selected.Add(weldAnchor);
            foreach (Part candidate in weldCandidates)
                if (candidate != weldAnchor && weldSelection.Contains(candidate)) selected.Add(candidate);
            if (selected.Count != weldSelection.Count)
                throw new InvalidOperationException("Selection changed. Reopen Weld parts.");
            return selected;
        }
        // Rebuild only on open, after an editor modification, or a slow fallback
        // refresh for mods that change modules/attachments without sending an event.
        // Only existing rows are considered; reopen to include newly added parts.
        static void RefreshWeldCache()
        {
            var previousSelection = new HashSet<Part>(weldSelection);
            var vesselParts = EditorLogic.fetch != null && EditorLogic.fetch.ship != null
                ? new HashSet<Part>(EditorLogic.fetch.ship.parts) : new HashSet<Part>();
            var allowed = new HashSet<Part>();
            var indices = new Dictionary<Part, int>();
            var exclusions = new Dictionary<Part, string>();
            for (int i = 0; i < weldCandidates.Count; ++i)
            {
                Part p = weldCandidates[i];
                if (p == null || !vesselParts.Contains(p)) continue;
                indices[p] = i;
                string exclusion = MorphedPartExporter.WeldExclusionReason(p);
                if (exclusion == null) allowed.Add(p);
                else exclusions[p] = exclusion;
            }
            // 'allowed' is already filtered. Do not run module/config checks again
            // while traversing the attachment graph.
            weldEligible = MorphedPartExporter.ConnectedWeldParts(weldAnchor, allowed, true);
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
                string blockedLabel = exclusions.TryGetValue(p, out exclusion) ? " [Cannot weld: " + exclusion + "]" :
                    (!weldEligible.Contains(p) ? " [Not connected through eligible parts]" : "");
                weldRowLabels.Add((i + 1) + ". " + title + parentLabel + (p == weldAnchor ? " [reference]" : "") + blockedLabel);
            }
            UpdateWeldSelection(previousSelection);
            weldCacheDirty = false;
            float now = Time.realtimeSinceStartup;
            nextWeldRefresh = now + WeldRefreshInterval;
            nextWeldDirtyRefresh = now + WeldDirtyRefreshInterval;
        }
        static void SelectBranch(Part p, HashSet<Part> eligible)
        {
            if (p == null || !eligible.Contains(p)) return;
            weldSelection.Add(p);
            foreach (Part child in p.children)
                if (child != null && child.parent == p) SelectBranch(child, eligible);
        }
        static void UpdateWeldSelection(HashSet<Part> previousSelection)
        {
            // A previously detached reference may have returned to the vessel.
            if (weldAnchor != null && weldEligible.Contains(weldAnchor)) weldSelection.Add(weldAnchor);
            weldSelection.IntersectWith(weldEligible);
            weldSelection.IntersectWith(MorphedPartExporter.ConnectedWeldParts(weldAnchor, weldSelection, true));
            weldFrontier.Clear();
            foreach (Part p in weldSelection)
            {
                if (p.parent != null && weldEligible.Contains(p.parent) && p.parent.children.Contains(p))
                    weldFrontier.Add(p.parent);
                foreach (Part child in p.children)
                    if (child != null && child.parent == p && weldEligible.Contains(child)) weldFrontier.Add(child);
            }
            var features = MorphedPartExporter.GetWeldFeatures(weldSelection);
            if (!previousSelection.SetEquals(weldSelection) || features != weldFeatures)
            {
                ++weldRevision; confirmWeldWarning = false;
            }
            weldFeatures = features;
            weldRetainWarning = MorphedPartExporter.WeldWarning(features, false);
            weldRemoveWarning = MorphedPartExporter.WeldWarning(features, true);
            weldRemoveLabel = MorphedPartExporter.WeldRemoveLabel(features);
        }
        static string WeldConfigBasis()
        {
            return weldUseOriginalConfig ? "original files before ModuleManager" : "loaded configs after ModuleManager";
        }
        static string WeldConfigText()
        {
            return MorphedPartExporter.BuildWeldedConfigText(weldAnchor, SelectedWeldParts(), name, removeWeldFunctionality, weldUseOriginalConfig);
        }
        static void DrawWeldComplete(int id)
        {
            GUIStyle wrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
            Rect body = new Rect(Padding, TitleHeight, window.width - 2f * Padding,
                Mathf.Max(1f, window.height - TitleHeight - FooterHeight));
            GUILayout.BeginArea(body);
            bodyScroll = GUILayout.BeginScrollView(bodyScroll);
            GUILayout.Label(status, wrap);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            float w = Mathf.Min(120f, window.width - 2f * Padding);
            if (GUI.Button(new Rect((window.width - w) / 2f, window.height - FooterHeight + 5f,
                w, FooterHeight - 12f), "Close"))
            { owner = null; ClearPreview(); ClearWeldCache(); }
            GUI.DragWindow(new Rect(0f, 0f, window.width, TitleHeight));
        }
        static void DrawWeld(int id)
        {
            Rect body = new Rect(Padding, TitleHeight, window.width - 2f * Padding,
                Mathf.Max(1f, window.height - TitleHeight - FooterHeight));
            GUILayout.BeginArea(body);
            bodyScroll = GUILayout.BeginScrollView(bodyScroll, GUILayout.ExpandHeight(true));
            GUIStyle wrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
            GUILayout.Label("Select connected vessel parts. The starting part is the fixed reference for the exported model.", wrap);
            GUILayout.Label("New part name (letters, numbers, underscores and dashes only)", wrap);
            name = GUILayout.TextField(name, 80);
            string error = MorphedPartExporter.NameError(name);
            GUILayout.Label("Output: GameData/" + MorphedPartExporter.ExportDirectory + "/" + (error == null ? name : "<part-name>"), wrap);
            var eligible = weldEligible;
            GUILayout.BeginHorizontal();
            bool branch = GUILayout.Button("Select branch");
            bool all = GUILayout.Button("Select all");
            bool clear = GUILayout.Button("Clear selection");
            GUILayout.EndHorizontal();
            if (branch || all || clear)
            {
                var previousSelection = new HashSet<Part>(weldSelection);
                if (branch) SelectBranch(weldAnchor, eligible);
                if (all) weldSelection.UnionWith(eligible);
                if (clear) weldSelection.Clear();
                UpdateWeldSelection(previousSelection);
            }
            for (int i = 0; i < weldCandidates.Count; ++i)
            {
                Part p = weldCandidates[i];
                bool anchor = p == weldAnchor;
                bool oldEnabled = GUI.enabled;
                bool wasSelected = p != null && weldSelection.Contains(p);
                GUI.enabled = oldEnabled && p != null && !anchor && eligible.Contains(p) && (wasSelected || weldFrontier.Contains(p));
                // Always draw the same control type, even for a removed part.
                bool selected = GUILayout.Toggle(wasSelected, i < weldRowLabels.Count ? weldRowLabels[i] : "(Unavailable; reopen dialog)");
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
            GUILayout.Label("Selected parts: " + weldSelection.Count + " (minimum 2). Only parts attached to the selection can be added; removing a bridge deselects its disconnected branch. Procedural parts and Infernal Robotics or stock robotics parts cannot be welded, even as static snapshots.", wrap);
            GUILayout.Label("Config source for all selected parts:", wrap);
            int configSource = GUILayout.SelectionGrid(weldUseOriginalConfig ? 0 : 1,
                new[] { "Original config files", "After ModuleManager patches" }, 2);
            if ((configSource == 0 || configSource == 1) && (configSource == 0) != weldUseOriginalConfig)
            {
                weldUseOriginalConfig = configSource == 0;
                ++weldRevision; confirmWeldWarning = false;
                // A preview saved under the other source must never be displayed or exported.
                ClearPreview();
                failed = false;
                status = "Config source changed to " + WeldConfigBasis() + ". Preview will be regenerated.";
            }
            GUILayout.Label("Active config source: " + WeldConfigBasis(), wrap);
            GUILayout.Label("Original file comments are preserved in either mode. Live geometry, resources, mass, cost and crew are still combined from the vessel.", wrap);
            if (weldUseOriginalConfig)
                GUILayout.Label("Original configs may contain different modules or conditional nodes. Review the preview carefully; a missing literal PART blocks export in this mode. ModuleManager will still process the new part on restart.", wrap);
            bool staticOnly = GUILayout.Toggle(removeWeldFunctionality, weldUseOriginalConfig ? "Remove functional modules, IVA and crew (static snapshot)" : weldRemoveLabel);
            if (staticOnly != removeWeldFunctionality) { removeWeldFunctionality = staticOnly; ++weldRevision; confirmWeldWarning = false; }
            bool hasFunctionality = weldUseOriginalConfig || weldFeatures != MorphedPartExporter.WeldFeatures.None;
            GUIStyle warning = new GUIStyle(wrap) { fontStyle = FontStyle.Bold };
            warning.normal.textColor = Color.yellow;
            GUILayout.Label(weldFeatures != MorphedPartExporter.WeldFeatures.None ? (removeWeldFunctionality ? weldRemoveWarning : weldRetainWarning) :
                "Geometry, mass, cost and resources are combined. Numeric config properties use the lowest value; title and description come from the reference part. The original vessel is unchanged.", hasFunctionality ? warning : wrap);
            bool warningEnabled = GUI.enabled;
            GUI.enabled = warningEnabled && hasFunctionality;
            confirmWeldWarning = GUILayout.Toggle(hasFunctionality && confirmWeldWarning, "I understand the weld warning");
            GUI.enabled = warningEnabled;
            if (savedConfig != null) GUILayout.Label("Saved config edits will be used. If selection or values change, review the preview again.", wrap);
            if (error != null) GUILayout.Label(error, wrap);
            if (!string.IsNullOrEmpty(status))
            {
                GUIStyle style = new GUIStyle(wrap);
                if (failed) { style.fontStyle = FontStyle.Bold; style.normal.textColor = Color.red; }
                GUILayout.Label(status, style);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            float y = window.height - FooterHeight + 5f, h = FooterHeight - 12f;
            float w = Mathf.Max(1f, (window.width - 4f * Padding) / 3f);
            bool enabled = GUI.enabled;
            try
            {
                GUI.enabled = enabled && error == null && weldSelection.Count >= 2 && (!hasFunctionality || confirmWeldWarning);
                if (GUI.Button(new Rect(Padding, y, w, h), "Preview config")) OpenPreview();
                if (GUI.Button(new Rect(2f * Padding + w, y, w, h), "Export welded part"))
                {
                    try
                    {
                        ValidateWeldWarning();
                        if (savedConfig != null && savedWeldRevision != weldRevision)
                            throw new InvalidOperationException("Selection changed. Reopen Preview config, reset to generated and review your edits.");
                        status = "Exported to " + MorphedPartExporter.ExportWelded(weldAnchor, SelectedWeldParts(), name, savedConfig, savedBaseline, removeWeldFunctionality, weldUseOriginalConfig) + "\nRestart KSP to load the new part.";
                        failed = false;
                        weldCompletionPending = true;
                    }
                    catch (Exception ex) { failed = true; status = ex.Message; ScaleDebug.RestoreWarning("Part weld failed: " + ex); }
                    bodyScroll.y = float.MaxValue;
                }
            }
            finally { GUI.enabled = enabled; }
            if (GUI.Button(new Rect(3f * Padding + 2f * w, y, w, h), "Close"))
            { owner = null; ClearPreview(); ClearWeldCache(); }
            GUI.DragWindow(new Rect(0f, 0f, window.width, TitleHeight));
        }

        internal static void Open(ModulePartSculptor module)
        {
            owner = module;
            ClearPreview();
            welding = false;
            weldCompleted = weldCompletionPending = false;
            ClearWeldCache();
            name = "";
            status = "";
            failed = false;
            plan = null;
            review = false;
            requestedOriginalConfig = null;
            bodyScroll = Vector2.zero;
            try
            {
                plan = owner.GetExportPlan();
                review = plan.HasIssues;
                name = MorphedPartExporter.SuggestName(plan.SourceName);
            }
            catch (Exception ex) { failed = true; status = ex.Message; }
            FitWindowToScreen();
        }
        // Keep the entire dialog on-screen, not just a draggable title corner.
        static void FitWindowToScreen()
        {
            window.width = Mathf.Min(PreferredWidth, Mathf.Max(1f, Screen.width - 2f * ScreenMargin));
            window.height = Mathf.Min(PreferredHeight, Mathf.Max(1f, Screen.height - 2f * ScreenMargin));
            window.x = Mathf.Clamp(window.x, ScreenMargin, Mathf.Max(ScreenMargin, Screen.width - ScreenMargin - window.width));
            window.y = Mathf.Clamp(window.y, ScreenMargin, Mathf.Max(ScreenMargin, Screen.height - ScreenMargin - window.height));
        }
        internal static void CloseFor(ModulePartSculptor module)
        {
            if (owner == module) { owner = null; ClearPreview(); ClearWeldCache(); }
        }
        static void ClearPreview()
        {
            previewOpen = false;
            requestedPreview = null;
            previewText = previewBaseline = previewStatus = savedConfig = savedBaseline = null;
            previewScroll = Vector2.zero;
        }
        static void FitPreviewToScreen()
        {
            previewWindow.width = Mathf.Min(760f, Mathf.Max(1f, Screen.width - 2f * ScreenMargin));
            previewWindow.height = Mathf.Min(600f, Mathf.Max(1f, Screen.height - 2f * ScreenMargin));
            previewWindow.x = Mathf.Clamp(previewWindow.x, ScreenMargin, Mathf.Max(ScreenMargin, Screen.width - ScreenMargin - previewWindow.width));
            previewWindow.y = Mathf.Clamp(previewWindow.y, ScreenMargin, Mathf.Max(ScreenMargin, Screen.height - ScreenMargin - previewWindow.height));
        }
        internal static void DrawFor(ModulePartSculptor module)
        {
            if (owner == null || owner != module || !HighLogic.LoadedSceneIsEditor) return;
            FitWindowToScreen();
            GUISkin old = GUI.skin;
            try
            {
                GUI.skin = ScaleUserSettings.WindowSkin(old);
                // Switch windows on Layout, keeping IMGUI control IDs stable.
                if (Event.current.type == EventType.Layout && requestedPreview.HasValue)
                {
                    previewOpen = requestedPreview.Value;
                    requestedPreview = null;
                }
                if (previewOpen)
                {
                    FitPreviewToScreen();
                    previewWindow = ClickThruBlocker.GUIWindow(PreviewWindowId, previewWindow, DrawPreview, "PartSculptor - Edit export config");
                    FitPreviewToScreen();
                }
                else
                {
                    if (welding && weldCompletionPending && Event.current.type == EventType.Layout)
                    {
                        weldCompletionPending = false;
                        weldCompleted = true;
                        ClearPreview();
                        ClearWeldCache();
                        bodyScroll = Vector2.zero;
                    }
                    if (welding && weldCompleted)
                        window = ClickThruBlocker.GUIWindow(WindowId, window, DrawWeldComplete, "PartSculptor - Weld complete");
                    else if (welding)
                    {
                        // Coalesce bursts of editor notifications; no scanning on Repaint.
                        if (Event.current.type == EventType.Layout)
                        {
                            float now = Time.realtimeSinceStartup;
                            if (now >= nextWeldRefresh || (weldCacheDirty && now >= nextWeldDirtyRefresh))
                                RefreshWeldCache();
                        }
                        window = ClickThruBlocker.GUIWindow(WindowId, window, DrawWeld, "PartSculptor - Weld parts");
                    }
                    else window = ClickThruBlocker.GUIWindow(WindowId, window, Draw, "PartSculptor - Export morphed part");
                    FitWindowToScreen();
                }
            }
            finally { GUI.skin = old; }
        }
        static void ApplyRequestedConfigSource()
        {
            // A source change can replace the entire variable-height module list.
            // Apply before the next Layout, not halfway through a mouse event.
            if (Event.current.type != EventType.Layout || !requestedOriginalConfig.HasValue) return;
            bool originalConfig = requestedOriginalConfig.Value;
            requestedOriginalConfig = null;
            if (plan == null || originalConfig == plan.UseOriginalConfig) return;
            try
            {
                // Build a complete new plan before replacing the old one.
                // Choices from a different source must not be silently reused.
                var replacement = owner.GetExportPlan(originalConfig);
                plan = replacement;
                ClearPreview();
                review = plan.HasIssues;
                failed = false;
                bodyScroll = Vector2.zero;
                status = plan.UseOriginalConfig ? "Original config selected; original functional modules will be retained." :
                    "Config source changed; review the updated module choices.";
            }
            catch (Exception ex)
            {
                failed = true;
                status = "Cannot change config source: " + ex.Message + " Previous source retained.";
            }
        }
        static void ValidateWeldWarning()
        {
            // UI caches are never trusted for action-time validation. PrepareWeld
            // independently checks live eligibility and connectivity as well.
            var liveFeatures = MorphedPartExporter.GetWeldFeatures(weldSelection);
            if (liveFeatures != weldFeatures)
            {
                confirmWeldWarning = false;
                weldCacheDirty = true;
                throw new InvalidOperationException("Selected part functionality changed. Review the updated weld warning before continuing.");
            }
            if ((weldUseOriginalConfig || liveFeatures != MorphedPartExporter.WeldFeatures.None) && !confirmWeldWarning)
                throw new InvalidOperationException("Acknowledge the weld warning before continuing.");
        }
        static void OpenPreview()
        {
            try
            {
                if (welding) ValidateWeldWarning();
                string generated = welding ? WeldConfigText() : owner.PreviewExportConfig(name, plan);
                previewBaseline = savedConfig != null ? savedBaseline : generated;
                previewText = savedConfig ?? generated;
                previewWeldRevision = savedConfig != null ? savedWeldRevision : weldRevision;
                previewStatus = (!welding || previewWeldRevision == weldRevision) && string.Equals(previewBaseline, generated, StringComparison.Ordinal) ?
                    "Edit the generated part.cfg. Save keeps your edits for Export; Cancel discards this session's changes." :
                    "Export settings or part values changed. Copy any edits you want to keep, then use Reset to generated before saving.";
                previewScroll = Vector2.zero;
                requestedPreview = true;
            }
            catch (Exception ex) { failed = true; status = "Cannot preview config: " + ex.Message; bodyScroll.y = float.MaxValue; }
        }
        static void DrawPreview(int id)
        {
            float width = Mathf.Max(1f, previewWindow.width - 2f * Padding);
            GUIStyle wrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
            GUIStyle editor = new GUIStyle(GUI.skin.textArea) { wordWrap = true, richText = false };
            string text = previewText ?? "";
            float statusHeight = Mathf.Min(96f, Mathf.Max(42f, wrap.CalcHeight(new GUIContent(previewStatus ?? ""), width)));
            GUI.Label(new Rect(Padding, TitleHeight, width, statusHeight), previewStatus ?? "", wrap);
            float top = TitleHeight + statusHeight + 4f;
            Rect scrollRect = new Rect(Padding, top, width, Mathf.Max(1f, previewWindow.height - top - FooterHeight));
            float textWidth = Mathf.Max(1f, scrollRect.width - 24f);
            float textHeight = Mathf.Max(scrollRect.height, editor.CalcHeight(new GUIContent(text + "\n"), textWidth) + 12f);
            previewScroll = GUI.BeginScrollView(scrollRect, previewScroll, new Rect(0f, 0f, textWidth, textHeight));
            previewText = GUI.TextArea(new Rect(0f, 0f, textWidth, textHeight), text, editor);
            GUI.EndScrollView();
            float y = previewWindow.height - FooterHeight + 5f;
            float h = FooterHeight - 12f;
            float w = Mathf.Max(1f, (width - 8f) / 3f);
            if (GUI.Button(new Rect(Padding, y, w, h), "Reset to generated"))
            {
                try
                {
                    previewBaseline = welding ? WeldConfigText() : owner.PreviewExportConfig(name, plan);
                    previewText = previewBaseline;
                    previewWeldRevision = weldRevision;
                    previewScroll = Vector2.zero;
                    previewStatus = "Generated config restored in the preview. Save to accept, or Cancel to keep the previous saved edits.";
                    GUI.FocusControl(null);
                }
                catch (Exception ex) { previewStatus = ex.Message; }
            }
            if (GUI.Button(new Rect(Padding + w + 4f, y, w, h), "Save"))
            {
                try
                {
                    string generated = welding ? WeldConfigText() : owner.PreviewExportConfig(name, plan);
                    if ((welding && previewWeldRevision != weldRevision) || !string.Equals(generated, previewBaseline, StringComparison.Ordinal))
                        throw new InvalidOperationException("Export config changed. Reset to generated and review your edits again.");
                    MorphedPartExporter.ValidateEditedConfig(previewText, name);
                    savedConfig = previewText;
                    savedBaseline = previewBaseline;
                    savedWeldRevision = previewWeldRevision;
                    failed = false;
                    status = "Config saved for this export. No files written yet.";
                    requestedPreview = false;
                }
                catch (Exception ex) { previewStatus = "Cannot save config: " + ex.Message; }
            }
            if (GUI.Button(new Rect(Padding + 2f * (w + 4f), y, w, h), "Cancel"))
                requestedPreview = false;
            GUI.DragWindow(new Rect(0f, 0f, previewWindow.width, TitleHeight));
        }
        static void Draw(int id)
        {
            ApplyRequestedConfigSource();
            // All variable-height content scrolls. The fixed action row below is
            // outside the scroll view and cannot be pushed off the window.
            Rect body = new Rect(Padding, TitleHeight, window.width - 2f * Padding,
                Mathf.Max(1f, window.height - TitleHeight - FooterHeight));
            GUILayout.BeginArea(body);
            bodyScroll = GUILayout.BeginScrollView(bodyScroll, GUILayout.ExpandHeight(true));
            GUIStyle wrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
            GUILayout.Label("New part name (letters, numbers, underscores and dashes only)", wrap);
            name = GUILayout.TextField(name, 80);
            string error = MorphedPartExporter.NameError(name);
            GUILayout.Label("Output: GameData/" + MorphedPartExporter.ExportDirectory + "/" + (error == null ? name : "<part-name>"), wrap);
            if (plan != null)
            {
                bool originalConfig = GUILayout.Toggle(plan.UseOriginalConfig, "Use original part cfg as the basis");
                if (originalConfig != plan.UseOriginalConfig)
                    requestedOriginalConfig = originalConfig;
                GUILayout.Label(plan.UseOriginalConfig ? "Config basis: " + plan.OriginalConfigPath :
                    "Config basis: loaded part config (including applied patches)", wrap);
                GUILayout.Label("Both sources bake the current model, nodes, resource capacities, mass and cost. Changing source resets module removal choices.", wrap);
                if (plan.UseOriginalConfig)
                {
                    GUILayout.Label("Original functional module definitions are retained without changes. Modules added only by patches are omitted. Patches may still apply to the new part on restart.", wrap);
                    GUILayout.Label("The exported model is static; retained modules may refer to missing animations or transforms. Test the exported part before use.", wrap);
                }
                else
                {
                    if (plan.HasIssues)
                        GUILayout.Label("Some modules or model/config features cannot be exported normally. Review the removal choices before exporting a modified static snapshot.", wrap);
                    if (!plan.HasIssues) review = GUILayout.Toggle(review, "Review modules / modified static snapshot");
                    if (review || plan.HasIssues)
                    {
                        GUILayout.Label("Checked modules will be removed from the new part only.", wrap);
                        GUILayout.BeginHorizontal();
                        if (GUILayout.Button("Remove unsupported only")) plan.SelectUnsupported();
                        if (GUILayout.Button("Remove all modules")) plan.SelectAll();
                        GUILayout.EndHorizontal();
                        foreach (MorphedPartExporter.ModuleChoice choice in plan.Modules)
                        {
                            choice.Remove = GUILayout.Toggle(choice.Remove, choice.Label);
                            if (choice.Required) GUILayout.Label("Required removal: " + choice.Reason, wrap);
                        }
                        if (plan.Modules.Count == 0) GUILayout.Label("No functional modules.");
                        plan.RemoveIVA = GUILayout.Toggle(plan.RemoveIVA, "Remove IVA and set crew capacity to zero");
                        if (plan.Modified) GUILayout.Label("Retained modules may depend on removed features; check the exported part in KSP.", wrap);
                    }
                }
                if (plan.HasEffects)
                    plan.FreezeEffects = GUILayout.Toggle(plan.FreezeEffects, "Freeze animated/effect model (omit animations, lights and effects)");
                if (plan.UnsupportedSections.Count != 0)
                {
                    GUILayout.Label("Unsupported config sections: " + string.Join(", ", plan.UnsupportedSections.ToArray()), wrap);
                    plan.DropSections = GUILayout.Toggle(plan.DropSections, "Omit unsupported config sections");
                }
                string blocked = plan.BlockReason;
                if (blocked != null) GUILayout.Label(blocked, wrap);
            }
            if (savedConfig != null)
                GUILayout.Label("Saved config edits will be used on export. If part values or choices change, reopen Preview config and reset to generated. Edits to module definitions do not recalculate mass/cost.", wrap);
            if (error != null) GUILayout.Label(error, wrap);
            if (status.Length != 0)
            {
                GUIStyle style = new GUIStyle(GUI.skin.label) { wordWrap = true };
                if (failed) { style.fontStyle = FontStyle.Bold; style.normal.textColor = Color.red; }
                GUILayout.Label(status, style);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            // Use explicit rectangles for the footer so GUILayout content size
            // (including long warnings) cannot move or hide the buttons.
            float footerY = window.height - FooterHeight + 5f;
            float buttonHeight = FooterHeight - 12f;
            float closeWidth = Mathf.Min(90f, (window.width - 4f * Padding) * 0.23f);
            float previewWidth = Mathf.Min(150f, (window.width - 4f * Padding) * 0.35f);
            Rect previewRect = new Rect(Padding, footerY, previewWidth, buttonHeight);
            Rect exportRect = new Rect(Padding * 2f + previewWidth, footerY,
                window.width - 4f * Padding - closeWidth - previewWidth, buttonHeight);
            Rect closeRect = new Rect(window.width - Padding - closeWidth, footerY, closeWidth, buttonHeight);
            bool enabled = GUI.enabled;
            try
            {
                GUI.enabled = enabled && error == null && plan != null && plan.BlockReason == null;
                if (GUI.Button(previewRect, "Preview config")) OpenPreview();
                if (GUI.Button(exportRect, plan != null && plan.Modified ? "Export modified snapshot" : "Export"))
                {
                    try { status = "Exported to " + owner.ExportCurrentPart(name, plan, savedConfig, savedBaseline) + "\nRestart KSP to load the new part."; failed = false; }
                    catch (Exception ex) { failed = true; status = ex.Message; ScaleDebug.RestoreWarning("Part export failed: " + ex); }
                    // Reveal the result at the bottom of the scrollable body.
                    bodyScroll.y = float.MaxValue;
                }
            }
            finally { GUI.enabled = enabled; }
            if (GUI.Button(closeRect, "Close")) { owner = null; ClearPreview(); }
            GUI.DragWindow(new Rect(0f, 0f, window.width, TitleHeight));
        }
    }

    internal static class ExportPartPathExtensions
    {
        public static string GetPartFilePath(this Part part)
        {
            string gameDataPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GameData");
            return Path.Combine(gameDataPath, part.GetPartGameDataFilePath().Replace('/', Path.DirectorySeparatorChar));
        }

        // Resolve the actual config filename, not partUrl (which ends in a PART name).
        internal static string GetPartGameDataFilePath(this Part part)
        {
            string path = part != null && part.partInfo != null ? part.partInfo.configFileFullName : null;
            if (string.IsNullOrEmpty(path))
                throw new InvalidOperationException("No original config filename is available for this part.");
            string gameData = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GameData"));
            string prefix = gameData.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            path = path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
            if (!Path.IsPathRooted(path))
            {
                string gameDataPrefix = "GameData" + Path.DirectorySeparatorChar;
                path = path.StartsWith(gameDataPrefix, StringComparison.OrdinalIgnoreCase)
                    ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path) : Path.Combine(gameData, path);
            }
            path = Path.GetFullPath(path);
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Original config is outside GameData: " + path);
            return path.Substring(prefix.Length).Replace(Path.DirectorySeparatorChar, '/');
        }
    }

    internal static class MorphedPartExporter
    {
        // Use ASCII explicitly, not \w (which also accepts Unicode characters).
        static readonly Regex ValidName = new Regex(@"\A[A-Za-z0-9_-]+\z", RegexOptions.CultureInvariant);
        static readonly Regex DeviceName = new Regex(@"\A(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly HashSet<string> Passive = new HashSet<string>(StringComparer.Ordinal)
        {
            "ModuleCargoPart", "ModuleInventoryPart", "ModuleTestSubject", "ModulePartInfo",
            "ModuleCommand", "ModuleReactionWheel", "ModuleSAS", "ModuleScienceContainer", "ModuleDataTransmitter"
        };
        static readonly HashSet<string> Baked = new HashSet<string>(StringComparer.Ordinal)
        { "ModulePartSculptor", "TweakScale", "ModulePartVariants", "ExcludePartSculptor" };
        internal const string ExportDirectory = "PartSculptor/Exports";
        internal const string GeneratedPartsDirectory = "PartSculptor/GeneratedParts";
        internal sealed class ModuleChoice
        {
            internal ConfigNode Config;
            internal PartModule Live;
            internal string Label, Reason;
            internal bool Remove;
            internal bool Required { get { return Reason != null; } }
        }
        internal sealed class ExportPlan
        {
            internal string SourceName;
            internal bool UseOriginalConfig;
            internal ConfigNode Source;
            internal string OriginalConfigPath, OriginalFileText;
            internal readonly List<ModuleChoice> Modules = new List<ModuleChoice>();
            internal readonly List<string> UnsupportedSections = new List<string>();
            internal bool HasEffects, FreezeEffects, DropSections, RemoveIVA;
            internal bool HasIssues
            {
                get { return HasEffects || UnsupportedSections.Count != 0 || Modules.Exists(c => c.Required); }
            }
            internal bool Modified
            {
                get { return FreezeEffects || DropSections || RemoveIVA || Modules.Exists(c => c.Remove); }
            }
            internal string BlockReason
            {
                get
                {
                    if (!UseOriginalConfig)
                        foreach (ModuleChoice c in Modules)
                            if (c.Required && !c.Remove) return "Remove unsupported module: " + c.Label;
                    if (HasEffects && !FreezeEffects) return "Confirm freezing the animated/effect model.";
                    if (UnsupportedSections.Count != 0 && !DropSections) return "Confirm omitting unsupported config sections.";
                    return null;
                }
            }
            internal void SelectUnsupported()
            {
                foreach (ModuleChoice c in Modules) c.Remove = c.Required;
            }
            internal void SelectAll()
            {
                foreach (ModuleChoice c in Modules) c.Remove = true;
            }
            internal bool Keep(PartModule m)
            {
                // Raw mode retains original functional modules, without guessing which
                // patched live instance owns their original config. Avoid double-baking modifiers.
                if (UseOriginalConfig)
                    return m != null && !Baked.Contains(m.moduleName) && Modules.Exists(c => c.Config.GetValue("name") == m.moduleName);
                return Modules.Exists(c => c.Live == m && !c.Remove);
            }
            internal void Validate(Part part, Transform model)
            {
                ExportPlan fresh = CreatePlan(part, model, UseOriginalConfig);
                // Parsing the raw file creates new objects every time. Check the
                // original file contents, not ConfigNode object identity, in that mode.
                if (UseOriginalConfig && (!string.Equals(fresh.OriginalConfigPath, OriginalConfigPath, StringComparison.Ordinal) ||
                    !string.Equals(fresh.OriginalFileText, OriginalFileText, StringComparison.Ordinal)))
                    throw new InvalidOperationException("The original config file changed. Close and reopen the export dialog.");
                if (!UseOriginalConfig && fresh.Source != Source)
                    throw new InvalidOperationException("The loaded config changed. Close and reopen the export dialog.");
                if (fresh.Modules.Count != Modules.Count || fresh.HasEffects != HasEffects ||
                    !string.Equals(string.Join("\n", fresh.UnsupportedSections.ToArray()), string.Join("\n", UnsupportedSections.ToArray()), StringComparison.Ordinal))
                    throw new InvalidOperationException("The part changed. Close and reopen the export dialog.");
                for (int i = 0; i < Modules.Count; ++i)
                    if ((!UseOriginalConfig && fresh.Modules[i].Config != Modules[i].Config) || fresh.Modules[i].Live != Modules[i].Live || fresh.Modules[i].Reason != Modules[i].Reason || fresh.Modules[i].Label != Modules[i].Label)
                        throw new InvalidOperationException("The part modules changed. Close and reopen the export dialog.");
                string reason = BlockReason;
                if (reason != null) throw new InvalidOperationException(reason);
            }
        }
        static ConfigNode LoadOriginalConfig(Part part, ExportPlan plan)
        {
            AvailablePart info = part.partInfo;
            string path = part.GetPartFilePath();
            path = Path.GetFullPath(path);
            if (!File.Exists(path)) throw new FileNotFoundException("Original part config not found: " + path);
            string snapshot = File.ReadAllText(path);
            // Parse exactly the disk snapshot, never a GameDatabase node or MM cache.
            if (!string.Equals(Path.GetExtension(path), ".cfg", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Expected an original .cfg file, not a database/cache: " + path);
            ConfigNode root = ConfigNode.Parse(snapshot);
            if (root == null) throw new InvalidOperationException("Cannot parse original part config: " + path);
            ConfigNode[] candidates = root.name == "PART" ? new[] { root } : root.GetNodes("PART");
            ConfigNode result = null;
            foreach (ConfigNode candidate in candidates)
            {
                // KSP normalizes underscores in internal part names to dots.
                string candidateName = candidate.GetValue("name");
                if (string.IsNullOrEmpty(candidateName) ||
                    !string.Equals(NormalizePartName(candidateName), NormalizePartName(info.name), StringComparison.Ordinal)) continue;
                if (result != null)
                    throw new InvalidOperationException("More than one matching PART in original config: " + path);
                result = candidate;
            }
            if (result == null)
                throw new InvalidOperationException("No matching literal PART block in original config: " + path + ". Use the loaded config for parts created or renamed by patches.");
            plan.OriginalConfigPath = path;
            plan.OriginalFileText = snapshot;
            return result;
        }
        internal static ExportPlan CreatePlan(Part part, Transform model, bool useOriginalConfig = false)
        {
            if (part == null || part.partInfo == null || part.partInfo.partConfig == null || model == null)
                throw new InvalidOperationException("Original part config or model is unavailable.");
            var plan = new ExportPlan { SourceName = part.partInfo.name, UseOriginalConfig = useOriginalConfig };
            plan.Source = useOriginalConfig ? LoadOriginalConfig(part, plan) : part.partInfo.partConfig;
            var used = new HashSet<PartModule>();
            var ordinals = new Dictionary<string, int>(StringComparer.Ordinal);
            ConfigNode source = plan.Source;
            foreach (ConfigNode original in source.GetNodes("MODULE"))
            {
                string type = original.GetValue("name") ?? "";
                if (Baked.Contains(type)) continue;
                if (useOriginalConfig)
                {
                    // Keep literal original module definitions. Do not offer removals,
                    // require a live match, or copy patched live module values.
                    AddChoice(plan, ordinals, type, original, null, null);
                    continue;
                }
                PartModule match = null;
                foreach (PartModule m in part.Modules)
                    if (m != null && m.moduleName == type && !used.Contains(m)) { match = m; break; }
                if (match != null) used.Add(match);
                string reason = !Passive.Contains(type) ? "Unsupported functional module: " + type :
                    match == null ? "Configured module is absent from the live part." : null;
                AddChoice(plan, ordinals, type, original, match, reason);
            }
            if (!useOriginalConfig)
                foreach (PartModule m in part.Modules)
                    if (m != null && !Baked.Contains(m.moduleName) && !used.Contains(m))
                        AddChoice(plan, ordinals, m.moduleName ?? "", null, m,
                            "Unmapped live module (no matching loaded config).");
            foreach (ConfigNode child in source.nodes)
                if (child.name != "MODEL" && child.name != "MODULE" && child.name != "RESOURCE" &&
                    child.name != "INTERNAL" && child.name != "DRAG_CUBE" && child.name != "NODE" && child.name != "TWEAKSCALEEXPONENTS")
                    plan.UnsupportedSections.Add(child.name);
            plan.HasEffects = HasModelEffects(part, model);
            return plan;
        }
        static void AddChoice(ExportPlan plan, Dictionary<string, int> ordinals, string type, ConfigNode cfg, PartModule live, string reason)
        {
            int index;
            ordinals.TryGetValue(type, out index);
            ordinals[type] = ++index;
            plan.Modules.Add(new ModuleChoice { Config = cfg, Live = live, Label = (type.Length == 0 ? "(unnamed MODULE)" : type) + " #" + index, Reason = reason, Remove = reason != null });
        }
        static bool HasModelEffects(Part part, Transform t)
        {
            if (t.GetComponent<Animation>() != null || t.GetComponent<Animator>() != null || t.GetComponent<Light>() != null || t.GetComponent<ParticleSystem>() != null) return true;
            foreach (Transform child in t)
                if (child.gameObject.activeSelf && child.GetComponentInParent<Part>() == part && HasModelEffects(part, child)) return true;
            return false;
        }
        static string ExportParent()
        {
            return Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"), ExportDirectory);
        }
        static string GeneratedPartsParent()
        {
            return Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"), GeneratedPartsDirectory);
        }
        static bool NameInUse(string name, string parent)
        {
            foreach (AvailablePart loaded in PartLoader.LoadedPartsList)
                if (string.Equals(NormalizePartName(loaded.name), NormalizePartName(name), StringComparison.OrdinalIgnoreCase)) return true;
            // A generated editor part and an explicit export share the same KSP part-name namespace.
            foreach (string folder in new[] { parent, ExportParent(), GeneratedPartsParent() })
                if (Directory.Exists(folder))
                    foreach (string existing in Directory.GetFileSystemEntries(folder))
                        if (string.Equals(NormalizePartName(Path.GetFileName(existing)), NormalizePartName(name), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        internal static string SuggestName(string original, bool welded = false)
        {
            Settings.Load();
            string prefix = welded ? ScaleUserSettings.WeldPartNamePrefix : ScaleUserSettings.ExportPartNamePrefix;
            string stem = Regex.Replace(original ?? "", "[^A-Za-z0-9_-]+", "_");
            if (stem.Length == 0) stem = "Part";
            string parent = ExportParent();
            for (int i = 1; i < 10000; ++i)
            {
                string suffix = welded ? (i == 1 ? "_Welded" : "_Welded_" + i.ToString(CultureInfo.InvariantCulture)) :
                    (i == 1 ? "_Morphed" : "_Morphed_" + i.ToString(CultureInfo.InvariantCulture));
                string candidate = prefix + stem.Substring(0, Math.Min(stem.Length, 80 - prefix.Length - suffix.Length)) + suffix;
                if (NameError(candidate) == null && !NameInUse(candidate, parent)) return candidate;
            }
            throw new InvalidOperationException("No unused suggested name was found. Enter a new name.");
        }
        internal static string NameError(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 80 || !ValidName.IsMatch(name))
                return "Enter 1-80 letters, numbers, underscores or dashes. No spaces.";
            if (DeviceName.IsMatch(name)) return "That name is reserved by Windows.";
            return null;
        }
        static string Number(double n)
        {
            if (double.IsNaN(n) || double.IsInfinity(n)) throw new InvalidOperationException("Non-finite part value.");
            return n.ToString("R", CultureInfo.InvariantCulture);
        }
        static string Vector(Vector3 v) { return Number(v.x) + ", " + Number(v.y) + ", " + Number(v.z); }
        static string NormalizePartName(string s) { return (s ?? "").Replace('_', '.'); }
        internal static string Export(Part part, Transform model, string name, ExportPlan plan, double mass, double dryCost, FaceMorphSupport morph, string editedConfig = null, string editBaseline = null)
        {
            string error = NameError(name);
            if (error != null) throw new ArgumentException(error);
            if (model == null || !model.gameObject.activeInHierarchy) throw new InvalidOperationException("The model is not active in the editor.");
            if (part.partInfo == null || part.partInfo.partConfig == null) throw new InvalidOperationException("Original PART config is unavailable.");
            plan.Validate(part, model);
            string gameData = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"));
            string parent = Path.GetFullPath(ExportParent());
            if (NameInUse(name, parent)) throw new IOException("A loaded part or export folder already has that name. Choose another name.");
            string destination = Path.Combine(parent, name);
            string configText = BuildConfigText(part, name, plan, mass, dryCost);
            if (editedConfig != null)
            {
                if (!string.Equals(configText, editBaseline, StringComparison.Ordinal))
                    throw new InvalidOperationException("Saved config edits are out of date. Reopen Preview config and reset to generated.");
                ValidateEditedConfig(editedConfig, name);
                configText = editedConfig;
                configText = EnsureExportOrganizer(configText);
            }
            Directory.CreateDirectory(parent);
            // Stage outside GameData; never expose a half-written part to the loader.
            string temporary = Path.Combine(KSPUtil.ApplicationRootPath, ".PartSculptorExport-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            try
            {
                var writer = new StaticMuWriter(part, gameData, temporary, plan.FreezeEffects, plan.RemoveIVA, morph);
                writer.Save(model, Path.Combine(temporary, "model.mu"), name);
                string configPath = Path.Combine(temporary, "part.cfg");
                File.WriteAllText(configPath, configText, new UTF8Encoding(false));
                if (!File.Exists(configPath) || new FileInfo(configPath).Length == 0) throw new IOException("Config file was not saved.");
                Directory.Move(temporary, destination);
                return destination;
            }
            finally { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); }
        }
        internal static string SuggestGeneratedName()
        {
            string parent=ExportParent();
            for(int i=1;i<10000;++i)
            {
                string candidate=i==1?"ProceduralPart":"ProceduralPart_"+i.ToString(CultureInfo.InvariantCulture);
                if(!NameInUse(candidate,parent))return candidate;
            }
            throw new InvalidOperationException("No unused procedural part name was found.");
        }
        internal static string BuildGeneratedConfigText(GeneratedPrimitive primitive, string name, GeneratedFuelConfig fuelConfig = null)
        {
            string error=NameError(name); if(error!=null)throw new ArgumentException(error);
            var cfg=new ConfigNode("PART");
            cfg.AddValue("name",name); cfg.AddValue("module","Part"); cfg.AddValue("title",name);
            cfg.AddValue("author","PartSculptor"); cfg.AddValue("manufacturer","PartSculptor");
            cfg.AddValue("description","Procedurally generated structural part.");
            cfg.AddValue("category","Structural");cfg.AddValue("subcategory","0");cfg.AddValue("TechRequired","start");
            cfg.AddValue("entryCost","0");cfg.AddValue("scale","1");cfg.AddValue("rescaleFactor","1");
            // Suggested structural mass and price only; editable in the config preview.
            double volume=primitive.MaterialVolume, mass=Math.Max(.001,volume*.1);
            cfg.AddValue("mass",Number(mass));cfg.AddValue("cost",Number(Math.Max(1,volume*100)));
            cfg.AddValue("crashTolerance","8");cfg.AddValue("maxTemp","1200");cfg.AddValue("breakingForce","50");cfg.AddValue("breakingTorque","50");
            cfg.AddValue("attachRules","1,1,1,1,0");cfg.AddValue("bulkheadProfiles","size"+Mathf.Clamp(Mathf.RoundToInt(primitive.Diameter/1.25f),0,4));
            int topSize=Mathf.Clamp(Mathf.RoundToInt(primitive.TopDiameter/1.25f),0,4);
            int bottomSize=Mathf.Clamp(Mathf.RoundToInt(primitive.BottomDiameter/1.25f),0,4);
            if(primitive.Leaves.Count==0)
            {
                cfg.AddValue("node_stack_top",Vector(primitive.TopNode)+", "+Vector(primitive.TopNormal)+", "+topSize);
                cfg.AddValue("node_stack_bottom",Vector(primitive.BottomNode)+", "+Vector(primitive.BottomNormal)+", "+bottomSize);
            }
            cfg.AddValue("node_attach",Vector(primitive.SurfacePoint)+", "+Vector(-primitive.SurfaceNormal)+", 0");
            if(primitive.Leaves.Count>0)
            {
                cfg.SetValue("attachRules","0,1,0,0,0",true);
                cfg.SetValue("description","Procedurally generated hinged door. Moving petals are not attachment points. Requires PartSculptor.",true);
                var door=cfg.AddNode("MODULE");door.AddValue("name","ModulePartSculptorDoor");
                var axes=new List<string>();foreach(var leaf in primitive.Leaves)axes.Add(Vector(leaf.Axis));
                door.AddValue("hingeAxes",string.Join("|",axes.ToArray()));
                door.AddValue("openingAngle",Number(primitive.DoorAngle));door.AddValue("openingSpeed",Number(primitive.DoorSpeed));
            }
            cfg.AddNode("MODEL").AddValue("model",ExportDirectory+"/"+name+"/model");
            if(fuelConfig!=null)fuelConfig.Append(cfg,primitive);
            // Explicit module: live compilation does not run ModuleManager.
            cfg.AddNode("MODULE").AddValue("name","ModulePartSculptor");
            AddExportOrganizer(cfg);
            var text=new StringBuilder();WriteConfigNode(text,cfg,0);return text.ToString();
        }
        internal static string ExportGenerated(GeneratedPrimitive primitive,string name,string cfg)
        {
            ValidateEditedConfig(cfg,name,generated: true);
            string parent=Path.GetFullPath(ExportParent());
            if(NameError(name)!=null||NameInUse(name,parent))throw new IOException("Choose a valid unused part name.");
            return SaveGeneratedAssets(primitive,name,EnsureExportOrganizer(cfg),parent);
        }
        internal static string SaveGeneratedEditorPart(GeneratedPrimitive primitive,string name,string cfg)
        {
            // Validate the preview as edited, then change only the generated MODEL URL
            // for the persistent editor-part backing files. No explicit export is made.
            ValidateEditedConfig(cfg,name,generated: true);
            string parent=Path.GetFullPath(GeneratedPartsParent());
            if(NameError(name)!=null||NameInUse(name,parent))throw new IOException("Choose a valid unused part name.");
            ConfigNode root=ConfigNode.Parse(cfg);
            ConfigNode part=root.name=="PART"?root:root.GetNode("PART");
            part.GetNode("MODEL").SetValue("model",GeneratedPartsDirectory+"/"+name+"/model",true);
            AddExportOrganizer(part);
            var text=new StringBuilder();WriteConfigNode(text,part,0);
            return SaveGeneratedAssets(primitive,name,text.ToString(),parent);
        }
        static string SaveGeneratedAssets(GeneratedPrimitive primitive,string name,string cfg,string parent)
        {
            string destination=Path.Combine(parent,name);
            Directory.CreateDirectory(parent);
            string temporary=Path.Combine(KSPUtil.ApplicationRootPath,".PartSculptorExport-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            try
            {
                StaticMuWriter.SaveGenerated(primitive,Path.Combine(temporary,"model.mu"),name);
                File.WriteAllText(Path.Combine(temporary,"part.cfg"),cfg,new UTF8Encoding(false));
                Directory.Move(temporary,destination);return destination;
            }
            finally{if(Directory.Exists(temporary))Directory.Delete(temporary,true);}
        }
        internal static string BuildConfigText(Part part, string name, ExportPlan plan, double mass, double dryCost)
        {
            string error = NameError(name);
            if (error != null) throw new ArgumentException(error);
            var text = new StringBuilder();
            WriteConfigNode(text, BuildConfig(part, name, plan, mass, dryCost), 0);
            return text.ToString();
        }
        // Classify only after all final modules, resources and category are present.
        // The bundled custom subcategory is the fallback for unclassified parts
        // (including exports made without VABOrganizer installed).
        static void AddExportOrganizer(ConfigNode cfg)
        {
            if (VABOrganizerHelper.AddVABOrganizer(cfg) != null) return;
            VABOrganizerHelper.RemoveVABOrganizer(cfg);
            cfg.AddNode("VABORGANIZER:NEEDS[VABOrganizer]").AddValue("organizerSubcategory", "morphed");
        }
        // Preserve existing search tags and append missing whole words only.
        static bool EnsureExportTags(ConfigNode cfg)
        {
            string tags = cfg.GetValue("tags") ?? "";
            var words = new HashSet<string>(Regex.Split(tags.Trim(), @"\s+"), StringComparer.OrdinalIgnoreCase);
            string updated = tags.TrimEnd();
            foreach (string tag in new[] { "weld", "welded" })
                if (words.Add(tag)) updated += (updated.Length == 0 ? "" : " ") + tag;
            if (updated == tags) return false;
            cfg.SetValue("tags", updated, true);
            return true;
        }
        static string EnsureExportOrganizer(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            ConfigNode[] before = cfg.GetNodes("VABORGANIZER:NEEDS[VABOrganizer]");
            string previous = before.Length == 1 && cfg.GetNodes("VABORGANIZER").Length == 0
                && before[0].GetValues("organizerSubcategory").Length == 1
                ? before[0].GetValue("organizerSubcategory") : null;
            bool tagsChanged = EnsureExportTags(cfg);
            AddExportOrganizer(cfg);
            if (!tagsChanged && previous == cfg.GetNode("VABORGANIZER:NEEDS[VABOrganizer]").GetValue("organizerSubcategory")) return text;
            var result = new StringBuilder();
            WriteConfigNode(result, cfg, 0);
            return result.ToString();
        }
        static void WriteConfigNode(StringBuilder text, ConfigNode node, int depth)
        {
            string indent = new string('\t', depth);
            text.Append(indent).AppendLine(node.name);
            text.Append(indent).AppendLine("{");
            foreach (ConfigNode.Value value in node.values)
                text.Append(indent).Append('\t').Append(value.name).Append(" = ").AppendLine(value.value);
            foreach (ConfigNode child in node.nodes) WriteConfigNode(text, child, depth + 1);
            text.Append(indent).AppendLine("}");
        }
        internal static void ValidateEditedConfig(string text, string name, bool generated = false)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("The config is empty.");
            // ConfigNode.Parse can be forgiving of incomplete braces. Check structural
            // lines first; braces in values and // comments are not node delimiters.
            int depth = 0;
            using (var reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int comment = line.IndexOf("//", StringComparison.Ordinal);
                    if (comment >= 0) line = line.Substring(0, comment);
                    if (line.IndexOf('=') >= 0) continue;
                    foreach (char c in line)
                    {
                        if (c == '{') ++depth;
                        else if (c == '}' && --depth < 0) throw new InvalidOperationException("Unmatched closing brace.");
                    }
                }
            }
            if (depth != 0) throw new InvalidOperationException("Unmatched config braces. Put node braces on separate lines from values.");
            ConfigNode root = ConfigNode.Parse(text);
            if (root == null) throw new InvalidOperationException("Cannot parse the config.");
            ConfigNode cfg;
            if (root.name == "PART") cfg = root;
            else
            {
                ConfigNode[] parts = root.GetNodes("PART");
                if (parts.Length != 1 || root.nodes.Count != 1 || root.values.Count != 0)
                    throw new InvalidOperationException("The export config must contain exactly one PART block.");
                cfg = parts[0];
            }
            if (cfg.GetValues("name").Length != 1 || cfg.GetValue("name") != name)
                throw new InvalidOperationException("The PART name must match the export name. Change the name in the export dialog instead.");
            ConfigNode[] models = cfg.GetNodes("MODEL");
            if (models.Length != 1 || models[0].GetValues("model").Length != 1 || models[0].GetValue("model") != ExportDirectory + "/" + name + "/model" || cfg.GetValue("mesh") != null)
                throw new InvalidOperationException("Keep the generated MODEL path and do not add a legacy mesh entry.");
            foreach (string key in new[] { "scale", "rescaleFactor" })
            {
                double scale;
                if (cfg.GetValues(key).Length != 1 || !double.TryParse(cfg.GetValue(key), NumberStyles.Float, CultureInfo.InvariantCulture, out scale) || scale != 1d)
                    throw new InvalidOperationException("Keep " + key + " = 1; the model is already scaled.");
            }
            int markers = 0, sculptors = 0;
            foreach (ConfigNode module in cfg.GetNodes("MODULE"))
            {
                string type = module.GetValue("name");
                if (string.IsNullOrEmpty(type) || module.GetValues("name").Length != 1)
                    throw new InvalidOperationException("Each MODULE needs one name.");
                if (type == "ExcludePartSculptor") ++markers;
                else if (generated && type == "ModulePartSculptor") ++sculptors;
                else if (Baked.Contains(type)) throw new InvalidOperationException("Cannot re-add baked module: " + type);
            }
            if (generated)
            {
                if (sculptors != 1 || markers != 0 || cfg.GetValues("PartSculptorBakedExport").Length != 0)
                    throw new InvalidOperationException("Generated parts require exactly one ModulePartSculptor and no baked-export exclusion markers.");
            }
            // Normal exports no longer require an opt-out; an explicit manual opt-out is still allowed.
            else if (markers > 1)
                throw new InvalidOperationException("Use at most one ExcludePartSculptor module.");
            double mass;
            if (cfg.GetValues("mass").Length != 1 || !double.TryParse(cfg.GetValue("mass"), NumberStyles.Float, CultureInfo.InvariantCulture, out mass) || !(mass > 0) || double.IsInfinity(mass))
                throw new InvalidOperationException("The exported part needs a positive, finite mass.");
        }
        static ConfigNode Copy(ConfigNode source)
        {
            var result = new ConfigNode(source.name);
            foreach (ConfigNode.Value v in source.values) result.AddValue(v.name, v.value);
            foreach (ConfigNode child in source.nodes) result.AddNode(Copy(child));
            return result;
        }
        static bool SkipValue(string key)
        {
            return key == "mesh" || key == "scale" || key == "rescaleFactor" || key == "node_attach" ||
                key.StartsWith("node_stack_", StringComparison.Ordinal) || key == "name" || key == "title" ||
                key == "mass" || key == "cost" || key == "CrewCapacity" || key == "CoMOffset" ||
                key == "CoLOffset" || key == "CoPOffset" || key == "PartSculptorBakedExport";
        }
        static void CopyLiveNumbers(ConfigNode source, ConfigNode dest, object live, bool partFields = false)
        {
            // Only numeric/vector values already declared in the original config;
            // never copy a PartModule's saved runtime state (events, crew, staging, etc.).
            foreach (ConfigNode.Value v in source.values)
            {
                if (partFields && SkipValue(v.name)) continue;
                double original;
                Vector3 originalVector;
                bool numeric = double.TryParse(v.value, NumberStyles.Float, CultureInfo.InvariantCulture, out original);
                bool vector = B9PartSwitchSupport.TryReadNodeVector(v.value, out originalVector);
                if (!numeric && !vector) continue;
                var member = ExponentBinding.FindMember(live.GetType(), v.name);
                if (member == null) continue;
                object value = ExponentBinding.Read(member, live);
                double number;
                if (numeric && ExponentBinding.Number(value, out number)) dest.SetValue(v.name, Number(number), true);
                else if (vector && value is Vector3) dest.SetValue(v.name, Vector((Vector3)value), true);
            }
        }
        static ConfigNode BuildConfig(Part part, string name, ExportPlan plan, double mass, double dryCost)
        {
            ConfigNode source = plan.Source;
            var cfg = new ConfigNode("PART");
            foreach (ConfigNode.Value v in source.values)
                if (!SkipValue(v.name)) cfg.AddValue(v.name, v.value);
            // In original mode these fields must come from disk, not patched runtime values.
            // Geometry and explicitly baked additive properties below still use the live part.
            if (!plan.UseOriginalConfig) CopyLiveNumbers(source, cfg, part, true);
            cfg.AddValue("name", name);
            cfg.AddValue("title", name);
            cfg.AddValue("scale", "1");
            cfg.AddValue("rescaleFactor", "1");
            cfg.AddValue("mass", Number(mass));
            if (mass <= 0) throw new InvalidOperationException("Exported dry mass must be positive.");
            cfg.AddValue("CrewCapacity", plan.RemoveIVA ? "0" : part.CrewCapacity.ToString(CultureInfo.InvariantCulture));
            cfg.AddValue("CoMOffset", Vector(part.CoMOffset));
            cfg.AddValue("CoLOffset", Vector(part.CoLOffset));
            cfg.AddValue("CoPOffset", Vector(part.CoPOffset));
            if (plan.RemoveIVA && !plan.Modules.Exists(c => !c.Remove)) cfg.SetValue("category", "Structural", true);
            cfg.AddNode("MODEL").AddValue("model", ExportDirectory + "/" + name + "/model");
            // Do not copy stale DRAG_CUBE or MODEL, NODE, variant, or sculpting records.
            // Rebuild ordinary stack and surface nodes from their current part-local geometry.
            foreach (AttachNode node in part.attachNodes)
                if (node != null && node != part.srfAttachNode) AddNode(cfg, source, "node_stack_" + node.id, node);
            if (part.srfAttachNode != null) AddNode(cfg, source, "node_attach", part.srfAttachNode);
            double cost = dryCost;
            foreach (PartResource r in part.Resources)
            {
                if (r == null || r.info == null) continue;
                ConfigNode resource = null;
                foreach (ConfigNode candidate in source.GetNodes("RESOURCE"))
                    if (candidate.GetValue("name") == r.resourceName) { resource = Copy(candidate); break; }
                if (resource == null) resource = new ConfigNode("RESOURCE");
                resource.SetValue("name", r.resourceName, true);
                resource.SetValue("amount", Number(r.amount), true);
                resource.SetValue("maxAmount", Number(r.maxAmount), true);
                resource.SetValue("flowState", r.flowState.ToString(), true);
                cfg.AddNode(resource);
                cost += r.amount * r.info.unitCost;
            }
            cfg.AddValue("cost", Number(Math.Max(0, cost)));
            // Each configured module is matched by occurrence; only checked rows are omitted.
            foreach (ModuleChoice choice in plan.Modules)
            {
                if (plan.UseOriginalConfig)
                {
                    cfg.AddNode(Copy(choice.Config));
                    continue;
                }
                if (choice.Remove) continue;
                if (choice.Required || choice.Config == null || choice.Live == null)
                    throw new InvalidOperationException("Unsupported module retained: " + choice.Label);
                ConfigNode copy = Copy(choice.Config);
                CopyLiveNumbers(choice.Config, copy, choice.Live);
                cfg.AddNode(copy);
            }
            if (!plan.RemoveIVA)
                foreach (ConfigNode iva in source.GetNodes("INTERNAL")) cfg.AddNode(Copy(iva));
            EnsureExportTags(cfg);
            AddExportOrganizer(cfg);
            return cfg;
        }
        static void AddNode(ConfigNode cfg, ConfigNode source, string key, AttachNode node)
        {
            if (node == null) return;
            if (!ValidName.IsMatch(key)) throw new InvalidOperationException("Unsupported attachment node ID: " + key);
            string text = Vector(node.position) + ", " + Vector(node.orientation) + ", " + node.size.ToString(CultureInfo.InvariantCulture);
            // Preserve optional attach-method/crossfeed/rigid flags from legacy node syntax.
            string original = source.GetValue(key);
            if (original != null)
            {
                string[] fields = original.Split(',');
                for (int i = 7; i < fields.Length; ++i) text += ", " + fields[i].Trim();
            }
            cfg.AddValue(key, text);
        }
        // Fresh welded PART, with optional retention of configured functionality.
        // The native model remains a static snapshot, so retained modules are experimental.
        internal sealed class WeldSource
        {
            internal Part Part;
            internal Transform Model;
            internal FaceMorphSupport Morph;
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal double Mass, DryCost;
            internal ConfigNode Config;
            internal string OriginalPath, OriginalText, OriginalReadError;
            internal bool UseOriginalConfig;
        }
        sealed class WeldedResource
        {
            internal double Amount, Capacity, Cost;
            internal bool Flow = true;
            internal ConfigNode Template;
        }
        // Detect the actual module, not the part's title. No optional mod or DLC
        // assembly reference is required. Config checks also cover disabled or
        // unloaded modules; source/model paths cover static parts from these packs.
        static string WeldModuleExclusion(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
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
        internal static string WeldExclusionReason(Part p)
        {
            if (p == null) return "Part is no longer available";
            if (p.Modules != null)
                foreach (PartModule module in p.Modules)
                {
                    if (module == null) continue;
                    string reason = WeldModuleExclusion(module.moduleName);
                    if (reason != null) return reason;
                    for (Type type = module.GetType(); type != null; type = type.BaseType)
                    {
                        if (type.FullName == "Expansions.Serenity.BaseServo") return "Stock robotics part";
                        string ns = type.Namespace ?? "";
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
        [Flags]
        internal enum WeldFeatures
        {
            None = 0, ConfigModules = 1, RuntimeModules = 2, IVA = 4, Crew = 8
        }
        internal static WeldFeatures GetWeldFeatures(IEnumerable<Part> parts)
        {
            WeldFeatures result = WeldFeatures.None;
            foreach (Part p in parts)
            {
                if (p == null || p.partInfo == null || p.partInfo.partConfig == null) continue;
                if (p.CrewCapacity > 0) result |= WeldFeatures.Crew;
                if (p.partInfo.partConfig.GetNodes("INTERNAL").Length > 0) result |= WeldFeatures.IVA;
                foreach (ConfigNode m in p.partInfo.partConfig.GetNodes("MODULE"))
                    if (!Baked.Contains(m.GetValue("name") ?? "")) result |= WeldFeatures.ConfigModules;
                var retained = RetainedWeldModules(p, false);
                foreach (PartModule m in p.Modules)
                    if (m != null && !Baked.Contains(m.moduleName) && !retained.Contains(m))
                        result |= WeldFeatures.RuntimeModules;
            }
            return result;
        }
        internal static string WeldRemoveLabel(WeldFeatures features)
        {
            var items = new List<string>();
            if ((features & (WeldFeatures.ConfigModules | WeldFeatures.RuntimeModules)) != 0) items.Add("functional modules");
            if ((features & WeldFeatures.IVA) != 0) items.Add("IVA");
            if ((features & WeldFeatures.Crew) != 0) items.Add("crew capacity");
            return items.Count == 0 ? "Static snapshot (geometry and resources only)" :
                "Remove " + string.Join(", ", items.ToArray()) + " (static snapshot)";
        }
        internal static string WeldWarning(WeldFeatures features, bool removeFunctionality)
        {
            if (features == WeldFeatures.None) return null;
            var messages = new List<string>();
            if ((features & WeldFeatures.ConfigModules) != 0)
                messages.Add(removeFunctionality ? "Functional module definitions will be removed." :
                    "Functional module definitions are retained, but may not work. Model animation clips and effects are not exported; named transforms, node IDs, module dependencies and mass/cost modifiers may need manual fixes.");
            if ((features & WeldFeatures.RuntimeModules) != 0)
                messages.Add("Unmapped runtime modules are omitted.");
            if ((features & WeldFeatures.IVA) != 0)
                messages.Add(removeFunctionality ? "IVA will be removed." :
                    "One IVA reference is retained (reference part preferred); any additional IVAs are omitted. IVA placement may need manual fixes.");
            if ((features & WeldFeatures.Crew) != 0)
                messages.Add(removeFunctionality ? "Crew capacity will be removed." :
                    "Crew capacity is summed; seat counts may need manual fixes.");
            return "WARNING: " + string.Join(" ", messages.ToArray());
        }
        // Match configured instances by name and ordinal, like the single-part exporter.
        // Only removed/unmapped modifiers are baked; retained modules can calculate their own modifiers.
        static HashSet<PartModule> RetainedWeldModules(Part p, bool removeFunctionality, ConfigNode sourceConfig = null)
        {
            var retained = new HashSet<PartModule>();
            if (removeFunctionality) return retained;
            foreach (ConfigNode config in WeldConfigModules(sourceConfig ?? p.partInfo.partConfig))
            {
                string type = config.GetValue("name") ?? "";
                if (Baked.Contains(type) || type == "Welded") continue;
                foreach (PartModule m in p.Modules)
                    if (m != null && m.moduleName == type && retained.Add(m)) break;
            }
            return retained;
        }
        static IEnumerable<ConfigNode> WeldConfigModules(ConfigNode config)
        {
            return config.nodes.Cast<ConfigNode>().Where(n => n.name == "MODULE" || n.name.StartsWith("MODULE:", StringComparison.Ordinal));
        }
        static List<WeldSource> PrepareWeld(Part anchor, List<Part> parts, bool syncColliders, bool removeFunctionality, bool useOriginalConfig)
        {
            if (!HighLogic.LoadedSceneIsEditor || EditorLogic.fetch == null || EditorLogic.fetch.ship == null ||
                anchor == null || parts == null || parts.Count < 2 || parts[0] != anchor)
                throw new InvalidOperationException("Select at least two connected editor parts.");
            var selected = new HashSet<Part>(parts);
            if (selected.Count != parts.Count) throw new InvalidOperationException("Duplicate selected part.");
            foreach (Part p in parts)
            {
                if (p == null || !EditorLogic.fetch.ship.parts.Contains(p) || p.partInfo == null || p.partInfo.partConfig == null)
                    throw new InvalidOperationException("A selected part is no longer in the vessel or has no config. Reopen Weld parts.");
                string exclusion = WeldExclusionReason(p);
                if (exclusion != null)
                    throw new InvalidOperationException("Cannot weld " + p.partInfo.title + ": " + exclusion);
            }
            var reached = ConnectedWeldParts(anchor, selected);
            if (reached.Count != parts.Count) throw new InvalidOperationException("Selected parts must form one connected assembly.");
            var result = new List<WeldSource>();
            // Read each distinct source once per preview/export operation.
            var originalPlans = new Dictionary<AvailablePart, ExportPlan>();
            var originalErrors = new Dictionary<AvailablePart, string>();
            Quaternion inverse = Quaternion.Inverse(anchor.transform.rotation);
            foreach (Part p in parts)
            {
                Transform model = p.transform.Find("model");
                if (model == null || !model.gameObject.activeInHierarchy || model.parent != p.transform)
                    throw new InvalidOperationException("Missing active model on " + p.name);
                // Source part roots normally have unit scale; model child transforms own the sculpt.
                // Reject non-rigid root frames rather than silently dropping scale/shear.
                if ((p.transform.lossyScale - Vector3.one).sqrMagnitude > 1e-8f)
                    throw new InvalidOperationException("Non-unit part root scale is not supported: " + p.name);
                var sculptor = p.FindModuleImplementing<ModulePartSculptor>();
                var source = new WeldSource { Part = p, Model = model,
                    Morph = sculptor != null ? sculptor.GetWeldMorph(model, syncColliders) : null,
                    Position = inverse * (p.transform.position - anchor.transform.position),
                    Rotation = inverse * p.transform.rotation };
                source.UseOriginalConfig = useOriginalConfig;
                ExportPlan originalPlan;
                string originalError;
                if (!originalPlans.TryGetValue(p.partInfo, out originalPlan) && !originalErrors.TryGetValue(p.partInfo, out originalError))
                {
                    originalPlan = new ExportPlan();
                    try
                    {
                        // Read comments even if the literal PART is absent (patch-created parts).
                        if (useOriginalConfig) originalPlan.Source = LoadOriginalConfig(p, originalPlan);
                        else
                        {
                            originalPlan.OriginalConfigPath = p.GetPartFilePath();
                            originalPlan.OriginalFileText = File.ReadAllText(originalPlan.OriginalConfigPath);
                        }
                        originalPlans.Add(p.partInfo, originalPlan);
                    }
                    catch (Exception ex) { originalErrors.Add(p.partInfo, ex.Message); originalPlan = null; }
                }
                if (originalPlan != null)
                {
                    source.OriginalPath = p.GetPartGameDataFilePath();
                    source.OriginalText = originalPlan.OriginalFileText;
                }
                else
                {
                    source.OriginalReadError = originalErrors[p.partInfo];
                    if (useOriginalConfig) throw new InvalidOperationException("Cannot use original config for " + p.partInfo.name + ": " + source.OriginalReadError);
                }
                // Select the authoritative node exactly once. No loaded-config fallback in raw mode.
                source.Config = useOriginalConfig ? originalPlan.Source : p.partInfo.partConfig;
                if (source.Config == null || (useOriginalConfig && ReferenceEquals(source.Config, p.partInfo.partConfig)))
                    throw new InvalidOperationException("Could not obtain the requested config source for " + p.partInfo.name);
                if (syncColliders)
                    Log.Info("[weld-config] " + p.partInfo.name + " basis=" +
                        (useOriginalConfig ? "original disk file " + source.OriginalPath : "loaded after ModuleManager") +
                        "; configured modules=" + string.Join(", ", WeldConfigModules(source.Config).Select(m => m.GetValue("name") ?? "(unnamed)").ToArray()));
                Part prefab = p.partInfo.partPrefab;
                float baseMass = prefab != null ? prefab.mass : p.mass;
                double baseCost = p.partInfo.cost;
                if (prefab != null)
                    foreach (PartResource r in prefab.Resources)
                        if (r != null && r.info != null) baseCost -= r.amount * r.info.unitCost;
                source.Mass = baseMass; source.DryCost = baseCost;
                var situation = default(ModifierStagingSituation);
                // Bake modifiers only if their module will not exist in the exported config.
                var retained = RetainedWeldModules(p, removeFunctionality, source.Config);
                foreach (PartModule m in p.Modules)
                {
                    if (m == null || !m.isEnabled || retained.Contains(m)) continue;
                    var mm = m as IPartMassModifier;
                    var cm = m as IPartCostModifier;
                    if (mm != null) source.Mass += mm.GetModuleMass(baseMass, situation);
                    if (cm != null) source.DryCost += cm.GetModuleCost((float)baseCost, situation);
                }
                if (!(source.Mass > 0) || double.IsInfinity(source.Mass))
                    throw new InvalidOperationException("Invalid dry mass: " + p.name);
                Number(source.DryCost);
                result.Add(source);
            }
            return result;
        }
        static Vector3 WeldPoint(WeldSource source, Vector3 point) { return source.Position + source.Rotation * point; }
        static bool InternalNode(AttachNode node, HashSet<Part> selected)
        { return node != null && node.attachedPart != null && selected.Contains(node.attachedPart); }
        static void AddWeldedNode(ConfigNode cfg, WeldSource source, string key, string oldKey, AttachNode node)
        {
            string text = Vector(WeldPoint(source, node.position)) + ", " + Vector(source.Rotation * node.orientation) + ", " + node.size.ToString(CultureInfo.InvariantCulture);
            string original = source.Config.GetValue(oldKey);
            if (original != null)
            {
                string[] fields = original.Split(',');
                for (int i = 7; i < fields.Length; ++i) text += ", " + fields[i].Trim();
            }
            cfg.AddValue(key, text);
        }
        static double ConfigNumber(ConfigNode cfg, string key, double fallback)
        {
            double value;
            return double.TryParse(cfg.GetValue(key), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value) ? value : fallback;
        }
        // Preserve part-level config fields from every source, without copying baked geometry.
        // Numeric fields use the minimum explicitly supplied value. Non-numeric/repeated
        // fields retain the first supplying part's values (reference part comes first).
        static bool SkipWeldValue(string key)
        {
            return SkipValue(key) || key.StartsWith("node_", StringComparison.Ordinal) ||
                key == "attachRules" || key == "description" || key == "module" ||
                key == "crashTolerance" || key == "maxTemp" || key == "breakingForce" ||
                key == "breakingTorque" || key == "entryCost" || key == "MODEL";
        }
        static void CopyWeldValues(ConfigNode cfg, List<WeldSource> sources)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (WeldSource source in sources)
            {
                foreach (ConfigNode.Value field in source.Config.values)
                {
                    string key = field.name;
                    if (SkipWeldValue(key) || !seen.Add(key)) continue;
                    string[] first = source.Config.GetValues(key);
                    double minimum = double.PositiveInfinity;
                    bool numeric = first.Length == 1;
                    foreach (WeldSource candidate in sources)
                    {
                        string[] values = candidate.Config.GetValues(key);
                        if (values.Length == 0) continue;
                        double value;
                        if (values.Length != 1 || !double.TryParse(values[0], NumberStyles.Float,
                            CultureInfo.InvariantCulture, out value) || double.IsNaN(value) || double.IsInfinity(value))
                        { numeric = false; break; }
                        minimum = Math.Min(minimum, value);
                    }
                    if (numeric) cfg.AddValue(key, Number(minimum));
                    else foreach (string value in first) cfg.AddValue(key, value);
                }
            }
        }
        static void WeldDefault(ConfigNode cfg, string key, string value)
        {
            if (cfg.GetValue(key) == null) cfg.AddValue(key, value);
        }
        static ConfigNode BuildWeldedConfig(List<WeldSource> sources, string name, bool removeFunctionality)
        {
            var cfg = new ConfigNode("PART");
            ConfigNode first = sources[0].Config;
            CopyWeldValues(cfg, sources);
            cfg.AddValue("name", name); cfg.AddValue("module", "Part");
            cfg.AddValue("title", first.GetValue("title") ?? sources[0].Part.partInfo.title ?? name);
            cfg.AddValue("description", first.GetValue("description") ?? "");
            WeldDefault(cfg, "author", "PartSculptor");
            WeldDefault(cfg, "manufacturer", "PartSculptor");
            WeldDefault(cfg, "category", "Structural");
            WeldDefault(cfg, "subcategory", "0");
            WeldDefault(cfg, "TechRequired", "start");
            cfg.AddValue("scale", "1"); cfg.AddValue("rescaleFactor", "1");
            int crewCapacity = 0;
            ConfigNode retainedIVA = null;
            cfg.AddNode("MODEL").AddValue("model", ExportDirectory + "/" + name + "/model");
            var selected = new HashSet<Part>();
            foreach (WeldSource source in sources) selected.Add(source.Part);
            var resources = new SortedDictionary<string, WeldedResource>(StringComparer.Ordinal);
            double mass = 0, cost = 0, entryCost = double.PositiveInfinity, crash = double.MaxValue, maxTemp = double.MaxValue;
            double force = double.MaxValue, torque = double.MaxValue;
            Vector3 center = Vector3.zero;
            bool stack = false;
            WeldSource surfaceSource = null;
            int externalSurfaceCount = 0;
            for (int i = 0; i < sources.Count; ++i)
            {
                WeldSource source = sources[i]; Part p = source.Part;
                mass += source.Mass; cost += source.DryCost;
                center += (float)source.Mass * WeldPoint(source, p.CoMOffset);
                ConfigNode original = source.Config;
                if (!removeFunctionality)
                {
                    crewCapacity += p.CrewCapacity;
                    foreach (ConfigNode module in WeldConfigModules(original))
                        if (!Baked.Contains(module.GetValue("name") ?? "") && module.GetValue("name") != "Welded") cfg.AddNode(Copy(module));
                    // KSP PART supports one INTERNAL. Anchor comes first, then stable selection order.
                    if (retainedIVA == null)
                        foreach (ConfigNode iva in original.GetNodes("INTERNAL")) { retainedIVA = Copy(iva); break; }
                }
                entryCost = Math.Min(entryCost, ConfigNumber(original, "entryCost", double.PositiveInfinity));
                crash = Math.Min(crash, ConfigNumber(original, "crashTolerance", 6));
                maxTemp = Math.Min(maxTemp, ConfigNumber(original, "maxTemp", 2000));
                force = Math.Min(force, ConfigNumber(original, "breakingForce", 50));
                torque = Math.Min(torque, ConfigNumber(original, "breakingTorque", 50));
                int nodeIndex = 0;
                foreach (AttachNode node in p.attachNodes)
                {
                    if (node == null || node == p.srfAttachNode || InternalNode(node, selected)) continue;
                    // Prefix all external IDs and include an ordinal for duplicate/sanitized names.
                    string id = Regex.Replace(node.id ?? "node", "[^A-Za-z0-9_-]+", "_");
                    AddWeldedNode(cfg, source, "node_stack_p" + i + "_" + nodeIndex++ + "_" + id, "node_stack_" + node.id, node);
                    stack = true;
                }
                AttachNode surface = p.srfAttachNode;
                if (surface != null && !InternalNode(surface, selected))
                {
                    if (surface.attachedPart != null)
                    {
                        ++externalSurfaceCount; surfaceSource = source;
                    }
                    else if (surfaceSource == null) surfaceSource = source;
                }
                foreach (PartResource r in p.Resources)
                {
                    if (r == null || r.info == null) continue;
                    WeldedResource welded;
                    if (!resources.TryGetValue(r.resourceName, out welded)) resources.Add(r.resourceName, welded = new WeldedResource());
                    if (welded.Template == null)
                        foreach (ConfigNode resourceConfig in original.GetNodes("RESOURCE"))
                            if (resourceConfig.GetValue("name") == r.resourceName)
                            { welded.Template = Copy(resourceConfig); break; }
                    welded.Amount += r.amount; welded.Capacity += r.maxAmount;
                    welded.Cost += r.amount * r.info.unitCost;
                    welded.Flow &= r.flowState;
                }
            }
            cfg.AddValue("CrewCapacity", crewCapacity.ToString(CultureInfo.InvariantCulture));
            if (retainedIVA != null) cfg.AddNode(retainedIVA);
            if (externalSurfaceCount > 1) throw new InvalidOperationException("A welded part can have only one external surface-attachment node.");
            if (surfaceSource != null) AddWeldedNode(cfg, surfaceSource, "node_attach", "node_attach", surfaceSource.Part.srfAttachNode);
            cfg.AddValue("attachRules", (stack ? "1" : "0") + "," + (surfaceSource != null ? "1" : "0") + ",1,1,0");
            foreach (var item in resources)
            {
                var r = item.Value; ConfigNode resource = r.Template ?? new ConfigNode("RESOURCE");
                resource.SetValue("name", item.Key, true); resource.SetValue("amount", Number(r.Amount), true);
                resource.SetValue("maxAmount", Number(r.Capacity), true); resource.SetValue("flowState", r.Flow.ToString(), true);
                cfg.AddNode(resource);
                cost += r.Cost;
            }
            cfg.AddValue("mass", Number(mass)); cfg.AddValue("cost", Number(Math.Max(0, cost)));
            cfg.AddValue("entryCost", Number(double.IsPositiveInfinity(entryCost) ? 0 : Math.Max(0, entryCost)));
            cfg.AddValue("CoMOffset", Vector(center / (float)mass));
            cfg.AddValue("crashTolerance", Number(crash)); cfg.AddValue("maxTemp", Number(maxTemp));
            cfg.AddValue("breakingForce", Number(force)); cfg.AddValue("breakingTorque", Number(torque));
            WeldDefault(cfg, "dragModelType", "default"); WeldDefault(cfg, "maximum_drag", "0.2");
            WeldDefault(cfg, "minimum_drag", "0.2"); WeldDefault(cfg, "angularDrag", "2");
            cfg.AddNode("MODULE").AddValue("name", "Welded");
            EnsureExportTags(cfg);
            AddExportOrganizer(cfg);
            return cfg;
        }
        // Comments are emitted as text, not ConfigNode values: KSP discards comments when parsing.
        const string WeldCommentBegin = "// PartSculptor weld report begin";
        const string WeldCommentEnd = "// PartSculptor weld report end";
        static string WeldCommentSafe(string value)
        {
            return (value ?? "(unknown)").Replace('\r', ' ').Replace('\n', ' ');
        }
        static bool IsWeldRisk(string type)
        {
            return !string.IsNullOrEmpty(type) && type != "Welded" && !Baked.Contains(type);
        }
        static string WeldReport(List<WeldSource> sources, ConfigNode finalConfig, bool removeFunctionality)
        {
            var report = new StringBuilder();
            const string indent = "\t\t";
            Action<string> comment = line => report.Append(indent).Append("// ").AppendLine(WeldCommentSafe(line));
            report.Append(indent).AppendLine(WeldCommentBegin);
            comment("Marker for a welded part; original source parts:");
            foreach (var group in sources.GroupBy(source => new {
                Name = source.Config.GetValue("name") ?? source.Part.partInfo.name,
                Title = source.Part.partInfo.title }))
                comment(group.Count() + " x " + group.Key.Name + " - " + group.Key.Title);
            comment("Config basis: " + (sources[0].UseOriginalConfig ? "Original files before ModuleManager" : "Loaded configs after ModuleManager"));
            comment("Original source file comments (including inline comments; grouped by file):");
            foreach (var group in sources.GroupBy(source => source.OriginalPath ?? source.Part.partInfo.name))
            {
                WeldSource source = group.First();
                comment("Source file: " + group.Key + " (" + string.Join(", ", group.Select(x => x.Part.partInfo.name).Distinct().ToArray()) + ")");
                if (source.OriginalText == null)
                {
                    comment("Original comments unavailable: " + source.OriginalReadError);
                    continue;
                }
                using (var reader = new StringReader(source.OriginalText))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        int start = line.IndexOf("//", StringComparison.Ordinal);
                        if (start >= 0) comment("  " + line);
                    }
                }
            }
            bool useOriginalConfig = sources[0].UseOriginalConfig;
            if (useOriginalConfig)
                comment("Potentially problematic modules (original config definitions):");
            else
            {
                comment("Potentially problematic modules (selected config and live diagnostics):");
                comment("Configured counts refer to the selected config basis; live counts refer to the current vessel.");
                comment("Live-only diagnostics are not config definitions. See final config counts below.");
            }
            bool any = false;
            for (int i = 0; i < sources.Count; ++i)
            {
                Part part = sources[i].Part;
                ConfigNode original = sources[i].Config;
                var configured = WeldConfigModules(original).Select(m => m.GetValue("name"))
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
                        comment("    " + (removeFunctionality ? "Removed by static weld option." : "Configured instances retained by generated weld."));
                }
            }
            if (!any) comment(useOriginalConfig ? "  None detected in original configs." : "  None detected in source configs or live modules.");
            comment("Final config functional module counts (after any preview edits):");
            var finalModules = finalConfig.nodes.Cast<ConfigNode>()
                .Where(n => n.name == "MODULE" || n.name.StartsWith("MODULE:", StringComparison.Ordinal))
                .Select(n => n.GetValue("name")).Where(IsWeldRisk).GroupBy(n => n).OrderBy(g => g.Key, StringComparer.Ordinal);
            bool finalAny = false;
            foreach (var group in finalModules) { finalAny = true; comment("  " + group.Count() + " x " + group.Key); }
            if (!finalAny) comment("  None.");
            comment("Retained modules are experimental: verify transforms, animations, effects, node IDs,");
            comment("module dependencies, resource use and mass/cost modifiers before flight.");
            report.Append(indent).AppendLine(WeldCommentEnd);
            return report.ToString();
        }
        static string AddWeldReport(string text, List<WeldSource> sources, bool removeFunctionality)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            var markers = cfg.GetNodes("MODULE").Where(m => m.GetValue("name") == "Welded").ToArray();
            if (markers.Length != 1)
            {
                foreach (ConfigNode marker in markers) cfg.RemoveNode(marker);
                cfg.AddNode("MODULE").AddValue("name", "Welded");
                var normalized = new StringBuilder(); WriteConfigNode(normalized, cfg, 0); text = normalized.ToString();
            }
            // Strip only our previous generated report; preserve other preview comments where possible.
            text = Regex.Replace(text, @"(?m)^[ \t]*" + Regex.Escape(WeldCommentBegin) +
                @"[ \t]*\r?\n[\s\S]*?^[ \t]*" + Regex.Escape(WeldCommentEnd) + @"[ \t]*(?:\r?\n|$)", "");
            string report = WeldReport(sources, cfg, removeFunctionality);
            // Identify a direct PART/MODULE name value, not a nested module or a comment.
            int depth = 0;
            string pending = null, topNode = null;
            foreach (Match match in Regex.Matches(text, @"[^\r\n]+(?:\r?\n|$)"))
            {
                string line = match.Value;
                int comment = line.IndexOf("//", StringComparison.Ordinal);
                string code = (comment < 0 ? line : line.Substring(0, comment)).Trim();
                if (code.Length == 0) continue;
                if (code.IndexOf('=') >= 0)
                {
                    if (depth == 2 && topNode == "MODULE" && Regex.IsMatch(code, @"^name\s*=\s*Welded$"))
                    {
                        int offset = match.Index + match.Length;
                        return text.Insert(offset, (line.EndsWith("\n", StringComparison.Ordinal) ? "" : Environment.NewLine) + report);
                    }
                    continue;
                }
                foreach (char ch in code)
                {
                    if (ch == '{') { if (depth == 1) topNode = (pending ?? "").Trim(); ++depth; pending = null; }
                    else if (ch == '}') { --depth; if (depth == 1) topNode = null; pending = null; }
                    else pending = (pending ?? "") + ch;
                }
                if (pending != null) pending = pending.Trim();
            }
            // Unusual preview formatting: canonical serialization guarantees a recognizable marker.
            var canonical = new StringBuilder(); WriteConfigNode(canonical, cfg, 0);
            string formatted = canonical.ToString();
            if (formatted == text) throw new InvalidOperationException("Cannot locate the Welded module for its report.");
            return AddWeldReport(formatted, sources, removeFunctionality);
        }
        static string WeldedText(List<WeldSource> sources, string name, bool removeFunctionality)
        {
            var text = new StringBuilder(); WriteConfigNode(text, BuildWeldedConfig(sources, name, removeFunctionality), 0);
            return AddWeldReport(text.ToString(), sources, removeFunctionality);
        }
        internal static string BuildWeldedConfigText(Part anchor, List<Part> parts, string name, bool removeFunctionality, bool useOriginalConfig = true)
        {
            string error = NameError(name); if (error != null) throw new ArgumentException(error);
            return WeldedText(PrepareWeld(anchor, parts, false, removeFunctionality, useOriginalConfig), name, removeFunctionality);
        }
        internal static string ExportWelded(Part anchor, List<Part> parts, string name, string editedConfig, string editBaseline, bool removeFunctionality, bool useOriginalConfig = true)
        {
            string error = NameError(name); if (error != null) throw new ArgumentException(error);
            string parent = Path.GetFullPath(ExportParent());
            if (NameInUse(name, parent)) throw new IOException("A loaded part or export folder already has that name.");
            List<WeldSource> sources = PrepareWeld(anchor, parts, true, removeFunctionality, useOriginalConfig);
            string configText = WeldedText(sources, name, removeFunctionality);
            if (editedConfig != null)
            {
                if (!string.Equals(configText, editBaseline, StringComparison.Ordinal))
                    throw new InvalidOperationException("Saved config edits are out of date. Reopen Preview config and reset to generated.");
                ValidateEditedConfig(editedConfig, name);
                configText = editedConfig;
                configText = EnsureExportOrganizer(configText);
                configText = AddWeldReport(configText, sources, removeFunctionality);
            }
            string gameData = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"));
            string destination = Path.Combine(parent, name);
            string temporary = Path.Combine(KSPUtil.ApplicationRootPath, ".PartSculptorWeld-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(parent); Directory.CreateDirectory(temporary);
            try
            {
                var writer = new StaticMuWriter(anchor, gameData, temporary, true, removeFunctionality, null);
                writer.SaveWelded(sources, Path.Combine(temporary, "model.mu"), name);
                File.WriteAllText(Path.Combine(temporary, "part.cfg"), configText, new UTF8Encoding(false));
                Directory.Move(temporary, destination);
                return destination;
            }
            finally { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); }
        }
    }

    internal sealed class StaticMuWriter
    {
        const int Child = 0, EndChild = 1, Filter = 7, RendererRecord = 8, Materials = 10,
            Textures = 12, MeshStart = 13, Vertices = 14, UV = 15, UV2 = 16, Normals = 17,
            Tangents = 18, Triangles = 19, MeshEnd = 22, TagLayer = 24, MeshColliderRecord = 25,
            SphereRecord = 26, CapsuleRecord = 27, BoxRecord = 28, VertexColors = 32;
        Part part;
        readonly string gameData, folder;
        readonly bool freezeEffects, removeIVA;
        bool bakeSkinnedMeshes; // Enabled only by SaveWelded, not single-part exports.
        FaceMorphSupport morph;
        readonly List<Material> materials = new List<Material>();
        readonly List<TextureRecord> textures = new List<TextureRecord>();
        int renderCount, solidCount;
        // Prepared once per source, only during export (never in the window GUI).
        readonly Dictionary<Collider, bool> exportColliders = new Dictionary<Collider, bool>();
        readonly List<string> colliderDiagnostics = new List<string>();
        sealed class TextureRecord { internal Texture Texture; internal bool Normal; internal string FileName; }
        internal StaticMuWriter(Part part, string gameData, string folder, bool freezeEffects, bool removeIVA, FaceMorphSupport morph)
        { this.part = part; this.gameData = gameData; this.folder = folder; this.freezeEffects = freezeEffects; this.removeIVA = removeIVA; this.morph = morph; }
        internal void Save(Transform model, string path, string name)
        {
            bakeSkinnedMeshes = false;
            using (var w = new BinaryWriter(File.Create(path), new UTF8Encoding(false)))
            {
                w.Write(76543); w.Write(5); w.Write(name);
                TransformRecord(w, name, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                PrepareExportColliders(model);
                w.Write(Child); WriteObject(w, model); w.Write(EndChild);
                ValidateGeometry(0, 0);
                w.Write(Materials); w.Write(materials.Count);
                foreach (Material material in materials) WriteMaterial(w, material);
                w.Write(Textures); w.Write(textures.Count);
                foreach (TextureRecord texture in textures) { w.Write(texture.FileName); w.Write(texture.Normal ? 1 : 0); }
            }
        }
        internal static void SaveGenerated(GeneratedPrimitive primitive,string path,string name)
        {
            // Use an actual KSP diffuse material with an exported neutral texture.
            // No source part, texture database lookup, or live editor collider needed.
            var texture=new Texture2D(2,2,TextureFormat.RGB24,false);
            try
            {
                var color=new Color(.74f,.74f,.74f,1);texture.SetPixels(new[]{color,color,color,color});texture.Apply();
                File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(path),"generated.png"),texture.EncodeToPNG());
            }
            finally{UnityEngine.Object.Destroy(texture);}
            using(var w=new BinaryWriter(File.Create(path),new UTF8Encoding(false)))
            {
                w.Write(76543);w.Write(5);w.Write(name);TransformRecord(w,name,Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                if(primitive.Leaves.Count>0)
                {
                    int leafIndex=0;
                    foreach(var leaf in primitive.Leaves)
                    {
                        w.Write(Child);TransformRecord(w,"door_leaf_"+leafIndex++,leaf.Pivot,Quaternion.identity,Vector3.one,"Untagged",0);
                        w.Write(Child);TransformRecord(w,"generated_surface",Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                        Mesh leafVisual=leaf.Visual.ToMesh(true);
                        try{w.Write(Filter);WriteMesh(w,leafVisual,true);}finally{UnityEngine.Object.Destroy(leafVisual);}
                        w.Write(RendererRecord);w.Write((byte)1);w.Write((byte)1);w.Write(1);w.Write(0);w.Write(EndChild);
                        int ci=0;foreach(var section in leaf.Colliders)
                        {
                            w.Write(Child);TransformRecord(w,"COL_"+ci++,Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                            Mesh leafCollider=section.ToMesh(false);
                            try{w.Write(MeshColliderRecord);w.Write((byte)0);w.Write((byte)1);WriteMesh(w,leafCollider,false);}finally{UnityEngine.Object.Destroy(leafCollider);}
                            w.Write(EndChild);
                        }
                        w.Write(EndChild);
                    }
                }
                else
                {
                w.Write(Child);TransformRecord(w,"generated_surface",Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                Mesh visual=primitive.Visual.ToMesh(true);
                try{w.Write(Filter);WriteMesh(w,visual,true);}finally{UnityEngine.Object.Destroy(visual);}
                w.Write(RendererRecord);w.Write((byte)1);w.Write((byte)1);w.Write(1);w.Write(0);w.Write(EndChild);
                int index=0;
                foreach(var section in primitive.Colliders)
                {
                    w.Write(Child);TransformRecord(w,"COL_"+index++,Vector3.zero,Quaternion.identity,Vector3.one,"Untagged",0);
                    Mesh collider=section.ToMesh(false);
                    try{w.Write(MeshColliderRecord);w.Write((byte)0);w.Write((byte)1);WriteMesh(w,collider,false);}finally{UnityEngine.Object.Destroy(collider);}
                    w.Write(EndChild);
                }
                }
                w.Write(Materials);w.Write(1);w.Write("Generated diffuse");w.Write("KSP/Diffuse");w.Write(1);
                w.Write("_MainTex");w.Write(4);w.Write(0);V2(w,Vector2.one);V2(w,Vector2.zero);
                w.Write(Textures);w.Write(1);w.Write("generated.png");w.Write(0);
            }
        }
        internal void SaveWelded(List<MorphedPartExporter.WeldSource> sources, string path, string name)
        {
            bakeSkinnedMeshes = true;
            using (var w = new BinaryWriter(File.Create(path), new UTF8Encoding(false)))
            {
                w.Write(76543); w.Write(5); w.Write(name);
                TransformRecord(w, name, Vector3.zero, Quaternion.identity, Vector3.one, "Untagged", 0);
                for (int i = 0; i < sources.Count; ++i)
                {
                    var source = sources[i];
                    part = source.Part; morph = source.Morph;
                    int beforeRender = renderCount, beforeSolid = solidCount;
                    PrepareExportColliders(source.Model);
                    // Keep every model-local transform (including the sculpted root scale),
                    // under a new wrapper in the reference part's coordinate system.
                    w.Write(Child);
                    TransformRecord(w, "welded_part_" + i, source.Position, source.Rotation, Vector3.one, "Untagged", 0);
                    w.Write(Child); WriteObject(w, source.Model); w.Write(EndChild);
                    w.Write(EndChild);
                    ValidateGeometry(beforeRender, beforeSolid);
                }
                // One shared material/texture table for the entire MU, not one per part.
                w.Write(Materials); w.Write(materials.Count);
                foreach (Material material in materials) WriteMaterial(w, material);
                w.Write(Textures); w.Write(textures.Count);
                foreach (TextureRecord texture in textures) { w.Write(texture.FileName); w.Write(texture.Normal ? 1 : 0); }
            }
        }
        static void F(BinaryWriter w, float v)
        { if (float.IsNaN(v) || float.IsInfinity(v)) throw new InvalidOperationException("Mesh contains a non-finite coordinate."); w.Write(v); }
        static void V(BinaryWriter w, Vector3 v) { F(w, v.x); F(w, v.y); F(w, v.z); }
        static void V2(BinaryWriter w, Vector2 v) { F(w, v.x); F(w, v.y); }
        static void V4(BinaryWriter w, Vector4 v) { F(w, v.x); F(w, v.y); F(w, v.z); F(w, v.w); }
        static void TransformRecord(BinaryWriter w, string name, Vector3 p, Quaternion q, Vector3 s, string tag, int layer)
        {
            w.Write(name); V(w, p); V4(w, new Vector4(q.x, q.y, q.z, q.w)); V(w, s);
            w.Write(TagLayer); w.Write(tag); w.Write(layer);
        }
        void ValidateGeometry(int beforeRender, int beforeSolid)
        {
            string label = part.partInfo != null ? part.partInfo.title + " (" + part.name + ")" : part.name;
            if (renderCount == beforeRender || solidCount == beforeSolid)
                DumpColliderDiagnostics();
            if (renderCount == beforeRender)
                throw new InvalidOperationException("Selected part has no exportable visible geometry: " + label);
            if (solidCount == beforeSolid)
                throw new InvalidOperationException("Selected part has no exportable solid collider: " + label +
                    ". See KSP.log for Export collider: entries.");
        }

        // Match by part-relative transform path (including repeated sibling names)
        // and ordinal among components of the exact same collider type.
        static Collider FindPrefabCollider(Part owner, Collider live)
        {
            Transform original = FaceMorphSupport.PrefabTransform(owner, live.transform);
            if (original == null) return null;
            Type type = live.GetType();
            Component[] candidates = live.transform.GetComponents(type);
            int index = Array.IndexOf(candidates, (Component)live);
            Component[] native = original.GetComponents(type);
            return index >= 0 && index < native.Length ? native[index] as Collider : null;
        }

        static string ColliderPath(Transform t)
        {
            string path = t.name;
            while (t.parent != null && t.GetComponent<Part>() == null)
            {
                t = t.parent;
                path = t.name + "/" + path;
            }
            return path;
        }

        void LogExportCollider(Collider c, Collider original, string reason)
        {
            string message = "Export collider: " + part.name + "; path=" + ColliderPath(c.transform) +
                "; type=" + c.GetType().Name + "; active=" + c.gameObject.activeInHierarchy +
                "; enabled=" + c.enabled + "; trigger=" + c.isTrigger +
                "; prefab=" + (original == null ? "no match" : "enabled=" + original.enabled + ", trigger=" + original.isTrigger) +
                "; " + reason;
            colliderDiagnostics.Add(message);
            if (Settings.DebugLogChanges) Log.Info(message);
        }

        // The shared logger defaults to ERROR. Dump the complete inventory on
        // failure even with debugLogChanges off; normal exports stay quiet.
        void DumpColliderDiagnostics()
        {
            if (colliderDiagnostics.Count == 0)
                Log.Error("Export collider: " + part.name + "; no owned colliders found.");
            else
                foreach (string message in colliderDiagnostics) Log.Error(message);
        }

        static bool IsSurfaceAttachHelper(Transform t)
        {
            for (; t != null && t.GetComponent<Part>() == null; t = t.parent)
                if (t.name.IndexOf("Surface Attach Collider", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static bool SupportedCollider(Collider c)
        {
            MeshCollider mc = c as MeshCollider;
            if (mc != null)
                return mc.convex && mc.sharedMesh != null && mc.sharedMesh.isReadable &&
                    mc.sharedMesh.vertexCount > 0 && mc.sharedMesh.subMeshCount > 0;
            return c is BoxCollider || c is SphereCollider || c is CapsuleCollider;
        }

        void PrepareExportColliders(Transform model)
        {
            exportColliders.Clear();
            colliderDiagnostics.Clear();
            var recovery = new List<Collider>();
            var disabledRings = new List<MeshCollider>();
            bool hasSolid = false;
            foreach (Collider c in part.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || c.GetComponentInParent<Part>() != part) continue;
                Collider original = FindPrefabCollider(part, c);
                if (!c.transform.IsChildOf(model) && c.transform != model)
                { LogExportCollider(c, original, "skipped: outside exported model hierarchy"); continue; }
                if (!c.gameObject.activeInHierarchy)
                { LogExportCollider(c, original, "skipped: inactive model object"); continue; }
                if (IsSurfaceAttachHelper(c.transform))
                { LogExportCollider(c, original, "skipped: surface attachment helper"); continue; }
                bool auxiliary = FaceMorphSupport.IsAuxiliaryCollision(c.transform);
                MeshCollider mc = c as MeshCollider;
                Collider nativePrimitive = mc != null && morph != null ? morph.ExportProxyNative(mc) : null;
                if (nativePrimitive != null) original = FindPrefabCollider(part, nativePrimitive);
                bool prefabSolid = original != null && original.enabled && !original.isTrigger;
                bool knownBody = !auxiliary && mc != null &&
                    ((morph != null && morph.IsExportBodyCollider(mc)) || FaceMorphSupport.IsConventionalExportBody(mc));
                // Auxiliary volumes may be retained as triggers with IVA, but
                // must never become solid simply because editor state changed.
                bool trigger = auxiliary || (c.isTrigger && !prefabSolid && !knownBody);
                if (!c.enabled)
                {
                    if (auxiliary || (morph != null && morph.IsReplacedExportCollider(c)))
                    { LogExportCollider(c, original, "skipped: disabled auxiliary or replaced native collider"); continue; }
                    if (prefabSolid && SupportedCollider(c)) recovery.Add(c);
                    else if (mc != null && morph != null && morph.ExportRingParent(mc) != null && SupportedCollider(c)) disabledRings.Add(mc);
                    else LogExportCollider(c, original, "skipped: disabled without supported solid prefab match");
                    continue;
                }
                if (trigger && removeIVA)
                { LogExportCollider(c, original, "skipped: interaction/trigger volume (IVA removed)"); continue; }
                if (!SupportedCollider(c))
                {
                    LogExportCollider(c, original, "rejected: unsupported collider or missing/unreadable/non-convex mesh");
                    // Do not silently omit active collision geometry. Keep the
                    // writer's validation/error behavior for unsupported shapes.
                    DumpColliderDiagnostics();
                    throw new InvalidOperationException("Unsupported or unreadable export collider: " + part.name + "/" + c.name + ". See KSP.log.");
                }
                exportColliders.Add(c, trigger);
                if (!trigger) hasSolid = true;
                LogExportCollider(c, original, trigger ? "exported as trigger (not a solid)" :
                    c.isTrigger ? "exported as solid: editor trigger restored" : "exported as solid");
            }
            // Only recover temporarily disabled native body colliders when the
            // source otherwise has no solid. Never enable a GameObject or edit
            // a live/prefab collider. Use the current live shape, not prefab mesh.
            foreach (Collider c in recovery)
            {
                if (!hasSolid) exportColliders.Add(c, false);
                LogExportCollider(c, FindPrefabCollider(part, c), hasSolid ?
                    "skipped: disabled, another active solid exists" : "exported as solid: disabled body recovered from prefab");
            }
            foreach (MeshCollider c in disabledRings)
            {
                bool parentTrigger;
                MeshCollider parent = morph.ExportRingParent(c);
                if (parent != null && exportColliders.TryGetValue(parent, out parentTrigger) && !parentTrigger && !hasSolid)
                {
                    exportColliders.Add(c, false);
                    LogExportCollider(c, null, "exported as solid: recovered ring section");
                }
                else LogExportCollider(c, null, "skipped: disabled ring section");
            }
        }

        void WriteObject(BinaryWriter w, Transform t)
        {
            // KSP applies editor selection layers at runtime. Keep interaction tags
            // but do not bake temporary editor layers into the new asset.
            TransformRecord(w, t.name, t.localPosition, t.localRotation, t.localScale, t.tag, 0);
            if (!bakeSkinnedMeshes && t.GetComponent<SkinnedMeshRenderer>() != null)
                throw new InvalidOperationException("Skinned meshes are not supported: " + t.name);
            if (!freezeEffects && (t.GetComponent<Animation>() != null || t.GetComponent<Animator>() != null || t.GetComponent<Light>() != null || t.GetComponent<ParticleSystem>() != null))
                throw new InvalidOperationException("Animated/effect model: " + t.name + ". Use Static snapshot to freeze visible geometry.");
            MeshRenderer renderer = t.GetComponent<MeshRenderer>();
            MeshFilter filter = t.GetComponent<MeshFilter>();
            bool hasVisual = renderer != null && renderer.enabled;
            if (hasVisual)
            {
                if (filter == null || filter.sharedMesh == null) throw new InvalidOperationException("Missing visual mesh: " + t.name);
                WriteVisualMesh(w, renderer, filter.sharedMesh);
            }
            if (bakeSkinnedMeshes)
            {
                int skinIndex = 0;
                foreach (SkinnedMeshRenderer skin in t.GetComponents<SkinnedMeshRenderer>())
                {
                    if (!skin.enabled || !skin.gameObject.activeInHierarchy) continue;
                    // Keep the original transform for the first visual. If a regular
                    // renderer or another skin is present, give it an identity child
                    // instead of writing duplicate mesh/renderer records on one object.
                    if (hasVisual)
                    {
                        w.Write(Child);
                        TransformRecord(w, t.name + "_skin_" + ++skinIndex, Vector3.zero, Quaternion.identity, Vector3.one, t.tag, 0);
                    }
                    WriteBakedSkin(w, skin);
                    if (hasVisual) w.Write(EndChild);
                    hasVisual = true;
                }
            }
            // Multiple colliders on a transform need independent MU child records.
            int colliderIndex = 0;
            foreach (Collider c in t.GetComponents<Collider>())
            {
                bool trigger;
                if (!exportColliders.TryGetValue(c, out trigger)) continue;
                if (colliderIndex++ == 0) WriteCollider(w, c, trigger);
                else
                {
                    w.Write(Child);
                    TransformRecord(w, t.name + "_collision_" + colliderIndex, Vector3.zero, Quaternion.identity, Vector3.one, t.tag, 0);
                    WriteCollider(w, c, trigger);
                    w.Write(EndChild);
                }
                if (!trigger) ++solidCount;
            }
            foreach (Transform child in t)
                if (child.gameObject.activeSelf && child.GetComponentInParent<Part>() == part)
                { w.Write(Child); WriteObject(w, child); w.Write(EndChild); }
        }
        void WriteBakedSkin(BinaryWriter w, SkinnedMeshRenderer skin)
        {
            if (skin.sharedMesh == null)
                throw new InvalidOperationException("Missing skinned visual mesh: " + part.name + "/" + skin.name);
            var bakedMesh = new Mesh();
            try
            {
                // Unity 2019 BakeMesh captures the current pose in renderer-local
                // coordinates. Keep the existing transform hierarchy and its scale.
                // Only serialize static geometry; never alter the live skin or bones.
                skin.BakeMesh(bakedMesh);
                WriteVisualMesh(w, skin, bakedMesh);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Unable to bake skinned mesh: " + part.name + "/" + skin.name + ". " + ex.Message, ex);
            }
            finally { UnityEngine.Object.Destroy(bakedMesh); }
        }
        void WriteVisualMesh(BinaryWriter w, Renderer renderer, Mesh mesh)
        {
            w.Write(Filter); WriteMesh(w, mesh, true);
            w.Write(RendererRecord); w.Write((byte)(renderer.shadowCastingMode != ShadowCastingMode.Off ? 1 : 0));
            w.Write((byte)(renderer.receiveShadows ? 1 : 0));
            Material[] slots = renderer.sharedMaterials;
            if (slots.Length != mesh.subMeshCount) throw new InvalidOperationException("Material/submesh mismatch: " + renderer.name);
            w.Write(slots.Length);
            foreach (Material m in slots)
            {
                if (m == null) throw new InvalidOperationException("Missing material: " + renderer.name);
                int index = materials.IndexOf(m);
                if (index < 0) { index = materials.Count; materials.Add(m); }
                w.Write(index);
            }
            ++renderCount;
        }
        static void WriteCollider(BinaryWriter w, Collider c, bool trigger)
        {
            byte flag = (byte)(trigger ? 1 : 0);
            var mc = c as MeshCollider;
            if (mc != null)
            {
                if (!mc.convex) throw new InvalidOperationException("Non-convex moving-part collider: " + c.name);
                w.Write(MeshColliderRecord); w.Write(flag); w.Write((byte)1); WriteMesh(w, mc.sharedMesh, false); return;
            }
            var box = c as BoxCollider;
            if (box != null) { w.Write(BoxRecord); w.Write(flag); V(w, box.size); V(w, box.center); return; }
            var sphere = c as SphereCollider;
            if (sphere != null) { w.Write(SphereRecord); w.Write(flag); F(w, sphere.radius); V(w, sphere.center); return; }
            var capsule = c as CapsuleCollider;
            if (capsule != null) { w.Write(CapsuleRecord); w.Write(flag); F(w, capsule.radius); F(w, capsule.height); w.Write(capsule.direction); V(w, capsule.center); return; }
            throw new InvalidOperationException("Unsupported collider: " + c.GetType().Name);
        }
        static void WriteMesh(BinaryWriter w, Mesh m, bool visual)
        {
            if (m == null || !m.isReadable || m.vertexCount == 0 || m.subMeshCount == 0) throw new InvalidOperationException("Missing or unreadable mesh.");
            int count = m.vertexCount;
            w.Write(MeshStart); w.Write(count); w.Write(m.subMeshCount);
            w.Write(Vertices); foreach (Vector3 p in m.vertices) V(w, p);
            if (visual)
            {
                Vector2[] uv = m.uv; if (uv.Length == count) { w.Write(UV); foreach (Vector2 v in uv) V2(w, v); }
                Vector2[] uv2 = m.uv2; if (uv2.Length == count) { w.Write(UV2); foreach (Vector2 v in uv2) V2(w, v); }
                Vector3[] normals = m.normals; if (normals.Length == count) { w.Write(Normals); foreach (Vector3 v in normals) V(w, v); }
                Vector4[] tangents = m.tangents; if (tangents.Length == count) { w.Write(Tangents); foreach (Vector4 v in tangents) V4(w, v); }
                Color32[] colors = m.colors32; if (colors.Length == count) { w.Write(VertexColors); foreach (Color32 c in colors) { w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a); } }
            }
            for (int i = 0; i < m.subMeshCount; ++i)
            {
                if (m.GetTopology(i) != MeshTopology.Triangles) throw new InvalidOperationException("Only triangle meshes can be exported.");
                int[] indices = m.GetTriangles(i);
                w.Write(Triangles); w.Write(indices.Length);
                foreach (int index in indices) { if (index < 0 || index >= count) throw new InvalidOperationException("Invalid mesh index."); w.Write(index); }
            }
            w.Write(MeshEnd);
        }
        void WriteMaterial(BinaryWriter w, Material m)
        {
            Shader shader = m.shader;
            if (shader == null || (!shader.name.StartsWith("KSP/", StringComparison.Ordinal) && !string.Equals(shader.name, "DepthMask", StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException("Unsupported material shader: " + (shader == null ? "(none)" : shader.name));
            w.Write(m.name); w.Write(shader.name);
            // Material property table is variable length; collect serialized records first.
            using (var buffer = new MemoryStream())
            using (var b = new BinaryWriter(buffer))
            {
                int count = 0;
                for (int i = 0; i < shader.GetPropertyCount(); ++i)
                {
                    string p = shader.GetPropertyName(i);
                    ShaderPropertyType type = shader.GetPropertyType(i);
                    if (type == ShaderPropertyType.Texture)
                    {
                        Texture tex = m.GetTexture(p);
                        if (tex == null) continue;
                        b.Write(p); b.Write(4); b.Write(TextureIndex(tex, p == "_BumpMap" || p.IndexOf("normal", StringComparison.OrdinalIgnoreCase) >= 0));
                        V2(b, m.GetTextureScale(p)); V2(b, m.GetTextureOffset(p));
                    }
                    else if (type == ShaderPropertyType.Color) { b.Write(p); b.Write(0); V4(b, (Vector4)m.GetColor(p)); }
                    else if (type == ShaderPropertyType.Vector) { b.Write(p); b.Write(1); V4(b, m.GetVector(p)); }
                    else if (type == ShaderPropertyType.Float || type == ShaderPropertyType.Range) { b.Write(p); b.Write(3); F(b, m.GetFloat(p)); }
                    else continue;
                    ++count;
                }
                b.Flush(); w.Write(count); w.Write(buffer.ToArray());
            }
        }
        int TextureIndex(Texture tex, bool normal)
        {
            for (int i = 0; i < textures.Count; ++i) if (textures[i].Texture == tex && textures[i].Normal == normal) return i;
            string source = ResolveTexture(tex, normal);
            string file = "texture_" + textures.Count.ToString("D3", CultureInfo.InvariantCulture) + (normal ? "_NRM" : "") + Path.GetExtension(source).ToLowerInvariant();
            File.Copy(source, Path.Combine(folder, file));
            textures.Add(new TextureRecord { Texture = tex, Normal = normal, FileName = file });
            return textures.Count - 1;
        }
        static readonly string[] TextureExtensions = { ".dds", ".png", ".mbm", ".tga", ".jpg", ".jpeg" };
        string ResolveTexture(Texture tex, bool normal)
        {
            // Match a real GameDatabase texture by object identity. Never guess from
            // a basename alone, or re-encode a GPU-compressed normal map as a PNG.
            string prefix = gameData.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string url = tex.name.Replace('\\', '/');
            string path = Path.GetFullPath(Path.Combine(gameData, url));
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                foreach (string ext in TextureExtensions)
                {
                    string candidate = path.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? path : path + ext;
                    if (File.Exists(candidate) && MatchesTexture(candidate, prefix, tex, normal)) return candidate;
                }
            string stem = Path.GetFileNameWithoutExtension(url);
            foreach (string file in Directory.EnumerateFiles(gameData, "*", SearchOption.AllDirectories))
            {
                if (!string.Equals(Path.GetFileNameWithoutExtension(file), stem, StringComparison.OrdinalIgnoreCase)) continue;
                if (Array.IndexOf(TextureExtensions, Path.GetExtension(file).ToLowerInvariant()) < 0) continue;
                if (MatchesTexture(file, prefix, tex, normal)) return file;
            }
            throw new InvalidOperationException("Texture has no identifiable source asset: " + tex.name + ". Runtime-generated textures are not supported.");
        }
        static bool MatchesTexture(string file, string prefix, Texture tex, bool normal)
        {
            string relative = file.Substring(prefix.Length).Replace('\\', '/');
            string url = relative.Substring(0, relative.Length - Path.GetExtension(relative).Length);
            return GameDatabase.Instance.GetTexture(url, normal) == tex;
        }
    }
}
