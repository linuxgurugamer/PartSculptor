using System;

using ClickThroughFix;

using UnityEngine;

using static PartSculptor.ExportConfigPreview;

namespace PartSculptor
{
    internal static class MorphedPartExportWindow
    {
        private const int WindowId = 0x51434C;
        private const float PreferredWidth = 600f, PreferredHeight = 480f;
        private static Rect window = new Rect(180, 160, PreferredWidth, PreferredHeight);
        private static ModulePartSculptor owner;
        private static string partName, editedConfig, editBaseline, status;
        private static MorphedPartExporter.ExportPlan plan;
        private static bool review;
        private static bool? requestedOriginalConfig;
        private static Vector2 bodyScroll;
        private static bool failed;
        private const int PreviewWindowId = 0x51434D;
        private static Rect previewWindow = new Rect(150, 100, 760, 600);
        private static bool previewOpen;
        private static bool? requestedPreview;
        private static Vector2 previewScroll;
        private static string previewText, previewBaseline, previewStatus;

        internal static void Open(ModulePartSculptor module)
        {
            if (!WeldedPartExportWindow.TryCloseForPartExport())
            {
                return;
            }

            owner = module;
            ClearPreview();
            partName = "";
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
                partName = PartExportPaths.SuggestName(plan.SourceName, PartExportKind.Sculpted);
            }
            catch (Exception ex) { failed = true; status = ex.Message; }
            FitWindowToScreen();
        }

        private static void ApplyRequestedConfigSource()
        {
            // A source change can replace the entire variable-height module list.
            // Apply before the next Layout, not halfway through a mouse event.
            if (Event.current.type != EventType.Layout || !requestedOriginalConfig.HasValue)
            {
                return;
            }

            bool originalConfig = requestedOriginalConfig.Value;
            requestedOriginalConfig = null;
            if (plan == null || originalConfig == plan.UseOriginalConfig)
            {
                return;
            }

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

        private static void Draw(int id)
        {
            ApplyRequestedConfigSource();
            // All variable-height content scrolls. The fixed action row below is
            // outside the scroll view and cannot be pushed off the window.
            Rect body = new Rect(Padding, TitleHeight, window.width - 2f * Padding,
                Mathf.Max(1f, window.height - TitleHeight - FooterHeight));
            GUILayout.BeginArea(body);
            bodyScroll = GUILayout.BeginScrollView(bodyScroll, GUILayout.ExpandHeight(true));
            var wrap = Styles.internalOverwriteWordWrap;
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_New_part_name_letters_num"), wrap);
            partName = GUILayout.TextField(partName, 80);
            string error = PartExportPaths.NameError(partName);
            GUILayout.Label("Output: GameData/" + PartExportPaths.ExportDirectory + "/" + (error == null ? partName : "<part-name>"), wrap);
            if (plan != null)
            {
                bool originalConfig = GUILayout.Toggle(plan.UseOriginalConfig, global::KSP.Localization.Localizer.Format("#PartSculptor_Use_original_part_cfg_as_"));
                if (originalConfig != plan.UseOriginalConfig)
                {
                    requestedOriginalConfig = originalConfig;
                }

                GUILayout.Label(plan.UseOriginalConfig ? "Config basis: " + plan.OriginalConfigPath :
                    global::KSP.Localization.Localizer.Format("#PartSculptor_Config_basis_loaded_part_"), wrap);
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Both_sources_bake_the_cur"), wrap);
                if (plan.UseOriginalConfig)
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Original_functional_modul"), wrap);
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_The_exported_model_is_sta"), wrap);
                }
                else
                {
                    if (plan.HasIssues)
                    {
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Some_modules_or_model_con"), wrap);
                    }

                    if (!plan.HasIssues)
                    {
                        review = GUILayout.Toggle(review, global::KSP.Localization.Localizer.Format("#PartSculptor_Review_modules_modified_s"));
                    }

                    if (review || plan.HasIssues)
                    {
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Checked_modules_will_be_r"), wrap);
                        GUILayout.BeginHorizontal();
                        if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Remove_unsupported_only")))
                        {
                            plan.SelectUnsupported();
                        }

                        if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Remove_all_modules")))
                        {
                            plan.SelectAll();
                        }

                        GUILayout.EndHorizontal();
                        foreach (var choice in plan.Modules)
                        {
                            choice.Remove = GUILayout.Toggle(choice.Remove, choice.Label);
                            if (choice.Required)
                            {
                                GUILayout.Label("Required removal: " + choice.Reason, wrap);
                            }
                        }
                        if (plan.Modules.Count == 0)
                        {
                            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_No_functional_modules"));
                        }

                        plan.RemoveIVA = GUILayout.Toggle(plan.RemoveIVA, global::KSP.Localization.Localizer.Format("#PartSculptor_Remove_IVA_keep_crew_capa"));
                        if (plan.Modified)
                        {
                            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Retained_modules_may_depe"), wrap);
                        }
                    }
                }
                if (plan.HasEffects)
                {
                    plan.FreezeEffects = GUILayout.Toggle(plan.FreezeEffects, global::KSP.Localization.Localizer.Format("#PartSculptor_Freeze_animated_effect_mo"));
                }

                if (plan.UnsupportedSections.Count != 0)
                {
                    GUILayout.Label("Unsupported config sections: " + string.Join(", ", plan.UnsupportedSections.ToArray()), wrap);
                    plan.DropSections = GUILayout.Toggle(plan.DropSections, global::KSP.Localization.Localizer.Format("#PartSculptor_Omit_unsupported_config_s"));
                }
                string blocked = plan.BlockReason;
                if (blocked != null)
                {
                    GUILayout.Label(blocked, wrap);
                }
            }
            if (editedConfig != null)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Saved_config_edits_will_b"), wrap);
            }

            if (error != null)
            {
                GUILayout.Label(error, wrap);
            }

            if (status.Length != 0)
            {
                var style = Styles.internalOverwriteWordWrap;
                if (failed)
                {
                    style = Styles.internalOverwriteWordWrapError;
                }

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
                if (GUI.Button(previewRect, global::KSP.Localization.Localizer.Format("#PartSculptor_Preview_config")))
                {
                    OpenPreview();
                }

                if (GUI.Button(exportRect, plan != null && plan.Modified ? global::KSP.Localization.Localizer.Format("#PartSculptor_Export_modified_snapshot") : global::KSP.Localization.Localizer.Format("#PartSculptor_Export")))
                {
                    try
                    {
                        status = "Exported to " + owner.ExportCurrentPart(partName, plan, editedConfig, editBaseline) + "\nRestart KSP to load the new part.";
                        failed = false;
                    }
                    catch (Exception ex) { failed = true; status = ex.Message; ScaleDebug.RestoreWarning("Part export failed: " + ex); }
                    // Reveal the result at the bottom of the scrollable body.
                    bodyScroll.y = float.MaxValue;
                }
            }
            finally { GUI.enabled = enabled; }
            if (GUI.Button(closeRect, global::KSP.Localization.Localizer.Format("#PartSculptor_Close")) | WindowCloseButton.Draw(window))
            {
                Close();
            }

            GUI.DragWindow(new Rect(0f, 0f, window.width, TitleHeight));
        }

        internal static void CloseFor(ModulePartSculptor module)
        {
            if (owner == module)
            {
                Close();
            }
        }

        internal static void Close()
        {
            owner = null;
            plan = null;
            requestedOriginalConfig = null;
            ClearPreview();
        }

        private static void ClearPreview()
        {
            previewOpen = false;
            requestedPreview = null;
            previewText = previewBaseline = previewStatus = editedConfig = editBaseline = null;
            previewScroll = Vector2.zero;
        }

        private static void FitWindowToScreen()
        {
            window.width = Mathf.Min(PreferredWidth, Mathf.Max(1f, Screen.width - 2f * ScreenMargin));
            window.height = Mathf.Min(PreferredHeight, Mathf.Max(1f, Screen.height - 2f * ScreenMargin));
            window.x = Mathf.Clamp(window.x, ScreenMargin, Mathf.Max(ScreenMargin, Screen.width - ScreenMargin - window.width));
            window.y = Mathf.Clamp(window.y, ScreenMargin, Mathf.Max(ScreenMargin, Screen.height - ScreenMargin - window.height));
        }

        internal static void DrawFor(ModulePartSculptor module)
        {
            if (owner == null || owner != module || !HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            var old = GUI.skin;
            try
            {
                GUI.skin = ScaleUserSettings.WindowSkin(old);
                if (Event.current.type == EventType.Layout && requestedPreview.HasValue)
                {
                    previewOpen = requestedPreview.Value;
                    requestedPreview = null;
                }
                if (previewOpen)
                {
                    ExportConfigPreview.Fit(ref previewWindow);
                    previewWindow = ClickThruBlocker.GUIWindow(PreviewWindowId, previewWindow, DrawPreview, "PartSculptor - Edit export config");
                    ExportConfigPreview.Fit(ref previewWindow);
                }
                else
                {
                    FitWindowToScreen();
                    window = ClickThruBlocker.GUIWindow(WindowId, window, Draw, "PartSculptor - Export morphed part");
                    FitWindowToScreen();
                }
            }
            finally { GUI.skin = old; }
        }

        private static void OpenPreview()
        {
            try
            {
                string generated = owner.PreviewExportConfig(partName, plan);
                previewBaseline = editedConfig != null ? editBaseline : generated;
                previewText = editedConfig ?? generated;
                previewStatus = string.Equals(previewBaseline, generated, StringComparison.Ordinal)
                    ? "Edit the generated part.cfg. Save keeps your edits for Export. Cancel discards this session's changes."
                    : "Export settings or part values changed. Copy any edits you want to keep, then use Reset to generated before saving.";
                previewScroll = Vector2.zero;
                requestedPreview = true;
            }
            catch (Exception ex) { failed = true; status = "Cannot preview config: " + ex.Message; bodyScroll.y = float.MaxValue; }
        }

        private static void DrawPreview(int id)
        {
            var action = ExportConfigPreview.Draw(previewWindow, ref previewText, previewStatus, ref previewScroll);
            if (action == PreviewAction.Cancel)
            {
                requestedPreview = false;
                return;
            }
            if (action == PreviewAction.None)
            {
                return;
            }

            try
            {
                string generated = owner.PreviewExportConfig(partName, plan);
                if (action == PreviewAction.Reset)
                {
                    previewText = previewBaseline = generated;
                    previewScroll = Vector2.zero;
                    previewStatus = "Generated config restored in the preview. Save to accept, or Cancel to keep the previous saved edits.";
                    GUI.FocusControl(null);
                    return;
                }
                if (!string.Equals(generated, previewBaseline, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Export config changed. Reset to generated and review your edits again.");
                }

                MorphedPartValidator.Validate(previewText, partName);
                editedConfig = MorphedPartExporter.StripExcludedExportModules(previewText);
                editBaseline = previewBaseline;
                failed = false;
                status = "Config saved for this export. No files written yet.";
                requestedPreview = false;
            }
            catch (Exception ex) { previewStatus = ex.Message; }
        }
    }
}
