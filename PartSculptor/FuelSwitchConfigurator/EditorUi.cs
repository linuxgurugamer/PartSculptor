using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

using UnityEngine;

using ClickThroughFix;

using RatioScanner = global::EngineRatioScanner.EngineRatioScanner;

namespace PartSculptor.FuelSwitchConfigurator
{
    public partial class EditorWindow
    {
        // IMGUI rendering and input handling. The host owns the Unity lifecycle and session state.
        private sealed class EditorUi
        {
            private readonly EditorWindow editor;
            public EditorUi(EditorWindow editor)
            {
                this.editor = editor;
            }

            private string DisplayCapacity(Fuel fuel, double units)
            {
                return (units * (editor.displayLiters ? editor.Volume.ResourceVolume(fuel.Name) : 1.0)).ToString("F1", CultureInfo.InvariantCulture);
            }

            private void EditCapacity(Setup setup, Fuel fuel)
            {
                string controlName = "FSC_Capacity_" + fuel.Name;
                bool focused = GUI.GetNameOfFocusedControl() == controlName;
                if (!focused || fuel.CapacityEditText == null)
                {
                    fuel.CapacityEditText = DisplayCapacity(fuel, Parse(fuel.Capacity));
                }

                GUI.SetNextControlName(controlName);
                string next = GUILayout.TextField(fuel.CapacityEditText, GUILayout.Width(110));
                if (next == fuel.CapacityEditText)
                {
                    return;
                }

                fuel.CapacityEditText = next;
                double units;
                if (!double.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out units) ||
                    double.IsNaN(units) || double.IsInfinity(units) || units < 0)
                {
                    return;
                }
                // Convert only at the UI boundary; the model and generators always use resource units.
                if (editor.displayLiters)
                {
                    units /= editor.Volume.ResourceVolume(fuel.Name);
                }

                if (double.IsInfinity(units) || double.IsNaN(units))
                {
                    return;
                }

                if (editor.lockRatios && setup.Fuels.Count > 1)
                {
                    double previous = Parse(fuel.Capacity);
                    if (units <= 0 || previous <= 0)
                    {
                        editor.SetStatus("Locked capacities must be positive; unlock ratios to edit a zero capacity.", true);
                        return;
                    }
                    if (editor.Volume.ScaleCapacities(setup, units / previous, true))
                    {
                        fuel.CapacityEditText = Math.Abs(Parse(fuel.Capacity) - units) <= Math.Max(1e-10, units * 1e-10) ? next : DisplayCapacity(fuel, Parse(fuel.Capacity));
                    }

                    return;
                }
                double max = editor.Volume.MaxUnits(setup, fuel);
                fuel.Capacity = Fmt(Math.Min(units, max));
                if (units > max)
                {
                    fuel.CapacityEditText = DisplayCapacity(fuel, max);
                    editor.SetStatus("Capacity limited to remaining tank space.", true);
                }
            }

            private string fieldTooltip;
            private string TooltipField(string value, string tip, float width)
            {
                string result = GUILayout.TextField(value, GUILayout.Width(width));
                if (Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                {
                    fieldTooltip = tip;
                }

                return result;
            }

            private void DrawVolumeOptions(Setup setup)
            {
                GUILayout.BeginHorizontal();
                if (GUI.enabled && !editor.Volume.UsesWeldedFuelVolume)
                {
                    GUILayout.Label("Volume utilization (%)");
                    editor.utilizationText = GUILayout.TextField(editor.utilizationText, GUILayout.Width(65));
                    if (GUILayout.Button("Apply", GUILayout.Width(65)))
                    {
                        try
                        {
                            double percent = Parse(editor.utilizationText);
                            if (!(percent > 0) || percent > 100)
                            {
                                throw new Exception("Utilization must be greater than 0 and at most 100%.");
                            }

                            editor.utilization = percent / 100;
                            editor.SetStatus("Volume utilization updated.", false);
                        }
                        catch (Exception e)
                        {
                            editor.SetStatus(e.Message, true);
                        }
                    }
                }
                GUILayout.FlexibleSpace();
                GUILayout.Label(new GUIContent("Manual limit (L)", "Override the tank capacity in liters for all setups. Apply sets the limit; Auto restores the calculated capacity."));
                editor.manualVolumeText = TooltipField(editor.manualVolumeText, "Override the tank capacity in liters for all setups. Apply sets the limit; Auto restores the calculated capacity.", 95);
                if (GUILayout.Button("Apply", GUILayout.Width(65)))
                {
                    try
                    {
                        double value = Parse(editor.manualVolumeText);
                        if (!(value > 0))
                        {
                            throw new Exception("Manual tank volume must be positive.");
                        }

                        editor.manualVolume = value;
                        editor.SetStatus("Manual tank limit applied to all setups.", false);
                    }
                    catch (Exception e)
                    {
                        editor.SetStatus(e.Message, true);
                    }
                }
                if (GUILayout.Button("Auto", GUILayout.Width(55)))
                {
                    editor.manualVolume = 0;
                    editor.manualVolumeText = "";
                }
                GUILayout.EndHorizontal();
                if (editor.manualVolume > 0 || !editor.Volume.UsesWeldedFuelVolume)
                {
                    GUILayout.Label(editor.manualVolume > 0 ? "Manual tank limit active (all setups)." :
                    editor.imported != null || editor.partVolumeLiters <= 0 ? "Original/imported capacity retained; utilization applies only to estimated volumes." :
                    "Automatic limit uses mesh utilization and original capacity cap, if available.");
                }

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Fill Available volume", GUILayout.Width(200)))
                {
                    double used = editor.Volume.UsedVolume(setup);
                    if (used > 0)
                    {
                        editor.Volume.ScaleCapacities(setup, editor.Volume.SetupLimit(setup) / used, true);
                    }
                    else
                    {
                        editor.SetStatus("Add positive resource capacities before scaling.", true);
                    }
                }
                GUILayout.Label(new GUIContent("Multiplier", "Scale all resource capacities in the active setup by this factor. Values above 1 increase capacity; values below 1 decrease it."));
                editor.multiplierText = TooltipField(editor.multiplierText, "Scale all resource capacities in the active setup by this factor. Values above 1 increase capacity; values below 1 decrease it.", 65);
                if (GUILayout.Button("Multiply"))
                {
                    try
                    {
                        editor.Volume.ScaleCapacities(setup, Parse(editor.multiplierText), false);
                    }
                    catch (Exception e)
                    {
                        editor.SetStatus(e.Message, true);
                    }
                }
                GUILayout.EndHorizontal();
            }

            private void DrawMassSummary(Setup setup)
            {
                double resourceMass = 0, resourceCost = 0;
                bool massKnown = true, costKnown = true;
                foreach (var fuel in setup.Fuels)
                {
                    double amount;
                    if (!double.TryParse(fuel.Fill, NumberStyles.Float, CultureInfo.InvariantCulture, out amount) ||
                        double.IsNaN(amount) || double.IsInfinity(amount) || amount < 0 || amount > 100)
                    {
                        massKnown = costKnown = false;
                        break;
                    }
                    double capacity;
                    if (!double.TryParse(fuel.Capacity, NumberStyles.Float, CultureInfo.InvariantCulture, out capacity) ||
                        !PositiveFinite(capacity))
                    {
                        massKnown = costKnown = false;
                        break;
                    }
                    amount = capacity * (amount / 100);
                    var definition = PartResourceLibrary.Instance.GetDefinition(fuel.Name);
                    if (definition == null)
                    {
                        massKnown = costKnown = false;
                        continue;
                    }
                    resourceMass += amount * definition.density;
                    resourceCost += amount * definition.unitCost;
                }
                double dry = double.NaN;
                string dryProblem = null;
                try
                {
                    dry = editor.stock && !editor.b9 && !editor.fs && !editor.ifs ? editor.originalPartMass : editor.ListAdjustment(setup, true);
                    if (double.IsNaN(dry) || double.IsInfinity(dry))
                    {
                        dryProblem = "Original part mass is unavailable or the calculated dry mass is not finite.";
                    }
                }
                catch (Exception e) { dryProblem = e.Message; }
                string dryText = double.IsNaN(dry) || double.IsInfinity(dry) ? "N/A" : dry.ToString("N1", CultureInfo.InvariantCulture) + " t";
                string wetText = !massKnown || double.IsNaN(dry) || double.IsInfinity(dry) ? "N/A" : (dry + resourceMass).ToString("N1", CultureInfo.InvariantCulture) + " t";
                double cost = double.NaN;
                try
                {
                    if (costKnown)
                    {
                        cost = (editor.stock && !editor.b9 && !editor.fs && !editor.ifs ? editor.originalPartCost : editor.ListAdjustment(setup, false)) + resourceCost;
                    }
                }
                catch { }
                double delta = dry - editor.originalPartMass;
                GUILayout.Label("Dry: " + dryText + " | Wet: " + wetText + " | Cost: " + (double.IsNaN(cost) ? "N/A" : cost.ToString("N2", CultureInfo.InvariantCulture)) + " | Delta vs. nominal (dry): " + (double.IsNaN(delta) ? "N/A" : delta.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " t"), GUI.skin.box);
                if (dryProblem != null)
                {
                    DrawWarning("Dry and wet mass unavailable: " + dryProblem);
                }
            }

            private void DrawOverwrite(int id)
            {
                GUILayout.Label("This configuration already exists:");
                GUILayout.Label(editor.overwritePath, Styles.internalOverwriteWordWrap);
                GUILayout.Label("Overwrite the existing file?");
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Overwrite"))
                {
                    editor.overwriteDecision = 1;
                }

                if (GUILayout.Button("Cancel") | WindowCloseButton.Draw(editor.overwriteRect))
                {
                    editor.overwriteDecision = -1;
                }

                GUILayout.EndHorizontal();
                GUI.DragWindow();
            }

            private void DrawGeneratedBrowser(int id)
            {
                bool enabled = GUI.enabled;
                GUILayout.BeginHorizontal();
                GUI.enabled = enabled && !editor.GeneratedDirty;
                if (GUILayout.Toggle(!editor.browseExports, "Generated patches", GUI.skin.button) && editor.browseExports)
                {
                    editor.requestedBrowseExports = false;
                }

                if (GUILayout.Toggle(editor.browseExports, "Drop-in exports", GUI.skin.button) && !editor.browseExports)
                {
                    editor.requestedBrowseExports = true;
                }

                GUI.enabled = enabled;
                GUILayout.EndHorizontal();
                GUILayout.Label(editor.browseExports ? "FuelSwitchConfiguratorExports (KSP root)" : "GameData/PartSculptor/Exported_Patches");
                GUILayout.BeginHorizontal();
                GUI.enabled = enabled && !editor.GeneratedDirty;
                if (GUILayout.Button("Refresh"))
                {
                    editor.refreshGeneratedRequested = true;
                }

                GUI.enabled = enabled;
                if (GUILayout.Button("Close") | WindowCloseButton.Draw(editor.generatedRect))
                {
                    if (editor.GeneratedDirty)
                    {
                        editor.BrowserStatus("Save or discard unsaved CFG edits before closing.", true);
                    }
                    else
                    {
                        editor.closeGeneratedBrowser = true;
                    }
                }
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(GUILayout.Width(260));
                GUILayout.Label("Saved configurations");
                editor.generatedListScroll = GUILayout.BeginScrollView(editor.generatedListScroll, GUILayout.Height(415));
                if (editor.generatedFiles.Length == 0)
                {
                    GUILayout.Label("No CFG files found.");
                }

                foreach (string file in editor.generatedFiles)
                {
                    GUI.enabled = enabled && !editor.GeneratedDirty;
                    if (GUILayout.Toggle(file == editor.generatedSelected, Path.GetFileName(file), GUI.skin.button) && file != editor.generatedSelected)
                    {
                        editor.pendingPreviewFile = file;
                        editor.pendingDelete = null;
                    }
                }
                GUI.enabled = enabled;
                GUILayout.EndScrollView();
                GUI.enabled = enabled && editor.generatedSelected != null && !editor.GeneratedDirty;
                if (GUILayout.Button("Load for editing"))
                {
                    editor.LoadGeneratedText();
                    editor.generatedEditing = editor.generatedLoaded != null && editor.generatedLoaded == editor.generatedSelected;
                }
                if (GUILayout.Button("Delete config"))
                {
                    editor.pendingDelete = editor.generatedSelected;
                }

                GUI.enabled = enabled;
                GUILayout.EndVertical();
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                GUILayout.Label(editor.generatedLoaded == null ? "Select a configuration to preview." : (editor.generatedEditing ? "Editing: " : "Preview: ") + Path.GetFileName(editor.generatedLoaded), GUILayout.Height(24));
                GUI.enabled = enabled;
                editor.generatedTextScroll = GUILayout.BeginScrollView(editor.generatedTextScroll, GUILayout.Height(375));
                GUI.enabled = enabled && editor.generatedEditing && editor.generatedLoaded != null;
                string editedText = GUILayout.TextArea(editor.generatedText, GUILayout.ExpandHeight(true), GUILayout.ExpandWidth(true));
                if (editor.generatedEditing && editor.generatedLoaded != null)
                {
                    editor.generatedText = editedText;
                }

                GUI.enabled = enabled;
                GUILayout.EndScrollView();
                GUILayout.BeginHorizontal();
                GUI.enabled = enabled && editor.GeneratedDirty;
                if (GUILayout.Button("Save CFG"))
                {
                    editor.SaveGeneratedText();
                }

                if (GUILayout.Button("Discard edits"))
                {
                    editor.generatedText = editor.generatedInitialText;
                    editor.BrowserStatus("Unsaved CFG edits discarded.");
                }
                GUI.enabled = enabled && editor.generatedLoaded != null;
                if (GUILayout.Button("Copy CFG"))
                {
                    GUIUtility.systemCopyBuffer = editor.generatedText;
                }

                GUILayout.EndHorizontal();
                GUI.enabled = enabled && editor.generatedLoaded != null && !editor.GeneratedDirty && editor.generatedHasSnapshot;
                if (GUILayout.Button("Open in setup editor"))
                {
                    editor.pendingVisualLoad = editor.generatedLoaded;
                }

                GUI.enabled = enabled;
                GUILayout.Label(editor.browseExports ? "Drop-in files require manual integration into the part configuration." : "Review raw text edits before saving. Opening the setup editor replaces the current editing session.");
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
                // Keep this control row present on all IMGUI events.
                GUILayout.BeginHorizontal();
                GUILayout.Label(editor.pendingDelete == null ? "Deletion requires confirmation." : "Permanently delete " + Path.GetFileName(editor.pendingDelete) + "?");
                GUI.enabled = enabled && editor.pendingDelete != null && !editor.GeneratedDirty;
                if (GUILayout.Button("Confirm delete"))
                {
                    editor.deleteGeneratedRequested = true;
                }

                if (GUILayout.Button("Cancel delete"))
                {
                    editor.pendingDelete = null;
                    editor.deleteGeneratedRequested = false;
                }
                GUI.enabled = enabled;
                GUILayout.EndHorizontal();
                if (editor.generatedWarning)
                {
                    DrawWarning(editor.generatedMessage);
                }
                else
                {
                    GUILayout.Label(editor.generatedMessage);
                }

                GUI.DragWindow();
                GUI.enabled = enabled;
            }

            public void OnGUI()
            {
                if (!editor.visible)
                {
                    editor.RefreshEditorLock();
                    return;
                }
                // Apply the same skin throughout a layout/repaint cycle and to both windows.
                if (Event.current.type == EventType.Layout)
                {
                    editor.drawWithStockSkin = editor.useStockSkin;
                }

                if (editor.clearRequested && Event.current.type == EventType.Layout)
                {
                    editor.ClearConfiguration();
                }

                if (Event.current.type == EventType.Layout)
                {
                    editor.ProcessGeneratedBrowser();
                }

                if (Event.current.type == EventType.Layout)
                {
                    editor.ProcessOverwrite();
                }

                historyAction = null;
                var before = editor.CaptureEdit();
                editor.historyRestored = false;
                var previousSkin = GUI.skin;
                try
                {
                    GUI.skin = editor.drawWithStockSkin && HighLogic.Skin != null ? HighLogic.Skin : null;
                    bool previousEnabled = GUI.enabled;
                    try
                    {
                        GUI.enabled = previousEnabled && !editor.generatedBrowser && !editor.showOverwrite && editor.pendingPartSelection == null;
                        var bounds = FitWeldFuelWindow(editor.rect.x, editor.rect.y);
                        editor.rect = bounds;
                        var moved = ClickThruBlocker.GUILayoutWindow(editor.GetInstanceID(), bounds, DrawWeldViewport,
                            "Fuel Switch Configurator", GUILayout.Width(bounds.width), GUILayout.Height(bounds.height));
                        editor.rect = FitWeldFuelWindow(moved.x, moved.y);
                    }
                    finally { GUI.enabled = previousEnabled; }
                    if (editor.generatedBrowser)
                    {
                        GUI.BringWindowToFront(editor.GetInstanceID() + 3);
                        GUI.enabled = previousEnabled && !editor.showOverwrite;
                        editor.generatedRect = ClickThruBlocker.GUILayoutWindow(editor.GetInstanceID() + 3, editor.generatedRect, DrawGeneratedBrowser, "Generated configurations", GUILayout.Width(850), GUILayout.Height(620));
                        GUI.enabled = previousEnabled;
                    }
                    if (editor.pickingResources)
                    {
                        GUI.BringWindowToFront(editor.GetInstanceID() + 1);
                    }

                    if (editor.pickingResources)
                    {
                        editor.pickerRect = ClickThruBlocker.GUILayoutWindow(editor.GetInstanceID() + 1, editor.pickerRect, DrawResourcePicker, "Select resources", GUILayout.Width(480), GUILayout.Height(520));
                    }

                    if (editor.pickingRatio)
                    {
                        GUI.BringWindowToFront(editor.GetInstanceID() + 2);
                        editor.ratioRect = ClickThruBlocker.GUILayoutWindow(editor.GetInstanceID() + 2,
                            editor.ratioRect, DrawRatioPicker, "Apply tank ratio", GUILayout.Width(620), GUILayout.Height(520));
                    }
                    if (editor.pendingPartSelection != null)
                    {
                        GUI.BringWindowToFront(editor.GetInstanceID() + 5);
                        GUI.enabled = previousEnabled;
                        editor.discardRect = ClickThruBlocker.GUILayoutWindow(editor.GetInstanceID() + 5,
                            editor.discardRect, DrawDiscardPart, "Discard current configuration?", GUILayout.Width(480), GUILayout.MinHeight(160));
                    }
                    if (editor.showOverwrite)
                    {
                        GUI.BringWindowToFront(editor.GetInstanceID() + 4);
                        editor.overwriteRect = ClickThruBlocker.GUILayoutWindow(editor.GetInstanceID() + 4, editor.overwriteRect,
                            DrawOverwrite, "Confirm overwrite", GUILayout.Width(500), GUILayout.MinHeight(160));
                    }
                }
                finally
                {
                    GUI.skin = previousSkin;
                    if (before != null && !editor.historyRestored && before.Fingerprint != editor.CaptureEdit().Fingerprint)
                    {
                        before.HistoryAction = historyAction ?? "Edit configuration";
                        editor.undo.Push(before);
                        editor.redo.Clear();
                        if (editor.undo.Count > 100)
                        {
                            var recent = editor.undo.Take(100).Reverse().ToArray();
                            editor.undo.Clear();
                            foreach (var state in recent)
                            {
                                editor.undo.Push(state);
                            }
                        }
                        // Keep the preview if this event generated it; ordinary edits invalidate it.
                        if (!editor.generatedThisEvent)
                        {
                            editor.preview = "";
                            editor.previewSections.Clear();
                        }
                    }
                    editor.generatedThisEvent = false;
                }
                editor.RefreshEditorLock();
            }
            private void DrawDiscardPart(int id)
            {
                GUILayout.Label("The current fuel configuration has unsaved changes.");
                GUILayout.Label("Discard the changes and configure " +
                    (editor.pendingPartSelection != null ? editor.pendingPartSelection.partInfo.title : "the new part") + "?");
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Discard and switch"))
                {
                    editor.partSelectionDecision = 1;
                }

                if (GUILayout.Button("Cancel") | WindowCloseButton.Draw(editor.discardRect))
                {
                    editor.partSelectionDecision = 2;
                }

                GUILayout.EndHorizontal();
                GUI.DragWindow();
            }

            private static void DrawWarning(string message)
            {
                GUILayout.Label(message, Styles.warningStyle);
            }

            private bool IsB9Warning(string message)
            {
                return message.IndexOf("B9", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            private string StatusText()
            {
                return string.IsNullOrEmpty(editor.error)
                    ? ""
                    : !editor.statusIsWarning
                    ? editor.error
                    : string.Join("\n", editor.error.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => editor.b9 || !IsB9Warning(line) ? line :
                        "Operation blocked: the existing switcher cannot safely be replaced with the selected output formats.").ToArray());
            }

            private void DrawStatus(float width)
            {
                string message = StatusText();
                string compact = message.Replace("\r", "").Replace("\n", " | "); 
                GUIStyle style = new GUIStyle(editor.statusIsWarning ? Styles.warningStyle : GUI.skin.label)
                {
                    wordWrap = false,
                    clipping = TextClipping.Clip
                };
                GUILayout.Label(new GUIContent(compact, message), style, GUILayout.Width(width));
                if (Event.current.type == EventType.Repaint && message.Length > 0 &&
                    GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                {
                    fieldTooltip = message;
                }
            }

            private Vector2 weldViewport;
            private bool confirmClose;
            private string historyAction;
            internal void ResetWeldViewport()
            {
                weldViewport = Vector2.zero;
                confirmClose = false;
            }
            private void DrawWeldViewport(int id)
            {
                if (editor.rect.width >= 750 && editor.rect.height >= 835)
                {
                    Draw(id);
                    FinishWindow();
                    return;
                }
                var viewport = editor.rect;
                weldViewport = GUILayout.BeginScrollView(weldViewport, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                GUILayout.BeginVertical(GUILayout.Width(730f), GUILayout.Height(800f));
                try
                {
                    editor.rect = new Rect(viewport.x, viewport.y, 750f, 835f);
                    Draw(id);
                }
                finally
                {
                    editor.rect = viewport;
                    GUILayout.EndVertical();
                    GUILayout.EndScrollView();
                }
                FinishWindow();
            }

            private void FinishWindow()
            {
                if (!editor.pickingResources && !editor.pickingRatio && GUI.enabled)
                {
                    GUI.DragWindow();
                }

                if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(fieldTooltip ?? GUI.tooltip))
                {
                    return;
                }

                GUIStyle style = new GUIStyle(GUI.skin.box) { wordWrap = true, alignment = TextAnchor.UpperLeft };
                GUIContent content = new GUIContent(fieldTooltip ?? GUI.tooltip);
                float width = Mathf.Min(editor.rect.width, Mathf.Clamp(style.CalcSize(content).x + 16f, 120f, 340f));
                float height = Mathf.Min(editor.rect.height, Mathf.Max(24f, style.CalcHeight(content, width)));
                var mouse = Event.current.mousePosition;
                float x = Mathf.Clamp(mouse.x + 15f, 0f, Mathf.Max(0f, editor.rect.width - width));
                float y = mouse.y + 18f;
                if (y + height > editor.rect.height)
                {
                    y = mouse.y - height - 8f;
                }

                y = Mathf.Clamp(y, 0f, Mathf.Max(0f, editor.rect.height - height));
                var oldColor = GUI.color;
                GUI.color = new Color(0.10f, 0.10f, 0.10f, 1f);
                GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
                GUI.color = Color.white;
                style.normal.background = null;
                style.normal.textColor = Color.white;
                GUI.Label(new Rect(x, y, width, height), content, style);
                GUI.color = oldColor;
            }

            private void Draw(int id)
            {
                fieldTooltip = null;
                bool oldEnabled = GUI.enabled;
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                // Change the control tree only at Layout, not during the tab button's input event.
                if (Event.current.type == EventType.Layout)
                {
                    ApplyResourceDisplayOptions();
                    if (editor.pendingCopySource != null)
                    {
                        if (editor.setups.Contains(editor.pendingCopySource) && editor.setups.Contains(editor.pendingCopyTarget))
                        {
                            editor.CopySetupResources(editor.pendingCopySource, editor.pendingCopyTarget);
                        }

                        editor.pendingCopySource = editor.pendingCopyTarget = null;
                    }
                    if (editor.resetFocus)
                    {
                        GUI.FocusControl(null);
                        editor.resetFocus = false;
                    }
                    if (!editor.HasConfiguration && editor.requestedPane != EditorPane.Presets)
                    {
                        editor.requestedPane = EditorPane.Part;
                    }

                    if (editor.sculptedMode && editor.requestedPane == EditorPane.Generate)
                    {
                        editor.requestedPane = EditorPane.Part;
                    }

                    editor.Presets.ProcessPending();
                    if (editor.activePane != editor.requestedPane)
                    {
                        editor.activePane = editor.requestedPane;
                        if (editor.activePane == EditorPane.Presets && !editor.Presets.presetsLoaded)
                        {
                            editor.Presets.RunPresetAction(() => { editor.Volume.LoadResourceVolumes(); editor.Presets.ReloadPresets(); });
                        }

                        editor.RefreshEditorLock();
                        GUI.FocusControl(null);
                        if (editor.activePane == EditorPane.Preview || editor.activePane == EditorPane.Comparison)
                        {
                            editor.Run(false);
                        }
                    }
                }
                GUILayout.BeginHorizontal();
                for (int i = 0; i < PaneNames.Length; i++)
                {
                    if (editor.sculptedMode && i == (int)EditorPane.Generate)
                    {
                        continue;
                    }

                    GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && ((i == 0 || editor.HasConfiguration) || i == (int)EditorPane.Presets);
                    if (GUILayout.Toggle((int)editor.activePane == i, PaneNames[i], GUI.skin.button) && (int)editor.activePane != i)
                    {
                        editor.requestedPane = (EditorPane)i;

                        editor.RefreshEditorLock();
                    }
                    if (i == 0 && !editor.sculptedMode)
                    {
                        GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                        // The config browser is a top-bar tab available without a selected part.
                        if (GUILayout.Toggle(editor.generatedBrowser || editor.openGeneratedBrowser, "Load...", GUI.skin.button) && !editor.generatedBrowser && !editor.openGeneratedBrowser)
                        {

                            editor.openGeneratedBrowser = true;
                            editor.RefreshEditorLock();
                        }
                    }
                }
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                bool closeRequested = GUILayout.Button("Close", GUILayout.Width(70)) | WindowCloseButton.Draw(editor.rect);
                GUILayout.EndHorizontal();
                if (editor.activePane == EditorPane.Part || editor.activePane == EditorPane.Switchers || editor.activePane == EditorPane.Presets)
                {
                    DrawHistory(oldEnabled);
                }

                switch (editor.activePane)
                {
                    case EditorPane.Part:
                        DrawPartPane(oldEnabled);
                        break;
                    case EditorPane.Switchers:
                        if (editor.HasConfiguration)
                        {
                            DrawSwitchersPane(oldEnabled);
                        }

                        break;
                    case EditorPane.Preview:
                        if (editor.HasConfiguration)
                        {
                            DrawPreview(false);
                        }

                        break;
                    case EditorPane.Comparison:
                        if (editor.HasConfiguration)
                        {
                            DrawPreview(true);
                        }

                        break;
                    case EditorPane.Generate:
                        if (editor.HasConfiguration)
                        {
                            DrawGeneratePane();
                        }

                        break;
                    case EditorPane.Presets:
                        DrawPresetsPane();
                        break;
                }
                GUILayout.FlexibleSpace();
                if (confirmClose)
                {
                    GUILayout.BeginHorizontal(GUI.skin.box);
                    GUILayout.Label("Discard unsaved welded configuration?");
                    if (GUILayout.Button("Keep editing"))
                    {
                        confirmClose = false;
                    }

                    if (GUILayout.Button("Discard and close"))
                    {
                        confirmClose = false;
                        editor.HideWindow();
                        return;
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.BeginHorizontal(GUI.skin.box);
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                if (!editor.sculptedMode && GUILayout.Button("Clear configuration", GUILayout.ExpandWidth(false)))
                {
                    editor.clearRequested = true; // Apply on next Layout.
                }

                if (editor.weldedMode)
                {
                    // Equal-width side regions keep the save button centered.
                    float sideWidth = Mathf.Max(0f, (editor.rect.width - 250f) * 0.5f);
                    GUILayout.BeginHorizontal(GUILayout.Width(sideWidth));
                    DrawStatus(sideWidth - 8f);
                    GUILayout.EndHorizontal();
                }
                else
                {
                    DrawStatus(editor.sculptedMode ? 180f : 360f);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(editor.DirtyConfiguration ? "* Unsaved changes" : "No unsaved changes", GUILayout.ExpandWidth(false));
                }
                if (editor.sculptedMode)
                {
                    GUI.enabled = oldEnabled && editor.part != null && !editor.pickingResources && !editor.pickingRatio;
                    if (editor.weldedMode)
                    {
                        GUILayout.BeginHorizontal(GUILayout.Width(200));
                        GUILayout.FlexibleSpace();
                        string overflowSetup = OverflowSetup();
                        bool saveEnabled = GUI.enabled;
                        GUI.enabled = saveEnabled && overflowSetup == null;
                        string saveTip = overflowSetup == null ? "Save the welded fuel configuration." : "Cannot save: setup " + overflowSetup + " exceeds its tank limit.";
                        if (GUILayout.Button(new GUIContent(overflowSetup != null ? "Save blocked: Overflow" : editor.DirtyConfiguration ? "Save for Welded part *" : "Save for Welded part", saveTip), GUILayout.ExpandWidth(false)))
                        {
                            editor.SaveForWeldedPart();
                        }

                        if (Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                        {
                            fieldTooltip = saveTip;
                        }

                        GUI.enabled = saveEnabled;
                        GUILayout.FlexibleSpace();
                        GUILayout.EndHorizontal();
                        GUILayout.BeginHorizontal(GUILayout.Width(Mathf.Max(0f, (editor.rect.width - 250f) * 0.5f)));
                        GUILayout.FlexibleSpace();
                        GUILayout.Label(editor.DirtyConfiguration ? "* Unsaved changes" : "No unsaved changes", GUILayout.ExpandWidth(false));
                        GUILayout.EndHorizontal();
                    }
                    else
                    {
                        if (GUILayout.Button("Save for Sculpted part"))
                        {
                            editor.SaveForSculptedPart();
                        }

                        GUI.enabled = GUI.enabled && editor.HasSavedSculptedFuel;
                        if (GUILayout.Button("Remove saved sculpted fuel config"))
                        {
                            editor.ClearSavedSculptedFuel();
                        }
                    }
                    GUI.enabled = oldEnabled;
                }
                GUILayout.EndHorizontal();
                GUI.enabled = oldEnabled;
                if (closeRequested)
                {
                    if (editor.weldedMode && editor.DirtyConfiguration)
                    {
                        confirmClose = true;
                    }
                    else
                    {
                        editor.HideWindow();
                    }
                }
            }

            private void DrawHistory(bool oldEnabled)
            {
                // Import and history are available even when no craft part is selected.
                GUILayout.BeginHorizontal();
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && editor.undo.Count > 0;
                if (GUILayout.Button(new GUIContent("Undo", editor.undo.Count > 0 ? "Undo: " + editor.undo.Peek().HistoryAction : "Undo configuration edits")))
                {
                    var state = editor.CaptureEdit();
                    state.HistoryAction = editor.undo.Peek().HistoryAction;
                    editor.redo.Push(state);
                    editor.RestoreEdit(editor.undo.Pop());
                }
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && editor.redo.Count > 0;
                if (GUILayout.Button(new GUIContent("Redo", editor.redo.Count > 0 ? "Redo: " + editor.redo.Peek().HistoryAction : "Redo configuration edits")))
                {
                    var state = editor.CaptureEdit();
                    state.HistoryAction = editor.redo.Peek().HistoryAction;
                    editor.undo.Push(state);
                    editor.RestoreEdit(editor.redo.Pop());
                }
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                GUILayout.Label("History: all configuration edits");
                GUILayout.EndHorizontal();
            }

            private void DrawPartPane(bool oldEnabled)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(editor.weldedMode ? "Pending welded part (" + editor.configPartName + ")" : editor.loadedGeneratedPath != null ? "Saved config (" + editor.configPartName + ")" : editor.externalImport ? "External config (" + editor.configPartName + ")" : editor.part == null ? "No part selected" : editor.part.partInfo.title + " (" + editor.part.partInfo.name + ")");
                GUILayout.EndHorizontal();
                bool selectedSkin = GUILayout.Toggle(editor.useStockSkin, "Use stock KSP skin (off = alternate)");
                if (selectedSkin != editor.useStockSkin)
                {
                    editor.useStockSkin = selectedSkin;
                    PlayerPrefs.SetInt(SkinPreferenceKey, editor.useStockSkin ? 1 : 0);
                    PlayerPrefs.Save();
                }
                if (editor.weldedMode)
                {
                    GUILayout.Label("Editing the pending welded part. Save for Welded part to apply the combined fuel configuration to the weld export.");
                }
                else if (editor.sculptedMode)
                {
                    GUILayout.Label("Editing this sculpted part only. Save the fuel setup with the craft part for its individual morphed-part export.");
                }
                else
                {
                    GUILayout.Label("Click any craft part to configure it without moving it.");
                    DrawExternalImport();
                }
                if (editor.part != null || editor.externalImport || editor.loadedGeneratedPath != null)
                {
                    bool oldDropInConfig = editor.dropInConfig;
                    if (!editor.sculptedMode)
                    {
                        GUILayout.BeginHorizontal();

                        GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.externalImport && editor.loadedGeneratedPath == null;
                        editor.dropInConfig = !GUILayout.Toggle(!editor.dropInConfig, "");
                        GUILayout.Label("Patch");
                        GUILayout.Space(40);
                        editor.dropInConfig = GUILayout.Toggle(editor.dropInConfig, "");
                        GUILayout.Label("Drop-in config");
                        GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                        if (editor.externalImport)
                        {
                            editor.dropInConfig = true;
                        }

                        if (editor.loadedGeneratedPath != null)
                        {
                            editor.dropInConfig = false;
                        }

                        if (editor.dropInConfig != oldDropInConfig)
                        {
                            editor.preview = "";
                        }
                        GUILayout.FlexibleSpace();
                        GUILayout.EndHorizontal();
                    }
                    else
                    {
                        editor.dropInConfig = true;
                    }

                    bool ignore = GUILayout.Toggle(editor.ignoreUnsupported, "Ignore unsupported settings");
                    if (ignore != editor.ignoreUnsupported)
                    {
                        editor.ignoreUnsupported = ignore;
                        editor.replaceExisting = false;
                        editor.preview = "";
                    }
                    if (editor.ignoreUnsupported && editor.imported != null)
                    {
                        DrawWarning("Unsupported imported settings may be discarded. Review linked modules and other dependencies manually.");
                    }

                    if (editor.dropInConfig && !editor.sculptedMode)
                    {
                        GUILayout.Label("Drop-in blocks must replace the original fuel config; B9 tank definitions belong outside PART.");
                    }

                    if (!editor.sculptedMode)
                    {
                        GUILayout.BeginHorizontal();
                        GUILayout.Label(editor.dropInConfig ? "Config name:" : "Patch name:", GUILayout.ExpandWidth(false));
                        GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && (editor.loadedGeneratedPath == null || editor.dropInConfig);
                        editor.patchName = GUILayout.TextField(editor.patchName);
                        GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                        GUILayout.EndHorizontal();
                    }
                    GUILayout.BeginHorizontal();
                    editor.stock = GUILayout.Toggle(editor.stock, "");
                    GUILayout.Label("Normal resources (no switcher)");
                    GUILayout.FlexibleSpace();
                    editor.b9 = GUILayout.Toggle(editor.b9, "");

                    GUILayout.Label("B9 Part Switch");
                    GUILayout.FlexibleSpace();
                    editor.fs = GUILayout.Toggle(editor.fs, "");
                    GUILayout.Label("Firespitter");
                    GUILayout.FlexibleSpace();
                    editor.ifs = GUILayout.Toggle(editor.ifs, "");
                    GUILayout.Label("Interstellar");
                    GUILayout.FlexibleSpace();

                    GUILayout.EndHorizontal();
                    GUILayout.Label("All selected switchers can be generated, even if not installed.");
                    GUILayout.Label("Priority: B9 > Firespitter > Interstellar > stock fallback (if enabled).");
                    string[] issues = editor.importProblem.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .Concat(editor.replacementProblems.Select(issue => "Export blocked: " + issue))
                        .Concat(editor.restrictedProblems.Select(issue => editor.ignoreUnsupported ? "Ignored: " + issue : issue)).Concat(editor.conversionProblems.Select(issue => editor.ignoreUnsupported ? "Ignored: " + issue : issue))
                        .Where(issue => editor.b9 || !IsB9Warning(issue)).Distinct().ToArray();
                    if (issues.Length > 0)
                    {
                        GUILayout.Label("Import issues:");
                        editor.issueScroll = GUILayout.BeginScrollView(editor.issueScroll, GUILayout.Height(Math.Min(150, 28 * issues.Length + 8)));
                        foreach (string issue in issues)
                        {
                            DrawWarning(issue);
                        }

                        GUILayout.EndScrollView();
                    }
                    if (editor.defaultChanged && (editor.fs || editor.ifs) && editor.imported != null)
                    {
                        DrawWarning("Reordering list switchers may change saved craft setup indices. Back up craft and saves.");
                    }

                    if (editor.HasListMassCost && !editor.ignoreUnsupported)
                    {
                        GUILayout.Label("Imported tank mass/cost: editable adjustments use the original mass/cost baseline.");
                    }

                    if (editor.RestrictedEdit)
                    {
                        GUILayout.Label("Restricted editing: existing names, capacities, fill and mass/cost values only. Setup and resource lists are locked.");
                    }

                    DrawReplacementConfirmation();
                }
            }

            private void DrawReplacementConfirmation()
            {
                if (!editor.dropInConfig && editor.imported != null && editor.replacementProblems.Count == 0 && editor.importProblem.Length == 0)
                {
                    editor.replaceExisting = GUILayout.Toggle(editor.replaceExisting, editor.RestrictedOutput || editor.EditB9 ? "Edit imported fuel switcher in place (required to save changes)" : "Replace imported fuel switcher (required to save changes)");
                }
            }

            private void DrawResourceDisplayOptions()
            {
                GUILayout.BeginHorizontal();
                bool sliders = editor.fillSliders;
                if (GUILayout.Button(sliders ? "Hide fill sliders" : "Show fill sliders", GUILayout.Width(Mathf.Max(GUI.skin.button.CalcSize(new GUIContent("Show fill sliders")).x, GUI.skin.button.CalcSize(new GUIContent("Hide fill sliders")).x) + 40f)))
                {
                    sliders = !sliders;
                }

                GUILayout.FlexibleSpace();
                GUILayout.Label("Capacity:");
                bool liters = GUILayout.SelectionGrid(
                    editor.displayLiters ? 1 : 0,
                    new[] { "Units", "Liters" },
                    2,
                    GUI.skin.button, GUILayout.Width(140)
                    ) == 1;
                GUILayout.EndHorizontal();
                if (sliders != editor.fillSliders)
                {
                    editor.requestedFillSliders = sliders;
                }

                if (liters != editor.displayLiters)
                {
                    editor.requestedDisplayLiters = liters;
                }
            }

            private void ApplyResourceDisplayOptions()
            {
                bool sliders = editor.requestedFillSliders ?? editor.fillSliders;
                bool liters = editor.requestedDisplayLiters ?? editor.displayLiters;
                editor.requestedFillSliders = editor.requestedDisplayLiters = null;
                if (liters != editor.displayLiters)
                {
                    GUI.FocusControl(null);
                    foreach (var setup in editor.setups)
                    {
                        foreach (var fuel in setup.Fuels)
                        {
                            fuel.CapacityEditText = null;
                        }
                    }
                }
                if (sliders != editor.fillSliders || liters != editor.displayLiters)
                {
                    editor.fillSliders = sliders;
                    editor.displayLiters = liters;
                    PlayerPrefs.SetInt(FillSlidersPreferenceKey, editor.fillSliders ? 1 : 0);
                    PlayerPrefs.SetInt(DisplayLitersPreferenceKey, editor.displayLiters ? 1 : 0);
                    PlayerPrefs.Save();
                }
            }

            private string FilledAmount(Fuel fuel)
            {
                double capacity, percent;
                return !double.TryParse(fuel.Capacity, NumberStyles.Float, CultureInfo.InvariantCulture, out capacity) ||
                    !double.TryParse(fuel.Fill, NumberStyles.Float, CultureInfo.InvariantCulture, out percent) ||
                    double.IsNaN(capacity) || double.IsInfinity(capacity) || capacity < 0 ||
                    double.IsNaN(percent) || double.IsInfinity(percent) || percent < 0 || percent > 100
                    ? "Invalid"
                    : DisplayCapacity(fuel, capacity * (percent / 100.0));
            }

            private void EditFill(Fuel fuel)
            {
                if (!editor.fillSliders)
                {
                    fuel.Fill = GUILayout.TextField(fuel.Fill, GUILayout.Width(65));
                    return;
                }
                double value;
                bool valid = double.TryParse(fuel.Fill, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                    && !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0 && value <= 100;
                float before = valid ? (float)value : 0f;
                float next = GUILayout.HorizontalSlider(before, 0f, 100f, GUILayout.Width(65));
                // Never round or rewrite an imported value merely by displaying a slider.
                if (next != before)
                {
                    fuel.Fill = Fmt(Math.Round((double)next, 1));
                }

                GUILayout.Label(valid || next != before ? (next != before ? Parse(fuel.Fill) : value).ToString("F1", CultureInfo.InvariantCulture) : "Invalid", GUILayout.Width(45));
            }

            private void DrawCopyResources(Setup target)
            {
                var sources = editor.setups.Where(x => x != target).ToArray();
                bool enabled = GUI.enabled;
                GUILayout.BeginHorizontal();
                GUILayout.Label("Copy from:");
                GUI.enabled = enabled && sources.Length > 0;
                if (sources.Length > 0)
                {
                    editor.copySourceIndex = Math.Max(0, Math.Min(editor.copySourceIndex, sources.Length - 1));
                }

                if (GUILayout.Button("<", GUILayout.Width(24)) && sources.Length > 0)
                {
                    editor.copySourceIndex = (editor.copySourceIndex + sources.Length - 1) % sources.Length;
                }

                GUILayout.Label(sources.Length == 0 ? "No other setup" : sources[editor.copySourceIndex].Name, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(">", GUILayout.Width(24)) && sources.Length > 0)
                {
                    editor.copySourceIndex = (editor.copySourceIndex + 1) % sources.Length;
                }

                if (GUILayout.Button("Copy resources") && sources.Length > 0)
                {
                    editor.pendingCopySource = sources[editor.copySourceIndex];
                    editor.pendingCopyTarget = target;
                }
                GUI.enabled = enabled;
                GUILayout.EndHorizontal();
            }

            private void DrawPresetsPane()
            {
                var library = editor.Presets;
                bool enabled = GUI.enabled;
                GUILayout.BeginHorizontal();
                GUILayout.Label("Name", GUILayout.Width(50));
                library.presetName = GUILayout.TextField(library.presetName, 200);
                GUILayout.Label("Category", GUILayout.Width(65));
                library.presetCategory = GUILayout.TextField(library.presetCategory, 100);
                GUILayout.EndHorizontal();
                string nameProblem = library.SaveNameProblem;
                if (nameProblem != null)
                {
                    DrawWarning(nameProblem);
                }

                bool canSaveName = nameProblem == null;
                GUILayout.BeginHorizontal();
                GUI.enabled = enabled && library.presetsLoaded && editor.HasConfiguration && editor.setups.Count > 0 && canSaveName;
                if (GUILayout.Button("Save current setup as preset"))
                {
                    library.QueuePreset(() => library.SaveSetupPreset(false));
                }

                if (GUILayout.Button("Save all setups as group"))
                {
                    library.QueuePreset(() => library.SaveSetupPreset(true));
                }

                GUI.enabled = enabled;
                if (GUILayout.Button(library.showPresetRatios ? "Hide engine ratios" : "Engine ratios..."))
                {
                    library.QueuePreset(() => library.showPresetRatios = !library.showPresetRatios);
                }

                GUILayout.EndHorizontal();
                GUI.enabled = enabled && library.presetsLoaded && library.CanCopyCurrentTank && canSaveName;
                if (GUILayout.Button("Save current tank as preset"))
                {
                    library.QueuePreset(library.SaveCurrentTankPreset);
                }

                GUI.enabled = enabled;
                GUILayout.Label("Current tank copies the live part's resources and fill percentages, not unsaved setup edits.");
                if (library.showPresetRatios)
                {
                    if (!RatioScanner.IsReady)
                    {
                        DrawWarning("Engine ratio scan not ready.");
                    }

                    library.presetRatioSearch = GUILayout.TextField(library.presetRatioSearch);
                    library.presetRatioScroll = GUILayout.BeginScrollView(library.presetRatioScroll, GUILayout.Height(110));
                    foreach (var r in RatioScanner.Ratios)
                    {
                        if (r.Label.IndexOf(library.presetRatioSearch, StringComparison.OrdinalIgnoreCase) >= 0 && GUILayout.Toggle(library.presetRatio == r, r.Label))
                        {
                            library.QueuePreset(() => library.presetRatio = r);
                        }
                    }

                    GUILayout.EndScrollView();
                    GUI.enabled = enabled && library.presetsLoaded && RatioScanner.IsReady && library.presetRatio != null && canSaveName;
                    if (GUILayout.Button("Save engine ratio as preset"))
                    {
                        library.QueuePreset(library.SaveRatioPreset);
                    }

                    GUI.enabled = enabled;
                }
                GUILayout.BeginHorizontal();
                GUILayout.Label("Filter name/category:");
                library.presetFilter = GUILayout.TextField(library.presetFilter);
                if (GUILayout.Button("Reload library", GUILayout.Width(120)))
                {
                    library.QueuePreset(() =>
                    {
                        editor.Volume.LoadResourceVolumes();
                        library.ReloadPresets();
                    });
                }

                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(GUILayout.Width((editor.rect.width - 32f) / 3f));
                library.presetListScroll = GUILayout.BeginScrollView(library.presetListScroll, GUILayout.Height(190));
                foreach (var p in library.presets.OrderBy(x => x.category).ThenBy(x => x.name))
                {
                    if ((p.category + " " + p.name).IndexOf(library.presetFilter, StringComparison.OrdinalIgnoreCase) >= 0 &&
                        GUILayout.Toggle(library.selectedPreset == p, p.category + " / " + p.name + (p.group ? " [Group]" : ""), GUI.skin.button) && library.selectedPreset != p)
                    {
                        library.QueuePreset(() => library.SelectPreset(p));
                    }
                }

                GUILayout.EndScrollView();
                GUILayout.EndVertical();
                GUILayout.BeginVertical();
                library.presetDetailScroll = GUILayout.BeginScrollView(library.presetDetailScroll, GUILayout.Height(190));
                if (library.selectedPreset == null)
                {
                    GUILayout.Label("Select a preset.");
                }
                else
                {
                    foreach (var s in library.selectedPreset.setups)
                    {
                        GUILayout.Label(s.name);
                        double total = s.fuels.Sum(f => f.weight * editor.Volume.ResourceVolume(f.name));
                        foreach (var f in s.fuels)
                        {
                            GUILayout.Label(f.name + ": " + (100 * f.weight * editor.Volume.ResourceVolume(f.name) / total).ToString("F1", CultureInfo.InvariantCulture) + "% volume; fill " + f.fill.ToString("F1", CultureInfo.InvariantCulture) + "%" + (PartResourceLibrary.Instance.GetDefinition(f.name) == null ? " (missing)" : ""));
                        }
                    }
                }

                GUILayout.EndScrollView();
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
                if (editor.HasConfiguration && editor.setups.Count > 0)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Target setup: " + editor.setups[editor.tab].Name);
                    GUI.enabled = enabled && editor.tab > 0;
                    if (GUILayout.Button("<", GUILayout.Width(35)))
                    {
                        library.QueuePreset(() => editor.tab--);
                    }

                    GUI.enabled = enabled && editor.tab < editor.setups.Count - 1;
                    if (GUILayout.Button(">", GUILayout.Width(35)))
                    {
                        library.QueuePreset(() => editor.tab++);
                    }

                    GUILayout.EndHorizontal();
                }
                GUILayout.BeginHorizontal();
                GUI.enabled = enabled && editor.HasConfiguration && editor.setups.Count > 0 && library.selectedPreset != null && !library.selectedPreset.group;
                if (GUILayout.Button("Apply preset"))
                {
                    library.QueuePreset(() => library.ApplySelectedPreset(false));
                }

                GUI.enabled = enabled && editor.HasConfiguration && editor.setups.Count > 0 && library.selectedPreset != null && !editor.RestrictedEdit;
                if (GUILayout.Button("Add preset/group as setups"))
                {
                    library.QueuePreset(() => library.ApplySelectedPreset(true));
                }

                GUI.enabled = enabled;
                GUILayout.EndHorizontal();
                // Deletion is explicit and confirmed for the selected entry only.
                var deleteTarget = library.selectedPreset;
                GUI.enabled = enabled && library.presetsLoaded && deleteTarget != null;
                if (GUILayout.Button(deleteTarget != null && deleteTarget.group ? "Delete group" : "Delete preset"))
                {
                    library.QueuePreset(() => library.RequestDeletePreset(deleteTarget));
                }

                GUI.enabled = enabled;
                if (library.pendingDeletePreset != null && library.pendingDeletePreset == deleteTarget)
                {
                    GUILayout.BeginVertical(GUI.skin.box);
                    GUILayout.Label("Delete " + (deleteTarget.group ? "group " : "preset ") + deleteTarget.category + " / " + deleteTarget.name + "? This cannot be undone.");
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("Confirm delete"))
                    {
                        library.QueuePreset(() => library.DeletePreset(deleteTarget));
                    }

                    if (GUILayout.Button("Cancel"))
                    {
                        library.QueuePreset(() => library.pendingDeletePreset = null);
                    }

                    GUILayout.EndHorizontal();
                    GUILayout.EndVertical();
                }
                GUILayout.Label("Presets scale to available volume; part-specific mass/cost and switcher metadata are not copied.");
                GUILayout.BeginHorizontal();
                GUILayout.Label("Share file:");
                library.presetFile = GUILayout.TextField(library.presetFile, 128);
                GUILayout.EndHorizontal();
                GUILayout.Label("Files: KSP/FuelSwitchConfiguratorPresets/");
                GUILayout.BeginHorizontal();
                GUI.enabled = enabled && library.presetsLoaded;
                if (GUILayout.Button("Import file"))
                {
                    library.QueuePreset(() => library.AddPresets(PresetManager.DecodePresets(PresetManager.ReadPresetFile(library.PresetSharePath()))));
                }

                if (GUILayout.Button("Import clipboard"))
                {
                    library.QueuePreset(() => library.AddPresets(PresetManager.DecodePresets(GUIUtility.systemCopyBuffer)));
                }

                GUI.enabled = enabled && library.presetsLoaded && library.presets.Count > 0;
                if (GUILayout.Button("Export all"))
                {
                    library.QueuePreset(() => library.ExportPresets(true));
                }

                GUI.enabled = enabled && library.presetsLoaded && library.selectedPreset != null;
                if (GUILayout.Button("Export selected"))
                {
                    library.QueuePreset(() => library.ExportPresets(false));
                }

                if (GUILayout.Button("Copy preset"))
                {
                    library.QueuePreset(() => { GUIUtility.systemCopyBuffer = PresetManager.EncodePresets(new[] { library.selectedPreset }); editor.SetStatus("Preset copied.", false); });
                }

                GUI.enabled = enabled;
                GUILayout.EndHorizontal();
            }

            private void DrawSetupActions(bool oldEnabled)
            {
                GUILayout.BeginHorizontal();
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.RestrictedEdit;
                if (GUILayout.Button("Add"))
                {
                    int number = 1;
                    while (editor.setups.Any(x => string.Equals(x.Name, "Tank" + number, StringComparison.OrdinalIgnoreCase)))
                    {
                        number++;
                    }

                    editor.setups.Add(new Setup { Name = "Tank" + number });
                    editor.tab = editor.setups.Count - 1;
                }
                if (GUILayout.Button("Duplicate"))
                {
                    editor.DuplicateSetup();
                }

                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && editor.setups.Count > 1 && !editor.RestrictedEdit;
                if (GUILayout.Button("Remove"))
                {
                    if (editor.tab == 0)
                    {
                        editor.defaultChanged = true;
                    }

                    editor.setups.RemoveAt(editor.tab);
                    editor.tab = Math.Max(0, editor.tab - 1);
                }
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                GUILayout.EndHorizontal();
            }

            private static bool OverCapacity(double used, double limit)
            {
                return used > limit + Math.Max(1e-9, limit * 1e-10);
            }

            private double UtilizationTarget => editor.partVolumeLiters > 0 && !editor.Volume.UsesWeldedFuelVolume ? editor.partVolumeLiters * editor.utilization : 0;

            private bool AboveTarget(double used, double limit)
            {
                return !OverCapacity(used, limit) && UtilizationTarget > 0 && OverCapacity(used, UtilizationTarget);
            }

            private string OverflowSetup()
            {
                foreach (var setup in editor.setups)
                {
                    try
                    {
                        if (OverCapacity(editor.Volume.UsedVolume(setup), editor.Volume.SetupLimit(setup)))
                        {
                            return setup.Name ?? "Unnamed setup";
                        }
                    }
                    catch { /* Existing export validation handles invalid numeric values. */ }
                }
                return null;
            }

            private static readonly Color OverflowColor = new Color(1f, 0.32f, 0.38f, 1f);
            private static readonly Color TargetColor = new Color(1f, 0.72f, 0.20f, 1f);

            private void DrawCapacityMeter(double used, double limit)
            {
                var rect = GUILayoutUtility.GetRect(1f, 7f, GUILayout.ExpandWidth(true));
                if (Event.current.type != EventType.Repaint)
                {
                    return;
                }

                var previous = GUI.color;
                GUI.color = new Color(0.25f, 0.25f, 0.25f, 1f);
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
                float fraction = limit > 0 ? Mathf.Clamp01((float)(used / limit)) : 0f;
                if (fraction > 0f)
                {
                    GUI.color = OverCapacity(used, limit) ? OverflowColor : AboveTarget(used, limit) ? TargetColor : new Color(0.35f, 0.7f, 0.4f);
                    GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * fraction, rect.height), Texture2D.whiteTexture);
                }
                if (limit > 0 && UtilizationTarget > 0 && UtilizationTarget <= limit)
                {
                    GUI.color = Color.white;
                    float tick = Mathf.Clamp((float)(UtilizationTarget / limit) * rect.width, 0, Mathf.Max(0, rect.width - 2));
                    GUI.DrawTexture(new Rect(rect.x + tick, rect.y, 2, rect.height), Texture2D.whiteTexture);
                }
                GUI.color = previous;
            }

            private Vector2 switchersViewport;
            private void DrawSwitchersPane(bool oldEnabled)
            {
                switchersViewport = GUILayout.BeginScrollView(switchersViewport, false, true, GUILayout.ExpandHeight(true));
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label("Part/Capacity", GUI.skin.box, GUILayout.Height(30));
                var current = editor.setups[editor.tab];
                double used = editor.Volume.UsedVolume(current);
                double limit = editor.Volume.SetupLimit(current);
                bool weldedCapacity = editor.Volume.UsesWeldedFuelVolume;
                bool overflow = OverCapacity(used, limit);
                bool aboveTarget = AboveTarget(used, limit);
                var oldContent = GUI.contentColor;
                if (overflow || aboveTarget)
                {
                    GUI.contentColor = overflow ? OverflowColor : TargetColor;
                }

                var capacityLabel = overflow ? new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold } : GUI.skin.label;
                GUILayout.Label(string.Format(CultureInfo.InvariantCulture,
                    "{0} | Tank limit: {1:N1} L | Used: {2:N1} L | {3}",
                    weldedCapacity ? "Existing welded fuel capacity: " + editor.originalVolumeCap.ToString("N1", CultureInfo.InvariantCulture) + " L (no model measurement)" : "Model volume: " + editor.partVolumeLiters.ToString("N1", CultureInfo.InvariantCulture) + " L", limit, used, overflow ? "Over by: +" + (used - limit).ToString("N1", CultureInfo.InvariantCulture) + " L" : "Free: " + Math.Max(0, limit - used).ToString("N1", CultureInfo.InvariantCulture) + " L"), capacityLabel);
                GUILayout.Label(overflow ? "Overflow: exceeds tank limit by " + (used - limit).ToString("N1", CultureInfo.InvariantCulture) + " L" : aboveTarget ? string.Format(CultureInfo.InvariantCulture, "Above target utilization ({0:P1} vs {1:P1})", used / editor.partVolumeLiters, editor.utilization) : "Within tank limit", capacityLabel);
                GUI.contentColor = oldContent;
                DrawCapacityMeter(used, limit);
                if (editor.volumeProblem.StartsWith("Shared model volume:", StringComparison.Ordinal))
                {
                    GUILayout.Label(editor.volumeProblem);
                }
                else if (editor.volumeProblem != "" && editor.manualVolume <= 0 && (!weldedCapacity || !(limit > 0)))
                {
                    GUILayout.Label(editor.volumeProblem, new GUIStyle(Styles.warningStyle) { fontStyle = FontStyle.Bold });
                }

                DrawVolumeOptions(current);
                GUILayout.EndVertical();
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label("Setups", GUI.skin.box, GUILayout.Height(30));
                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(GUILayout.Width(190));
                GUILayout.Label("Setup list (first = stock/list default)");
                GUILayout.BeginHorizontal();
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.RestrictedEdit && editor.tab > 0;
                if (GUILayout.Button("Up"))
                {
                    editor.MoveSetup(editor.tab - 1);
                }

                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.RestrictedEdit && editor.tab < editor.setups.Count - 1;
                if (GUILayout.Button("Down"))
                {
                    editor.MoveSetup(editor.tab + 1);
                }

                GUILayout.EndHorizontal();
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.RestrictedEdit;
                if (GUILayout.Button("Set as default"))
                {
                    editor.MoveSetup(0);
                }

                if (editor.EditB9 && !editor.defaultChanged)
                {
                    GUILayout.Label("B9: imported default priority retained.");
                }

                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                editor.setupScroll = GUILayout.BeginScrollView(editor.setupScroll, GUILayout.Height(220));
                for (int i = 0; i < editor.setups.Count; i++)
                {
                    if (GUILayout.Toggle(editor.tab == i, editor.setups[i].Name + (i == 0 ? " (default)" : ""), GUI.skin.button) && editor.tab != i)
                    {
                        editor.tab = i;
                        editor.scroll = Vector2.zero;
                        GUI.FocusControl(null);
                    }
                }
                GUILayout.EndScrollView();
                DrawSetupActions(oldEnabled);
                GUILayout.Space(8);
                GUILayout.EndVertical();

                current = editor.setups[editor.tab];
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                GUILayout.Label("Editing: " + current.Name, GUI.skin.box, GUILayout.Height(24));
                editor.lockRatios = GUILayout.Toggle(editor.lockRatios, new GUIContent("Lock resource ratios", "Keep the proportions of all resource capacities in this setup when editing a capacity."));
                GUILayout.BeginHorizontal();
                GUILayout.Label("Setup name", GUILayout.Width(90));
                current.Name = GUILayout.TextField(current.Name);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent("Mass delta (t)", "Additional dry mass for this setup in tonnes. Positive increases mass, negative decreases it; blank means no adjustment."));
                current.MassAdjustment = TooltipField(current.MassAdjustment, "Additional dry mass for this setup in tonnes. Positive increases mass, negative decreases it; blank means no adjustment.", 85);
                GUILayout.Label(new GUIContent("Cost delta", "Additional base cost for this setup in funds. Positive increases cost, negative decreases it; blank means no adjustment."));
                current.CostAdjustment = TooltipField(current.CostAdjustment, "Additional base cost for this setup in funds. Positive increases cost, negative decreases it; blank means no adjustment.", 85);
                GUILayout.EndHorizontal();
                DrawMassSummary(current);
                if (current.OriginalTank != null)
                {
                    GUILayout.Label("B9 tank-type mass/cost coefficients are retained separately.");
                }

                if (editor.stock && (!string.IsNullOrWhiteSpace(current.MassAdjustment) || !string.IsNullOrWhiteSpace(current.CostAdjustment)))
                {
                    GUILayout.Label("Stock fallback uses resources only; switcher adjustments are not included.");
                }

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Fill all"))
                {
                    historyAction = "Fill all";
                    foreach (var f in current.Fuels)
                    {
                        f.Fill = "100";
                    }
                }
                if (GUILayout.Button("Empty all"))
                {
                    historyAction = "Empty all";
                    foreach (var f in current.Fuels)
                    {
                        f.Fill = "0";
                    }
                }
                GUILayout.EndHorizontal();
                DrawResourceDisplayOptions();
                DrawCopyResources(current);
                GUILayout.BeginHorizontal();
                GUILayout.Label("Resource", GUILayout.ExpandWidth(true));
                GUILayout.Label("Volume", GUILayout.Width(110));
                GUILayout.Label("Fill %", GUILayout.Width(editor.fillSliders ? 114 : 65));
                GUILayout.Label("Fill Amt", GUILayout.Width(85));
                GUILayout.Space(16);
                GUILayout.EndHorizontal();
                GUILayout.Space(8);
                editor.scroll = GUILayout.BeginScrollView(editor.scroll, false, true, GUILayout.Height(180));
                double cumulative = 0;
                double rowLimit = editor.Volume.SetupLimit(current);
                foreach (var f in current.Fuels)
                {
                    GUILayout.BeginHorizontal();
                    double contribution = Parse(f.Capacity) * editor.Volume.ResourceVolume(f.Name);
                    cumulative += contribution;
                    bool offending = contribution > 0 && OverCapacity(cumulative, rowLimit);
                    var rowColor = GUI.contentColor;
                    if (offending)
                    {
                        GUI.contentColor = OverflowColor;
                    }

                    GUILayout.Label(new GUIContent((offending ? "! " : "") + f.Name, offending ? "This resource crosses or adds to the tank limit in list order." : ""), GUILayout.ExpandWidth(true));
                    GUI.contentColor = rowColor;
                    EditCapacity(current, f);
                    EditFill(f);
                    GUILayout.Label(FilledAmount(f), GUILayout.Width(85));
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndScrollView();
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.RestrictedEdit;
                if (GUILayout.Button(current.Fuels.Count == 0 ? "Add Resources" : "Change Resources", GUILayout.Width(132)))
                {
                    editor.OpenResourcePicker(current);
                }

                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio && !editor.RestrictedEdit;
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Apply tank ratio...", GUILayout.Width(140)))
                {

                    editor.SetStatus("", false);
                    editor.ratioSetup = current;
                    editor.selectedRatio = null;
                    editor.ratioSearch = "";
                    editor.ratioScroll = Vector2.zero;
                    editor.pickingRatio = true;
                    editor.RefreshEditorLock();
                }
                GUI.enabled = oldEnabled && !editor.pickingResources && !editor.pickingRatio;
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Save as preset...", GUILayout.Width(132)))
                {
                    editor.requestedPane = EditorPane.Presets;
                }

                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                if (!RatioScanner.IsReady)
                {
                    DrawWarning("Engine ratio scan unavailable or not yet complete.");
                }

                GUILayout.Space(8);
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
                GUILayout.EndScrollView();
            }

            private void DrawGeneratePane()
            {
                GUILayout.Label(editor.dropInConfig ? "Drop-in files are saved outside GameData for manual integration." : "Saved patches apply after restarting KSP; current craft is not modified.");
                GUILayout.Label("Save and copy include all selected output formats, regardless of preview filter.");
                DrawReplacementConfirmation();
                if (GUILayout.Button(editor.dropInConfig ? "Save drop-in config" : "Save ModuleManager patch"))
                {
                    editor.Run(true);
                }

                bool enabled = GUI.enabled;
                GUI.enabled = enabled && editor.part != null && !editor.externalImport && editor.loadedGeneratedPath == null;
                if (GUILayout.Button("Export"))
                {
                    editor.ExportCompletePart();
                }

                GUI.enabled = enabled;
                GUILayout.Label("Export creates a complete new PART config in PartSculptor/ExportedParts, using the original model assets.");
                if (GUILayout.Button("Copy config to clipboard"))
                {
                    editor.Run(false);
                    if (!string.IsNullOrWhiteSpace(editor.preview))
                    {
                        GUIUtility.systemCopyBuffer = editor.preview;
                        editor.SetStatus("Config copied to clipboard.", false);
                    }
                }
            }

            private void DrawExternalImport()
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("CFG file path", GUILayout.Width(90));
                editor.importPath = GUILayout.TextField(editor.importPath);
                if (GUILayout.Button("Import file"))
                {
                    editor.ImportExternal(false);
                }

                if (GUILayout.Button("Import clipboard"))
                {
                    editor.ImportExternal(true);
                }

                GUILayout.EndHorizontal();
                if (editor.externalImport)
                {
                    GUILayout.Label("External configuration: drop-in output only. Select an installed part for patch output.");
                }

                if (editor.loadedGeneratedPath != null)
                {
                    GUILayout.Label("Editing saved patch. Check that its original part and module layout are still valid before saving.");
                }
            }
            private void DrawPreview(bool comparison)
            {
                editor.previewFormat = GUILayout.SelectionGrid(editor.previewFormat, new[] { "All", "Stock", "B9", "Firespitter", "IFS" }, 5);
                if (GUILayout.Button("Refresh preview"))
                {
                    editor.Run(false);
                }

                string shown = editor.preview;
                if (editor.previewFormat != 0 && !string.IsNullOrEmpty(editor.preview) && !editor.previewSections.TryGetValue(editor.previewFormat, out shown))
                {
                    shown = "No output for this format.";
                }

                if (!comparison)
                {
                    editor.previewScroll = GUILayout.BeginScrollView(editor.previewScroll, GUILayout.ExpandHeight(true));
                    GUILayout.TextArea(shown ?? "");
                    GUILayout.EndScrollView();
                    return;
                }
                GUILayout.BeginHorizontal();
                DrawDiffPane("Original", editor.originalConfig, shown, false, ref editor.originalScroll);
                DrawDiffPane("Generated", shown, editor.originalConfig, true, ref editor.previewScroll);
                GUILayout.EndHorizontal();
                GUILayout.Label("Colored lines differ textually; this is not a simulated ModuleManager result.");
            }
            private void DrawDiffPane(string title, string text, string other, bool added, ref Vector2 position)
            {
                Dictionary<string, int> counts = (other ?? "").Split('\n').GroupBy(x => x.Trim()).ToDictionary(x => x.Key, x => x.Count());
                GUILayout.BeginVertical(GUILayout.Width((editor.rect.width - 40) / 2));
                GUILayout.Label(title);
                position = GUILayout.BeginScrollView(position, GUILayout.ExpandHeight(true));
                foreach (string line in (text ?? "").Split('\n'))
                {
                    string key = line.Trim();
                    int count;
                    bool same = counts.TryGetValue(key, out count) && count > 0;
                    if (same)
                    {
                        counts[key] = count - 1;
                    }

                    Styles.internalOverwriteNoWrap.normal.textColor = same ? GUI.skin.label.normal.textColor : (added ? new Color(.45f, .85f, .45f) : new Color(1f, .65f, .25f));
                    GUILayout.Label((same ? "  " : added ? "+ " : "- ") + line.TrimEnd('\r'), Styles.internalOverwriteNoWrap);
                }
                GUILayout.EndScrollView();
                GUILayout.EndVertical();
            }
            private void DrawRatioPicker(int id)
            {
                GUILayout.Label("Select a mixture. Apply replaces the current setup's resources.");
                GUILayout.Label("All resources will be filled to 100% of their allocated capacity.");
                if (!RatioScanner.IsReady)
                {
                    DrawWarning("Engine ratio scan is not yet available.");
                }
                else if (RatioScanner.Ratios.Count == 0)
                {
                    DrawWarning("No tank ratios found.");
                }

                if (!(editor.Volume.SetupLimit(editor.ratioSetup) > 0))
                {
                    DrawWarning("No usable tank volume is available: " + editor.volumeProblem);
                }

                editor.ratioSearch = GUILayout.TextField(editor.ratioSearch);
                editor.ratioScroll = GUILayout.BeginScrollView(editor.ratioScroll, GUILayout.Height(300));
                foreach (var mixture in RatioScanner.Ratios)
                {
                    if (mixture.Label.IndexOf(editor.ratioSearch, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    if (GUILayout.Toggle(editor.selectedRatio == mixture, mixture.Label + " (" + mixture.Occurrences + ")"))
                    {
                        editor.selectedRatio = mixture;
                    }
                }
                GUILayout.EndScrollView();
                if (editor.selectedRatio != null)
                {
                    double total = editor.Volume.MixtureVolume(editor.selectedRatio);
                    foreach (var resource in editor.selectedRatio.Resources)
                    {
                        GUILayout.Label(resource.Name + ": " + (editor.Volume.SetupLimit(editor.ratioSetup) * resource.FuelRatio / total *
                            (editor.displayLiters ? editor.Volume.ResourceVolume(resource.Name) : 1.0)).ToString("N1", CultureInfo.InvariantCulture) + (editor.displayLiters ? " L" : " units"));
                    }
                }
                GUILayout.BeginHorizontal();
                bool old = GUI.enabled;
                GUI.enabled = old && editor.selectedRatio != null && editor.Volume.SetupLimit(editor.ratioSetup) > 0;
                if (GUILayout.Button("Apply"))
                {
                    editor.ApplyTankRatio();
                }

                GUI.enabled = old;
                if (GUILayout.Button("Cancel") | WindowCloseButton.Draw(editor.ratioRect))
                {
                    editor.pickingRatio = false;
                }

                GUILayout.EndHorizontal();
                DrawStatus(Mathf.Max(80f, editor.ratioRect.width - 24f));
                GUI.DragWindow();
            }

            private void DrawResourcePicker(int id)
            {
                GUILayout.Label("Select desired resources, then click OK");
                GUILayout.BeginHorizontal();
                GUILayout.Label("Search", GUILayout.Width(60));
                editor.resourceSearch = GUILayout.TextField(editor.resourceSearch);
                GUILayout.EndHorizontal();
                editor.pickerScroll = GUILayout.BeginScrollView(editor.pickerScroll, GUILayout.Height(395));
                foreach (string name in editor.availableResources)
                {
                    if (name.IndexOf(editor.resourceSearch, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    bool selected = GUILayout.Toggle(editor.selectedResources.Contains(name), name);
                    if (selected)
                    {
                        editor.selectedResources.Add(name);
                    }
                    else
                    {
                        editor.selectedResources.Remove(name);
                    }
                }
                GUILayout.EndScrollView();
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("OK") && !editor.RestrictedEdit)
                {
                    List<Fuel> resources;
                    if (!editor.Volume.TryAllocateResources(editor.pickerSetup, editor.selectedResources, editor.availableResources, out resources))
                    {
                        editor.SetStatus("No free tank volume. Reduce capacities or deselect resources first.", true);
                    }
                    else
                    {
                        editor.pickerSetup.Fuels = resources;
                        editor.pickingResources = false;
                        editor.SetStatus("", false);
                    }
                }
                if (GUILayout.Button("Cancel") | WindowCloseButton.Draw(editor.pickerRect))
                {
                    editor.pickingResources = false;
                }

                GUILayout.EndHorizontal();
                DrawStatus(Mathf.Max(80f, editor.pickerRect.width - 24f));
                GUI.DragWindow();
            }

        }
    }
}
