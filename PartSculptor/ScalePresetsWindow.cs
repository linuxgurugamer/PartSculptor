// PAW-accessible preset browser for ALL absolute and relative definitions.
// The absolute-only quick selector is in the part action window.
using System;
using System.Collections.Generic;
using System.Globalization;

using ClickThroughFix;

using UnityEngine;

namespace PartSculptor
{
    internal static class ScalePresetsWindow
    {
        private const int WindowId = 0x514341;
        private static Rect window = new Rect(170f, 125f, 410f, 554f);
        private static Vector2 scroll;
        private static ModulePartSculptor owner;
        private static List<ScalePresetDefinition> all = new List<ScalePresetDefinition>();
        private static List<ScalePresetDefinition> visiblePresets = new List<ScalePresetDefinition>();
        private static bool showAbsolute = false;   // Default to relative-only view.
        private static bool showRelative = true;
        private static bool? queuedShowAbsolute;
        private static bool? queuedShowRelative;
        private static string selectedKey;
        private static string queuedSelection;
        private static string queuedApply;
        private static bool closeQueued;
        private static string status = "";

        internal static void Toggle(ModulePartSculptor module)
        {
            if (module == null || !HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            if (owner == module)
            {
                CloseFor(module);
                return;
            }
            owner = module;
            selectedKey = ScalePresetRegistry.Key(module.LastAppliedPreset,
                module.LastAppliedRelative);
            queuedSelection = null;
            queuedApply = null;
            queuedShowAbsolute = null;
            queuedShowRelative = null;
            showAbsolute = false;
            showRelative = true;
            closeQueued = false;
            status = "Choose a preset, then click Apply.";
            Refresh();
            InspectorWindowPosition.KeepPartiallyVisible(ref window);
        }

        internal static void CloseFor(ModulePartSculptor module)
        {
            if (owner != module)
            {
                return;
            }

            owner = null;
            queuedSelection = null;
            queuedApply = null;
            queuedShowAbsolute = null;
            queuedShowRelative = null;
            closeQueued = false;
        }

        private static void Refresh()
        {
            all = ScalePresetRegistry.All();
            visiblePresets.Clear();
            foreach (var preset in all)
            {
                if (preset.Relative ? showRelative : showAbsolute)
                {
                    visiblePresets.Add(preset);
                }
            }

            bool found = false;
            foreach (var preset in visiblePresets)
            {
                if (string.Equals(ScalePresetRegistry.Key(preset), selectedKey,
                        StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                selectedKey = visiblePresets.Count > 0 ?
                    ScalePresetRegistry.Key(visiblePresets[0]) : null;
            }
        }

        // Apply button actions in PartModule.Update, never while building an
        // IMGUI layout: CommitChange can fire editor events and rebuild PAWs.
        internal static void ProcessPendingFor(ModulePartSculptor module)
        {
            if (owner == null || owner != module)
            {
                return;
            }

            if (closeQueued)
            {
                CloseFor(module);
                return;
            }
            if (queuedSelection != null)
            {
                selectedKey = queuedSelection;
                queuedSelection = null;
            }
            if (queuedApply != null)
            {
                string key = queuedApply;
                queuedApply = null;
                var choice = ScalePresetRegistry.FindByKey(key);
                if (choice != null)
                {
                    owner.ApplyNamedPresetFromEditor(choice.Name, choice.Relative);
                    status = "Applied " + choice.Name +
                        (choice.Relative ? " [relative]." : " [absolute].");
                }
            }
        }

        internal static void DrawFor(ModulePartSculptor module)
        {
            if (owner == null || owner != module || !HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            if (Event.current.type == EventType.Layout)
            {
                if (queuedShowAbsolute.HasValue)
                {
                    showAbsolute = queuedShowAbsolute.Value;
                    queuedShowAbsolute = null;
                }
                if (queuedShowRelative.HasValue)
                {
                    showRelative = queuedShowRelative.Value;
                    queuedShowRelative = null;
                }
                Refresh();
            }
            if (owner == null)
            {
                return;
            }

            var previous = GUI.skin;
            try
            {
                GUI.skin = ScaleUserSettings.WindowSkin(previous);
                window = ClickThruBlocker.GUIWindow(WindowId, window, DrawWindow,
                    "PartSculptor - Presets");
                InspectorWindowPosition.KeepPartiallyVisible(ref window);
            }
            finally { GUI.skin = previous; }
        }

        private static string Axes(ScalePresetDefinition p)
        {
            return p.X.ToString("G5", CultureInfo.InvariantCulture) + " / " +
                p.Y.ToString("G5", CultureInfo.InvariantCulture) + " / " +
                p.Z.ToString("G5", CultureInfo.InvariantCulture);
        }

        private static void DrawWindow(int id)
        {
            GUILayout.Space(24f);
            using (new GUILayout.HorizontalScope())
            {
                bool nextAbsolute = GUILayout.Toggle(showAbsolute, "");
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Show_absolute"));
                GUILayout.FlexibleSpace();
                bool nextRelative = GUILayout.Toggle(showRelative, "");
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Show_relative"));
                GUILayout.FlexibleSpace();
                // Do not mutate the visible list during Repaint: it changes
                // GUILayout control counts and causes Unity IMGUI exceptions.
                if (nextAbsolute != showAbsolute)
                {
                    queuedShowAbsolute = nextAbsolute;
                }

                if (nextRelative != showRelative)
                {
                    queuedShowRelative = nextRelative;
                }
            }
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
            foreach (var preset in visiblePresets)
            {
                bool selected = string.Equals(selectedKey,
                    ScalePresetRegistry.Key(preset), StringComparison.OrdinalIgnoreCase);
                string line = (selected ? "> " : "  ") + preset.Name +
                    "  [" + (preset.Relative ? "relative" : "absolute") + "]  " + Axes(preset);
                if (GUILayout.Button(line))
                {
                    queuedSelection = ScalePresetRegistry.Key(preset);
                }
            }
            if (visiblePresets.Count == 0)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_No_presets_shown_Enable_e"));
            }

            GUILayout.EndScrollView();
            var current = visiblePresets.Count > 0 ?
                ScalePresetRegistry.FindByKey(selectedKey) : null;
            GUILayout.Label(current == null ? global::KSP.Localization.Localizer.Format("#PartSculptor_No_preset_selected") :
                "Selected: " + current.Name +
                (current.Relative ? " (multiplies current scales)" : " (sets absolute scales)"));
            GUILayout.Label(status, GUILayout.MinHeight(24f));
            using (new GUILayout.HorizontalScope())
            {
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && current != null;
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Apply_selected"), GUILayout.Width(155f)))
                {
                    queuedApply = selectedKey;
                }

                GUI.enabled = enabled;
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Close"), GUILayout.Width(105f)) | WindowCloseButton.Draw(window))
                {
                    closeQueued = true;
                }
            }
            GUI.DragWindow();
        }
    }
}
