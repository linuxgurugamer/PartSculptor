// Editor window, navigation, help and configuration controls.
using ClickThroughFix;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

using UnityEngine;

namespace PartSculptor
{
    public partial class ModulePartSculptor
    {
        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Weld_parts",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void WeldParts()
        {
            if (!initialized || IgnoreKerbalOrFlag || !HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            string reason = WeldedPartExporter.WeldExclusionReason(part, WeldSettings.DefaultFreezeSolarPanels);
            if (reason != null)
            {
                PartSculptorScreenMessages.Post(part, "Cannot weld: " + reason,
                    Settings.screenMessageTime, ScreenMessageStyle.UPPER_CENTER, "WeldParts");
                return;
            }
            WeldedPartExportWindow.OpenWeld(this, part);
        }
    }

    internal static partial class WeldedPartExportWindow
    {
        private const int WindowId = 0x514347;
        private static ModulePartSculptor owner;
        private const int WeldIntroWindowId = 0x51434B;
        private const string WeldIntroLockId = "PartSculptor_WeldIntroModal";

        private static bool HasWeldIntroAcknowledgment()
        {
            return WeldSettings.HasIntroAcknowledgment(weldIntroAcknowledged);
        }
        private static void AcknowledgeWeldIntro()
        {
            weldIntroAcknowledged = true;
        }
        private static string LocalizedWeldIntro(string tag)
        {
            // A literal // in a CFG value can start a comment. Decode the tokens
            // only after KSP has loaded/localized the text. Support either form of newline.
            return KSP.Localization.Localizer.Format(tag)
                .Replace("[[slash]]", "/").Replace("[[backslash]]", "\\") 
                .Replace("\\n", "\n").Replace("<bold>", "<b>").Replace("</bold>", "</b>"); 
        }
        private static void OpenWeldIntro(ModulePartSculptor module, Part anchor)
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
        private static void CloseWeldIntro()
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
            if (weldIntroOpen && owner == module)
            {
                CloseFor(module);
            }
        }
        private static void DrawWeldIntro()
        {
            float w = Mathf.Min(Screen.width, Mathf.Max(760f, Screen.width * .65f));
            float h = Mathf.Min(Screen.height, Mathf.Max(480f, Screen.height * .65f));
            weldIntroWindow = new Rect((Screen.width - w) * .5f, (Screen.height - h) * .5f, w, h);
            var old = GUI.skin;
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
        private static void DrawWeldIntroContent(int id)
        {
            float width = Mathf.Max(1f, weldIntroWindow.width - 2f * Padding);
            // Twice the base body font size, without skin-imposed dimensions.

            string acknowledgment = LocalizedWeldIntro("#PartSculptor_WeldIntro_Acknowledge");
            const float checkSize = 24f, checkGap = 8f;
            float labelWidth = Mathf.Max(1f, width - checkSize - checkGap);
            float toggleHeight = Mathf.Max(28f, Styles.introToggleLabel.CalcHeight(new GUIContent(acknowledgment), labelWidth) + 4f);
            float okY = weldIntroWindow.height - Padding - 32f;
            float toggleY = okY - toggleHeight - 8f;
            Rect viewport = new Rect(Padding, TitleHeight, width, Mathf.Max(1f, toggleY - TitleHeight - 12f));
            // Measure the actual wrapped content, reserving room for the skin's
            // vertical scrollbar so a horizontal scrollbar cannot hide the last line.
            var scrollbar = GUI.skin.verticalScrollbar;
            float scrollReserve = Mathf.Max(24f, scrollbar.fixedWidth + scrollbar.margin.left + 1f);
            float textWidth = Mathf.Max(1f, width - scrollReserve);
            float textHeight = Mathf.Max(viewport.height, Styles.introText.CalcHeight(new GUIContent(weldIntroText), textWidth) + 8f);
            float maxScrollY = Mathf.Max(0f, textHeight - viewport.height);
            bool needsScroll = maxScrollY > 0f;
            weldIntroScroll = GUI.BeginScrollView(viewport, weldIntroScroll,
                new Rect(0, 0, textWidth, textHeight), false, needsScroll);
            GUI.Label(new Rect(0, 0, textWidth, textHeight), weldIntroText, Styles.introText);
            GUI.EndScrollView();
            // Allow sub-pixel rounding at the bottom, but do not unlock a scrollable
            // notice at its initial position. Once reached, keep the footer unlocked.
            if (needsScroll && weldIntroScroll.y > 0f && weldIntroScroll.y >= maxScrollY - .5f)
            {
                weldIntroReachedBottom = true;
            }

            bool canAcknowledge = !needsScroll || weldIntroReachedBottom;
            // A resize before reaching the bottom may make previously fitting text scrollable.
            if (!canAcknowledge)
            {
                weldIntroChecked = false;
            }

            bool enabled = GUI.enabled;
            try
            {
                GUI.enabled = enabled && canAcknowledge && !weldIntroContinue;
                weldIntroChecked = GUI.Toggle(new Rect(Padding, toggleY + (toggleHeight - checkSize) * .5f,
                    checkSize, checkSize), weldIntroChecked, GUIContent.none, Styles.introToggle);
                if (GUI.Button(new Rect(Padding + checkSize + checkGap, toggleY, labelWidth, toggleHeight),
                    acknowledgment, Styles.introToggleLabel))
                {
                    weldIntroChecked = !weldIntroChecked;
                }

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
            if (WindowCloseButton.Draw(weldIntroWindow))
            {
                CloseFor(owner);
            }
        }

        internal static void OpenWeld(ModulePartSculptor module, Part anchor)
        {
            if (weldIntroOpen)
            {
                return;
            }

            if (WeldedRuntimeLoader.Busy)
            {
                return;
            }

            MorphedPartExportWindow.Close();
            if (!HasWeldIntroAcknowledgment())
            {
                OpenWeldIntro(module, anchor);
                return;
            }
            owner = module;
            ClearPreview();
            weldCompleted = weldCompletionPending = false;
            completedWeld = null;
            weldLiveLoad = null;
            weldLiveStartError = null;
            weldLiveErrorScroll = Vector2.zero;
            confirmRestart = false;
            restartError = null;
            checkedWeldName = checkedWeldNameError = null;
            nextWeldNameCheck = 0f;
            confirmWeldWarning = false;
            ClearWeldCache();
            weldReStockInstalled = WeldedPartExporter.ReStockInstalled;
            weldFreeIVAInstalled = WeldedPartExporter.FreeIVAInstalled;
            Settings.Load();
            showWeldHelpButton = !ScaleUserSettings.HideWeldingInstructions;
            weldVisibleTabs = VisibleWeldTabs(HasWeldModWarnings);
            weldVisibleTabLabels = weldVisibleTabs.Select(tab => WeldTabLabels[(int)tab]).ToArray();
            weldTab = weldVisibleTabs[0];
            session.ApplyDefaults();
            session.ReferencePart = anchor;
            session.Description = anchor != null && anchor.partInfo != null ? anchor.partInfo.description ?? "" : "";
            session.PartName = "";
            session.PartTitle = "";
            status = "";
            failed = false;
            try
            {
                if (EditorLogic.fetch == null || EditorLogic.fetch.ship == null || anchor == null)
                {
                    throw new InvalidOperationException("No editor vessel is available.");
                }

                HashSet<Part> vesselParts = new HashSet<Part>(EditorLogic.fetch.ship.parts);
                string exclusion = WeldedPartExporter.WeldExclusionReason(anchor, session.FreezeSolarPanels);
                if (exclusion != null)
                {
                    throw new InvalidOperationException("Cannot weld reference part: " + exclusion);
                }
                // Include blocked rows for explanation only; selection uses the eligible graph.
                var connected = WeldedPartExporter.ConnectedWeldParts(anchor, vesselParts, true);
                if (!connected.Contains(anchor))
                {
                    throw new InvalidOperationException("Reference part is no longer attached to the vessel.");
                }

                foreach (var candidate in EditorLogic.fetch.ship.parts)
                {
                    if (candidate != null && connected.Contains(candidate) &&
                        !WeldedPartExporter.HideWeldCandidate(candidate, session.FreezeSolarPanels))
                    {
                        session.AddCandidate(candidate);
                    }
                }

                session.SelectedParts.Add(anchor);
                session.PartName = PartExportPaths.SuggestName(anchor.partInfo.name, PartExportKind.Welded);
                session.PartTitle = "Welded " + (string.IsNullOrWhiteSpace(anchor.partInfo.title) ? session.PartName : anchor.partInfo.title);
                RefreshWeldCache();
            }
            catch (Exception ex) { failed = true; status = ex.Message; }
            FitWindowToScreen();
        }

        private static bool DrawWeldHatches(GUIStyle wrap)
        {
            var weldHatches = session.Plan.Hatches;
            var referenceWeldHatch = session.Plan.ReferenceHatch;
            if (RemoveWeldIVAAndCrew || weldHatches.Count == 0)
            {
                return false;
            }

            if (referenceWeldHatch != null)
            {
                bool unsupported = !StaticMuWriter.CanExportWeldHatch(referenceWeldHatch);
                GUILayout.Label((unsupported ? "Reference hatch is unsupported; see Errors: " : "Reference part hatch retained: ") + StaticMuWriter.WeldHatchLabel(referenceWeldHatch, session.Candidates), wrap);
                return unsupported;
            }
            GUILayout.Label(weldHatches.Count == 1 ? global::KSP.Localization.Localizer.Format("#PartSculptor_Hatch_available_on_anothe") : global::KSP.Localization.Localizer.Format("#PartSculptor_Multiple_hatches_found_Se"), wrap);
            var checkboxStyle = HatchCheckboxStyle();
            var labelStyle = HatchToggleStyle();
            for (int i = 0; i < weldHatches.Count; ++i)
            {
                var hatch = weldHatches[i];
                bool chosen = session.SelectedHatch == hatch;
                bool wasEnabled = GUI.enabled;
                GUI.enabled = wasEnabled && StaticMuWriter.CanExportWeldHatch(hatch);
                bool clicked = false;
                using (new GUILayout.HorizontalScope())
                {
                    clicked = GUILayout.Toggle(chosen, "", checkboxStyle, GUILayout.Width(24f), GUILayout.Height(24f), GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(false));
                    GUILayout.Label("Hatch " + (i + 1) + " — " + StaticMuWriter.WeldHatchLabel(hatch, session.Candidates), labelStyle, GUILayout.ExpandWidth(true));
                }
                bool changed = GUI.enabled && clicked && !chosen;
                GUI.enabled = wasEnabled;
                if (changed)
                {
                    session.SelectedHatch = hatch;
                    session.Invalidate();
                    confirmWeldWarning = false;
                }
            }
            if (session.SelectedHatch == null)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Select_one_hatch_before_p"), wrap);
            }

            return !StaticMuWriter.CanExportWeldHatch(session.SelectedHatch);
        }
        private static GUIStyle HatchCheckboxStyle()
        {
            return Styles.hatchCheckboxStyle;
        }
        private static GUIStyle HatchToggleStyle()
        {
            // This is a text label, not a toggle. Never stretch the skin's
            // checkbox textures behind the entire row or wrapped label.
            var style = Styles.hatchToggleStyle;
            return style;
        }

        private static void OpenWeldFuelConfig()
        {
            try
            {
                if (session.RemoveFunctionality)
                {
                    throw new InvalidOperationException("Fuel switch configuration requires a functional weld.");
                }

                if (session.EditedConfig != null)
                {
                    throw new InvalidOperationException("Reset manual config preview edits to generated before configuring welded fuel.");
                }

                RefreshWeldCache();
                var draft = session.GetPlan();
                if (!draft.CanConfigureFuel)
                {
                    throw new InvalidOperationException("Review the weld before editing fuel.");
                }

                string basis = draft.FuelBasis;
                string snapshot = string.Equals(session.FuelBasis, basis, StringComparison.Ordinal) ? weldFuelSnapshot : null;
                var editingSession = session;
                var anchor = session.ReferencePart;
                FuelSwitchConfigurator.EditorWindow.OpenForWeldedPart(anchor, basis, snapshot, (blocks, savedSnapshot) =>
                {
                    if (owner == null || session != editingSession || session.ReferencePart != anchor || session.RemoveFunctionality ||
                        session.EditedConfig != null || session.RefreshLiveState() || session.Revision != draft.SessionRevision)
                    {
                        throw new InvalidOperationException("Weld changed during fuel editing. Reopen Fuel Switch Configurator.");
                    }

                    session.ValidateFuelCandidate(blocks, basis);
                    string display = WeldedPartExporter.FormatSavedWeldFuelConfig(blocks, session.PartName);
                    session.FuelSwitchConfig = blocks;
                    weldFuelSnapshot = savedSnapshot;
                    session.FuelBasis = basis;
                    weldFuelDisplay = display;
                    session.Invalidate();
                    ClearPreview();
                    failed = false;
                    status = "Saved fuel configuration for the pending welded part.";
                }, window);
            }
            catch (Exception ex) { failed = true; status = ex.Message; requestedWeldTab = WeldTab.Errors; }
        }
        private static void DrawWeldComplete(int id)
        {
            var wrap = Styles.centeredWrapLabel;
            var restart = Styles.restartStyle;

            float bodyWidth = window.width - 2f * Padding;
            GUI.Label(new Rect(Padding, TitleHeight, bodyWidth, 65f), status, wrap);
            bool loading = weldLiveLoad != null && weldLiveLoad.Busy;
            bool inserted = weldLiveLoad != null && weldLiveLoad.Success;
            string liveMessage = weldLiveLoad == null
                ? (weldLiveStartError ?? (completedWeld.SaveAsSubassembly ? "Experimental: insert and save the welded part in Subassemblies before restarting. ModuleManager patches require a restart. Save your craft first." : "Experimental: load this export now, without applying a new ModuleManager patch pass. Save your craft first."))
                : weldLiveLoad.Message;
            bool reportInsertionError = !string.IsNullOrEmpty(weldLiveStartError) ||
                (weldLiveLoad != null && !loading && (!inserted || weldLiveLoad.ReportBug));
            if (reportInsertionError)
            {
                // Keep the report request ahead of potentially long exception text.
                // Scroll within this area so the existing action buttons remain visible.
                var errorStyle = Styles.invalidNameUpperLeftStyle;

                var detailStyle = Styles.detailStyle;

                string instructions = LocalizedWeldIntro("#PartSculptor_WeldInsert_BugReport") +
                    "\n" + WeldedPartExporter.WeldIssueUrl;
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
                    inserted ? (completedWeld.SaveAsSubassembly ? "Welded subassembly saved." : "Welded part loaded into the editor catalog.") :
                    (completedWeld.SaveAsSubassembly ? global::KSP.Localization.Localizer.Format("#PartSculptor_Insert_subassembly_to_fin") : global::KSP.Localization.Localizer.Format("#PartSculptor_Restart_KSP_to_load_the_n")), restart);
                GUI.Label(new Rect(Padding, window.height / 2f - 24f, bodyWidth, 86f), liveMessage, wrap);
            }
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !loading && weldLiveLoad == null && !confirmRestart &&
                !WeldedRuntimeLoader.Busy && !string.IsNullOrEmpty(completedWeld.Destination);
            float insertWidth = Mathf.Min(300f, bodyWidth);
            if (GUI.Button(new Rect((window.width - insertWidth) * .5f, window.height / 2f + 66f, insertWidth, 32f),
                completedWeld.SaveAsSubassembly ? global::KSP.Localization.Localizer.Format("#PartSculptor_Insert_subassembly_experi") : global::KSP.Localization.Localizer.Format("#PartSculptor_Insert_part_experimental")))
            {
                weldLiveStartError = null;
                weldLiveErrorScroll = Vector2.zero;
                try
                {
                    weldLiveLoad = WeldedRuntimeLoader.InsertWeldedPart(completedWeld.PartName, completedWeld.Destination);
                }
                catch (Exception ex)
                {
                    weldLiveStartError = "Live loading failed: " + ex.GetBaseException().Message +
                        "\nThe export is saved. Restart KSP to load it.";
                    ScaleDebug.RestoreWarning("[weld-live] insertion start failed: " + ex);
                }
            }
            GUI.enabled = enabled && !loading;
            if (confirmRestart)
            {
                GUI.Label(new Rect(Padding, window.height - FooterHeight - 88f, bodyWidth, 80f),
                    global::KSP.Localization.Localizer.Format("#PartSculptor_Restart_KSP_now_Save_your"), wrap);
            }
            else if (!string.IsNullOrEmpty(restartError))
            {
                GUI.Label(new Rect(Padding, window.height - FooterHeight - 88f, bodyWidth, 80f), restartError, Styles.invalidNameStyle); // InvalidNameStyle(wrap));
            }

            float y = window.height - FooterHeight + 5f, h = FooterHeight - 12f;
            float w = Mathf.Max(1f, (window.width - 3f * Padding) / 2f);
            if (GUI.Button(new Rect(Padding, y, w, h), confirmRestart ? global::KSP.Localization.Localizer.Format("#PartSculptor_Confirm_restart") : global::KSP.Localization.Localizer.Format("#PartSculptor_Restart_game")))
            {
                if (!confirmRestart)
                {
                    confirmRestart = true;
                    restartError = null;
                }
                else
                {
                    confirmRestart = false;
                    try
                    {
                        WeldedPartsWindow.RestartGame();
                    }
                    catch (Exception ex) { restartError = "Could not restart KSP: " + ex.Message; }
                }
            }
            if (GUI.Button(new Rect(2f * Padding + w, y, w, h), confirmRestart ? global::KSP.Localization.Localizer.Format("#PartSculptor_Cancel") : global::KSP.Localization.Localizer.Format("#PartSculptor_Close")) | WindowCloseButton.Draw(window))
            {
                if (confirmRestart)
                {
                    confirmRestart = false;
                }
                else
                {
                    owner = null;
                    ClearPreview();
                    ClearWeldCache();
                }
            }
            GUI.enabled = enabled;
            GUI.DragWindow(new Rect(0f, 0f, window.width, TitleHeight));
        }

        private static void DrawWeldModuleContents(GUIStyle wrap)
        {
            // Defer expensive source/config inspection and row changes to Layout.
            if (Event.current.type == EventType.Layout)
            {
                weldModuleFilter = weldModuleFilterInput.Trim();
                weldShowPartModules = weldShowPartModulesInput;
                weldHasIgnoredModules = session.IgnoredModules.Count != 0 || session.IgnoredInstances.Any;
                weldCollapsedModuleParts.Clear();
                weldCollapsedModuleParts.UnionWith(requestedCollapsedModuleParts);
            }
            weldShowPartModulesInput = GUILayout.Toggle(weldShowPartModulesInput, global::KSP.Localization.Localizer.Format("#PartSculptor_Advanced_mode_show_module"));
            GUILayout.Label(weldShowPartModules ? global::KSP.Localization.Localizer.Format("#PartSculptor_Modules_grouped_by_indivi") :
                global::KSP.Localization.Localizer.Format("#PartSculptor_All_modules_on_selected_s"), wrap);
            GUILayout.Label(session.UseOriginalConfig ? global::KSP.Localization.Localizer.Format("#PartSculptor_Using_Original_config_fil") : global::KSP.Localization.Localizer.Format("#PartSculptor_Using_After_ModuleManager"), wrap);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Filter"), GUILayout.ExpandWidth(false));
                weldModuleFilterInput = GUILayout.TextField(weldModuleFilterInput, GUILayout.Width(300));
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Clear"), GUILayout.ExpandWidth(false)))
                {
                    weldModuleFilterInput = "";
                }
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Refresh_modules"), GUILayout.Width(250)))
                {
                    RequestWeldRefresh();
                }

                GUILayout.FlexibleSpace();
            }
            GUILayout.Label(weldShowPartModules ?
                global::KSP.Localization.Localizer.Format("#PartSculptor_Red_modules_have_errors_I") :
                global::KSP.Localization.Localizer.Format("#PartSculptor_Red_modules_have_errors_I_DUP1"), wrap);
            if (weldHasIgnoredModules && GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Clear_ignored_modules")))
            {
                session.IgnoredModules.Clear();
                session.IgnoredInstances.Clear();
                WeldModuleIgnoreChanged();
            }

            if (session.EditedConfig != null && session.SavedRevision != session.Revision)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Module_settings_changed_R"), wrap);
            }

            if (weldModules == null)
            {
                return;
            }

            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Source_chosen_config_defi"), wrap);
            if (session.EditedConfig != null && weldModules.HasFinal)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Final_counts_use_the_save"), wrap);
            }

            if (!string.IsNullOrEmpty(weldModulesError))
            {
                GUILayout.Label("Final module list unavailable: " + weldModulesError + " Source modules are shown below; their final status is unknown.", wrap);
            }

            foreach (string note in weldModules.Notes)
            {
                GUILayout.Label(note, wrap);
            }

            if (weldShowPartModules)
            {
                DrawWeldPartModules(wrap);
                return;
            }
            List<WeldModuleAuditRow> visibleRows = weldModules.Rows.Where(r => r.Name.IndexOf(weldModuleFilter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            GUILayout.Label("Showing " + visibleRows.Count + " of " + weldModules.Rows.Count + " module types.", wrap);
            if (weldModules.HasFinal)
            {
                GUILayout.Space(20);
                GUILayout.Label("Included in final weld (" + visibleRows.Count(r => r.Final > 0) + " module types, " + visibleRows.Sum(r => r.Final) + " definitions)", GUI.skin.box);
                GUILayout.Space(10f);
                foreach (var row in visibleRows.Where(r => r.Final > 0))
                {
                    DrawWeldModuleRow(row, true, wrap);
                }

                GUILayout.Space(20f);
                GUILayout.Label("Not included in final weld (" + visibleRows.Count(r => r.Final == 0) + " module types)", GUI.skin.box);
                GUILayout.Space(10f);
                foreach (var row in visibleRows.Where(r => r.Final == 0))
                {
                    DrawWeldModuleRow(row, true, wrap);
                }
            }
            else
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Source_modules_final_stat"), GUI.skin.box);
                foreach (var row in visibleRows)
                {
                    DrawWeldModuleRow(row, false, wrap);
                }
            }
            if (weldModules.Rows.Count == 0)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_No_module_definitions_fou"), wrap);
            }
            else if (visibleRows.Count == 0)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_No_modules_match_the_filt"), wrap);
            }
        }
        private static void DrawWeldPartModules(GUIStyle wrap)
        {
            GUILayout.Space(16f);
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Show_modules_for_all_part")))
                {
                    requestedCollapsedModuleParts.Clear();
                }

                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Hide_modules_for_all_part")))
                {
                    requestedCollapsedModuleParts.Clear();
                    requestedCollapsedModuleParts.UnionWith(weldModules.Parts.Select(p => p.Part));
                }
            }
            GUILayout.Space(16f);
            int shown = 0;
            bool firstVisiblePart = true;

            var partHeading = Styles.partHeadingStyle;

            foreach (var partRow in weldModules.Parts)
            {
                var visible = partRow.Modules.Where(m => m.Name.IndexOf(weldModuleFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    partRow.Label.IndexOf(weldModuleFilter, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                if (visible.Length == 0 && weldModuleFilter.Length != 0)
                {
                    continue;
                }

                if (!firstVisiblePart)
                {
                    GUILayout.Space(16f);
                }

                firstVisiblePart = false;
                bool expanded = !weldCollapsedModuleParts.Contains(partRow.Part);
                using (new GUILayout.HorizontalScope())
                {
                    bool requestedExpanded = GUILayout.Toggle(expanded, new GUIContent("", global::KSP.Localization.Localizer.Format("#PartSculptor_Show_modules_for_this_par")),
                        HatchCheckboxStyle(), GUILayout.Width(24f), GUILayout.Height(24f));
                    if (requestedExpanded != expanded)
                    {
                        if (requestedExpanded)
                        {
                            requestedCollapsedModuleParts.Remove(partRow.Part);
                        }
                        else
                        {
                            requestedCollapsedModuleParts.Add(partRow.Part);
                        }
                    }
                    GUILayout.Label(partRow.Label + (partRow.Effective ? "" : " (excluded by weld options)"), partHeading, GUILayout.ExpandWidth(true));
                }
                if (!expanded)
                {
                    continue;
                }
                // Indent the entire module section without shifting the part heading
                // or the right edge of the ignore checkboxes.
                GUILayout.BeginHorizontal();
                GUILayout.Space(48f);
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                if (visible.Length == 0)
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_No_modules_on_this_part"), wrap);
                }

                foreach (var instance in visible)
                {
                    ++shown;
                    string error;
                    bool hasError = session.Plan.TryModuleError(partRow.Part, instance.Name, out error);
                    bool ignoredType = WeldInstanceIgnores.IsTypeIgnored(instance.Name, session.IgnoredModules);
                    bool ignored = session.IgnoredInstances.Contains(partRow.Part, instance.Name, instance.Ordinal);
                    if (ignored || ignoredType)
                    {
                        hasError = false;
                    }

                    if (instance.Decision != null && !instance.Decision.ParticipatesInValidation)
                    {
                        hasError = false;
                    }
                    //var style = hasError ? InvalidNameStyle(wrap) : ModuleStatusStyle(instance.Name, wrap);
                    var style = hasError ? Styles.invalidNameStyle : Styles.moduleStatusStyle; // ModuleStatusStyle(instance.Name, wrap);
                    GUILayout.BeginVertical(GUI.skin.box);
                    GUILayout.Label(instance.Name + " #" + (instance.Ordinal + 1), style, GUILayout.ExpandWidth(true));
                    bool chosen = DrawModuleIgnoreControl(instance.Name, ignored, ignoredType, hasError);
                    if (chosen != ignored)
                    {
                        session.IgnoredInstances.Set(partRow.Part, instance.Name, instance.Ordinal, chosen);
                        WeldModuleIgnoreChanged();
                    }
                    var decision = instance.Decision;
                    string state = decision == null ? "Final status unknown" : decision.Action + " — " + decision.Reason;
                    if (decision != null && decision.MergeTarget != null)
                    {
                        state += " (source #" + decision.MergeTarget.SourceId + ", slot " +
                            decision.MergeTarget.OriginalModuleIndex + ")";
                    }

                    GUILayout.Label((instance.Configured ? "Source config" : "Additional loaded/live module") + " — " + state, style);
                    if (!string.IsNullOrEmpty(instance.Detail))
                    {
                        GUILayout.Label(instance.Detail, style);
                    }

                    if (hasError)
                    {
                        GUILayout.Label(error, style);
                    }

                    GUILayout.EndVertical();
                }
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("Showing " + shown + " of " + session.Plan.Modules.Count(m => m.Owner.Selected) + " source module instances.", wrap);
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Status_reflects_the_gener"), wrap);
        }
        private static void DrawWeldModuleRow(WeldModuleAuditRow row, bool hasFinal, GUIStyle wrap)
        {
            string counts = "Source: " + row.Source + "; additional: " + row.Additional + "; excluded: " + row.Excluded;
            int individuallyIgnored = session.Plan.Modules.Count(m => m.Owner.Selected && m.ModuleName == row.Name &&
                session.IgnoredInstances.Contains(m.Owner.Part, m.ModuleName, m.Occurrence));
            if (individuallyIgnored != 0)
            {
                counts += "; individually ignored: " + individuallyIgnored;
            }

            if (hasFinal)
            {
                counts += "; final: " + row.Final;
                if (row.Conditional > 0)
                {
                    counts += " (" + row.Conditional + " conditional)";
                }

                if (row.Final > 0 && row.Source + row.Additional == 0)
                {
                    counts += "; generated or added";
                }
                else if (row.Final > 0 && row.Final < row.Source + row.Additional)
                {
                    counts += "; some source instances merged, replaced or omitted";
                }
                else if (row.Final == 0)
                {
                    counts += "; no final definition";
                    if (row.Source + row.Additional == 0 && row.Excluded > 0)
                    {
                        counts += " (source parts excluded)";
                    }
                    else if (session.RemoveFunctionality)
                    {
                        counts += " (static snapshot)";
                    }
                    else if (row.Source == 0 && row.Additional > 0)
                    {
                        counts += " (not in chosen config source)";
                    }
                }
            }
            string moduleError;
            bool hasError = session.Plan.TryModuleError(null, row.Name, out moduleError);
            bool ignored = WeldInstanceIgnores.IsTypeIgnored(row.Name, session.IgnoredModules);
            if (ignored)
            {
                hasError = false;
            }
            //var rowStyle = hasError ? InvalidNameStyle(wrap) : ModuleStatusStyle(row.Name, wrap);
            var rowStyle = hasError ? Styles.invalidNameBoldStyle : Styles.moduleStatusBoldStyle; // ModuleStatusStyle(row.Name, wrap);
            GUILayout.BeginVertical(GUI.skin.box);

            GUILayout.Label(row.Name, rowStyle, GUILayout.ExpandWidth(true));

            bool chosen = DrawModuleIgnoreControl(row.Name, ignored, false, hasError);
            if (chosen != ignored)
            {
                if (chosen)
                {
                    session.IgnoredModules.Add(row.Name);
                }
                else
                {
                    session.IgnoredModules.Remove(row.Name);
                    if (WeldRules.IsControlSurfaceGroup(row.Name))
                    {
                        session.IgnoredModules.RemoveWhere(WeldRules.IsControlSurfaceGroup);
                    }
                }
                WeldModuleIgnoreChanged();
            }
            GUILayout.Label(counts + (ignored ? "; ignored by user" : ""), rowStyle);
            if (hasError)
            {
                GUILayout.Label(moduleError, rowStyle);
            }

            GUILayout.EndVertical();
        }
        // Reserve a separate line for the switch in both views. A text toggle
        // remains readable even in skins with invisible empty checkbox textures.
        private static bool DrawModuleIgnoreControl(string type, bool ignored, bool ignoredType, bool hasError)
        {
            bool required = type == "Welded" || type == "(unnamed)";
            bool enabled = GUI.enabled;
            bool editable = enabled && !required && !ignoredType;
            bool selected = ignored || ignoredType;
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                string label = required ? "Required metadata" : ignoredType ? "Ignored for all parts" : "Ignore during weld";
                GUILayout.Label(new GUIContent(label, hasError ? global::KSP.Localization.Localizer.Format("#PartSculptor_Exclude_this_module_to_re") : ""), GUILayout.ExpandWidth(false));
                try
                {
                    GUI.enabled = editable;
                    bool chosen = GUILayout.Toggle(selected, selected ? global::KSP.Localization.Localizer.Format("#PartSculptor_Yes") : global::KSP.Localization.Localizer.Format("#PartSculptor_No"), GUI.skin.button,
                        GUILayout.Width(64f), GUILayout.Height(28f));
                    return editable ? chosen : ignored;
                }
                finally { GUI.enabled = enabled; }
            }
        }
        // Lightweight renderer for the guide's Markdown subset. Cache parsed text
        // on opening the Instructions tab instead of doing disk I/O on every OnGUI pass.
        private static string FormatWeldInstructionInline(string text)
        {
            // Don't let angle-bracket markup from the file become Unity rich text.
            text = text.Replace("<", "\uFF1C").Replace(">", "\uFF1E");
            text = Regex.Replace(text, @"\*\*(.+?)\*\*", "<b>$1</b>");
            text = Regex.Replace(text, @"(?<!\*)\*([^*]+)\*(?!\*)", "<i>$1</i>");
            text = Regex.Replace(text, @"\u0060([^\u0060]+)\u0060", "$1");
            return text;
        }
        private static void LoadWeldInstructions()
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
                    line = heading.Success ? heading.Groups[2].Value.Trim() : Regex.Replace(line, @"^[-+*]\s+", "• ");

                    weldInstructionLines.Add(new WeldInstructionLine { Heading = level, Text = FormatWeldInstructionInline(line) });
                }
                if (!weldInstructionLines.Any(line => !string.IsNullOrWhiteSpace(line.Text)))
                {
                    weldInstructionsError = "Welding instructions file is empty: " + WeldingInstructionsFile;
                }
            }
            catch (Exception ex)
            {
                weldInstructionLines.Clear();
                weldInstructionsError = "Cannot load welding instructions from " + WeldingInstructionsFile + ": " + ex.Message;
            }
        }
        private static void DrawWeldInstructions(GUIStyle wrap)
        {
            bool hidden = ScaleUserSettings.HideWeldingInstructions;
            bool chosen = GUILayout.Toggle(hidden, global::KSP.Localization.Localizer.Format("#PartSculptor_Hide_welding_help_button"));
            if (chosen != hidden)
            {
                ScaleSettingsWindow.SetHideWeldingInstructionsFromWelder(chosen, out weldInstructionsPreferenceError);
            }

            GUILayout.Label(weldInstructionsPreferenceError ?? "Takes effect after closing the welding window. Re-enable in Settings.",
                string.IsNullOrEmpty(weldInstructionsPreferenceError) ? wrap : Styles.invalidNameStyle); // InvalidNameStyle(wrap));
            GUILayout.Space(8f);
            if (Event.current.type == EventType.Layout && weldInstructionLines == null)
            {
                LoadWeldInstructions();
            }

            if (weldInstructionLines == null)
            {
                return;
            }

            if (!string.IsNullOrEmpty(weldInstructionsError))
            {
                GUILayout.Label(weldInstructionsError, Styles.invalidNameStyle); // InvalidNameStyle(wrap));
                return;
            }
            var body = Styles.bodyStyle;
            var title = Styles.titleStyle;
            var heading = Styles.headingStyle;
            foreach (var line in weldInstructionLines)
            {
                if (string.IsNullOrEmpty(line.Text))
                {
                    GUILayout.Space(8f);
                }
                else
                {
                    GUILayout.Label(line.Text, line.Heading == 1 ? title : line.Heading > 1 ? heading : body, GUILayout.ExpandWidth(true));
                }
            }
        }
        private static void DrawWeldModWarnings(GUIStyle wrap, GUIStyle warning)
        {
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_It_is_recommended_to_remo"), warning);
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Restart_KSP_after_removin"), wrap);
            if (weldReStockInstalled && WeldSettings.WarnReStock)
            {
                GUILayout.Space(8f);
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_ReStock_is_installed"), warning);
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_ReStock_replaces_part_mod"), wrap);
                if (WeldSettings.RequirePatchedConfigForReStock)
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_If_ReStock_is_installed_t"), wrap);
                }
            }
            if (weldFreeIVAInstalled && WeldSettings.WarnFreeIVA)
            {
                GUILayout.Space(8f);
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_FreeIVA_is_installed"), warning);
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_FreeIVA_includes_configs_"), wrap);
            }
        }

        private static bool Fold(Section id, string label, string summary, int errors = 0, int warnings = 0)
        {
            bool open = expanded.Contains(id);
            var foldStyle = Styles.foldStyle;

            if (errors > 0)
            {
                foldStyle = Styles.foldStyleRed;
            }
            else
            {
                if (warnings > 0)
                {
                    foldStyle = Styles.foldStyleYellow;
                }
            }
            string caption = (open ? "−  " : "+  ") + label + (string.IsNullOrEmpty(summary) ? "" : "  —  " + summary);
            if (errors > 0)
            {
                caption += "  •  " + errors + " error(s)";
            }

            if (warnings > 0)
            {
                caption += "  •  " + warnings + " warning(s)";
            }

            GUILayout.Space(5f);

            if (GUILayout.Button(caption, foldStyle, GUILayout.ExpandWidth(true), GUILayout.MinHeight(30f)))
            {
                if (open)
                {
                    nextExpanded.Remove(id);
                }
                else
                {
                    nextExpanded.Add(id);
                }
            }
            if (focusSection == id && Event.current.type == EventType.Repaint)
            {
                weldTabScroll[(int)WeldTab.Settings] = new Vector2(0, GUILayoutUtility.GetLastRect().y);
                focusSection = null;
            }
            return open;
        }

        private static GUIStyle WeldActionStyle(string left, string right, out float width, out float height)
        {
            var style = Styles.weldActionStyle;

            // Reserve one third of the usable row for flexible space between the buttons.
            float usable = window.width - 2f * Padding - 24f - Mathf.Max(24f, GUI.skin.verticalScrollbar.fixedWidth + 8f) - 16f;
            width = Mathf.Max(1f, usable / 3f);
            height = Mathf.Max(30f, Mathf.Max(style.CalcHeight(new GUIContent(left), width),
                style.CalcHeight(new GUIContent(right), width)));
            return style;
        }


        private static void DrawSettings(GUIStyle wrap, GUIStyle warning, HashSet<Part> parts, bool hasCompounds, bool hasSeparators,
            bool hatchError, bool wheelError, bool canFuel, string error, string titleError)
        {
            //EnsureStyles(); // temporary

            var draft = session.Plan;
            if (Event.current.type == EventType.Layout)
            {
                bool decision = draft.Selection.NeedCompound || draft.Selection.NeedSeparator;
                if (wheelError && !needWheel)
                {
                    nextExpanded.Add(Section.Special);
                }

                needWheel = wheelError;
                if (decision && !needCompound)
                {
                    nextExpanded.Add(Section.Special);
                }

                if (hatchError && !needHatch)
                {
                    nextExpanded.Add(Section.Crew);
                }

                needCompound = decision;
                needHatch = hatchError;
                expanded.Clear();
                expanded.UnionWith(nextExpanded);
            }

            using (new GUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Expand_all"), GUILayout.Width(120)))
                {
                    nextExpanded.UnionWith(Enum.GetValues(typeof(Section)).Cast<Section>());
                }

                GUILayout.FlexibleSpace();
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Collapse_all"), GUILayout.Width(120)))
                {
                    nextExpanded.Clear();
                }

                GUILayout.FlexibleSpace();
            }

            float boxWidth = window.width - 20 - 60f;

            if (Fold(Section.General, "General settings", parts.Count + " included • " + (weldPhysicalParts.Count - parts.Count) + " excluded",
                (error == null ? 0 : 1) + (titleError == null ? 0 : 1)))
            {

                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(20);
                    using (new GUILayout.VerticalScope(Styles.insetStyle, GUILayout.Width(boxWidth)))
                    {
                        GUILayout.Label(session.SelectedParts.Count + " selected. " + outputStats, wrap);
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_New_part_name_letters_num"), wrap);
                        error = WeldNameError();
                        string inputName =
                            GUILayout.TextField(session.PartName, 80, error == null ? GUI.skin.textField : Styles.invalidNameTextStyle /* InvalidNameStyle(GUI.skin.textField) */, GUILayout.Width(500));
                        if (session.PartName != inputName)
                        {
                            session.PartName = inputName;
                            session.Invalidate();
                            DeferWeldTextBuild();
                        }
                        error = WeldNameError();
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Part_title_display_name_i"), wrap);
                        titleError = WeldedPartExporter.WeldTitleError(session.PartTitle);
                        var titleStyle = titleError == null ? Styles.validTitleStyle : Styles.invalidNameTextStyle;


                        string newTitle = GUILayout.TextField(session.PartTitle, titleStyle, GUILayout.Width(500));
                        if (!string.Equals(newTitle, session.PartTitle, StringComparison.Ordinal))
                        {
                            session.PartTitle = newTitle;
                            session.Invalidate();
                            DeferWeldTextBuild();
                        }
                        titleError = WeldedPartExporter.WeldTitleError(session.PartTitle);

                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Config_source_for_all_sel"), wrap);
                        if (weldRequiresPatchedConfig)
                        {
                            GUILayout.Label(weldReStockInstalled ? global::KSP.Localization.Localizer.Format("#PartSculptor_After_ModuleManager_patch") : global::KSP.Localization.Localizer.Format("#PartSculptor_After_ModuleManager_patch_DUP1"), wrap);
                        }
                        else
                        {
                            int configSource;
                            using (new GUILayout.HorizontalScope())
                            {
                                GUILayout.FlexibleSpace();
                                configSource = GUILayout.SelectionGrid(session.UseOriginalConfig ? 0 : 1,
                                   new[]
                                   {
                                    "Original config files",
                                    "After ModuleManager patches"
                                   },
                                   2,
                                   GUILayout.Width(500)
                                );
                                GUILayout.FlexibleSpace();
                            }
                            if ((configSource == 0 || configSource == 1) && (configSource == 0) != session.UseOriginalConfig)
                            {
                                session.UseOriginalConfig = configSource == 0;
                                session.IgnoredInstances.Clear();
                                session.Invalidate();
                                confirmWeldWarning = false;
                                // A preview saved under the other source must never be displayed or exported.
                                ClearPreview();
                                failed = false;
                                status = "Config source changed to " + WeldConfigBasis() + ". Preview will be regenerated.";
                                RefreshWeldModuleWarnings();
                            }
                        }
                        GUILayout.Label("Active config source: " + WeldConfigBasis(), wrap);
                        bool subassembly = GUILayout.Toggle(session.SaveAsSubassembly, "Save as subassembly instead of a regular catalog part (experimental)");
                        if (subassembly != session.SaveAsSubassembly)
                        {
                            session.SaveAsSubassembly = subassembly;
                            session.Invalidate();
                            ClearPreview();
                            confirmWeldWarning = false;
                        }
                        if (session.SaveAsSubassembly)
                        {
                            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_After_exporting_click_Ins"), wrap);
                        }

                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Advanced_settings_control"), wrap, GUILayout.Width(boxWidth - 20));

                        if (error != null)
                        {
                            GUILayout.Label(error, Styles.invalidNameStyle); // InvalidNameStyle(wrap));
                        }

                        if (titleError != null)
                        {
                            GUILayout.Label(titleError, Styles.invalidNameStyle); // InvalidNameStyle(wrap));
                        }
                    }
                }
            }

            int ignored = draft.Modules.Count(m => m.Owner.Selected && m.UserOverride);
            string moduleSummary = session.RemoveFunctionality ? "Static snapshot" :
                weldModules != null && weldModules.HasFinal ? weldModules.Rows.Sum(r => r.Final) + " final • " + ignored + " ignored" : "Final counts unavailable";
            if (Fold(Section.Modules, "Functional modules", moduleSummary, weldModuleErrors.Count, weldExperimentalWarningGroups.Count))
            {
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(20);
                    using (new GUILayout.VerticalScope(Styles.insetStyle, GUILayout.Width(boxWidth)))
                    {
                        int mode = !session.RemoveFunctionality ? 0 : session.KeepIVAAndCrew ? 1 : 2;
                        // Only a positive transition can change mode. Clicking the active toggle leaves it checked.
                        int chosen = mode;
                        if (GUILayout.Toggle(mode == 0, global::KSP.Localization.Localizer.Format("#PartSculptor_Retain_functional_modules")) && mode != 0)
                        {
                            chosen = 0;
                        }

                        if (GUILayout.Toggle(mode == 1, global::KSP.Localization.Localizer.Format("#PartSculptor_Remove_functional_modules")) && mode != 1)
                        {
                            chosen = 1;
                        }

                        if (GUILayout.Toggle(mode == 2, global::KSP.Localization.Localizer.Format("#PartSculptor_Remove_functional_modules_DUP1")) && mode != 2)
                        {
                            chosen = 2;
                        }

                        if (chosen != mode)
                        {
                            session.RemoveFunctionality = chosen != 0;
                            session.KeepIVAAndCrew = chosen == 1;
                            WeldRemovalOptionsChanged();
                        }
                    }
                }
            }
            if (!session.RemoveFunctionality && Fold(Section.ModuleList, "Module list", moduleSummary))
            {
                using (new GUILayout.HorizontalScope(GUILayout.Width(boxWidth)))
                {
                    GUILayout.Space(20);
                    using (new GUILayout.VerticalScope(Styles.insetStyle, GUILayout.Width(boxWidth)))
                    {
                        DrawWeldModuleContents(wrap);
                    }
                }
            }
            if ((crewTotal > 0 || interiors.Count > 0 || draft.Hatches.Count > 0 || session.OmitInterior || focusSection == Section.Crew) &&
                 Fold(Section.Crew, "Crew, IVA and hatches", draft.CrewCapacity + " crew • " +
                     (draft.SelectedHatch != null ? "1 hatch" : "No hatch"), hatchError ? 1 : 0,
                     !RemoveWeldIVAAndCrew && crewTotal > 0 ? (draft.Hatches.Count == 0 ? 1 : 0) + (session.OmitInterior || interiors.Count == 0 ? 1 : 0) : 0))
            {
                GUILayout.Label("Source crew capacity " + crewTotal + "   •   Final capacity " + draft.CrewCapacity, wrap);
                if (RemoveWeldIVAAndCrew)
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_The_static_snapshot_remov"), wrap);
                }
                else
                {
                    bool omit = GUILayout.Toggle(session.OmitInterior, global::KSP.Localization.Localizer.Format("#PartSculptor_Remove_IVA_keep_crew_capa"));
                    if (omit != session.OmitInterior)
                    {
                        session.OmitInterior = omit;
                        WeldRemovalOptionsChanged();
                    }
                    if (crewTotal > 0 && draft.Hatches.Count == 0)
                    {
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Crew_will_have_no_accessi"), warning);
                    }

                    if (crewTotal > 0 && (session.OmitInterior || interiors.Count == 0))
                    {
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Crew_capacity_retained_wi"), warning);
                    }

                    if (weldFreeIVAInstalled && WeldSettings.WarnFreeIVA)
                    {
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_FreeIVA_support_is_experi"), warning);
                    }

                    if (!session.OmitInterior && interiors.Count > 0)
                    {
                        if (interiors.Count > 1)
                        {
                            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Only_one_IVA_can_be_retai"), warning);
                        }

                        int current = interiors.FindIndex(pair => pair.Key == session.InteriorSource);
                        current = current < 0 ? 0 : Math.Min(interiors.Count - 1, current + session.InteriorIndex);
                        int pick = GUILayout.SelectionGrid(current, interiors.Select(pair => pair.Key.partInfo.title + " — " + pair.Value.GetValue("name")).ToArray(), 1);
                        if (pick >= 0 && pick != current)
                        {
                            session.InteriorSource = interiors[pick].Key;
                            session.InteriorIndex = interiors.Take(pick).Count(pair => pair.Key == session.InteriorSource);
                            WeldRemovalOptionsChanged();
                        }
                    }
                    DrawWeldHatches(wrap);
                }
            }
            if (draft.HasInventory || session.IgnoredModules.Contains(WeldRules.InventoryModuleName) || focusSection == Section.Inventory)
            {
                bool removed = session.IgnoredModules.Contains(WeldRules.InventoryModuleName);
                string largest = draft.LargestInventory;
                string combined = draft.CombinedInventory;
                if (Fold(Section.Inventory, "Inventory", session.RemoveFunctionality || removed ? "Removed" : session.SumInventories ? combined : largest))
                {
                    if (session.RemoveFunctionality)
                    {
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Static_snapshots_omit_inv"), wrap);
                    }
                    else
                    {
                        int mode = removed ? 2 : session.SumInventories ? 1 : 0;
                        int choice = GUILayout.SelectionGrid(mode, new[] { "Use largest single inventory — " + largest,
                            "Merge welded cargo volumes — " + combined, "Remove inventory functionality" }, 1);
                        if (choice != mode)
                        {
                            if (choice == 2)
                            {
                                session.IgnoredModules.Add(WeldRules.InventoryModuleName);
                            }
                            else
                            {
                                session.IgnoredModules.Remove(WeldRules.InventoryModuleName);
                            }

                            session.SumInventories = choice == 1;
                            WeldModuleIgnoreChanged();
                        }
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_The_exported_inventory_st"), wrap);
                    }
                }
            }
            if ((solarRows.Count > 0 || focusSection == Section.Solar) && Fold(Section.Solar, "Solar panels", Math.Max(0, solarRows.Count - 1) + " panels", 0, solarWarnings))
            {
                bool solarShow = GUILayout.Toggle(session.IncludeSolarForShow, "Include unsupported deployable solar panels for show (no functionality)");
                if (solarShow != session.IncludeSolarForShow)
                {
                    session.IncludeSolarForShow = solarShow;
                    session.Invalidate();
                    ClearPreview();
                    confirmWeldWarning = false;
                    RefreshWeldCache();
                }
                // Hidden tracking panels still need a way back into the candidate list.
                bool hasAnimatedSolar = draft.HasAnimatedSolar || hiddenAnimatedSolar;
                if (hasAnimatedSolar)
                {
                    bool freezeEnabled = GUI.enabled;
                    GUI.enabled = freezeEnabled && WeldRules.AllowSolarFreeze;
                    bool freeze = GUILayout.Toggle(WeldRules.AllowSolarFreeze && session.FreezeSolarPanels, global::KSP.Localization.Localizer.Format("#PartSculptor_Treat_animated_solar_pane"));
                    GUI.enabled = freezeEnabled;
                    GUILayout.Label(WeldRules.AllowSolarFreeze ?
                        global::KSP.Localization.Localizer.Format("#PartSculptor_Fully_extend_the_panels_i") :
                        global::KSP.Localization.Localizer.Format("#PartSculptor_Static_solar_conversion_i"), wrap);
                    if (freeze != session.FreezeSolarPanels)
                    {
                        session.FreezeSolarPanels = freeze;
                        session.Invalidate();
                        ClearPreview();
                        confirmWeldWarning = false;
                        RefreshWeldCache();
                    }
                }

                foreach (string line in solarRows)
                {
                    GUILayout.Label(line, wrap);
                }
            }
            if ((specialRows.Count > 0 || hasCompounds || hasSeparators || session.KeepSeparators || focusSection == Section.Special) &&
                Fold(Section.Special, "Special parts and static geometry", specialRows.Count + " affected • " +
                    (session.SelectedParts.Count - parts.Count) + " excluded", (needCompound ? 1 : 0) + (wheelError ? 1 : 0)))
            {
                if (hasCompounds)
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Compound_parts_struts_and"), wrap);
                    bool? choice = session.IncludeCompoundParts;
                    bool showChosen = GUILayout.Toggle(session.IncludeCompoundParts == true, global::KSP.Localization.Localizer.Format("#PartSculptor_Include_them_for_show"));
                    bool removeChosen = GUILayout.Toggle(session.IncludeCompoundParts == false, global::KSP.Localization.Localizer.Format("#PartSculptor_Remove_them_from_the_weld"));
                    if (session.IncludeCompoundParts != true && showChosen)
                    {
                        choice = true;
                    }

                    if (session.IncludeCompoundParts != false && removeChosen)
                    {
                        choice = false;
                    }

                    if (choice != session.IncludeCompoundParts)
                    {
                        session.IncludeCompoundParts = choice;
                        session.Invalidate();
                        confirmWeldWarning = false;
                        UpdateWeldSelection(new HashSet<Part>(session.SelectedParts));
                    }
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Visual_only_inclusion_fre"), wrap);
                }
                // Shared static inclusion choice: separators and wheel-module removal.
                {
                    bool? separatorChoice = session.IncludeSeparators;
                    if (hasSeparators)
                    {
                        bool keep = GUILayout.Toggle(session.IncludeSeparators == true, global::KSP.Localization.Localizer.Format("#PartSculptor_Include_engine_plates_dec"));
                        bool remove = GUILayout.Toggle(session.IncludeSeparators == false, global::KSP.Localization.Localizer.Format("#PartSculptor_Remove_engine_plates_deco"));
                        if (keep && session.IncludeSeparators != true)
                        {
                            separatorChoice = true;
                        }

                        if (remove && session.IncludeSeparators != false)
                        {
                            separatorChoice = false;
                        }
                    }
                    else if (draft.HasWheels)
                    {
                        bool staticGear = GUILayout.Toggle(session.KeepSeparators, global::KSP.Localization.Localizer.Format("#PartSculptor_Include_wheels_and_landin"));
                        if (staticGear != session.KeepSeparators)
                        {
                            separatorChoice = staticGear;
                        }
                    }
                    if (separatorChoice != session.IncludeSeparators)
                    {
                        session.IncludeSeparators = separatorChoice;
                        session.Invalidate();
                        ClearPreview();
                        confirmWeldWarning = false;
                        UpdateWeldSelection(new HashSet<Part>(session.SelectedParts));
                    }
                    if (hasSeparators)
                    {
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Removal_excludes_branches"), wrap);
                    }

                    if (draft.HasWheels)
                    {
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Wheels_and_landing_gear_a"), wrap);
                    }
                }

                foreach (string line in specialRows)
                {
                    GUILayout.Label(line, wrap);
                }
            }
            if (Fold(Section.Fuel, "Fuel Switch Configurator", fuelSummary, 0, session.FuelSwitchConfig != null && weldModulesError != null ? 1 : 0))
            {
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(20);
                    using (new GUILayout.VerticalScope(Styles.insetStyle, GUILayout.Width(boxWidth)))
                    {
                        if (session.RemoveFunctionality)
                        {
                            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Fuel_switching_requires_a"), warning);
                        }
                        else if (session.EditedConfig != null)
                        {
                            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Reset_manual_preview_edit"), warning);
                        }
                        else if (!canFuel)
                        {
                            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Resolve_selection_and_val"), warning);
                        }

                        using (new GUILayout.HorizontalScope())
                        {
                            string openLabel = "Open Fuel Switch Configurator",
                                refreshLabel = "Refresh current configuration";
                            float actionWidth, actionHeight;
                            var actionStyle = WeldActionStyle(openLabel, refreshLabel, out actionWidth, out actionHeight);
                            bool enabled = GUI.enabled;
                            GUI.enabled = enabled && canFuel && session.EditedConfig == null;
                            GUILayout.FlexibleSpace();
                            if (GUILayout.Button(openLabel, actionStyle, GUILayout.Width(actionWidth), GUILayout.Height(actionHeight)))
                            {
                                OpenWeldFuelConfig();
                            }

                            GUI.enabled = enabled;
                            GUILayout.FlexibleSpace();
                            if (GUILayout.Button(refreshLabel, actionStyle, GUILayout.Width(actionWidth), GUILayout.Height(actionHeight)))
                            {
                                RequestWeldRefresh();
                            }

                            GUILayout.FlexibleSpace();

                        }
                        if (weldModulesError != null)
                        {
                            GUILayout.Label(weldModulesError, warning);
                        }

                        GUILayout.Label(weldModulesError == null ? global::KSP.Localization.Localizer.Format("#PartSculptor_Current_fuel_configuratio") : global::KSP.Localization.Localizer.Format("#PartSculptor_Configuration_unavailable"), wrap);
                        using (new GUILayout.VerticalScope(GUI.skin.box, GUILayout.ExpandWidth(true)))
                        {
                            GUILayout.Label(fuelContents ?? "No configuration available.", wrap);
                        }

                        if (session.FuelSwitchConfig != null && GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Remove_saved_welded_fuel_")))
                        {
                            session.FuelSwitchConfig = weldFuelSnapshot = session.FuelBasis = weldFuelDisplay = null;
                            WeldModuleIgnoreChanged();
                            ClearPreview();
                        }
                    }
                }
            }
            if (Fold(Section.Advanced, "Advanced settings", WeldSettings.MatchesAdvancedDefaults(session) ? "Defaults" : "Custom"))
            {
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(20);
                    using (new GUILayout.VerticalScope(Styles.insetStyle, GUILayout.Width(boxWidth)))
                    {
                        GUILayout.Label("Export report • " + WeldConfigBasis(), wrap);
                        bool comments = GUILayout.Toggle(session.ReportComments, global::KSP.Localization.Localizer.Format("#PartSculptor_Preserve_original_configu"));
                        bool warnings = GUILayout.Toggle(session.ReportWarnings, global::KSP.Localization.Localizer.Format("#PartSculptor_Include_welding_warnings_"));
                        bool sources = GUILayout.Toggle(session.ReportSources, global::KSP.Localization.Localizer.Format("#PartSculptor_Include_source_part_infor"));
                        bool rcs = GUILayout.Toggle(session.LogRcs, new GUIContent("Enable RCS diagnostic logging on export and in flight", global::KSP.Localization.Localizer.Format("#PartSculptor_WeldLogRcsTooltip")));
                        if (comments != session.ReportComments || warnings != session.ReportWarnings || sources != session.ReportSources || rcs != session.LogRcs)
                        {
                            session.ReportComments = comments;
                            session.ReportWarnings = warnings;
                            session.ReportSources = sources;
                            session.LogRcs = rcs;
                            WeldModuleIgnoreChanged();
                        }
                        session.LogDetails = GUILayout.Toggle(session.LogDetails, new GUIContent("Detailed welding logging", global::KSP.Localization.Localizer.Format("#PartSculptor_WeldLogDetailsTooltip")));
                        session.LogAnimations = GUILayout.Toggle(session.LogAnimations, new GUIContent("Animation diagnostic logging", global::KSP.Localization.Localizer.Format("#PartSculptor_WeldLogAnimationsTooltip")));
                        session.LogSolar = GUILayout.Toggle(session.LogSolar, new GUIContent("Solar panel diagnostic logging", global::KSP.Localization.Localizer.Format("#PartSculptor_WeldLogSolarTooltip")));
                        session.LogColliders = GUILayout.Toggle(session.LogColliders, new GUIContent("Collider diagnostic logging", global::KSP.Localization.Localizer.Format("#PartSculptor_WeldLogCollidersTooltip")));
                        if (weldRequiresPatchedConfig)
                        {
                            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_ReStock_requires_the_load"), wrap);
                        }

                        if (!string.IsNullOrEmpty(weldExperimentalModuleWarnings))
                        {
                            GUILayout.Label(weldExperimentalModuleWarnings, warning);
                        }

                        if (!string.IsNullOrEmpty(weldModuleWarnings))
                        {
                            GUILayout.Label(weldModuleWarnings, wrap);
                        }

                        if (!session.ReportWarnings)
                        {
                            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Enable_the_warning_report"), wrap);
                        }

                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Transform_animation_and_e"), wrap);
                        GUILayout.Label(string.IsNullOrEmpty(geometryNotes) ? global::KSP.Localization.Localizer.Format("#PartSculptor_No_binding_changes_availa") : geometryNotes, wrap);
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Collider_checks_run_durin"), wrap);
                        using (new GUILayout.HorizontalScope())
                        {
                            const string advancedLabel = "Reset advanced settings", allLabel = "Reset all weld settings";
                            float actionWidth, actionHeight;
                            var actionStyle = WeldActionStyle(advancedLabel, allLabel, out actionWidth, out actionHeight);
                            GUILayout.FlexibleSpace();
                            if (GUILayout.Button(advancedLabel, actionStyle, GUILayout.Width(actionWidth), GUILayout.Height(actionHeight)))
                            {
                                ResetAdvanced();
                                WeldModuleIgnoreChanged();
                            }
                            GUILayout.FlexibleSpace();
                            if (GUILayout.Button(allLabel, actionStyle, GUILayout.Width(actionWidth), GUILayout.Height(actionHeight)))
                            {
                                resetConfirm = true;
                            }

                            GUILayout.FlexibleSpace();
                        }
                        if (resetConfirm)
                        {
                            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Discard_module_choices_fu"), warning);
                            if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Confirm_reset")))
                            {
                                resetPending = true;
                            }

                            if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Cancel_reset")))
                            {
                                resetConfirm = false;
                            }
                        }
                    }
                }
            }
        }

        private const float WeldStatusHeight = 26f;

        private static void DrawWeldStatus(int included, int errors, int warnings, bool needsConfirmation)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            bool current = !weldModulesDirty && weldModules != null && weldModulesRevision == session.Revision &&
                session.Plan.SessionRevision == session.Revision;
            string modules = current && weldModules.HasFinal ? weldModules.Rows.Sum(r => r.Final).ToString() : "—";
            string state = !current ? "Updating…" : errors > 0 ? "Review Errors" :
                !weldModules.HasFinal || session.Plan == null || !session.Plan.CanExport ? "Review Settings" : needsConfirmation ? "Confirm Warning" : "Ready to Weld";
            var items = new[] { new GUIContent(included + "/" + weldPhysicalParts.Count + " Parts"),
                new GUIContent(modules + " Modules"), new GUIContent(errors + (errors == 1 ? " Error" : " Errors")),
                new GUIContent(warnings + (warnings == 1 ? " Warning" : " Warnings")), new GUIContent(state) };
            var style = Styles.weldStatusStyle;

            Rect bar = new Rect(Padding, window.height - WeldStatusHeight - 2f, window.width - 2f * Padding - WeldResizeGrip, WeldStatusHeight);
            GUIContent divider = new GUIContent("|");
            float width;
            const float marker = 14f;
            do
            {
                width = items.Sum(item => style.CalcSize(item).x) + 2f * marker + 4f * style.CalcSize(divider).x;
                if (width + 24f <= bar.width || style.fontSize <= 10)
                {
                    break;
                }

                --style.fontSize;
            } while (true);
            float gap = Mathf.Clamp((bar.width - width) / 8f, 0f, 12f);
            float x = bar.x + Mathf.Max(0f, (bar.width - width - 8f * gap) / 2f);
            var old = GUI.color;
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

        // Preserve the same compatibility answers for all IMGUI events of a review.
        private static string controlSurfaceError, solarPoseError;
        private static bool hatchError, parachuteError, wheelError, deployableError;

        private static void DrawWeld(int id)
        {
            if (Event.current.type == EventType.Layout && resetPending)
            {
                ResetSettings();
            }

            DrawWeldResizeGrip();
            // Bind all panes to one snapshot before the first selection row is drawn.
            // An input event can invalidate it, but the next Layout changes the control tree.
            if (session.Plan == null || (Event.current.type == EventType.Layout &&
                (weldModulesDirty || weldModules == null || weldModulesRevision != session.Revision) && WeldBuildDue()))
            {
                RefreshWeldModules();
            }

            var draft = session.Plan;
            // Defer changes to Layout to keep IMGUI control IDs and scroll views stable.
            if (Event.current.type == EventType.Layout && requestedWeldTab.HasValue)
            {
                if (requestedWeldTab.Value == WeldTab.Instructions)
                {
                    weldReturnTab = weldTab;
                }

                weldTab = requestedWeldTab.Value;
                if (weldTab != WeldTab.PartSelection)
                {
                    RestoreWeldHighlights();
                    weldDisplayRevision = -1;
                }
                requestedWeldTab = null;
                if (weldTab != WeldTab.Settings)
                {
                    focusSection = null;
                }

                if (weldTab == WeldTab.Instructions)
                {
                    weldInstructionLines = null;
                }
            }
            if (Event.current.type == EventType.Layout && requestedAdvancedWeldWarnings.HasValue)
            {
                showAdvancedWeldWarnings = requestedAdvancedWeldWarnings.Value;
                requestedAdvancedWeldWarnings = null;
            }
            if (showWeldHelpButton && WindowCloseButton.DrawHelp())
            {
                requestedWeldTab = weldTab == WeldTab.Instructions ? weldReturnTab : WeldTab.Instructions;
            }
            // Help has its own scroll position outside the tab grid.
            string[] tabLabels = weldVisibleTabLabels;
            int tabIndex = Array.IndexOf(weldVisibleTabs, weldTab);
            int tabColumns = window.width < 100f * tabLabels.Length ? 4 : tabLabels.Length;
            int tabRows = (tabLabels.Length + tabColumns - 1) / tabColumns;
            float tabsHeight = tabRows == 1 ? 42f : 36f * tabRows;

            var tabStyle = Styles.tabStyle;

            int tab = GUI.SelectionGrid(new Rect(Padding, TitleHeight, window.width - 2f * Padding, tabsHeight),
                tabIndex, tabLabels, tabColumns, tabStyle);
            if (tab >= 0 && tab < weldVisibleTabs.Length && weldVisibleTabs[tab] != weldTab)
            {
                requestedWeldTab = weldVisibleTabs[tab];
            }

            Rect body = new Rect(Padding, TitleHeight + tabsHeight + 4f, window.width - 2f * Padding,
                Mathf.Max(1f, window.height - TitleHeight - tabsHeight - 4f - FooterHeight - WeldStatusHeight));
            GUILayout.BeginArea(body);
            weldTabScroll[(int)weldTab] = GUILayout.BeginScrollView(weldTabScroll[(int)weldTab], GUILayout.ExpandHeight(true));
            var wrap = Styles.labelWrap;
            var warning = Styles.warningWrap;
            warning.normal.textColor = Color.yellow;
            HashSet<Part> redParts = new HashSet<Part>();
            HashSet<Part> yellowParts = new HashSet<Part>();
            string error = WeldNameError();
            string titleError = WeldedPartExporter.WeldTitleError(session.PartTitle);
            if (weldTab == WeldTab.PartSelection)
            {
                DrawPartSelection(wrap);
            }

            if (weldTab == WeldTab.ModWarnings)
            {
                DrawWeldModWarnings(wrap, warning);
            }

            if (weldTab == WeldTab.Instructions)
            {
                DrawWeldInstructions(wrap);
            }

            bool hasCompounds = draft.Selection.Compounds.Count != 0;
            bool hasSeparators = draft.Selection.Separators.Count != 0;
            var effectiveSelection = draft.IncludedParts;
            if (weldTab == WeldTab.PartSelection)
            {
                GUILayout.Label("Parts to weld after options: " + effectiveSelection.Count, wrap);
                GUILayout.Space(8f);
                GUILayout.Label("Excluded parts (" + weldExcludedRows.Count + ")", wrap);
                foreach (string row in weldExcludedRows)
                {
                    GUILayout.Label(row, wrap);
                }
            }
            if (weldTab == WeldTab.Weld)
            {
                GUILayout.Label(draft.PartTitle + " (" + draft.PartName + ")", wrap);
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Manage_welded_parts"), GUILayout.Width(300)))
                    {
                        WeldedPartsWindow.Open();
                    }

                    GUILayout.FlexibleSpace();
                }
                GUILayout.Label("Output: GameData/" + PartExportPaths.WeldExportDirectory + "/" + (error == null ? session.PartName : "<part-name>"), wrap);
            }
            bool hasFunctionality = WeldSettings.NeedsWarningAcknowledgment(session.UseOriginalConfig, weldFeatures,
                weldModuleWarnings, weldExperimentalModuleWarnings);
            // Refresh the review only when its plan or an external error changes.
            // Filtering, tab selection and scroll position do not change diagnostics.
            string failure = failed ? status : null;
            if (Event.current.type == EventType.Layout &&
                (reviewedPlan != session.Plan || reviewedFailure != failure || reviewedNameError != error))
            {
                controlSurfaceError = session.RemoveFunctionality ? null : WeldedPartExporter.WeldControlSurfaceSelectionError(effectiveSelection, WeldExclusions);
                solarPoseError = !session.RemoveFunctionality && session.FreezeSolarPanels ? effectiveSelection.Select(p => WeldedPartExporter.FrozenSolarError(p, WeldExclusions)).FirstOrDefault(e => e != null) : null;
                hatchError = !RemoveWeldIVAAndCrew && draft.Hatches.Count != 0 && !StaticMuWriter.CanExportWeldHatch(session.SelectedHatch);
                parachuteError = !session.RemoveFunctionality && effectiveSelection.Any(p => WeldedPartExporter.HasWeldParachute(p, WeldExclusions));
                wheelError = !session.RemoveFunctionality && !session.KeepSeparators && effectiveSelection.Any(p => WeldedPartExporter.HasWeldWheel(p, WeldExclusions));
                deployableError = !session.RemoveFunctionality && effectiveSelection.Any(p => !WeldedPartExporter.HasWeldVisualOnlyPart(p) && WeldedPartExporter.HasWeldDeployable(p, session.FreezeSolarPanels, WeldExclusions));
                session.Plan.ClearDiagnostics();
                if (session.UseOriginalConfig && WeldSettings.WarnOriginalConfig)
                {
                    RecordDiagnostic("yellow:original", WeldedPartExporter.WeldOriginalMeshWarning +
                        " Original configs may contain different modules or conditional nodes. Review the preview carefully; a missing literal PART blocks export in this mode. ModuleManager will still process the new part on restart.");
                }

                if (hasCompounds)
                {
                    RecordDiagnostic("yellow:compound", WeldedPartExporter.WeldCompoundChoiceWarning,
                        draft.Selection.Compounds);
                }

                if (hasSeparators)
                {
                    RecordDiagnostic("yellow:separator", draft.Selection.NeedSeparator ? "Choose how to handle separators in Weld Settings." : session.KeepSeparators ? WeldedPartExporter.WeldSeparatorChoiceWarning : "Engine plates, decouplers, separators and disconnected branches will be excluded. Enable inclusion in Weld Settings to retain them without functionality.",
                        draft.Selection.Separators);
                }

                if (session.IncludeSeparators == false && WeldedPartExporter.HasWeldSeparator(session.ReferencePart))
                {
                    RecordDiagnostic("yellow:separator-reference", "Reopen welding with a different reference part to remove this reference.");
                }

                if (session.IncludeCompoundParts == false && WeldedPartExporter.HasWeldCompound(session.ReferencePart))
                {
                    RecordDiagnostic("yellow:compound-reference", "The reference is a compound part. Reopen welding with a non-compound reference to remove it.");
                }

                if (weldFeatures != WeldFeatures.None)
                {
                    // Each feature has its own actual affected parts, not the union of all yellow warnings.
                    foreach (var feature in weldYellowWarningGroups.OrderBy(pair => (int)pair.Key))
                    {
                        if (WeldSettings.VisibleWarningFeatures(feature.Key) != WeldFeatures.None)
                        {
                            RecordDiagnostic("yellow:feature:" + feature.Key, WarningPanelText(WeldedPartExporter.WeldWarning(feature.Key, session.RemoveFunctionality, weldUnmappedModules, session.KeepIVAAndCrew)), feature.Value,
                                allowDeselection: RemoveWeldIVAAndCrew || feature.Key != WeldFeatures.Crew);
                        }
                    }
                }
                foreach (var group in weldExperimentalWarningGroups)
                {
                    int newline = group.Key.IndexOf('\n');
                    string heading = group.Key.Substring(0, newline);
                    string count = group.Value.Count > 1 ? " (" + group.Value.Count + " parts)" : "";
                    foreach (string reason in group.Key.Substring(newline + 1).Split('\n'))
                    {
                        RecordDiagnostic("yellow:module:" + group.Key + "\nreason:" + reason, heading + count + "\n" + WarningPanelText(reason), group.Value);
                    }
                }
                RecordDiagnostic("red:name", error);
                RecordDiagnostic("red:title", titleError);
                if (effectiveSelection.Count < WeldSettings.MinimumParts || !effectiveSelection.Contains(session.ReferencePart))
                {
                    RecordDiagnostic("red:selection", "Select at least " + WeldSettings.MinimumParts + " connected parts after exclusions. Check Part Selection and Weld Settings.");
                }

                if (draft.Selection.NeedSeparator)
                {
                    RecordDiagnostic("red:separator-choice", "Choose whether to include or remove engine plates, decouplers and separators in Weld Settings.");
                }

                if (draft.Selection.NeedCompound)
                {
                    RecordDiagnostic("red:compound-choice", "Choose whether to include or remove compound parts in Weld Settings.");
                }

                if (hatchError)
                {
                    RecordDiagnostic("red:hatch", draft.ReferenceHatch != null ? "Cannot retain reference hatch: " + StaticMuWriter.WeldHatchLabel(draft.ReferenceHatch, session.Candidates) : "Select an exportable hatch in Weld Settings before previewing or exporting.");
                }

                if (weldEngineError != null)
                {
                    RecordDiagnostic("red:engine", weldEngineError,
                    effectiveSelection.Where(p => weldIncompatibleEngines.Contains(p)));
                }

                if (controlSurfaceError != null)
                {
                    RecordDiagnostic("red:control-surface", controlSurfaceError,
                    effectiveSelection.Where(p => WeldedPartExporter.CountWeldControlSurfaces(p, WeldExclusions) != 0));
                }

                if (solarPoseError != null)
                {
                    RecordDiagnostic("red:solar-pose", solarPoseError,
                    effectiveSelection.Where(p => WeldedPartExporter.FrozenSolarError(p, WeldExclusions) != null));
                }

                if (parachuteError)
                {
                    RecordDiagnostic("red:parachute", WeldedPartExporter.WeldParachuteError,
                        effectiveSelection.Where(p => WeldedPartExporter.HasWeldParachute(p, WeldExclusions)));
                }
                if (wheelError)
                {
                    RecordDiagnostic("red:wheel", WeldedPartExporter.WeldWheelError,
                        effectiveSelection.Where(p => WeldedPartExporter.HasWeldWheel(p, WeldExclusions)));
                }

                if (deployableError)
                {
                    RecordDiagnostic("red:deployable", "Unsupported functional deployable controller on: " + string.Join(", ", effectiveSelection.Where(p => WeldedPartExporter.HasWeldDeployable(p, session.FreezeSolarPanels, WeldExclusions)).Select(p => p.partInfo.name).ToArray()),
                        effectiveSelection.Where(p => WeldedPartExporter.HasWeldDeployable(p, session.FreezeSolarPanels, WeldExclusions)));
                }
                foreach (var group in weldRedWarningGroups)
                {
                    int newline = group.Key.IndexOf('\n');
                    string heading = group.Key.Substring(0, newline);
                    string count = group.Value.Count > 1 ? " (" + group.Value.Count + " parts)" : "";
                    // One toggle per warning reason, with the original grouped part heading.
                    foreach (string reason in group.Key.Substring(newline + 1).Split('\n'))
                    {
                        RecordDiagnostic("red:module:" + group.Key + "\nreason:" + reason, heading + count + "\n" + WarningPanelText(reason), group.Value);
                    }
                }
                // Preserve build errors across redraws. Prefer an existing interactive
                // row when it already explains the same selection or validation issue.
                foreach (var issue in session.Plan.BuildDiagnostics)
                {
                    if (issue.AffectedParts.Count > 0 && issue.AffectedParts.All(p => !p.Included) && issue.AffectedParts.All(p => !p.IsReferencePart))
                    {
                        continue;
                    }
                    if (session.Plan.Diagnostics.Any(d => d.Message == issue.Message ||
                        (d.Code == "red:selection" && (issue.Code == "PLAN002" || issue.Code == "PLAN003" || issue.Code == "PLAN007")) ||
                        (d.Code == "red:hatch" && issue.Code == "HATCH001")))
                    {
                        continue;
                    }

                    session.Plan.AddDiagnostic(issue);
                }
                if (failed && !string.IsNullOrEmpty(status))
                {
                    RecordDiagnostic("red:status", status);
                }

                RecordModuleDiagnostics();
                session.Plan.UpdateState(session.Revision, weldModules.HasFinal);
                reviewedPlan = session.Plan;
                reviewedFailure = failure;
                reviewedNameError = error;
            }
            int errors = session.Plan.ReviewErrorCount;
            int warnings = session.Plan.WarningCount;
            if (weldTab == WeldTab.Settings)
            {
                DrawSettings(wrap, warning, effectiveSelection, hasCompounds, hasSeparators, hatchError, wheelError,
                    draft.CanConfigureFuel && error == null && titleError == null, error, titleError);
            }

            if (weldTab == WeldTab.Warnings || weldTab == WeldTab.Errors)
            {
                bool yellow = weldTab == WeldTab.Warnings;
                if (yellow)
                {
                    bool advanced = GUILayout.Toggle(showAdvancedWeldWarnings, global::KSP.Localization.Localizer.Format("#PartSculptor_Advanced"));
                    if (advanced != showAdvancedWeldWarnings)
                    {
                        requestedAdvancedWeldWarnings = advanced;
                    }
                }
                else
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Parts_listed_here_cannot_"), wrap);
                    if (failed && GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Dismiss_last_operation_er")))
                    {
                        failed = false;
                        status = "";
                        RequestWeldRefresh();
                    }
                }
                List<Action> deferredToggles = new List<Action>();
                var affected = yellow ? yellowParts : redParts;
                var severity = yellow ? WeldSeverity.Warning : WeldSeverity.Error;
                foreach (var diagnostic in session.Plan.Diagnostics)
                {
                    if (diagnostic.ModuleDetail || diagnostic.Severity != severity ||
                        (yellow && diagnostic.Advanced && !showAdvancedWeldWarnings))
                    {
                        continue;
                    }

                    var style = yellow ? warning : Styles.invalidNameStyle; // InvalidNameStyle(wrap);
                    if (diagnostic.Code == "red:deployable" || diagnostic.Code == "red:parachute")
                    {
                        style = Styles.internalOverwriteWordWrapError;
                    }
                    DrawWeldWarning(diagnostic.Code, diagnostic.Message, style,
                        diagnostic.AffectedParts.Select(p => p.Part), affected,
                        diagnostic.CanDeselectPart, deferredToggles);
                }
                foreach (var drawToggle in deferredToggles)
                {
                    drawToggle();
                }

                if (!yellow && errors != 0)
                {
                    DrawWarningDeselection("Deselect toggled parts with red warnings", redParts, wrap);
                }
                else if (!yellow)
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_No_red_warnings_or_errors"), wrap);
                }
                else if (deferredToggles.Count != 0)
                {
                    DrawWarningDeselection("Deselect toggled parts with yellow warnings", yellowParts, wrap);
                }
                else if (!showAdvancedWeldWarnings)
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_No_selectable_yellow_warn"), wrap);
                }
                else if (warnings == 0)
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_No_yellow_warnings"), wrap);
                }
            }
            if (weldTab == WeldTab.Weld)
            {
                // Report failed and pending welds too. Wait for the reviewed revision.
                bool reportEnabled = GUI.enabled;
                GUI.enabled = reportEnabled && draft == reviewedPlan && draft.SessionRevision == session.Revision &&
                    draft.State != WeldPlanState.Stale && !weldCacheDirty && !weldModulesDirty;
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Preview_Weld_Report"), GUILayout.Width(300)))
                    {
                        reportPreview = new WeldReportPreview(draft);
                        requestedPreview = true;
                    }
                    GUILayout.FlexibleSpace();
                }
                GUI.enabled = reportEnabled;
                GUILayout.Label(outputStats, wrap);
                GUILayout.Label("Fuel setup — " + fuelSummary, wrap);
                if (draft.Resources.Count > 0)
                {
                    GUILayout.Label("Initial resource capacity " + WeldNumber(draft.ResourceCapacityLiters) + " L", wrap);
                }

                if (weldModulesError != null)
                {
                    GUILayout.Label(weldModulesError, warning);
                }

                GUILayout.Label("Parts to weld: " + effectiveSelection.Count + " (minimum " + WeldSettings.MinimumParts + ").", wrap);
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Geometry_mass_cost_and_re"), wrap);
                if (hasFunctionality)
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Review_the_Warnings_and_E"), wrap);
                }

                if (!draft.CanExport)
                {
                    GUILayout.Label(draft.CanPreview ? global::KSP.Localization.Localizer.Format("#PartSculptor_Export_is_unavailable_Rev") :
                        global::KSP.Localization.Localizer.Format("#PartSculptor_Config_preview_and_export"), wrap);
                }

                bool warningEnabled = GUI.enabled;
                GUI.enabled = warningEnabled && hasFunctionality;
                confirmWeldWarning = GUILayout.Toggle(hasFunctionality && confirmWeldWarning, global::KSP.Localization.Localizer.Format("#PartSculptor_I_understand_the_weld_war"));
                GUI.enabled = warningEnabled;
                if (session.EditedConfig != null)
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Saved_config_edits_will_b_DUP1"), wrap);
                }
            }
            // The Mod Warnings tab already explains the installed ReStock config requirement.
            if (!string.IsNullOrEmpty(status) && !failed &&
                (weldTab != WeldTab.ModWarnings || status != WeldReStockInstalledStatus))
            {
                GUILayout.Label(status, wrap);
            }

            if (failed && weldTab != WeldTab.Errors)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_See_Errors_for_the_last_o"), wrap);
            }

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
                    bool acknowledged = (!hasFunctionality || confirmWeldWarning);
                    GUI.enabled = enabled && acknowledged && draft.CanPreview;
                    if (GUI.Button(new Rect(Padding, y, w, h), global::KSP.Localization.Localizer.Format("#PartSculptor_Preview_config")))
                    {
                        OpenPreview();
                    }

                    GUI.enabled = enabled && acknowledged && draft.CanExport && draft.SessionRevision == session.Revision;
                    if (GUI.Button(new Rect(2f * Padding + w, y, w, h), global::KSP.Localization.Localizer.Format("#PartSculptor_Export_welded_part")))
                    {
                        try
                        {
                            RefreshWeldCache();
                            ValidateWeldWarning();
                            if (session.EditedConfig != null && session.SavedRevision != session.Revision)
                            {
                                throw new InvalidOperationException("Weld selection or settings changed. Reopen Preview config, reset to generated and review your edits.");
                            }

                            weldOmissions = CollectWeldOmissions();
                            if (!WeldSettings.NeedsExcludedPartConfirmation(weldOmissions.Count))
                            {
                                FinishWeldExport();
                            }
                            else
                            {
                                weldConfirmationRevision = session.Revision;
                                weldConfirmationScroll = Vector2.zero;
                                requestedWeldConfirmation = true;
                            }
                        }
                        catch (Exception ex) { failed = true; status = ex.Message; ScaleDebug.RestoreWarning("Part weld failed: " + ex); }
                        if (failed)
                        {
                            requestedWeldTab = WeldTab.Errors;
                        }
                    }
                }
                finally { GUI.enabled = enabled; }
            }
            float closeWidth = weldTab == WeldTab.Weld ? w : Mathf.Min(160f, window.width - 2f * Padding - WeldResizeGrip);
            if (GUI.Button(new Rect(window.width - Padding - WeldResizeGrip - closeWidth, y, closeWidth, h), global::KSP.Localization.Localizer.Format("#PartSculptor_Close")) | WindowCloseButton.Draw(window))
            {
                owner = null;
                ClearPreview();
                ClearWeldCache();
            }
            if (Event.current.type == EventType.Repaint && !string.IsNullOrEmpty(GUI.tooltip))
            {
                string tooltip = GUI.tooltip;
                var style = OpaqueTooltip.BoxStyle(GUI.skin.box);
                var content = new GUIContent(tooltip);
                float tipWidth = Mathf.Min(320f, window.width - 2f * Padding);
                float tipHeight = style.CalcHeight(content, tipWidth);
                Vector2 mouse = Event.current.mousePosition;
                float tipX = Mathf.Clamp(mouse.x + 16f, Padding, Mathf.Max(Padding, window.width - tipWidth - Padding));
                float tipY = mouse.y + 18f;
                if (tipY + tipHeight > window.height - Padding) tipY = mouse.y - tipHeight - 8f;
                tipY = Mathf.Clamp(tipY, Padding, Mathf.Max(Padding, window.height - tipHeight - Padding));
                OpaqueTooltip.DrawPrepared(new Rect(tipX, tipY, tipWidth, tipHeight), content, style);
            }
            // Draw last so buttons, fields, scrollbars and the resize grip take priority.
            GUI.DragWindow();
        }

        private static void DrawWeldConfirmation(int id)
        {
            var wrap = Styles.weldConfirmationStyle;

            GUILayout.BeginArea(new Rect(Padding, TitleHeight, window.width - 2f * Padding,
                Mathf.Max(1f, window.height - TitleHeight - FooterHeight)));
            GUILayout.Label("Parts to weld: " + session.Plan.IncludedParts.Count + "    Excluded parts: " + weldOmissions.Count, wrap);
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_The_following_parts_will_"), wrap);
            weldConfirmationScroll = GUILayout.BeginScrollView(weldConfirmationScroll, GUILayout.ExpandHeight(true));
            if (weldOmissions.Count == 0)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_No_excluded_parts"), wrap);
            }

            foreach (string line in weldOmissions.Values)
            {
                GUILayout.Label(line, wrap);
            }

            GUILayout.EndScrollView();
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Continue_with_welding"), wrap);
            GUILayout.EndArea();
            float y = window.height - FooterHeight + 5f, h = FooterHeight - 12f;
            float w = Mathf.Max(1f, (window.width - 3f * Padding) / 2f);
            if (GUI.Button(new Rect(Padding, y, w, h), global::KSP.Localization.Localizer.Format("#PartSculptor_Continue_welding")))
            {
                try
                {
                    RefreshWeldCache();
                    ValidateWeldWarning();
                    var current = CollectWeldOmissions();
                    if (weldConfirmationRevision != session.Revision || current.Count != weldOmissions.Count ||
                        current.Any(pair => !weldOmissions.TryGetValue(pair.Key, out string previous) || previous != pair.Value))
                    {
                        throw new InvalidOperationException("The vessel or exclusions changed. Review the selection and confirm again.");
                    }

                    if (session.EditedConfig != null && session.SavedRevision != session.Revision)
                    {
                        throw new InvalidOperationException("Weld selection or settings changed. Review your config edits again.");
                    }

                    FinishWeldExport();
                }
                catch (Exception ex) { failed = true; status = ex.Message; ScaleDebug.RestoreWarning("Part weld failed: " + ex); }
                requestedWeldConfirmation = false;
                if (failed)
                {
                    requestedWeldTab = WeldTab.Errors;
                }
            }
            if (GUI.Button(new Rect(2f * Padding + w, y, w, h), global::KSP.Localization.Localizer.Format("#PartSculptor_Cancel")) | WindowCloseButton.Draw(window))
            {
                requestedWeldConfirmation = false;
            }

            GUI.DragWindow(new Rect(0f, 0f, window.width, TitleHeight));
        }

        private static void CancelWeldResize()
        {
            if (weldResizeControl != 0 && GUIUtility.hotControl == weldResizeControl)
            {
                GUIUtility.hotControl = 0;
            }

            weldResizeControl = 0;
            weldResizePending = false;
        }
        private static void DrawWeldResizeGrip()
        {
            Rect grip = new Rect(window.width - WeldResizeGrip - 3f, window.height - WeldResizeGrip - 3f,
                WeldResizeGrip, WeldResizeGrip);
            int control = GUIUtility.GetControlID(FocusType.Passive, grip);
            var e = Event.current;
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
                    if (weldResizeControl != 0 && !Input.GetMouseButton(0))
                    {
                        CancelWeldResize();
                    }

                    break;
            }
            GUI.Box(grip, new GUIContent("///", global::KSP.Localization.Localizer.Format("#PartSculptor_Drag_to_resize_welding_wi")), GUI.skin.box);
        }
        private static void ApplyWeldResize()
        {
            if (!weldResizePending)
            {
                return;
            }

            weldResizePending = false;
            // Limit growth to available space so the top-left corner remains fixed.
            float maxWidth = Mathf.Max(1f, Screen.width - ScreenMargin - window.x);
            float maxHeight = Mathf.Max(1f, Screen.height - ScreenMargin - window.y);
            weldWindowSize.x = Mathf.Clamp(weldResizeRequested.x, Mathf.Min(WeldMinWidth, maxWidth), maxWidth);
            weldWindowSize.y = Mathf.Clamp(weldResizeRequested.y, Mathf.Min(WeldMinHeight, maxHeight), maxHeight);
        }
        // Keep the entire dialog on-screen, not just a draggable title corner.
        private static void FitWindowToScreen()
        {
            bool weldSize = !weldCompleted;
            window.width = Mathf.Min(weldSize ? weldWindowSize.x : PreferredWidth, Mathf.Max(1f, Screen.width - 2f * ScreenMargin));
            window.height = Mathf.Min(weldSize ? weldWindowSize.y : PreferredHeight, Mathf.Max(1f, Screen.height - 2f * ScreenMargin));
            window.x = Mathf.Clamp(window.x, ScreenMargin, Mathf.Max(ScreenMargin, Screen.width - ScreenMargin - window.width));
            window.y = Mathf.Clamp(window.y, ScreenMargin, Mathf.Max(ScreenMargin, Screen.height - ScreenMargin - window.height));
        }
        internal static bool TryCloseForPartExport()
        {
            if (weldIntroOpen || WeldedRuntimeLoader.Busy)
            {
                return false;
            }

            if (owner != null)
            {
                CloseFor(owner);
            }

            return true;
        }

        internal static void CloseFor(ModulePartSculptor module)
        {
            if (owner == module && weldIntroOpen)
            {
                CloseWeldIntro();
            }

            if (owner == module)
            {
                owner = null;
                ClearPreview();
                ClearWeldCache();
            }
        }
        private static void ClearPreview()
        {
            reportPreview = null;
            previewOpen = false;
            requestedPreview = null;
            previewText = previewBaseline = previewStatus = session.EditedConfig = session.EditBaseline = null;
            previewScroll = Vector2.zero;
        }
        internal static void DrawFor(ModulePartSculptor module)
        {
            if (owner == null || owner != module || !HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            if (FuelSwitchConfigurator.EditorWindow.IsEditingWeldFuel)
            {
                return;
            }

            if (weldIntroOpen)
            {
                if (!weldIntroContinue || Event.current.type != EventType.Layout)
                {
                    DrawWeldIntro();
                    return;
                }
                var anchor = weldIntroAnchor;
                CloseWeldIntro();
                if (anchor == null)
                {
                    CloseFor(module);
                    return;
                }
                OpenWeld(module, anchor);
            }
            FitWindowToScreen();
            var old = GUI.skin;
            try
            {
                GUI.skin = ScaleUserSettings.WindowSkin(old);
                // Switch windows on Layout, keeping IMGUI control IDs stable.
                if (Event.current.type == EventType.Layout && requestedPreview.HasValue)
                {
                    previewOpen = requestedPreview.Value;
                    if (!previewOpen)
                    {
                        reportPreview = null;
                    }

                    requestedPreview = null;
                }
                if (Event.current.type == EventType.Layout && requestedWeldConfirmation.HasValue)
                {
                    weldConfirmationOpen = requestedWeldConfirmation.Value;
                    requestedWeldConfirmation = null;
                    if (!weldConfirmationOpen)
                    {
                        weldOmissions = null;
                    }
                }
                if (weldConfirmationOpen)
                {
                    window = ClickThruBlocker.GUIWindow(WindowId, window, DrawWeldConfirmation, "PartSculptor - Confirm excluded parts");
                    FitWindowToScreen();
                }
                else if (previewOpen)
                {
                    ExportConfigPreview.Fit(ref previewWindow);
                    previewWindow = reportPreview != null
                        ? ClickThruBlocker.GUIWindow(PreviewWindowId, previewWindow, reportPreview.Draw, "PartSculptor - Weld Report")
                        : ClickThruBlocker.GUIWindow(PreviewWindowId, previewWindow, DrawPreview, "PartSculptor - Edit export config");

                    ExportConfigPreview.Fit(ref previewWindow);
                }
                else
                {
                    if (weldCompletionPending && Event.current.type == EventType.Layout)
                    {
                        weldCompletionPending = false;
                        weldCompleted = true;
                        ClearPreview();
                        ClearWeldCache();
                    }
                    if (weldCompleted && completedWeld != null)
                    {
                        window = ClickThruBlocker.GUIWindow(WindowId, window, DrawWeldComplete, "PartSculptor - Weld complete");
                    }
                    else
                    {
                        // Coalesce bursts of editor notifications; no scanning on Repaint.
                        if (Event.current.type == EventType.Layout)
                        {
                            float now = Time.realtimeSinceStartup;
                            if (now >= nextWeldRefresh || (weldCacheDirty && now >= nextWeldDirtyRefresh))
                            {
                                PollWeldCache(now);
                            }

                            ApplyWarningDeselection();
                        }
                        window = ClickThruBlocker.GUIWindow(WindowId, window, DrawWeld, "PartSculptor - Weld parts");
                        ApplyWeldResize();
                    }
                    FitWindowToScreen();
                }
            }
            finally { GUI.skin = old; }
        }

        // The report is a read-only snapshot. Never share the editable config buffer,
        // regenerate on repaint, or save a different revision from the one shown.
        private sealed class WeldReportPreview
        {
            private readonly string report;
            private readonly string[] lines;
            private readonly GUIStyle style;
            private readonly float lineHeight, contentWidth;
            private Vector2 scroll;
            private string message = "Save this report as a text file in Logs/PartSculptor.";

            internal WeldReportPreview(WeldPlan draft)
            {
                report = WeldPlanReport.Format(draft);
                lines = report.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'); 
                style = Styles.weldPlanReportPreviewStyle;
                lineHeight = Mathf.Max(1f, Mathf.Ceil(style.CalcSize(new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Ag"))).y) + 2f);
                GUIContent content = new GUIContent();
                float widest = 0f;
                foreach (string line in lines)
                {
                    content.text = line;
                    widest = Mathf.Max(widest, style.CalcSize(content).x);
                }
                contentWidth = Mathf.Ceil(widest) + 8f;
            }

            internal void Draw(int id)
            {
                float width = Mathf.Max(1f, previewWindow.width - 2f * Padding);
                var wrap = Styles.labelWrap;
                float height = Mathf.Clamp(wrap.CalcHeight(new GUIContent(message), width), 42f, 96f);
                GUI.Label(new Rect(Padding, TitleHeight, width, height), message, wrap);
                float top = TitleHeight + height + 4f;
                Rect viewport = new Rect(Padding, top, width, Mathf.Max(1f, previewWindow.height - top - FooterHeight));
                scroll = GUI.BeginScrollView(viewport, scroll, new Rect(0f, 0f, contentWidth, lines.Length * lineHeight));
                int first = Mathf.Max(0, Mathf.FloorToInt(scroll.y / lineHeight));
                int end = Mathf.Min(lines.Length, first + Mathf.CeilToInt(viewport.height / lineHeight) + 1);
                for (int i = first; i < end; i++)
                {
                    GUI.Label(new Rect(0f, i * lineHeight, contentWidth, lineHeight), lines[i], style);
                }

                GUI.EndScrollView();

                float y = previewWindow.height - FooterHeight + 5f;
                float w = Mathf.Max(1f, (width - 4f) / 2f), h = FooterHeight - 12f;
                if (GUI.Button(new Rect(Padding, y, w, h), global::KSP.Localization.Localizer.Format("#PartSculptor_Save")))
                {
                    try
                    {
                        message = "Saved weld report to " + WeldPlanReport.Save(report);
                    }
                    catch (Exception ex) { message = "Could not save weld report. " + ex.GetBaseException().Message; }
                }
                if (GUI.Button(new Rect(Padding + w + 4f, y, w, h), global::KSP.Localization.Localizer.Format("#PartSculptor_Close")) | WindowCloseButton.Draw(previewWindow))
                {
                    requestedPreview = false;
                }

                GUI.DragWindow(new Rect(0f, 0f, previewWindow.width, TitleHeight));
            }
        }

        private static void OpenPreview()
        {
            try
            {
                ValidateWeldWarning();
                string generated = WeldConfigText();
                previewBaseline = session.EditedConfig != null ? session.EditBaseline : generated;
                // The generated text remains the edit baseline. Show the resolved output,
                // retaining a stale edit for recovery if validation produced no final text.
                previewText = session.GetPlan().FinalConfigText ?? session.EditedConfig ?? generated;
                previewWeldRevision = session.EditedConfig != null ? session.SavedRevision : session.Revision;
                previewStatus = previewWeldRevision == session.Revision && string.Equals(previewBaseline, generated, StringComparison.Ordinal) ?
                    "Edit the generated part.cfg. Save keeps your edits for Export; Cancel discards this session's changes." :
                    "Export settings or part values changed. Copy any edits you want to keep, then use Reset to generated before saving.";
                previewScroll = Vector2.zero;
                requestedPreview = true;
            }
            catch (Exception ex) { failed = true; status = "Cannot preview config: " + ex.Message; requestedWeldTab = WeldTab.Errors; }
        }
        private static void DrawPreview(int id)
        {
            var action = ExportConfigPreview.Draw(previewWindow, ref previewText, previewStatus, ref previewScroll);
            if (action == PreviewAction.Reset)
            {
                try
                {
                    previewBaseline = WeldConfigText();
                    previewText = previewBaseline;
                    previewWeldRevision = session.Revision;
                    previewScroll = Vector2.zero;
                    previewStatus = "Generated config restored in the preview. Save to accept, or Cancel to keep the previous saved edits.";
                    GUI.FocusControl(null);
                }
                catch (Exception ex) { previewStatus = ex.Message; }
            }
            if (action == PreviewAction.Save)
            {
                try
                {
                    string generated = WeldConfigText();
                    if (previewWeldRevision != session.Revision || !string.Equals(generated, previewBaseline, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException("Export config changed. Reset to generated and review your edits again.");
                    }
                    // Compare before normalization can rewrite inventory or report comments.
                    bool useGenerated = string.Equals(previewText, generated, StringComparison.Ordinal);
                    WeldPlanValidator.ValidateEditedConfig(previewText, session.PartName, session.GetPlan().ExportDirectory);
                    WeldedPartExporter.ValidateIgnoredWeldModules(previewText);
                    WeldedPartExporter.ValidateUserIgnoredWeldModules(previewText, session.IgnoredModules);
                    WeldedPartExporter.ValidateWeldWheelDefinitions(previewText, SelectedWeldParts());
                    WeldedPartExporter.ValidateWeldTitleConfig(previewText, session.PartName, session.PartTitle);
                    WeldedPartExporter.ValidateWeldDestination(previewText, session.SaveAsSubassembly);
                    WeldedPartExporter.ValidateWeldParachuteConfig(previewText);
                    WeldedPartExporter.ValidateWeldDeployableConfig(previewText);
                    WeldedPartExporter.ValidateWeldDecoupleConfig(previewText);
                    WeldedPartExporter.ValidateWeldCompoundConfig(previewText);
                    previewText = WeldedPartExporter.StripWeldPreviewModules(previewText);
                    if (!session.RemoveFunctionality && !WeldInstanceIgnores.IsTypeIgnored(WeldRules.InventoryModuleName, session.IgnoredModules))
                    {
                        previewText = WeldedPartExporter.RestoreWeldInventory(previewText, session.GetPlan().InventoryConfig);
                    }

                    WeldedPartExporter.ValidateInstanceIgnoredWeldModules(previewText, generated, SelectedWeldParts(), session.IgnoredInstances);
                    if (useGenerated)
                    {
                        session.EditedConfig = null;
                        session.EditBaseline = null;
                    }
                    else
                    {
                        session.EditedConfig = previewText;
                        session.EditBaseline = previewBaseline;
                    }
                    session.Invalidate();
                    session.SavedRevision = session.Revision;
                    weldModulesDirty = true;
                    failed = false;
                    status = "Config saved for this export. No files written yet.";
                    requestedPreview = false;
                }
                catch (Exception ex) { previewStatus = "Cannot save config: " + ex.Message; }
            }
            if (action == PreviewAction.Cancel)
            {
                requestedPreview = false;
            }
        }
    }
}
