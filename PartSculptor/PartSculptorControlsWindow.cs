// A complete, scrollable alternative to the editor PartSculptor PAW group.
// All edits invoke the existing ModulePartSculptor methods: no second scaling,
// morphing, symmetry, attachment or undo implementation lives in this UI.
using ClickThroughFix;

using System;
using System.Globalization;

using UnityEngine;

namespace PartSculptor
{
    public partial class ModulePartSculptor
    {
        private static ModulePartSculptor controlsWindowOwner;
        private static Part controlsWindowSelectedPart;
        private static bool controlsWindowVisible;
        private static Rect controlsWindowRect = new Rect(180f, 105f, 680f, 655f);
        private static Vector2 controlsWindowScroll;
        private static readonly string[] controlsScaleText = new string[3];
        private static readonly bool[] controlsScaleDirty = new bool[3];
        private static int controlsScaleDriver = -1;
        private static string controlsTiltXText;
        private static string controlsTiltZText;
        private static bool controlsTiltDirty;
        private static string controlsSelectedPreset;
        private static bool controlsPresetDirty;
        private static string controlsLastTiltFace;
        private static string controlsStatus = "";

        internal static bool ControlsWindowVisible => controlsWindowVisible;

        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Show_PartSculptor_control",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void ToggleControlsWindow()
        {
            if (!initialized || !HighLogic.LoadedSceneIsEditor || part == null)
            {
                return;
            }

            if (controlsWindowVisible && controlsWindowOwner == this)
            {
                CloseControlsWindow();
                return;
            }
            controlsWindowVisible = true;
            SelectControlsWindowPart(part);
            controlsWindowRect.width = Mathf.Min(680f, Mathf.Max(280f, Screen.width - 16f));
            controlsWindowRect.height = Mathf.Min(655f, Mathf.Max(260f, Screen.height - 24f));
            InspectorWindowPosition.KeepPartiallyVisible(ref controlsWindowRect);
            EditorPartSculptorControlsSelection.RememberPAWSelection();
        }

        internal static bool controlsSelectionQueued;
        internal static Part queuedControlsPart;

        // Avoid changing a separate IMGUI window's widget count in the middle
        // of another window's Layout/Repaint pass.
        internal static void RequestControlsWindowPart(Part selected)
        {
            if (!controlsWindowVisible)
            {
                return;
            }

            queuedControlsPart = selected;
            controlsSelectionQueued = true;
            EditorPartSculptorControlsSelection.RememberPAWSelection();
        }

        // Selection is independent of the module which originally opened the
        // window. A selected part without PartSculptor displays a placeholder.
        internal static void SelectControlsWindowPart(Part selected)
        {
            if (!controlsWindowVisible || !HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            if (selected != null && EditorLogic.fetch != null &&
                EditorLogic.fetch.ship != null &&
                !EditorLogic.fetch.ship.parts.Contains(selected))
            {
                return;
            }

            var next = selected?.FindModuleImplementing<ModulePartSculptor>();
            if (next != null && (!next.initialized || PartSculptorWhiteBlacklist.Locked(selected, "lockPart")))
            {
                next = null;
            }

            if (selected == controlsWindowSelectedPart && next == controlsWindowOwner)
            {
                return;
            }

            var previous = controlsWindowOwner;
            controlsWindowOwner = next;
            controlsWindowSelectedPart = selected;
            controlsWindowScroll = Vector2.zero;
            controlsStatus = "";
            for (int i = 0; i < 3; ++i)
            {
                controlsScaleDirty[i] = false;
            }

            controlsTiltDirty = false;
            controlsPresetDirty = false;
            next?.RefreshControlsWindowEdits(true);

            previous?.UpdateControlsWindowPAWLabel();

            if (next != null && next != previous)
            {
                next.UpdateControlsWindowPAWLabel();
            }
        }

        private void UpdateControlsWindowPAWLabel()
        {
            if (Events != null)
            {
                var action = Events["ToggleControlsWindow"];
                if (action != null)
                {
                    action.guiName = controlsWindowVisible && controlsWindowOwner == this
                        ? "Hide PartSculptor controls window"
                        : "Show PartSculptor controls window";
                }
            }
            MarkNumericTiltPAWDirty();
        }

        private static void CloseControlsWindow()
        {
            var previous = controlsWindowOwner;
            controlsWindowOwner = null;
            controlsWindowSelectedPart = null;
            controlsWindowVisible = false;
            controlsSelectionQueued = false;
            queuedControlsPart = null;
            previous?.UpdateControlsWindowPAWLabel();
        }

        private static void CloseControlsWindowFor(ModulePartSculptor module)
        {
            if (controlsWindowOwner != module)
            {
                return;
            }

            CloseControlsWindow();
        }

        internal static void CloseControlsWindowOnEditorExit()
        {
            if (controlsWindowVisible)
            {
                CloseControlsWindow();
            }
        }

        private void RefreshControlsWindowEdits(bool force)
        {
            if (controlsWindowOwner != this)
            {
                return;
            }

            float[] axes = { scaleX, scaleY, scaleZ };
            for (int i = 0; i < 3; ++i)
            {
                if (force || (!controlsScaleDirty[i] && !(ProportionsLocked && controlsScaleDriver >= 0 && controlsScaleDirty[controlsScaleDriver])))
                {
                    controlsScaleText[i] = axes[i].ToString("0.###", CultureInfo.InvariantCulture);
                }
            }

            if (force)
            {
                controlsScaleDriver = -1;
                Array.Clear(controlsScaleDirty, 0, 3);
            }
            if (force || !string.Equals(controlsLastTiltFace, numericTiltFace, StringComparison.Ordinal))
            {
                controlsTiltDirty = false;
                controlsLastTiltFace = numericTiltFace;
            }
            if (force || !controlsTiltDirty)
            {
                // Follow PAW's staged values if its float editors are in use.
                controlsTiltXText = numericTiltXDegrees.ToString("0.##", CultureInfo.InvariantCulture);
                controlsTiltZText = numericTiltZDegrees.ToString("0.##", CultureInfo.InvariantCulture);
            }
            if (force || !controlsPresetDirty)
            {
                controlsSelectedPreset = scalePreset;
            }
        }

        private static bool TryControlsFloat(string text, out float value)
        {
            return (float.TryParse(text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) ||
                float.TryParse(text, NumberStyles.Float,
                    CultureInfo.CurrentCulture, out value)) && !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void DrawControlsLabel(string label, string value)
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(label, GUILayout.Width(160f));
                GUILayout.Label(value ?? "", GUILayout.ExpandWidth(true));
            }
        }

        private static void DrawControlsSection(string caption)
        {
            var header = Styles.boldLabel;
            GUILayout.Label(caption, header);
        }

        private void ApplyControlsScale()
        {
            if (!CanUseScaleGizmo)
            {
                return;
            }

            var before = GizmoScale;
            var requested = before;
            int first = -1;
            int xz = -1;
            bool heightChanged = false;
            // Validate every staged edit before touching the part. Unedited
            // fields retain their exact live values, not rounded display text.
            for (int axis = 0; axis < 3; ++axis)
            {
                if (!controlsScaleDirty[axis])
                {
                    continue;
                }

                float value;
                if (!TryControlsFloat(controlsScaleText[axis], out value) ||
                    value < Settings.MinScale || value > Settings.MaxScale)
                {
                    controlsStatus = "Scale must be between " + Settings.MinScale +
                        " and " + Settings.MaxScale + ".";
                    return;
                }
                if (controlsScaleText[axis] == before[axis].ToString("0.###", CultureInfo.InvariantCulture) ||
                    Mathf.Abs(value - before[axis]) < 1e-5f)
                {
                    continue;
                }

                requested[axis] = value;
                if (first < 0)
                {
                    first = axis;
                }

                if (axis == 1)
                {
                    heightChanged = true;
                }
                else if (xz < 0)
                {
                    xz = axis;
                }
            }
            if (first < 0)
            {
                controlsStatus = "Scale already has the requested values.";
                for (int axis = 0; axis < 3; ++axis)
                {
                    controlsScaleDirty[axis] = false;
                }

                RefreshControlsWindowEdits(true);
                return;
            }

            // Linked edits must agree with the existing proportions. One
            // changed field drives its linked axes; conflicting staged edits
            // are not silently overwritten or applied in arbitrary order.
            int driver = ProportionsLocked ? first : lockMorphXZ ? xz : -1;
            if (driver >= 0)
            {
                float factor = requested[driver] / before[driver];
                for (int axis = 0; axis < 3; ++axis)
                {
                    if (axis == driver || (!ProportionsLocked && axis == 1) ||
                        Mathf.Abs(requested[axis] - before[axis]) < 1e-5f)
                    {
                        continue;
                    }

                    if (Mathf.Abs(requested[axis] - before[axis] * factor) > 0.001f)
                    {
                        controlsStatus = "Scale entries conflict with " +
                            (ProportionsLocked ? "Lock proportions" : "Lock X/Z") +
                            ". Change one linked axis or unlock it.";
                        return;
                    }
                }
            }

            EditorUndoSupport.RecordBeforeChange();
            if (ProportionsLocked)
            {
                SetGizmoAxis(first, requested[first]);
            }
            else if (lockMorphXZ && xz >= 0)
            {
                // The existing linked-X/Z safety path intentionally fixes Y.
                // If height is also edited, apply the shrinking operation
                // first to avoid needlessly hitting an intermediate volume cap.
                bool heightFirst = heightChanged && (requested.y < before.y ||
                    requested[xz] > before[xz]);
                if (heightFirst)
                {
                    SetGizmoAxis(1, requested.y);
                }

                SetGizmoAxis(xz, requested[xz]);
                if (heightChanged && !heightFirst)
                {
                    SetGizmoAxis(1, requested.y);
                }
            }
            else
            {
                SetGizmoScale(requested);
            }

            lastX = scaleX;
            lastY = scaleY;
            lastZ = scaleZ;
            bool constrained = false;
            var actual = GizmoScale;
            for (int axis = 0; axis < 3; ++axis)
            {
                if (Mathf.Abs(requested[axis] - before[axis]) >= 1e-5f &&
                    Mathf.Abs(actual[axis] - requested[axis]) >= 0.001f)
                {
                    constrained = true;
                }

                controlsScaleDirty[axis] = false;
            }
            controlsStatus = constrained ? "Scale constrained by proportions or safety limits." : "Scale applied.";
            controlsScaleDriver = -1;
            RefreshControlsWindowEdits(false);
        }

        private void SetControlsPerPartLock(bool morph, bool enabled)
        {
            if (!morph && WheelProportionsRequired)
            {
                return;
            }

            if (morph ? lockMorphXZ == enabled : lockAxes == enabled)
            {
                return;
            }

            EditorUndoSupport.RecordBeforeChange();
            if (morph)
            {
                lockMorphXZ = enabled;
            }
            else
            {
                lockAxes = enabled;
                if (enabled)
                {
                    for (int i = 0; i < 3; ++i)
                    {
                        if (controlsScaleDirty[i])
                        {
                            StageControlsAxis(i, controlsScaleText[i]);
                            break;
                        }
                    }
                }
                else if (controlsScaleDriver >= 0)
                {
                    // Keep the visible staged values when unlocking.
                    for (int i = 0; i < 3; ++i)
                    {
                        controlsScaleDirty[i] = true;
                    }

                    controlsScaleDriver = -1;
                }
            }
            // Both lock PAW fields have affectSymCounterparts = Editor.
            if (part != null)
            {
                foreach (var counterpart in part.symmetryCounterparts)
                {
                    var other = counterpart?.FindModuleImplementing<ModulePartSculptor>();
                    if (other == null)
                    {
                        continue;
                    }

                    if (morph)
                    {
                        other.lockMorphXZ = enabled;
                    }
                    else
                    {
                        other.lockAxes = enabled;
                    }

                    if (counterpart.PartActionWindow != null)
                    {
                        counterpart.PartActionWindow.displayDirty = true;
                    }
                }
            }

            MarkNumericTiltPAWDirty();
            FireEditorShipModified();
        }

        private void DrawControlsSharedToggles()
        {
            bool choice = GUILayout.Toggle(scaleChildren, global::KSP.Localization.Localizer.Format("#PartSculptor_Stretch_children"));
            if (choice != scaleChildren)
            {
                scaleChildren = choice;
                OnScaleChildrenModified(null);
                MarkNumericTiltPAWDirty();
            }
            choice = GUILayout.Toggle(matchNodeSizes, global::KSP.Localization.Localizer.Format("#PartSculptor_Match_node_sizes"));
            if (choice != matchNodeSizes)
            {
                matchNodeSizes = choice;
                OnMatchNodeSizesModified(null);
                MarkNumericTiltPAWDirty();
            }
            choice = GUILayout.Toggle(matchAttachedFaces, global::KSP.Localization.Localizer.Format("#PartSculptor_Match_attached_faces"));
            if (choice != matchAttachedFaces)
            {
                matchAttachedFaces = choice;
                OnMatchAttachedFacesModified(null);
                MarkNumericTiltPAWDirty();
            }
            choice = GUILayout.Toggle(copyAttachedMorphSteps, global::KSP.Localization.Localizer.Format("#PartSculptor_Copy_attached_morph_steps"));
            if (choice != copyAttachedMorphSteps)
            {
                copyAttachedMorphSteps = choice;
                OnCopyAttachedMorphStepsModified(null);
                MarkNumericTiltPAWDirty();
            }
        }

        private const float ControlsScaleStep = 0.05f;

        private void StepControlsAxis(int axis, float delta)
        {
            float value;
            if (!TryControlsFloat(controlsScaleText[axis], out value))
            {
                controlsStatus = "Enter a valid scale before adjusting it.";
                return;
            }
            float next = Mathf.Clamp(value + delta, Settings.MinScale, Settings.MaxScale);
            StageControlsAxis(axis, next.ToString("0.###", CultureInfo.InvariantCulture));
        }

        private void StageControlsAxis(int axis, string text)
        {
            controlsScaleText[axis] = text;
            controlsScaleDirty[axis] = true;
            if (!ProportionsLocked)
            {
                return;
            }

            controlsScaleDriver = axis;
            for (int i = 0; i < 3; ++i)
            {
                if (i != axis)
                {
                    controlsScaleDirty[i] = false;
                }
            }

            float value;
            if (!TryControlsFloat(text, out value) || value < Settings.MinScale ||
                value > Settings.MaxScale)
            {
                return;
            }

            var before = GizmoScale;
            var linked = ScaleMath.GizmoAxes(before.x, before.y, before.z,
                axis, value, true, Settings.MinScale, Settings.MaxScale);
            double[] values = { linked.X, linked.Y, linked.Z };
            for (int i = 0; i < 3; ++i)
            {
                if (i != axis)
                {
                    controlsScaleText[i] = values[i].ToString("0.###", CultureInfo.InvariantCulture);
                }
            }
        }

        private bool HasControlsScaleChange()
        {
            var before = GizmoScale;
            bool changed = false;
            for (int i = 0; i < 3; ++i)
            {
                if (!controlsScaleDirty[i])
                {
                    continue;
                }

                float value;
                if (!TryControlsFloat(controlsScaleText[i], out value) ||
                    value < Settings.MinScale || value > Settings.MaxScale)
                {
                    return false;
                }

                if (controlsScaleText[i] == before[i].ToString("0.###", CultureInfo.InvariantCulture))
                {
                    continue;
                }

                if (ProportionsLocked)
                {
                    var linked = ScaleMath.GizmoAxes(before.x, before.y, before.z,
                        i, value, true, Settings.MinScale, Settings.MaxScale);
                    if (Math.Abs(linked.X - before.x) >= 1e-5 || Math.Abs(linked.Y - before.y) >= 1e-5 ||
                        Math.Abs(linked.Z - before.z) >= 1e-5)
                    {
                        changed = true;
                    }
                }
                else if (Mathf.Abs(value - before[i]) >= 1e-5f)
                {
                    changed = true;
                }
            }
            return changed;
        }

        private void DrawControlsAxis(int axis, string caption)
        {
            GUILayout.Label(caption, GUILayout.ExpandWidth(false));
            if (GUILayout.Button("-", GUILayout.Width(22f)))
            {
                StepControlsAxis(axis, -ControlsScaleStep);
            }
            // Reserve approximately half the previous flexible field width.
            float fieldWidth = Mathf.Clamp((controlsWindowRect.width - 330f) / 6f, 18f, 58f);
            string changed = GUILayout.TextField(controlsScaleText[axis] ?? "", 24,
                GUILayout.Width(fieldWidth));
            if (changed != controlsScaleText[axis])
            {
                StageControlsAxis(axis, changed);
            }
            if (GUILayout.Button("+", GUILayout.Width(22f)))
            {
                StepControlsAxis(axis, ControlsScaleStep);
            }
        }

        private void DrawControlsScaleRow()
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Scale"), GUILayout.ExpandWidth(false));
                DrawControlsAxis(0, "X (width):");
                DrawControlsAxis(1, "Y (height):");
                DrawControlsAxis(2, "Z (depth):");
            }
            using (new GUILayout.HorizontalScope())
            {
                bool lockEnabled = GUI.enabled;
                GUI.enabled = lockEnabled && !WheelProportionsRequired;
                bool choice = GUILayout.Toggle(ProportionsLocked, WheelProportionsRequired
                    ? global::KSP.Localization.Localizer.Format("#PartSculptor_Lock_proportions_required") : global::KSP.Localization.Localizer.Format("#PartSculptor_Lock_proportions"));
                GUI.enabled = lockEnabled;
                if (!WheelProportionsRequired && choice != lockAxes)
                {
                    SetControlsPerPartLock(false, choice);
                }

                GUILayout.FlexibleSpace();
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && HasControlsScaleChange();
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Apply"), GUILayout.Width(66f)))
                {
                    ApplyControlsScale();
                }

                GUI.enabled = enabled;
            }
            GUILayout.Space(10);
        }

        private void DrawControlsPresets()
        {
            string[] choices = ScalePresetRegistry.AbsoluteOptionNames();
            if (choices.Length == 0)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_No_scale_presets_availabl"));
                return;
            }
            int index = Array.IndexOf(choices, controlsSelectedPreset);
            if (index < 0)
            {
                index = 0;
            }

            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Scale_preset"), GUILayout.Width(160f));
                if (GUILayout.Button("<", GUILayout.Width(28f)))
                {
                    index = (index + choices.Length - 1) % choices.Length;
                    controlsPresetDirty = true;
                }
                var presetLabelStyle = Styles.centeredLabel;
                GUILayout.Label(controlsSelectedPreset ?? choices[index],
                    presetLabelStyle, GUILayout.Width(120f));
                if (GUILayout.Button(">", GUILayout.Width(28f)))
                {
                    index = (index + 1) % choices.Length;
                    controlsPresetDirty = true;
                }
                controlsSelectedPreset = choices[index];
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Apply"), GUILayout.Width(62f)))
                {
                    if (ScalePresetRegistry.Find(controlsSelectedPreset) != null &&
                        controlsSelectedPreset != "Custom")
                    {
                        EditorUndoSupport.RecordBeforeChange();
                        ApplyPreset(controlsSelectedPreset);
                        controlsPresetDirty = false;
                        RefreshControlsWindowEdits(true);
                        controlsStatus = "Preset applied: " + controlsSelectedPreset;
                    }
                }
            }
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Browse_presets")))
                {
                    ShowPresets();
                }

                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Repeat_preset")))
                {
                    EditorUndoSupport.RecordBeforeChange();
                    controlsPresetDirty = false;
                    RepeatPreset();
                    RefreshControlsWindowEdits(true);
                }
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Reset_scale")))
                {
                    EditorUndoSupport.RecordBeforeChange();
                    controlsPresetDirty = false;
                    ResetScale();
                    RefreshControlsWindowEdits(true);
                }
                bool swapEnabled = GUI.enabled;
                GUI.enabled = swapEnabled && !WheelProportionsRequired;
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Swap_X_Z")))
                {
                    EditorUndoSupport.RecordBeforeChange();
                    controlsPresetDirty = false;
                    SwapXZ();
                    RefreshControlsWindowEdits(true);
                }
                GUI.enabled = swapEnabled;
            }
        }

        private static string TotalTiltText(string display)
        {
            if (string.IsNullOrEmpty(display))
            {
                return "0.0°";
            }

            int details = display.IndexOf(" (");
            return details < 0 ? display : display.Substring(0, details);
        }

        private void DrawControlsNumericTilt()
        {
            // Face tilt occupies the left half; keep the X/Z lock on the right.
            float halfWidth = Mathf.Max(0f, (controlsWindowRect.width - 48f) * 0.5f);
            using (new GUILayout.HorizontalScope())
            {
                string bottom = "Bottom: " + TotalTiltText(displayBottomFaceTilt);
                string top = "Top: " + TotalTiltText(displayTopFaceTilt);
                var tiltReadoutStyle = Styles.internalOverwriteWordWrap;
                //{
                //alignment = TextAnchor.MiddleLeft,
                //wordWrap = true
                //};
                GUILayout.Label(new GUIContent("Face Tilt:" + "  " + bottom + "  " + top,
                    "Bottom: " + displayBottomFaceTilt + "\nTop: " + displayTopFaceTilt),
                    tiltReadoutStyle, GUILayout.Width(halfWidth));
                bool choice = GUILayout.Toggle(lockMorphXZ, global::KSP.Localization.Localizer.Format("#PartSculptor_Lock_X_Z"), GUILayout.Width(halfWidth));
                if (choice != lockMorphXZ)
                {
                    SetControlsPerPartLock(true, choice);
                }
            }

            // Size the selector independently of the available row width.
            // Let the three input rows define the height of this horizontal
            // group, and stretch the Apply button to fill that height.
            float labelWidth = Mathf.Clamp(controlsWindowRect.width * 0.23f, 85f, 150f);
            float selectorWidth = Mathf.Clamp(controlsWindowRect.width * 0.22f, 80f, 140f);
            float applyWidth = Mathf.Clamp(controlsWindowRect.width * 0.26f, 90f, 175f);
            using (new GUILayout.HorizontalScope(GUILayout.ExpandHeight(false)))
            {
                using (new GUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                {
                    using (new GUILayout.HorizontalScope())
                    {
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Tilt_face"), GUILayout.Width(labelWidth));
                        int selected = numericTiltFace == "Bottom" ? 0 : 1;
                        int next = GUILayout.SelectionGrid(selected, new[] { "Bottom", "Top" }, 2,
                            GUILayout.Width(selectorWidth));
                        if (selected != next)
                        {
                            numericTiltFace = next == 0 ? "Bottom" : "Top";
                            OnNumericTiltFaceChanged(null, null);
                            controlsTiltDirty = false;
                            controlsLastTiltFace = numericTiltFace;
                            RefreshControlsWindowEdits(false);
                        }
                    }
                    using (new GUILayout.HorizontalScope())
                    {
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Tilt_X_degrees"), GUILayout.Width(labelWidth));
                        string changed = GUILayout.TextField(controlsTiltXText ?? "", 24, GUILayout.Width(60));
                        if (changed != controlsTiltXText)
                        {
                            controlsTiltXText = changed;
                            controlsTiltDirty = true;
                        }
                    }
                    using (new GUILayout.HorizontalScope())
                    {
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Tilt_Z_degrees"), GUILayout.Width(labelWidth));
                        string changed = GUILayout.TextField(controlsTiltZText ?? "", 24, GUILayout.Width(60));
                        if (changed != controlsTiltZText)
                        {
                            controlsTiltZText = changed;
                            controlsTiltDirty = true;
                        }
                    }
                }
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Apply_face_tilt"), GUILayout.Width(applyWidth),
                    GUILayout.ExpandHeight(true)))
                {
                    float degreesX, degreesZ;
                    if (!TryControlsFloat(controlsTiltXText, out degreesX) ||
                        !TryControlsFloat(controlsTiltZText, out degreesZ) ||
                        Mathf.Abs(degreesX) >= 89f || Mathf.Abs(degreesZ) >= 89f)
                    {
                        controlsStatus = "Enter finite X/Z angles between -89 and 89 degrees.";
                    }
                    else
                    {
                        numericTiltXDegrees = degreesX;
                        numericTiltZDegrees = degreesZ;
                        ApplyNumericFaceTilt();
                        controlsStatus = numericTiltStatus;
                        if (controlsStatus.StartsWith("Applied ", StringComparison.Ordinal) ||
                            controlsStatus.StartsWith("Face already has", StringComparison.Ordinal))
                        {
                            controlsTiltDirty = false;
                            RefreshControlsWindowEdits(false);
                        }
                    }
                }
            }
            GUILayout.Label("Numeric tilt status: " +
                (controlsTiltDirty ? "Pending — click Apply face tilt" : numericTiltStatus));
        }

        private void DrawControlsActions()
        {
            // A single size for all actions, capped at 250px at normal window sizes.
            float actionWidth = Mathf.Min(250f, Mathf.Max(60f,
                (controlsWindowRect.width - 64f) * 0.5f));
            var actionStyle = Styles.buttonWrap;
            float actionHeight = 24f;
            // Account for the active skin and wrapping on narrower windows.
            foreach (string caption in new[] { "Hide face morph handles", "Show face morph handles",
                "Reset face morph", "Hide scaling gizmo", "Show scaling gizmo", "Show scaled values",
                "Export morphed part...", "Fuel Switch Configs",
                "Match face to parent now", "Revert to stock" })
            {
                actionHeight = Mathf.Max(actionHeight, actionStyle.CalcHeight(new GUIContent(caption), actionWidth));
            }

            GUILayoutOption[] actionSize = { GUILayout.Width(actionWidth), GUILayout.Height(actionHeight) };
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(FaceMorphGizmo.IsFor(this)
                    ? "Hide face morph handles" : "Show face morph handles", actionStyle, actionSize))
                {
                    ToggleFaceMorphGizmo();
                }

                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Reset face morph", actionStyle, actionSize))
                {
                    EditorUndoSupport.RecordBeforeChange();
                    ResetFaceMorph();
                }
                GUILayout.FlexibleSpace();
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(ScaleGizmo.IsFor(this)
                    ? "Hide scaling gizmo" : "Show scaling gizmo", actionStyle, actionSize))
                {
                    ToggleScalingGizmo();
                }

                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Show scaled values", actionStyle, actionSize))
                {
                    ShowScaledValues();
                }

                GUILayout.FlexibleSpace();
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Export morphed part...", actionStyle, actionSize))
                {
                    ExportMorphedPart();
                }

                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Fuel Switch Configs", actionStyle, actionSize))
                {
                    FuelSwitchConfigurator.EditorWindow.OpenForSculptedPart(this);
                }

                GUILayout.FlexibleSpace();
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Match face to parent now", actionStyle, actionSize))
                {
                    EditorUndoSupport.RecordBeforeChange();
                    MatchFaceToParentNow();
                }
                GUILayout.FlexibleSpace();
                bool revertEnabled = GUI.enabled;
                GUI.enabled = revertEnabled && CanRevertToStock;
                if (GUILayout.Button("Revert to stock", actionStyle, actionSize))
                {
                    RevertToStock();
                }

                GUI.enabled = revertEnabled;
                GUILayout.FlexibleSpace();
            }
        }

        // These are craft-instance data, not changes to the global part definition.
        [KSPField(isPersistant = true)] public string sculptedFuelSnapshot = "";
        [KSPField(isPersistant = true)] public string sculptedFuelBlocks = "";

        private void DrawControlsWindowContents(int id)
        {
            GUILayout.Space(25f);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Part"), GUILayout.ExpandWidth(false));
                // Use the active skin so the highlighted part name remains
                // legible with either of the PartSculptor window skins.
                var partNameStyle = Styles.boldLabel;
                //{
                //fontStyle = FontStyle.Bold
                //};
                GUILayout.Label(part.partInfo != null ? part.partInfo.title : part.name,
                    partNameStyle, GUILayout.ExpandWidth(true));
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Close"), GUILayout.Width(66f)) | WindowCloseButton.Draw(controlsWindowRect))
                {
                    CloseControlsWindowFor(this);
                }
            }
            bool hidePAW = GUILayout.Toggle(Settings.HidePartSculptorPAWControls,
                global::KSP.Localization.Localizer.Format("#PartSculptor_Hide_other_PartSculptor_P"));
            if (hidePAW != Settings.HidePartSculptorPAWControls)
            {
                string preferenceError;
                controlsStatus = !ScaleUserSettings.SaveHidePAWOnly(hidePAW, out preferenceError)
                    ? preferenceError
                    : hidePAW
                    ? "PartSculptor PAW controls hidden." : "PartSculptor PAW controls restored.";
            }
            // Keep the live calculated readouts pinned above the scroll area.
            using (new GUILayout.VerticalScope(GUI.skin.box))
            {
                DrawControlsSection("Calculated values");
                DrawControlsLabel("Volume multiplier", displayVolume);
                DrawControlsLabel("Dry mass", displayDryMass);
                DrawControlsLabel("Dry cost", displayDryCost);
                DrawControlsLabel("Tank capacity", displayCapacity);
                DrawControlsLabel("Scale safety", displayScaleSafety);
                DrawControlsLabel("Career scale limits", displayCareerLimits);
            }

            controlsWindowScroll = GUILayout.BeginScrollView(controlsWindowScroll, false, true);
            bool mayScale = CanUseScaleGizmo;
            bool enabled = GUI.enabled;
            using (new GUILayout.VerticalScope(GUI.skin.box))
            {
                DrawControlsSection("Scaling");
                if (!mayScale && !string.IsNullOrEmpty(restrictedReason))
                {
                    GUILayout.Label("Scaling restricted: " + restrictedReason);
                }

                GUI.enabled = enabled && mayScale;
                DrawControlsPresets();
                GUILayout.Space(10);
                DrawControlsScaleRow();
                GUI.enabled = enabled;
            }

            using (new GUILayout.VerticalScope(GUI.skin.box))
            {
                DrawControlsSection("Attachment options");
                DrawControlsSharedToggles();
            }

            using (new GUILayout.VerticalScope(GUI.skin.box))
            {
                DrawControlsSection("Morphing");
                GUI.enabled = enabled && CanEditGeometry;
                DrawControlsNumericTilt();
                GUI.enabled = enabled;
            }

            using (new GUILayout.VerticalScope(GUI.skin.box))
            {
                DrawControlsSection("Actions");
                DrawControlsActions();
            }
            GUILayout.EndScrollView();
            // Validation and action feedback should remain visible even if
            // the relevant section is not near the end of the scroll view.
            GUILayout.Label(string.IsNullOrEmpty(controlsStatus) ? " " : controlsStatus);
            OpaqueTooltip.Hover(GUI.tooltip, controlsWindowRect.width, controlsWindowRect.height);
            // The whole window can be dragged from any area not consumed by
            // an interactive control. Register the drag region LAST, so text
            // fields, toggles, buttons, and scrollbars keep their input.
            GUI.DragWindow();
        }

        private static void DrawControlsWindowForSelectedPart(int id)
        {
            var module = controlsWindowOwner;
            if (module != null && module.part != null && !PartSculptorWhiteBlacklist.Locked(module.part, "lockPart"))
            {
                module.RefreshControlsWindowEdits(false);
                module.DrawControlsWindowContents(id);
                return;
            }
            GUILayout.Space(25f);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(controlsWindowSelectedPart == null
                    ? global::KSP.Localization.Localizer.Format("#PartSculptor_Select_a_craft_part_to_di")
                    : global::KSP.Localization.Localizer.Format("#PartSculptor_This_part_has_no_PartScul"), GUILayout.ExpandWidth(true));
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Close"), GUILayout.Width(66f)) | WindowCloseButton.Draw(controlsWindowRect))
                {
                    CloseControlsWindow();
                }
            }
            // Also allow whole-window dragging for the no-selection placeholder.
            GUI.DragWindow();
        }

        internal static void DrawControlsWindow()
        {
            if (!controlsWindowVisible || !HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            controlsWindowRect.width = Mathf.Min(controlsWindowRect.width, Screen.width - 8f);
            controlsWindowRect.height = Mathf.Min(controlsWindowRect.height, Screen.height - 8f);
            InspectorWindowPosition.KeepPartiallyVisible(ref controlsWindowRect);
            var previousSkin = GUI.skin;
            try
            {
                GUI.skin = ScaleUserSettings.WindowSkin(previousSkin);
                // Stable ID: changing selected parts must not replace the IMGUI window.
                controlsWindowRect = ClickThruBlocker.GUIWindow(0x51439,
                    controlsWindowRect, DrawControlsWindowForSelectedPart,
                    "PartSculptor - All Controls");
                InspectorWindowPosition.KeepPartiallyVisible(ref controlsWindowRect);
            }
            finally { GUI.skin = previousSkin; }
        }
    }

    // A single editor-scene host, not an IMGUI window per PartModule.
    // A PAW opening and the stock editor's selected/held part both update the
    // controls window. The inspector also calls SelectControlsWindowPart.
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    internal sealed class EditorPartSculptorControlsSelection : MonoBehaviour
    {
        private static EditorPartSculptorControlsSelection instance;
        private Part lastNativeSelection;

        private void Start()
        {
            instance = this;
            lastNativeSelection = EditorLogic.fetch != null ? EditorLogic.SelectedPart : null;
            GameEvents.onPartActionUICreate.Add(OnPartActionUICreate);
        }

        internal static void RememberPAWSelection()
        {
            if (instance != null)
            {
                instance.lastNativeSelection = EditorLogic.fetch != null
                ? EditorLogic.SelectedPart : null;
            }
        }

        private void OnPartActionUICreate(Part selected)
        {
            lastNativeSelection = EditorLogic.fetch != null ? EditorLogic.SelectedPart : null;
            ModulePartSculptor.RequestControlsWindowPart(selected);
        }

        private void Update()
        {
            if (!ModulePartSculptor.ControlsWindowVisible)
            {
                return;
            }

            if (ModulePartSculptor.controlsSelectionQueued)
            {
                var queued = ModulePartSculptor.queuedControlsPart;
                ModulePartSculptor.controlsSelectionQueued = false;
                ModulePartSculptor.queuedControlsPart = null;
                ModulePartSculptor.SelectControlsWindowPart(queued);
                return;
            }
            var selected = EditorLogic.fetch != null ? EditorLogic.SelectedPart : null;
            if (selected != lastNativeSelection)
            {
                lastNativeSelection = selected;
                // Do not clear the last meaningful choice when KSP releases
                // a part from the mouse. Retain that part until another choice.
                if (selected != null)
                {
                    ModulePartSculptor.SelectControlsWindowPart(selected);
                }
            }
        }

        private void OnGUI()
        {
            ModulePartSculptor.DrawControlsWindow();
        }

        private void OnDestroy()
        {
            GameEvents.onPartActionUICreate.Remove(OnPartActionUICreate);
            if (instance == this)
            {
                instance = null;
            }

            ModulePartSculptor.CloseControlsWindowOnEditorExit();
        }
    }
}
