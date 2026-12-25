// Two-pane, read-only inspector for the editor craft / active flight vessel.
// ToolbarController handles the stock and optional Blizzy toolbar button.
// ClickThroughBlocker prevents clicks through the window into the editor/flight scene.
using ClickThroughFix;

using KSP.UI.Screens;

using System;
using System.Collections.Generic;

using ToolbarControl_NS;

using UnityEngine;
using UnityEngine.EventSystems;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{


    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    internal sealed class EditorVesselInspector : VesselInspectorHost
    {
    }

    [KSPAddon(KSPAddon.Startup.Flight, false)]
    internal sealed class FlightVesselInspector : VesselInspectorHost
    {
    }

    // A single host exists in each supported scene, not one per part.
    internal abstract class VesselInspectorHost : MonoBehaviour
    {
        internal const string ModId = "PartSculptor_NS";
        private const string ToolbarId = "PartSculptorVesselInspector";
        private const float SideWidth = 270f;
        private const float TitleGap = 24f;
        private const float MinWindowWidth = 560f;
        private const float MinWindowHeight = 350f;
        private const float ResizeGripSize = 24f;

        private const string LargeIcon = "PartSculptor/PluginData/Icons/inspector_38";
        private const string SmallIcon = "PartSculptor/PluginData/Icons/inspector_24";

        private readonly List<Part> parts = new List<Part>();
        private Vector2 partScroll;
        private Rect windowRect;
        // The grip is an IMGUI hot control, so dragging it cannot also drag
        // the window or click a part underneath. Dimensions are session-local.
        private bool resizing;
        private int resizeHotControlId;
        private Vector2 resizeStartMouse;
        private Vector2 resizeStartSize;
        private Vector2 requestedSize;
        private bool sizeChangePending;
        private static ToolbarControl toolbarControl;
        private bool visible;
        private bool scaledPartsOnly = true; // Show only resized parts when the inspector first opens.
        // Empty means no name filter. A pending value is applied on Layout, not
        // mid-IMGUI event, so the list keeps a stable control count.
        private string nameFilter = "";
        private string pendingNameFilter = "";
        private bool nameFilterChangeQueued;
        // The hover highlight is temporary and restores the part's existing visual state.
        private static readonly Color HoverPartColor = new Color(0.3f, 0.95f, 0.4f, 1f);
        private Part hoveredPart;
        private bool hoveredWasHighlighted;
        private Part.HighlightType hoveredHighlightType;
        private Color hoveredHighlightColor;
        // Inspect-only mode temporarily disables stock editor part pickup while
        // leaving our independent camera raycast active. Session-local setting.
        private bool inspectOnlyMode;
        private string inspectOnlyLockId;
        private bool inspectOnlyLockHeld;
        private bool warnedUnavailableLock;
        private bool pendingScaledPartsOnly;
        private bool filterChangeQueued;
        private int totalPartCount;
        private Part selectedPart;
        private Part queuedPart;
        private bool selectionQueued;
        // Open/close the preset editor in Update, outside any IMGUI event, so
        // its PartModule host does not gain/lose controls between passes.
        private ModulePartSculptor queuedPresetEditorOwner;
        private bool presetEditorToggleQueued;
        private ModulePartSculptor queuedControlsOwner;
        private bool settingsToggleQueued;
        private readonly ScaleSettingsWindow settingsWindow = new ScaleSettingsWindow();
        private ScaledValuesWindow selectedReport = new ScaledValuesWindow();
        private int instanceID;
        protected void Start()
        {
            instanceID = GetInstanceID() ^ 0x41553;
            // KSP fires this when a part action menu is created by right-clicking
            // a part. It complements raycast picking for parts with unusual colliders.
            GameEvents.onPartActionUICreate.Add(OnPartActionUICreate);
            if (toolbarControl == null)
            {
                try
                {
                    toolbarControl = gameObject.AddComponent<ToolbarControl>();
                    var scenes =
                        ApplicationLauncher.AppScenes.VAB | ApplicationLauncher.AppScenes.SPH |
                        ApplicationLauncher.AppScenes.FLIGHT | ApplicationLauncher.AppScenes.MAPVIEW;

                    toolbarControl.AddToAllToolbars(Open, Hide, scenes, ModId, ToolbarId,
                        LargeIcon, SmallIcon, "Inspect PartSculptor values on every vessel part");
                }
                catch (Exception e)
                {
                    Log.Error("Unable to create ToolbarController button: " + e);
                }
            }
        }

        // Follow clicks on current-craft parts when the inspector is open.
        // In inspect-only mode KSP part-picking is locked separately, but the
        // raycast still selects the report. Apply the selection on IMGUI Layout.
        private void Update()
        {
            if (settingsToggleQueued)
            {
                settingsToggleQueued = false;
                if (visible)
                {
                    settingsWindow.Toggle();
                }
            }
            settingsWindow.ProcessPending();
            // Handle the button from the preceding OnGUI event before the next
            // Layout/Repaint cycle begins. A toggle during Layout can otherwise
            // desynchronize this window and the separate PartModule.OnGUI host.
            if (presetEditorToggleQueued)
            {
                var target = queuedPresetEditorOwner;
                presetEditorToggleQueued = false;
                queuedPresetEditorOwner = null;
                if (visible && HighLogic.LoadedSceneIsEditor &&
                    target != null && target.part != null && IsCurrentCraftPart(target.part))
                {
                    ScalePresetEditor.Toggle(target);
                }
            }
            // Open or select the requested controls window outside the inspector's IMGUI pass.
            var controlsTarget = queuedControlsOwner;
            queuedControlsOwner = null;
            if (visible && HighLogic.LoadedSceneIsEditor && controlsTarget != null &&
                controlsTarget.part != null && IsCurrentCraftPart(controlsTarget.part))
            {
                if (ModulePartSculptor.ControlsWindowVisible)
                {
                    ModulePartSculptor.RequestControlsWindowPart(controlsTarget.part);
                }
                else
                {
                    controlsTarget.ToggleControlsWindow();
                }
            }
            SyncInspectOnlyLock();
            if (!visible || (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight))
            {
                return;
            }
            // Inspect-only selection uses left click. Right clicks in normal
            // mode still follow the PAW event and the existing scene raycast.
            if (!Input.GetMouseButtonDown(0) &&
                (inspectOnlyMode || !Input.GetMouseButtonDown(1)))
            {
                return;
            }

            if (HighLogic.LoadedSceneIsFlight && MapView.MapIsEnabled)
            {
                return;
            }

            var mouse = Input.mousePosition;
            if (mouse.x < 0f || mouse.y < 0f || mouse.x >= Screen.width || mouse.y >= Screen.height)
            {
                return;
            }
            // IMGUI coordinates have their origin at the top-left; mouse positions
            // from Input have their origin at the bottom-left.
            if (windowRect.Contains(new Vector2(mouse.x, Screen.height - mouse.y)))
            {
                return;
            }
            // Don't treat clicks on the stock UI, PAWs or part palette as craft clicks.
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }
            // EditorLogic.mouseOverGUI is not available in KSP 1.12.x.
            // The EventSystem check above and our own window bounds check
            // guard UI clicks without relying on that removed member.

            var clicked = PickCurrentCraftPart(mouse);
            if (clicked == null)
            {
                return;
            }

            QueueSceneSelection(clicked);
        }

        private void OnPartActionUICreate(Part part)
        {
            // A stock PAW click isn't needed for inspect-only selection;
            // avoid replacing the report with an unrelated PAW selection.
            if (visible && !inspectOnlyMode && IsCurrentCraftPart(part))
            {
                QueueSceneSelection(part);
            }
        }

        // Only the native editor picking action is locked; the inspector keeps
        // receiving input and ClickThroughBlocker still handles window clicks.
        // Resolve control names at runtime for compatibility with KSP builds
        // where particular input lock flags may be unavailable.
        private static ControlTypes GetNamedControl(string name)
        {
            ControlTypes result;
            return Enum.TryParse(name, out result) && Enum.IsDefined(typeof(ControlTypes), result)
                ? result : (ControlTypes)0;
        }

        private ControlTypes InspectOnlyControlMask()
        {
            if (HighLogic.LoadedSceneIsEditor)
            {
                var specific = GetNamedControl("EDITOR_PAD_PICK_PLACE");
                if (specific != (ControlTypes)0)
                {
                    return specific;
                }
                // Some builds expose the aggregate editor lock but not the
                // granular pickup lock. This fallback is more restrictive.
                return GetNamedControl("EDITOR_LOCK");
            }
            return (ControlTypes)0;
        }

        private void SyncInspectOnlyLock()
        {
            // Inspect-only is an editor feature. Flight always uses normal
            // part clicks, and must never retain an editor input lock.
            if (!HighLogic.LoadedSceneIsEditor)
            {
                inspectOnlyMode = false;
                ReleaseInspectOnlyLock();
                return;
            }
            bool wanted = visible && inspectOnlyMode;
            if (!wanted)
            {
                ReleaseInspectOnlyLock();
                return;
            }
            if (inspectOnlyLockHeld)
            {
                return;
            }

            if (inspectOnlyLockId == null)
            {
                inspectOnlyLockId = "PartSculptorInspector_InspectOnly_" + GetInstanceID();
            }

            var mask = InspectOnlyControlMask();
            if (mask == (ControlTypes)0)
            {
                if (!warnedUnavailableLock)
                {
                    warnedUnavailableLock = true;
                    Log.Warning("Inspect-only: KSP input control mask unavailable in this scene; stock part actions may still occur.");
                }
                return;
            }
            InputLockManager.SetControlLock(mask, inspectOnlyLockId);
            inspectOnlyLockHeld = true;
        }

        private void ReleaseInspectOnlyLock()
        {
            if (!inspectOnlyLockHeld)
            {
                return;
            }

            InputLockManager.RemoveControlLock(inspectOnlyLockId);
            inspectOnlyLockHeld = false;
        }

        private void QueueSceneSelection(Part clicked)
        {
            // An unscaled part is deliberately selectable even if the inspector
            // was filtered. Clear the filter so the clicked part is visible on
            // the left, and its report is available in the right pane.
            if (scaledPartsOnly && !HasChangedScale(clicked))
            {
                pendingScaledPartsOnly = false;
                filterChangeQueued = true;
            }
            // Selecting a part directly from the craft must reveal it even if
            // the inspector is currently searching for another part name.
            if (!MatchesNameFilter(clicked, nameFilter))
            {
                pendingNameFilter = "";
                nameFilterChangeQueued = true;
            }
            queuedPart = clicked;
            selectionQueued = true;
        }

        private bool IsCurrentCraftPart(Part part)
        {
            if (part == null)
            {
                return false;
            }

            if (HighLogic.LoadedSceneIsEditor)
            {
                var ship = EditorLogic.fetch?.ship;
                return ship != null && ship.parts != null && ship.parts.Contains(part);
            }
            var vessel = FlightGlobals.ActiveVessel;
            return vessel != null && vessel.parts != null && vessel.parts.Contains(part);
        }

        private Part RaycastCraftPart(Camera camera, Vector3 mouse)
        {
            if (camera == null || !camera.enabled || !camera.pixelRect.Contains(new Vector2(mouse.x, mouse.y)))
            {
                return null;
            }

            var ray = camera.ScreenPointToRay(mouse);
            var hits = Physics.RaycastAll(ray, camera.farClipPlane);
            Part nearest = null;
            float nearestDistance = float.PositiveInfinity;
            foreach (var hit in hits)
            {
                if (hit.collider == null || hit.distance >= nearestDistance)
                {
                    continue;
                }

                var part = hit.collider.GetComponentInParent<Part>();
                if (!IsCurrentCraftPart(part))
                {
                    continue;
                }

                nearest = part;
                nearestDistance = hit.distance;
            }
            return nearest;
        }

        private Part PickCurrentCraftPart(Vector3 mouse)
        {
            // Prefer KSP's active camera over Camera.main (which can resolve to
            // an unrelated camera in modded games). Try fallbacks for editor
            // camera rigs whose Camera component is on a child GameObject.
            Camera preferred = null;
            if (HighLogic.LoadedSceneIsFlight && FlightCamera.fetch != null)
            {
                preferred = FlightCamera.fetch.mainCamera;
            }
            else if (HighLogic.LoadedSceneIsEditor && EditorDriver.fetch != null)
            {
                if (EditorDriver.fetch.vabCamera != null && EditorDriver.fetch.vabCamera.enabled)
                {
                    preferred = EditorDriver.fetch.vabCamera.GetComponentInChildren<Camera>();
                }

                if (preferred == null && EditorDriver.fetch.sphCamera != null && EditorDriver.fetch.sphCamera.enabled)
                {
                    preferred = EditorDriver.fetch.sphCamera.GetComponentInChildren<Camera>();
                }
            }

            var found = RaycastCraftPart(preferred, mouse);
            if (found != null)
            {
                return found;
            }

            var main = Camera.main;
            if (main != preferred)
            {
                found = RaycastCraftPart(main, mouse);
                if (found != null)
                {
                    return found;
                }
            }
            foreach (var camera in Camera.allCameras)
            {
                if (camera == preferred || camera == main)
                {
                    continue;
                }

                found = RaycastCraftPart(camera, mouse);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        // Highlight only the row under the pointer, not the currently selected
        // report part. The saved state matters because KSP and other mods may
        // already be highlighting a part for their own reasons.
        private void SetHoveredPart(Part part)
        {
            if (hoveredPart == part)
            {
                return;
            }

            ClearHoverHighlight();
            if (!visible || part == null || !IsCurrentCraftPart(part))
            {
                return;
            }

            try
            {
                hoveredWasHighlighted = part.HighlightActive;
                hoveredHighlightType = part.highlightType;
                hoveredHighlightColor = part.highlightColor;
                hoveredPart = part;
                part.SetHighlightType(Part.HighlightType.AlwaysOn);
                part.SetHighlightColor(HoverPartColor);
                part.SetHighlight(true, false); // Just this part, not its children.
            }
            catch (Exception e)
            {
                Log.Warning("Could not highlight hovered part: " + e.Message);
                ClearHoverHighlight();
            }
        }

        private void ClearHoverHighlight()
        {
            var oldPart = hoveredPart;
            hoveredPart = null;
            if (oldPart == null)
            {
                return; // The part may have been destroyed.
            }

            try
            {
                oldPart.SetHighlightType(hoveredHighlightType);
                oldPart.SetHighlightColor(hoveredHighlightColor);
                oldPart.SetHighlight(hoveredWasHighlighted, false);
            }
            catch (Exception)
            {
                // A part can be destroyed while it is hovered, e.g. on undo,
                // vessel switch, docking, or scene shutdown. Nothing to restore.
            }
        }

        private void Open()
        {
            float w = Mathf.Min(1130f, Mathf.Max(420f, Screen.width - 24f));
            float h = Mathf.Min(690f, Mathf.Max(280f, Screen.height - 48f));
            if (windowRect.width < 10f)
            {
                windowRect = new Rect((Screen.width - w) * 0.5f,
                    (Screen.height - h) * 0.5f, w, h);
            }
            // Retain any user-resized width and height when reopening. The
            // initial size is only used for the first opening in this scene.
            ClampWindowSize();
            InspectorWindowPosition.KeepPartiallyVisible(ref windowRect);
            visible = true;
            SyncInspectOnlyLock();
        }

        private void Hide()
        {
            ClearHoverHighlight();
            CancelResize();
            visible = false;
            ReleaseInspectOnlyLock();
            inspectOnlyMode = false; // A reopened inspector starts in normal edit mode.
            selectionQueued = false;
            queuedPart = null;
            queuedPresetEditorOwner = null;
            presetEditorToggleQueued = false;
            queuedControlsOwner = null;
            settingsToggleQueued = false;
            settingsWindow.Close();
        }

        internal static void CloseForGenerator()
        {
            if (!HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            var inspector = UnityEngine.Object.FindObjectOfType<EditorVesselInspector>();
            if (inspector != null)
            {
                VesselInspectorHost host = inspector;
                if (host.visible)
                {
                    host.CloseFromWindow();
                }
            }
        }

        private void CloseFromWindow()
        {
            Hide();
            toolbarControl?.SetFalse();
        }

        protected void OnDisable()
        {
            ClearHoverHighlight();
            CancelResize();
            ReleaseInspectOnlyLock();
            settingsWindow.Close();
        }

        protected void OnDestroy()
        {
            ClearHoverHighlight();
            CancelResize();
            ReleaseInspectOnlyLock();
            GameEvents.onPartActionUICreate.Remove(OnPartActionUICreate);
            visible = false;
            parts.Clear();
            selectedPart = null;
            queuedPart = null;
            selectionQueued = false;
            queuedPresetEditorOwner = null;
            presetEditorToggleQueued = false;
            queuedControlsOwner = null;
            settingsToggleQueued = false;
            settingsWindow.Close();
        }

        // Work on a stable snapshot per Layout/Repaint group. Unity IMGUI
        // throws control-count exceptions if the part list or selected panel
        // changes on MouseUp/Repaint rather than at the next Layout event.
        // A part is scaled only if at least one stretch axis differs from its
        // unscaled (1x) value. Merely having ModulePartSculptor is insufficient.
        private static bool HasChangedScale(Part part)
        {
            if (part == null)
            {
                return false;
            }

            var scale = part.FindModuleImplementing<ModulePartSculptor>();
            if (scale == null)
            {
                return false;
            }

            const float epsilon = 0.0001f;
            return Mathf.Abs(scale.scaleX - 1f) > epsilon ||
                   Mathf.Abs(scale.scaleY - 1f) > epsilon ||
                   Mathf.Abs(scale.scaleZ - 1f) > epsilon;
        }

        // Refresh data only during Layout so the left list and the right report
        // do not change their GUILayout control counts on MouseUp or Repaint.
        private void RefreshOnLayout()
        {
            if (filterChangeQueued)
            {
                scaledPartsOnly = pendingScaledPartsOnly;
                filterChangeQueued = false;
                partScroll.y = 0f;
            }
            if (nameFilterChangeQueued)
            {
                nameFilter = pendingNameFilter;
                nameFilterChangeQueued = false;
                partScroll.y = 0f;
            }

            parts.Clear();
            totalPartCount = 0;
            if (HighLogic.LoadedSceneIsEditor)
            {
                var ship = EditorLogic.fetch?.ship;
                if (ship != null && ship.parts != null)
                {
                    foreach (var p in ship.parts)
                    {
                        AddToList(p);
                    }
                }
            }
            else
            {
                var vessel = FlightGlobals.ActiveVessel;
                if (vessel != null && vessel.parts != null)
                {
                    foreach (var p in vessel.parts)
                    {
                        AddToList(p);
                    }
                }
            }

            // Release a highlight immediately if its part is removed or hidden.
            if (hoveredPart != null && !parts.Contains(hoveredPart))
            {
                ClearHoverHighlight();
            }

            if (selectionQueued)
            {
                // The requested part may have disappeared or become filtered.
                Select(parts.Contains(queuedPart) ? queuedPart : null);
                selectionQueued = false;
                queuedPart = null;
            }

            if (selectedPart == null || !parts.Contains(selectedPart))
            {
                Part preferred = null;
                foreach (var p in parts)
                {
                    if (p.FindModuleImplementing<ModulePartSculptor>() != null)
                    {
                        preferred = p;
                        break;
                    }
                }
                Select(preferred ?? (parts.Count > 0 ? parts[0] : null));
            }
        }

        // Search both the user-visible title and the internal part name. This
        // is an ordinal, case-insensitive substring match, not a prefix match.
        // Whitespace around the query is ignored.
        private static bool MatchesNameFilter(Part part, string query)
        {
            if (part == null)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(query))
            {
                return true;
            }

            string match = query.Trim();
            string title = DisplayName(part);
            return (!string.IsNullOrEmpty(title) &&
                        title.IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0) ||
                   (!string.IsNullOrEmpty(part.name) &&
                        part.name.IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void AddToList(Part part)
        {
            if (part == null)
            {
                return;
            }

            ++totalPartCount;
            if ((!scaledPartsOnly || HasChangedScale(part)) &&
                MatchesNameFilter(part, nameFilter))
            {
                parts.Add(part);
            }
        }

        private void Select(Part part)
        {
            if (selectedPart == part)
            {
                return;
            }

            selectedPart = part;
            if (HighLogic.LoadedSceneIsEditor)
            {
                ModulePartSculptor.RequestControlsWindowPart(part);
            }
            // Keep the inspector's Show unchanged values choice while resetting
            // report scroll, tooltips and caches for the newly selected part.
            // The independent PAW scaled-value windows are unaffected.
            selectedReport = new ScaledValuesWindow(selectedReport.ShowUnchangedValues);
        }

        // Window dimensions can be adjusted independently; they are never
        // derived from a previous GUILayout-reported size. This also keeps
        // the left and right panes within a usable minimum.
        private void ClampWindowSize()
        {
            float maxWidth = Mathf.Max(MinWindowWidth, Screen.width - 12f);
            float maxHeight = Mathf.Max(MinWindowHeight, Screen.height - 12f);
            windowRect.width = Mathf.Clamp(windowRect.width, MinWindowWidth, maxWidth);
            windowRect.height = Mathf.Clamp(windowRect.height, MinWindowHeight, maxHeight);
        }

        private void CancelResize()
        {
            if (resizeHotControlId != 0 && GUIUtility.hotControl == resizeHotControlId)
            {
                GUIUtility.hotControl = 0;
            }

            resizeHotControlId = 0;
            resizing = false;
            sizeChangePending = false;
        }

        // The handle uses an explicit hot control, instead of GUI.DragWindow,
        // to keep the bottom-right corner fixed to the resize gesture while
        // other areas of the window retain normal drag-to-move behavior.
        private void DrawResizeGrip()
        {
            Rect grip = new Rect(windowRect.width - ResizeGripSize - 3f,
                windowRect.height - ResizeGripSize - 3f,
                ResizeGripSize, ResizeGripSize);
            int controlId = GUIUtility.GetControlID(FocusType.Passive, grip);
            var e = Event.current;
            switch (e.GetTypeForControl(controlId))
            {
                case EventType.MouseDown:
                    if (e.button == 0 && grip.Contains(e.mousePosition))
                    {
                        resizing = true;
                        resizeStartMouse = e.mousePosition;
                        resizeStartSize = new Vector2(windowRect.width, windowRect.height);
                        requestedSize = resizeStartSize;
                        GUIUtility.hotControl = controlId;
                        resizeHotControlId = controlId;
                        e.Use(); // Do not also start GUI.DragWindow().
                    }
                    break;
                case EventType.MouseDrag:
                    if (resizing && GUIUtility.hotControl == controlId)
                    {
                        var delta = e.mousePosition - resizeStartMouse;
                        requestedSize.x = Mathf.Clamp(resizeStartSize.x + delta.x,
                            MinWindowWidth, Mathf.Max(MinWindowWidth, Screen.width - 12f));
                        requestedSize.y = Mathf.Clamp(resizeStartSize.y + delta.y,
                            MinWindowHeight, Mathf.Max(MinWindowHeight, Screen.height - 12f));
                        sizeChangePending = true;
                        e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == controlId && e.button == 0)
                    {
                        CancelResize();
                        e.Use();
                    }
                    break;
                case EventType.Layout:
                    // Recover if the release happened outside the window.
                    if (resizing && !Input.GetMouseButton(0))
                    {
                        CancelResize();
                    }

                    break;
            }

            // No GUILayout controls are introduced or removed on hover.
            // The slashes remain visible even when the right pane is scrolled.
            GUI.Box(grip, new GUIContent("///", global::KSP.Localization.Localizer.Format("#PartSculptor_Drag_to_resize")), GUI.skin.box);
        }

        protected void OnGUI()
        {
            if (!visible || (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight))
            {
                ClearHoverHighlight();
                return;
            }
            ClampWindowSize();
            InspectorWindowPosition.KeepPartiallyVisible(ref windowRect);
            var beforeWindow = windowRect;

            var previous = GUI.skin;
            try
            {
                GUI.skin = ScaleUserSettings.WindowSkin(previous);
                windowRect = ClickThruBlocker.GUILayoutWindow(instanceID,
                    windowRect, DrawWindow, "PartSculptor - Vessel Inspector");
                // Settings is a separate ClickThroughBlocker window layered over
                // the inspector; it does not depend on a selected vessel part.
                settingsWindow.Draw();
                // GUIWindow returns the rectangle passed to it. Apply mouse
                // drag resize after the callback so that result cannot reset
                // the new width/height until the next IMGUI layout pass.
                if (sizeChangePending)
                {
                    windowRect.x = beforeWindow.x;
                    windowRect.y = beforeWindow.y;
                    windowRect.width = requestedSize.x;
                    windowRect.height = requestedSize.y;
                    sizeChangePending = false;
                }
                ClampWindowSize();
                InspectorWindowPosition.KeepPartiallyVisible(ref windowRect);
            }
            finally { GUI.skin = previous; }
        }

        private static string DisplayName(Part part)
        {
            return part == null
                ? "(missing part)"
                : part.partInfo != null && !string.IsNullOrEmpty(part.partInfo.title)
                ? part.partInfo.title : part.name;
        }

        private void DrawWindow(int id)
        {
            if (Event.current.type == EventType.Layout)
            {
                RefreshOnLayout();
            }
            // Use Repaint geometry only: GetLastRect() is not reliable on Layout.
            bool detectHover = Event.current.type == EventType.Repaint;
            Part partUnderMouse = null;
            GUILayout.Space(TitleGap);

            if (HighLogic.LoadedSceneIsEditor)
            {
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Generate_procedural_part"), GUILayout.Width(250f)))
                {
                    ProceduralPartWindow.Open();
                }

                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Manage_welded_parts"), GUILayout.Width(250f)))
                {
                    WeldedPartsWindow.Open();
                }

                var controlsTarget = selectedPart?.FindModuleImplementing<ModulePartSculptor>();
                bool controlsEnabled = GUI.enabled;
                GUI.enabled = controlsEnabled && controlsTarget != null;
                if (GUILayout.Button(new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Open_controls_window"),
                    global::KSP.Localization.Localizer.Format("#PartSculptor_Open_PartSculptor_control")), GUILayout.Width(250f)))
                {
                    queuedControlsOwner = controlsTarget;
                }

                GUI.enabled = controlsEnabled;

                GUILayout.Space(3f);
                var separator = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true));
                if (Event.current.type == EventType.Repaint)
                {
                    var previousColor = GUI.color;
                    var lineColor = GUI.skin.label.normal.textColor;
                    lineColor.a *= 0.6f;
                    GUI.color = lineColor;
                    GUI.DrawTexture(separator, Texture2D.whiteTexture);
                    GUI.color = previousColor;
                }
                GUILayout.Space(3f);
            }

            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(HighLogic.LoadedSceneIsEditor ? "Current craft" : "Active vessel",
                    GUILayout.ExpandWidth(true));
                GUILayout.Label((scaledPartsOnly || !string.IsNullOrEmpty(nameFilter)) ?
                    (parts.Count + " / " + totalPartCount + " parts") :
                    (parts.Count + " parts"), GUILayout.Width(108f));
                // Preset editing is an editor-only action, acting on the part
                // currently selected in the inspector rather than a PAW event.
                if (HighLogic.LoadedSceneIsEditor)
                {
                    var target = selectedPart?.FindModuleImplementing<ModulePartSculptor>();
                    bool previousEnabled = GUI.enabled;
                    GUI.enabled = previousEnabled && target != null;
                    if (GUILayout.Button(new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Edit_presets"),
                            global::KSP.Localization.Localizer.Format("#PartSculptor_Open_the_preset_editor_fo")),
                            GUILayout.Width(112f)))
                    {
                        queuedPresetEditorOwner = target;
                        presetEditorToggleQueued = true;
                    }
                    GUI.enabled = previousEnabled;
                }
                if (GUILayout.Button(new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Settings"),
                    global::KSP.Localization.Localizer.Format("#PartSculptor_Configure_PartSculptor_de")), GUILayout.Width(85f)))
                {
                    settingsToggleQueued = true;
                }

                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Close"), GUILayout.Width(70f)) | WindowCloseButton.Draw(windowRect))
                {
                    CloseFromWindow();
                }
            }

            float leftWidth = Mathf.Min(SideWidth, Mathf.Max(115f, windowRect.width * 0.28f));
            float rightWidth = Mathf.Max(180f, windowRect.width - leftWidth - 35f);
            using (new GUILayout.HorizontalScope(GUILayout.ExpandHeight(true)))
            {

                // Left: every part (including ones without ModulePartSculptor).
                using (new GUILayout.VerticalScope(GUI.skin.box, GUILayout.Width(leftWidth),
                    GUILayout.ExpandHeight(true)))
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Vessel_parts"), GUI.skin.label);
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Filter_by_name"));
                    using (new GUILayout.HorizontalScope())
                    {
                        string requestedName = GUILayout.TextField(nameFilter, 128,
                            GUILayout.ExpandWidth(true));
                        if (requestedName != nameFilter)
                        {
                            pendingNameFilter = requestedName;
                            nameFilterChangeQueued = true;
                        }
                        bool wasEnabled = GUI.enabled;
                        GUI.enabled = wasEnabled && !string.IsNullOrEmpty(nameFilter);
                        if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Clear"), GUILayout.Width(48f)))
                        {
                            pendingNameFilter = "";
                            nameFilterChangeQueued = true;
                            GUI.FocusControl(null);
                        }
                        GUI.enabled = wasEnabled;
                    }
                    bool requestedFilter = GUILayout.Toggle(scaledPartsOnly,
                        global::KSP.Localization.Localizer.Format("#PartSculptor_Scaled_parts_only"));
                    if (requestedFilter != scaledPartsOnly)
                    {
                        pendingScaledPartsOnly = requestedFilter;
                        filterChangeQueued = true;
                    }
                    // Hiding the toggle in flight preserves the left-pane layout and
                    // avoids offering an editor-only pickup lock in flight scenes.
                    if (HighLogic.LoadedSceneIsEditor)
                    {
                        bool inspectOnlyRequested = GUILayout.Toggle(inspectOnlyMode,
                            new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Selection_mode_inspect_on"),
                                "Click a part to inspect it without picking it up in the editor. " +
                                "Turn off to restore normal part interactions."));
                        if (inspectOnlyRequested != inspectOnlyMode)
                        {
                            inspectOnlyMode = inspectOnlyRequested;
                            warnedUnavailableLock = false;
                            SyncInspectOnlyLock();
                        }
                    }
                    partScroll = GUILayout.BeginScrollView(partScroll, false, true,
                        GUILayout.ExpandHeight(true));
                    if (parts.Count == 0)
                    {
                        GUILayout.Label(totalPartCount == 0
                            ? global::KSP.Localization.Localizer.Format("#PartSculptor_No_craft_or_vessel_loaded")
                            : !string.IsNullOrWhiteSpace(nameFilter)
                                ? global::KSP.Localization.Localizer.Format("#PartSculptor_No_parts_match_the_name_f")
                                : scaledPartsOnly
                                    ? global::KSP.Localization.Localizer.Format("#PartSculptor_No_parts_have_been_scaled")
                                    : global::KSP.Localization.Localizer.Format("#PartSculptor_No_matching_parts"));
                    }

                    foreach (var part in parts)
                    {
                        bool hasScale = part.FindModuleImplementing<ModulePartSculptor>() != null;
                        string title = DisplayName(part);
                        string note = hasScale ? "" : " (no PartSculptor)";


                        var buttonStyle = part == selectedPart ? GUI.skin.box : GUI.skin.button;
                        buttonStyle = GUI.skin.button;
                        if (part == selectedPart)
                        {
                            buttonStyle.active.background = buttonStyle.active.background;
                        }

                        if (GUILayout.Toggle(
                                part == selectedPart,
                                new GUIContent(title + note,
                                part.name + (hasScale ? "" : "\nThis part has no ModulePartSculptor")),
                                GUI.skin.button) &&
                            part != selectedPart)
                        {
                            queuedPart = part;
                            selectionQueued = true;
                        }
                        // Rect is in the current scroll-view clip space, as is
                        // Event.current.mousePosition. No new GUILayout controls
                        // are introduced on hover, avoiding Layout/Repaint errors.
                        if (detectHover && GUILayoutUtility.GetLastRect().Contains(
                                Event.current.mousePosition))
                        {
                            partUnderMouse = part;
                        }
                    }
                    GUILayout.EndScrollView();
                }

                // Right: the existing scaled-values report, not a log or a copy
                // of its scaling calculations.
                using (new GUILayout.VerticalScope(GUI.skin.box, GUILayout.ExpandHeight(true)))
                {
                    if (selectedPart == null)
                    {
                        GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Select_a_part_on_the_left"));
                    }
                    else
                    {
                        var module = selectedPart.FindModuleImplementing<ModulePartSculptor>();
                        if (module == null)
                        {
                            GUILayout.Label(DisplayName(selectedPart));
                            GUILayout.Label("This part does not contain ModulePartSculptor. " +
                                "No PartSculptor changes are available to inspect.");
                        }
                        else
                        {
                            selectedReport.DrawEmbedded(module, rightWidth,
                                windowRect.width, windowRect.height);
                        }
                    }
                }
            }

            if (detectHover)
            {
                SetHoveredPart(partUnderMouse); // Clears on exit or over empty space.
            }

            // Keep the resize grip clear of scrollbars and bottom-most data.
            GUILayout.Space(ResizeGripSize + 3f);
            DrawResizeGrip();
            // Render after leaving BOTH pane scopes so the tooltip is not
            // clipped by the right pane and can use the whole window.
            selectedReport.DrawTooltipOverlay(windowRect.width, windowRect.height);
            if (!string.IsNullOrEmpty(GUI.tooltip) && !GUI.tooltip.StartsWith("PartSculptorValueCell:", StringComparison.Ordinal))
                OpaqueTooltip.Hover(GUI.tooltip, windowRect.width, windowRect.height);
            // Dragging still works from any other non-interactive area.
            GUI.DragWindow();
        }
    }
}
