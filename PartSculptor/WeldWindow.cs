// Editor window, navigation, help and configuration controls.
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
    public partial class ModulePartSculptor
    {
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
    }

    internal static partial class MorphedPartExportWindow
    {
        const int WindowId = 0x514347;
        static ModulePartSculptor owner;
        const int WeldIntroWindowId = 0x51434B;
        const string WeldIntroLockId = "PartSculptor_WeldIntroModal";

        static bool HasWeldIntroAcknowledgment()
        {
            // The marker is checked each time; it does not set the session acknowledgment.
            // Removing it restores the notice unless the user has already accepted it.
            return weldIntroAcknowledged || File.Exists(Path.Combine(
                Path.Combine(KSPUtil.ApplicationRootPath, "GameData/PartSculptor"), "debug.txt"));
        }
        static void AcknowledgeWeldIntro()
        {
            weldIntroAcknowledged = true;
        }
        static string LocalizedWeldIntro(string tag)
        {
            // A literal // in a CFG value can start a comment. Decode the tokens
            // only after KSP has loaded/localized the text. Support either form of newline.
            return KSP.Localization.Localizer.Format(tag)
                .Replace("[[slash]]", "/").Replace("[[backslash]]", "\\")
                .Replace("\\n", "\n").Replace("<bold>", "<b>").Replace("</bold>", "</b>");
        }
        static void OpenWeldIntro(ModulePartSculptor module, Part anchor)
        {
            owner = module;
            ClearPreview();
            ClearWeldCache();
            weldIntroAnchor = anchor;
            weldIntroChecked = weldIntroContinue = false;
            weldIntroReachedBottom = false;
            weldIntroScroll = Vector2.zero;
            weldIntroText = LocalizedWeldIntro("#PartSculptor_WeldIntro_Body");
            weldIntroOpen = true;
            // The modal blocks other IMGUI windows; this lock also blocks stock
            // editor picking, camera, shortcuts and other game controls.
            InputLockManager.SetControlLock(WeldIntroLockId);
            weldIntroLocked = true;
        }
        static void CloseWeldIntro()
        {
            weldIntroOpen = weldIntroChecked = weldIntroContinue = false;
            weldIntroReachedBottom = false;
            weldIntroAnchor = null;
            weldIntroText = null;
            if (weldIntroLocked)
            {
                InputLockManager.RemoveControlLock(WeldIntroLockId);
                weldIntroLocked = false;
            }
        }
        internal static void CloseWeldIntroFor(ModulePartSculptor module)
        {
            if (weldIntroOpen && owner == module) CloseFor(module);
        }
        static void DrawWeldIntro()
        {
            float w = Mathf.Min(Screen.width, Mathf.Max(760f, Screen.width * .65f));
            float h = Mathf.Min(Screen.height, Mathf.Max(480f, Screen.height * .65f));
            weldIntroWindow = new Rect((Screen.width - w) * .5f, (Screen.height - h) * .5f, w, h);
            GUISkin old = GUI.skin;
            int oldDepth = GUI.depth;
            try
            {
                GUI.skin = ScaleUserSettings.WindowSkin(old);
                GUI.depth = -1000;
                GUI.ModalWindow(WeldIntroWindowId, weldIntroWindow, DrawWeldIntroContent,
                    LocalizedWeldIntro("#PartSculptor_WeldIntro_Title"));
            }
            finally { GUI.depth = oldDepth; GUI.skin = old; }
        }
        static void DrawWeldIntroContent(int id)
        {
            float width = Mathf.Max(1f, weldIntroWindow.width - 2f * Padding);
            // Twice the base body font size, without skin-imposed dimensions.
            GUIStyle text = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true,
                fontSize = 2 * Mathf.Max(16, GUI.skin.label.fontSize),
                fixedWidth = 0f, fixedHeight = 0f, alignment = TextAnchor.UpperLeft };
            // A skin may give its toggle a fixed width intended for just the check mark.
            // Draw the check mark and its clickable label separately across a full footer row.
            GUIStyle toggle = new GUIStyle(GUI.skin.toggle) { wordWrap = false,
                fixedWidth = 0f, fixedHeight = 0f };
            GUIStyle toggleLabel = new GUIStyle(GUI.skin.label) { wordWrap = true,
                fontSize = Mathf.Max(20, GUI.skin.label.fontSize), fixedWidth = 0f,
                fixedHeight = 0f, alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0) };
            string acknowledgment = LocalizedWeldIntro("#PartSculptor_WeldIntro_Acknowledge");
            const float checkSize = 24f, checkGap = 8f;
            float labelWidth = Mathf.Max(1f, width - checkSize - checkGap);
            float toggleHeight = Mathf.Max(28f, toggleLabel.CalcHeight(new GUIContent(acknowledgment), labelWidth) + 4f);
            float okY = weldIntroWindow.height - Padding - 32f;
            float toggleY = okY - toggleHeight - 8f;
            Rect viewport = new Rect(Padding, TitleHeight, width, Mathf.Max(1f, toggleY - TitleHeight - 12f));
            // Measure the actual wrapped content, reserving room for the skin's
            // vertical scrollbar so a horizontal scrollbar cannot hide the last line.
            GUIStyle scrollbar = GUI.skin.verticalScrollbar;
            float scrollReserve = Mathf.Max(24f, scrollbar.fixedWidth + scrollbar.margin.left + 1f);
            float textWidth = Mathf.Max(1f, width - scrollReserve);
            float textHeight = Mathf.Max(viewport.height, text.CalcHeight(new GUIContent(weldIntroText), textWidth) + 8f);
            float maxScrollY = Mathf.Max(0f, textHeight - viewport.height);
            bool needsScroll = maxScrollY > 0f;
            weldIntroScroll = GUI.BeginScrollView(viewport, weldIntroScroll,
                new Rect(0, 0, textWidth, textHeight), false, needsScroll);
            GUI.Label(new Rect(0, 0, textWidth, textHeight), weldIntroText, text);
            GUI.EndScrollView();
            // Allow sub-pixel rounding at the bottom, but do not unlock a scrollable
            // notice at its initial position. Once reached, keep the footer unlocked.
            if (needsScroll && weldIntroScroll.y > 0f && weldIntroScroll.y >= maxScrollY - .5f)
                weldIntroReachedBottom = true;
            bool canAcknowledge = !needsScroll || weldIntroReachedBottom;
            // A resize before reaching the bottom may make previously fitting text scrollable.
            if (!canAcknowledge) weldIntroChecked = false;
            bool enabled = GUI.enabled;
            try
            {
                GUI.enabled = enabled && canAcknowledge && !weldIntroContinue;
                weldIntroChecked = GUI.Toggle(new Rect(Padding, toggleY + (toggleHeight - checkSize) * .5f,
                    checkSize, checkSize), weldIntroChecked, GUIContent.none, toggle);
                if (GUI.Button(new Rect(Padding + checkSize + checkGap, toggleY, labelWidth, toggleHeight),
                    acknowledgment, toggleLabel))
                    weldIntroChecked = !weldIntroChecked;
                GUI.enabled = enabled && canAcknowledge && weldIntroChecked && !weldIntroContinue;
                const float okWidth = 120f;
                if (GUI.Button(new Rect((weldIntroWindow.width - okWidth) * .5f, okY, okWidth, 32f),
                    LocalizedWeldIntro("#PartSculptor_WeldIntro_OK")))
                {
                    AcknowledgeWeldIntro();
                    // Switch to the weld selector on the next Layout pass.
                    weldIntroContinue = true;
                }
            }
            finally { GUI.enabled = enabled; }
            if (WindowCloseButton.Draw(weldIntroWindow)) CloseFor(owner);
        }

        internal static void OpenWeld(ModulePartSculptor module, Part anchor)
        {
            if (weldIntroOpen) return;
            if (WeldedRuntimeLoader.Busy) return;
            if (!HasWeldIntroAcknowledgment())
            {
                OpenWeldIntro(module, anchor);
                return;
            }
            owner = module;
            ClearPreview();
            welding = true;
            weldCompleted = weldCompletionPending = false;
            completedWeldDestination = null; weldLiveLoad = null;
            weldLiveStartError = null; weldLiveErrorScroll = Vector2.zero;
            confirmRestart = false; restartError = null;
            checkedWeldName = checkedWeldNameError = null; nextWeldNameCheck = 0f;
            removeWeldFunctionality = false;
            keepWeldIVAAndCrew = false;
            sumWeldInventories = false;
            freezeWeldSolar = false;
            includeWeldCompounds = null;
            includeWeldSeparators = false;
            weldUseOriginalConfig = true;
            weldAsSubassembly = false;
            confirmWeldWarning = false;
            weldRevision = 0;
            ClearWeldCache();
            weldReStockInstalled = MorphedPartExporter.ReStockInstalled;
            weldFreeIVAInstalled = MorphedPartExporter.FreeIVAInstalled;
            Settings.Load();
            showWeldHelpButton = !ScaleUserSettings.HideWeldingInstructions;
            weldVisibleTabs = VisibleWeldTabs(HasWeldModWarnings);
            weldVisibleTabLabels = weldVisibleTabs.Select(tab => WeldTabLabels[(int)tab]).ToArray();
            weldTab = weldVisibleTabs[0];
            weldAnchor = anchor;
            plan = null;
            name = "";
            weldTitle = "";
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
                    if (candidate != null && connected.Contains(candidate) &&
                        !MorphedPartExporter.HideWeldCandidate(candidate, freezeWeldSolar)) weldCandidates.Add(candidate);
                weldSelection.Add(anchor);
                name = MorphedPartExporter.SuggestName(anchor.partInfo.name, true);
                weldTitle = "Welded " + (string.IsNullOrWhiteSpace(anchor.partInfo.title) ? name : anchor.partInfo.title);
                RefreshWeldCache();
            }
            catch (Exception ex) { failed = true; status = ex.Message; }
            FitWindowToScreen();
        }

        static bool DrawWeldHatches(GUIStyle wrap)
        {
            if (RemoveWeldIVAAndCrew || weldHatches.Count == 0) return false;
            if (referenceWeldHatch != null)
            {
                bool unsupported = !StaticMuWriter.CanExportWeldHatch(referenceWeldHatch);
                GUILayout.Label((unsupported ? "Reference hatch is unsupported; see Errors: " : "Reference part hatch retained: ") + StaticMuWriter.WeldHatchLabel(referenceWeldHatch, weldCandidates), wrap);
                return unsupported;
            }
            GUILayout.Label(weldHatches.Count == 1 ? "Hatch available on another part:" : "Multiple hatches found. Select which hatch to retain. All other airlock triggers will be removed from the welded model.", wrap);
            GUIStyle checkboxStyle = HatchCheckboxStyle();
            GUIStyle labelStyle = HatchToggleStyle();
            for (int i = 0; i < weldHatches.Count; ++i)
            {
                Collider hatch = weldHatches[i];
                bool chosen = selectedWeldHatch == hatch;
                bool wasEnabled = GUI.enabled;
                GUI.enabled = wasEnabled && StaticMuWriter.CanExportWeldHatch(hatch);
                bool clicked = false;
                using (new GUILayout.HorizontalScope())
                {
                    clicked = GUILayout.Toggle(chosen, "", checkboxStyle, GUILayout.Width(24f), GUILayout.Height(24f), GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(false));
                    GUILayout.Label("Hatch " + (i + 1) + " — " + StaticMuWriter.WeldHatchLabel(hatch, weldCandidates), labelStyle, GUILayout.ExpandWidth(true));
                }
                bool changed = GUI.enabled && clicked && !chosen;
                GUI.enabled = wasEnabled;
                if (changed)
                {
                    selectedWeldHatch = hatch;
                    ++weldRevision;
                    confirmWeldWarning = false;
                }
            }
            if (selectedWeldHatch == null)
                GUILayout.Label("Select one hatch before previewing or exporting.", wrap);
            return !StaticMuWriter.CanExportWeldHatch(selectedWeldHatch);
        }
        static GUIStyle HatchCheckboxStyle()
        {
            return new GUIStyle(GUI.skin.toggle) { wordWrap = false, stretchWidth = false,
                stretchHeight = false, fixedWidth = 24f, fixedHeight = 24f };
        }
        static GUIStyle HatchToggleStyle()
        {
            // This is a text label, not a toggle. Never stretch the skin's
            // checkbox textures behind the entire row or wrapped label.
            var style = new GUIStyle(GUI.skin.label) { wordWrap = true, stretchWidth = true,
                stretchHeight = false, fixedWidth = 0f, fixedHeight = 0f, alignment = TextAnchor.MiddleLeft };
            foreach (GUIStyleState state in new[] { style.normal, style.hover, style.active, style.focused,
                style.onNormal, style.onHover, style.onActive, style.onFocused }) state.background = null;
            return style;
        }

        static void OpenWeldFuelConfig()
        {
            try
            {
                if (removeWeldFunctionality) throw new InvalidOperationException("Fuel switch configuration requires a functional weld.");
                if (savedConfig != null) throw new InvalidOperationException("Reset manual config preview edits to generated before configuring welded fuel.");
                RefreshWeldCache();
                string basis = WeldFuelBaseText();
                string snapshot = string.Equals(weldFuelBasis, basis, StringComparison.Ordinal) ? weldFuelSnapshot : null;
                Part anchor = weldAnchor;
                FuelSwitchConfigurator.EditorWindow.OpenForWeldedPart(anchor, basis, snapshot, (blocks, savedSnapshot) =>
                {
                    if (owner == null || !welding || weldAnchor != anchor || removeWeldFunctionality ||
                        !string.Equals(basis, WeldFuelBaseText(), StringComparison.Ordinal))
                        throw new InvalidOperationException("Weld changed during fuel editing. Reopen Fuel Switch Configurator.");
                    // Validate the same generated PART that will be exported before accepting the setup.
                    MorphedPartExporter.BuildWeldedConfigText(weldAnchor, SelectedWeldParts(), name, weldTitle, removeWeldFunctionality, weldUseOriginalConfig, weldAsSubassembly, selectedWeldHatch, sumWeldInventories, freezeWeldSolar, blocks, keepWeldIVAAndCrew, includeWeldSeparators, ignoredModules: weldIgnoredModules, ignoredInstances: weldIgnoredInstances);
                    string display = MorphedPartExporter.FormatSavedWeldFuelConfig(blocks, name);
                    weldFuelBlocks = blocks; weldFuelSnapshot = savedSnapshot; weldFuelBasis = basis; weldFuelDisplay = display;
                    ++weldRevision;
                    ClearPreview();
                    failed = false; status = "Saved fuel configuration for the pending welded part.";
                }, window);
            }
            catch (Exception ex) { failed = true; status = ex.Message; requestedWeldTab = WeldTab.Errors; }
        }
        static void DrawWeldComplete(int id)
        {
            GUIStyle wrap = new GUIStyle(GUI.skin.label) { wordWrap = true, alignment = TextAnchor.MiddleCenter };
            GUIStyle restart = new GUIStyle(wrap) { fontSize = Mathf.Max(20, GUI.skin.label.fontSize + 8), fontStyle = FontStyle.Bold };
            restart.normal.textColor = new Color(1f, 0.75f, 0.05f, 1f);
            float bodyWidth = window.width - 2f * Padding;
            GUI.Label(new Rect(Padding, TitleHeight, bodyWidth, 65f), status, wrap);
            bool loading = weldLiveLoad != null && weldLiveLoad.Busy;
            bool inserted = weldLiveLoad != null && weldLiveLoad.Success;
            string liveMessage = weldLiveLoad == null
                ? (weldLiveStartError ?? (weldAsSubassembly ? "Experimental: insert and save the welded part in Subassemblies before restarting. ModuleManager patches require a restart. Save your craft first." : "Experimental: load this export now, without applying a new ModuleManager patch pass. Save your craft first."))
                : weldLiveLoad.Message;
            bool reportInsertionError = !string.IsNullOrEmpty(weldLiveStartError) ||
                (weldLiveLoad != null && !loading && (!inserted || weldLiveLoad.ReportBug));
            if (reportInsertionError)
            {
                // Keep the report request ahead of potentially long exception text.
                // Scroll within this area so the existing action buttons remain visible.
                GUIStyle errorStyle = InvalidNameStyle(wrap);
                errorStyle.alignment = TextAnchor.UpperLeft;
                errorStyle.richText = false;
                GUIStyle detailStyle = new GUIStyle(wrap) { alignment = TextAnchor.UpperLeft, richText = false };
                string instructions = LocalizedWeldIntro("#PartSculptor_WeldInsert_BugReport") +
                    "\n" + MorphedPartExporter.WeldIssueUrl;
                float top = TitleHeight + 65f;
                Rect errorRect = new Rect(Padding, top, bodyWidth, Mathf.Max(1f, window.height / 2f + 60f - top));
                float textWidth = Mathf.Max(1f, bodyWidth - 24f);
                float reportHeight = errorStyle.CalcHeight(new GUIContent(instructions), textWidth);
                float detailHeight = detailStyle.CalcHeight(new GUIContent(liveMessage), textWidth);
                weldLiveErrorScroll = GUI.BeginScrollView(errorRect, weldLiveErrorScroll,
                    new Rect(0f, 0f, textWidth, reportHeight + 8f + detailHeight));
                GUI.Label(new Rect(0f, 0f, textWidth, reportHeight), instructions, errorStyle);
                GUI.Label(new Rect(0f, reportHeight + 8f, textWidth, detailHeight), liveMessage, detailStyle);
                GUI.EndScrollView();
            }
            else
            {
                GUI.Label(new Rect(Padding, window.height / 2f - 90f, bodyWidth, 66f),
                    inserted ? (weldAsSubassembly ? "Welded subassembly saved." : "Welded part loaded into the editor catalog.") :
                    (weldAsSubassembly ? "Insert subassembly to finish saving." : "Restart KSP to load the new part."), restart);
                GUI.Label(new Rect(Padding, window.height / 2f - 24f, bodyWidth, 86f), liveMessage, wrap);
            }
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !loading && weldLiveLoad == null && !confirmRestart &&
                !WeldedRuntimeLoader.Busy && !string.IsNullOrEmpty(completedWeldDestination);
            float insertWidth = Mathf.Min(300f, bodyWidth);
            if (GUI.Button(new Rect((window.width - insertWidth) * .5f, window.height / 2f + 66f, insertWidth, 32f),
                weldAsSubassembly ? "Insert subassembly (experimental)" : "Insert part (experimental)"))
            {
                weldLiveStartError = null;
                weldLiveErrorScroll = Vector2.zero;
                try { weldLiveLoad = WeldedRuntimeLoader.InsertWeldedPart(name, completedWeldDestination); }
                catch (Exception ex)
                {
                    weldLiveStartError = "Live loading failed: " + ex.GetBaseException().Message +
                        "\nThe export is saved. Restart KSP to load it.";
                    ScaleDebug.RestoreWarning("[weld-live] insertion start failed: " + ex);
                }
            }
            GUI.enabled = enabled && !loading;
            if (confirmRestart)
                GUI.Label(new Rect(Padding, window.height - FooterHeight - 88f, bodyWidth, 80f),
                    "Restart KSP now? Save your craft first. Unsaved editor changes may be lost.", wrap);
            else if (!string.IsNullOrEmpty(restartError))
                GUI.Label(new Rect(Padding, window.height - FooterHeight - 88f, bodyWidth, 80f), restartError, InvalidNameStyle(wrap));
            float y = window.height - FooterHeight + 5f, h = FooterHeight - 12f;
            float w = Mathf.Max(1f, (window.width - 3f * Padding) / 2f);
            if (GUI.Button(new Rect(Padding, y, w, h), confirmRestart ? "Confirm restart" : "Restart game..."))
            {
                if (!confirmRestart) { confirmRestart = true; restartError = null; }
                else
                {
                    confirmRestart = false;
                    try { WeldedPartsWindow.RestartGame(); }
                    catch (Exception ex) { restartError = "Could not restart KSP: " + ex.Message; }
                }
            }
            if (GUI.Button(new Rect(2f * Padding + w, y, w, h), confirmRestart ? "Cancel" : "Close") | WindowCloseButton.Draw(window))
            {
                if (confirmRestart) confirmRestart = false;
                else { owner = null; ClearPreview(); ClearWeldCache(); }
            }
            GUI.enabled = enabled;
            GUI.DragWindow(new Rect(0f, 0f, window.width, TitleHeight));
        }

        static GUIStyle InvalidNameStyle(GUIStyle basis)
        {
            var style = new GUIStyle(basis) { fontStyle = FontStyle.Bold };
            style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor = Color.red;
            style.onNormal.textColor = style.onHover.textColor = style.onActive.textColor = style.onFocused.textColor = Color.red;
            return style;
        }

        static void DrawWeldModules(GUIStyle wrap)
        {
            // A long module name, detail or error must not widen the scroll view
            // and put all right-aligned controls beyond the window edge.
            float scrollbar = Mathf.Max(24f, GUI.skin.verticalScrollbar.fixedWidth + 8f);
            float width = Mathf.Max(1f, window.width - 2f * Padding - scrollbar);
            using (new GUILayout.VerticalScope(GUILayout.Width(width)))
                DrawWeldModuleContents(wrap);
        }
        static void DrawWeldModuleContents(GUIStyle wrap)
        {
            // Defer expensive source/config inspection and row changes to Layout.
            if (Event.current.type == EventType.Layout)
            {
                weldModuleFilter = weldModuleFilterInput.Trim();
                if (weldShowPartModules != weldShowPartModulesInput) weldModulesDirty = true;
                weldShowPartModules = weldShowPartModulesInput;
                weldHasIgnoredModules = weldIgnoredModules.Count != 0 || weldIgnoredInstances.Any;
                weldCollapsedModuleParts.Clear();
                weldCollapsedModuleParts.UnionWith(requestedCollapsedModuleParts);
            }
            if (Event.current.type == EventType.Layout && (weldModulesDirty || weldModules == null || weldModulesRevision != weldRevision))
                RefreshWeldModules();
            weldShowPartModulesInput = GUILayout.Toggle(weldShowPartModulesInput, "Advanced mode (show modules for each selected part)");
            GUILayout.Label(weldShowPartModules ? "Modules grouped by individual selected part." :
                "All modules on selected source parts and in the pending welded PART. Counts are grouped by module name.", wrap);
            GUILayout.Label(weldUseOriginalConfig ? "Using Original config files." : "Using After ModuleManager patches.", wrap);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Filter:", GUILayout.ExpandWidth(false));
                weldModuleFilterInput = GUILayout.TextField(weldModuleFilterInput, GUILayout.ExpandWidth(true));
                if (GUILayout.Button("Clear", GUILayout.ExpandWidth(false))) weldModuleFilterInput = "";
            }
            if (GUILayout.Button("Refresh modules")) weldModulesDirty = true;
            GUILayout.Label(weldShowPartModules ?
                "Red modules have errors. Ignore during weld excludes only that source module instance. A type ignored in the grouped view stays ignored for all parts. Individual selections reset if the config source changes." :
                "Red modules have errors. Ignore during weld removes every definition of that module type from the exported part, without changing the source vessel. Individual exclusions also apply.", wrap);
            if (weldHasIgnoredModules && GUILayout.Button("Clear ignored modules"))
            {
                weldIgnoredModules.Clear();
                weldIgnoredInstances.Clear();
                WeldModuleIgnoreChanged();
            }
            if (savedConfig != null && savedWeldRevision != weldRevision)
                GUILayout.Label("Module settings changed. Reset the saved config preview to generated and review your edits.", wrap);
            if (weldModules == null) return;
            GUILayout.Label("Source = chosen config definitions; additional = loaded or live modules not represented by that count; excluded = modules on selected parts removed by Weld Settings. Final = exported config definitions, not a guarantee of runtime functionality.", wrap);
            if (savedConfig != null && weldModules.HasFinal) GUILayout.Label("Final counts use the saved config preview edits.", wrap);
            if (!string.IsNullOrEmpty(weldModulesError))
                GUILayout.Label("Final module list unavailable: " + weldModulesError + " Source modules are shown below; their final status is unknown.", wrap);
            foreach (string note in weldModules.Notes) GUILayout.Label(note, wrap);
            if (weldShowPartModules)
            {
                DrawWeldPartModules(wrap);
                return;
            }
            var visibleRows = weldModules.Rows.Where(r => r.Name.IndexOf(weldModuleFilter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            GUILayout.Label("Showing " + visibleRows.Count + " of " + weldModules.Rows.Count + " module types.", wrap);
            if (weldModules.HasFinal)
            {
                GUILayout.Label("Included in final weld (" + visibleRows.Count(r => r.Final > 0) + " module types, " + visibleRows.Sum(r => r.Final) + " definitions)", GUI.skin.box);
                foreach (var row in visibleRows.Where(r => r.Final > 0)) DrawWeldModuleRow(row, true, wrap);
                GUILayout.Space(6f);
                GUILayout.Label("Not included in final weld (" + visibleRows.Count(r => r.Final == 0) + " module types)", GUI.skin.box);
                foreach (var row in visibleRows.Where(r => r.Final == 0)) DrawWeldModuleRow(row, true, wrap);
            }
            else
            {
                GUILayout.Label("Source modules (final status unknown)", GUI.skin.box);
                foreach (var row in visibleRows) DrawWeldModuleRow(row, false, wrap);
            }
            if (weldModules.Rows.Count == 0) GUILayout.Label("No module definitions found.", wrap);
            else if (visibleRows.Count == 0) GUILayout.Label("No modules match the filter.", wrap);
        }
        static void DrawWeldPartModules(GUIStyle wrap)
        {
            GUILayout.Space(16f);
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Show modules for all parts"))
                    requestedCollapsedModuleParts.Clear();
                if (GUILayout.Button("Hide modules for all parts"))
                {
                    requestedCollapsedModuleParts.Clear();
                    requestedCollapsedModuleParts.UnionWith(weldModules.Parts.Select(p => p.Part));
                }
            }
            GUILayout.Space(16f);
            int shown = 0;
            bool firstVisiblePart = true;
            var partHeading = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleLeft, wordWrap = true, stretchWidth = true };
            foreach (var partRow in weldModules.Parts)
            {
                var visible = partRow.Modules.Where(m => m.Name.IndexOf(weldModuleFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    partRow.Label.IndexOf(weldModuleFilter, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                if (visible.Length == 0 && weldModuleFilter.Length != 0) continue;
                if (!firstVisiblePart) GUILayout.Space(16f);
                firstVisiblePart = false;
                bool expanded = !weldCollapsedModuleParts.Contains(partRow.Part);
                using (new GUILayout.HorizontalScope())
                {
                    bool requestedExpanded = GUILayout.Toggle(expanded, new GUIContent("", "Show modules for this part (display only)"),
                        HatchCheckboxStyle(), GUILayout.Width(24f), GUILayout.Height(24f));
                    if (requestedExpanded != expanded)
                    {
                        if (requestedExpanded) requestedCollapsedModuleParts.Remove(partRow.Part);
                        else requestedCollapsedModuleParts.Add(partRow.Part);
                    }
                    GUILayout.Label(partRow.Label + (partRow.Effective ? "" : " (excluded by weld options)"), partHeading, GUILayout.ExpandWidth(true));
                }
                if (!expanded) continue;
                // Indent the entire module section without shifting the part heading
                // or the right edge of the ignore checkboxes.
                GUILayout.BeginHorizontal();
                GUILayout.Space(48f);
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                    if (visible.Length == 0) GUILayout.Label("No modules on this part.", wrap);
                    foreach (var instance in visible)
                    {
                        ++shown;
                        string error;
                        bool hasError = partRow.Errors.TryGetValue(instance.Name, out error);
                        bool ignoredType = MorphedPartExporter.IsUserIgnoredWeldModule(instance.Name, weldIgnoredModules);
                        bool ignored = weldIgnoredInstances.Contains(partRow.Part, instance.Name, instance.Ordinal);
                        if (ignored || ignoredType) hasError = false;
                        var style = hasError ? InvalidNameStyle(wrap) : ModuleStatusStyle(instance.Name, wrap);
                        GUILayout.BeginVertical(GUI.skin.box);
                        GUILayout.Label(instance.Name + " #" + (instance.Ordinal + 1), style, GUILayout.ExpandWidth(true));
                        bool chosen = DrawModuleIgnoreControl(instance.Name, ignored, ignoredType, hasError);
                        if (chosen != ignored)
                        {
                            weldIgnoredInstances.Set(partRow.Part, instance.Name, instance.Ordinal, chosen);
                            WeldModuleIgnoreChanged();
                        }
                        string state = ignored || ignoredType ? "Ignored by user" : !partRow.Effective ? "Excluded by weld options" :
                            weldModules.HasFinal ? instance.State : "Final status unknown";
                        GUILayout.Label((instance.Configured ? "Source config" : "Additional loaded/live module") + " — " + state, style);
                        if (!string.IsNullOrEmpty(instance.Detail)) GUILayout.Label(instance.Detail, style);
                        if (hasError) GUILayout.Label(error, style);
                        GUILayout.EndVertical();
                    }
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("Showing " + shown + " of " + weldModules.Parts.Sum(p => p.Modules.Count) + " source module instances.", wrap);
            GUILayout.Label("Status reflects the generated source plan. Generated-only modules and final totals (including fuel setup and manual preview edits) are shown in the grouped view. Merged source modules may contribute to a single exported definition.", wrap);
        }
        static void DrawWeldModuleRow(MorphedPartExporter.WeldModuleAuditRow row, bool hasFinal, GUIStyle wrap)
        {
            string counts = "Source: " + row.Source + "; additional: " + row.Additional + "; excluded: " + row.Excluded;
            int individuallyIgnored = weldModules.Parts.Sum(p => p.Modules.Count(m => m.Name == row.Name &&
                weldIgnoredInstances.Contains(p.Part, m.Name, m.Ordinal)));
            if (individuallyIgnored != 0) counts += "; individually ignored: " + individuallyIgnored;
            if (hasFinal)
            {
                counts += "; final: " + row.Final;
                if (row.Conditional > 0) counts += " (" + row.Conditional + " conditional)";
                if (row.Final > 0 && row.Source + row.Additional == 0) counts += "; generated or added";
                else if (row.Final > 0 && row.Final < row.Source + row.Additional) counts += "; some source instances merged, replaced or omitted";
                else if (row.Final == 0)
                {
                    counts += "; no final definition";
                    if (row.Source + row.Additional == 0 && row.Excluded > 0) counts += " (source parts excluded)";
                    else if (removeWeldFunctionality) counts += " (static snapshot)";
                    else if (row.Source == 0 && row.Additional > 0) counts += " (not in chosen config source)";
                }
            }
            string moduleError;
            bool hasError = weldModuleErrors.TryGetValue(row.Name, out moduleError);
            bool ignored = MorphedPartExporter.IsUserIgnoredWeldModule(row.Name, weldIgnoredModules);
            if (ignored) hasError = false;
            var rowStyle = hasError ? InvalidNameStyle(wrap) : ModuleStatusStyle(row.Name, wrap);
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(row.Name, new GUIStyle(rowStyle) { fontStyle = FontStyle.Bold }, GUILayout.ExpandWidth(true));
            bool chosen = DrawModuleIgnoreControl(row.Name, ignored, false, hasError);
            if (chosen != ignored)
            {
                if (chosen) weldIgnoredModules.Add(row.Name);
                else
                {
                    weldIgnoredModules.Remove(row.Name);
                    if (row.Name == "ModuleControlSurface" || row.Name == "ModuleWeldedControlSurface")
                    {
                        weldIgnoredModules.Remove("ModuleControlSurface");
                        weldIgnoredModules.Remove("ModuleWeldedControlSurface");
                    }
                }
                WeldModuleIgnoreChanged();
            }
            GUILayout.Label(counts + (ignored ? "; ignored by user" : ""), rowStyle);
            if (hasError) GUILayout.Label(moduleError, rowStyle);
            GUILayout.EndVertical();
        }
        // Reserve a separate line for the switch in both views. A text toggle
        // remains readable even in skins with invisible empty checkbox textures.
        static bool DrawModuleIgnoreControl(string type, bool ignored, bool ignoredType, bool hasError)
        {
            bool required = type == "Welded" || type == "(unnamed)";
            bool enabled = GUI.enabled;
            bool editable = enabled && !required && !ignoredType;
            bool selected = ignored || ignoredType;
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                string label = required ? "Required metadata" : ignoredType ? "Ignored for all parts" : "Ignore during weld";
                GUILayout.Label(new GUIContent(label, hasError ? "Exclude this module to resolve its error." : ""), GUILayout.ExpandWidth(false));
                try
                {
                    GUI.enabled = editable;
                    bool chosen = GUILayout.Toggle(selected, selected ? "Yes" : "No", GUI.skin.button,
                        GUILayout.Width(64f), GUILayout.Height(28f));
                    return editable ? chosen : ignored;
                }
                finally { GUI.enabled = enabled; }
            }
        }
        // Lightweight renderer for the guide's Markdown subset. Cache parsed text
        // on opening the Instructions tab instead of doing disk I/O on every OnGUI pass.
        static string FormatWeldInstructionInline(string text)
        {
            // Don't let angle-bracket markup from the file become Unity rich text.
            text = text.Replace("<", "\uFF1C").Replace(">", "\uFF1E");
            text = Regex.Replace(text, @"\*\*(.+?)\*\*", "<b>$1</b>");
            text = Regex.Replace(text, @"(?<!\*)\*([^*]+)\*(?!\*)", "<i>$1</i>");
            text = Regex.Replace(text, @"\u0060([^\u0060]+)\u0060", "$1");
            return text;
        }
        static void LoadWeldInstructions()
        {
            weldInstructionLines = new List<WeldInstructionLine>();
            weldInstructionsError = null;
            try
            {
                string path = Path.Combine(KSPUtil.ApplicationRootPath, WeldingInstructionsFile);
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    var heading = Regex.Match(line, @"^(#{1,6})\s+(.+)$");
                    int level = heading.Success ? heading.Groups[1].Value.Length : 0;
                    if (heading.Success) line = heading.Groups[2].Value.Trim();
                    else line = Regex.Replace(line, @"^[-+*]\s+", "• ");
                    weldInstructionLines.Add(new WeldInstructionLine { Heading = level, Text = FormatWeldInstructionInline(line) });
                }
                if (!weldInstructionLines.Any(line => !string.IsNullOrWhiteSpace(line.Text)))
                    weldInstructionsError = "Welding instructions file is empty: " + WeldingInstructionsFile;
            }
            catch (Exception ex)
            {
                weldInstructionLines.Clear();
                weldInstructionsError = "Cannot load welding instructions from " + WeldingInstructionsFile + ": " + ex.Message;
            }
        }
        static void DrawWeldInstructions(GUIStyle wrap)
        {
            bool hidden = ScaleUserSettings.HideWeldingInstructions;
            bool chosen = GUILayout.Toggle(hidden, "Hide welding help button");
            if (chosen != hidden)
                ScaleSettingsWindow.SetHideWeldingInstructionsFromWelder(chosen, out weldInstructionsPreferenceError);
            GUILayout.Label(weldInstructionsPreferenceError ?? "Takes effect after closing the welding window. Re-enable in Settings.",
                string.IsNullOrEmpty(weldInstructionsPreferenceError) ? wrap : InvalidNameStyle(wrap));
            GUILayout.Space(8f);
            if (Event.current.type == EventType.Layout && weldInstructionLines == null)
                LoadWeldInstructions();
            if (weldInstructionLines == null) return;
            if (!string.IsNullOrEmpty(weldInstructionsError))
            {
                GUILayout.Label(weldInstructionsError, InvalidNameStyle(wrap));
                return;
            }
            var body = new GUIStyle(wrap) { richText = true, alignment = TextAnchor.UpperLeft };
            var title = new GUIStyle(body) { fontStyle = FontStyle.Bold, fontSize = Mathf.Max(18, body.fontSize + 4) };
            var heading = new GUIStyle(body) { fontStyle = FontStyle.Bold, fontSize = Mathf.Max(15, body.fontSize + 2) };
            foreach (WeldInstructionLine line in weldInstructionLines)
            {
                if (string.IsNullOrEmpty(line.Text)) GUILayout.Space(8f);
                else GUILayout.Label(line.Text, line.Heading == 1 ? title : line.Heading > 1 ? heading : body, GUILayout.ExpandWidth(true));
            }
        }
        static void DrawWeldModWarnings(GUIStyle wrap, GUIStyle warning)
        {
            GUILayout.Label("It is recommended to remove both ReStock and FreeIVA if they are installed before welding.", warning);
            GUILayout.Label("Restart KSP after removing either mod so that its patches and loaded assets are no longer active.", wrap);
            if (weldReStockInstalled)
            {
                GUILayout.Space(8f);
                GUILayout.Label("ReStock is installed", warning);
                GUILayout.Label("ReStock replaces the part model and all textures, which can cause problems since the weld will be using the configs as modified by ModuleManager.", wrap);
                GUILayout.Label("If ReStock is installed, the configs used will be those generated AFTER ModuleManager has modified them.", wrap);
            }
            if (weldFreeIVAInstalled)
            {
                GUILayout.Space(8f);
                GUILayout.Label("FreeIVA is installed", warning);
                GUILayout.Label("FreeIVA includes configs for B9PartSwitch which cannot be moved into the welded part. While ModuleFreeIVA definitions will be part of a functional weld when present in the chosen configs and not ignored, their support is considered experimental and is not guaranteed to work.", wrap);
            }
        }

        static bool Fold(Section id, string label, string summary, int errors = 0, int warnings = 0)
        {
            bool open = expanded.Contains(id);
            var style = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, wordWrap = true,
                fixedHeight = 0f, fontStyle = FontStyle.Bold };
            if (errors > 0) style.normal.textColor = Color.red;
            else if (warnings > 0) style.normal.textColor = Color.yellow;
            string caption = (open ? "−  " : "+  ") + label + (string.IsNullOrEmpty(summary) ? "" : "  —  " + summary);
            if (errors > 0) caption += "  •  " + errors + " error(s)";
            if (warnings > 0) caption += "  •  " + warnings + " warning(s)";
            GUILayout.Space(5f);
            if (GUILayout.Button(caption, style, GUILayout.ExpandWidth(true), GUILayout.MinHeight(30f)))
            {
                if (open) nextExpanded.Remove(id); else nextExpanded.Add(id);
            }
            if (focusSection == id && Event.current.type == EventType.Repaint)
            {
                weldTabScroll[(int)WeldTab.Settings] = new Vector2(0, GUILayoutUtility.GetLastRect().y);
                focusSection = null;
            }
            return open;
        }

        static GUIStyle ModuleStatusStyle(string type, GUIStyle normal)
        {
            if (string.IsNullOrEmpty(type) || string.IsNullOrEmpty(weldExperimentalModuleWarnings) ||
                !weldExperimentalModuleWarnings.Contains(type)) return normal;
            var style = new GUIStyle(normal);
            style.normal.textColor = Color.yellow;
            return style;
        }
        static GUIStyle WeldActionStyle(string left, string right, out float width, out float height)
        {
            var style = new GUIStyle(GUI.skin.button) { wordWrap = true, fixedHeight = 0f, fixedWidth = 0f };
            // Reserve one third of the usable row for flexible space between the buttons.
            float usable = window.width - 2f * Padding - 24f - Mathf.Max(24f, GUI.skin.verticalScrollbar.fixedWidth + 8f) - 16f;
            width = Mathf.Max(1f, usable / 3f);
            height = Mathf.Max(30f, Mathf.Max(style.CalcHeight(new GUIContent(left), width),
                style.CalcHeight(new GUIContent(right), width)));
            return style;
        }

        static void DrawSettings(GUIStyle wrap, GUIStyle warning, HashSet<Part> parts, bool hasCompounds, bool hasSeparators,
            bool hatchError, bool wheelError, bool canFuel, string error, string titleError)
        {
            if (Event.current.type == EventType.Layout)
            {
                bool decision = hasCompounds && !includeWeldCompounds.HasValue;
                if (wheelError && !needWheel) nextExpanded.Add(Section.Special);
                needWheel = wheelError;
                if (decision && !needCompound) nextExpanded.Add(Section.Special);
                if (hatchError && !needHatch) nextExpanded.Add(Section.Crew);
                needCompound = decision;
                needHatch = hatchError;
                expanded.Clear();
                expanded.UnionWith(nextExpanded);
            }
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Expand all")) nextExpanded.UnionWith(Enum.GetValues(typeof(Section)).Cast<Section>());
                if (GUILayout.Button("Collapse all")) nextExpanded.Clear();
            }
            if (Fold(Section.General, "General settings", parts.Count + " included • " + (weldPhysicalParts.Count - parts.Count) + " excluded",
                (error == null ? 0 : 1) + (titleError == null ? 0 : 1)))
            {
                GUILayout.Label(weldSelection.Count + " selected. " + outputStats, wrap);
                GUILayout.Label("New part name (letters, numbers, underscores and dashes only)", wrap);
                error = WeldNameError();
                string inputName = GUILayout.TextField(name, 80, error == null ? GUI.skin.textField : InvalidNameStyle(GUI.skin.textField));
                if (name != inputName) { name = inputName; ++weldRevision; }
                error = WeldNameError();
                GUILayout.Label("Part title (display name in the VAB/SPH)", wrap);
                titleError = MorphedPartExporter.WeldTitleError(weldTitle);
                GUIStyle titleStyle = new GUIStyle(titleError == null ? GUI.skin.textField : InvalidNameStyle(GUI.skin.textField)) { richText = false };
                string newTitle = GUILayout.TextField(weldTitle, titleStyle);
                if (!string.Equals(newTitle, weldTitle, StringComparison.Ordinal))
                {
                    weldTitle = newTitle;
                    ++weldRevision;
                }
                titleError = MorphedPartExporter.WeldTitleError(weldTitle);

                GUILayout.Label("Config source for all selected parts:", wrap);
                if (weldRequiresPatchedConfig)
                    GUILayout.Label(weldReStockInstalled ? "After ModuleManager patches (required: ReStock installed)" : "After ModuleManager patches (required: ReStock model in the weld)", wrap);
                else
                {
                    int configSource = GUILayout.SelectionGrid(weldUseOriginalConfig ? 0 : 1,
                        new[] { "Original config files", "After ModuleManager patches" }, 2);
                    if ((configSource == 0 || configSource == 1) && (configSource == 0) != weldUseOriginalConfig)
                    {
                        weldUseOriginalConfig = configSource == 0;
                        weldIgnoredInstances.Clear();
                        ++weldRevision; confirmWeldWarning = false;
                        // A preview saved under the other source must never be displayed or exported.
                        ClearPreview();
                        failed = false;
                        status = "Config source changed to " + WeldConfigBasis() + ". Preview will be regenerated.";
                        RefreshWeldModuleWarnings();
                    }
                }
                GUILayout.Label("Active config source: " + WeldConfigBasis(), wrap);
                bool subassembly = GUILayout.Toggle(weldAsSubassembly, "Save as subassembly instead of a regular catalog part (experimental)");
                if (subassembly != weldAsSubassembly)
                {
                    weldAsSubassembly = subassembly;
                    ++weldRevision;
                    ClearPreview();
                    confirmWeldWarning = false;
                }
                if (weldAsSubassembly)
                    GUILayout.Label("After exporting, click Insert subassembly (experimental) to save it in the current game's Subassemblies. The underlying PART and model must remain in GameData. Save your craft first. Do not restart before insertion succeeds.", wrap);
                GUILayout.Label("Advanced settings control which comments are kept. Live geometry, resources, mass, cost and crew are combined from the vessel.", wrap);

                if (error != null) GUILayout.Label(error, InvalidNameStyle(wrap));
                if (titleError != null) GUILayout.Label(titleError, InvalidNameStyle(wrap));
            }
            int ignored = weldModules == null ? 0 : weldModules.Parts.Sum(p => p.Modules.Count(m =>
                weldIgnoredModules.Contains(m.Name) || weldIgnoredInstances.Contains(p.Part, m.Name, m.Ordinal)));
            string moduleSummary = removeWeldFunctionality ? "Static snapshot" :
                weldModules != null && weldModules.HasFinal ? weldModules.Rows.Sum(r => r.Final) + " final • " + ignored + " ignored" : "Final counts unavailable";
            if (Fold(Section.Modules, "Functional modules", moduleSummary, weldModuleErrors.Count, weldExperimentalWarningGroups.Count))
            {
                int mode = !removeWeldFunctionality ? 0 : keepWeldIVAAndCrew ? 1 : 2;
                // Only a positive transition can change mode. Clicking the active toggle leaves it checked.
                int chosen = mode;
                if (GUILayout.Toggle(mode == 0, "Retain functional modules") && mode != 0) chosen = 0;
                if (GUILayout.Toggle(mode == 1, "Remove functional modules, leave IVA and crew") && mode != 1) chosen = 1;
                if (GUILayout.Toggle(mode == 2, "Remove functional modules, IVA and crew (static snapshot)") && mode != 2) chosen = 2;
                if (chosen != mode)
                {
                    removeWeldFunctionality = chosen != 0;
                    keepWeldIVAAndCrew = chosen == 1;
                    WeldRemovalOptionsChanged();
                }
                if (!removeWeldFunctionality && Fold(Section.ModuleList, "Module list", moduleSummary)) DrawWeldModules(wrap);
            }
            if ((crewTotal > 0 || interiors.Count > 0 || weldHatches.Count > 0 || omitInterior || focusSection == Section.Crew) &&
                Fold(Section.Crew, "Crew, IVA and hatches", (RemoveWeldIVAAndCrew ? 0 : crewTotal) + " crew • " +
                    (selectedWeldHatch != null && !RemoveWeldIVAAndCrew ? "1 hatch" : "No hatch"), hatchError ? 1 : 0,
                    !RemoveWeldIVAAndCrew && crewTotal > 0 ? (weldHatches.Count == 0 ? 1 : 0) + (omitInterior || interiors.Count == 0 ? 1 : 0) : 0))
            {
                GUILayout.Label("Source crew capacity " + crewTotal + "   •   Final capacity " + (RemoveWeldIVAAndCrew ? 0 : crewTotal), wrap);
                if (RemoveWeldIVAAndCrew) GUILayout.Label("The static snapshot removes crew, IVA and hatches.", wrap);
                else
                {
                    bool omit = GUILayout.Toggle(omitInterior, "Remove IVA (keep crew capacity)");
                    if (omit != omitInterior) { omitInterior = omit; WeldRemovalOptionsChanged(); }
                    if (crewTotal > 0 && weldHatches.Count == 0) GUILayout.Label("Crew will have no accessible hatch.", warning);
                    if (crewTotal > 0 && (omitInterior || interiors.Count == 0)) GUILayout.Label("Crew capacity retained without an IVA.", warning);
                    if (weldFreeIVAInstalled) GUILayout.Label("FreeIVA support is experimental. Review Mod Warnings.", warning);
                    if (!omitInterior && interiors.Count > 0)
                    {
                        if (interiors.Count > 1) GUILayout.Label("Only one IVA can be retained. Check seat compatibility.", warning);
                        int current = interiors.FindIndex(pair => pair.Key == interiorSource);
                        current = current < 0 ? 0 : Math.Min(interiors.Count - 1, current + interiorIndex);
                        int pick = GUILayout.SelectionGrid(current, interiors.Select(pair => pair.Key.partInfo.title + " — " + pair.Value.GetValue("name")).ToArray(), 1);
                        if (pick >= 0 && pick != current)
                        {
                            interiorSource = interiors[pick].Key;
                            interiorIndex = interiors.Take(pick).Count(pair => pair.Key == interiorSource);
                            WeldRemovalOptionsChanged();
                        }
                    }
                    DrawWeldHatches(wrap);
                }
            }
            var inventories = MorphedPartExporter.WeldInventories(parts, weldIgnoredInstances).ToArray();
            if (inventories.Length > 0 || weldIgnoredModules.Contains("ModuleInventoryPart") || focusSection == Section.Inventory)
            {
                bool removed = weldIgnoredModules.Contains("ModuleInventoryPart");
                string largest = MorphedPartExporter.InventorySummary(inventories, false);
                string combined = MorphedPartExporter.InventorySummary(inventories, true);
                if (Fold(Section.Inventory, "Inventory", removeWeldFunctionality || removed ? "Removed" : sumWeldInventories ? combined : largest))
                {
                    if (removeWeldFunctionality) GUILayout.Label("Static snapshots omit inventory functionality.", wrap);
                    else
                    {
                        int mode = removed ? 2 : sumWeldInventories ? 1 : 0;
                        int choice = GUILayout.SelectionGrid(mode, new[] { "Use largest single inventory — " + largest,
                            "Merge welded cargo volumes — " + combined, "Remove inventory functionality" }, 1);
                        if (choice != mode)
                        {
                            if (choice == 2) weldIgnoredModules.Add("ModuleInventoryPart");
                            else weldIgnoredModules.Remove("ModuleInventoryPart");
                            sumWeldInventories = choice == 1;
                            WeldModuleIgnoreChanged();
                        }
                        GUILayout.Label("The exported inventory starts empty. Stored items are not copied.", wrap);
                    }
                }
            }
            if ((solarRows.Count > 0 || focusSection == Section.Solar) && Fold(Section.Solar, "Solar panels", Math.Max(0, solarRows.Count - 1) + " panels", 0, solarWarnings))
            {
                bool hasAnimatedSolar = EditorLogic.fetch != null && EditorLogic.fetch.ship != null &&
                    EditorLogic.fetch.ship.parts.Any(MorphedPartExporter.HasAnimatedWeldSolar);
                if (hasAnimatedSolar)
                {
                    bool freeze = GUILayout.Toggle(freezeWeldSolar, "Treat animated solar panels as static (no tracking or deployment)");
                    GUILayout.Label("Fully extend the panels in the editor before welding. The current extended geometry and power generation are retained.", wrap);
                    if (freeze != freezeWeldSolar)
                    {
                        freezeWeldSolar = freeze;
                        ++weldRevision;
                        ClearPreview();
                        confirmWeldWarning = false;
                        RefreshWeldCache();
                    }
                }

                foreach (string line in solarRows) GUILayout.Label(line, wrap);
            }
            if ((specialRows.Count > 0 || hasCompounds || hasSeparators || includeWeldSeparators || focusSection == Section.Special) &&
                Fold(Section.Special, "Special parts and static geometry", specialRows.Count + " affected • " +
                    (weldSelection.Count - parts.Count) + " excluded", (needCompound ? 1 : 0) + (wheelError ? 1 : 0)))
            {
                if (hasCompounds)
                {
                    GUILayout.Label("Compound parts (struts and fuel lines, including External Fuel Duct)", wrap);
                    bool? choice = includeWeldCompounds;
                    bool showChosen = GUILayout.Toggle(includeWeldCompounds == true, "Include them for show");
                    bool removeChosen = GUILayout.Toggle(includeWeldCompounds == false, "Remove them from the weld");
                    if (includeWeldCompounds != true && showChosen) choice = true;
                    if (includeWeldCompounds != false && removeChosen) choice = false;
                    if (choice != includeWeldCompounds)
                    {
                        includeWeldCompounds = choice;
                        ++weldRevision;
                        confirmWeldWarning = false;
                        UpdateWeldSelection(new HashSet<Part>(weldSelection));
                    }
                    GUILayout.Label("Visual-only inclusion freezes the live mesh; no strut joint or fuel transfer is retained. Removal also omits mass and cost.", wrap);
                }
                // Shared static inclusion choice: separators and wheel-module removal.
                {
                    bool keep = GUILayout.Toggle(includeWeldSeparators, "Include engine plates, decouplers, seperators, wheels and landing gear without functionality");
                    if (keep != includeWeldSeparators)
                    {
                        includeWeldSeparators = keep;
                        ++weldRevision;
                        ClearPreview();
                        confirmWeldWarning = false;
                        UpdateWeldSelection(new HashSet<Part>(weldSelection));
                    }
                    if (hasSeparators)
                        GUILayout.Label("When unchecked, engine plates, decouplers, separators and branches disconnected from the reference part are excluded. Including retains geometry, solid colliders and attachment nodes, but no separation, jettison or dynamic node switching.", wrap);
                    if (weldSelection.Any(p => MorphedPartExporter.HasWeldWheel(p, WeldExclusions)))
                        GUILayout.Label("Wheels and landing gear are static when included; extend landing legs before welding. No wheel or landing gear functionality is retained. When unchecked, functional wheel welding is blocked unless all functional modules are removed.", wrap);
                }

                foreach (string line in specialRows) GUILayout.Label(line, wrap);
            }
            if (Fold(Section.Fuel, "Fuel Switch Configurator", fuelSummary, 0, weldFuelBlocks != null && weldModulesError != null ? 1 : 0))
            {
                if (removeWeldFunctionality) GUILayout.Label("Fuel switching requires a functional weld.", warning);
                else if (savedConfig != null) GUILayout.Label("Reset manual preview edits before opening the configurator.", warning);
                else if (!canFuel) GUILayout.Label("Resolve selection and validation errors before editing fuel.", warning);
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(24f);
                    const string openLabel = "Open Fuel Switch Configurator", refreshLabel = "Refresh current configuration";
                    float actionWidth, actionHeight;
                    var actionStyle = WeldActionStyle(openLabel, refreshLabel, out actionWidth, out actionHeight);
                    bool enabled = GUI.enabled;
                    GUI.enabled = enabled && canFuel && savedConfig == null;
                    if (GUILayout.Button(openLabel, actionStyle, GUILayout.Width(actionWidth), GUILayout.Height(actionHeight))) OpenWeldFuelConfig();
                    GUI.enabled = enabled;
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(refreshLabel, actionStyle, GUILayout.Width(actionWidth), GUILayout.Height(actionHeight))) weldModulesDirty = true;
                }
                if (weldModulesError != null) GUILayout.Label(weldModulesError, warning);
                GUILayout.Label(weldModulesError == null ? "Current fuel configuration" : "Configuration unavailable or out of date", wrap);
                using (new GUILayout.VerticalScope(GUI.skin.box, GUILayout.ExpandWidth(true)))
                    GUILayout.Label(fuelContents ?? "No configuration available.", wrap);
                if (weldFuelBlocks != null && GUILayout.Button("Remove saved welded fuel config"))
                {
                    weldFuelBlocks = weldFuelSnapshot = weldFuelBasis = weldFuelDisplay = null;
                    WeldModuleIgnoreChanged();
                    ClearPreview();
                }
            }
            if (Fold(Section.Advanced, "Advanced settings", reportComments && reportSources && reportWarnings &&
                !logDetails && !logRcs && !logAnimations && !logSolar && !logColliders ? "Defaults" : "Custom"))
            {
                GUILayout.Label("Export report • " + WeldConfigBasis(), wrap);
                bool comments = GUILayout.Toggle(reportComments, "Preserve original configuration comments");
                bool warnings = GUILayout.Toggle(reportWarnings, "Include welding warnings as comments");
                bool sources = GUILayout.Toggle(reportSources, "Include source part information");
                bool rcs = GUILayout.Toggle(logRcs, "Enable RCS diagnostic logging on export and in flight");
                if (comments != reportComments || warnings != reportWarnings || sources != reportSources || rcs != logRcs)
                {
                    reportComments = comments; reportWarnings = warnings; reportSources = sources; logRcs = rcs;
                    WeldModuleIgnoreChanged();
                }
                logDetails = GUILayout.Toggle(logDetails, "Detailed welding logging");
                logAnimations = GUILayout.Toggle(logAnimations, "Animation diagnostic logging");
                logSolar = GUILayout.Toggle(logSolar, "Solar panel diagnostic logging");
                logColliders = GUILayout.Toggle(logColliders, "Collider diagnostic logging");
                if (weldRequiresPatchedConfig) GUILayout.Label("ReStock requires the loaded configuration.", wrap);
                if (!string.IsNullOrEmpty(weldExperimentalModuleWarnings)) GUILayout.Label(weldExperimentalModuleWarnings, warning);
                if (!string.IsNullOrEmpty(weldModuleWarnings)) GUILayout.Label(weldModuleWarnings, wrap);
                if (!reportWarnings) GUILayout.Label("Enable the warning report to inspect binding details.", wrap);
                GUILayout.Label("Transform, animation and effect bindings", wrap);
                GUILayout.Label(string.IsNullOrEmpty(geometryNotes) ? "No binding changes available." : geometryNotes, wrap);
                GUILayout.Label("Collider checks run during model export. Static wheels and legs lose suspension. Extend legs before welding.", wrap);
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(24f);
                    const string advancedLabel = "Reset advanced settings", allLabel = "Reset all weld settings";
                    float actionWidth, actionHeight;
                    var actionStyle = WeldActionStyle(advancedLabel, allLabel, out actionWidth, out actionHeight);
                    if (GUILayout.Button(advancedLabel, actionStyle, GUILayout.Width(actionWidth), GUILayout.Height(actionHeight)))
                    {
                        ResetAdvanced();
                        WeldModuleIgnoreChanged();
                    }
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(allLabel, actionStyle, GUILayout.Width(actionWidth), GUILayout.Height(actionHeight))) resetConfirm = true;
                }
                if (resetConfirm)
                {
                    GUILayout.Label("Discard module choices, fuel setup and preview edits? Name, title and eligible selections are retained.", warning);
                    if (GUILayout.Button("Confirm reset")) resetPending = true;
                    if (GUILayout.Button("Cancel reset")) resetConfirm = false;
                }
            }
        }

        const float WeldStatusHeight = 26f;

        // A grouped issue is displayed once per reason, even if several parts share it.
        static int WeldReasonCount(IEnumerable<string> groups)
        {
            return groups.Sum(key => key.Count(c => c == '\n'));
        }

        static void DrawWeldStatus(int included, int errors, int warnings, bool needsConfirmation)
        {
            if (Event.current.type != EventType.Repaint) return;
            bool current = !weldModulesDirty && weldModules != null && weldModulesRevision == weldRevision;
            string modules = current && weldModules.HasFinal ? weldModules.Rows.Sum(r => r.Final).ToString() : "—";
            string state = !current ? "Updating…" : errors > 0 ? "Review Errors" :
                !weldModules.HasFinal ? "Review Settings" : needsConfirmation ? "Confirm Warning" : "Ready to Weld";
            var items = new[] { new GUIContent(included + "/" + weldPhysicalParts.Count + " Parts"),
                new GUIContent(modules + " Modules"), new GUIContent(errors + (errors == 1 ? " Error" : " Errors")),
                new GUIContent(warnings + (warnings == 1 ? " Warning" : " Warnings")), new GUIContent(state) };
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = false,
                fixedWidth = 0f, fixedHeight = 0f, padding = new RectOffset(), fontSize = 13 };
            var bar = new Rect(Padding, window.height - WeldStatusHeight - 2f, window.width - 2f * Padding - WeldResizeGrip, WeldStatusHeight);
            var divider = new GUIContent("|");
            float width;
            const float marker = 14f;
            do
            {
                width = items.Sum(item => style.CalcSize(item).x) + 2f * marker + 4f * style.CalcSize(divider).x;
                if (width + 24f <= bar.width || style.fontSize <= 10) break;
                --style.fontSize;
            } while (true);
            float gap = Mathf.Clamp((bar.width - width) / 8f, 0f, 12f);
            float x = bar.x + Mathf.Max(0f, (bar.width - width - 8f * gap) / 2f);
            Color old = GUI.color;
            try
            {
                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(bar, Texture2D.whiteTexture);
                GUI.color = Color.white;
                style.normal.textColor = Color.white;
                for (int i = 0; i < items.Length; ++i)
                {
                    if (i > 0)
                    {
                        float separator = style.CalcSize(divider).x;
                        style.Draw(new Rect(x + gap, bar.y, separator, bar.height), divider, false, false, false, false);
                        x += separator + 2f * gap;
                    }
                    if (i == 2 || i == 3)
                    {
                        // IMGUI skins often lack emoji glyphs. Paint the two dots directly.
                        GUI.color = i == 2 ? new Color(1f, .22f, .22f) : new Color(1f, .58f, .1f);
                        float top = Mathf.Round(bar.center.y) - 5f;
                        for (int row = 0; row < 10; ++row)
                        {
                            float dy = row - 4.5f;
                            float half = Mathf.Round(Mathf.Sqrt(25f - dy * dy));
                            GUI.DrawTexture(new Rect(Mathf.Round(x) + 5f - half, top + row, half * 2f, 1f), Texture2D.whiteTexture);
                        }
                        GUI.color = Color.white;
                        x += marker;
                    }
                    float itemWidth = style.CalcSize(items[i]).x;
                    style.Draw(new Rect(x, bar.y, itemWidth, bar.height), items[i], false, false, false, false);
                    x += itemWidth;
                }
            }
            finally { GUI.color = old; }
        }

        static void DrawWeld(int id)
        {
            if (Event.current.type == EventType.Layout && resetPending) ResetSettings();
            DrawWeldResizeGrip();
            // Defer changes to Layout to keep IMGUI control IDs and scroll views stable.
            if (Event.current.type == EventType.Layout && requestedWeldTab.HasValue)
            {
                if (requestedWeldTab.Value == WeldTab.Instructions) weldReturnTab = weldTab;
                weldTab = requestedWeldTab.Value;
                if (weldTab != WeldTab.PartSelection)
                {
                    RestoreWeldHighlights();
                    weldDisplayRevision = -1;
                }
                requestedWeldTab = null;
                if (weldTab == WeldTab.Settings) weldModulesDirty = true;
                else focusSection = null;
                if (weldTab == WeldTab.Weld) weldModulesDirty = true;
                if (weldTab == WeldTab.Instructions) weldInstructionLines = null;
            }
            if (Event.current.type == EventType.Layout && requestedAdvancedWeldWarnings.HasValue)
            {
                showAdvancedWeldWarnings = requestedAdvancedWeldWarnings.Value;
                requestedAdvancedWeldWarnings = null;
            }
            if (showWeldHelpButton && WindowCloseButton.DrawHelp())
                requestedWeldTab = weldTab == WeldTab.Instructions ? weldReturnTab : WeldTab.Instructions;
            // Help has its own scroll position outside the tab grid.
            string[] tabLabels = weldVisibleTabLabels;
            int tabIndex = Array.IndexOf(weldVisibleTabs, weldTab);
            int tabColumns = window.width < 100f * tabLabels.Length ? 4 : tabLabels.Length;
            int tabRows = (tabLabels.Length + tabColumns - 1) / tabColumns;
            float tabsHeight = tabRows == 1 ? 42f : 36f * tabRows;
            GUIStyle tabStyle = new GUIStyle(GUI.skin.button) { wordWrap = true, fixedWidth = 0f, fixedHeight = 0f };
            int tab = GUI.SelectionGrid(new Rect(Padding, TitleHeight, window.width - 2f * Padding, tabsHeight),
                tabIndex, tabLabels, tabColumns, tabStyle);
            if (tab >= 0 && tab < weldVisibleTabs.Length && weldVisibleTabs[tab] != weldTab)
                requestedWeldTab = weldVisibleTabs[tab];
            Rect body = new Rect(Padding, TitleHeight + tabsHeight + 4f, window.width - 2f * Padding,
                Mathf.Max(1f, window.height - TitleHeight - tabsHeight - 4f - FooterHeight - WeldStatusHeight));
            GUILayout.BeginArea(body);
            weldTabScroll[(int)weldTab] = GUILayout.BeginScrollView(weldTabScroll[(int)weldTab], GUILayout.ExpandHeight(true));
            GUIStyle wrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
            GUIStyle warning = new GUIStyle(wrap) { fontStyle = FontStyle.Bold };
            warning.normal.textColor = Color.yellow;
            var redParts = new HashSet<Part>();
            var yellowParts = new HashSet<Part>();
            string error = WeldNameError();
            string titleError = MorphedPartExporter.WeldTitleError(weldTitle);
            if (weldTab == WeldTab.ModWarnings) DrawWeldModWarnings(wrap, warning);
            if (weldTab == WeldTab.Instructions) DrawWeldInstructions(wrap);
            if (weldTab == WeldTab.PartSelection) DrawPartSelection(wrap);
            bool hasCompounds = weldSelection.Any(MorphedPartExporter.HasWeldCompound);
            bool hasSeparators = weldSelection.Any(MorphedPartExporter.HasWeldSeparator);
            // Calculate validity independently of the current tab. Options can change
            // the effective selection without changing the checked rows.
            var effectiveSelection = EffectiveWeldSelection();
            // Share one revision-based audit between the status bar, settings and final review.
            if (Event.current.type == EventType.Layout && (weldModulesDirty || weldModules == null || weldModulesRevision != weldRevision))
            {
                ReadSettingsSources(effectiveSelection);
                RefreshWeldModules();
            }
            bool compoundError = (hasCompounds && !includeWeldCompounds.HasValue) || effectiveSelection.Count < 2;
            if (weldTab == WeldTab.PartSelection)
            {
                GUILayout.Label("Parts to weld after options: " + effectiveSelection.Count, wrap);
                GUILayout.Space(8f);
                GUILayout.Label("Excluded parts (" + weldExcludedRows.Count + ")", wrap);
                foreach (string row in weldExcludedRows) GUILayout.Label(row, wrap);
            }
            if (weldTab == WeldTab.Weld)
            {
                GUILayout.Label(weldTitle + " (" + name + ")", wrap);
                if (GUILayout.Button("Manage welded parts...")) WeldedPartsWindow.Open();
                GUILayout.Label("Output: GameData/" + MorphedPartExporter.WeldExportDirectory + "/" + (error == null ? name : "<part-name>"), wrap);
            }
            string controlSurfaceError = MorphedPartExporter.WeldControlSurfaceSelectionError(effectiveSelection, WeldExclusions);
            string solarPoseError = freezeWeldSolar ? effectiveSelection.Select(p => MorphedPartExporter.FrozenSolarError(p, WeldExclusions)).FirstOrDefault(e => e != null) : null;
            bool hatchError = !RemoveWeldIVAAndCrew && weldHatches.Count != 0 && !StaticMuWriter.CanExportWeldHatch(selectedWeldHatch);
            bool parachuteError = !removeWeldFunctionality && effectiveSelection.Any(p => MorphedPartExporter.HasWeldParachute(p, WeldExclusions));
            bool wheelError = !removeWeldFunctionality && !includeWeldSeparators && effectiveSelection.Any(p => MorphedPartExporter.HasWeldWheel(p, WeldExclusions));
            bool deployableError = !removeWeldFunctionality && effectiveSelection.Any(p => MorphedPartExporter.HasWeldDeployable(p, freezeWeldSolar, WeldExclusions));
            bool hasFunctionality = weldUseOriginalConfig || weldFeatures != MorphedPartExporter.WeldFeatures.None || !string.IsNullOrEmpty(weldModuleWarnings) || !string.IsNullOrEmpty(weldExperimentalModuleWarnings);
            int errors = (error != null ? 1 : 0) + (titleError != null ? 1 : 0) +
                (effectiveSelection.Count < 2 ? 1 : 0) + (hasCompounds && !includeWeldCompounds.HasValue ? 1 : 0) +
                (hatchError ? 1 : 0) + (weldEngineError != null ? 1 : 0) + (controlSurfaceError != null ? 1 : 0) +
                (solarPoseError != null ? 1 : 0) + (parachuteError ? 1 : 0) + (wheelError ? 1 : 0) +
                (deployableError ? 1 : 0) + WeldReasonCount(weldRedWarningGroups.Keys);
            bool showAuditError = errors == 0 && !string.IsNullOrEmpty(weldModulesError) && (!failed || status != weldModulesError);
            if (showAuditError) ++errors;
            if (failed && !string.IsNullOrEmpty(status)) ++errors;
            int warnings = (weldUseOriginalConfig ? 1 : 0) + (hasCompounds ? 1 : 0) + (hasSeparators ? 1 : 0) +
                (!includeWeldSeparators && MorphedPartExporter.HasWeldSeparator(weldAnchor) ? 1 : 0) +
                (hasCompounds && includeWeldCompounds == false && !effectiveSelection.Contains(weldAnchor) ? 1 : 0) +
                weldYellowWarningGroups.Count + WeldReasonCount(weldExperimentalWarningGroups.Keys);
            if (weldTab == WeldTab.Settings)
                DrawSettings(wrap, warning, effectiveSelection, hasCompounds, hasSeparators, hatchError, wheelError,
                    !removeWeldFunctionality && error == null && titleError == null && !compoundError && !hatchError &&
                    !parachuteError && !deployableError && !wheelError && solarPoseError == null && controlSurfaceError == null && weldEngineError == null,
                    error, titleError);
            if (weldTab == WeldTab.Warnings)
            {
                bool advanced = GUILayout.Toggle(showAdvancedWeldWarnings, "Advanced");
                if (advanced != showAdvancedWeldWarnings) requestedAdvancedWeldWarnings = advanced;
                var deferredToggles = new List<Action>();
                if (weldUseOriginalConfig && showAdvancedWeldWarnings)
                    using (new GUILayout.VerticalScope(GUI.skin.box, GUILayout.ExpandWidth(true)))
                        GUILayout.Label(MorphedPartExporter.WeldOriginalMeshWarning + " Original configs may contain different modules or conditional nodes. Review the preview carefully; a missing literal PART blocks export in this mode. ModuleManager will still process the new part on restart.", warning, GUILayout.ExpandWidth(true));
                if (hasCompounds)
                    DrawWeldWarning("yellow:compound", MorphedPartExporter.WeldCompoundChoiceWarning, warning,
                        weldSelection.Where(MorphedPartExporter.HasWeldCompound), yellowParts, deferredToggles: deferredToggles, showNonToggleable: showAdvancedWeldWarnings);
                if (hasSeparators)
                    DrawWeldWarning("yellow:separator", includeWeldSeparators ? MorphedPartExporter.WeldSeparatorChoiceWarning : "Engine plates, decouplers, separators and disconnected branches will be excluded. Enable inclusion in Weld Settings to retain them without functionality.", warning,
                        weldSelection.Where(MorphedPartExporter.HasWeldSeparator), yellowParts, deferredToggles: deferredToggles, showNonToggleable: showAdvancedWeldWarnings);
                if (!includeWeldSeparators && MorphedPartExporter.HasWeldSeparator(weldAnchor))
                    DrawWeldWarning("yellow:separator-reference", "Reopen welding with a different reference part to remove this reference.", warning, showNonToggleable: showAdvancedWeldWarnings);
                if (hasCompounds && includeWeldCompounds == false && !effectiveSelection.Contains(weldAnchor))
                    DrawWeldWarning("yellow:compound-reference", "The reference is a compound part. Reopen welding with a non-compound reference to remove it.", warning, showNonToggleable: showAdvancedWeldWarnings);
                if (weldFeatures != MorphedPartExporter.WeldFeatures.None)
                {
                    // Each feature has its own actual affected parts, not the union of all yellow warnings.
                    foreach (var feature in weldYellowWarningGroups.OrderBy(pair => (int)pair.Key))
                        DrawWeldWarning("yellow:feature:" + feature.Key, WarningPanelText(MorphedPartExporter.WeldWarning(feature.Key, removeWeldFunctionality, weldUnmappedModules, keepWeldIVAAndCrew)),
                            warning, feature.Value, yellowParts,
                            allowDeselection: RemoveWeldIVAAndCrew || feature.Key != MorphedPartExporter.WeldFeatures.Crew, deferredToggles: deferredToggles, showNonToggleable: showAdvancedWeldWarnings);
                }
                foreach (var group in weldExperimentalWarningGroups)
                {
                    int newline = group.Key.IndexOf('\n');
                    string heading = group.Key.Substring(0, newline);
                    string count = group.Value.Count > 1 ? " (" + group.Value.Count + " parts)" : "";
                    foreach (string reason in group.Key.Substring(newline + 1).Split('\n'))
                        DrawWeldWarning("yellow:module:" + group.Key + "\nreason:" + reason, heading + count + "\n" + WarningPanelText(reason),
                            warning, group.Value, yellowParts, deferredToggles: deferredToggles, showNonToggleable: showAdvancedWeldWarnings);
                }
                foreach (Action drawToggle in deferredToggles) drawToggle();
                if (deferredToggles.Count != 0)
                    DrawWarningDeselection("Deselect toggled parts with yellow warnings", yellowParts, wrap);
                else if (!showAdvancedWeldWarnings)
                    GUILayout.Label("No selectable yellow warnings. Enable Advanced to show informational warnings.", wrap);
                else if (!weldUseOriginalConfig && weldYellowWarningGroups.Count == 0 && weldExperimentalWarningGroups.Count == 0 && !hasCompounds && !hasSeparators)
                    GUILayout.Label("No yellow warnings.", wrap);
            }
            if (weldTab == WeldTab.Errors)
            {
                var deferredToggles = new List<Action>();
                GUILayout.Label("Parts listed here cannot be welded due to the specified errors.", wrap);
                DrawWeldWarning("red:name", error, InvalidNameStyle(wrap));
                DrawWeldWarning("red:title", titleError, InvalidNameStyle(wrap));
                if (effectiveSelection.Count < 2)
                    DrawWeldWarning("red:selection", "Select at least two connected parts after exclusions. Check Part Selection and Weld Settings.", InvalidNameStyle(wrap));
                if (hasCompounds && !includeWeldCompounds.HasValue)
                    DrawWeldWarning("red:compound-choice", "Choose whether to include or remove compound parts in Weld Settings.", InvalidNameStyle(wrap));
                if (hatchError)
                    DrawWeldWarning("red:hatch", referenceWeldHatch != null ? "Cannot retain reference hatch: " + StaticMuWriter.WeldHatchLabel(referenceWeldHatch, weldCandidates) : "Select an exportable hatch in Weld Settings before previewing or exporting.", InvalidNameStyle(wrap));
                if (weldEngineError != null) DrawWeldWarning("red:engine", weldEngineError, InvalidNameStyle(wrap),
                    EffectiveWeldSelection().Where(p => weldIncompatibleEngines.Contains(p)), redParts, deferredToggles: deferredToggles);
                if (controlSurfaceError != null) DrawWeldWarning("red:control-surface", controlSurfaceError, InvalidNameStyle(wrap),
                    effectiveSelection.Where(p => MorphedPartExporter.CountWeldControlSurfaces(p, WeldExclusions) != 0), redParts, deferredToggles: deferredToggles);
                if (solarPoseError != null) DrawWeldWarning("red:solar-pose", solarPoseError, InvalidNameStyle(wrap),
                    effectiveSelection.Where(p => MorphedPartExporter.FrozenSolarError(p, WeldExclusions) != null), redParts, deferredToggles: deferredToggles);
                if (parachuteError)
                {
                    var chuteErrorStyle = new GUIStyle(wrap) { fontStyle = FontStyle.Bold };
                    chuteErrorStyle.normal.textColor = Color.red;
                    DrawWeldWarning("red:parachute", MorphedPartExporter.WeldParachuteError, chuteErrorStyle,
                        effectiveSelection.Where(p => MorphedPartExporter.HasWeldParachute(p, WeldExclusions)), redParts, deferredToggles: deferredToggles);
                }
                if (wheelError)
                    DrawWeldWarning("red:wheel", MorphedPartExporter.WeldWheelError, InvalidNameStyle(wrap),
                        effectiveSelection.Where(p => MorphedPartExporter.HasWeldWheel(p, WeldExclusions)), redParts, deferredToggles: deferredToggles);
                if (deployableError)
                {
                    var deployableErrorStyle = new GUIStyle(wrap) { fontStyle = FontStyle.Bold };
                    deployableErrorStyle.normal.textColor = Color.red;
                    DrawWeldWarning("red:deployable", MorphedPartExporter.WeldDeployableError, deployableErrorStyle,
                        effectiveSelection.Where(p => MorphedPartExporter.HasWeldDeployable(p, freezeWeldSolar, WeldExclusions)), redParts, deferredToggles: deferredToggles);
                }
                foreach (var group in weldRedWarningGroups)
                {
                    int newline = group.Key.IndexOf('\n');
                    string heading = group.Key.Substring(0, newline);
                    string count = group.Value.Count > 1 ? " (" + group.Value.Count + " parts)" : "";
                    // One toggle per warning reason, with the original grouped part heading.
                    foreach (string reason in group.Key.Substring(newline + 1).Split('\n'))
                        DrawWeldWarning("red:module:" + group.Key + "\nreason:" + reason, heading + count + "\n" + WarningPanelText(reason),
                            InvalidNameStyle(wrap), group.Value, redParts, deferredToggles: deferredToggles);
                }
                if (showAuditError) DrawWeldWarning("red:audit", weldModulesError, InvalidNameStyle(wrap));
                if (failed && !string.IsNullOrEmpty(status)) DrawWeldWarning("red:status", status, InvalidNameStyle(wrap));
                foreach (Action drawToggle in deferredToggles) drawToggle();
                if (weldRedWarningGroups.Count != 0 || parachuteError || deployableError || wheelError || solarPoseError != null || controlSurfaceError != null || weldEngineError != null || hatchError || error != null || titleError != null || compoundError || failed || showAuditError)
                    DrawWarningDeselection("Deselect toggled parts with red warnings", redParts, wrap);
                else GUILayout.Label("No red warnings or errors.", wrap);
            }
            if (weldTab == WeldTab.Weld)
            {
                GUILayout.Label(outputStats, wrap);
                GUILayout.Label("Fuel setup — " + fuelSummary, wrap);
                if (weldModulesError != null) GUILayout.Label(weldModulesError, warning);
                GUILayout.Label("Parts to weld: " + effectiveSelection.Count + " (minimum 2).", wrap);
                GUILayout.Label("Geometry, mass, cost and resources are combined. Numeric config properties use the lowest value; the title comes from the title field and the description from the reference part. The original vessel is unchanged.", wrap);
                if (hasFunctionality)
                    GUILayout.Label("Review the Warnings and Errors tabs before acknowledging the weld warning. Retained functionality is experimental and may not work.", wrap);
                if (compoundError || hatchError || error != null || titleError != null || weldEngineError != null || parachuteError || deployableError || wheelError || solarPoseError != null || controlSurfaceError != null)
                    GUILayout.Label("Preview and export are unavailable. Review Part Selection, Weld Settings and Errors.", wrap);
                bool warningEnabled = GUI.enabled;
                GUI.enabled = warningEnabled && hasFunctionality;
                confirmWeldWarning = GUILayout.Toggle(hasFunctionality && confirmWeldWarning, "I understand the weld warning");
                GUI.enabled = warningEnabled;
                if (savedConfig != null) GUILayout.Label("Saved config edits will be used. If selection or values change, review the preview again.", wrap);
            }
            // The Mod Warnings tab already explains the installed ReStock config requirement.
            if (!string.IsNullOrEmpty(status) && !failed &&
                (weldTab != WeldTab.ModWarnings || status != WeldReStockInstalledStatus))
                GUILayout.Label(status, wrap);
            if (failed && weldTab != WeldTab.Errors) GUILayout.Label("See Errors for the last operation error.", wrap);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            DrawWeldStatus(effectiveSelection.Count, errors, warnings, hasFunctionality && !confirmWeldWarning);
            float y = window.height - FooterHeight - WeldStatusHeight + 5f, h = FooterHeight - 12f;
            float w = Mathf.Max(1f, (window.width - 4f * Padding - WeldResizeGrip) / 3f);
            bool enabled = GUI.enabled;
            if (weldTab == WeldTab.Weld)
            {
                try
                {
                    GUI.enabled = enabled && error == null && weldSelection.Count >= 2 && weldEngineError == null && !compoundError && !parachuteError && !deployableError && !wheelError && solarPoseError == null && controlSurfaceError == null && !hatchError && titleError == null && (!hasFunctionality || confirmWeldWarning);
                    if (GUI.Button(new Rect(Padding, y, w, h), "Preview config")) OpenPreview();
                    if (GUI.Button(new Rect(2f * Padding + w, y, w, h), "Export welded part"))
                    {
                        try
                        {
                            RefreshWeldCache();
                            ValidateWeldWarning();
                            if (savedConfig != null && savedWeldRevision != weldRevision)
                                throw new InvalidOperationException("Weld selection or settings changed. Reopen Preview config, reset to generated and review your edits.");
                            weldOmissions = CollectWeldOmissions();
                            if (weldOmissions.Count == 0)
                                FinishWeldExport();
                            else
                            {
                                weldConfirmationRevision = weldRevision;
                                weldConfirmationScroll = Vector2.zero;
                                requestedWeldConfirmation = true;
                            }
                        }
                        catch (Exception ex) { failed = true; status = ex.Message; ScaleDebug.RestoreWarning("Part weld failed: " + ex); }
                        if (failed) requestedWeldTab = WeldTab.Errors;
                    }
                }
                finally { GUI.enabled = enabled; }
            }
            float closeWidth = weldTab == WeldTab.Weld ? w : Mathf.Min(160f, window.width - 2f * Padding - WeldResizeGrip);
            if (GUI.Button(new Rect(window.width - Padding - WeldResizeGrip - closeWidth, y, closeWidth, h), "Close") | WindowCloseButton.Draw(window))
            { owner = null; ClearPreview(); ClearWeldCache(); }
            // Draw last so buttons, fields, scrollbars and the resize grip take priority.
            GUI.DragWindow();
        }

        static void DrawWeldConfirmation(int id)
        {
            var wrap = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
            GUILayout.BeginArea(new Rect(Padding, TitleHeight, window.width - 2f * Padding,
                Mathf.Max(1f, window.height - TitleHeight - FooterHeight)));
            GUILayout.Label("Parts to weld: " + EffectiveWeldSelection().Count + "    Excluded parts: " + weldOmissions.Count, wrap);
            GUILayout.Label("The following parts will not be included in the exported part. The original vessel is unchanged.", wrap);
            weldConfirmationScroll = GUILayout.BeginScrollView(weldConfirmationScroll, GUILayout.ExpandHeight(true));
            if (weldOmissions.Count == 0) GUILayout.Label("No excluded parts.", wrap);
            foreach (string line in weldOmissions.Values) GUILayout.Label(line, wrap);
            GUILayout.EndScrollView();
            GUILayout.Label("Continue with welding?", wrap);
            GUILayout.EndArea();
            float y = window.height - FooterHeight + 5f, h = FooterHeight - 12f;
            float w = Mathf.Max(1f, (window.width - 3f * Padding) / 2f);
            if (GUI.Button(new Rect(Padding, y, w, h), "Continue welding"))
            {
                try
                {
                    RefreshWeldCache();
                    ValidateWeldWarning();
                    var current = CollectWeldOmissions();
                    if (weldConfirmationRevision != weldRevision || current.Count != weldOmissions.Count ||
                        current.Any(pair => !weldOmissions.TryGetValue(pair.Key, out string previous) || previous != pair.Value))
                        throw new InvalidOperationException("The vessel or exclusions changed. Review the selection and confirm again.");
                    if (savedConfig != null && savedWeldRevision != weldRevision)
                        throw new InvalidOperationException("Weld selection or settings changed. Review your config edits again.");
                    FinishWeldExport();
                }
                catch (Exception ex) { failed = true; status = ex.Message; ScaleDebug.RestoreWarning("Part weld failed: " + ex); }
                requestedWeldConfirmation = false;
                if (failed) requestedWeldTab = WeldTab.Errors;
            }
            if (GUI.Button(new Rect(2f * Padding + w, y, w, h), "Cancel") | WindowCloseButton.Draw(window))
                requestedWeldConfirmation = false;
            GUI.DragWindow(new Rect(0f, 0f, window.width, TitleHeight));
        }

        static void CancelWeldResize()
        {
            if (weldResizeControl != 0 && GUIUtility.hotControl == weldResizeControl)
                GUIUtility.hotControl = 0;
            weldResizeControl = 0;
            weldResizePending = false;
        }
        static void DrawWeldResizeGrip()
        {
            Rect grip = new Rect(window.width - WeldResizeGrip - 3f, window.height - WeldResizeGrip - 3f,
                WeldResizeGrip, WeldResizeGrip);
            int control = GUIUtility.GetControlID(FocusType.Passive, grip);
            Event e = Event.current;
            switch (e.GetTypeForControl(control))
            {
                case EventType.MouseDown:
                    if (e.button == 0 && grip.Contains(e.mousePosition))
                    {
                        weldResizeControl = control;
                        GUIUtility.hotControl = control;
                        weldResizeMouse = e.mousePosition;
                        weldResizeStart = new Vector2(window.width, window.height);
                        e.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (weldResizeControl == control && GUIUtility.hotControl == control)
                    {
                        weldResizeRequested = weldResizeStart + e.mousePosition - weldResizeMouse;
                        weldResizePending = true;
                        e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    if (weldResizeControl == control && e.button == 0)
                    {
                        CancelWeldResize();
                        e.Use();
                    }
                    break;
                case EventType.Layout:
                    if (weldResizeControl != 0 && !Input.GetMouseButton(0)) CancelWeldResize();
                    break;
            }
            GUI.Box(grip, new GUIContent("///", "Drag to resize welding window"), GUI.skin.box);
        }
        static void ApplyWeldResize()
        {
            if (!weldResizePending) return;
            weldResizePending = false;
            // Limit growth to available space so the top-left corner remains fixed.
            float maxWidth = Mathf.Max(1f, Screen.width - ScreenMargin - window.x);
            float maxHeight = Mathf.Max(1f, Screen.height - ScreenMargin - window.y);
            weldWindowSize.x = Mathf.Clamp(weldResizeRequested.x, Mathf.Min(WeldMinWidth, maxWidth), maxWidth);
            weldWindowSize.y = Mathf.Clamp(weldResizeRequested.y, Mathf.Min(WeldMinHeight, maxHeight), maxHeight);
        }
        // Keep the entire dialog on-screen, not just a draggable title corner.
        static void FitWindowToScreen()
        {
            bool weldSize = welding && !weldCompleted;
            window.width = Mathf.Min(weldSize ? weldWindowSize.x : PreferredWidth, Mathf.Max(1f, Screen.width - 2f * ScreenMargin));
            window.height = Mathf.Min(weldSize ? weldWindowSize.y : PreferredHeight, Mathf.Max(1f, Screen.height - 2f * ScreenMargin));
            window.x = Mathf.Clamp(window.x, ScreenMargin, Mathf.Max(ScreenMargin, Screen.width - ScreenMargin - window.width));
            window.y = Mathf.Clamp(window.y, ScreenMargin, Mathf.Max(ScreenMargin, Screen.height - ScreenMargin - window.height));
        }
        internal static void CloseFor(ModulePartSculptor module)
        {
            if (owner == module && weldIntroOpen) CloseWeldIntro();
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
            if (welding && FuelSwitchConfigurator.EditorWindow.IsEditingWeldFuel) return;
            if (weldIntroOpen)
            {
                if (!weldIntroContinue || Event.current.type != EventType.Layout)
                {
                    DrawWeldIntro();
                    return;
                }
                Part anchor = weldIntroAnchor;
                CloseWeldIntro();
                if (anchor == null) { CloseFor(module); return; }
                OpenWeld(module, anchor);
            }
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
                if (Event.current.type == EventType.Layout && requestedWeldConfirmation.HasValue)
                {
                    weldConfirmationOpen = requestedWeldConfirmation.Value;
                    requestedWeldConfirmation = null;
                    if (!weldConfirmationOpen) weldOmissions = null;
                }
                if (welding && weldConfirmationOpen)
                {
                    window = ClickThruBlocker.GUIWindow(WindowId, window, DrawWeldConfirmation, "PartSculptor - Confirm excluded parts");
                    FitWindowToScreen();
                }
                else if (previewOpen)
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
                            ApplyWarningDeselection();
                        }
                        window = ClickThruBlocker.GUIWindow(WindowId, window, DrawWeld, "PartSculptor - Weld parts");
                        ApplyWeldResize();
                    }
                    else window = ClickThruBlocker.GUIWindow(WindowId, window, Draw, "PartSculptor - Export morphed part");
                    FitWindowToScreen();
                }
            }
            finally { GUI.skin = old; }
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
            catch (Exception ex) { failed = true; status = "Cannot preview config: " + ex.Message; if (welding) requestedWeldTab = WeldTab.Errors; else bodyScroll.y = float.MaxValue; }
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
                    MorphedPartExporter.ValidateEditedConfig(previewText, name, welded: welding);
                    if (welding)
                    {
                        MorphedPartExporter.ValidateIgnoredWeldModules(previewText);
                        MorphedPartExporter.ValidateUserIgnoredWeldModules(previewText, weldIgnoredModules);
                        MorphedPartExporter.ValidateWeldWheelDefinitions(previewText, SelectedWeldParts());
                        MorphedPartExporter.ValidateWeldTitleConfig(previewText, name, weldTitle);
                        MorphedPartExporter.ValidateWeldDestination(previewText, weldAsSubassembly);
                        MorphedPartExporter.ValidateWeldParachuteConfig(previewText);
                        MorphedPartExporter.ValidateWeldDeployableConfig(previewText);
                        MorphedPartExporter.ValidateWeldDecoupleConfig(previewText);
                        MorphedPartExporter.ValidateWeldCompoundConfig(previewText);
                        MorphedPartExporter.ValidateWeldGlowStripConfig(previewText);
                    }
                    if (welding) previewText = MorphedPartExporter.StripWeldPartInfoModules(previewText);
                    previewText = MorphedPartExporter.StripExcludedExportModules(previewText);
                    if (welding && !removeWeldFunctionality && !MorphedPartExporter.IsUserIgnoredWeldModule("ModuleInventoryPart", weldIgnoredModules))
                        previewText = MorphedPartExporter.RestoreWeldInventory(previewText, SelectedWeldParts(), sumWeldInventories, weldIgnoredInstances);
                    if (welding) MorphedPartExporter.ValidateInstanceIgnoredWeldModules(previewText, generated, SelectedWeldParts(), weldIgnoredInstances);
                    savedConfig = previewText;
                    savedBaseline = previewBaseline;
                    savedWeldRevision = previewWeldRevision;
                    if (welding) weldModulesDirty = true;
                    failed = false;
                    status = "Config saved for this export. No files written yet.";
                    requestedPreview = false;
                }
                catch (Exception ex) { previewStatus = "Cannot save config: " + ex.Message; }
            }
            if (GUI.Button(new Rect(Padding + 2f * (w + 4f), y, w, h), "Cancel") | WindowCloseButton.Draw(previewWindow))
                requestedPreview = false;
            GUI.DragWindow(new Rect(0f, 0f, previewWindow.width, TitleHeight));
        }
    }
}
