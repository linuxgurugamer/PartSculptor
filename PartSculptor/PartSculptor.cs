// PartSculptor - per-axis (non-uniform) part scaling for KSP 1.12.x
// Scales model, colliders, attach nodes, dry mass and stock resource capacity.
// Dry mass and resource capacity scale with the non-uniform volume (X * Y * Z).
// Other part/module stats follow TWEAKSCALEEXPONENTS rules loaded from GameData.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

using UnityEngine;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{

    // Three stock facility progression tiers. KSP exposes the normalized
    // facility level and the facility's upgrade count; use both to translate
    // that level into the familiar 1/2/3 levels shown in Career Mode.
    internal struct CareerScaleLimit
    {
        internal string facility;
        internal int level;
        internal float minAxis;
        internal float maxAxis;
        internal float maxVolume;
    }

    public class ExcludePartSculptor : PartModule
    {
    }

    public partial class Welded : PartModule
    {
        // Version of the DLL which produced this weld; older exports may omit it.
        [KSPField] public string version = "";
        [KSPField] public bool rcsDiagnostics = false;
        // Only present for titles requiring exact preservation across CFG parsing.
        [KSPField] public string encodedPartTitle = "";
        // A subassembly still needs a registered PART for craft loading.
        [KSPField] public bool subassemblyOnly = false;
        // Generated only for light controllers whose emissive animation was unavailable.
        [KSPField] public string lightEmissionFallback = "";
        // Authored emissive clips with a verified independent lens. The mesh's
        // property block can mask their color while KSP highlights the part.
        [KSPField] public string lightEmissionRefresh = "";

        internal static void BindActivationEvent(ModuleEngines engine, string fieldName, string eventName)
        {
            BindWeldEngineEvent(engine, fieldName, eventName);
        }

        // KSP can activate a welded command/engine part before the engine's
        // OnStart caches its registered PAW events. Bind only missing caches
        // to the existing events on this engine instance (never invoke them).
        private static void BindWeldEngineEvent(ModuleEngines engine, string fieldName, string eventName)
        {
            try
            {
                var field = typeof(ModuleEngines).GetField(fieldName,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (field == null || field.FieldType != typeof(BaseEvent) || field.IsInitOnly)
                {
                    GeometryLog.Info("[weld-engine] early event cache unavailable: " + fieldName);
                    return;
                }
                if (field.GetValue(engine) != null)
                {
                    return;
                }

                var registered = engine.Events?[eventName];
                if (registered == null)
                {
                    GeometryLog.Info("[weld-engine] early event not registered: " + eventName);
                    return;
                }
                field.SetValue(engine, registered);
                GeometryLog.Info("[weld-engine] early event bound: " + engine.moduleName +
                    "; " + fieldName + " <- " + eventName + "; engineInstance=" + engine.GetInstanceID());
            }
            catch (Exception ex)
            {
                GeometryLog.Info("[weld-engine] early event binding failed: " + fieldName + "; " + ex.Message);
            }
        }

        private void BindWeldEngineEvents()
        {
            if (!HighLogic.LoadedSceneIsFlight || part == null || part.Modules == null)
            {
                return;
            }

            foreach (var module in part.Modules)
            {
                ModuleEngines engine = module as ModuleEngines;
                if (engine == null)
                {
                    continue;
                }

                BindWeldEngineEvent(engine, "shutdownEvent", "Shutdown");
                BindWeldEngineEvent(engine, "activateEvent", "Activate");
            }
        }

        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            LogWeldPhysicsSnapshot("OnLoad", false);
            LogWeldStartup("marker OnLoad");
            LogWeldEngineStartup("marker OnLoad");
            LogWeldParachuteStartup("marker OnLoad");
            BindWeldEngineEvents();
        }

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            LogWeldPhysicsSnapshot("OnStart", false);
            LogWeldStartup("marker OnStart");
            LogWeldEngineStartup("marker OnStart");
            LogWeldParachuteStartup("marker OnStart");
            if (HighLogic.LoadedSceneIsEditor)
            {
                LogLoadedWeldGeometry("editor OnStart", true);
                editorGeometryPending = true;
                editorGeometryTime = Time.realtimeSinceStartup + 0.5f;
            }
        }

        // Stock Part.Awake finds the primary hatch; dynamic loading and
        // scene initialization may leave that cached reference empty. Repair
        // only with a real, owned, enabled, tagged trigger in the loaded MU.
        // Never fabricate a hatch or disable stock obstruction checks.
        private bool flightEvaChecked;
        private static bool IsOwnedHatch(Part owner, Collider c)
        {
            if (c == null || !c.enabled || !c.isTrigger || !c.gameObject.activeInHierarchy ||
                !string.Equals(c.gameObject.tag, "Airlock", StringComparison.Ordinal))
            {
                return false;
            }

            for (var t = c.transform; t != null; t = t.parent)
            {
                var nearest = t.GetComponent<Part>();
                if (nearest != null)
                {
                    return nearest == owner;
                }
            }
            return false;
        }

        // Flight initialization can overwrite the MU's interaction layer.
        // Restore only real owned ladder triggers, never solid collision meshes
        // or disabled deployment geometry.
        private void CheckWeldLadders(string phase)
        {
            if (part == null || !HighLogic.LoadedSceneIsFlight)
            {
                return;
            }

            int count = 0;
            foreach (var c in part.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || !c.isTrigger || c.gameObject.tag != "Ladder")
                {
                    continue;
                }

                Part owner = null;
                for (var t = c.transform; t != null && owner == null; t = t.parent)
                {
                    owner = t.GetComponent<Part>();
                }

                if (owner != part)
                {
                    continue;
                }

                if (c.enabled && c.gameObject.activeInHierarchy)
                {
                    c.gameObject.layer = 21;
                    ++count;
                }
                GeometryLog.Info("[weld-eva] " + phase + "; ladder=" + GeometryPath(c.transform, part.transform) +
                    "; layer=" + c.gameObject.layer + "; enabled=" + c.enabled + "; active=" + c.gameObject.activeInHierarchy);
            }
            GeometryLog.Info("[weld-eva] " + phase + "; part=" + part.name + "; validLadders=" + count);
        }

        private void CheckWeldAirlock(string phase)
        {
            if (part == null || part.CrewCapacity <= 0)
            {
                return;
            }

            try
            {
                var prior = part.airlock;
                Transform candidate = null;
                bool valid = false;
                int count = 0;
                foreach (var c in part.GetComponentsInChildren<Collider>(true))
                {
                    if (!IsOwnedHatch(part, c))
                    {
                        continue;
                    }

                    ++count;
                    if (candidate == null)
                    {
                        candidate = c.transform;
                    }

                    if (c.transform == prior)
                    {
                        valid = true;
                    }
                }
                if (!valid && candidate != null)
                {
                    part.airlock = candidate;
                    GeometryLog.Info("[weld-eva] " + phase + "; rebound Part.airlock=" + GeometryPath(candidate, part.transform));
                }
                GeometryLog.Info("[weld-eva] " + phase + "; part=" + part.partInfo.name +
                    "; crew=" + part.CrewCapacity + "; previousAirlock=" + (prior == null ? "null" : prior.name) +
                    "; registeredAirlock=" + (part.airlock == null ? "null" : part.airlock.name) +
                    "; validTriggers=" + count + "; validStockReference=" + (valid || candidate != null));
            }
            catch (Exception ex) { GeometryLog.Info("[weld-eva] " + phase + "; airlock check failed: " + ex); }
        }

        public override void OnStartFinished(StartState state)
        {
            base.OnStartFinished(state);
            if (HighLogic.LoadedSceneIsFlight || HighLogic.LoadedSceneIsEditor)
            {
                CheckWeldAirlock("OnStartFinished");
                CheckWeldLadders("OnStartFinished");
                if (part != null)
                {
                    try
                    {
                        List<string> names = new List<string>();
                        foreach (var module in part.Modules)
                        {
                            ModuleAnimateGeneric animation = module as ModuleAnimateGeneric;
                            if (animation != null)
                            {
                                names.Add(animation.animationName);
                            }

                            ModuleLight light = module as ModuleLight;
                            if (light != null)
                            {
                                if (!string.IsNullOrEmpty(light.animationName))
                                {
                                    names.Add(light.animationName);
                                }

                                GeometryLog.Info("[weld-light] loaded " + part.name + "; lightName=" + light.lightName +
                                    "; animationName=" + light.animationName + "; boundLights=" + (light.lights == null ? 0 : light.lights.Count));
                            }
                        }
                        if (part.partInfo != null && part.partInfo.partConfig != null)
                        {
                            foreach (var group in part.partInfo.partConfig.GetNodes("MODULE"))
                            {
                                if (group.GetValue("name") == "ModuleAnimationGroup" || WeldedPartExporter.IsAnimatedWeldRcs(group))
                                {
                                    names.AddRange(WeldedPartExporter.WeldConfiguredAnimationNames(group));
                                }
                            }
                        }

                        WeldedPartExporter.CheckWeldLoadedAnimationNames(part.gameObject, names,
                            "part OnStartFinished " + part.name, part);
                    }
                    catch (Exception ex) { GeometryLog.Info("[weld-animation] loaded check failed: " + ex); }
                }
            }
        }

        // Stock ModuleLight still owns power, switch state, color, dimming and blink.
        // Bridge missing lens animations and stale authored emissive overrides, using actual lamp output.
        private sealed class WeldLensBinding
        {
            internal ModuleLight Controller;
            internal MeshRenderer Renderer;
            internal readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
            internal Color LastColor;
            internal bool LoggedColor;
            internal bool RefreshAuthoredEmission;
            // The ModuleLight's separate named mesh can share the authored
            // renderer's original material but receive its own exported material.
            internal bool RefreshCompanionLens;
            internal bool? LastHighlight;
        }
        private readonly List<WeldLensBinding> weldLenses = new List<WeldLensBinding>();
        private bool weldLensesInitialized;
        private static bool IsOwnedWeldLightObject(Part owner, Component component)
        {
            return component != null && component.GetComponentInParent<Part>() == owner;
        }
        private static bool MatchesWeldLightPath(Transform Target, string[] Path)
        {
            // The emitted MU root may be renamed by KSP. The source wrapper
            // and its children retain their plan names.
            for (int i = Path.Length - 1; i >= 0; --i)
            {
                if (Target == null || Target.name != Path[i])
                    return false;
                Target = Target.parent;
            }
            return true;
        }

        private static Dictionary<string, string[]> ReadWeldLightRefreshTargets(string Value)
        {
            var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (string entry in (Value ?? "").Split(','))
            {
                int separator = entry.IndexOf(':');
                if (separator <= 0 || separator == entry.Length - 1)
                    continue;
                try
                {
                    string path = Encoding.UTF8.GetString(Convert.FromBase64String(entry.Substring(separator + 1)));
                    if (!string.IsNullOrEmpty(path))
                        result[entry.Substring(0, separator)] = path.Split('/');
                }
                catch (FormatException)
                {
                    GeometryLog.Info("[weld-light] invalid authored emissive refresh target");
                }
            }
            return result;
        }

        private static bool SameWeldLightEmissionMaterial(Material Authored, Material Companion)
        {
            // The exporter isolates materials per renderer to prevent a light
            // on one source part from changing another. Verify that the separate
            // named lens uses the same emissive surface as the animated mesh.
            if (Authored == null || Companion == null || Authored.shader != Companion.shader ||
                !Authored.HasProperty("_EmissiveColor") || !Companion.HasProperty("_EmissiveColor") ||
                !Authored.HasProperty("_Emissive") || !Companion.HasProperty("_Emissive"))
                return false;

            var texture = Authored.GetTexture("_Emissive");
            return texture != null && texture == Companion.GetTexture("_Emissive") &&
                Authored.GetTextureScale("_Emissive") == Companion.GetTextureScale("_Emissive") &&
                Authored.GetTextureOffset("_Emissive") == Companion.GetTextureOffset("_Emissive");
        }

        private bool WeldLightLensHasColorChanger(MeshRenderer Lens)
        {
            bool hasColorChanger = false;
            foreach (var module in part.Modules)
                if (module != null && module.moduleName == "ModuleColorChanger")
                    hasColorChanger = true;

            if (!hasColorChanger)
                return false;

            var config = part.partInfo?.partConfig;
            // If a live color controller cannot be mapped, do not take over
            // its potentially shared material.
            if (config == null)
                return true;

            bool found = false;
            foreach (var node in WeldedPartExporter.WeldConfigModules(config))
            {
                if (node.GetValue("name") != "ModuleColorChanger")
                    continue;

                found = true;
                var included = node.GetValues("includedRenderer");
                var excluded = node.GetValues("excludedRenderer");
                if ((included.Length == 0 || Array.IndexOf(included, Lens.name) >= 0) &&
                    Array.IndexOf(excluded, Lens.name) < 0)
                    return true;
            }
            return !found;
        }

        private void BindWeldLightCompanion(ModuleLight Light, MeshRenderer Authored, string[] AuthoredPath,
            Dictionary<string, string[]> RefreshTargets)
        {
            // A named lens can be a different renderer from the MU animation
            // target. For example, Illuminator Mk2 animates spotLightMk2;
            // lightMesh is a separate 32-vertex child sharing its source material.
            if (string.IsNullOrEmpty(Light.lightMeshRendererName) || Authored.name == Light.lightMeshRendererName ||
                AuthoredPath == null || AuthoredPath.Length < 2 ||
                !AuthoredPath[0].StartsWith("welded_part_", StringComparison.Ordinal) ||
                !MatchesWeldLightPath(Authored.transform, AuthoredPath))
                return;

            Transform wrapper = Authored.transform;
            for (int i = 1; i < AuthoredPath.Length; i++)
                wrapper = wrapper.parent;

            MeshRenderer named = null;
            int count = 0;
            // The stock controller may have deactivated the lens at startup.
            foreach (var renderer in wrapper.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!IsOwnedWeldLightObject(part, renderer) || renderer.name != Light.lightMeshRendererName)
                    continue;
                named = renderer;
                count++;
            }

            var slots = named?.sharedMaterials;
            if (count != 1 || named == Authored || slots == null || slots.Length != 1 ||
                !SameWeldLightEmissionMaterial(Authored.sharedMaterial, slots[0]))
            {
                GeometryLog.Info("[weld-light] named lens companion skipped: missing/ambiguous/different emissive material; moduleID=" +
                    Light.moduleID + "; namedLens=" + Light.lightMeshRendererName + "; authored=" + Authored.name);
                return;
            }

            // Do not affect another light or a ModuleColorChanger, even if it
            // happens to share the source's emissive texture.
            foreach (var module in part.Modules)
            {
                var other = module as ModuleLight;
                if (other != null && other != Light &&
                    (other.moduleID == Light.moduleID || other.lightMeshRendererName == named.name ||
                    (!string.IsNullOrEmpty(other.moduleID) && RefreshTargets.TryGetValue(other.moduleID, out var otherPath) &&
                        MatchesWeldLightPath(named.transform, otherPath))))
                    return;
            }
            if (WeldLightLensHasColorChanger(named))
                return;

            weldLenses.Add(new WeldLensBinding
            {
                Controller = Light, Renderer = named, RefreshCompanionLens = true
            });
            GeometryLog.Info("[weld-light] named lens companion bound; moduleID=" + Light.moduleID +
                "; lens=" + named.name + "; authored=" + Authored.name + "; shader=" + slots[0].shader.name +
                "; materialEmission=" + slots[0].GetColor("_EmissiveColor"));
        }

        private void InitializeWeldLightEmission()
        {
            if (weldLensesInitialized || part == null || part.Modules == null)
            {
                return;
            }

            weldLensesInitialized = true;
            HashSet<string> ids = new HashSet<string>((lightEmissionFallback ?? "").Split(','), StringComparer.Ordinal);
            var refreshTargets = ReadWeldLightRefreshTargets(lightEmissionRefresh);
            foreach (var module in part.Modules)
            {
                ModuleLight light = module as ModuleLight;
                if (light == null || string.IsNullOrEmpty(light.moduleID) ||
                    !light.castLight || !string.IsNullOrEmpty(light.colorChanger))
                    continue;

                bool refreshAuthored = refreshTargets.TryGetValue(light.moduleID, out var targetPath) &&
                    light.useAnimationDim && !string.IsNullOrEmpty(light.animationName);
                if (!refreshAuthored && (!ids.Contains(light.moduleID) || !light.useAutoDim ||
                    string.IsNullOrEmpty(light.lightMeshRendererName) || light.useAnimationDim ||
                    !string.IsNullOrEmpty(light.animationName)))
                    continue;

                MeshRenderer lens = null;
                int count = 0;
                foreach (var renderer in part.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (!IsOwnedWeldLightObject(part, renderer) || (refreshAuthored ?
                        !MatchesWeldLightPath(renderer.transform, targetPath) : renderer.name != light.lightMeshRendererName))
                    {
                        continue;
                    }

                    ++count;
                    lens = renderer;
                }
                var slots = lens?.sharedMaterials;
                if (count != 1 || slots == null || slots.Length != 1 || slots[0] == null || !slots[0].HasProperty("_EmissiveColor"))
                {
                    GeometryLog.Info("[weld-light] emissive fallback skipped: missing/ambiguous/unsupported lens; moduleID=" + light.moduleID);
                    continue;
                }
                // The export assigns unique IDs and names; do not accept a manual
                // edit that assigns another controller's lens to the same renderer.
                int controllerCount = 0;
                foreach (var otherModule in part.Modules)
                {
                    ModuleLight other = otherModule as ModuleLight;
                    if (other != null && (other.moduleID == light.moduleID ||
                        other.lightMeshRendererName == lens.name ||
                        (!string.IsNullOrEmpty(other.moduleID) && refreshTargets.TryGetValue(other.moduleID, out var otherPath) &&
                            MatchesWeldLightPath(lens.transform, otherPath))))
                    {
                        ++controllerCount;
                    }
                }
                if (controllerCount != 1)
                {
                    continue;
                }

                weldLenses.Add(new WeldLensBinding
                {
                    Controller = light, Renderer = lens, RefreshAuthoredEmission = refreshAuthored
                });
                GeometryLog.Info("[weld-light] " + (refreshAuthored ? "authored emissive refresh bound" : "emissive fallback bound") +
                    "; moduleID=" + light.moduleID + "; lens=" + lens.name +
                    "; shader=" + slots[0].shader.name + "; materialEmission=" + slots[0].GetColor("_EmissiveColor"));
                if (refreshAuthored)
                    BindWeldLightCompanion(light, lens, targetPath, refreshTargets);
            }
        }
        private void UpdateWeldLightEmission()
        {
            if (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight)
            {
                return;
            }

            if (string.IsNullOrEmpty(lightEmissionFallback) && string.IsNullOrEmpty(lightEmissionRefresh))
            {
                return;
            }

            InitializeWeldLightEmission();
            foreach (var binding in weldLenses)
            {
                var light = binding.Controller;
                var lens = binding.Renderer;
                if (light == null || lens == null || light.lights == null || light.lights.Count == 0)
                {
                    continue;
                }

                Color emission = new Color(0, 0, 0, 0);
                float brightest = 0;
                // Actual lamp state follows blinking and power availability; do not
                // force the light on merely because its PAW isOn flag is true.
                for (int i = 0; i < light.lights.Count; ++i)
                {
                    var lamp = light.lights[i];
                    if (!IsOwnedWeldLightObject(part, lamp) || !lamp.enabled || !lamp.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    float full = 1f;
                    if (light.brightnessLevels != null && i < light.brightnessLevels.Count && light.brightnessLevels[i] > 0)
                    {
                        full = light.brightnessLevels[i];
                    }

                    float fraction = Mathf.Clamp01(lamp.intensity / full);
                    if (float.IsNaN(fraction) || fraction <= brightest)
                    {
                        continue;
                    }

                    brightest = fraction;
                    emission = new Color(lamp.color.r * fraction, lamp.color.g * fraction, lamp.color.b * fraction, fraction);
                }
                // Merge with the existing block (stock highlight/other shader values
                // must survive). A per-material block overrides the renderer block.
                lens.GetPropertyBlock(binding.Block, 0);
                bool perMaterial = !binding.Block.isEmpty;
                if (!perMaterial)
                {
                    lens.GetPropertyBlock(binding.Block);
                }

                // Leave an authored clip alone when no renderer override is present.
                // A highlight can leave a stale block even after the mouse exits;
                // repair the effective block regardless of HighlightActive.
                // The fallback and separate named lens have no authored curves
                // on their renderer, so refresh them even with an empty block.
                if (binding.RefreshAuthoredEmission && binding.Block.isEmpty && !part.HighlightActive)
                    continue;

                binding.Block.SetColor("_EmissiveColor", emission);
                if (perMaterial)
                {
                    lens.SetPropertyBlock(binding.Block, 0);
                }
                else
                {
                    lens.SetPropertyBlock(binding.Block);
                }
                // Bounded change diagnostics, not a message on every dimming frame.
                bool highlightChanged = (binding.RefreshAuthoredEmission || binding.RefreshCompanionLens) &&
                    binding.LastHighlight != part.HighlightActive;
                if (!binding.LoggedColor || highlightChanged ||
                    (binding.LastColor.maxColorComponent <= 0) != (emission.maxColorComponent <= 0))
                {
                    binding.LoggedColor = true;
                    GeometryLog.Info("[weld-light] " + (binding.RefreshCompanionLens ? "named lens companion applied" :
                        binding.RefreshAuthoredEmission ? "authored emissive refresh applied" : "emissive fallback applied") +
                        "; moduleID=" + light.moduleID + "; lens=" + lens.name + "; emission=" + emission +
                        "; highlight=" + part.HighlightActive + "; perMaterial=" + perMaterial);
                }
                binding.LastColor = emission;
                binding.LastHighlight = part.HighlightActive;
            }
        }

        private void LateUpdate()
        {
            UpdateWeldLightEmission();
            SampleWeldLightStates();
            if (editorGeometryPending && HighLogic.LoadedSceneIsEditor && Time.realtimeSinceStartup >= editorGeometryTime)
            {
                editorGeometryPending = false;
                LogLoadedWeldGeometry("editor settled", false);
            }
            if (!flightEvaChecked && HighLogic.LoadedSceneIsFlight && FlightGlobals.ready && part != null && !part.packed)
            {
                flightEvaChecked = true;
                if (rcsDiagnostics)
                {
                    InspectWeldRcs();
                }

                CheckWeldAirlock("flight ready");
                CheckWeldLadders("flight ready");
                if (part.CrewCapacity > 0)
                {
                    LogGeometryInventory(part, part.transform, "weld-loaded", "flight ready");
                }
            }
            if (rcsDiagnostics)
            {
                SampleWeldRcs();
            }

            SampleWeldPhysicsStartup();
            SampleWeldFlight();
        }
    }

    public partial class ModulePartSculptor : PartModule, IPartMassModifier, IPartCostModifier
    {
        private const string GROUP = "PartSculptor";
        private const string GROUP_TITLE = "PartSculptor";

        // Preserve each KSP field/event's original runtime visibility so
        // restrictive modules and non-PAW actions do not become exposed.
        private readonly Dictionary<BaseField, bool> pawFieldsBeforeHide =
            new Dictionary<BaseField, bool>();
        private readonly Dictionary<BaseEvent, bool> pawEventsBeforeHide =
            new Dictionary<BaseEvent, bool>();
        private bool pawControlsHidden;

        internal static void SetPAWControlsHidden(bool hidden)
        {
            Settings.HidePartSculptorPAWControls = hidden;
            foreach (var module in editorModules)
            {
                module?.ApplyPAWControlsVisibility();
            }
        }

        private void ApplyPAWControlsVisibility()
        {
            if (!initialized || !HighLogic.LoadedSceneIsEditor || Fields == null || Events == null)
            {
                return;
            }

            bool hide = Settings.HidePartSculptorPAWControls;
            if (hide && !pawControlsHidden)
            {
                pawFieldsBeforeHide.Clear();
                pawEventsBeforeHide.Clear();
                foreach (var field in Fields)
                {
                    pawFieldsBeforeHide[field] = field.guiActiveEditor;
                    field.guiActiveEditor = false;
                }
                foreach (var action in Events)
                {
                    if (action == Events["ToggleControlsWindow"] ||
                        action == Events["WeldParts"])
                    {
                        continue;
                    }

                    pawEventsBeforeHide[action] = action.guiActiveEditor;
                    action.guiActiveEditor = false;
                }
                pawControlsHidden = true;
            }
            else if (!hide && pawControlsHidden)
            {
                foreach (var field in pawFieldsBeforeHide)
                {
                    field.Key.guiActiveEditor = field.Value;
                }

                foreach (var action in pawEventsBeforeHide)
                {
                    action.Key.guiActiveEditor = action.Value;
                }

                pawFieldsBeforeHide.Clear();
                pawEventsBeforeHide.Clear();
                pawControlsHidden = false;
                // Career restrictions change dynamically; apply the live state.
                var career = Fields["displayCareerLimits"];
                if (career != null)
                {
                    career.guiActiveEditor = Settings.EnableCareerLimits &&
                        HighLogic.CurrentGame != null &&
                        HighLogic.CurrentGame.Mode == Game.Modes.CAREER;
                }
            }
            if (WheelProportionsRequired)
            {
                Fields["lockAxes"].guiActiveEditor = false;
                Events["SwapXZ"].guiActiveEditor = false;
            }
            // Keep the controls-window opener and welding action visible in the editor.
            var opener = Events["ToggleControlsWindow"];
            if (opener != null)
            {
                opener.guiActiveEditor = true;
            }

            var weld = Events["WeldParts"];
            if (weld != null)
            {
                weld.guiActiveEditor = true;
            }

            if (part != null && part.PartActionWindow != null)
            {
                part.PartActionWindow.displayDirty = true;
            }
        }
        // Attribute defaults only; real limits come from Settings at runtime.
        private const float MIN = 0.05f;
        private const float MAX = 100f;

        // Default PAW group state is chosen when the DLL is compiled.
        // Debug builds show the controls; Release builds start collapsed.
#if DEBUG
        private const bool PAW_START_COLLAPSED = false;
#else
        const bool PAW_START_COLLAPSED = true;
#endif

        // "Stretch children" is one switch shared by every part, like TweakScale's.
        public static bool ScaleChildrenGlobal;
        public static bool MatchNodeSizesGlobal;
        public static bool MatchAttachedFacesGlobal;
        // Independent LIVE update option: copy face parameter changes.
        // If matching is also enabled, copying takes precedence for live edits;
        // ordinary new-part placement still uses geometry matching.
        public static bool CopyAttachedMorphStepsGlobal;
        private static bool globalInit;

        [KSPField(isPersistant = true, guiActiveEditor = true, guiName = "#PartSculptor_Scale_X_width", guiFormat = "F3",
            groupName = GROUP, groupDisplayName = GROUP_TITLE, groupStartCollapsed = PAW_START_COLLAPSED)]
        [UI_FloatEdit(scene = UI_Scene.Editor, minValue = MIN, maxValue = MAX,
            incrementLarge = 0.25f, incrementSmall = 0.05f, incrementSlide = 0.001f,
            sigFigs = 3, affectSymCounterparts = UI_Scene.Editor)]
        public float scaleX = 1f;

        [KSPField(isPersistant = true, guiActiveEditor = true, guiName = "#PartSculptor_Scale_Y_height", guiFormat = "F3",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        [UI_FloatEdit(scene = UI_Scene.Editor, minValue = MIN, maxValue = MAX,
            incrementLarge = 0.25f, incrementSmall = 0.05f, incrementSlide = 0.001f,
            sigFigs = 3, affectSymCounterparts = UI_Scene.Editor)]
        public float scaleY = 1f;

        [KSPField(isPersistant = true, guiActiveEditor = true, guiName = "#PartSculptor_Scale_Z_depth", guiFormat = "F3",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        [UI_FloatEdit(scene = UI_Scene.Editor, minValue = MIN, maxValue = MAX,
            incrementLarge = 0.25f, incrementSmall = 0.05f, incrementSlide = 0.001f,
            sigFigs = 3, affectSymCounterparts = UI_Scene.Editor)]
        public float scaleZ = 1f;

        [KSPField(isPersistant = true, guiActiveEditor = true, guiName = "#PartSculptor_Lock_proportions",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        [UI_Toggle(scene = UI_Scene.Editor, enabledText = "#PartSculptor_On", disabledText = "#PartSculptor_Off",
            affectSymCounterparts = UI_Scene.Editor)]
        public bool lockAxes = false;

        // Mandatory wheel lock is separate from the saved user preference.
        internal bool WheelProportionsRequired
        {
            get; private set;
        }
        internal bool ProportionsLocked => WheelProportionsRequired || lockAxes;

        internal static bool IsWheelModuleName(string name)
        {
            // Includes stock ModuleWheelBase/Motor/Lock and all KSPWheel
            // modules (Base, SidedModel, Rotation, Brakes, Tracks,
            // WaterPropulsion, Damage, DustEffects, Collider, etc.).
            return !string.IsNullOrEmpty(name) &&
                (name.StartsWith("ModuleWheel", StringComparison.OrdinalIgnoreCase) ||
                 name.StartsWith("KSPWheel", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(name, "KSPSWheelBrakes", StringComparison.OrdinalIgnoreCase));
        }

        // Use the effective part definition (after ModuleManager patches), not
        // the transient brake input/state. Either explicit exception permits
        // ordinary scaling controls; the user's own axis locks still apply.
        private static bool AllowsUnlockedWheelScaling(ConfigNode config)
        {
            if (config == null)
            {
                return false;
            }

            foreach (var module in config.GetNodes("MODULE"))
            {
                string name = module.GetValue("name");
                if (string.Equals(name, "KSPWheelBrakes", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "KSPSWheelBrakes", StringComparison.OrdinalIgnoreCase))
                {
                    bool locked;
                    if (bool.TryParse(module.GetValue("brakesLocked"), out locked) && locked)
                    {
                        return true;
                    }
                }
                if (string.Equals(name, "ModuleWheelBase", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals((module.GetValue("wheelType") ?? "").Trim(), "LEG",
                        StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private void DetectWheelProportions()
        {
            if (part == null)
            {
                return;
            }
            // Re-evaluate at both startup passes. An exception is permission
            // to unlock, not a reason to require proportional scaling.
            // Never let an earlier detection latch the mandatory lock on.
            WheelProportionsRequired = false;
            var config = part.partInfo?.partConfig;
            if (AllowsUnlockedWheelScaling(config))
            {
                return;
            }
            // Loaded MODULE definitions are available even before all live
            // wheel modules and collider components have initialized.
            if (config != null)
            {
                foreach (var module in config.GetNodes("MODULE"))
                {
                    if (IsWheelModuleName(module.GetValue("name")))
                    {
                        WheelProportionsRequired = true;
                        return;
                    }
                }
            }

            foreach (var module in part.Modules)
            {
                if (module != null && (IsWheelModuleName(module.moduleName) ||
                    IsWheelModuleName(module.GetType().Name)))
                {
                    WheelProportionsRequired = true;
                    break;
                }
            }
            // KSPWheelCollider can be a component rather than a PartModule.
            if (!WheelProportionsRequired)
            {
                foreach (var component in part.GetComponentsInChildren<Component>(true))
                {
                    if (component != null && IsWheelModuleName(component.GetType().Name) &&
                        component.GetComponentInParent<Part>() == part)
                    {
                        WheelProportionsRequired = true;
                        break;
                    }
                }
            }
        }

        [KSPField(isPersistant = false, guiActiveEditor = true, guiName = "#PartSculptor_Stretch_children",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        [UI_Toggle(scene = UI_Scene.Editor, enabledText = "#PartSculptor_On", disabledText = "#PartSculptor_Off",
            affectSymCounterparts = UI_Scene.None, suppressEditorShipModified = true)]
        public bool scaleChildren = false;

        [KSPField(isPersistant = false, guiActiveEditor = true, guiName = "#PartSculptor_Match_node_sizes",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        [UI_Toggle(scene = UI_Scene.Editor, enabledText = "#PartSculptor_On", disabledText = "#PartSculptor_Off",
            affectSymCounterparts = UI_Scene.None, suppressEditorShipModified = true)]
        public bool matchNodeSizes = false;

        [KSPField(isPersistant = false, guiActiveEditor = true, guiName = "#PartSculptor_Match_attached_faces",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        [UI_Toggle(scene = UI_Scene.Editor, enabledText = "#PartSculptor_On", disabledText = "#PartSculptor_Off",
            affectSymCounterparts = UI_Scene.None, suppressEditorShipModified = true)]
        public bool matchAttachedFaces = false;

        [KSPField(isPersistant = false, guiActiveEditor = true, guiName = "#PartSculptor_Copy_attached_morph_steps",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        [UI_Toggle(scene = UI_Scene.Editor, enabledText = "#PartSculptor_On", disabledText = "#PartSculptor_Off",
            affectSymCounterparts = UI_Scene.None, suppressEditorShipModified = true)]
        public bool copyAttachedMorphSteps = false;

        // Per-part X/Z lock for ordinary axis edits and face-morph drags.
        // Preserve the existing aspect ratio, not necessarily equal axes.
        // All-axis Lock proportions takes priority for ordinary scaling.
        [KSPField(isPersistant = true, guiActiveEditor = true, guiName = "#PartSculptor_Lock_X_Z",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        [UI_Toggle(scene = UI_Scene.Editor, enabledText = "#PartSculptor_On", disabledText = "#PartSculptor_Off",
            affectSymCounterparts = UI_Scene.Editor)]
        public bool lockMorphXZ = true;

        // Two planar, deformable Y end faces. Values are saved with the craft
        // and applied in editor AND flight from immutable mesh vertices.
        [KSPField(isPersistant = true)] public float morphBottomX = 1f;
        [KSPField(isPersistant = true)] public float morphBottomZ = 1f;
        [KSPField(isPersistant = true)] public float morphBottomTiltX = 0f;
        [KSPField(isPersistant = true)] public float morphBottomTiltZ = 0f;
        // Linked face translation (normalized to each native half-width/depth).
        [KSPField(isPersistant = true)] public float morphBottomOffsetX = 0f;
        [KSPField(isPersistant = true)] public float morphBottomOffsetZ = 0f;
        [KSPField(isPersistant = true)] public float morphTopX = 1f;
        [KSPField(isPersistant = true)] public float morphTopZ = 1f;
        [KSPField(isPersistant = true)] public float morphTopTiltX = 0f;
        [KSPField(isPersistant = true)] public float morphTopTiltZ = 0f;
        [KSPField(isPersistant = true)] public float morphTopOffsetX = 0f;
        [KSPField(isPersistant = true)] public float morphTopOffsetZ = 0f;

        // Interior Y cross-sections. The mesh topology is rebuilt from the
        // immutable native mesh, so craft files store only editable parameters.
        // Keeping these separate from face-morph KSPFields also prevents old
        // saves from acquiring procedural rings by default.
        private const string PROCEDURAL_RING_NODE = "PARTSCULPTOR_PROCEDURAL_RING";
        private List<ProceduralRing> proceduralRings = new List<ProceduralRing>();
        private const string PROCEDURAL_VERTEX_NODE = "PARTSCULPTOR_PROCEDURAL_VERTEX";
        private List<ProceduralVertex> proceduralVertices = new List<ProceduralVertex>();
        private double proceduralVertexVolumeFactor = 1d;
        internal IList<ProceduralVertex> ProceduralVertices => proceduralVertices.AsReadOnly();
        internal bool HasProceduralGeometry => proceduralRings.Count != 0 || proceduralVertices.Count != 0;
        internal IList<ProceduralRing> ProceduralRings => proceduralRings.AsReadOnly();
        internal int ProceduralAddedVertices => faceMorph != null ? faceMorph.ProceduralVertexCount : 0;

        // Optional GameData behavior presets. No TweakScale PartModule is
        // required: these names resolve against TWEAKSCALEBEHAVIOR configs.
        // Inherited presets apply first; behavior and local exponent rules win.
        [KSPField(isPersistant = true)]
        public string behavior = "";

        [KSPField(isPersistant = true)]
        public string inheritBehavior = "";

        // Read-only actual angle of each end face. Morph TiltX/TiltZ are
        // dimensionless slopes; these readouts convert them to degrees after
        // face X/Z resize and independent part X/Y/Z stretch are included.
        [KSPField(guiActiveEditor = true, guiName = "#PartSculptor_Bottom_face_tilt",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public string displayBottomFaceTilt = "0.0° (X 0.0°, Z 0.0°)";

        [KSPField(guiActiveEditor = true, guiName = "#PartSculptor_Top_face_tilt",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public string displayTopFaceTilt = "0.0° (X 0.0°, Z 0.0°)";

        // Numeric tilt editing is deliberately separate from the persisted face
        // parameters. Changing a PAW input does not deform geometry until Apply.
        [KSPField(isPersistant = false, guiActiveEditor = true, guiName = "#PartSculptor_Tilt_face",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        [UI_ChooseOption(scene = UI_Scene.Editor, options = new string[] { "Bottom", "Top" })]
        public string numericTiltFace = "Top";

        [KSPField(isPersistant = false, guiActiveEditor = true, guiName = "#PartSculptor_Tilt_X_degrees",
            guiFormat = "F2", groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        [UI_FloatEdit(scene = UI_Scene.Editor, minValue = -89f, maxValue = 89f,
            incrementLarge = 5f, incrementSmall = 0.5f, incrementSlide = 0.1f,
            sigFigs = 3, affectSymCounterparts = UI_Scene.None)]
        public float numericTiltXDegrees = 0f;

        [KSPField(isPersistant = false, guiActiveEditor = true, guiName = "#PartSculptor_Tilt_Z_degrees",
            guiFormat = "F2", groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        [UI_FloatEdit(scene = UI_Scene.Editor, minValue = -89f, maxValue = 89f,
            incrementLarge = 5f, incrementSmall = 0.5f, incrementSlide = 0.1f,
            sigFigs = 3, affectSymCounterparts = UI_Scene.None)]
        public float numericTiltZDegrees = 0f;

        [KSPField(isPersistant = false, guiActiveEditor = true, guiName = "#PartSculptor_Numeric_tilt_status",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public string numericTiltStatus = "Select a face, enter X/Z angles, then Apply";

        private bool numericTiltPending;

        // Read-only, calculated editor values (not saved with the craft).
        [KSPField(guiActiveEditor = true, guiName = "#PartSculptor_Volume_multiplier",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public string displayVolume = "1x";

        [KSPField(guiActiveEditor = true, guiActive = true, guiName = "#PartSculptor_Part_volume",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public string displayPartVolume = "Calculating...";
        private float nextPartVolumeRead;
        private bool partVolumeWindowVisible;
        private bool partVolumeBudgetExceeded;
        private bool partVolumeDirty = true;
        private static int partVolumeWorkerBusy;
        private System.Threading.Tasks.Task<PartVolumeResult> partVolumeTask;
        private double partVolumeSnapshotDeterminant;
        private int partVolumeSnapshotVertices, partVolumeSnapshotTriangles;
        private string lastPartVolumeFailure;
        private bool partVolumeDiscardPending;
        private bool partVolumeReady;
        private double partVolumeCubicMetres;

        // Fuel configuration consumes the same numeric result as the PAW,
        // without requiring an open PAW or parsing its rounded display string.
        internal bool TryGetMeasuredPartVolume(out double cubicMetres, out string description)
        {
            if (ignoredKerbalOrFlag || part == null || model == null || part.partInfo == null || part.partInfo.partPrefab == null)
            {
                cubicMetres = 0d;
                description = "Unavailable";
                return true;
            }
            cubicMetres = partVolumeCubicMetres;
            description = displayPartVolume;
            return partVolumeReady && !partVolumeDirty && !partVolumeDiscardPending;
        }


        [KSPField(guiActiveEditor = true, guiName = "#PartSculptor_Dry_mass",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public string displayDryMass = "";

        [KSPField(guiActiveEditor = true, guiName = "#PartSculptor_Dry_cost",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public string displayDryCost = "";

        [KSPField(guiActiveEditor = true, guiName = "#PartSculptor_Tank_capacity",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public string displayCapacity = "";

        [KSPField(guiActiveEditor = true, guiName = "#PartSculptor_Scale_safety",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public string displayScaleSafety = "OK";

        [KSPField(guiActiveEditor = true, guiName = "#PartSculptor_Career_scale_limits",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public string displayCareerLimits = "";

        // The PAW quick selector offers absolute presets plus a readout-only
        // Custom entry for manual edits and relative preset applications.
        // Keep the last applied command separately so Repeat preset works for relative presets
        // selected from the full Presets window without adding them to the PAW.
        [KSPField(isPersistant = true, guiActiveEditor = true, guiName = "#PartSculptor_Scale_preset",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        [UI_ChooseOption(scene = UI_Scene.Editor,
            options = new string[] { "1x uniform" })]
        public string scalePreset = "1x uniform";

        private string lastAppliedPreset = "1x uniform";
        private bool lastAppliedRelative;
        // The PAW choice starts with only 1x in its attribute. Keep the saved
        // identity separate until the full catalog and saved axes are ready.
        private string loadedPresetDisplay;
        private bool presetRestorePending;
        private bool refreshingPresetOptions;
        internal string LastAppliedPreset => lastAppliedPreset;
        internal bool LastAppliedRelative => lastAppliedRelative;

        // Last values seen by the field callbacks (used for proportional lock).
        // OnLoad sees whether an existing craft explicitly persisted its lock
        // setting; settings defaults must never overwrite that choice.
        private bool hasSavedLockAxes;
        private bool hasSavedLockMorphXZ;
        private float lastX = 1f, lastY = 1f, lastZ = 1f;
        private bool lastLoggedLockAxes;

        private Transform model;
        private Vector3 prefabModelScale = Vector3.one;
        private readonly Dictionary<string, Vector3> prefabNodePos = new Dictionary<string, Vector3>();
        private readonly Dictionary<string, Vector3> prefabNodeOrigPos = new Dictionary<string, Vector3>();
        private readonly Dictionary<string, Vector3> prefabNodeOrientation = new Dictionary<string, Vector3>();
        private readonly Dictionary<string, int> prefabNodeSize = new Dictionary<string, int>();
        private Vector3 prefabSrfPos;
        private Vector3 prefabSrfOrientation;
        private int prefabSrfSize;
        private bool hasSrfNode;
        // Source (pre-stretch), scaled (pre-morph), and final node poses.
        // Persisted independently from B9 subtype-specific native baselines.
        private readonly NodeGeometryHistory nodeHistory = new NodeGeometryHistory();
        // Stock Breaking Ground servo nodes are pose-dependent, not foreign
        // native baselines. Discover the DLC type without a hard dependency.
        // Persist the units used by saved stock piston targets/soft limits.
        // Old crafts did not scale these distances, so their baseline is 1.
        [KSPField(isPersistant = true)] public float pistonTravelScale = 1f;
        private float pistonHardLimitScale = -1f;
        private bool pistonTravelWarning;
        private ConfigurableJoint pistonReferenceCorrectedJoint;
        private bool pistonReferenceWarning;
        private float pistonDiagnosticNext;
        private int pistonDiagnosticSamples;
        private string pistonDiagnosticLast;
        private PartModule stockServo;
        private FieldInfo servoNodesField;
        private readonly HashSet<string> servoConfiguredMovingIds = new HashSet<string>(StringComparer.Ordinal);
        private string servoConfiguredTransformName;
        private MethodInfo servoMovingObjectMethod;
        private Transform prefabServoMoving;
        private Transform liveServoConfiguredTransform;
        private bool servoMappingWarning;
        private readonly HashSet<string> servoPrefabNodeIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> servoRestoredNodeIds = new HashSet<string>(StringComparer.Ordinal);
        private int geometryInitializedFrame;
        private bool flightProceduralRestorePending;
        private bool flightStaticGeometryPrepared;
        private int flightGeometryRetries;
        private const int MaxFlightGeometryRetries = 4;
        private bool initialized;
        private bool ignoredKerbalOrFlag;

        private static bool IsKerbalOrFlagName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            // Runtime GameObjects can have the Unity clone suffix; the
            // AvailablePart name normally has no suffix.
            if (name.EndsWith("(Clone)", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - "(Clone)".Length);
            }

            return name.StartsWith("kerbalEVA", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("flag", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("FlagSite", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("flagPart", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsKerbalOrFlagPart(Part candidate)
        {
            if (candidate == null)
            {
                return false;
            }

            if (IsKerbalOrFlagName(candidate.name) ||
                (candidate.partInfo != null && IsKerbalOrFlagName(candidate.partInfo.name)))
            {
                return true;
            }
            // Class checks also catch renamed/modded EVA Kerbals and flags.
            // FlagDecal alone is NOT an exclusion: pods and other ordinary
            // spacecraft parts often display a mission flag.
            if (candidate.Modules != null)
            {
                foreach (var module in candidate.Modules)
                {
                    if (module is KerbalEVA || module is FlagSite ||
                        module is FlagDecalBackground)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private bool IgnoreKerbalOrFlag => ignoredKerbalOrFlag || (!initialized && IsKerbalOrFlagPart(part));

        private bool SkipKerbalOrFlagStartup()
        {
            if (!IgnoreKerbalOrFlag)
            {
                return false;
            }

            ignoredKerbalOrFlag = true;
            initialized = false;
            if (Fields != null)
            {
                foreach (var field in Fields)
                {
                    field.guiActive = false;
                    field.guiActiveEditor = false;
                }
            }

            if (Events != null)
            {
                foreach (var action in Events)
                {
                    action.guiActive = false;
                    action.guiActiveEditor = false;
                    action.active = false;
                }
            }
            // Disable Unity callbacks and KSP module processing. Explicit
            // mass/cost guards below cover queries even if KSP ignores this flag.
            isEnabled = false;
            enabled = false;
            return true;
        }


        private enum NodeApplyReason
        {
            User,       // explicit scaling or ordinary symmetry/undo change
            Load,       // initialization and silent model repairs
            TweakScale, // TweakScale has already rewritten its node positions
            Foreign     // a third-party module has replaced attachment nodes
        }
        private readonly NodeAttachWatcher nodeAttachWatcher = new NodeAttachWatcher();
        private readonly AttachmentLoadFix attachmentFix = new AttachmentLoadFix();
        internal AttachmentLoadFix AttachmentFix => attachmentFix;
        internal bool AttachmentReady
        {
            get
            {
                if (model == null)
                {
                    return true;
                }

                if (!initialized || b9SubtypeChangePending)
                {
                    return false;
                }
                // Do not align children against nodes which B9 has just
                // replaced but PartSculptor has not yet restored to the
                // selected subtype's stretched/morphed coordinates.
                return !nodeHistory.ChangedExternally(part);
            }
        }
        internal bool HasStretchedGeometry => initialized && (Mathf.Abs(scaleX - 1f) > 0.0001f ||
                Mathf.Abs(scaleY - 1f) > 0.0001f ||
                Mathf.Abs(scaleZ - 1f) > 0.0001f);

        // Per-instance tracking prevents switchers which replace resources from
        // inheriting the capacity of a previously selected tank configuration.
        // Resource modules own their native (including TweakScale) capacities;
        // this module owns ONLY the additional X*Y*Z multiplier.
        private sealed class ResourceScaleData
        {
            public PartResource resource;
            public string name;
            public double nativeCapacity;        // resource capacity before stretching
            public double lastWrittenCapacity;   // detects writes by another module
        }

        private readonly Dictionary<PartResource, ResourceScaleData> liveResourceScale =
            new Dictionary<PartResource, ResourceScaleData>();
        private readonly Dictionary<string, double> savedResourceBases =
            new Dictionary<string, double>();
        private readonly Dictionary<string, double> prefabResourceCapacity =
            new Dictionary<string, double>();
        private bool resourcesInitialized;
        private bool resourceCheckPending;
        private bool resourceDisplayDirty;
        private bool hasDynamicResourceProvider;
        private float nextResourceCheckTime;
        private int nextGeometryCheckFrame;
        private Vector3 lastAcceptedScale = Vector3.one;
        private string restrictedReason;
        private string limitWarning = "";
        private string lastLoggedWarning = "";
        private bool writingResources;
        private bool changeAlreadyValidated;
        private PartExponentScaler exponentScaler;
        private CrewCapacityScaling crewCapacityScaling;
        private EngineEffectScaling visualEffects;
        private DockingPortScaling dockingPorts;
        private FaceMorphSupport faceMorph;
        // Temporary, independently cloned mesh assets on KSP Alt-copy/symmetry.
        private List<Mesh> copiedMorphMeshInstances;
        private readonly ScaledValuesWindow scaledValuesWindow = new ScaledValuesWindow();

        // A single ship notification is delivered after ALL direct, symmetry,
        // and descendant edits in the current frame. Avoid re-triggering our
        // own resource checks on every part during this notification.
        private static bool shipNotificationPending;
        private static bool dispatchingShipNotification;
        private static int shipNotificationQueuedFrame;

        // Only one editor event subscription for the entire mod, regardless
        // of craft part count. A second (usually small) set contains tanks
        // whose module can rewrite resource capacities.
        private static readonly HashSet<ModulePartSculptor> editorModules =
            new HashSet<ModulePartSculptor>();
        private static readonly HashSet<ModulePartSculptor> dynamicEditorModules =
            new HashSet<ModulePartSculptor>();

        // KSP's EventData.Add does not accept static method delegates:
        // its internal EvtDelegate constructor dereferences delegate.Target.
        // Keep one long-lived INSTANCE target, so we still subscribe once
        // for the whole mod without binding the listener to any individual
        // part that might be deleted while others remain in the editor.
        private sealed class EditorShipModifiedListener
        {
            public void OnShipModified(ShipConstruct ship)
            {
                OnAnyEditorShipModified(ship);
            }

            public void OnPartPlaced(Part placed)
            {
                OnAnyEditorPartPlaced(placed);
            }
        }

        private static readonly EditorShipModifiedListener editorShipModifiedListener =
            new EditorShipModifiedListener();
        private static bool editorShipListenerRegistered;
        private static bool editorPlacedListenerRegistered;

        // Legacy saves store the total multiplier, not just nonuniform stretch.
        // Saved explicitly in OnSave/OnLoad; double is not a reliable KSPField.
        public double lastAppliedResourceVolume = 1d;
        private const string RESOURCE_NODE = "PARTSCULPTOR_RESOURCE";
        private const string B9_RESOURCE_NODE = "PARTSCULPTOR_B9_RESOURCE";
        private const string B9_VOLUME_NODE = "PARTSCULPTOR_B9_BASE_VOLUME";
        private const string B9_PARENT_VOLUME_NODE = "PARTSCULPTOR_B9_PARENT_VOLUME";
        // Native, signed volumeAddedToParent for every B9 child subtype.
        private readonly Dictionary<string, double> b9ParentVolumes =
            new Dictionary<string, double>(StringComparer.Ordinal);
        // Baseline per B9 switcher, independent of selected subtype.
        private readonly Dictionary<string, double> b9BaseVolumes =
            new Dictionary<string, double>(StringComparer.Ordinal);
        private const string B9_NODE_BASELINE = "PARTSCULPTOR_B9_NODE";
        private sealed class B9NodeData
        {
            public Vector3 position;
            public Vector3 original;
            public Vector3 orientation;
            public int size;
        }
        private readonly Dictionary<string, B9NodeData> b9NodeBaselines =
            new Dictionary<string, B9NodeData>(StringComparer.Ordinal);
        // Stack nodes with immutable NODE positions defined by B9 config.
        // Their native baselines must not be re-adopted from the other subtype.
        private readonly HashSet<string> b9ConfiguredStackNodes =
            new HashSet<string>(StringComparer.Ordinal);
        private static string B9NodeKey(string signature, string name)
        {
            return B9PartSwitchSupport.ResourceKey(signature, name);
        }
        private static void SaveB9Vector(ConfigNode node, string prefix, Vector3 value)
        {
            node.AddValue(prefix + "X", value.x.ToString("R", CultureInfo.InvariantCulture));
            node.AddValue(prefix + "Y", value.y.ToString("R", CultureInfo.InvariantCulture));
            node.AddValue(prefix + "Z", value.z.ToString("R", CultureInfo.InvariantCulture));
        }
        private static bool ReadB9Vector(ConfigNode node, string prefix, out Vector3 result)
        {
            result = Vector3.zero;
            float x, y, z;
            if (!float.TryParse(node.GetValue(prefix + "X"), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out x) ||
                !float.TryParse(node.GetValue(prefix + "Y"), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out y) ||
                !float.TryParse(node.GetValue(prefix + "Z"), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out z) ||
                float.IsInfinity(x) || float.IsNaN(x) ||
                float.IsInfinity(y) || float.IsNaN(y) ||
                float.IsInfinity(z) || float.IsNaN(z))
            {
                return false;
            }

            result = new Vector3(x, y, z);
            return true;
        }

        // Native capacities are keyed by the complete B9 subtype combination
        // so returning to an earlier subtype cannot compound its volume.
        private readonly Dictionary<string, double> b9ResourceBaselines =
            new Dictionary<string, double>(StringComparer.Ordinal);
        private B9PartSwitchSupport b9Support;
        private string b9Signature;
        private bool b9SubtypeChangePending;
        private float nextB9CapacityRecheck;
        private bool b9ResourceRebasePending;
        private int b9SubtypeChangedFrame;

        // Non-B9 tank switchers own their native contents. Persist separate
        // native capacities for every selected tank configuration so repeated
        // A -> B -> A switches and craft reloads cannot compound stretching.
        private const string FUEL_SWITCH_RESOURCE_NODE = "PARTSCULPTOR_FUEL_SWITCH_RESOURCE";
        private readonly Dictionary<string, double> fuelSwitchResourceBases =
            new Dictionary<string, double>(StringComparer.Ordinal);
        private FuelSwitchSupport fuelSwitchSupport;
        // MFT owns the *allocated tank volume*, not just PartResource.maxAmount.
        // Preserve its original volume independently of resource allocations.
        private const string MFT_VOLUME_NODE = "PARTSCULPTOR_MFT_VOLUME";
        private readonly Dictionary<string, double> mftNativeVolumes =
            new Dictionary<string, double>(StringComparer.Ordinal);
        private MFTVolumeSupport mftVolumeSupport;
        private float nextMFTVolumeCheck;
        private string fuelSwitchSignature;
        private bool fuelSwitchChangePending;
        private bool fuelSwitchResourceRebasePending;
        private int fuelSwitchChangedFrame;

        private string FuelSwitchKeySignature()
        {
            // Include both identities where a tank supports multiple systems.
            return (b9Signature ?? "") + "@" + (fuelSwitchSignature ?? "");
        }

        private const string EXPONENT_BASE_NODE = "PARTSCULPTOR_EXPONENT_BASE";
        // Per-binding native values are saved separately from stretched live
        // values so every edit is based on the original field, not the result
        // of the previous edit (also after editor reload or craft copy).
        private readonly Dictionary<string, ConfigNode> savedExponentBaselines =
            new Dictionary<string, ConfigNode>(StringComparer.OrdinalIgnoreCase);
        internal IDictionary<string, ConfigNode> SavedExponentBaselines => savedExponentBaselines;

        // TweakScale (optional, soft dependency via reflection)
        private PartModule tsModule;
        private FieldInfo tsFactorField;
        private float lastBase = 1f;

        private Vector3 Target => new Vector3(scaleX, scaleY, scaleZ);

        // Uniform TweakScale factor that the stretch is applied on top of.
        private float BaseFactor
        {
            get
            {
                if (tsModule == null || tsFactorField == null)
                {
                    return 1f;
                }

                float f = (float)tsFactorField.GetValue(tsModule);
                return (f > 0f && !float.IsNaN(f) && !float.IsInfinity(f)) ? f : 1f;
            }
        }

        private void FindTweakScale()
        {
            foreach (var m in part.Modules)
            {
                for (var t = m.GetType(); t != null && t != typeof(PartModule); t = t.BaseType)
                {
                    if (t.Name != "TweakScale")
                    {
                        continue;
                    }

                    var f = t.GetField("currentScaleFactor", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (f == null || f.FieldType != typeof(float))
                    {
                        continue;
                    }

                    tsModule = m;
                    tsFactorField = f;

                    // Seed TweakScale's baseline model scale with the prefab's, so it never
                    // captures an already-stretched model as its "unscaled" size.
                    var d = t.GetField("defaultTransformScale", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (d != null && d.FieldType == typeof(Vector3))
                    {
                        Vector3 v = (Vector3)d.GetValue(m);
                        if (v.x == 0f)
                        {
                            d.SetValue(m, prefabModelScale);
                        }
                    }
                    return;
                }
            }
        }

        // Sent by TweakScale after it has rescaled the part (it has already reset the
        // model scale and node positions to its own uniform values by then).
        [KSPEvent(guiActive = false, guiActiveEditor = false, active = true)]
        public void OnPartScaleChanged(BaseEventDetails data)
        {
            if (!initialized)
            {
                return;
            }
            // This runs in the middle of TweakScale's own rescale (before it moves on
            // to child parts), so it must never throw and must not fire editor events.
            try
            {
                AfterTweakScale();
            }
            catch (System.Exception e)
            {
                Log.Error("Error handling TweakScale change on " + part.name + ": " + e);
            }
        }

        private void OnMatchNodeSizesModified(object value)
        {
            MatchNodeSizesGlobal = matchNodeSizes;
        }

        private void OnMatchAttachedFacesModified(object value)
        {
            MatchAttachedFacesGlobal = matchAttachedFaces;
        }

        private void OnCopyAttachedMorphStepsModified(object value)
        {
            CopyAttachedMorphStepsGlobal = copyAttachedMorphSteps;
        }

        private void OnScaleChildrenModified(object value)
        {
            ScaleDebug.Change(part, "ui", "Stretch children", ScaleChildrenGlobal, scaleChildren);
            ScaleChildrenGlobal = scaleChildren;
        }

        public override void OnWasCopied(PartModule copyPartModule, bool asSymCounterpart)
        {
            base.OnWasCopied(copyPartModule, asSymCounterpart);
            ModulePartSculptor copy = copyPartModule as ModulePartSculptor;
            if (copy == null || copy == this || copy.part == null || copy.part == part)
            {
                return;
            }

            if (IgnoreKerbalOrFlag || IsKerbalOrFlagPart(copy.part))
            {
                return;
            }
            // Deep-copy the procedural parameters: symmetry and Alt-copies may
            // otherwise accidentally edit the source part's list of rings.
            copy.scalePreset = scalePreset;
            copy.loadedPresetDisplay = presetRestorePending ? loadedPresetDisplay : scalePreset;
            copy.presetRestorePending = !copy.initialized || presetRestorePending;
            copy.lastAppliedPreset = lastAppliedPreset;
            copy.lastAppliedRelative = lastAppliedRelative;
            copy.proceduralRings = new List<ProceduralRing>(proceduralRings);
            copy.proceduralVertices = new List<ProceduralVertex>(proceduralVertices);
            copy.proceduralVertexVolumeFactor = proceduralVertexVolumeFactor;
            // A copied PartModule must never retain its source's morph support.
            if (ReferenceEquals(copy.faceMorph, faceMorph))
            {
                copy.faceMorph = null;
            }
            // A copy which has already constructed its own support is isolated;
            // replacing its assigned meshes would break subsequent morph edits.
            if (copy.faceMorph != null && copy.faceMorph.Valid)
            {
                return;
            }
            // Both Alt-copy (independent part) and symmetry copies require
            // independent mesh ownership. Symmetry only shares face VALUES.
            FaceMorphSupport.ReleaseDetachedMorphMeshes(copy.part,
                copy.copiedMorphMeshInstances);
            var detached = FaceMorphSupport.DetachCopiedMorphMeshes(copy.part);
            if (copy.copiedMorphMeshInstances == null)
            {
                copy.copiedMorphMeshInstances = detached;
            }
            else
            {
                copy.copiedMorphMeshInstances.AddRange(detached);
            }
        }

        private void OnDestroy()
        {
            ScaleGizmo.HideFor(this);
            FaceMorphGizmo.HideFor(this);
            ScalePresetEditor.CloseFor(this);
            MorphedPartExportWindow.CloseFor(this);
            WeldedPartExportWindow.CloseFor(this);
            ScalePresetsWindow.CloseFor(this);
            scaledValuesWindow.Close();
            CloseControlsWindowFor(this);
            faceMorph?.Dispose();
            faceMorph = null;
            // This part is going away, so none of its copied-only meshes can
            // remain referenced by a live PartSculptor owner.
            if (copiedMorphMeshInstances != null)
            {
                foreach (var copiedMesh in copiedMorphMeshInstances)
                {
                    if (copiedMesh != null)
                    {
                        UnityEngine.Object.Destroy(copiedMesh);
                    }
                }

                copiedMorphMeshInstances.Clear();
            }
            var f = Fields?["scaleChildren"];
            if (f != null)
            {
                f.OnValueModified -= OnScaleChildrenModified;
            }

            f = Fields?["matchNodeSizes"];
            if (f != null)
            {
                f.OnValueModified -= OnMatchNodeSizesModified;
            }

            f = Fields?["matchAttachedFaces"];
            if (f != null)
            {
                f.OnValueModified -= OnMatchAttachedFacesModified;
            }

            f = Fields?["copyAttachedMorphSteps"];
            if (f != null)
            {
                f.OnValueModified -= OnCopyAttachedMorphStepsModified;
            }

            editorModules.Remove(this);
            dynamicEditorModules.Remove(this);
            // Unsubscribe only after the last PartSculptor part goes away.
            // Never register or remove a static callback with KSP EventData.
            if (editorModules.Count == 0)
            {
                if (editorShipListenerRegistered)
                {
                    GameEvents.onEditorShipModified?.Remove(editorShipModifiedListener.OnShipModified);

                    editorShipListenerRegistered = false;
                }
                if (editorPlacedListenerRegistered)
                {
                    GameEvents.onEditorPartPlaced?.Remove(editorShipModifiedListener.OnPartPlaced);

                    editorPlacedListenerRegistered = false;
                }
                shipNotificationPending = false;
            }
        }

        private void AfterTweakScale()
        {
            ScaleDebug.Change(part, "tweakscale", "base scale", lastBase, BaseFactor);
            lastBase = BaseFactor;
            // TweakScale already scaled children's attach points uniformly about this
            // part, which keeps them on our stretched surfaces; only fix ourselves.
            // TweakScale fires the ship-modified event itself when it's done.
            Apply(true, false, false, NodeApplyReason.TweakScale);
        }

        // ------------------------------------------------------------------ setup

        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            if (IgnoreKerbalOrFlag)
            {
                return;
            }

            if (node != null && node.HasValue("lockAxes"))
            {
                hasSavedLockAxes = true;
            }

            if (node != null && node.HasValue("lockMorphXZ"))
            {
                hasSavedLockMorphXZ = true;
            }

            partVolumeDirty = true;
            attachmentFix.Load(node);
            nodeHistory.Load(node);
            proceduralRings.Clear();
            proceduralVertices.Clear();
            proceduralVertexVolumeFactor = 1d;
            flightStaticGeometryPrepared = false;
            flightProceduralRestorePending = false;
            flightGeometryRetries = 0;
            if (node == null)
            {
                return;
            }

            loadedPresetDisplay = node.GetValue("scalePreset");
            presetRestorePending = true;
            lastAppliedPreset = node.GetValue("lastAppliedPreset");
            bool.TryParse(node.GetValue("lastAppliedRelative"), out lastAppliedRelative);
            foreach (var ringNode in node.GetNodes(PROCEDURAL_RING_NODE))
            {
                float height, width, depth, tiltX = 0f, tiltZ = 0f;
                if (!float.TryParse(ringNode.GetValue("height"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out height) ||
                    !float.TryParse(ringNode.GetValue("width"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out width) ||
                    !float.TryParse(ringNode.GetValue("depth"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out depth))
                {
                    continue;
                }

                float.TryParse(ringNode.GetValue("tiltX"), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out tiltX);
                float.TryParse(ringNode.GetValue("tiltZ"), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out tiltZ);
                proceduralRings.Add(new ProceduralRing(height, width, depth, tiltX, tiltZ));
            }
            proceduralRings.Sort((a, b) => a.Height.CompareTo(b.Height));
            if (!ProceduralMeshBuilder.Valid(proceduralRings))
            {
                Log.Warning("Invalid saved Procedural Geometry rings on " +
                    (part != null ? part.name : "unknown part") + "; ignoring them");
                proceduralRings.Clear();
            }
            foreach (var vertexNode in node.GetNodes(PROCEDURAL_VERTEX_NODE))
            {
                int submesh;
                Vector3 anchor, offset;
                string meshKey = vertexNode.GetValue("mesh");
                if (string.IsNullOrEmpty(meshKey) ||
                    !int.TryParse(vertexNode.GetValue("submesh"), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out submesh) || submesh < 0 ||
                    !ReadB9Vector(vertexNode, "anchor", out anchor) ||
                    !ReadB9Vector(vertexNode, "offset", out offset) ||
                    !ProceduralMeshBuilder.Finite(anchor) || !ProceduralMeshBuilder.Finite(offset) ||
                    proceduralVertices.Count >= ProceduralMeshBuilder.MaxIndividualVertices)
                {
                    Log.Warning("Invalid saved individual vertex data; ignoring vertex edits");
                    proceduralVertices.Clear();
                    break;
                }
                float radius = 0f;
                if (vertexNode.HasValue("influenceRadius") &&
                    (!float.TryParse(vertexNode.GetValue("influenceRadius"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out radius) ||
                     !ProceduralMeshBuilder.ValidInfluenceRadius(radius)))
                {
                    Log.Warning("Invalid saved vertex influence radius; ignoring vertex edits");
                    proceduralVertices.Clear();
                    break;
                }
                proceduralVertices.Add(new ProceduralVertex(meshKey, submesh, anchor, offset, radius));
            }
            double savedVertexVolume;
            if (proceduralVertices.Count != 0 && double.TryParse(node.GetValue("proceduralVertexVolumeFactor"),
                NumberStyles.Float, CultureInfo.InvariantCulture, out savedVertexVolume) && Valid(savedVertexVolume))
            {
                proceduralVertexVolumeFactor = savedVertexVolume;
            }

            if (HasProceduralGeometry && HighLogic.LoadedSceneIsFlight)
            {
                ScaleDebug.Info(part, "launch geometry", "OnLoad rings=" + proceduralRings.Count +
                    "; vertices=" + proceduralVertices.Count + "; saved vertex volume=" +
                    ScaleDebug.Format(proceduralVertexVolumeFactor));
            }

            double volume;
            if (double.TryParse(node.GetValue("lastAppliedResourceVolume"),
                NumberStyles.Float, CultureInfo.InvariantCulture, out volume) && Valid(volume))
            {
                lastAppliedResourceVolume = volume;
            }

            savedExponentBaselines.Clear();
            foreach (var entry in node.GetNodes(EXPONENT_BASE_NODE))
            {
                string path = entry.GetValue("path");
                if (!string.IsNullOrEmpty(path))
                {
                    savedExponentBaselines[path] = entry;
                }
            }
            b9BaseVolumes.Clear();
            foreach (var entry in node.GetNodes(B9_VOLUME_NODE))
            {
                string key = entry.GetValue("key");
                double native;
                if (!string.IsNullOrEmpty(key) &&
                    double.TryParse(entry.GetValue("nativeBaseVolume"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out native) &&
                    native >= 0d && !double.IsInfinity(native) && !double.IsNaN(native))
                {
                    b9BaseVolumes[key] = native;
                }
            }
            b9ParentVolumes.Clear();
            foreach (var entry in node.GetNodes(B9_PARENT_VOLUME_NODE))
            {
                string switchKey = entry.GetValue("switchKey");
                string subtype = entry.GetValue("subtype");
                double native;
                if (!string.IsNullOrEmpty(switchKey) &&
                    !string.IsNullOrEmpty(subtype) &&
                    double.TryParse(entry.GetValue("nativeVolumeAddedToParent"),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out native) &&
                    !double.IsNaN(native) && !double.IsInfinity(native) &&
                    native >= -float.MaxValue && native <= float.MaxValue)
                {
                    b9ParentVolumes[B9PartSwitchSupport.ResourceKey(switchKey, subtype)] = native;
                }
            }
            b9NodeBaselines.Clear();
            b9ConfiguredStackNodes.Clear();
            foreach (var entry in node.GetNodes(B9_NODE_BASELINE))
            {
                string signature = entry.GetValue("signature");
                string id = entry.GetValue("id");
                Vector3 pos, orig, normal;
                int size;
                if (string.IsNullOrEmpty(signature) || string.IsNullOrEmpty(id) ||
                    !ReadB9Vector(entry, "position", out pos) ||
                    !ReadB9Vector(entry, "original", out orig) ||
                    !ReadB9Vector(entry, "orientation", out normal) ||
                    !int.TryParse(entry.GetValue("size"), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out size))
                {
                    continue;
                }

                b9NodeBaselines[B9NodeKey(signature, id)] = new B9NodeData
                {
                    position = pos,
                    original = orig,
                    orientation = normal,
                    size = size
                };
            }
            b9ResourceBaselines.Clear();
            foreach (var entry in node.GetNodes(B9_RESOURCE_NODE))
            {
                string signature = entry.GetValue("signature");
                string name = entry.GetValue("name");
                double native;
                if (!string.IsNullOrEmpty(signature) && !string.IsNullOrEmpty(name) &&
                    double.TryParse(entry.GetValue("nativeCapacity"),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out native) && Valid(native))
                {
                    b9ResourceBaselines[B9PartSwitchSupport.ResourceKey(signature, name)] = native;
                }
            }
            mftNativeVolumes.Clear();
            foreach (var entry in node.GetNodes(MFT_VOLUME_NODE))
            {
                string id = entry.GetValue("id");
                double native;
                if (!string.IsNullOrEmpty(id) &&
                    double.TryParse(entry.GetValue("nativeVolume"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out native) &&
                    ScaleMath.PositiveFinite(native))
                {
                    mftNativeVolumes[id] = native;
                }
            }
            fuelSwitchResourceBases.Clear();
            foreach (var entry in node.GetNodes(FUEL_SWITCH_RESOURCE_NODE))
            {
                string signature = entry.GetValue("signature");
                string name = entry.GetValue("name");
                double native;
                if (!string.IsNullOrEmpty(signature) && !string.IsNullOrEmpty(name) &&
                    double.TryParse(entry.GetValue("nativeCapacity"),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out native) &&
                    FuelSwitchMath.FinitePositive(native))
                {
                    fuelSwitchResourceBases[FuelSwitchSupport.Key(signature, name)] = native;
                }
            }
            savedResourceBases.Clear();
            foreach (var entry in node.GetNodes(RESOURCE_NODE))
            {
                string name = entry.GetValue("name");
                double baseline;
                if (!string.IsNullOrEmpty(name) &&
                    double.TryParse(entry.GetValue("nativeCapacity"),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out baseline) && Valid(baseline))
                {
                    savedResourceBases[name] = baseline;
                }
            }
        }

        public override void OnSave(ConfigNode node)
        {
            base.OnSave(node);
            if (IgnoreKerbalOrFlag)
            {
                return;
            }

            if (node == null)
            {
                return;
            }
            // Persist the display identity independently of the axes. Saving
            // before initialization must not lose a pending loaded preset.
            string savedDisplay = ScalePresetMath.ResolveDisplay(
                ScalePresetRegistry.AbsolutePresets(),
                presetRestorePending ? loadedPresetDisplay : scalePreset,
                scaleX, scaleY, scaleZ);
            node.SetValue("scalePreset", savedDisplay, true);
            node.SetValue("lastAppliedPreset", lastAppliedPreset ??
                (savedDisplay == "Custom" ? "1x uniform" : savedDisplay), true);
            node.SetValue("lastAppliedRelative", lastAppliedRelative.ToString(), true);
            if (initialized && HighLogic.LoadedSceneIsEditor && stockServo != null)
            {
                RepairStockServoNodes();
            }

            attachmentFix.Save(node, part, initialized);
            node.RemoveNodes(PROCEDURAL_RING_NODE);
            foreach (var ring in proceduralRings)
            {
                var ringNode = node.AddNode(PROCEDURAL_RING_NODE);
                ringNode.AddValue("height", ring.Height.ToString("R", CultureInfo.InvariantCulture));
                ringNode.AddValue("width", ring.Width.ToString("R", CultureInfo.InvariantCulture));
                ringNode.AddValue("depth", ring.Depth.ToString("R", CultureInfo.InvariantCulture));
                ringNode.AddValue("tiltX", ring.TiltX.ToString("R", CultureInfo.InvariantCulture));
                ringNode.AddValue("tiltZ", ring.TiltZ.ToString("R", CultureInfo.InvariantCulture));
            }
            node.SetValue("proceduralVertexVolumeFactor",
                proceduralVertexVolumeFactor.ToString("R", CultureInfo.InvariantCulture), true);
            node.RemoveNodes(PROCEDURAL_VERTEX_NODE);
            foreach (var vertex in proceduralVertices)
            {
                var vertexNode = node.AddNode(PROCEDURAL_VERTEX_NODE);
                vertexNode.AddValue("mesh", vertex.MeshKey);
                vertexNode.AddValue("submesh", vertex.Submesh.ToString(CultureInfo.InvariantCulture));
                SaveB9Vector(vertexNode, "anchor", vertex.Anchor);
                SaveB9Vector(vertexNode, "offset", vertex.Offset);
                vertexNode.AddValue("influenceRadius", vertex.InfluenceRadius.ToString("R", CultureInfo.InvariantCulture));
            }
            // Preserve the last FINAL morphed node pose, not merely the
            // conventional stretched node that FaceMorphSupport later offsets.
            // Do not bless a foreign write as ours merely because KSP saves
            // the vessel before the next scheduled geometry repair.
            nodeHistory.Save(node);
            node.SetValue("lastAppliedResourceVolume",
                lastAppliedResourceVolume.ToString("R", CultureInfo.InvariantCulture), true);
            // When the scaler has started, serialize its immutable source
            // values. If OnSave runs before initialization, retain any loaded
            // snapshots rather than replacing them with already-scaled data.
            if (exponentScaler != null)
            {
                node.RemoveNodes(EXPONENT_BASE_NODE);
                exponentScaler.SaveBaselines(node, EXPONENT_BASE_NODE);
            }
            else if (savedExponentBaselines.Count > 0)
            {
                // Preserve loaded baselines if a disabled/not-yet-started part
                // is saved without running the exponent binder.
                node.RemoveNodes(EXPONENT_BASE_NODE);
                foreach (var saved in savedExponentBaselines.Values)
                {
                    node.AddNode(saved);
                }
            }
            node.RemoveNodes(B9_VOLUME_NODE);
            foreach (var entry in b9BaseVolumes)
            {
                var record = node.AddNode(B9_VOLUME_NODE);
                record.AddValue("key", entry.Key);
                record.AddValue("nativeBaseVolume",
                    entry.Value.ToString("R", CultureInfo.InvariantCulture));
            }
            node.RemoveNodes(B9_PARENT_VOLUME_NODE);
            foreach (var entry in b9ParentVolumes)
            {
                // ResourceKey contains a control-character separator; never
                // write it directly into a craft ConfigNode value.
                string switchKey, subtype;
                if (!B9PartSwitchSupport.SplitResourceKey(entry.Key,
                    out switchKey, out subtype))
                {
                    continue;
                }

                var record = node.AddNode(B9_PARENT_VOLUME_NODE);
                record.AddValue("switchKey", switchKey);
                record.AddValue("subtype", subtype);
                record.AddValue("nativeVolumeAddedToParent",
                    entry.Value.ToString("R", CultureInfo.InvariantCulture));
            }
            node.RemoveNodes(B9_NODE_BASELINE);
            foreach (var entry in b9NodeBaselines)
            {
                string signature, id;
                if (!B9PartSwitchSupport.SplitResourceKey(entry.Key, out signature, out id))
                {
                    continue;
                }

                var record = node.AddNode(B9_NODE_BASELINE);
                record.AddValue("signature", signature);
                record.AddValue("id", id);
                SaveB9Vector(record, "position", entry.Value.position);
                SaveB9Vector(record, "original", entry.Value.original);
                SaveB9Vector(record, "orientation", entry.Value.orientation);
                record.AddValue("size", entry.Value.size.ToString(CultureInfo.InvariantCulture));
            }
            node.RemoveNodes(B9_RESOURCE_NODE);
            foreach (var entry in b9ResourceBaselines)
            {
                string signature, name;
                if (!B9PartSwitchSupport.SplitResourceKey(entry.Key, out signature, out name))
                {
                    continue;
                }

                var record = node.AddNode(B9_RESOURCE_NODE);
                record.AddValue("signature", signature);
                record.AddValue("name", name);
                record.AddValue("nativeCapacity", entry.Value.ToString("R", CultureInfo.InvariantCulture));
            }
            node.RemoveNodes(MFT_VOLUME_NODE);
            foreach (var entry in mftNativeVolumes)
            {
                var record = node.AddNode(MFT_VOLUME_NODE);
                record.AddValue("id", entry.Key);
                record.AddValue("nativeVolume",
                    entry.Value.ToString("R", CultureInfo.InvariantCulture));
            }
            node.RemoveNodes(FUEL_SWITCH_RESOURCE_NODE);
            foreach (var entry in fuelSwitchResourceBases)
            {
                string signature, name;
                if (!FuelSwitchSupport.SplitKey(entry.Key, out signature, out name))
                {
                    continue;
                }

                var record = node.AddNode(FUEL_SWITCH_RESOURCE_NODE);
                record.AddValue("signature", signature);
                record.AddValue("name", name);
                record.AddValue("nativeCapacity", entry.Value.ToString("R", CultureInfo.InvariantCulture));
            }
            node.RemoveNodes(RESOURCE_NODE);
            foreach (var data in liveResourceScale.Values)
            {
                if (data.resource == null || !Valid(data.nativeCapacity))
                {
                    continue;
                }

                var entry = node.AddNode(RESOURCE_NODE);
                entry.AddValue("name", data.name);
                entry.AddValue("nativeCapacity",
                    data.nativeCapacity.ToString("R", CultureInfo.InvariantCulture));
            }
        }

        private static void OnAnyEditorShipModified(ShipConstruct ship)
        {
            WeldedPartExportWindow.MarkWeldDirty();
            if (dispatchingShipNotification)
            {
                return;
            }
            // Known resource switchers only. Stock tanks get a direct
            // OnPartResourceChanged callback; optionally include all tanks
            // using checkAllResourcesPeriodically in Settings.cfg.
            foreach (var module in dynamicEditorModules)
            {
                if (module != null && module.initialized)
                {
                    module.resourceCheckPending = true;
                }
            }
        }

        // Unlike a parent-reference transition, KSP's placed event also fires
        // when a newly created part's parent was assigned before OnStart.
        // The module may not have completed OnStart yet; NodeAttachWatcher
        // preserves the event across Seed() and handles the join in Update.
        private static void OnAnyEditorPartPlaced(Part placed)
        {
            if (!HighLogic.LoadedSceneIsEditor || placed == null)
            {
                return;
            }

            WeldedPartExportWindow.MarkWeldDirty();
            var module = placed.FindModuleImplementing<ModulePartSculptor>();
            if (module != null)
            {
                // A newly placed/re-attached part may have a different roll
                // than the previous joint.  Never reuse its old side map.
                module.connectedSideMaps.Clear();
                if (placed.parent != null)
                {
                    var parentModule =
                        placed.parent.FindModuleImplementing<ModulePartSculptor>();
                    if (parentModule != null && placed.parent.attachNodes != null)
                    {
                        foreach (var node in placed.parent.attachNodes)
                        {
                            if (node != null && node.attachedPart == placed)
                            {
                                parentModule.connectedSideMaps.Remove(node);
                            }
                        }
                    }
                }
                module.nodeAttachWatcher.Placed(placed.parent);
                ScaleDebug.Info(placed, "face match", "editor placement queued");
            }
        }

        // Called once on editor part startup, and retried in Update only if
        // KSP has not initialized these events yet. Multiple parts share one
        // registered callback; nobody subscribes per-part.
        private static void EnsureEditorListener()
        {
            if (editorModules.Count == 0 || !HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            if (!editorShipListenerRegistered && GameEvents.onEditorShipModified != null)
            {
                GameEvents.onEditorShipModified.Add(editorShipModifiedListener.OnShipModified);
                editorShipListenerRegistered = true;
            }
            if (!editorPlacedListenerRegistered && GameEvents.onEditorPartPlaced != null)
            {
                GameEvents.onEditorPartPlaced.Add(editorShipModifiedListener.OnPartPlaced);
                editorPlacedListenerRegistered = true;
            }
        }

        private void RegisterEditorListener()
        {
            editorModules.Add(this);
            if (hasDynamicResourceProvider || Settings.CheckAllResourcesPeriodically)
            {
                dynamicEditorModules.Add(this);
            }

            EnsureEditorListener();
        }

        // Tank switchers / other modules may send this part-local event when
        // their RESOURCE nodes change. Our own writes also send the event;
        // ignore those to avoid a write / refresh feedback loop.
        [KSPEvent(guiActive = false, guiActiveEditor = false, active = true)]
        public void OnPartResourceChanged(BaseEventDetails details)
        {
            if (!writingResources && initialized)
            {
                resourceCheckPending = true;
            }
        }

        private static bool Valid(double n)
        {
            return n > 0d && !double.IsNaN(n) && !double.IsInfinity(n);
        }

        // A stock robotic chain can contain unscaled intermediate servos.
        // Their moving nodes are still relevant when a preceding servo was
        // stretched, even before OnStartFinished sets initialized.
        private static bool HasStockServo(Part owner)
        {
            if (owner == null || owner.Modules == null)
            {
                return false;
            }

            foreach (var module in owner.Modules)
            {
                if (module != null)
                {
                    for (var t = module.GetType(); t != null; t = t.BaseType)
                    {
                        if (t.FullName == "Expansions.Serenity.BaseServo")
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private bool HasRequestedStretch => (Target - Vector3.one).sqrMagnitude > 1e-10f;

        // Identity flight parts must not undo stock runtime mass allocation.
        private bool UntouchedFlightPart => HighLogic.LoadedSceneIsFlight && !HasRequestedStretch &&
                !HasFaceMorph && !HasProceduralGeometry;

        private bool PassiveFlightServo => UntouchedFlightPart && HasStockServo(part) && !NeedsStockServoRecovery;

        // Weld geometry is already baked into model.mu. An identity weld
        // should not rewrite stock physics, resources, nodes or transforms
        // during flight startup. Saved stretch/morph edits still restore normally.
        private bool PassiveFlightWeld => UntouchedFlightPart && part != null &&
                part.FindModuleImplementing<Welded>() != null;

        internal bool NeedsStockServoRecovery
        {
            get
            {
                if (part == null || (stockServo == null && !HasStockServo(part)))
                {
                    return false;
                }

                if (HasRequestedStretch)
                {
                    return true;
                }
                // Restrict the extension to consecutive stock servo parents,
                // not arbitrary unscaled parts elsewhere on the vessel.
                for (var ancestor = part.parent; ancestor != null && HasStockServo(ancestor);
                    ancestor = ancestor.parent)
                {
                    var scaler = ancestor.FindModuleImplementing<ModulePartSculptor>();
                    if (scaler != null && scaler.HasRequestedStretch)
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        private bool PrepareFlightServoModel()
        {
            if (!HighLogic.LoadedSceneIsFlight || part == null ||
                IsKerbalOrFlagPart(part) || !NeedsStockServoRecovery)
            {
                return false;
            }

            var prefab = part.partInfo?.partPrefab;
            if (prefab == null || prefab == part)
            {
                return false;
            }

            var liveModel = part.transform.Find("model");
            var nativeModel = prefab.transform.Find("model");
            if (liveModel == null || nativeModel == null)
            {
                return false;
            }

            Settings.Load();
            Vector3 requested = new Vector3(Clamp(scaleX), Clamp(scaleY), Clamp(scaleZ));
            model = liveModel;
            prefabModelScale = nativeModel.localScale;
            FindTweakScale();
            // An unscaled downstream rotor needs node recovery, not a new
            // model scale. Leave its stock/TweakScale model untouched.
            if ((requested - Vector3.one).sqrMagnitude > 1e-10f)
            {
                model.localScale = Vector3.Scale(prefabModelScale, requested * BaseFactor);
            }

            ApplyStockPistonTravel(requested.y, false);
            return true;
        }

        public override void OnInitialize()
        {
            base.OnInitialize();
            // Apply saved scale before stock separates the moving body.
            PrepareFlightServoModel();
            PrepareFlightStaticGeometry();
        }

        public override void OnStartBeforePartAttachJoint(StartState state)
        {
            base.OnStartBeforePartAttachJoint(state);
            if (!HighLogic.LoadedSceneIsFlight || part == null || IsKerbalOrFlagPart(part))
            {
                return;
            }
            // OnInitialize may run before saved module data is present or
            // before stock has activated the model. Recheck before joints.
            PrepareFlightStaticGeometry();
            // Resolve the upstream servo first, then this part. An unscaled
            // probe's callback also refreshes its immediate rotor parent.
            if (part.parent != null)
            {
                var parentModule = part.parent.FindModuleImplementing<ModulePartSculptor>();
                if (parentModule != null)
                {
                    parentModule.PrepareFlightStaticGeometry();
                    parentModule.RestoreFlightServoNodesBeforeJoint();
                }
            }
            RestoreFlightServoNodesBeforeJoint();
            if (part.parent != null)
            {
                // Correct the actual child placement before KSP binds the joint,
                // not just the node metadata. Never repeat this in LateUpdate.
                AttachmentLoadFix.RestoreFlightServoChildBeforeJoint(part, part.parent);
                AttachmentLoadFix.LogFlightServoJoin(part, part.parent);
            }
        }

        internal bool FlightServoNodeReady(AttachNode node)
        {
            return node != null && NeedsStockServoRecovery && servoRestoredNodeIds.Contains(node.id);
        }

        // Non-servo children with untouched PartSculptor geometry can use their
        // current stock node pose before OnStartFinished. Do not guess at a
        // resized/morphed child's not-yet-restored attachment coordinates.
        internal bool FlightPlainChildReady => !HasStockServo(part) && !HasRequestedStretch &&
                !HasFaceMorph && !HasProceduralGeometry;

        internal bool IsStockServoPart => HasStockServo(part);

        private void RestoreFlightServoNodesBeforeJoint()
        {
            if (!PrepareFlightServoModel())
            {
                return;
            }

            if (stockServo == null)
            {
                CapturePrefabNodes(part.partInfo.partPrefab);
                InitializeStockServo();
            }
            RepairStockServoNodes(true);
        }

        // Restore static geometry before stock launch placement queries its
        // colliders. OnStartFinished remains authoritative for node, resource,
        // effect and third-party integration. Do not move the vessel here.
        private void PrepareFlightStaticGeometry()
        {
            if (!HighLogic.LoadedSceneIsFlight || part == null || initialized ||
                IsKerbalOrFlagPart(part) || HasStockServo(part) ||
                (!HasRequestedStretch && !HasFaceMorph && !HasProceduralGeometry))
            {
                return;
            }

            var prefab = part.partInfo?.partPrefab;
            if (prefab == null || prefab == part)
            {
                return;
            }

            var liveModel = part.transform.Find("model");
            var nativeModel = prefab.transform.Find("model");
            if (liveModel == null || nativeModel == null)
            {
                return;
            }

            Settings.Load();
            // Do not capture a geometry-switching module's intermediate model
            // or collider baselines. Those parts retain normal startup order.
            foreach (var other in part.Modules)
            {
                if (other == null || other == this)
                {
                    continue;
                }

                string name = other.moduleName ?? other.GetType().Name;
                if (B9FaceMorphCompatibility.IsB9(other) ||
                    name.IndexOf("TweakScale", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Robotic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Procedural", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.StartsWith("ModuleWheel", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("KSPWheel", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("ModuleDeployable", StringComparison.OrdinalIgnoreCase) ||
                    name == "ModuleAnimateGeneric" ||
                    name == "LaunchClamp")
                {
                    ScaleDebug.Info(part, "launch geometry", "early restore deferred for " + name);
                    return;
                }
            }
            model = liveModel;
            prefabModelScale = nativeModel.localScale;
            Vector3 requested = new Vector3(Clamp(scaleX), Clamp(scaleY), Clamp(scaleZ));
            if (flightStaticGeometryPrepared &&
                (!HasFaceMorph && !HasProceduralGeometry ||
                 faceMorph != null && !faceMorph.GeometryNeedsRestore(proceduralRings.Count, proceduralVertices.Count)) &&
                (model.localScale - Vector3.Scale(prefabModelScale, requested)).sqrMagnitude < 1e-10f)
            {
                return;
            }

            LogLaunchGeometryBounds("before early restore");
            // Always use the prefab scale, not a relative multiplier.
            model.localScale = Vector3.Scale(prefabModelScale, requested);
            if (HasFaceMorph || HasProceduralGeometry)
            {
                string error = "";
                double vertexVolume;
                if (EnsureFaceMorph() &&
                    faceMorph.TryEvaluateVertexVolume(proceduralRings, proceduralVertices,
                        GetMorphFace(0), GetMorphFace(1), out vertexVolume, out error) &&
                    faceMorph.SetProceduralGeometry(proceduralRings, proceduralVertices, out error))
                {
                    // Reuse the private native mesh snapshots at normal startup.
                    // No attach nodes or connected part positions are changed.
                    faceMorph.Apply(GetMorphFace(0), GetMorphFace(1), false, geometryOnly: true);
                    error = faceMorph.Error;
                }
                else if (string.IsNullOrEmpty(error))
                {
                    error = morphFailure;
                }

                flightProceduralRestorePending = !string.IsNullOrEmpty(error) || faceMorph == null ||
                    faceMorph.GeometryNeedsRestore(proceduralRings.Count, proceduralVertices.Count);
                if (flightProceduralRestorePending)
                {
                    ScaleDebug.RestoreWarning("[launch geometry] early restore failed on " + part.name + ": " + error);
                }
                else
                {
                    ScaleDebug.Info(part, "launch geometry", "early restore complete; rings=" + proceduralRings.Count +
                        "; vertices=" + proceduralVertices.Count);
                }
            }
            flightStaticGeometryPrepared = !flightProceduralRestorePending;
            // Do not mark a failed preparation complete.
            Physics.SyncTransforms();
            LogLaunchGeometryBounds("after early restore");
        }

        // Read-only launch diagnostics. Bounds are expressed relative to the
        // part origin, so a floating-origin shift cannot look like a huge mesh.
        private void LogLaunchGeometryBounds(string phase)
        {
            if (!ScaleDebug.Enabled || !HighLogic.LoadedSceneIsFlight || part == null ||
                (!HasRequestedStretch && !HasFaceMorph && !HasProceduralGeometry))
            {
                return;
            }
            // Avoid asking stock to enumerate/cache its collider list during early loading.
            ScaleDebug.Info(part, "launch geometry", "phase=" + phase +
                "; scale=" + ScaleDebug.Format(model != null ? model.localScale : Vector3.one) +
                "; altitude=" + (part.vessel != null ? ScaleDebug.Format(part.vessel.altitude) : "no vessel") +
                "; rings=" + proceduralRings.Count + "; vertices=" + proceduralVertices.Count +
                "; fallback=" + Settings.GenerateVertexCollisionFallback +
                "; pending=" + flightProceduralRestorePending +
                "; error=" + (faceMorph != null ? faceMorph.Error : morphFailure));
            foreach (var c in part.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || c.GetComponentInParent<Part>() != part)
                {
                    continue;
                }

                var b = c.bounds;
                ScaleDebug.Info(part, "launch geometry", "phase=" + phase +
                    "; collider=" + c.name + "; type=" + c.GetType().Name +
                    "; centerRelative=" + ScaleDebug.Format(b.center - part.transform.position) +
                    "; size=" + ScaleDebug.Format(b.size) + "; active=" + c.gameObject.activeInHierarchy +
                    "; enabled=" + c.enabled + "; trigger=" + c.isTrigger);
            }
        }

        private void CapturePrefabNodes(Part prefab)
        {
            prefabNodePos.Clear();
            prefabNodeOrigPos.Clear();
            prefabNodeOrientation.Clear();
            prefabNodeSize.Clear();
            foreach (var n in prefab.attachNodes)
            {
                if (n == null || string.IsNullOrEmpty(n.id) || prefabNodePos.ContainsKey(n.id))
                {
                    continue;
                }

                prefabNodePos[n.id] = n.position;
                prefabNodeOrigPos[n.id] = n.originalPosition;
                prefabNodeOrientation[n.id] = n.orientation;
                prefabNodeSize[n.id] = n.size;
            }
            hasSrfNode = prefab.srfAttachNode != null && part.srfAttachNode != null;
            if (hasSrfNode)
            {
                prefabSrfPos = prefab.srfAttachNode.originalPosition;
                prefabSrfOrientation = prefab.srfAttachNode.orientation;
                prefabSrfSize = prefab.srfAttachNode.size;
            }
        }

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            if (SkipKerbalOrFlagStartup())
            {
                return;
            }

            model = part.transform.Find("model");
            var prefab = part.partInfo?.partPrefab;
            if (model == null || prefab == null)
            {
                ScaleDebug.RestoreWarning("No 'model' transform or prefab on " + part.name + "; disabling.");
                HideFields();
                return;
            }

            var prefabModel = prefab.transform.Find("model");
            prefabModelScale = prefabModel != null ? prefabModel.localScale : Vector3.one;

            CapturePrefabNodes(prefab);
            if (PassiveFlightWeld)
            {
                Settings.Load();
                ScaleDebug.Info(part, "weld-flight", "passive startup: baked geometry retained");
                return;
            }
            if (PassiveFlightServo)
            {
                return;
            }

            Settings.Load();
            ScalePresetRegistry.EnsureLoaded();
            if (ScaleDebug.Enabled)
            {
                ScaleDebug.Info(part, "load", "axes=" + ScaleDebug.Format(Target) +
                    "; rings=" + proceduralRings.Count + "; vertices=" + proceduralVertices.Count +
                    "; fallback=" + Settings.GenerateVertexCollisionFallback +
                    "; saved resource baselines=" + savedResourceBases.Count +
                    "; saved exponent baselines=" + savedExponentBaselines.Count +
                    "; last resource volume=" + ScaleDebug.Format(lastAppliedResourceVolume));
            }

            if (!globalInit)
            {
                globalInit = true;
                ScaleChildrenGlobal = Settings.ScaleChildrenDefault;
                MatchNodeSizesGlobal = Settings.MatchNodeSizesDefault;
                MatchAttachedFacesGlobal = Settings.MatchAttachedFacesDefault;
                CopyAttachedMorphStepsGlobal = Settings.CopyAttachedMorphStepsDefault;
            }
            scaleChildren = ScaleChildrenGlobal;
            matchNodeSizes = MatchNodeSizesGlobal;
            matchAttachedFaces = MatchAttachedFacesGlobal;
            copyAttachedMorphSteps = CopyAttachedMorphStepsGlobal;
            if (!hasSavedLockAxes)
            {
                lockAxes = Settings.LockProportionsDefault;
            }

            DetectWheelProportions();
            if (!hasSavedLockMorphXZ)
            {
                lockMorphXZ = Settings.LockMorphXZDefault;
            }
            // Saved craft are seeded as already joined. OnEditorPartPlaced
            // is the separate authority for newly placed parts, even if KSP
            // connected them before OnStart; Seed preserves that notification.
            nodeAttachWatcher.Seed(part.parent);
            foreach (string f in new[] { "scaleX", "scaleY", "scaleZ" })
            {
                UI_FloatEdit c = Fields[f].uiControlEditor as UI_FloatEdit;
                if (c == null)
                {
                    continue;
                }

                c.minValue = Settings.MinScale;
                c.maxValue = Settings.MaxScale;
                c.incrementLarge = Settings.IncrementLarge;
                c.incrementSmall = Settings.IncrementSmall;
                c.incrementSlide = Settings.IncrementSlide;
            }
            scaleX = Clamp(scaleX);
            scaleY = Clamp(scaleY);
            scaleZ = Clamp(scaleZ);
            RestorePresetDisplay();
            lastX = scaleX;
            lastY = scaleY;
            lastZ = scaleZ;
            lastLoggedLockAxes = lockAxes;

            prefabResourceCapacity.Clear();
            liveResourceScale.Clear();
            resourcesInitialized = false;
            resourceCheckPending = true;
            resourceDisplayDirty = false;
            hasDynamicResourceProvider = false;
            foreach (var resource in prefab.Resources)
            {
                if (resource != null && Valid(resource.maxAmount) &&
                    !string.IsNullOrEmpty(resource.resourceName))
                {
                    prefabResourceCapacity[resource.resourceName] = resource.maxAmount;
                }
            }
            foreach (var module in part.Modules)
            {
                if (module == this)
                {
                    continue;
                }

                string typeName = module.GetType().Name;
                if (typeName.IndexOf("Switch", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    typeName.IndexOf("FuelTank", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    typeName.IndexOf("TankManager", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    hasDynamicResourceProvider = true;
                }
            }
            // B9 is optional: locate ModuleB9PartSwitch by its PartModule name
            // and use KSP's modifier interfaces. No B9 binary reference.
            b9Support = B9PartSwitchSupport.Create(part, b9BaseVolumes,
                b9ParentVolumes, StretchVolumeFactor);
            b9Signature = b9Support?.Signature;
            if (b9Support != null)
            {
                ScaleDebug.Info(part, "B9", "detected B9PartSwitch; selected=" +
                    b9Support.SelectedSubtypes + "; saved resource variants=" +
                    b9ResourceBaselines.Count + "; saved node variants=" +
                    b9NodeBaselines.Count);
            }

            b9SubtypeChangePending = false;
            fuelSwitchSupport = FuelSwitchSupport.Create(part);
            fuelSwitchSignature = fuelSwitchSupport?.Signature;
            fuelSwitchChangePending = false;
            fuelSwitchResourceRebasePending = false;
            if (fuelSwitchSupport != null)
            {
                ScaleDebug.Info(part, "fuel switch", "detected " + fuelSwitchSupport.Description +
                    "; saved variant capacities=" + fuelSwitchResourceBases.Count);
            }
            // Stagger compatibility passes for many tanks in the same craft.
            nextResourceCheckTime = Time.realtimeSinceStartup +
                Settings.ResourceFallbackSeconds + (part.GetInstanceID() & 31) * 0.05f;
            nextGeometryCheckFrame = Time.frameCount + 12 + (part.GetInstanceID() & 7);
            restrictedReason = FindRestriction();

            FindTweakScale();
            // OnInitialize may not run for all flight construction paths.
            PrepareFlightServoModel();
            PrepareFlightStaticGeometry();
            mftVolumeSupport = MFTVolumeSupport.Create(part, mftNativeVolumes,
                StretchVolumeFactor * Math.Pow(BaseFactor, 3d));
            nextMFTVolumeCheck = Time.realtimeSinceStartup + 1f;

            if (HighLogic.LoadedSceneIsEditor)
            {
                Fields["scaleX"].uiControlEditor.onFieldChanged = OnAxisChanged;
                Fields["scaleY"].uiControlEditor.onFieldChanged = OnAxisChanged;
                Fields["scaleZ"].uiControlEditor.onFieldChanged = OnAxisChanged;
                Fields["scaleX"].uiControlEditor.onSymmetryFieldChanged = OnSymAxisChanged;
                Fields["scaleY"].uiControlEditor.onSymmetryFieldChanged = OnSymAxisChanged;
                Fields["scaleZ"].uiControlEditor.onSymmetryFieldChanged = OnSymAxisChanged;
                Fields["scaleChildren"].OnValueModified += OnScaleChildrenModified;
                Fields["matchNodeSizes"].OnValueModified += OnMatchNodeSizesModified;
                Fields["matchAttachedFaces"].OnValueModified += OnMatchAttachedFacesModified;
                Fields["copyAttachedMorphSteps"].OnValueModified += OnCopyAttachedMorphStepsModified;
                // Install choices before the user-change callback, so loading
                // a preset label cannot execute a scaling command.
                RefreshPresetOptions();
                Fields["scalePreset"].uiControlEditor.onFieldChanged = OnPresetChanged;
                Fields["numericTiltFace"].uiControlEditor.onFieldChanged = OnNumericTiltFaceChanged;
                Fields["numericTiltXDegrees"].uiControlEditor.onFieldChanged = OnNumericTiltInputChanged;
                Fields["numericTiltZDegrees"].uiControlEditor.onFieldChanged = OnNumericTiltInputChanged;
                RegisterEditorListener();
                if (!string.IsNullOrEmpty(restrictedReason))
                {
                    HideRestrictedControls();
                }

                if (PartSculptorWhiteBlacklist.Locked(part, "lockGeometryTransforms"))
                {
                    foreach (string key in new[] { "ToggleFaceMorphGizmo", "ResetFaceMorph", "ApplyNumericFaceTilt", "MatchFaceToParentNow" })
                    {
                        if (Events[key] != null)
                        {
                            Events[key].guiActiveEditor = false;
                        }
                    }

                    foreach (string key in new[] { "numericTiltFace", "numericTiltXDegrees", "numericTiltZDegrees" })
                    {
                        if (Fields[key] != null)
                        {
                            Fields[key].guiActiveEditor = false;
                        }
                    }
                }
                if ((PartSculptorWhiteBlacklist.Locked(part, "lockWelding") || WeldRules.ExcludedModule(part) != null) && Events["WeldParts"] != null)
                {
                    Events["WeldParts"].guiActiveEditor = false;
                }

                if (PartSculptorWhiteBlacklist.Locked(part, "lockPart"))
                {
                    HideFields();
                }
            }

        }

        // Runs after every module's OnStart (incl. TweakScale), so our scale wins.
        public override void OnStartFinished(StartState state)
        {
            base.OnStartFinished(state);
            if (SkipKerbalOrFlagStartup())
            {
                return;
            }

            if (model == null || prefabNodePos == null)
            {
                return;
            }

            if (PassiveFlightWeld)
            {
                return;
            }

            if (PassiveFlightServo)
            {
                // Keep stock servo transforms, nodes, resources and runtime fields intact.
                InitializeStockServo();
                geometryInitializedFrame = Time.frameCount;
                Log.Info("PartSculptor [piston-passive] " + part.name + "; stock flight initialization retained");
                return;
            }
            DetectWheelProportions();
            lastBase = BaseFactor;
            // Bind AFTER all stock/third-party modules have completed OnStart.
            // The current runtime values provide the native baselines; prefab
            // values help distinguish previously saved scaling on craft reload.
            exponentScaler = new PartExponentScaler(part, this,
                (float)Math.Pow(StretchVolumeFactor, 1d / 3d), BaseFactor);
            if (exponentScaler.HasCrewRule)
            {
                crewCapacityScaling = new CrewCapacityScaling(part, exponentScaler.CrewExponent);
            }

            ScaleDebug.Info(part, "startup", "axes=" + ScaleDebug.Format(Target) +
                "; prefab mass=" + ScaleDebug.Format(NativeDryMass(part.mass)) +
                "; prefab dry cost=" + ScaleDebug.Format(BaseDryCost(0f)) +
                "; TweakScale factor=" + ScaleDebug.Format(BaseFactor) +
                "; dynamic resources=" + hasDynamicResourceProvider +
                "; mass exponent=" + ScaleDebug.Format(exponentScaler.MassExponent) +
                "; cost exponent=" + ScaleDebug.Format(exponentScaler.CostExponent));
            // B9 may already have applied a subtype's attach-node offsets in
            // OnStart. Preserve those as the geometry baselines, not the
            // unrelated part-prefab nodes, whenever they differ.
            if (b9Support != null)
            {
                RefreshB9NodeBaselines(true);
            }

            InitializeStockServo();
            InitializeNodeHistory();
            // Capture stock and optional Waterfall effect trees after every
            // PartModule has initialized. Effects under the model are scaled
            // automatically; off-model effect roots get absolute-scale wrappers.
            visualEffects = new EngineEffectScaling(part, model);
            var prefab = part.partInfo?.partPrefab;
            dockingPorts = DockingPortScaling.Create(part, prefab);
            // Initial application never moves neighbours: the craft file / save /
            // clone already holds the correct part positions.
            // Loaded crafts retain their saved dimensions, even if new limits
            // or restrictions have been enabled since they were saved.
            // Prepare saved face/vertex topology before the ordinary Apply.
            // Apply then restores scaled geometry and native attachment nodes,
            // computes the final collision volume and updates resources once.
            // Even a copied part whose saved morph is at identity can inherit
            // the SOURCE part's mutable private meshes (the source may merely
            // have opened Morph without changing its dimensions). Give that
            // copied part its own FaceMorphSupport so future source edits cannot
            // leak into its geometry or collision mesh.
            bool inheritedMorphMeshes = FaceMorphSupport.ContainsMorphMeshes(part);
            if (HighLogic.LoadedSceneIsFlight && (HasFaceMorph || HasProceduralGeometry))
            {
                RestoreFlightProceduralState("post-start preflight");
            }
            else if (HasFaceMorph || HasProceduralGeometry || inheritedMorphMeshes)
            {
                if (EnsureFaceMorph())
                {
                    string proceduralError;
                    double initialVertexVolume;
                    if (!faceMorph.TryEvaluateVertexVolume(proceduralRings, proceduralVertices,
                            GetMorphFace(0), GetMorphFace(1), out initialVertexVolume, out proceduralError) ||
                        !faceMorph.SetProceduralGeometry(proceduralRings, proceduralVertices, out proceduralError))
                    {
                        Log.Warning("Cannot restore procedural geometry on " + part.name + ": " + proceduralError);
                        // Retain the saved edit parameters for diagnosis, but
                        // do not apply their volume if the collider cannot be restored.
                        proceduralVertexVolumeFactor = 1d;
                        if (!faceMorph.SetProceduralGeometry(proceduralRings,
                            new List<ProceduralVertex>(), out proceduralError))
                        {
                            Log.Warning("Cannot restore procedural rings: " + proceduralError);
                        }
                    }
                }
                else
                {
                    proceduralVertexVolumeFactor = 1d;
                    Log.Warning("Cannot restore face/procedural geometry on " +
                        part.name + ": " + morphFailure);
                }
            }
            Apply(false, false, false, NodeApplyReason.Load);
            ApplyStockPistonTravel(Target.y, true);
            if (HighLogic.LoadedSceneIsFlight && (HasRequestedStretch || HasFaceMorph || HasProceduralGeometry))
            {
                Physics.SyncTransforms();
                if (HasFaceMorph || HasProceduralGeometry)
                {
                    flightProceduralRestorePending |= faceMorph == null ||
                        faceMorph.GeometryNeedsRestore(proceduralRings.Count, proceduralVertices.Count);
                    if (flightProceduralRestorePending)
                    {
                        ScaleDebug.RestoreWarning("[launch geometry] post-start incomplete on " + part.name +
                            "; rings=" + proceduralRings.Count + "; vertices=" + proceduralVertices.Count +
                            "; error=" + (faceMorph == null ? morphFailure : faceMorph.Error));
                    }
                }
                LogLaunchGeometryBounds("post-start");
            }
            nodeHistory.RecordFinal(part);
            geometryInitializedFrame = Time.frameCount;
            FaceMorphSupport.ReleaseDetachedMorphMeshes(part, copiedMorphMeshInstances);
            lastAcceptedScale = Target;
            initialized = true;
            if (HighLogic.LoadedSceneIsFlight && part.parent != null)
            {
                AttachmentLoadFix.LogFlightServoJoin(part, part.parent, "post-start");
            }

            if (HighLogic.LoadedSceneIsEditor && NeedsStockServoRecovery)
            {
                RepairStockServoNodes();
            }

            UpdateCalculatedValues();
            ApplyPAWControlsVisibility();
            // A craft launched from the editor can already contain the correct
            // expanded PartResource.maxAmount, so ApplyResourceScaling sees no
            // change. The flight PAW may nevertheless cache the prefab upper
            // limit. Queue one refresh for every stretched resource-bearing
            // part even when no capacity write was needed during startup.
            if (HighLogic.LoadedSceneIsFlight && part.Resources != null &&
                Math.Abs(StretchVolumeFactor - 1d) > 1e-6d)
            {
                foreach (var resource in part.Resources)
                {
                    if (resource == null)
                    {
                        continue;
                    }

                    resourceDisplayDirty = true;
                    break;
                }
            }
            // KSP may reconstruct craft stack joins from prefab node positions
            // before this module restores scaled attachment nodes. Once the
            // complete editor craft is initialized, align each stack join once.
            if ((HasStretchedGeometry || HasFaceMorph || NeedsStockServoRecovery) && HighLogic.LoadedSceneIsEditor)
            {
                AttachmentLoadFix.Schedule();
            }
        }

        // Keep the requested ring and vertex lists intact. If startup collision
        // validation fails, leave a visible error and retry the complete shape.
        // Never overwrite a saved craft with an empty vertex list.
        private bool RestoreFlightProceduralState(string phase)
        {
            string error = "";
            double volume;
            bool restored = EnsureFaceMorph() &&
                faceMorph.TryEvaluateVertexVolume(proceduralRings, proceduralVertices,
                    GetMorphFace(0), GetMorphFace(1), out volume, out error) &&
                faceMorph.SetProceduralGeometry(proceduralRings, proceduralVertices, out error);
            flightProceduralRestorePending = !restored;
            if (!restored)
            {
                ScaleDebug.RestoreWarning("[launch geometry] " + phase + " failed on " + part.name +
                    "; rings=" + proceduralRings.Count + "; vertices=" + proceduralVertices.Count +
                    "; fallback=" + Settings.GenerateVertexCollisionFallback + "; error=" +
                    (string.IsNullOrEmpty(error) ? morphFailure : error));
            }
            else
            {
                ScaleDebug.Info(part, "launch geometry", phase + " complete; rings=" + proceduralRings.Count +
                    "; vertices=" + proceduralVertices.Count);
            }

            return restored;
        }

        private void RetryFlightProceduralState()
        {
            if ((!HasFaceMorph && !HasProceduralGeometry) || flightGeometryRetries >= MaxFlightGeometryRetries ||
                (!flightProceduralRestorePending && faceMorph != null &&
                 !faceMorph.GeometryNeedsRestore(proceduralRings.Count, proceduralVertices.Count)))
            {
                return;
            }

            ++flightGeometryRetries;
            if (RestoreFlightProceduralState("retry " + flightGeometryRetries))
            {
                Apply(false, false, false, NodeApplyReason.Load);
                Physics.SyncTransforms();
                flightProceduralRestorePending = faceMorph.GeometryNeedsRestore(proceduralRings.Count, proceduralVertices.Count);
            }
            if (flightProceduralRestorePending && flightGeometryRetries == MaxFlightGeometryRetries)
            {
                ScaleDebug.RestoreWarning("[launch geometry] retries exhausted on " + part.name +
                    "; saved geometry retained; error=" + (faceMorph == null ? morphFailure : faceMorph.Error));
            }

            LogLaunchGeometryBounds("retry " + flightGeometryRetries);
        }

        private void HideFields()
        {
            foreach (var f in Fields)
            {
                f.guiActiveEditor = false;
            }

            if (Fields["displayPartVolume"] != null)
            {
                Fields["displayPartVolume"].guiActive = false;
            }

            foreach (var e in Events)
            {
                e.guiActiveEditor = false;
            }
        }

        // A restriction blocks NEW editor resizes; it never silently alters
        // already-stretched crafts during loading or flight.
        private string FindRestriction()
        {
            if (part == null || part.Modules == null)
            {
                return null;
            }

            foreach (var module in part.Modules)
            {
                if (module == null || module == this)
                {
                    continue;
                }

                string name = module.moduleName ?? module.GetType().Name;
                if (Settings.RestrictWheels &&
                    (name.StartsWith("ModuleWheel", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("KSPWheel", StringComparison.OrdinalIgnoreCase)))
                {
                    return "Wheel module: " + name;
                }

                if (Settings.RestrictDockingPorts &&
                    name.IndexOf("DockingNode", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return "Docking port: " + name;
                }

                if (Settings.RestrictAnimatedParts &&
                    (name.StartsWith("ModuleAnimate", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("ModuleAnimation", StringComparison.OrdinalIgnoreCase) ||
                     name.StartsWith("ModuleDeployable", StringComparison.OrdinalIgnoreCase)))
                {
                    return "Animation: " + name;
                }
            }
            return PartSculptorWhiteBlacklist.Locked(part, "lockScaling") ? "PartSculptor config: scaling locked" : null;
        }

        private void HideRestrictedControls()
        {
            if (Events["ToggleScalingGizmo"] != null)
            {
                Events["ToggleScalingGizmo"].guiActiveEditor = false;
            }

            foreach (string name in new[] { "scaleX", "scaleY", "scaleZ", "lockAxes", "scalePreset" })
            {
                Fields[name].guiActiveEditor = false;
            }

            foreach (string name in new[] { "ShowPresets", "RepeatPreset", "ResetScale", "SwapXZ" })
            {
                var action = Events[name];
                if (action != null)
                {
                    action.guiActiveEditor = false;
                }
            }
            Log.Warning("Editing disabled on " + part.name + ": " + restrictedReason);
        }

        private static float Clamp(float v)
        {
            return float.IsNaN(v) || v <= 0f ? 1f : Mathf.Clamp(v, Settings.MinScale, Settings.MaxScale);
        }

        // ------------------------------------------------------------------ UI

        private void OnAxisChanged(BaseField field, object oldValue)
        {
            float uiValue = (float)field.GetValue(this);
            ScaleDebug.Info(part, "ui", "axis edit " + field.name +
                " requested=" + ScaleDebug.Format(uiValue) +
                "; old=" + ScaleDebug.Format(oldValue) +
                "; lock proportions=" + ProportionsLocked + "; lock X/Z=" + lockMorphXZ);
            Vector3 before = new Vector3(lastX, lastY, lastZ);
            bool linkedXZ = !ProportionsLocked && lockMorphXZ &&
                (field.name == "scaleX" || field.name == "scaleZ");
            if (WheelProportionsRequired)
            {
                int axis = field.name == "scaleX" ? 0 : field.name == "scaleY" ? 1 : 2;
                var target = ScaleMath.GizmoAxes(before.x, before.y, before.z,
                    axis, uiValue, true, Settings.MinScale, Settings.MaxScale);
                scaleX = (float)target.X;
                scaleY = (float)target.Y;
                scaleZ = (float)target.Z;
            }
            else if (lockAxes)
            {
                float oldV, newV;
                switch (field.name)
                {
                    case "scaleX":
                        oldV = lastX;
                        newV = scaleX;
                        break;
                    case "scaleY":
                        oldV = lastY;
                        newV = scaleY;
                        break;
                    default:
                        oldV = lastZ;
                        newV = scaleZ;
                        break;
                }
                if (oldV > 0f && !Mathf.Approximately(oldV, newV))
                {
                    float k = newV / oldV;
                    // Don't let the other axes leave the allowed range.
                    float maxOther = Mathf.Max(field.name == "scaleX" ? 0f : lastX,
                                               field.name == "scaleY" ? 0f : lastY,
                                               field.name == "scaleZ" ? 0f : lastZ);
                    float minOther = Mathf.Min(field.name == "scaleX" ? Settings.MaxScale : lastX,
                                               field.name == "scaleY" ? Settings.MaxScale : lastY,
                                               field.name == "scaleZ" ? Settings.MaxScale : lastZ);
                    k = Mathf.Clamp(k, Settings.MinScale / minOther, Settings.MaxScale / maxOther);
                    scaleX = Clamp(lastX * k);
                    scaleY = Clamp(lastY * k);
                    scaleZ = Clamp(lastZ * k);
                }
            }
            else if (linkedXZ)
            {
                var target = ScaleMath.GizmoXZAxes(before.x, before.y, before.z,
                    field.name == "scaleX" ? 0 : 2, uiValue, Settings.MinScale, Settings.MaxScale);
                scaleX = (float)target.X;
                scaleY = before.y;
                scaleZ = (float)target.Z;
            }
            lastX = scaleX;
            lastY = scaleY;
            lastZ = scaleZ;
            bool altered = !Mathf.Approximately((float)field.GetValue(this), uiValue);
            CommitChange(before, altered || linkedXZ ? null : field.name, linkedXZ);
        }

        private void OnSymAxisChanged(BaseField field, object oldValue)
        {
            if (PartSculptorWhiteBlacklist.Locked(part, "lockScaling"))
            {
                scaleX = lastX;
                scaleY = lastY;
                scaleZ = lastZ;
                return;
            }
            ScaleDebug.Change(part, "symmetry", field.name, oldValue,
                field.GetValue(this), "symmetry counterpart");
            // Values are pushed explicitly by the originating part; geometry is
            // applied in Update().
            lastX = scaleX;
            lastY = scaleY;
            lastZ = scaleZ;
        }

        // KSP's float-edit PAW widget never re-reads its field, so after changing values
        // from code we have to redraw it ourselves (UpdateDisplay is private).
        private static MethodInfo updateDisplay;
        private static bool updateDisplayLooked;

        private void RefreshDisplays(string skip = null)
        {
            if (!HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            if (!updateDisplayLooked)
            {
                updateDisplayLooked = true;
                updateDisplay = typeof(UIPartActionFloatEdit).GetMethod("UpdateDisplay",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            }
            bool ok = updateDisplay != null;
            if (ok)
            {
                try
                {
                    if (skip != "scaleX")
                    {
                        RefreshField("scaleX", scaleX);
                    }

                    if (skip != "scaleY")
                    {
                        RefreshField("scaleY", scaleY);
                    }

                    if (skip != "scaleZ")
                    {
                        RefreshField("scaleZ", scaleZ);
                    }
                }
                catch (System.Exception e)
                {
                    Log.Warning("PAW refresh failed, rebuilding window: " + e.Message);
                    ok = false;
                }
            }
            if (!ok && part.PartActionWindow != null)
            {
                MonoUtilities.RefreshPartContextWindow(part);
            }
        }

        private void RefreshField(string name, float value)
        {
            var c = Fields[name].uiControlEditor;
            var item = c != null ? c.partActionItem as UIPartActionFloatEdit : null;
            if (item != null && item.gameObject.activeInHierarchy)
            {
                updateDisplay.Invoke(item, new object[] { value, null });
            }
        }

        // A user-driven change: update this part and its symmetry counterparts, and
        // if "Scale children" is on, stretch every descendant by the same ratio.
        private void CommitChange(Vector3 before, string skipLocal, bool linkedXZ = false)
        {
            ScaleDebug.Change(part, "axes", "requested", before, Target,
                "proportions locked=" + ProportionsLocked + "; children=" + scaleChildren);
            if (!ValidateScaleChange(before, skipLocal, linkedXZ))
            {
                ScaleDebug.Info(part, "axes", "edit rejected; reason=" + limitWarning);
                RefreshDisplays();
                UpdateCalculatedValues();
                return;
            }
            ScaleDebug.Change(part, "axes", "accepted", before, Target,
                string.IsNullOrEmpty(limitWarning) ? "unclamped" : limitWarning);
            // Every direct scale change (PAW edit, gizmo, node matcher, etc.)
            // invalidates the displayed absolute preset. Applying a named
            // absolute preset or Reset scale overrides this AFTER CommitChange.
            if ((Target - before).sqrMagnitude > 1e-10f)
            {
                SetPresetDisplay("Custom");
            }

            Vector3 ratio = new Vector3(Div(scaleX, before.x), Div(scaleY, before.y), Div(scaleZ, before.z));
            // If the requested field was clamped by a safety limit, refresh
            // that float-edit widget instead of leaving its input text stale.
            PushToSymmetry(string.IsNullOrEmpty(limitWarning) ? skipLocal : null);

            List<ModulePartSculptor> roots = new List<ModulePartSculptor> { this };
            foreach (var p in part.symmetryCounterparts)
            {
                var m = p?.FindModuleImplementing<ModulePartSculptor>();
                if (m != null && m.initialized && m.model != null && !PartSculptorWhiteBlacklist.Locked(m.part, "lockScaling"))
                {
                    roots.Add(m);
                }
            }
            foreach (var m in roots)
            {
                m.Apply(true, true, false);
            }

            if (scaleChildren && (ratio - Vector3.one).sqrMagnitude >= 1e-12f)
            {
                foreach (var m in roots)
                {
                    ScaleDescendants(m.part, m.part.transform, ratio);
                }
            }

            // One notification per user action, even when dozens of descendants
            // and symmetry counterparts are updated.
            FireEditorShipModified();
        }

        // The whole subtree is stretched by 'ratio' measured along the axes of 'frame'
        // (the part the user edited). Each child gets that stretch expressed along its
        // own axes, so rotated children are handled too. Parents are applied before
        // their children, so every part re-seats itself on an already-final parent.
        private static void ScaleDescendants(Part p, Transform frame, Vector3 ratio)
        {
            foreach (var child in p.children)
            {
                if (child == null)
                {
                    continue;
                }

                var m = child.FindModuleImplementing<ModulePartSculptor>();
                if (m == null || !m.initialized || m.model == null ||
                    !string.IsNullOrEmpty(m.restrictedReason))
                {
                    continue; // stop at unscalable parts
                }
                // If a safety limit clipped the child's requested scale,
                // stop at that child rather than stretching its descendants
                // by a larger factor than their immediate parent received.
                if (m.ScaleBy(frame, ratio))
                {
                    ScaleDescendants(child, frame, ratio);
                }
            }
        }

        private bool ScaleBy(Transform frame, Vector3 ratio)
        {
            var t = part.transform;
            var before = Target;
            Vector3 factors = new Vector3(AxisFactor(frame, t.right, ratio),
                AxisFactor(frame, t.up, ratio), AxisFactor(frame, t.forward, ratio));
            if (WheelProportionsRequired)
            {
                // A nonuniform parent edit must not distort a wheel or propagate
                // through an unscaled wheel to its descendants.
                if (!ScaleMath.SameScaleFactor(factors.x, factors.y, factors.z))
                {
                    return false;
                }

                var uniform = ScaleMath.GizmoAxes(before.x, before.y, before.z,
                    0, before.x * factors.x, true, Settings.MinScale, Settings.MaxScale);
                scaleX = (float)uniform.X;
                scaleY = (float)uniform.Y;
                scaleZ = (float)uniform.Z;
            }
            else
            {
                scaleX = Clamp(scaleX * AxisFactor(frame, t.right, ratio));
                scaleY = Clamp(scaleY * AxisFactor(frame, t.up, ratio));
                scaleZ = Clamp(scaleZ * AxisFactor(frame, t.forward, ratio));
            }
            var requested = Target;
            if (!ValidateScaleChange(before, null))
            {
                RefreshDisplays();
                return false;
            }
            bool fullyApplied = (Target - requested).sqrMagnitude < 1e-10f &&
                (!WheelProportionsRequired ||
                 (Target - Vector3.Scale(before, factors)).sqrMagnitude < 1e-8f);
            lastX = scaleX;
            lastY = scaleY;
            lastZ = scaleZ;
            if ((Target - before).sqrMagnitude > 1e-10f)
            {
                SetPresetDisplay("Custom");
            }

            Apply(true, true, false);
            RefreshDisplays();
            return fullyApplied;
        }

        private static float AxisFactor(Transform frame, Vector3 worldAxis, Vector3 ratio)
        {
            var d = frame.InverseTransformDirection(worldAxis);
            return Vector3.Scale(d, ratio).magnitude;
        }

        private void PushToSymmetry(string skipLocal = null)
        {
            foreach (var p in part.symmetryCounterparts)
            {
                if (p == null)
                {
                    continue;
                }

                var m = p.FindModuleImplementing<ModulePartSculptor>();
                if (m == null || PartSculptorWhiteBlacklist.Locked(m.part, "lockScaling"))
                {
                    continue;
                }

                m.scaleX = scaleX;
                m.scaleY = scaleY;
                m.scaleZ = scaleZ;
                m.lastX = scaleX;
                m.lastY = scaleY;
                m.lastZ = scaleZ;
                m.RefreshDisplays();
            }
            RefreshDisplays(skipLocal);
        }

        private static void FireEditorShipModified()
        {
            if (!HighLogic.LoadedSceneIsEditor || EditorLogic.fetch == null ||
                EditorLogic.fetch.ship == null)
            {
                return;
            }

            if (!shipNotificationPending)
            {
                shipNotificationQueuedFrame = Time.frameCount;
            }

            shipNotificationPending = true;
        }

        // Called by each live module, but only the FIRST caller drains the
        // global pending notification. Other listeners are suppressed during
        // that send, preventing a refresh cascade across a large craft.
        public void LateUpdate()
        {
            if (ignoredKerbalOrFlag)
            {
                return;
            }
            // Stock can rewrite moving nodes later in the frame, after a
            // scale edit. Resolve from the actual posed model after Update,
            // even after the initial reload-recovery window has expired.
            if (initialized && stockServo != null && HighLogic.LoadedSceneIsEditor && NeedsStockServoRecovery)
            {
                RepairStockServoNodes();
            }
            else if (initialized && stockServo != null && HighLogic.LoadedSceneIsFlight &&
                NeedsStockServoRecovery && part.vessel != null && !part.vessel.packed)
            {
                RepairStockServoNodes();
            }

            if (HighLogic.LoadedSceneIsFlight && stockServo != null &&
                (initialized || PassiveFlightServo))
            {
                if (initialized && !PassiveFlightServo)
                {
                    CorrectPistonFlightReference();
                }

                LogPistonFlightSample();
            }
            // Bounded diagnostics only: stock may pose the servo after this
            // part's startup callback. Never move the child in live physics.
            if (initialized && HighLogic.LoadedSceneIsFlight && ScaleDebug.Enabled && part.parent != null &&
                (Time.frameCount - geometryInitializedFrame == 10 || Time.frameCount - geometryInitializedFrame == 60))
            {
                AttachmentLoadFix.LogFlightServoJoin(part, part.parent,
                    "frame+" + (Time.frameCount - geometryInitializedFrame));
            }

            if (faceMorph != null && HasProceduralGeometry)
            {
                faceMorph.SyncRingColliderStates();
            }

            if (initialized && HighLogic.LoadedSceneIsFlight && ScaleDebug.Enabled &&
                (Time.frameCount - geometryInitializedFrame == 10 || Time.frameCount - geometryInitializedFrame == 60))
            {
                LogLaunchGeometryBounds("frame+" + (Time.frameCount - geometryInitializedFrame));
            }
            // Keep shared notification dispatch independent of per-part geometry.
            UnityEngine.Profiling.Profiler.BeginSample("PartSculptor.PartVolume");
            try
            {
                RefreshPartVolumeDisplay();
            } // after Update and the live geometry edits
            finally { UnityEngine.Profiling.Profiler.EndSample(); }
            if (!shipNotificationPending || dispatchingShipNotification ||
                !HighLogic.LoadedSceneIsEditor ||
                Time.frameCount < shipNotificationQueuedFrame)
            {
                return;
            }

            shipNotificationPending = false;
            if (EditorLogic.fetch == null || EditorLogic.fetch.ship == null ||
                GameEvents.onEditorShipModified == null)
            {
                return;
            }

            try
            {
                dispatchingShipNotification = true;
                GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
            }
            finally { dispatchingShipNotification = false; }
        }

        // Rebuild PAW quick choices after a custom absolute preset is edited.
        // Relative presets are available only in the full Presets window.
        internal static void RefreshPresetOptionsAll()
        {
            foreach (var module in editorModules)
            {
                module?.RefreshPresetOptions();
            }
        }

        // Display-state only: Custom is not a preset and does not modify the
        // last-applied preset used by Repeat preset. Keep symmetry PAWs in sync.
        private void SetPresetDisplay(string name)
        {
            if (part == null)
            {
                return;
            }

            scalePreset = name;
            if (part.PartActionWindow != null)
            {
                part.PartActionWindow.displayDirty = true;
            }

            foreach (var counterpart in part.symmetryCounterparts)
            {
                var other = counterpart?.FindModuleImplementing<ModulePartSculptor>();
                if (other == null)
                {
                    continue;
                }

                other.scalePreset = name;
                if (counterpart.PartActionWindow != null)
                {
                    counterpart.PartActionWindow.displayDirty = true;
                }
            }
        }

        private void RestorePresetDisplay()
        {
            scalePreset = ScalePresetMath.ResolveDisplay(ScalePresetRegistry.AbsolutePresets(),
                presetRestorePending ? loadedPresetDisplay : scalePreset,
                scaleX, scaleY, scaleZ);
            // Legacy craft did not store the repeat command either. Recover
            // the matched absolute preset, but never infer a relative command.
            if (string.IsNullOrEmpty(lastAppliedPreset))
            {
                lastAppliedPreset = scalePreset == "Custom" ? "1x uniform" : scalePreset;
                lastAppliedRelative = false;
            }
            presetRestorePending = false;
            loadedPresetDisplay = null;
        }

        private void RefreshPresetOptions()
        {
            if (!HighLogic.LoadedSceneIsEditor || Fields == null)
            {
                return;
            }

            var f = Fields["scalePreset"];
            var choice = f != null ? f.uiControlEditor as UI_ChooseOption : null;
            if (choice == null)
            {
                return;
            }

            string[] options = ScalePresetRegistry.AbsoluteOptionNames();
            refreshingPresetOptions = true;
            try
            {
                RestorePresetDisplay();
                string display = scalePreset;
                choice.options = options;
                scalePreset = display;
                if (Array.IndexOf(options, scalePreset) < 0)
                {
                    scalePreset = "Custom";
                }
            }
            finally { refreshingPresetOptions = false; }
            if (part != null && part.PartActionWindow != null)
            {
                part.PartActionWindow.displayDirty = true;
            }
        }

        private void OnPresetChanged(BaseField field, object oldValue)
        {
            if (refreshingPresetOptions || presetRestorePending || !initialized)
            {
                return;
            }

            var selected = ScalePresetRegistry.Find(scalePreset);
            if (selected != null && !selected.Relative)
            {
                ApplyPreset(scalePreset);
            }
        }

        // Full browser (including relative presets), separate from the
        // absolute-only PAW selector.
        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Browse_presets",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void ShowPresets()
        {
            if (!initialized || !HighLogic.LoadedSceneIsEditor ||
                !string.IsNullOrEmpty(restrictedReason))
            {
                return;
            }

            ScalePresetsWindow.Toggle(this);
        }

        private string morphFailure = "";
        internal string FaceMorphFailure => morphFailure;
        internal FaceMorphSupport FaceMorph => faceMorph;
        internal bool HasFaceMorph => !FaceMorphMath.IsIdentity(GetMorphFace(0)) ||
                !FaceMorphMath.IsIdentity(GetMorphFace(1));

        // Commit a cross-section operation through the same initialization,
        // resource and symmetry paths as ordinary PartSculptor morph editing.
        // There is exactly one native editor undo checkpoint per operation.
        internal bool TrySetProceduralRings(IList<ProceduralRing> requested, out string error)
        {
            return TrySetProceduralGeometry(requested, proceduralVertices, false, out error);
        }

        internal bool TrySetProceduralVertices(IList<ProceduralVertex> requested, out string error)
        {
            return TrySetProceduralGeometry(proceduralRings, requested, true, out error);
        }

        private bool TrySetProceduralGeometry(IList<ProceduralRing> requested,
            IList<ProceduralVertex> vertices, bool editingVertices, out string error)
        {
            error = "";
            if (!CanEditBase || (editingVertices ? !CanEditVertices : !CanEditGeometry))
            {
                error = "Procedural geometry operation is locked or unavailable";
                return false;
            }
            var ordered = requested != null ? new List<ProceduralRing>(requested) :
                new List<ProceduralRing>();
            ordered.Sort((a, b) => a.Height.CompareTo(b.Height));
            List<ProceduralVertex> individual = new List<ProceduralVertex>(vertices);
            if (individual.Count > ProceduralMeshBuilder.MaxIndividualVertices)
            {
                error = "Maximum of 64 individual vertices";
                return false;
            }
            if (!ProceduralMeshBuilder.Valid(ordered))
            {
                error = "Invalid ring positions or sizes (0%-100%, minimum separation 1.5%, X/Z 0.1-4.0)";
                return false;
            }
            List<ModulePartSculptor> targets = new List<ModulePartSculptor> { this };
            if (part != null && part.symmetryCounterparts != null)
            {
                foreach (var counterpart in part.symmetryCounterparts)
                {
                    var other = counterpart?.FindModuleImplementing<ModulePartSculptor>();
                    if (other == null || !other.EnsureFaceMorph())
                    {
                        error = "Symmetry counterpart does not support procedural geometry";
                        return false;
                    }
                    targets.Add(other);
                }
            }

            foreach (var module in targets)
            {
                if (!(editingVertices ? module.CanEditVertices : module.CanEditGeometry) || !module.EnsureFaceMorph())
                {
                    error = "Procedural geometry locked or unavailable on " + module.part.name;
                    return false;
                }
                if (!module.faceMorph.CanSetProceduralGeometry(ordered, individual, out error))
                {
                    error = module.part.name + ": topology: " + error;
                    return false;
                }
                double vertexVolume;
                if (!module.faceMorph.TryEvaluateVertexVolume(ordered, individual,
                    module.GetMorphFace(0), module.GetMorphFace(1), out vertexVolume, out error))
                {
                    error = module.part.name + ": collision/volume: " + error;
                    return false;
                }
                double volume = (double)module.scaleX * module.scaleY * module.scaleZ *
                    FaceMorphMath.VolumeFactor(module.GetMorphFace(0), module.GetMorphFace(1)) *
                    ProceduralMeshBuilder.VolumeFactor(ordered) * vertexVolume;
                double ceiling = Settings.MaxVolumeMultiplier /
                    Math.Max(1e-8d, Math.Pow(module.BaseFactor, 3d));
                CareerScaleLimit career;
                if (ModulePartSculptor.TryGetCareerLimits(out career))
                {
                    ceiling = Math.Min(ceiling, career.maxVolume);
                }

                double massExponent = module.exponentScaler != null ? module.exponentScaler.MassExponent : 3d;
                if (massExponent > 0d)
                {
                    ceiling = Math.Min(ceiling, Math.Pow(Settings.MaxMassMultiplier, 3d / massExponent));
                }

                if (volume > ceiling * (1d + 1e-6d) &&
                    volume > module.StretchVolumeFactor * (1d + 1e-6d))
                {
                    error = module.part.name + ": procedural profile exceeds the configured volume or mass limit";
                    return false;
                }
            }
            EditorUndoSupport.RecordBeforeChange();
            foreach (var module in targets)
            {
                // SetProceduralGeometry can replace the old mesh topology.
                // Capture the surface contacts before that happens.
                var surfaceMotions = module.faceMorph.CaptureSurfaceAttachments();
                if (!module.faceMorph.SetProceduralGeometry(ordered, individual, out error))
                {
                    return false; // prevalidated for every target above
                }

                module.partVolumeDirty = true;
                module.proceduralRings = new List<ProceduralRing>(ordered);
                module.proceduralVertices = new List<ProceduralVertex>(individual);
                module.faceMorph.Apply(module.GetMorphFace(0), module.GetMorphFace(1), true,
                    surfaceMotions: surfaceMotions);
                module.proceduralVertexVolumeFactor = module.faceMorph.VertexVolumeFactor;
                module.nodeHistory.RecordFinal(module.part);
                module.RefreshProceduralResources();
                module.SetPresetDisplay("Custom");
                module.UpdateCalculatedValues();
            }
            FireEditorShipModified();
            return true;
        }

        // Direct geometry edits already updated the mesh and attached node
        // pose. Refresh all volume consumers without resetting geometry again.
        private void RefreshProceduralResources()
        {
            b9Support?.ApplyBaseVolumes(part, StretchVolumeFactor, HighLogic.LoadedSceneIsEditor);

            if (mftVolumeSupport != null && mftVolumeSupport.Apply(part, StretchVolumeFactor,
                Math.Pow(BaseFactor, 3d), HighLogic.LoadedSceneIsEditor))
            {
                resourceDisplayDirty = true;
            }

            ApplyResourceScaling(false);
            if (b9Support != null && b9Support.ReconcileManagedCapacities(part))
            {
                resourceDisplayDirty = true;
                if (HighLogic.LoadedSceneIsEditor && part.PartActionWindow != null)
                {
                    part.PartActionWindow.displayDirty = true;
                }
            }
            exponentScaler?.Apply(scaleX, scaleY, scaleZ);

            crewCapacityScaling?.Apply(StretchVolumeFactor);

            UpdateCalculatedValues();
        }

        internal MorphFace GetMorphFace(int face)
        {
            return face == 0 ?
                new MorphFace(morphBottomX, morphBottomZ, morphBottomTiltX,
                    morphBottomTiltZ, morphBottomOffsetX, morphBottomOffsetZ) :
                new MorphFace(morphTopX, morphTopZ, morphTopTiltX,
                    morphTopTiltZ, morphTopOffsetX, morphTopOffsetZ);
        }

        // In local part coordinates: total normal deviation and its signed
        // X/Z inclinations. The report excludes whole-part rotation, which
        // would otherwise make a flat face appear to have a morph angle.
        internal FaceTiltAngles GetFaceTiltDegrees(int face)
        {
            var values = GetMorphFace(face);
            return FaceMorphCore.GetTiltDegrees(values.Width, values.Depth,
                values.TiltX, values.TiltZ, scaleX, scaleY, scaleZ);
        }

        internal string GetFaceTiltDisplay(int face)
        {
            var degrees = GetFaceTiltDegrees(face);
            return degrees.Total.ToString("0.0", CultureInfo.InvariantCulture) + "°" +
                " (X " + degrees.X.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "°" +
                ", Z " + degrees.Z.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "°)";
        }

        // PAW selector changes load the selected end's CURRENT angles, rather
        // than reusing values typed for the other end. Edits remain staged.
        private void OnNumericTiltFaceChanged(BaseField field, object oldValue)
        {
            numericTiltPending = false;
            numericTiltStatus = "Select a face, enter X/Z angles, then Apply";
            LoadNumericTiltFromFace(true);
        }

        private void OnNumericTiltInputChanged(BaseField field, object oldValue)
        {
            // Keep the active float-edit control and its keyboard focus alive;
            // rebuilding the PAW on every keystroke would interrupt typing.
            numericTiltPending = true;
            numericTiltStatus = "Pending — click Apply face tilt";
        }

        private void MarkNumericTiltPAWDirty()
        {
            if (part != null && part.PartActionWindow != null)
            {
                part.PartActionWindow.displayDirty = true;
            }
        }

        private void LoadNumericTiltFromFace(bool refreshPAW)
        {
            var actual = GetFaceTiltDegrees(numericTiltFace == "Bottom" ? 0 : 1);
            float x = (float)actual.X;
            float z = (float)actual.Z;
            if (!numericTiltPending &&
                Mathf.Abs(numericTiltXDegrees - x) < 0.0001f &&
                Mathf.Abs(numericTiltZDegrees - z) < 0.0001f)
            {
                return;
            }

            numericTiltXDegrees = x;
            numericTiltZDegrees = z;
            numericTiltPending = false;
            if (refreshPAW)
            {
                // Stock UIPartActionFloatEdit caches its displayed text. The
                // existing reflection helper refreshes programmatic values.
                if (!updateDisplayLooked)
                {
                    updateDisplayLooked = true;
                    updateDisplay = typeof(UIPartActionFloatEdit).GetMethod("UpdateDisplay",
                        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                }
                try
                {
                    if (updateDisplay != null)
                    {
                        RefreshField("numericTiltXDegrees", numericTiltXDegrees);
                        RefreshField("numericTiltZDegrees", numericTiltZDegrees);
                    }
                }
                catch (Exception e)
                {
                    Log.Warning("Numeric tilt PAW refresh failed: " + e.Message);
                }
                MarkNumericTiltPAWDirty();
            }
        }

        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Apply_face_tilt",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void ApplyNumericFaceTilt()
        {
            if (!CanEditGeometry || !EnsureFaceMorph())
            {
                NumericTiltError("Face morph unavailable: " +
                    (!string.IsNullOrEmpty(morphFailure) ? morphFailure : MorphSelectionFailure));
                return;
            }
            int faceIndex = numericTiltFace == "Bottom" ? 0 :
                numericTiltFace == "Top" ? 1 : -1;
            if (faceIndex < 0)
            {
                NumericTiltError("Select Top or Bottom face");
                return;
            }
            var current = GetMorphFace(faceIndex);
            double xTilt, zTilt;
            if (!FaceMorphCore.TryTiltFromDegrees(current.Width, current.Depth,
                scaleX, scaleY, scaleZ, numericTiltXDegrees, numericTiltZDegrees,
                Settings.MaxFaceTilt, out xTilt, out zTilt))
            {
                NumericTiltError("Angle exceeds maxFaceTilt or has invalid face dimensions");
                return;
            }
            var requested = current;
            requested.TiltX = (float)xTilt;
            requested.TiltZ = (float)zTilt;
            if (!MorphFacesDiffer(current, requested))
            {
                numericTiltStatus = "Face already has those X/Z angles";
                numericTiltPending = false;
                LoadNumericTiltFromFace(true);
                MarkNumericTiltPAWDirty();
                return;
            }

            // Record once BEFORE the complete change. SetMorphFaces owns mesh,
            // node, symmetry, attached-face propagation and editor notification.
            EditorUndoSupport.RecordBeforeChange();
            var bottom = faceIndex == 0 ? requested : GetMorphFace(0);
            var top = faceIndex == 1 ? requested : GetMorphFace(1);
            SetMorphFaces(bottom, top);
            if (MorphFacesDiffer(GetMorphFace(faceIndex), requested))
            {
                NumericTiltError("Change rejected by morph, volume or Career limits");
                return;
            }
            numericTiltPending = false;
            LoadNumericTiltFromFace(true);
            numericTiltStatus = "Applied " + (faceIndex == 0 ? "Bottom" : "Top") +
                " face: X " + numericTiltXDegrees.ToString("0.##", CultureInfo.InvariantCulture) +
                "°, Z " + numericTiltZDegrees.ToString("0.##", CultureInfo.InvariantCulture) + "°";
            MarkNumericTiltPAWDirty();
        }

        private void NumericTiltError(string reason)
        {
            numericTiltStatus = reason;
            MarkNumericTiltPAWDirty();
            PartSculptorScreenMessages.Post(part, "PartSculptor: " + reason,
                Settings.screenMessageTime, ScreenMessageStyle.UPPER_CENTER, "NumericTiltError");
        }

        internal bool EnsureFaceMorph()
        {
            if (faceMorph != null)
            {
                return faceMorph.Valid;
            }

            if (part == null || model == null)
            {
                morphFailure = "Part is missing a model transform";
                return false;
            }
            if (part.Modules != null)
            {
                foreach (var other in part.Modules)
                {
                    if (other == null || other == this)
                    {
                        continue;
                    }

                    string name = other.moduleName ?? other.GetType().Name;
                    if (B9FaceMorphCompatibility.IsB9(other))
                    {
                        string reason;
                        if (!B9FaceMorphCompatibility.AllowsFaceMorph(part, other, out reason))
                        {
                            morphFailure = "B9 switcher incompatible with face morph: " + reason;
                            return false;
                        }
                        // B9 resource/TEXTURE changes and static SUBTYPE
                        // transform = ... toggles are supported. All variant
                        // meshes (including inactive GameObjects) receive
                        // private morph geometry; B9 continues to own their
                        // active states and textures. Nested TRANSFORM geometry
                        // modifiers and attach-node switching remain blocked.
                        // Fuel volumes stay managed by B9PartSwitchSupport.
                        continue;
                    }
                    // ModuleAnimateGeneric alone does not imply that mesh
                    // vertices or colliders are animated. Let normal mesh and
                    // collider validation decide whether morphing is possible.
                    // Robotic / transform-switching geometry stays excluded.
                    if (name.IndexOf("Robotic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("B9DisableTransform", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        morphFailure = "Robotic / transform-switching geometry unsupported: " + name;
                        return false;
                    }
                }
            }

            faceMorph = new FaceMorphSupport(part, model);
            if (faceMorph.Valid)
            {
                morphFailure = "";
                return true;
            }
            morphFailure = faceMorph.Error;
            faceMorph.Dispose();
            faceMorph = null;
            return false;
        }

        // Editor manipulation only; never mutate flight parts. One source
        // shape is shared by all symmetry counterparts, without sharing meshes.
        internal void SetMorphFaces(MorphFace bottom, MorphFace top,
            bool updateConnectedFaces = true, bool notifyEditor = true,
            bool updateSymmetry = true, Part stationaryConnectedChild = null)
        {
            if (!CanEditGeometry)
            {
                return;
            }

            bottom = FaceMorphMath.Clamp(bottom);
            top = FaceMorphMath.Clamp(top);
            // Morphing changes real volume and effective face dimensions.
            // Enforce the same building/volume restrictions as ordinary axes.
            CareerScaleLimit limits;
            bool career = TryGetCareerLimits(out limits);
            double desiredVertexVolume = proceduralVertexVolumeFactor;
            string vertexError;
            if (proceduralVertices.Count != 0 && (!EnsureFaceMorph() ||
                !faceMorph.TryEvaluateVertexVolume(proceduralRings, proceduralVertices,
                    bottom, top, out desiredVertexVolume, out vertexError)))
            {
                return;
            }

            double desiredVolume = (double)scaleX * scaleY * scaleZ *
                FaceMorphMath.VolumeFactor(bottom, top) *
                ProceduralMeshBuilder.VolumeFactor(proceduralRings) * desiredVertexVolume;
            double ceiling = Settings.MaxVolumeMultiplier /
                Math.Max(1e-8d, Math.Pow(BaseFactor, 3d));
            if (career)
            {
                ceiling = Math.Min(ceiling, limits.maxVolume);
            }
            // A grandfathered craft may reduce a previously oversized morph.
            if (desiredVolume > ceiling * (1d + 1e-6d) &&
                desiredVolume > StretchVolumeFactor * (1d + 1e-6d))
            {
                return;
            }

            if (career)
            {
                MorphFace[] faces = { bottom, top };
                foreach (var face in faces)
                {
                    double x = scaleX * face.Width;
                    double z = scaleZ * face.Depth;
                    if ((x > limits.maxAxis && x > scaleX * GetMorphFace(0).Width) ||
                        (z > limits.maxAxis && z > scaleZ * GetMorphFace(0).Depth))
                    {
                        return;
                    }
                }
            }
            if (!EnsureFaceMorph())
            {
                return;
            }

            List<ModulePartSculptor> targets = new List<ModulePartSculptor> { this };
            if (updateSymmetry)
            {
                foreach (var counterpart in part.symmetryCounterparts)
                {
                    var m = counterpart?.FindModuleImplementing<ModulePartSculptor>();
                    if (m == null || !m.CanEditGeometry || !m.EnsureFaceMorph())
                    {
                        return; // all-or-nothing
                    }

                    targets.Add(m);
                }
            }

            foreach (var m in targets)
            {
                if (m.proceduralVertices.Count == 0)
                {
                    continue;
                }

                double correction;
                if (!m.faceMorph.TryEvaluateVertexVolume(m.proceduralRings, m.proceduralVertices,
                    bottom, top, out correction, out vertexError))
                {
                    return;
                }

                double targetVolume = (double)m.scaleX * m.scaleY * m.scaleZ *
                    FaceMorphMath.VolumeFactor(bottom, top) *
                    ProceduralMeshBuilder.VolumeFactor(m.proceduralRings) * correction;
                double targetCeiling = Settings.MaxVolumeMultiplier / Math.Max(1e-8d, Math.Pow(m.BaseFactor, 3d));
                if (career)
                {
                    targetCeiling = Math.Min(targetCeiling, limits.maxVolume);
                }

                if (targetVolume > targetCeiling * (1d + 1e-6d) &&
                    targetVolume > m.StretchVolumeFactor * (1d + 1e-6d))
                {
                    return;
                }
            }
            // Snapshot the morph parameters and relative axes BEFORE any part
            // moves. In Copy mode mirror each incremental edit across the
            // stack joint: the same visible X/Z side receives the step, but
            // its Y (face-tilt) movement is reversed. This is deliberately
            // different from Match, which reproduces the driver's geometry.
            List<int> changedFaces = new List<int>(targets.Count);
            List<List<ConnectedFaceSnapshot>> mirroredConnections = new List<List<ConnectedFaceSnapshot>>(targets.Count);
            foreach (var m in targets)
            {
                int changed = (MorphFacesDiffer(m.GetMorphFace(0), bottom) ? 1 : 0) |
                    (MorphFacesDiffer(m.GetMorphFace(1), top) ? 2 : 0);
                changedFaces.Add(changed);
                mirroredConnections.Add(updateConnectedFaces && CopyAttachedMorphStepsGlobal &&
                    HighLogic.LoadedSceneIsEditor && changed != 0 ?
                    m.CaptureConnectedFaceSnapshots(changed) : null);
            }
            foreach (var m in targets)
            {
                m.partVolumeDirty = true;
                m.morphBottomX = bottom.Width;
                m.morphBottomZ = bottom.Depth;
                m.morphBottomTiltX = bottom.TiltX;
                m.morphBottomTiltZ = bottom.TiltZ;
                m.morphBottomOffsetX = bottom.OffsetX;
                m.morphBottomOffsetZ = bottom.OffsetZ;
                m.morphTopX = top.Width;
                m.morphTopZ = top.Depth;
                m.morphTopTiltX = top.TiltX;
                m.morphTopTiltZ = top.TiltZ;
                m.morphTopOffsetX = top.OffsetX;
                m.morphTopOffsetZ = top.OffsetZ;
                m.faceMorph.Apply(bottom, top, true,
                    m == this ? stationaryConnectedChild : null);
                m.proceduralVertexVolumeFactor = m.faceMorph.VertexVolumeFactor;
                // Prevent a later poll from mistaking our own morphed node for
                // a B9/variant overwrite. Keep the pre-morph baseline intact.
                m.nodeHistory.RecordFinal(m.part);
                m.SetPresetDisplay("Custom");
                m.RefreshProceduralResources();
            }
            // Run only after the source mesh and its attachment nodes (and
            // the attached subtrees) have reached their final positions. The
            // neighbor update explicitly disables another propagation pass.
            // This is also used by PAW reset and morph-gizmo Esc cancellation.
            if (updateConnectedFaces &&
                (MatchAttachedFacesGlobal || CopyAttachedMorphStepsGlobal) &&
                HighLogic.LoadedSceneIsEditor)
            {
                HashSet<Part> updated = new HashSet<Part>();
                for (int i = 0; i < targets.Count; ++i)
                {
                    if (changedFaces[i] != 0)
                    {
                        targets[i].MatchConnectedFaces(changedFaces[i], updated,
                            mirroredConnections[i]);
                    }
                }
            }
            if (notifyEditor)
            {
                FireEditorShipModified();
            }
        }

        private static bool MorphFacesDiffer(MorphFace a, MorphFace b)
        {
            const float tolerance = 0.00001f;
            return Mathf.Abs(a.Width - b.Width) > tolerance ||
                Mathf.Abs(a.Depth - b.Depth) > tolerance ||
                Mathf.Abs(a.TiltX - b.TiltX) > tolerance ||
                Mathf.Abs(a.TiltZ - b.TiltZ) > tolerance ||
                Mathf.Abs(a.OffsetX - b.OffsetX) > tolerance ||
                Mathf.Abs(a.OffsetZ - b.OffsetZ) > tolerance;
        }

        // The child's BODY rotates during Copy, so computing the source-X/Z
        // to recipient-X/Z mapping anew on EVERY mouse-motion frame eventually
        // treats a valid tilted stack joint as a bad/skewed connection.  A
        // two-times child body rotation crosses the old .70 Y-dot cutoff at
        // about 22.8 degrees of source tilt.  Cache the original SIDE mapping
        // for this exact pair of attached nodes until their joint changes.
        // This cache does not persist in craft files or affect Match mode.
        private sealed class ConnectedSideMap
        {
            internal Part Other;
            internal AttachNode OtherNode;
            internal float XFromX, XFromZ, ZFromX, ZFromZ, YFromY;
        }

        private readonly Dictionary<AttachNode, ConnectedSideMap> connectedSideMaps =
            new Dictionary<AttachNode, ConnectedSideMap>();

        private ConnectedSideMap GetOrRememberConnectedSideMap(AttachNode node,
            Part neighbor, AttachNode neighborNode, ModulePartSculptor other)
        {
            ConnectedSideMap cached;
            if (connectedSideMaps.TryGetValue(node, out cached) &&
                cached.Other == neighbor && cached.OtherNode == neighborNode &&
                node.attachedPart == neighbor && neighborNode.attachedPart == part)
            {
                return cached;
            }

            connectedSideMaps.Remove(node);

            Vector3 sx = part.transform.right, sy = part.transform.up,
                sz = part.transform.forward;
            Vector3 rx = neighbor.transform.right, ry = neighbor.transform.up,
                rz = neighbor.transform.forward;
            cached = new ConnectedSideMap
            {
                Other = neighbor,
                OtherNode = neighborNode,
                XFromX = Vector3.Dot(rx, sx),
                XFromZ = Vector3.Dot(rx, sz),
                ZFromX = Vector3.Dot(rz, sx),
                ZFromZ = Vector3.Dot(rz, sz),
                YFromY = Vector3.Dot(ry, sy)
            };
            // Only preserve a mapping with a recognized 0/90/180/270-degree
            // side relationship.  Do not make an unsafe arbitrary attachment
            // look supported by caching a failed mapping.
            MorphStep check;
            if (!FaceMorphStepCore.TryMapMirrored(new MorphStep(0, 0, 0, 0, 0, 0),
                cached.XFromX, cached.XFromZ, cached.ZFromX,
                cached.ZFromZ, cached.YFromY, out check))
            {
                return cached;
            }

            connectedSideMaps[node] = cached;
            // Register the reciprocal direction too: the next drag may begin
            // on the CHILD rather than the original source.  Dot products
            // transpose when source and recipient are exchanged.
            if (other != null)
            {
                other.connectedSideMaps[neighborNode] = new ConnectedSideMap
                {
                    Other = part,
                    OtherNode = node,
                    XFromX = cached.XFromX,
                    XFromZ = cached.ZFromX,
                    ZFromX = cached.XFromZ,
                    ZFromZ = cached.ZFromZ,
                    YFromY = cached.YFromY
                };
            }

            return cached;
        }

        // Both face values AND orientation are recorded before the driver
        // morphs. KSP may rotate a connected child as the source node tilts;
        // using its *new* axes would misidentify the same visible side.
        private sealed class ConnectedFaceSnapshot
        {
            internal AttachNode SourceNode, NeighborNode;
            internal Part Neighbor;
            internal int SourceFace, NeighborFace;
            internal MorphStep SourceBefore, NeighborBefore;
            internal float RecipientXSourceX, RecipientXSourceZ;
            internal float RecipientZSourceX, RecipientZSourceZ;
            internal float RecipientYSourceY;
            // Snapshot the reciprocal physical joint BEFORE any geometry or
            // automatic editor attachment rotation changes its world pose.
            internal Part JointParent, JointChild;
            internal AttachNode ParentNode, ChildNode;
            internal Vector3 ParentNormalBefore, ChildNormalBefore;
            internal Vector3 ParentAnchorBefore, ChildAnchorBefore;
        }

        private static MorphStep ToMorphStep(MorphFace face)
        {
            return new MorphStep(face.Width, face.Depth,
                face.TiltX, face.TiltZ, face.OffsetX, face.OffsetZ);
        }

        private List<ConnectedFaceSnapshot> CaptureConnectedFaceSnapshots(int changedFaces)
        {
            List<ConnectedFaceSnapshot> result = new List<ConnectedFaceSnapshot>();
            if (part == null || part.attachNodes == null || !EnsureFaceMorph())
            {
                return result;
            }

            foreach (var sourceNode in part.attachNodes)
            {
                var neighbor = sourceNode?.attachedPart;
                if (neighbor == null ||
                    (neighbor != part.parent && neighbor.parent != part))
                {
                    continue;
                }

                int sourceFace;
                if (!faceMorph.TryGetEndFace(sourceNode, out sourceFace) ||
                    (changedFaces & (1 << sourceFace)) == 0)
                {
                    continue;
                }

                var other = neighbor.FindModuleImplementing<ModulePartSculptor>();
                if (other == null || !other.initialized || !other.EnsureFaceMorph())
                {
                    continue;
                }

                var neighborNode = FindReciprocalStackNode(part, sourceNode, neighbor);
                int neighborFace;
                if (neighborNode == null ||
                    !other.faceMorph.TryGetEndFace(neighborNode, out neighborFace))
                {
                    continue;
                }
                // Use the original side correspondence for this exact stack
                // joint.  Recomputing these dot products after each child
                // rigid rotation causes Copy to stop at roughly 22 degrees.
                var axes = GetOrRememberConnectedSideMap(
                    sourceNode, neighbor, neighborNode, other);
                bool sourceIsParent = neighbor.parent == part;
                var jointParent = sourceIsParent ? part : neighbor;
                var jointChild = sourceIsParent ? neighbor : part;
                var parentNode = sourceIsParent ? sourceNode : neighborNode;
                var childNode = sourceIsParent ? neighborNode : sourceNode;
                result.Add(new ConnectedFaceSnapshot
                {
                    JointParent = jointParent,
                    JointChild = jointChild,
                    ParentNode = parentNode,
                    ChildNode = childNode,
                    ParentNormalBefore = jointParent.transform.TransformDirection(parentNode.orientation),
                    ChildNormalBefore = jointChild.transform.TransformDirection(childNode.orientation),
                    ParentAnchorBefore = jointParent.transform.TransformPoint(parentNode.position),
                    ChildAnchorBefore = jointChild.transform.TransformPoint(childNode.position),
                    SourceNode = sourceNode,
                    NeighborNode = neighborNode,
                    Neighbor = neighbor,
                    SourceFace = sourceFace,
                    NeighborFace = neighborFace,
                    SourceBefore = ToMorphStep(GetMorphFace(sourceFace)),
                    NeighborBefore = ToMorphStep(other.GetMorphFace(neighborFace)),
                    RecipientXSourceX = axes.XFromX,
                    RecipientXSourceZ = axes.XFromZ,
                    RecipientZSourceX = axes.ZFromX,
                    RecipientZSourceZ = axes.ZFromZ,
                    RecipientYSourceY = axes.YFromY
                });
            }
            return result;
        }

        // Called after a morph edit, not on loading an existing craft. Find
        // only stack nodes belonging to the end(s) actually edited. This
        // works from parent to child AND child to parent.
        private void MatchConnectedFaces(int changedFaces, HashSet<Part> updated,
            List<ConnectedFaceSnapshot> mirroredConnections)
        {
            if (part == null || part.attachNodes == null || !EnsureFaceMorph())
            {
                return;
            }

            foreach (var joint in part.attachNodes)
            {
                var neighbor = joint?.attachedPart;
                if (neighbor == null || updated.Contains(neighbor) ||
                    (neighbor != part.parent && neighbor.parent != part))
                {
                    continue;
                }

                int sourceFace;
                if (!faceMorph.TryGetEndFace(joint, out sourceFace) ||
                    (changedFaces & (1 << sourceFace)) == 0)
                {
                    continue;
                }

                var other =
                    neighbor.FindModuleImplementing<ModulePartSculptor>();
                if (other == null || !other.initialized)
                {
                    continue;
                }

                var neighborNode = FindReciprocalStackNode(part, joint, neighbor);
                if (neighborNode == null)
                {
                    continue;
                }

                try
                {
                    string reason;
                    bool succeeded;
                    if (CopyAttachedMorphStepsGlobal)
                    {
                        ConnectedFaceSnapshot old = null;
                        if (mirroredConnections != null)
                        {
                            foreach (var entry in mirroredConnections)
                            {
                                if (entry.SourceNode == joint && entry.NeighborNode == neighborNode &&
                                    entry.Neighbor == neighbor)
                                {
                                    old = entry;
                                    break;
                                }
                            }
                        }

                        if (old == null)
                        {
                            reason = "Could not snapshot touching faces before the morph";
                            succeeded = false;
                        }
                        else
                        {
                            succeeded = other.MirrorFaceStepFromNeighbor(this, old, out reason);
                        }
                    }
                    else
                    {
                        succeeded = other.MatchFaceFromNeighbor(this, neighborNode, joint,
                            out reason, false);
                    }

                    if (succeeded)
                    {
                        updated.Add(neighbor);
                        ScaleDebug.Info(part, "linked face morph",
                            neighbor.name + ": " + reason);
                    }
                    else
                    {
                        ScaleDebug.Info(part, "linked face morph",
                            "skipped " + neighbor.name + ": " + reason);
                    }
                }
                catch (Exception e)
                {
                    Log.Warning("Mirrored attached face failed for " +
                        neighbor.name + ": " + e);
                }
            }
        }

        // Duplicate an INCREMENTAL morph step onto the neighbor's touching
        // face, mirrored through the attachment plane. An X-side moved down
        // on the edited face moves UP on the same visible X-side of the other
        // part. Unlike Match, this preserves the neighbor's previous shape
        // differences and does NOT morph its far end.
        private bool MirrorFaceStepFromNeighbor(ModulePartSculptor driver,
            ConnectedFaceSnapshot before, out string status)
        {
            status = "Mirrored morph step unavailable";
            if (driver == null || before == null || !driver.initialized ||
                !initialized || !CanEditGeometry ||
                !driver.EnsureFaceMorph() || !EnsureFaceMorph())
            {
                status = "One of the connected parts cannot be morphed";
                return false;
            }
            int driverFace, receiverFace;
            if (!driver.faceMorph.TryGetEndFace(before.SourceNode, out driverFace) ||
                !faceMorph.TryGetEndFace(before.NeighborNode, out receiverFace) ||
                driverFace != before.SourceFace || receiverFace != before.NeighborFace ||
                before.Neighbor != part || before.SourceNode.attachedPart != part ||
                before.NeighborNode.attachedPart != driver.part)
            {
                status = "Stack joint changed during the morph";
                return false;
            }
            // Map the relative step, NOT the finished source face dimensions.
            // Width and radial offsets follow the same world side. The Y tilt
            // component is sign-reversed across the seam so a right-edge down
            // drag on the primary is a right-edge up drag on its neighbor.
            MorphStep delta = MorphStep.Subtract(
                ToMorphStep(driver.GetMorphFace(driverFace)), before.SourceBefore);
            MorphStep mirrored;
            if (!FaceMorphStepCore.TryMapMirrored(delta,
                before.RecipientXSourceX, before.RecipientXSourceZ,
                before.RecipientZSourceX, before.RecipientZSourceZ,
                before.RecipientYSourceY, out mirrored))
            {
                status = "Connected faces have an unsupported relative orientation";
                return false;
            }
            MorphStep proposed = MorphStep.Add(before.NeighborBefore, mirrored);
            // The copied raw tilt parameter is not a physical angle.  A
            // wider receiving face or a different local stretch makes its
            // actual inclination shallower for the same TiltX/TiltZ.  Copy
            // the driver's CHANGE IN SLOPE instead, preserving the old
            // difference between the two touching faces and their side signs.
            MorphStep corrected;
            if (!FaceMorphStepCore.TryMirrorInclinationStep(
                before.SourceBefore, ToMorphStep(driver.GetMorphFace(driverFace)),
                before.NeighborBefore, proposed,
                driver.scaleX, driver.scaleY, driver.scaleZ,
                scaleX, scaleY, scaleZ,
                before.RecipientXSourceX, before.RecipientXSourceZ,
                before.RecipientZSourceX, before.RecipientZSourceZ,
                before.RecipientYSourceY, out corrected))
            {
                status = "Cannot map connected face inclinations";
                return false;
            }
            proposed = corrected;
            if (!MorphStep.Valid(proposed, Settings.MaxFaceTilt))
            {
                status = "Mirrored step exceeds face morph limits";
                return false;
            }
            MorphFace replacement = new MorphFace((float)proposed.Width,
                (float)proposed.Depth, (float)proposed.TiltX,
                (float)proposed.TiltZ, (float)proposed.OffsetX,
                (float)proposed.OffsetZ);
            MorphFace bottom = GetMorphFace(0), top = GetMorphFace(1);
            if (receiverFace == 0)
            {
                bottom = replacement;
            }
            else
            {
                top = replacement;
            }

            if (!MorphFacesDiffer(GetMorphFace(receiverFace), replacement))
            {
                // The primary may already have rotated the child's body;
                // still reconcile its final joint if the recipient parameters
                // were unchanged (e.g. a loaded/stale copy).
                bool existingJointUpdated = ApplyMirroredChildEditorRotation(before);
                status = existingJointUpdated ? "Attached face already has the mirrored step; child joint updated" :
                    "Attached face already has the mirrored step";
                return true;
            }
            // If a child is the driver, keep it stationary while its parent
            // processes the attached-face change (avoid moving it twice).
            var keepChildStationary = driver.part.parent == part ? driver.part : null;
            SetMorphFaces(bottom, top, false, false, false, keepChildStationary);
            if (MorphFacesDiffer(GetMorphFace(receiverFace), replacement))
            {
                status = "Mirrored step rejected by Career, volume or geometry limits";
                return false;
            }
            // Applying a morph to the neighboring face changes its node normal
            // a SECOND time. FaceMorphSupport has already performed the first
            // rotation while the driver's node was moving. Complete the joint
            // rotation through the editor rotation path, not by changing the
            // face parameters (which must remain exactly the v0.0.4.113 copy).
            var childTiltBeforeRotation = GetFaceTiltDegrees(receiverFace);
            bool followed = ApplyMirroredChildEditorRotation(before);
            if (ScaleDebug.Enabled)
            {
                var parentTilt = driver.GetFaceTiltDegrees(driverFace);
                var childTiltAfterRotation = GetFaceTiltDegrees(receiverFace);
                ScaleDebug.Info(part, "mirrored face inclination",
                    "source=" + parentTilt.Total.ToString("0.0", CultureInfo.InvariantCulture) +
                    " deg; receiver before rotation=" +
                    childTiltBeforeRotation.Total.ToString("0.0", CultureInfo.InvariantCulture) +
                    " deg; receiver after rotation=" +
                    childTiltAfterRotation.Total.ToString("0.0", CultureInfo.InvariantCulture) +
                    " deg; source scales=" +
                    ScaleDebug.Format(new Vector3(driver.scaleX, driver.scaleY, driver.scaleZ)) +
                    "; receiver scales=" +
                    ScaleDebug.Format(new Vector3(scaleX, scaleY, scaleZ)) +
                    "; source face width/depth=" +
                    driver.GetMorphFace(driverFace).Width.ToString("0.000", CultureInfo.InvariantCulture) +
                    "/" + driver.GetMorphFace(driverFace).Depth.ToString("0.000", CultureInfo.InvariantCulture) +
                    "; receiver width/depth=" +
                    GetMorphFace(receiverFace).Width.ToString("0.000", CultureInfo.InvariantCulture) +
                    "/" + GetMorphFace(receiverFace).Depth.ToString("0.000", CultureInfo.InvariantCulture));
            }
            status = "Mirrored incremental morph on attached " +
                (receiverFace == 0 ? "bottom" : "top") + " face" +
                (followed ? "; child body rotated to follow the joint" :
                    "; child joint rotation unavailable");
            return true;
        }

        // Copy mode only: bring the child body's rotation into agreement with
        // BOTH deformed stack normals while preserving their pre-edit relative
        // angle. In particular, the child's own mirrored local face tilt must
        // not simply be ignored after KSP automatically turns the child for
        // the parent's tilted node. The parent is never rigidly rotated here.
        private static bool ApplyMirroredChildEditorRotation(ConnectedFaceSnapshot before)
        {
            if (before == null || before.JointParent == null || before.JointChild == null ||
                before.ParentNode == null || before.ChildNode == null ||
                before.JointChild.parent != before.JointParent ||
                before.ParentNode.attachedPart != before.JointChild ||
                before.ChildNode.attachedPart != before.JointParent)
            {
                return false;
            }

            var parentOld = before.ParentNormalBefore;
            var childOld = before.ChildNormalBefore;
            var parentNow = before.JointParent.transform.TransformDirection(
                before.ParentNode.orientation);
            var childNow = before.JointChild.transform.TransformDirection(
                before.ChildNode.orientation);
            if (parentOld.sqrMagnitude < 1e-8f || childOld.sqrMagnitude < 1e-8f ||
                parentNow.sqrMagnitude < 1e-8f || childNow.sqrMagnitude < 1e-8f)
            {
                return false;
            }

            Quaternion parentTurn = Quaternion.FromToRotation(parentOld, parentNow);
            var childDesiredNormal = parentTurn * childOld;
            Quaternion additionalTurn = Quaternion.FromToRotation(childNow, childDesiredNormal);
            if (Quaternion.Angle(Quaternion.identity, additionalTurn) > 150f)
            {
                return false; // Degenerate joint orientation: do not flip a subtree.
            }

            var parentAnchor = before.JointParent.transform.TransformPoint(
                before.ParentNode.position);
            var childAnchor = before.JointChild.transform.TransformPoint(
                before.ChildNode.position);
            // Preserve deliberate node offsets, including joints in parts
            // whose visible mesh face does not pass through the attach node.
            var oldOffset = before.ChildAnchorBefore - before.ParentAnchorBefore;
            var desiredChildAnchor = parentAnchor + parentTurn * oldOffset;

            // The editor already owns the undo checkpoint for the current
            // Morph drag; another SetBackup here would create an undo entry
            // on every frame. KSP will receive PartRotated events, and normal
            // symmetry passes through SetMorphFaces process each pair once.
            return EditorPartMorphRotation.RotateJointSubtree(before.JointChild,
                additionalTurn, childAnchor, desiredChildAnchor);
        }

        // A connected stack pair has reciprocal attachedPart references.
        // Choose the closest candidate when parts have multiple stack nodes.
        private static AttachNode FindReciprocalStackNode(Part owner,
            AttachNode ownerNode, Part neighbor)
        {
            if (owner == null || ownerNode == null || neighbor == null ||
                neighbor.attachNodes == null)
            {
                return null;
            }

            var anchor = owner.transform.TransformPoint(ownerNode.position);
            AttachNode closest = null;
            float best = float.MaxValue;
            foreach (var candidate in neighbor.attachNodes)
            {
                if (candidate == null || candidate.attachedPart != owner)
                {
                    continue;
                }

                float delta = (neighbor.transform.TransformPoint(candidate.position) -
                    anchor).sqrMagnitude;
                if (delta < best)
                {
                    best = delta;
                    closest = candidate;
                }
            }
            return closest;
        }

        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Show_face_morph_handles",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void ToggleFaceMorphGizmo()
        {
            if (FaceMorphGizmo.IsFor(this))
            {
                FaceMorphGizmo.Hide();
            }
            else if (CanEditGeometry)
            {
                if (EnsureFaceMorph())
                {
                    FaceMorphGizmo.Show(this);
                }
                else
                {
                    Log.Warning("Face morph unavailable: " + morphFailure);
                    PartSculptorScreenMessages.Post(part, "Face morph unavailable: " + morphFailure,
                        Settings.screenMessageTime, ScreenMessageStyle.UPPER_CENTER, "ToggleFaceMorphGizmo");
                }
            }
        }

        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Reset_face_morph",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void ResetFaceMorph()
        {
            SetMorphFaces(new MorphFace(1f, 1f, 0f, 0f),
                new MorphFace(1f, 1f, 0f, 0f));
        }

        // Revert only PartSculptor-owned deformation. Other mods' native
        // variants, TweakScale base size and fuel selections remain in place.
        internal bool CanRevertToStock => initialized && part != null && model != null &&
                !IgnoreKerbalOrFlag && HighLogic.LoadedSceneIsEditor &&
                !PartSculptorWhiteBlacklist.Locked(part, "lockScaling") && !PartSculptorWhiteBlacklist.Locked(part, "lockGeometryTransforms") && !PartSculptorWhiteBlacklist.Locked(part, "lockVertexDeformation");

        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Revert_to_stock",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void RevertToStock()
        {
            if (!CanRevertToStock)
            {
                return;
            }

            List<ModulePartSculptor> targets = new List<ModulePartSculptor> { this };
            foreach (var counterpart in part.symmetryCounterparts)
            {
                var other = counterpart?.FindModuleImplementing<ModulePartSculptor>();
                if (other == null || !other.CanRevertToStock)
                {
                    ReportStockRevert("Cannot revert: symmetry counterpart unavailable");
                    return;
                }
                if (!targets.Contains(other))
                {
                    targets.Add(other);
                }
            }

            List<ProceduralRing> emptyRings = new List<ProceduralRing>();
            List<ProceduralVertex> emptyVertices = new List<ProceduralVertex>();
            // Check every target before modifying the craft. Purely scaled
            // parts need not support face morphing (e.g. animated parts).
            foreach (var m in targets)
            {
                if (!m.HasFaceMorph && !m.HasProceduralGeometry)
                {
                    continue;
                }

                if (!m.EnsureFaceMorph())
                {
                    ReportStockRevert("Cannot revert " + m.part.name + ": " + m.FaceMorphFailure);
                    return;
                }
                string error;
                if (!m.faceMorph.CanSetProceduralGeometry(emptyRings, emptyVertices, out error))
                {
                    ReportStockRevert("Cannot revert " + m.part.name + ": " + error);
                    return;
                }
            }

            if (!EditorUndoSupport.RecordBeforeChange())
            {
                ReportStockRevert("Cannot revert: editor undo backup unavailable");
                return;
            }
            MorphFace identity = new MorphFace(1f, 1f, 0f, 0f);
            foreach (var m in targets)
            {
                if (m.HasFaceMorph || m.HasProceduralGeometry)
                {
                    // Preserve attachment contacts before restoring native topology.
                    var contacts = m.faceMorph.CaptureSurfaceAttachments();
                    string error;
                    if (!m.faceMorph.SetProceduralGeometry(emptyRings, emptyVertices, out error))
                    {
                        ReportStockRevert("Revert interrupted on " + m.part.name + ": " + error + "; use Undo");
                        FireEditorShipModified();
                        return;
                    }
                    m.proceduralRings.Clear();
                    m.proceduralVertices.Clear();
                    m.morphBottomX = m.morphBottomZ = m.morphTopX = m.morphTopZ = 1f;
                    m.morphBottomTiltX = m.morphBottomTiltZ = m.morphTopTiltX = m.morphTopTiltZ = 0f;
                    m.morphBottomOffsetX = m.morphBottomOffsetZ = m.morphTopOffsetX = m.morphTopOffsetZ = 0f;
                    m.faceMorph.Apply(identity, identity, true, surfaceMotions: contacts);
                    if (!string.IsNullOrEmpty(m.faceMorph.Error))
                    {
                        ReportStockRevert("Revert interrupted on " + m.part.name + ": " + m.faceMorph.Error + "; use Undo");
                        FireEditorShipModified();
                        return;
                    }
                    m.proceduralVertexVolumeFactor = 1d;
                    m.nodeHistory.RecordFinal(m.part);
                }
                // Restore the native 1x state directly, not a new resize
                // subject to edit locks, career limits or attachment copying.
                // Apply still re-seats attached parts and refreshes resources,
                // mass, cost, effects, colliders and node sizes.
                m.scaleX = m.scaleY = m.scaleZ = 1f;
                m.lastX = m.lastY = m.lastZ = 1f;
                m.changeAlreadyValidated = true;
                m.limitWarning = "";
                m.presetRestorePending = false;
                m.loadedPresetDisplay = null;
                m.Apply(true, true, false);
                m.scalePreset = m.lastAppliedPreset = "1x uniform";
                m.lastAppliedRelative = false;
                m.RefreshPresetOptions();
                m.RefreshDisplays();
                m.numericTiltPending = false;
                m.numericTiltStatus = "Select a face, enter X/Z angles, then Apply";
                m.LoadNumericTiltFromFace(true);
                m.UpdateCalculatedValues();
                if (controlsWindowOwner == m)
                {
                    for (int axis = 0; axis < 3; ++axis)
                    {
                        controlsScaleDirty[axis] = false;
                    }

                    controlsPresetDirty = false;
                    m.RefreshControlsWindowEdits(true);
                }
            }
            FireEditorShipModified();
            ReportStockRevert("Part reverted to stock");
        }

        private void ReportStockRevert(string message)
        {
            if (controlsWindowOwner == this)
            {
                controlsStatus = message;
            }

            PartSculptorScreenMessages.Post(part, message, Settings.screenMessageTime,
                ScreenMessageStyle.UPPER_CENTER, "RevertToStock");
        }

        // A single editor gizmo is active at a time. PAW and gizmo both call
        // CommitChange, preserving the same safety, symmetry and child scaling.
        internal bool CanEditGeometry => CanEditBase && !PartSculptorWhiteBlacklist.Locked(part, "lockGeometryTransforms");
        internal bool CanEditVertices => CanEditBase && !PartSculptorWhiteBlacklist.Locked(part, "lockVertexDeformation");
        internal bool CanEditBase => initialized && part != null && model != null && HighLogic.LoadedSceneIsEditor &&
            !PartSculptorWhiteBlacklist.Locked(part, "lockPart") && (string.IsNullOrEmpty(restrictedReason) || restrictedReason == "PartSculptor config: scaling locked");

        internal bool CanUseScaleGizmo => initialized && part != null && model != null &&
                string.IsNullOrEmpty(restrictedReason) && HighLogic.LoadedSceneIsEditor && !PartSculptorWhiteBlacklist.Locked(part, "lockScaling");

        // A selected part can have PartSculptor installed but still be unable
        // to open the morph gizmo. Show a useful reason instead of silently
        // hiding its handles in that case.
        internal string MorphSelectionFailure
        {
            get
            {
                if (part == null)
                {
                    return "Part is unavailable";
                }

                if (!HighLogic.LoadedSceneIsEditor)
                {
                    return "Editor mode is required";
                }

                return !initialized
                    ? "PartSculptor has not initialized on this part"
                    : model == null
                    ? "Part has no model transform"
                    : !string.IsNullOrEmpty(restrictedReason) ? restrictedReason : "Morph gizmo is unavailable";
            }
        }

        internal Vector3 GizmoScale => Target;

        internal void SetGizmoAxis(int axis, float value)
        {
            SetGizmoAxis(axis, value, false, false);
        }

        internal void SetGizmoAxis(int axis, float value, bool temporaryLockProportions)
        {
            SetGizmoAxis(axis, value, temporaryLockProportions, false);
        }

        // Modifier locks affect ONLY this gizmo edit; the saved PAW lockAxes
        // value is never altered. Alt takes precedence over Ctrl. Ctrl locks
        // just X/Z, overriding the PAW's all-axis lock while it is held.
        internal void SetGizmoAxis(int axis, float value,
            bool temporaryLockProportions, bool temporaryLockXZ)
        {
            if (!CanUseScaleGizmo || axis < 0 || axis > 2)
            {
                return;
            }

            var before = Target;
            ScaleMath.Axes target;
            if (WheelProportionsRequired)
            {
                temporaryLockProportions = true;
                temporaryLockXZ = false;
            }
            if (temporaryLockProportions)
            {
                target = ScaleMath.GizmoAxes(before.x, before.y, before.z,
                    axis, value, true, Settings.MinScale, Settings.MaxScale);
            }
            else if (temporaryLockXZ)
            {
                target = ScaleMath.GizmoXZAxes(before.x, before.y, before.z,
                    axis, value, Settings.MinScale, Settings.MaxScale);
            }
            else
            {
                target = !lockAxes && lockMorphXZ && axis != 1
                    ? ScaleMath.GizmoXZAxes(before.x, before.y, before.z,
                    axis, value, Settings.MinScale, Settings.MaxScale)
                    : ScaleMath.GizmoAxes(before.x, before.y, before.z,
                    axis, value, lockAxes, Settings.MinScale, Settings.MaxScale);
            }

            bool linkedXZ = axis != 1 && !temporaryLockProportions &&
                (temporaryLockXZ || (!lockAxes && lockMorphXZ));
            SetGizmoScale(new Vector3((float)target.X, (float)target.Y, (float)target.Z), linkedXZ);
        }

        internal void SetGizmoScale(Vector3 target, bool linkedXZ = false)
        {
            if (!CanUseScaleGizmo)
            {
                return;
            }

            var before = Target;
            scaleX = Clamp(target.x);
            scaleY = Clamp(target.y);
            scaleZ = Clamp(target.z);
            if ((Target - before).sqrMagnitude < 1e-10f)
            {
                return;
            }

            CommitChange(before, null, linkedXZ);
        }

        internal void UpdateGizmoPAWLabel()
        {
            if (Events == null)
            {
                return;
            }

            var action = Events["ToggleScalingGizmo"];
            if (action == null)
            {
                return;
            }

            action.guiName = ScaleGizmo.IsFor(this) ? "Hide scaling gizmo" : "Show scaling gizmo";
            if (part != null && part.PartActionWindow != null)
            {
                part.PartActionWindow.displayDirty = true;
            }
        }

        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Show_scaling_gizmo",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void ToggleScalingGizmo()
        {
            FaceMorphGizmo.Hide();
            ScaleGizmo.Toggle(this);
        }

        // Editor PAW button. The report reads live property values and immutable
        // exponent baselines; DEBUG logging does not need to be enabled.
        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Show_scaled_values",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void ShowScaledValues()
        {
            if (!initialized || !HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            scaledValuesWindow.Toggle(part);
        }

        // Unity IMGUI: each PartModule draws only its own window when opened.
        private void OnGUI()
        {
            if (!HighLogic.LoadedSceneIsEditor)
            {
                scaledValuesWindow.Close();
                MorphedPartExportWindow.CloseFor(this);
                WeldedPartExportWindow.CloseFor(this);
                CloseControlsWindowFor(this);
                return;
            }
            if (initialized && part != null)
            {
                scaledValuesWindow.Draw(this);
            }

            ScalePresetEditor.DrawFor(this);
            MorphedPartExportWindow.DrawFor(this);
            WeldedPartExportWindow.DrawFor(this);
            ScalePresetsWindow.DrawFor(this);
        }

        private void OnDisable()
        {
            ScaleGizmo.HideFor(this);
            FaceMorphGizmo.HideFor(this);
            // A scene change may disable the part before OnDestroy is called.
            WeldedPartExportWindow.CloseWeldIntroFor(this);
            scaledValuesWindow.Close();
            CloseControlsWindowFor(this);
            ScalePresetsWindow.CloseFor(this);
        }

        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Repeat_preset",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void RepeatPreset()
        {
            if (IgnoreKerbalOrFlag)
            {
                return;
            }
            // The last applied preset may be relative and must not appear in
            // the PAW's absolute-only choices.
            ApplyPreset(ScalePresetRegistry.Find(lastAppliedPreset, lastAppliedRelative));
        }

        // Shared by the Presets window and the custom preset editor.
        internal void ApplyNamedPresetFromEditor(string name)
        {
            var selected = ScalePresetRegistry.Find(name);
            if (selected != null)
            {
                ApplyNamedPresetFromEditor(name, selected.Relative);
            }
        }

        internal void ApplyNamedPresetFromEditor(string name, bool relative)
        {
            if (!HighLogic.LoadedSceneIsEditor || !string.IsNullOrEmpty(restrictedReason))
            {
                return;
            }

            var selected = ScalePresetRegistry.Find(name, relative);
            if (selected == null)
            {
                return;
            }
            // Applying either mode updates the display after CommitChange.
            // A relative preset always displays Custom, even if a same-named
            // absolute preset is present in the quick selector.
            ApplyPreset(selected);
        }

        private void ApplyPreset(string preset)
        {
            ApplyPreset(ScalePresetRegistry.Find(preset, false));
        }

        private void ApplyPreset(ScalePresetDefinition definition)
        {
            if (!CanUseScaleGizmo || definition == null || !ScalePresetMath.Valid(definition))
            {
                return;
            }

            lastAppliedPreset = definition.Name;
            lastAppliedRelative = definition.Relative;
            ScaleDebug.Info(part, "ui", "preset requested: " + definition.Name +
                (definition.Relative ? " [relative]" : " [absolute]"));
            var before = Target;
            var next = ScalePresetMath.Apply(definition,
                before.x, before.y, before.z);
            scaleX = Clamp((float)next.X);
            scaleY = Clamp((float)next.Y);
            scaleZ = Clamp((float)next.Z);
            lastX = scaleX;
            lastY = scaleY;
            lastZ = scaleZ;
            CommitChange(before, null);
            // Relative commands have no absolute scale identity. If a Career
            // or safety limit clamped an absolute preset, show Custom too.
            bool matches = !definition.Relative &&
                Mathf.Approximately(scaleX, (float)next.X) &&
                Mathf.Approximately(scaleY, (float)next.Y) &&
                Mathf.Approximately(scaleZ, (float)next.Z);
            SetPresetDisplay(matches ? definition.Name : "Custom");
            if (part != null)
            {
                foreach (var counterpart in part.symmetryCounterparts)
                {
                    var other = counterpart?.FindModuleImplementing<ModulePartSculptor>();
                    if (other == null)
                    {
                        continue;
                    }

                    other.lastAppliedPreset = lastAppliedPreset;
                    other.lastAppliedRelative = lastAppliedRelative;
                }
            }
        }

        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Reset_scale", groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void ResetScale()
        {
            if (IgnoreKerbalOrFlag || !CanUseScaleGizmo)
            {
                return;
            }

            if (WheelProportionsRequired && !ScaleMath.SameScaleFactor(scaleX, scaleY, scaleZ))
            {
                limitWarning = "Wheel parts require proportional scaling; use Revert part to stock to restore original dimensions";
                UpdateCalculatedValues();
                return;
            }
            ScaleDebug.Info(part, "ui", "reset scale requested");
            var before = Target;
            scaleX = scaleY = scaleZ = 1f;
            lastX = lastY = lastZ = 1f;
            CommitChange(before, null);
            // Reset the last-used preset as well as the dimensions.
            scalePreset = "1x uniform";
            lastAppliedPreset = "1x uniform";
            lastAppliedRelative = false;
            RefreshPresetOptions();
            // Keep symmetry counterparts' repeat-preset command in sync.
            if (part != null)
            {
                foreach (var counterpart in part.symmetryCounterparts)
                {
                    var module = counterpart?.FindModuleImplementing<ModulePartSculptor>();
                    if (module == null)
                    {
                        continue;
                    }

                    module.scalePreset = "1x uniform";
                    module.lastAppliedPreset = "1x uniform";
                    module.lastAppliedRelative = false;
                    module.RefreshPresetOptions();
                }
            }
        }

        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Swap_X_Z", groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void SwapXZ()
        {
            if (IgnoreKerbalOrFlag || !CanUseScaleGizmo)
            {
                return;
            }

            if (WheelProportionsRequired)
            {
                return;
            }

            ScaleDebug.Info(part, "ui", "swap X/Z requested");
            var before = Target;
            float t = scaleX;
            scaleX = scaleZ;
            scaleZ = t;
            lastX = scaleX;
            lastZ = scaleZ;
            CommitChange(before, null);
        }

        // Apply after B9 has finished its own subtype transition. This is an
        // explicit rebase of *externally replaced* values, not the automatic
        // per-click rebasing that previously caused runaway mass and thrust.
        private void OnB9SubtypeChanged()
        {
            if (!b9SubtypeChangePending)
            {
                return;
            }

            b9SubtypeChangePending = false;
            b9ResourceRebasePending = true;
            exponentScaler?.RebaseExternallyChangedFields(scaleX, scaleY, scaleZ);

            RefreshB9NodeBaselines();
            resourceCheckPending = true;
            // Applies the saved face deformation using the existing meshes of
            // every B9 variant, including currently inactive transform groups.
            // FaceMorphSupport never toggles those groups: B9 owns visibility.
            // The native B9 baseline may have moved. Update its saved stretch
            // and morph without treating this as an ordinary user scale edit.
            bool moveForeign = HighLogic.LoadedSceneIsEditor &&
                Time.frameCount - geometryInitializedFrame > 30;
            Apply(moveForeign, moveForeign, false, NodeApplyReason.Foreign);
            if (HighLogic.LoadedSceneIsEditor)
            {
                FireEditorShipModified();
            }
        }

        // Firespitter / IFS select numbered fuel setups; MFT changes the
        // definition and utilization. Wait one frame to allow the external
        // module to finish rebuilding resources before capturing new baselines.
        private void OnFuelSwitchChanged()
        {
            if (!fuelSwitchChangePending)
            {
                return;
            }

            fuelSwitchChangePending = false;
            fuelSwitchResourceRebasePending = true;
            resourceCheckPending = true;
            // Reconcile the owning tank's physical volume before resources.
            mftVolumeSupport?.Apply(part, StretchVolumeFactor,
                    Math.Pow(BaseFactor, 3d), HighLogic.LoadedSceneIsEditor);

            ApplyResourceScaling(false);
            if (HighLogic.LoadedSceneIsEditor)
            {
                FireEditorShipModified();
            }
        }

        // Only record node baselines if B9 has actually moved/replaced the
        // node. Unchanged nodes retain the original prefab baseline.
        private void RefreshB9NodeBaselines(bool onLoad = false)
        {
            if (part == null || b9Support == null)
            {
                return;
            }

            var total = Target * BaseFactor;
            bool alreadyStretched = (Target - Vector3.one).sqrMagnitude > 1e-8f;
            foreach (var node in part.attachNodes)
            {
                if (node == null || string.IsNullOrEmpty(node.id))
                {
                    continue;
                }

                Vector3 native, nativeOriginal;
                if (!prefabNodePos.TryGetValue(node.id, out native))
                {
                    native = Vector3.zero;
                    prefabNodePos[node.id] = native;
                    prefabNodeOrigPos[node.id] = native;
                    prefabNodeOrientation[node.id] = node.orientation;
                    prefabNodeSize[node.id] = node.size;
                }
                nativeOriginal = prefabNodeOrigPos[node.id];
                string key = B9NodeKey(b9Signature, node.id);
                B9NodeData recorded;
                Vector3 configuredPosition;
                int configuredSize;
                if (b9Support.TryGetConfiguredStackNode(part, node.id,
                    out configuredPosition, out configuredSize))
                {
                    // Source of truth: subtype NODE position, or the prefab
                    // node when this subtype has no NODE override (NLSUS-A).
                    // B9 may have reset the live node to unscaled coordinates;
                    // neither that temporary pose nor the previous subtype's
                    // stretched pose is an appropriate new native baseline.
                    b9ConfiguredStackNodes.Add(node.id);
                    prefabNodePos[node.id] = configuredPosition;
                    prefabNodeOrigPos[node.id] = configuredPosition;
                    prefabNodeSize[node.id] = configuredSize;
                    var history = nodeHistory.Find(node.id);
                    if (history != null)
                    {
                        history.NativePosition = configuredPosition;
                        history.NativeOriginal = configuredPosition;
                        history.NativeSize = configuredSize;
                    }
                    if (b9NodeBaselines.TryGetValue(key, out recorded))
                    {
                        // Reuse the subtype's orientation/size metadata,
                        // but fix even an older save's incorrect position.
                        prefabNodeOrientation[node.id] = recorded.orientation;
                    }
                    b9NodeBaselines[key] = new B9NodeData
                    {
                        position = configuredPosition,
                        original = configuredPosition,
                        orientation = prefabNodeOrientation[node.id],
                        size = prefabNodeSize[node.id]
                    };
                    continue;
                }
                b9ConfiguredStackNodes.Remove(node.id);
                if (onLoad && b9NodeBaselines.TryGetValue(key, out recorded))
                {
                    // Saved native coordinates always win on craft reload.
                    prefabNodePos[node.id] = recorded.position;
                    prefabNodeOrigPos[node.id] = recorded.original;
                    prefabNodeOrientation[node.id] = recorded.orientation;
                    prefabNodeSize[node.id] = recorded.size;
                    continue;
                }
                Vector3 expected = Vector3.Scale(native, total);
                Vector3 expectedOriginal = Vector3.Scale(nativeOriginal, total);
                int expectedSize = ScaledNodeSize(prefabNodeSize[node.id],
                    prefabNodeOrientation[node.id], total);
                bool ownFinalMorph = nodeHistory.WasWritten(node.id, node);
                bool b9Changed = !ownFinalMorph &&
                    ((expected - node.position).sqrMagnitude > 1e-6f ||
                    (expectedOriginal - node.originalPosition).sqrMagnitude > 1e-6f ||
                    expectedSize != node.size);
                // A legacy scaled craft has no saved B9 baseline. Its current
                // nodes may already be stretched; never capture them as raw.
                if (onLoad && alreadyStretched)
                {
                    continue;
                }

                if (b9Changed)
                {
                    // B9 may change ONLY originalPosition, node size, or
                    // orientation. The remaining live values may still be our
                    // morphed results: never learn those as a fresh B9 base.
                    var previous = nodeHistory.Find(node.id);
                    bool hadWritten = previous != null && previous.HasWritten;
                    prefabNodePos[node.id] = hadWritten &&
                        NodeGeometryHistory.Near(node.position, previous.WrittenPosition)
                        ? previous.NativePosition : node.position / BaseFactor;
                    prefabNodeOrigPos[node.id] = hadWritten &&
                        NodeGeometryHistory.Near(node.originalPosition, previous.WrittenOriginal)
                        ? previous.NativeOriginal : node.originalPosition / BaseFactor;
                    prefabNodeOrientation[node.id] = hadWritten &&
                        NodeGeometryHistory.Near(node.orientation, previous.WrittenOrientation)
                        ? previous.NativeOrientation : node.orientation;
                    prefabNodeSize[node.id] = hadWritten && node.size == previous.WrittenSize
                        ? previous.NativeSize : node.size;
                }
                b9NodeBaselines[key] = new B9NodeData
                {
                    position = prefabNodePos[node.id],
                    original = prefabNodeOrigPos[node.id],
                    orientation = prefabNodeOrientation[node.id],
                    size = prefabNodeSize[node.id]
                };
            }
            if (hasSrfNode && part.srfAttachNode != null)
            {
                var surface = part.srfAttachNode;
                string key = B9NodeKey(b9Signature, "$surface");
                B9NodeData recorded;
                if (onLoad && b9NodeBaselines.TryGetValue(key, out recorded))
                {
                    prefabSrfPos = recorded.position;
                    prefabSrfOrientation = recorded.orientation;
                    prefabSrfSize = recorded.size;
                    return;
                }
                if (onLoad && alreadyStretched)
                {
                    return;
                }

                Vector3 expected = Vector3.Scale(prefabSrfPos, total);
                if (!nodeHistory.WasWritten(NodeGeometryHistory.SurfaceId, surface) &&
                    ((expected - surface.position).sqrMagnitude > 1e-6f ||
                    ScaledNodeSize(prefabSrfSize, prefabSrfOrientation, total) != surface.size))
                {
                    var previous = nodeHistory.Find(
                        NodeGeometryHistory.SurfaceId);
                    bool hadWritten = previous != null && previous.HasWritten;
                    prefabSrfPos = hadWritten && NodeGeometryHistory.Near(
                        surface.position, previous.WrittenPosition)
                        ? previous.NativePosition : surface.position / BaseFactor;
                    prefabSrfOrientation = hadWritten && NodeGeometryHistory.Near(
                        surface.orientation, previous.WrittenOrientation)
                        ? previous.NativeOrientation : surface.orientation;
                    prefabSrfSize = hadWritten && surface.size == previous.WrittenSize
                        ? previous.NativeSize : surface.size;
                }
                b9NodeBaselines[key] = new B9NodeData
                {
                    position = prefabSrfPos,
                    original = prefabSrfPos,
                    orientation = prefabSrfOrientation,
                    size = prefabSrfSize
                };
            }
        }

        // Catches every other way the values can change (symmetry counterparts,
        // other mods, undo) and applies the geometry once.
        public void Update()
        {
            if (!initialized || model == null)
            {
                return;
            }
            // In-place reload/undo can restore only the label, with no axis
            // change to trigger the ordinary geometry application path.
            if (presetRestorePending && (Target - lastAcceptedScale).sqrMagnitude <= 1e-10f)
            {
                RestorePresetDisplay();
                RefreshPresetOptions();
            }
            ScalePresetsWindow.ProcessPendingFor(this);
            ScaleGizmo.UpdateFor(this);
            FaceMorphGizmo.UpdateFor(this);
            // Poll selected B9 subtype identities (including multiple B9
            // modules on one part). B9 can change resources, nodes, and other
            // module fields without emitting an OnPartResourceChanged event.
            if (b9Support != null)
            {
                string signature = b9Support.Signature;
                if (!string.Equals(signature, b9Signature, StringComparison.Ordinal))
                {
                    ScaleDebug.Change(part, "B9", "subtype", b9Signature, signature);
                    b9Signature = signature;
                    b9SubtypeChangePending = true;
                    b9SubtypeChangedFrame = Time.frameCount;
                    resourceCheckPending = true;
                }
                if (b9SubtypeChangePending && Time.frameCount > b9SubtypeChangedFrame)
                {
                    OnB9SubtypeChanged();
                }
            }
            if (fuelSwitchSupport != null)
            {
                string signature = fuelSwitchSupport.Signature;
                if (!string.Equals(signature, fuelSwitchSignature, StringComparison.Ordinal))
                {
                    ScaleDebug.Change(part, "fuel switch", "configuration",
                        fuelSwitchSignature, signature);
                    fuelSwitchSignature = signature;
                    fuelSwitchChangePending = true;
                    fuelSwitchChangedFrame = Time.frameCount;
                    resourceCheckPending = true;
                }
                if (fuelSwitchChangePending && Time.frameCount > fuelSwitchChangedFrame)
                {
                    OnFuelSwitchChanged();
                }
            }
            // B9 may recreate the selected subtype's PartResource during its
            // own Start or on a later subtype update, after we scaled the tank.
            // Recheck only B9-managed resources, at a low frequency; do not
            // invoke B9.UpdateVolume in flight (it zeroes fuel amounts).
            if (b9Support != null && !b9SubtypeChangePending &&
                Time.realtimeSinceStartup >= nextB9CapacityRecheck)
            {
                nextB9CapacityRecheck = Time.realtimeSinceStartup + 0.75f +
                    (part.GetInstanceID() & 7) * 0.04f;
                if (b9Support.ReconcileManagedCapacities(part))
                {
                    resourceDisplayDirty = true;
                    if (HighLogic.LoadedSceneIsEditor && part.PartActionWindow != null)
                    {
                        part.PartActionWindow.displayDirty = true;
                    }
                }
            }
            // A late MFT OnStart or tank-type change can restore its native
            // volume. Recheck the physical volume without touching a correct
            // tank or rerunning its allocation logic every frame.
            if (mftVolumeSupport != null && !fuelSwitchChangePending &&
                Time.realtimeSinceStartup >= nextMFTVolumeCheck)
            {
                nextMFTVolumeCheck = Time.realtimeSinceStartup + 1.25f +
                    (part.GetInstanceID() & 7) * 0.04f;
                if (mftVolumeSupport.Apply(part, StretchVolumeFactor,
                    Math.Pow(BaseFactor, 3d), HighLogic.LoadedSceneIsEditor))
                {
                    resourceDisplayDirty = true;
                    resourceCheckPending = true;
                }
            }
            visualEffects?.Update();
            // In flight the stock resource controls can retain their initial
            // prefab maxAmount even though the PartResource holds the correct
            // stretched capacity. Rebuild the resource UI once, after the
            // flight PAW exists, instead of leaving it with a stale upper limit.
            if (HighLogic.LoadedSceneIsFlight)
            {
                RefreshFlightResourceDisplay();
                // Some modules restore their native nodes AFTER OnStartFinished.
                // Repair the first 120 frames without moving loaded vessels.
                if (Time.frameCount - geometryInitializedFrame < 120 &&
                    Time.frameCount >= nextGeometryCheckFrame)
                {
                    nextGeometryCheckFrame = Time.frameCount + 8;
                    RetryFlightProceduralState();
                    if (stockServo != null)
                    {
                        RepairStockServoNodes();
                    }

                    if ((stockServo == null && nodeHistory.ChangedExternally(part)) ||
                        (((Target - Vector3.one).sqrMagnitude > 1e-10f || HasFaceMorph) &&
                         (CurrentScale() - Target).sqrMagnitude > 1e-10f))
                    {
                        Apply(false, false, false, NodeApplyReason.Foreign);
                    }
                }
                return;
            }
            if (!HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            if (stockServo != null && NeedsStockServoRecovery &&
                Time.frameCount >= nextGeometryCheckFrame &&
                (Time.frameCount - geometryInitializedFrame < 150 || nodeHistory.ChangedExternally(part)))
            {
                RepairStockServoNodes();
            }

            AttachmentLoadFix.Poll();
            if (lockAxes != lastLoggedLockAxes)
            {
                ScaleDebug.Change(part, "ui", "Lock proportions", lastLoggedLockAxes, lockAxes);
                lastLoggedLockAxes = lockAxes;
            }

            // OnStart can precede KSP's editor-event initialization.
            // Retry only until the single shared listener is registered.
            if (!editorShipListenerRegistered || !editorPlacedListenerRegistered)
            {
                EnsureEditorListener();
            }

            if (resourceDisplayDirty)
            {
                resourceDisplayDirty = false;
                if (part.PartActionWindow != null)
                {
                    part.PartActionWindow.displayDirty = true;
                }
            }

            if (matchNodeSizes != MatchNodeSizesGlobal)
            {
                matchNodeSizes = MatchNodeSizesGlobal;
                var matchControl = Fields["matchNodeSizes"].uiControlEditor;
                if (matchControl != null && matchControl.partActionItem != null)
                {
                    matchControl.partActionItem.UpdateItem();
                }
            }
            if (matchAttachedFaces != MatchAttachedFacesGlobal)
            {
                matchAttachedFaces = MatchAttachedFacesGlobal;
                var faceControl = Fields["matchAttachedFaces"].uiControlEditor;
                if (faceControl != null && faceControl.partActionItem != null)
                {
                    faceControl.partActionItem.UpdateItem();
                }
            }
            if (copyAttachedMorphSteps != CopyAttachedMorphStepsGlobal)
            {
                copyAttachedMorphSteps = CopyAttachedMorphStepsGlobal;
                var copyControl = Fields["copyAttachedMorphSteps"].uiControlEditor;
                if (copyControl != null && copyControl.partActionItem != null)
                {
                    copyControl.partActionItem.UpdateItem();
                }
            }
            CheckForNewStackAttachment();
            if (scaleChildren != ScaleChildrenGlobal)
            {
                scaleChildren = ScaleChildrenGlobal;
                var c = Fields["scaleChildren"].uiControlEditor;
                if (c != null && c.partActionItem != null)
                {
                    c.partActionItem.UpdateItem();
                }
            }
            // Geometry changes from our own controls apply immediately. This
            // staggered check only catches edits from other mods / undo.
            if (Time.frameCount >= nextGeometryCheckFrame)
            {
                nextGeometryCheckFrame = Time.frameCount + 12 + (part.GetInstanceID() & 7);
                if (!Mathf.Approximately(BaseFactor, lastBase))
                {
                    AfterTweakScale();
                }
                else if (stockServo == null && nodeHistory.ChangedExternally(part))
                {
                    // Check foreign nodes BEFORE model-scale recovery: a
                    // variant may replace the model and nodes together.
                    bool moveForeign = Time.frameCount - geometryInitializedFrame > 30;
                    if (b9Support != null)
                    {
                        RefreshB9NodeBaselines();
                    }

                    Apply(moveForeign, moveForeign, moveForeign, NodeApplyReason.Foreign);
                }
                else if (((Target - Vector3.one).sqrMagnitude > 1e-10f || HasFaceMorph) &&
                         (CurrentScale() - Target).sqrMagnitude > 1e-10f)
                {
                    // Model-only reset: rebuild from the trusted native
                    // baselines without adopting already-stretched nodes.
                    bool moveForeign = Time.frameCount - geometryInitializedFrame > 30;
                    Apply(moveForeign, moveForeign, moveForeign, NodeApplyReason.Load);
                }
                else if (exponentScaler != null)
                {
                    exponentScaler.Apply(scaleX, scaleY, scaleZ);
                    if (crewCapacityScaling != null && crewCapacityScaling.Apply(StretchVolumeFactor))
                    {
                        FireEditorShipModified();
                    }

                    dockingPorts?.Apply(Target * BaseFactor, b9Support != null);
                }
            }
            // Resource events drive ordinary updates. A slower compatibility
            // scan remains for silent fuel switchers, with no full traversal
            // of stock tanks unless explicitly enabled in Settings.cfg.
            bool compatibilityScan = hasDynamicResourceProvider ||
                Settings.CheckAllResourcesPeriodically;
            if (resourceCheckPending ||
                (compatibilityScan && Time.realtimeSinceStartup >= nextResourceCheckTime))
            {
                resourceCheckPending = false;
                nextResourceCheckTime = Time.realtimeSinceStartup +
                    Settings.ResourceFallbackSeconds + (part.GetInstanceID() & 31) * 0.05f;
                ApplyResourceScaling(false);
            }
        }

        private void RefreshFlightResourceDisplay()
        {
            if (!resourceDisplayDirty || part == null || part.PartActionWindow == null ||
                !part.PartActionWindow.gameObject.activeInHierarchy)
            {
                return;
            }

            resourceDisplayDirty = false;
            try
            {
                part.PartActionWindow.displayDirty = true;
                // Unlike ordinary field edits, resized PartResource controls
                // can cache the original slider/capacity bounds in flight.
                // Refresh only on a capacity change, never on fuel consumption.
                MonoUtilities.RefreshPartContextWindow(part);
            }
            catch (Exception e)
            {
                Log.Warning("Failed to refresh flight resource display: " + e.Message);
            }
        }

        // A single new-parent transition handles BOTH independent connection
        // helpers. Loaded craft are seeded as already attached in OnStart;
        // node references may require several editor frames to become valid.
        private void CheckForNewStackAttachment()
        {
            if (!HighLogic.LoadedSceneIsEditor || part == null)
            {
                return;
            }

            if (!nodeAttachWatcher.Observe(part.parent) || !initialized)
            {
                return;
            }

            if ((!MatchNodeSizesGlobal && !MatchAttachedFacesGlobal) ||
                !string.IsNullOrEmpty(restrictedReason))
            {
                nodeAttachWatcher.Complete();
                return;
            }
            // On the placed event KSP may not have finished starting the
            // parent module or filling attachment-node references yet.
            if (MatchAttachedFacesGlobal && part.parent != null)
            {
                var parentMorph =
                    part.parent.FindModuleImplementing<ModulePartSculptor>();
                if (parentMorph != null && !parentMorph.initialized)
                {
                    nodeAttachWatcher.Retry();
                    return;
                }
            }
            AttachNode source, destination;
            if (!FindConnectionNodes(part.parent, out source, out destination))
            {
                nodeAttachWatcher.Retry();
                return;
            }
            nodeAttachWatcher.Complete(); // Never repeatedly reshape this join.
            if (MatchNodeSizesGlobal)
            {
                MatchNewStackNodeSize(source, destination);
            }

            if (MatchAttachedFacesGlobal)
            {
                MatchNewStackFace(source, destination);
            }
        }

        private void MatchNewStackNodeSize(AttachNode source, AttachNode destination)
        {
            float desiredDiameter = (float)EffectiveNodeDiameter(part.parent, destination);
            float currentDiameter = (float)EffectiveNodeDiameter(part, source);
            if (!(desiredDiameter > 0f && currentDiameter > 0f))
            {
                return;
            }

            double ratio = desiredDiameter / currentDiameter;
            if (ratio < 1.005d && ratio > 0.995d)
            {
                return;
            }

            var multiplier = ScaleMath.NodeMatchMultipliers(
                source.orientation.x, source.orientation.y, source.orientation.z,
                desiredDiameter, currentDiameter);
            var before = Target;
            if (WheelProportionsRequired)
            {
                var uniform = ScaleMath.GizmoAxes(before.x, before.y, before.z,
                    0, before.x * ratio, true, Settings.MinScale, Settings.MaxScale);
                scaleX = (float)uniform.X;
                scaleY = (float)uniform.Y;
                scaleZ = (float)uniform.Z;
            }
            else
            {
                scaleX = Clamp((float)(before.x * multiplier.X));
                scaleY = Clamp((float)(before.y * multiplier.Y));
                scaleZ = Clamp((float)(before.z * multiplier.Z));
            }
            if ((Target - before).sqrMagnitude < 1e-10f)
            {
                return;
            }

            ScaleDebug.Info(part, "node match", "attached to " + part.parent.name +
                "; target diameter=" + ScaleDebug.Format(desiredDiameter) +
                "; original diameter=" + ScaleDebug.Format(currentDiameter) +
                "; requested axes=" + ScaleDebug.Format(Target));
            // Same Career/safety validation and symmetry propagation as PAW.
            CommitChange(before, null);
        }

        // Use the same safe implementation for automatic placement and the
        // explicit PAW retry. An unmatched part should not require being
        // picked up and placed again after its parent has finished loading.
        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Match_face_to_parent_now",
            groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void MatchFaceToParentNow()
        {
            if (IgnoreKerbalOrFlag)
            {
                return;
            }

            if (!HighLogic.LoadedSceneIsEditor || part == null)
            {
                return;
            }

            AttachNode source, destination;
            string reason;
            if (!FindConnectionNodes(part.parent, out source, out destination))
            {
                reason = "No stack-node attachment to a parent";
            }
            else
            {
                MatchNewStackFace(source, destination, out reason);
            }

            PartSculptorScreenMessages.Post(part, "PartSculptor: " + reason,
                Settings.screenMessageTime, ScreenMessageStyle.UPPER_CENTER, "MatchFaceToParentNow");
        }

        private void MatchNewStackFace(AttachNode source, AttachNode destination)
        {
            string status;
            MatchNewStackFace(source, destination, out status);
        }

        // Placement and the manual PAW action match the child to its parent.
        // Live face drags use the same fitter with either member as the source.
        private bool MatchNewStackFace(AttachNode source, AttachNode destination,
            out string status)
        {
            var parentMorph = part.parent?.FindModuleImplementing<ModulePartSculptor>();
            bool matched = MatchFaceFromNeighbor(parentMorph, source, destination,
                out status, true);
            if (matched && status != "Attached face already matches")
            {
                FireEditorShipModified();
            }

            return matched;
        }

        // Match just THIS part's connected end to one of the neighboring
        // part's ends. Do not reshape the source or our opposite face. During
        // live edits, allow the source face to return to identity (undo/reset).
        // All actual mesh, node, and collider updates go through SetMorphFaces.
        private bool MatchFaceFromNeighbor(ModulePartSculptor parentMorph,
            AttachNode source, AttachNode destination, out string status,
            bool requireMorphedSource)
        {
            status = "Face matching unavailable";
            if (parentMorph == null || !parentMorph.initialized)
            {
                status = "Connected part has no initialized PartSculptor module";
                return false;
            }
            if (requireMorphedSource && !parentMorph.HasFaceMorph)
            {
                status = "Parent has no morphed face";
                return false;
            }
            if (!CanEditGeometry)
            {
                status = "This part cannot be edited here";
                return false;
            }
            if (!parentMorph.EnsureFaceMorph())
            {
                status = "Parent geometry: " + parentMorph.FaceMorphFailure;
                return false;
            }
            if (!EnsureFaceMorph())
            {
                status = "Child geometry: " + FaceMorphFailure;
                return false;
            }
            int parentFace, childFace;
            Vector3 nativeNode;
            if (!parentMorph.faceMorph.TryGetEndFace(destination, out parentFace) ||
                !faceMorph.TryGetEndFace(source, out childFace) ||
                !faceMorph.TryGetNativeNodePosition(source, out nativeNode))
            {
                status = "Connection is not between compatible end-face stack nodes";
                return false;
            }

            var parentBottom = parentMorph.GetMorphFace(0);
            var parentTop = parentMorph.GetMorphFace(1);
            MorphPoint[] corners = new MorphPoint[4];
            for (int i = 0; i < 4; ++i)
            {
                var parentCorner = parentMorph.faceMorph.Corner(parentFace, i,
                    parentBottom, parentTop);
                var world = parentMorph.part.transform.TransformPoint(parentCorner);
                var local = part.transform.InverseTransformPoint(world) - source.position;
                corners[i] = new MorphPoint(local.x, local.y, local.z);
            }
            MorphFace low = GetMorphFace(0), high = GetMorphFace(1);
            Vector3 min = faceMorph.Min, max = faceMorph.Max;
            AttachmentFaceShape fitted;
            double error;
            if (!FaceAttachmentMatchCore.TryFit(corners,
                new MorphPoint(min.x, min.y, min.z),
                new MorphPoint(max.x, max.y, max.z),
                new MorphPoint(nativeNode.x, nativeNode.y, nativeNode.z),
                childFace, ToMatchShape(low), ToMatchShape(high),
                out fitted, out error, true, Settings.MaxFaceTilt))
            {
                status = "Face shape cannot safely fit this join";
                if (error != double.MaxValue)
                {
                    status += " (corner error " +
                        error.ToString("0.###", CultureInfo.InvariantCulture) + " m)";
                }

                ScaleDebug.Info(part, "face match", "skipped " + parentMorph.part.name +
                    ": " + status);
                return false;
            }
            MorphFace matched = new MorphFace((float)fitted.Width, (float)fitted.Depth,
                (float)fitted.TiltX, (float)fitted.TiltZ,
                (float)fitted.OffsetX, (float)fitted.OffsetZ);
            var old = childFace == 0 ? low : high;
            if (!MorphFacesDiffer(old, matched))
            {
                status = "Attached face already matches";
                return true;
            }
            if (childFace == 0)
            {
                low = matched;
            }
            else
            {
                high = matched;
            }
            // SetMorphFaces validates Career and volume limits, and updates
            // symmetry, attachment nodes, meshes, colliders and resources.
            // Never propagate this connected update a second time: it would
            // bounce between the two parts (or through their symmetry copies).
            // Live updates touch only this neighbor: each of the source's
            // symmetry copies will fit its own neighbor separately, preserving
            // their independently morphed opposite faces.
            SetMorphFaces(low, high, false, false, requireMorphedSource);
            var actual = GetMorphFace(childFace);
            if (MorphFacesDiffer(actual, matched))
            {
                status = "Face match rejected by size limits or symmetry";
                ScaleDebug.Info(part, "face match", status);
                return false;
            }
            status = "Attached " + (childFace == 0 ? "bottom" : "top") +
                " face matched";
            if (error > 0.001d)
            {
                status += " (closest fit; " +
                    error.ToString("0.###", CultureInfo.InvariantCulture) + " m corner error)";
            }

            ScaleDebug.Info(part, "face match", status + " to " + parentMorph.part.name);
            return true;
        }

        private static AttachmentFaceShape ToMatchShape(MorphFace face)
        {
            return new AttachmentFaceShape(face.Width, face.Depth,
                face.TiltX, face.TiltZ, face.OffsetX, face.OffsetZ);
        }

        // Prefer actual node connection references rather than guessing based
        // on node labels (top/bottom are not reliable for rotated parts).
        private bool FindConnectionNodes(Part parent, out AttachNode source, out AttachNode destination)
        {
            source = null;
            destination = null;
            if (parent == null)
            {
                return false;
            }

            foreach (var node in part.attachNodes)
            {
                if (node != null && !string.IsNullOrEmpty(node.id) &&
                    node.attachedPart == parent)
                {
                    source = node;
                    break;
                }
            }
            if (source == null)
            {
                return false; // Skip surface-attached parts.
            }

            float shortest = float.MaxValue;
            var sourceWorld = part.transform.TransformPoint(source.position);
            foreach (var node in parent.attachNodes)
            {
                if (node == null || node.attachedPart != part)
                {
                    continue;
                }

                float sqDistance = (parent.transform.TransformPoint(node.position) -
                    sourceWorld).sqrMagnitude;
                if (sqDistance < shortest)
                {
                    shortest = sqDistance;
                    destination = node;
                }
            }
            return destination != null;
        }

        private double EffectiveNodeDiameter(Part owner, AttachNode node)
        {
            if (owner == null || node == null)
            {
                return 0d;
            }

            var scaler = owner.FindModuleImplementing<ModulePartSculptor>();
            if (scaler == null || !scaler.initialized)
            {
                return ScaleMath.NominalNodeDiameter(node.size);
            }

            int originalTier;
            Vector3 normal;
            if (!scaler.prefabNodeSize.TryGetValue(node.id, out originalTier) ||
                !scaler.prefabNodeOrientation.TryGetValue(node.id, out normal))
            {
                return ScaleMath.NominalNodeDiameter(node.size);
            }

            var axes = scaler.Target * scaler.BaseFactor;
            return ScaleMath.NodeDiameter(originalTier, normal.x, normal.y, normal.z,
                axes.x, axes.y, axes.z);
        }

        // ------------------------------------------------------------------ mass / cost / resources

        private double StretchVolumeFactor => (double)scaleX * scaleY * scaleZ *
                FaceMorphMath.VolumeFactor(GetMorphFace(0), GetMorphFace(1)) *
                ProceduralMeshBuilder.VolumeFactor(proceduralRings) * proceduralVertexVolumeFactor;

        private double ExponentFactor(double exponent)
        {
            // Cubic-root equivalent linear stretch. Uniform (s,s,s) exactly
            // reproduces TweakScale's s^exponent behavior.
            return ScaleMath.ExponentFactor(StretchVolumeFactor, exponent);
        }


        // KSP supplies a MASS MODIFIER, not the finished mass. Never use a
        // previously scaled Part.mass (or a mass modifier that may already
        // incorporate the stretch) as our unscaled reference. In particular,
        // multiplying the sum of other modules' dynamic mass modifiers by the
        // PartSculptor factor causes a feedback loop on fuel-switching tanks.
        // The part prefab's dry mass is stable across PAW edits and reloads.
        private float NativeDryMass(float fallbackMass)
        {
            var prefab = part != null && part.partInfo != null ?
                part.partInfo.partPrefab : null;
            return prefab != null ? prefab.mass : fallbackMass;
        }

        // The uniform TweakScale module (if present) owns its own mass delta.
        // PartSculptor multiplies the part's TweakScale-adjusted *base* mass,
        // not unrelated IPartMassModifier deltas, which may already be scaled.
        // Always query TweakScale using the ORIGINAL part mass, not part.mass.
        private float TweakScaleMassAdjustment(float nativeMass, ModifierStagingSituation sit,
            bool logDebug = true)
        {
            if (tsModule == null || !tsModule.isEnabled)
            {
                return 0f;
            }

            IPartMassModifier modifier = tsModule as IPartMassModifier;
            if (modifier == null)
            {
                return 0f;
            }

            try
            {
                float delta = modifier.GetModuleMass(nativeMass, sit);
                if (logDebug && ScaleDebug.Enabled)
                {
                    ScaleDebug.Computed(tsModule, part, "mass", "TweakScale modifier", delta,
                        "native=" + ScaleDebug.Format(nativeMass));
                }

                return delta;
            }
            catch (Exception ex)
            {
                Log.Warning("TweakScale mass modifier failed on " +
                    part.name + ": " + ex.Message);
                return 0f;
            }
        }

        // Absolute target for the mass portion owned by the base part and
        // TweakScale. Other modules' modifiers are deliberately left additive.
        private double ScaledDryMassTarget(float nativeMass, ModifierStagingSituation sit)
        {
            return (nativeMass + TweakScaleMassAdjustment(nativeMass, sit)) *
                ExponentFactor(exponentScaler != null ? exponentScaler.MassExponent : 3d);
        }

        // Used for the PAW display. AvailablePart.cost includes the cost of
        // the prefab's initially-filled resources, so subtract those to show
        // dry cost rather than accidentally charging for fuel twice.
        // GetModuleCost uses the game's supplied defaultCost instead.
        private float BaseDryCost(float fallbackCost)
        {
            if (part == null || part.partInfo == null)
            {
                return fallbackCost;
            }

            double dryCost = part.partInfo.cost;
            var prefab = part.partInfo.partPrefab;
            if (prefab != null && prefab.Resources != null)
            {
                foreach (var resource in prefab.Resources)
                {
                    if (resource != null && resource.info != null)
                    {
                        dryCost -= resource.amount * resource.info.unitCost;
                    }
                }
            }
            return (float)dryCost;
        }

        // Same rule as mass: TweakScale's dry-cost delta is part of the
        // stretchable base, while other modules' potentially dynamic cost
        // adjustments remain additive and are never multiplied repeatedly.
        private float TweakScaleCostAdjustment(float nativeCost, ModifierStagingSituation sit)
        {
            if (tsModule == null || !tsModule.isEnabled)
            {
                return 0f;
            }

            IPartCostModifier modifier = tsModule as IPartCostModifier;
            if (modifier == null)
            {
                return 0f;
            }

            try
            {
                float delta = modifier.GetModuleCost(nativeCost, sit);
                if (ScaleDebug.Enabled)
                {
                    ScaleDebug.Computed(tsModule, part, "cost", "TweakScale modifier", delta,
                        "native=" + ScaleDebug.Format(nativeCost));
                }

                return delta;
            }
            catch (Exception ex)
            {
                Log.Warning("TweakScale cost modifier failed on " +
                    part.name + ": " + ex.Message);
                return 0f;
            }
        }

        private bool calculatingMass;
        private bool calculatingCost;

        private float OtherMassAdjustments(float baseMass, ModifierStagingSituation sit)
        {
            if (calculatingMass || part == null)
            {
                return 0f;
            }

            calculatingMass = true;
            float total = 0f;
            try
            {
                foreach (var module in part.Modules)
                {
                    if (module == this || module == tsModule || !module.isEnabled)
                    {
                        continue;
                    }

                    IPartMassModifier modifier = module as IPartMassModifier;
                    if (modifier != null)
                    {
                        try
                        {
                            float contribution = modifier.GetModuleMass(baseMass, sit);
                            total += contribution;
                            if (ScaleDebug.Enabled)
                            {
                                ScaleDebug.Computed(module, part, "mass", "external module " +
                                    module.moduleName, contribution,
                                    "base=" + ScaleDebug.Format(baseMass));
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.Warning("Mass modifier failed on " +
                                module.moduleName + ": " + ex.Message);
                        }
                    }
                }
            }
            finally { calculatingMass = false; }
            return total;
        }

        private float OtherCostAdjustments(float baseCost, ModifierStagingSituation sit)
        {
            if (calculatingCost || part == null)
            {
                return 0f;
            }

            calculatingCost = true;
            float total = 0f;
            try
            {
                foreach (var module in part.Modules)
                {
                    if (module == this || module == tsModule || !module.isEnabled)
                    {
                        continue;
                    }

                    IPartCostModifier modifier = module as IPartCostModifier;
                    if (modifier != null)
                    {
                        try
                        {
                            float contribution = modifier.GetModuleCost(baseCost, sit);
                            total += contribution;
                            if (ScaleDebug.Enabled)
                            {
                                ScaleDebug.Computed(module, part, "cost", "external module " +
                                    module.moduleName, contribution,
                                    "base=" + ScaleDebug.Format(baseCost));
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.Warning("Cost modifier failed on " +
                                module.moduleName + ": " + ex.Message);
                        }
                    }
                }
            }
            finally { calculatingCost = false; }
            return total;
        }

        // B9's baseVolume already changes its live volume-derived mass/cost.
        // Apply only the remainder needed to reach the original-value exponent
        // target, including fixed subtype addedMass and addedCost.
        private double FuelSwitchExtraMass(float nativeMass, ModifierStagingSituation sit)
        {
            return fuelSwitchSupport == null ? 0d :
                fuelSwitchSupport.NativeMass(nativeMass, sit) *
                (ExponentFactor(exponentScaler != null ? exponentScaler.MassExponent : 3d) - 1d);
        }

        private double FuelSwitchExtraCost(float nativeCost, ModifierStagingSituation sit)
        {
            return fuelSwitchSupport == null ? 0d :
                fuelSwitchSupport.NativeCost(nativeCost, sit) *
                (ExponentFactor(exponentScaler != null ? exponentScaler.CostExponent : 3d) - 1d);
        }

        private double B9ExtraMass(float nativeMass, ModifierStagingSituation sit)
        {
            return b9Support == null ? 0d : b9Support.ExtraMass(nativeMass, sit,
                ExponentFactor(exponentScaler != null ? exponentScaler.MassExponent : 3d));
        }

        private double B9ExtraCost(float nativeCost, ModifierStagingSituation sit)
        {
            return b9Support == null ? 0d : b9Support.ExtraCost(nativeCost, sit,
                ExponentFactor(exponentScaler != null ? exponentScaler.CostExponent : 3d));
        }

        public float GetModuleMass(float defaultMass, ModifierStagingSituation sit)
        {
            if (IgnoreKerbalOrFlag || UntouchedFlightPart)
            {
                return 0f;
            }
            // KSP adds each IPartMassModifier delta to the base mass supplied
            // to THAT query (including VesselDeltaV staging snapshots). Reach
            // the prefab-anchored target without sampling the live part.mass.
            // Other module deltas remain additive and unscaled.
            float nativeMass = NativeDryMass(defaultMass);
            // KSP queries this frequently; avoid ScaleDebug calls on this path,
            // including the TweakScale mass adjustment helper.
            double tweakDelta = TweakScaleMassAdjustment(nativeMass, sit, false);
            // Use the mass BASE supplied for this individual KSP mass query.
            // In particular, VesselDeltaV can evaluate staging snapshots whose
            // defaultMass differs from the live part.mass. Subtracting live
            // part.mass here would make the combined simulator mass oscillate
            // between the snapshots despite an unchanged vessel.
            double target = (nativeMass + tweakDelta) * ExponentFactor(
                exponentScaler != null ? exponentScaler.MassExponent : 3d);
            double delta = ScaleMath.MassModifierDelta(defaultMass, target, tweakDelta,
                B9ExtraMass(nativeMass, sit), FuelSwitchExtraMass(nativeMass, sit));
            float result = !double.IsNaN(delta) && !double.IsInfinity(delta) &&
                Math.Abs(delta) <= float.MaxValue ? (float)delta : 0f;
            return result;
        }

        public ModifierChangeWhen GetModuleMassChangeWhen()
        {
            return ModifierChangeWhen.CONSTANTLY;
        }

        public float GetModuleCost(float defaultCost, ModifierStagingSituation sit)
        {
            if (IgnoreKerbalOrFlag || UntouchedFlightPart)
            {
                return 0f;
            }
            // Anchor dry cost to the prefab, not to a possibly already-scaled
            // value returned by KSP or a dynamic part-cost modifier. Leave
            // other modules' cost deltas additive, just as for dry mass.
            double nativeCost = BaseDryCost(defaultCost);
            double tweakDelta = TweakScaleCostAdjustment((float)nativeCost, sit);
            double target = (nativeCost + tweakDelta) * ExponentFactor(
                exponentScaler != null ? exponentScaler.CostExponent : 3d);
            double delta = target - defaultCost - tweakDelta + B9ExtraCost((float)nativeCost, sit) +
                FuelSwitchExtraCost((float)nativeCost, sit);
            float result = !double.IsNaN(delta) && !double.IsInfinity(delta) &&
                Math.Abs(delta) <= float.MaxValue ? (float)delta : 0f;
            if (ScaleDebug.Enabled)
            {
                ScaleDebug.Computed(this, part, "cost", "KSP cost modifier delta", result,
                    "native=" + ScaleDebug.Format(nativeCost) +
                    "; defaultCost=" + ScaleDebug.Format(defaultCost) +
                    "; TweakScale delta=" + ScaleDebug.Format(tweakDelta) +
                    "; target=" + ScaleDebug.Format(target) +
                    "; exponent=" + ScaleDebug.Format(exponentScaler != null ? exponentScaler.CostExponent : 3d));
            }

            return result;
        }

        public ModifierChangeWhen GetModuleCostChangeWhen()
        {
            return ModifierChangeWhen.CONSTANTLY;
        }

        private static bool AlmostEqual(double a, double b)
        {
            return Math.Abs(a - b) <= Math.Max(1e-7d, Math.Max(Math.Abs(a), Math.Abs(b)) * 1e-7d);
        }

        // Scales standard PartResource storage. If a tank-switch module replaces
        // a resource or rewrites a capacity, adopt the new capacity as the native
        // value, then apply ONLY our non-uniform stretch. This avoids fighting
        // with third-party fuel selection, while keeping half-full tanks half-full.
        private void ApplyResourceScaling(bool notifyEditorShip = false)
        {
            if (part == null || part.Resources == null)
            {
                return;
            }
            // Never race B9's own resource/node/field updates during a switch.
            if (b9SubtypeChangePending || fuelSwitchChangePending)
            {
                return;
            }

            double tweakVolume = Math.Pow(BaseFactor, 3d);
            // The TweakScale module owns the uniform factor; we apply only the
            // independent PartSculptor exponent on top of its capacities.
            if (exponentScaler != null && !exponentScaler.ScaleResources)
            {
                return;
            }

            double stretch = ExponentFactor(exponentScaler != null ?
                exponentScaler.CapacityExponent : 3d);
            double totalVolume = tweakVolume * stretch;
            if (!Valid(totalVolume) || !Valid(stretch))
            {
                return;
            }

            if (mftVolumeSupport != null)
            {
                // ModuleFuelTanks manages allocated fuel and utilization. Its
                // ChangeVolume callback updates these capacities; applying
                // stock resource multipliers as well would double-scale them.
                lastAppliedResourceVolume = totalVolume;
                resourcesInitialized = true;
                UpdateCalculatedValues();
                return;
            }

            double oldTotalVolume = Valid(lastAppliedResourceVolume) ?
                lastAppliedResourceVolume : 1d;
            bool changed = false;
            bool structureChanged = false;
            HashSet<PartResource> current = new HashSet<PartResource>();
            foreach (var resource in part.Resources)
            {
                if (resource == null || string.IsNullOrEmpty(resource.resourceName) ||
                    !Valid(resource.maxAmount))
                {
                    continue;
                }
                // B9's baseVolume and UpdateVolume now control B9 tank resources.
                // Scaling maxAmount again here would apply the volume twice.
                if (b9Support != null &&
                    b9Support.OwnsScaledResource(resource.resourceName))
                {
                    continue;
                }

                current.Add(resource);
                ResourceScaleData data;
                if (!liveResourceScale.TryGetValue(resource, out data))
                {
                    // On a loaded craft, capacities may already include our
                    // saved multiplier. Saved per-resource bases disambiguate
                    // those values from fuel-switcher capacities.
                    double baseline;
                    double saved;
                    double prefab;
                    if (!hasDynamicResourceProvider &&
                        savedResourceBases.TryGetValue(resource.resourceName, out saved))
                    {
                        baseline = saved; // unchanged stock tank, even if KSP rewrote maxAmount
                    }
                    else if (!hasDynamicResourceProvider &&
                        prefabResourceCapacity.TryGetValue(resource.resourceName, out prefab))
                    {
                        baseline = prefab; // never infer stock tank baseline from scaled capacity
                    }
                    else if (savedResourceBases.TryGetValue(resource.resourceName, out saved) &&
                        AlmostEqual(resource.maxAmount, saved * oldTotalVolume))
                    {
                        baseline = saved;
                    }
                    else if (prefabResourceCapacity.TryGetValue(resource.resourceName, out prefab) &&
                        AlmostEqual(resource.maxAmount, prefab * oldTotalVolume))
                    {
                        baseline = prefab;
                    }
                    else if (prefabResourceCapacity.TryGetValue(resource.resourceName, out prefab) &&
                        (AlmostEqual(resource.maxAmount, prefab * tweakVolume) ||
                         AlmostEqual(resource.maxAmount, prefab * totalVolume)))
                    {
                        baseline = prefab; // also recovers old crafts without saved bases
                    }
                    else if (!resourcesInitialized && oldTotalVolume > 1.000001d &&
                        savedResourceBases.Count == 0)
                    {
                        baseline = resource.maxAmount / oldTotalVolume; // legacy craft
                    }
                    else
                    {
                        baseline = resource.maxAmount / tweakVolume; // new/switcher resource
                    }

                    // Prefer the exact native baseline for this B9 subtype.
                    // Saved legacy baselines are still a fallback for pre-B9
                    // integration craft files. Do not adopt an already scaled
                    // capacity when reopening a craft.
                    if (b9Support != null)
                    {
                        double cached;
                        if (b9ResourceBaselines.TryGetValue(
                            B9PartSwitchSupport.ResourceKey(b9Signature, resource.resourceName),
                            out cached) && Valid(cached))
                        {
                            baseline = cached;
                        }
                    }
                    if (fuelSwitchSupport != null)
                    {
                        double stored;
                        if (fuelSwitchResourceBases.TryGetValue(
                            FuelSwitchSupport.Key(FuelSwitchKeySignature(), resource.resourceName),
                            out stored) && FuelSwitchMath.FinitePositive(stored))
                        {
                            baseline = stored;
                        }
                    }
                    data = new ResourceScaleData
                    {
                        resource = resource,
                        name = resource.resourceName,
                        nativeCapacity = baseline,
                        lastWrittenCapacity = resource.maxAmount
                    };
                    liveResourceScale.Add(resource, data);
                    if (fuelSwitchSupport != null && FuelSwitchMath.FinitePositive(data.nativeCapacity))
                    {
                        fuelSwitchResourceBases[FuelSwitchSupport.Key(
                            FuelSwitchKeySignature(), data.name)] = data.nativeCapacity;
                    }

                    if (b9Support != null && Valid(data.nativeCapacity))
                    {
                        b9ResourceBaselines[B9PartSwitchSupport.ResourceKey(
                            b9Signature, data.name)] = data.nativeCapacity;
                    }

                    if (ScaleDebug.Enabled)
                    {
                        ScaleDebug.Info(part, "resource", resource.resourceName +
                        " baseline captured=" + ScaleDebug.Format(baseline) +
                        "; live capacity=" + ScaleDebug.Format(resource.maxAmount) +
                        "; volume factor=" + ScaleDebug.Format(totalVolume));
                    }

                    structureChanged = true;
                }
                else if (data.name != resource.resourceName)
                {
                    // Some fuel switchers mutate an existing PartResource in-place.
                    string previousName = data.name;
                    double previousNative = data.nativeCapacity;
                    data.name = resource.resourceName;
                    double b9Replacement;
                    data.nativeCapacity = b9Support != null && b9ResourceBaselines.TryGetValue(
                        B9PartSwitchSupport.ResourceKey(b9Signature, data.name), out b9Replacement) ?
                        b9Replacement : resource.maxAmount / tweakVolume;
                    if (fuelSwitchSupport != null)
                    {
                        double stored;
                        bool found = fuelSwitchResourceBases.TryGetValue(
                            FuelSwitchSupport.Key(FuelSwitchKeySignature(), data.name), out stored);
                        data.nativeCapacity = FuelSwitchMath.NativeCapacity(resource.maxAmount,
                            tweakVolume, stored, found, stretch, previousNative, false);
                        fuelSwitchResourceBases[FuelSwitchSupport.Key(
                            FuelSwitchKeySignature(), data.name)] = data.nativeCapacity;
                    }
                    if (b9Support != null)
                    {
                        b9ResourceBaselines[B9PartSwitchSupport.ResourceKey(
                            b9Signature, data.name)] = data.nativeCapacity;
                    }

                    ScaleDebug.Info(part, "resource", "resource replaced " + previousName +
                        " -> " + data.name);
                    ScaleDebug.Change(part, "resource", data.name + ".nativeCapacity",
                        previousNative, data.nativeCapacity, "switcher change");
                    structureChanged = true;
                }
                else if (fuelSwitchSupport != null && fuelSwitchResourceRebasePending)
                {
                    // The same PartResource object may represent a different
                    // setup (and even the same named fuel with a new capacity).
                    // A mesh-only switch keeps the old baseline; a real tank
                    // switch rebases to that setup's saved/native capacity.
                    double stored;
                    bool found = fuelSwitchResourceBases.TryGetValue(
                        FuelSwitchSupport.Key(FuelSwitchKeySignature(), data.name), out stored);
                    bool unchanged = AlmostEqual(resource.maxAmount, data.lastWrittenCapacity);
                    data.nativeCapacity = FuelSwitchMath.NativeCapacity(resource.maxAmount,
                        tweakVolume, stored, found, stretch, data.nativeCapacity, unchanged);
                    fuelSwitchResourceBases[FuelSwitchSupport.Key(
                        FuelSwitchKeySignature(), data.name)] = data.nativeCapacity;
                }
                else if (b9Support != null && b9ResourceRebasePending)
                {
                    // Switchers may reuse the very same PartResource object
                    // and resource name for different capacities. The subtype
                    // identity, not just object identity, determines the base.
                    double cached;
                    if (AlmostEqual(resource.maxAmount, data.lastWrittenCapacity))
                    {
                        // B9 did not change this resource (mesh-only switch).
                        // Keep the former baseline, even if the name matches.
                    }
                    else
                    {
                        data.nativeCapacity = b9ResourceBaselines.TryGetValue(
                        B9PartSwitchSupport.ResourceKey(b9Signature, data.name), out cached) &&
                        (AlmostEqual(resource.maxAmount, cached * tweakVolume) ||
                         AlmostEqual(resource.maxAmount, cached * oldTotalVolume))
                            ? cached
                            : resource.maxAmount / tweakVolume;
                    }

                    b9ResourceBaselines[B9PartSwitchSupport.ResourceKey(
                        b9Signature, data.name)] = data.nativeCapacity;
                }
                else if (!AlmostEqual(resource.maxAmount, data.lastWrittenCapacity))
                {
                    // A GUI refresh or another module can rewrite maxAmount
                    // using the already-stretched capacity. That does NOT make
                    // it a new native capacity. For normal (non-switching)
                    // tanks retain our captured native value indefinitely.
                    // Fuel-switching mods may genuinely change it: only they
                    // are allowed to supply a new native capacity here.
                    if (hasDynamicResourceProvider)
                    {
                        double expectedOld = data.nativeCapacity * oldTotalVolume;
                        if (!AlmostEqual(resource.maxAmount, expectedOld))
                        {
                            // New switcher value is normally un-stretched.
                            // An unchanged already-scaled value must not be
                            // adopted as a new baseline.
                            double raw = resource.maxAmount / tweakVolume;
                            double scaled = resource.maxAmount / oldTotalVolume;
                            if (AlmostEqual(raw, data.nativeCapacity) ||
                                AlmostEqual(scaled, data.nativeCapacity))
                            {
                                // No actual switch; keep the original base.
                            }
                            else
                            {
                                ScaleDebug.Change(part, "resource", data.name + ".nativeCapacity",
                                    data.nativeCapacity, raw, "external tank-switcher value");
                                data.nativeCapacity = raw;
                            }
                        }
                    }
                }

                double desired = fuelSwitchSupport != null ?
                    FuelSwitchMath.AbsoluteCapacity(data.nativeCapacity, tweakVolume, stretch) :
                    data.nativeCapacity * totalVolume;
                if (!Valid(desired))
                {
                    continue;
                }

                if (!AlmostEqual(resource.maxAmount, desired))
                {
                    double originalMax = resource.maxAmount;
                    double previousAmount = resource.amount;
                    resource.maxAmount = desired;
                    double amountExponent = exponentScaler != null ?
                        exponentScaler.AmountExponent : 3d;
                    double capacityExponent = exponentScaler != null ?
                        exponentScaler.CapacityExponent : 3d;
                    if (Math.Abs(amountExponent - capacityExponent) < 1e-8d)
                    {
                        resource.amount = desired * Math.Max(0d,
                            Math.Min(1d, previousAmount / originalMax));
                    }
                    else
                    {
                        // Separate !amount exponent: scale the current amount by
                        // the change of stretch (rather than refilling a tank).
                        double oldStretch = oldTotalVolume / tweakVolume;
                        double currentLinear = Math.Pow(StretchVolumeFactor, 1d / 3d);
                        double oldLinear = Math.Abs(capacityExponent) > 1e-10d ?
                            Math.Pow(Math.Max(1e-12d, oldStretch), 1d / capacityExponent) :
                            currentLinear;
                        double amountRatio = Math.Pow(currentLinear / oldLinear,
                            amountExponent);
                        resource.amount = Math.Max(0d,
                            Math.Min(desired, previousAmount * amountRatio));
                    }
                    if (ScaleDebug.Enabled)
                    {
                        ScaleDebug.Change(part, "resource", resource.resourceName + ".maxAmount",
                            originalMax, resource.maxAmount,
                            "native=" + ScaleDebug.Format(data.nativeCapacity) +
                            "; factor=" + ScaleDebug.Format(totalVolume));
                        ScaleDebug.Change(part, "resource", resource.resourceName + ".amount",
                            previousAmount, resource.amount,
                            "amount exponent=" + ScaleDebug.Format(amountExponent));
                    }
                    changed = true;
                }
                data.lastWrittenCapacity = resource.maxAmount;
                if (fuelSwitchSupport != null && FuelSwitchMath.FinitePositive(data.nativeCapacity))
                {
                    fuelSwitchResourceBases[FuelSwitchSupport.Key(
                        FuelSwitchKeySignature(), data.name)] = data.nativeCapacity;
                }

                if (b9Support != null && Valid(data.nativeCapacity))
                {
                    b9ResourceBaselines[B9PartSwitchSupport.ResourceKey(
                        b9Signature, data.name)] = data.nativeCapacity;
                }
            }

            if (liveResourceScale.Count != current.Count)
            {
                List<PartResource> removed = new List<PartResource>();
                foreach (var r in liveResourceScale.Keys)
                {
                    if (!current.Contains(r))
                    {
                        removed.Add(r);
                    }
                }

                foreach (var r in removed)
                {
                    ScaleDebug.Info(part, "resource", "removed resource binding: " +
                        r.resourceName);
                    liveResourceScale.Remove(r);
                }
                structureChanged |= removed.Count != 0;
            }

            b9ResourceRebasePending = false;
            fuelSwitchResourceRebasePending = false;
            lastAppliedResourceVolume = totalVolume;
            resourcesInitialized = true;
            UpdateCalculatedValues();
            if (!changed && !structureChanged)
            {
                return;
            }
            // Flight PAWs may have been constructed before a saved stretched
            // capacity was restored. The deferred UI refresh is independent
            // of editor ship-modified notifications.
            resourceDisplayDirty = true;
            if (!HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            // Notify other modules only when a real capacity change occurred.
            if (changed)
            {
                try
                {
                    writingResources = true;
                    BaseEventDetails details = new BaseEventDetails(BaseEventDetails.Sender.USER);
                    details.Set<int>("InstanceID", part.GetInstanceID());
                    details.Set<Type>("issuer", GetType());
                    part.SendEvent("OnPartResourceChanged", details, 0);
                }
                finally { writingResources = false; }
            }
            resourceDisplayDirty = true;
            if (notifyEditorShip)
            {
                FireEditorShipModified();
            }
        }

        // Live snapshot of everything PartSculptor changes that has a stable
        // original/reference value. Values are not sourced from the DEBUG log;
        // re-opening the window or adjusting an axis recomputes the list.
        internal void CollectScaledValues(List<ScaledValue> values)
        {
            if (part == null || values == null)
            {
                return;
            }

            values.Add(new ScaledValue("Scale", "X axis", 1d, scaleX, "×"));
            values.Add(new ScaledValue("Scale", "Y axis", 1d, scaleY, "×"));
            values.Add(new ScaledValue("Scale", "Z axis", 1d, scaleZ, "×"));
            values.Add(new ScaledValue("Scale", "Volume multiplier", 1d,
                StretchVolumeFactor, "×"));
            if (HasFaceMorph)
            {
                MorphFace low = GetMorphFace(0), high = GetMorphFace(1);
                values.Add(new ScaledValue("Face morph", "Bottom face X", 1f, low.Width, "width multiplier"));
                values.Add(new ScaledValue("Face morph", "Bottom face Z", 1f, low.Depth, "depth multiplier"));
                values.Add(new ScaledValue("Face morph", "Bottom tilt X", 0f, low.TiltX, "planar shear"));
                values.Add(new ScaledValue("Face morph", "Bottom tilt Z", 0f, low.TiltZ, "planar shear"));
                values.Add(new ScaledValue("Face morph", "Bottom offset X", 0f, low.OffsetX, "half-width units"));
                values.Add(new ScaledValue("Face morph", "Bottom offset Z", 0f, low.OffsetZ, "half-depth units"));
                values.Add(new ScaledValue("Face morph", "Top face X", 1f, high.Width, "width multiplier"));
                values.Add(new ScaledValue("Face morph", "Top face Z", 1f, high.Depth, "depth multiplier"));
                values.Add(new ScaledValue("Face morph", "Top tilt X", 0f, high.TiltX, "planar shear"));
                values.Add(new ScaledValue("Face morph", "Top tilt Z", 0f, high.TiltZ, "planar shear"));
                values.Add(new ScaledValue("Face morph", "Top offset X", 0f, high.OffsetX, "half-width units"));
                values.Add(new ScaledValue("Face morph", "Top offset Z", 0f, high.OffsetZ, "half-depth units"));
                values.Add(new ScaledValue("Face morph", "Face-volume factor", 1d,
                    FaceMorphMath.VolumeFactor(low, high), "approximate cross-section integral"));
            }

            if (b9Support != null)
            {
                double b9Factor = ExponentFactor(exponentScaler != null ?
                    exponentScaler.MassExponent : 3d);
                ModifierStagingSituation b9Situation = default(ModifierStagingSituation);
                float nativePartMass = NativeDryMass(part.mass);
                float nativePartCost = BaseDryCost(0f);
                float b9Mass = b9Support.GetMassModifier(nativePartMass, b9Situation);
                float b9Cost = b9Support.GetCostModifier(nativePartCost, b9Situation);
                double costFactor = ExponentFactor(exponentScaler != null ?
                    exponentScaler.CostExponent : 3d);
                // B9's live modifiers already include scaled baseVolume.
                // The additional PartSculptor delta completes the exponent
                // target; never display another multiplication of live values.
                double finalMass = b9Mass + b9Support.ExtraMass(
                    nativePartMass, b9Situation, b9Factor);
                double finalCost = b9Cost + b9Support.ExtraCost(
                    nativePartCost, b9Situation, costFactor);
                values.Add(new ScaledValue("B9PartSwitch", "Selected subtypes",
                    "B9 native", b9Support.SelectedSubtypes, "Live variant selection"));
                b9Support.CollectVolumeValues(values);
                values.Add(new ScaledValue("B9PartSwitch", "Subtype mass modifier",
                    b9Factor > 0d ? finalMass / b9Factor : b9Mass,
                    finalMass, "tonnes; includes B9 baseVolume change"));
                values.Add(new ScaledValue("B9PartSwitch", "Subtype cost modifier",
                    costFactor > 0d ? finalCost / costFactor : b9Cost,
                    finalCost, "funds; includes B9 baseVolume change"));
            }

            mftVolumeSupport?.CollectVolumeValues(values);

            if (fuelSwitchSupport != null)
            {
                ModifierStagingSituation providerSituation = default(ModifierStagingSituation);
                float providerMass = fuelSwitchSupport.NativeMass(NativeDryMass(part.mass), providerSituation);
                float providerCost = fuelSwitchSupport.NativeCost(BaseDryCost(0f), providerSituation);
                values.Add(new ScaledValue("Fuel Switchers", "Selected setup", "native",
                    fuelSwitchSupport.Description, "MFT / Firespitter / IFS"));
                values.Add(new ScaledValue("Fuel Switchers", "Module mass modifier", providerMass,
                    providerMass * ExponentFactor(exponentScaler != null ?
                        exponentScaler.MassExponent : 3d), "tonnes"));
                values.Add(new ScaledValue("Fuel Switchers", "Module cost modifier", providerCost,
                    providerCost * ExponentFactor(exponentScaler != null ?
                        exponentScaler.CostExponent : 3d), "funds"));
            }

            float nativeMass = NativeDryMass(part.mass);
            float nativeCost = BaseDryCost(0f);
            ModifierStagingSituation situation = default(ModifierStagingSituation);
            // The base part plus TweakScale is stretched; unrelated modifier
            // deltas are added unchanged, exactly like the PAW dry readouts.
            float tweakMass = TweakScaleMassAdjustment(nativeMass, situation);
            float otherMass = OtherMassAdjustments(nativeMass, situation);
            double massBaseline = nativeMass + tweakMass + otherMass;
            double massCurrent = ScaledDryMassTarget(nativeMass, situation) + otherMass +
                B9ExtraMass(nativeMass, situation) + FuelSwitchExtraMass(nativeMass, situation);
            values.Add(new ScaledValue("Mass / Cost", "Dry mass", massBaseline,
                massCurrent, "t; exponent " + (exponentScaler != null ?
                exponentScaler.MassExponent : 3d).ToString("0.###", CultureInfo.InvariantCulture)));

            float tweakCost = TweakScaleCostAdjustment(nativeCost, situation);
            float otherCost = OtherCostAdjustments(nativeCost, situation);
            double costBaseline = nativeCost + tweakCost + otherCost;
            double costCurrent = (nativeCost + tweakCost) * ExponentFactor(
                exponentScaler != null ? exponentScaler.CostExponent : 3d) + otherCost +
                B9ExtraCost(nativeCost, situation) + FuelSwitchExtraCost(nativeCost, situation);
            values.Add(new ScaledValue("Mass / Cost", "Dry cost", costBaseline,
                costCurrent, "funds; exponent " + (exponentScaler != null ?
                exponentScaler.CostExponent : 3d).ToString("0.###", CultureInfo.InvariantCulture)));

            // Show actual live capacities and amounts; the original capacity
            // was captured on first binding or restored from the saved craft.
            double tweakVolume = Math.Pow(BaseFactor, 3d);
            foreach (var resource in part.Resources)
            {
                if (resource == null)
                {
                    continue;
                }

                ResourceScaleData data;
                if (!liveResourceScale.TryGetValue(resource, out data))
                {
                    continue;
                }

                string prefix = resource.resourceName + " ";
                double baseCapacity = data.nativeCapacity * tweakVolume;
                values.Add(new ScaledValue("Resources", prefix + "capacity",
                    baseCapacity, resource.maxAmount, "units"));
                // Resource amount is mutable in flight/editor. Rather than
                // presenting a stale initial fill as its actual original,
                // back-calculate an equivalent at the present fill level.
                double amountFactor = ExponentFactor(exponentScaler != null ?
                    exponentScaler.AmountExponent : 3d);
                if (amountFactor > 0d && !double.IsInfinity(amountFactor) &&
                    !double.IsNaN(amountFactor))
                {
                    values.Add(new ScaledValue("Resources", prefix + "amount",
                        resource.amount / amountFactor, resource.amount,
                        "units; baseline inferred at current fill"));
                }
            }

            var baselineModel = prefabModelScale * BaseFactor;
            if (model != null)
            {
                values.Add(new ScaledValue("Geometry", "Model local scale",
                    baselineModel, model.localScale, "X / Y / Z"));
            }

            Vector3 baseTotal = new Vector3(BaseFactor, BaseFactor, BaseFactor);
            foreach (var node in part.attachNodes)
            {
                if (node == null || string.IsNullOrEmpty(node.id))
                {
                    continue;
                }

                Vector3 prefabPos, prefabOriginalPos, normal;
                int originalSize;
                if (!prefabNodePos.TryGetValue(node.id, out prefabPos) ||
                    !prefabNodeOrigPos.TryGetValue(node.id, out prefabOriginalPos) ||
                    !prefabNodeOrientation.TryGetValue(node.id, out normal) ||
                    !prefabNodeSize.TryGetValue(node.id, out originalSize))
                {
                    continue;
                }

                values.Add(new ScaledValue("Attach nodes", node.id + " position",
                    Vector3.Scale(prefabPos, baseTotal), node.position, "local"));
                values.Add(new ScaledValue("Attach nodes", node.id + " original position",
                    Vector3.Scale(prefabOriginalPos, baseTotal), node.originalPosition, "local"));
                values.Add(new ScaledValue("Attach nodes", node.id + " size",
                    ScaledNodeSize(originalSize, normal, baseTotal), node.size, "tier"));
            }
            if (hasSrfNode && part.srfAttachNode != null)
            {
                var node = part.srfAttachNode;
                Vector3 originalPos = Vector3.Scale(prefabSrfPos, baseTotal);
                values.Add(new ScaledValue("Attach nodes", "Surface position",
                    originalPos, node.position, "local"));
                values.Add(new ScaledValue("Attach nodes", "Surface original position",
                    originalPos, node.originalPosition, "local"));
                values.Add(new ScaledValue("Attach nodes", "Surface size",
                    ScaledNodeSize(prefabSrfSize, prefabSrfOrientation, baseTotal),
                    node.size, "tier"));
            }
            exponentScaler?.CollectScaledValues(values);

            crewCapacityScaling?.AppendReport(values);

            dockingPorts?.AppendReport(values);

            visualEffects?.AppendReport(values);
        }

        // Measure only when a PAW is visible, not on every frame for every
        // vessel part. Cache untouched readings until a known edit or reopening;
        // poll modified parts only while the window is visible.
        // Snapshot only active, solid collision meshes; ignore hatch/ladder and
        // other interaction triggers. No Unity objects are passed to the worker.
        private void SnapshotVolumeColliders(List<MorphPoint> points, List<int> triangles)
        {
            foreach (var collider in model.GetComponentsInChildren<MeshCollider>(false))
            {
                if (collider == null || !collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy)
                {
                    continue;
                }

                var mesh = collider.sharedMesh;
                // Do not report an incomplete subset of the collision meshes as a solid estimate.
                if (mesh == null || !mesh.isReadable || mesh.vertexCount > PartVolumeCore.MaxVertices - points.Count)
                {
                    points.Clear();
                    triangles.Clear();
                    return;
                }
                var toPart = Matrix4x4.identity;
                var cursor = collider.transform;
                while (cursor != null && cursor != part.transform)
                {
                    toPart = Matrix4x4.TRS(cursor.localPosition, cursor.localRotation, cursor.localScale) * toPart;
                    cursor = cursor.parent;
                }
                if (cursor == null)
                {
                    points.Clear();
                    triangles.Clear();
                    return;
                }
                int offset = points.Count;
                foreach (var vertex in mesh.vertices)
                {
                    var v = toPart.MultiplyPoint3x4(vertex);
                    points.Add(new MorphPoint(v.x, v.y, v.z));
                }
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    if (mesh.GetTopology(sub) != MeshTopology.Triangles ||
                        mesh.GetIndexCount(sub) > (uint)(PartVolumeCore.MaxIndices - triangles.Count))
                    {
                        points.Clear();
                        triangles.Clear();
                        return;
                    }
                    foreach (int index in mesh.GetTriangles(sub))
                    {
                        triangles.Add(offset + index);
                    }
                }
            }
        }

        private void RefreshPartVolumeDisplay()
        {
            bool fuelRequested = HighLogic.LoadedSceneIsEditor &&
                FuelSwitchConfigurator.EditorWindow.NeedsPartVolume(part);
            bool pawVisible = part != null && part.PartActionWindow != null &&
                part.PartActionWindow.gameObject.activeInHierarchy &&
                !(HighLogic.LoadedSceneIsEditor && Settings.HidePartSculptorPAWControls);
            if (!initialized || model == null || part == null ||
                (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight) ||
                (!fuelRequested && !pawVisible))
            {
                partVolumeWindowVisible = false;
                if (partVolumeTask != null)
                {
                    partVolumeDiscardPending = true;
                }

                return;
            }
            bool opening = !partVolumeWindowVisible;
            partVolumeWindowVisible = true;
            if (opening)
            {
                partVolumeDirty = true;
            }

            if (partVolumeTask != null)
            {
                if (!partVolumeTask.IsCompleted)
                {
                    return;
                }

                var completed = partVolumeTask;
                partVolumeTask = null;
                // Observe failures even if the snapshot is obsolete.
                if (completed.IsFaulted)
                {
                    Log.Warning("Cannot measure part volume on " + part.name + ": " + completed.Exception.GetBaseException().Message);
                }

                bool discard = partVolumeDirty || partVolumeDiscardPending;
                partVolumeDiscardPending = false;
                if (!discard)
                {
                    PublishPartVolume(completed.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ?
                        completed.Result : new PartVolumeResult(), partVolumeSnapshotDeterminant);
                    return;
                }
            }
            if (!opening && Time.realtimeSinceStartup < nextPartVolumeRead)
            {
                return;
            }

            bool modified = HasRequestedStretch || HasFaceMorph || HasProceduralGeometry;
            if (!partVolumeDirty && (!modified || partVolumeBudgetExceeded))
            {
                return;
            }
            // Only one snapshot/calculation across all parts at a time. Never queue
            // work for every open PAW while a complex measurement is running.
            if (System.Threading.Interlocked.CompareExchange(ref partVolumeWorkerBusy, 1, 0) != 0)
            {
                return;
            }

            partVolumeDirty = false;
            partVolumeReady = false;
            partVolumeBudgetExceeded = false;
            bool handedOff = false;
            try
            {
                List<MorphPoint> points = new List<MorphPoint>();
                List<int> triangles = new List<int>();
                bool partial = false;
                foreach (var filter in model.GetComponentsInChildren<MeshFilter>(false))
                {
                    if (filter == null)
                    {
                        continue;
                    }

                    var renderer = filter.GetComponent<MeshRenderer>();
                    if (renderer == null || !renderer.enabled || !filter.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    var mesh = filter.sharedMesh;
                    if (mesh == null || !mesh.isReadable)
                    {
                        partial = true;
                        continue;
                    }
                    if (mesh.vertexCount > PartVolumeCore.MaxVertices - points.Count)
                    {
                        partVolumeBudgetExceeded = true;
                        break;
                    }
                    int offset = points.Count;
                    // Compose local transforms directly: avoid world-coordinate
                    // round-off when welding seams and rotating the whole part.
                    var toPart = Matrix4x4.identity;
                    var cursor = filter.transform;
                    while (cursor != null && cursor != part.transform)
                    {
                        toPart = Matrix4x4.TRS(cursor.localPosition, cursor.localRotation,
                            cursor.localScale) * toPart;
                        cursor = cursor.parent;
                    }
                    if (cursor == null)
                    {
                        partial = true;
                        continue;
                    }
                    foreach (var vertex in mesh.vertices)
                    {
                        var v = toPart.MultiplyPoint3x4(vertex);
                        points.Add(new MorphPoint(v.x, v.y, v.z));
                    }
                    for (int sub = 0; sub < mesh.subMeshCount; sub++)
                    {
                        if (mesh.GetTopology(sub) != MeshTopology.Triangles)
                        {
                            partial = true;
                            continue;
                        }
                        if (mesh.GetIndexCount(sub) > (uint)(PartVolumeCore.MaxIndices - triangles.Count))
                        {
                            partVolumeBudgetExceeded = true;
                            break;
                        }
                        foreach (int index in mesh.GetTriangles(sub))
                        {
                            triangles.Add(offset + index);
                        }
                    }
                    if (partVolumeBudgetExceeded)
                    {
                        break;
                    }
                }
                // Skinning cannot be measured from its undeformed shared mesh.
                foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy)
                    {
                        partial = true;
                    }
                }

                partVolumeSnapshotVertices = points.Count;
                partVolumeSnapshotTriangles = triangles.Count / 3;
                partVolumeSnapshotDeterminant = Math.Abs((double)part.transform.localToWorldMatrix.determinant);
                if (partVolumeBudgetExceeded)
                {
                    PublishPartVolume(new PartVolumeResult { BudgetExceeded = true }, partVolumeSnapshotDeterminant);
                    return;
                }
                List<MorphPoint> colliderPoints = new List<MorphPoint>();
                List<int> colliderTriangles = new List<int>();
                try
                {
                    SnapshotVolumeColliders(colliderPoints, colliderTriangles);
                }
                catch (Exception e)
                {
                    colliderPoints.Clear();
                    colliderTriangles.Clear();
                    Log.Warning("[part-volume] collider snapshot unavailable on " + part.name + ": " + e.Message);
                }
                // All Unity access is complete. The worker owns only plain managed
                // vertex/index lists. Retain the deterministic complexity budget,
                // not the main-thread wall-clock deadline.
                partVolumeTask = System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        var visual = PartVolumeCore.Measure(points, triangles, partial);
                        return PartVolumeCore.Estimate(visual, points, triangles, colliderPoints, colliderTriangles);
                    }
                    finally { System.Threading.Interlocked.Exchange(ref partVolumeWorkerBusy, 0); }
                });
                handedOff = true;
                if (displayPartVolume != "Calculating..." && opening)
                {
                    displayPartVolume = "Calculating...";
                    if (part.PartActionWindow != null)
                    {
                        part.PartActionWindow.displayDirty = true;
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warning("Cannot measure part volume on " + part.name + ": " + e.Message);
                PublishPartVolume(new PartVolumeResult(), 0d);
            }
            finally
            {
                if (!handedOff)
                {
                    System.Threading.Interlocked.Exchange(ref partVolumeWorkerBusy, 0);
                }
            }
        }

        private void PublishPartVolume(PartVolumeResult measurement, double determinant)
        {
            partVolumeBudgetExceeded = measurement.BudgetExceeded;
            string value = partVolumeBudgetExceeded ? "Unavailable (complex mesh)" : "Unavailable";
            double cubicMetres = measurement.Volume * determinant;
            partVolumeCubicMetres = measurement.ClosedShells > 0 && Valid(cubicMetres) ? cubicMetres : 0d;
            partVolumeReady = true;
            if (measurement.ClosedShells > 0 && Valid(cubicMetres))
            {
                value = cubicMetres.ToString("G5", CultureInfo.InvariantCulture) + " m³";
                if (measurement.ColliderEstimate)
                {
                    value += " (collider estimate)";
                }
                else if (measurement.HullEstimate)
                {
                    value += " (convex hull estimate)";
                }
                else if (measurement.Partial)
                {
                    value += " (partial)";
                }
                else if (measurement.ClosedShells > 1 || measurement.RepairedSeams)
                {
                    value += " (approx.)";
                }
            }
            if (measurement.ClosedShells == 0 || measurement.ColliderEstimate || measurement.HullEstimate)
            {
                string failure = "[part-volume] " + part.name + ": " +
                    (measurement.ColliderEstimate ? "collider estimate" : measurement.HullEstimate ? "convex hull estimate" :
                    measurement.BudgetExceeded ? "complexity budget exceeded" : "no closed measurable shell") +
                    "; vertices=" + partVolumeSnapshotVertices + "; triangles=" + partVolumeSnapshotTriangles +
                    "; rejected shells=" + measurement.RejectedShells + "; partial=" + measurement.Partial +
                    "; boundary edges=" + measurement.BoundaryEdges + "; non-manifold edges=" + measurement.NonManifoldEdges +
                    "; winding conflicts=" + measurement.WindingConflicts + "; determinant=" + determinant.ToString(CultureInfo.InvariantCulture);
                if (failure != lastPartVolumeFailure)
                {
                    Log.Warning(failure);
                }

                lastPartVolumeFailure = failure;
            }
            else
            {
                lastPartVolumeFailure = null;
            }

            nextPartVolumeRead = Time.realtimeSinceStartup + 0.75f;
            if (value != displayPartVolume)
            {
                displayPartVolume = value;
                if (part.PartActionWindow != null)
                {
                    part.PartActionWindow.displayDirty = true;
                }
            }
        }

        private void UpdateCalculatedValues()
        {
            string previous = displayVolume + "|" + displayDryMass + "|" +
                displayDryCost + "|" + displayCapacity + "|" + displayScaleSafety + "|" +
                displayCareerLimits + "|" + displayBottomFaceTilt + "|" +
                displayTopFaceTilt;
            displayBottomFaceTilt = GetFaceTiltDisplay(0);
            displayTopFaceTilt = GetFaceTiltDisplay(1);
            if (!numericTiltPending && HighLogic.LoadedSceneIsEditor)
            {
                LoadNumericTiltFromFace(true);
            }

            displayVolume = StretchVolumeFactor.ToString("0.###", CultureInfo.InvariantCulture) + "x";
            if (part == null)
            {
                return;
            }

            float nativeMass = NativeDryMass(part.mass);
            float baseCost = BaseDryCost(0f);
            // The UI mirrors KSP's additive mass-modifier result: immutable
            // prefab/TweakScale portion is stretched once; other modifier
            // contributions are added once, not multiplied again.
            double mass = ScaledDryMassTarget(nativeMass,
                default(ModifierStagingSituation));
            float otherMass = OtherMassAdjustments(nativeMass,
                default(ModifierStagingSituation));
            mass += otherMass + B9ExtraMass(nativeMass,
                default(ModifierStagingSituation));
            double cost = (baseCost + TweakScaleCostAdjustment(baseCost,
                default(ModifierStagingSituation))) * ExponentFactor(exponentScaler != null ?
                exponentScaler.CostExponent : 3d);
            cost += OtherCostAdjustments(baseCost, default(ModifierStagingSituation)) +
                B9ExtraCost(baseCost, default(ModifierStagingSituation));
            if (ScaleDebug.Enabled)
            {
                ScaleDebug.Computed(this, part, "mass", "display dry mass", mass,
                    "native=" + ScaleDebug.Format(nativeMass) +
                    "; other modifiers=" + ScaleDebug.Format(otherMass));
                ScaleDebug.Computed(this, part, "cost", "display dry cost", cost,
                    "native=" + ScaleDebug.Format(baseCost));
            }
            displayDryMass = mass.ToString("0.###", CultureInfo.InvariantCulture) + " t";
            displayDryCost = cost.ToString("N0", CultureInfo.InvariantCulture) + " funds";
            List<string> capacity = new List<string>();
            foreach (var resource in part.Resources)
            {
                if (resource == null)
                {
                    continue;
                }

                if (capacity.Count >= 3)
                {
                    capacity.Add("...");
                    break;
                }
                capacity.Add(resource.resourceName + " " +
                    resource.maxAmount.ToString("0.##", CultureInfo.InvariantCulture));
            }
            displayCapacity = capacity.Count == 0 ? "None" : string.Join(", ", capacity.ToArray());
            UpdateSafetyStatus();
            CareerScaleLimit career;
            displayCareerLimits = TryGetCareerLimits(out career)
                ? string.Format(CultureInfo.InvariantCulture,
                    "{0} level {1}: axes {2:0.###}-{3:0.###}x; volume <= {4:0.###}x",
                    career.facility, career.level, career.minAxis, career.maxAxis, career.maxVolume)
                : "Not restricted";

            if (Fields != null && Fields["displayCareerLimits"] != null)
            {
                Fields["displayCareerLimits"].guiActiveEditor =
                    !Settings.HidePartSculptorPAWControls && Settings.EnableCareerLimits &&
                    HighLogic.CurrentGame != null &&
                    HighLogic.CurrentGame.Mode == Game.Modes.CAREER;
            }

            if (initialized && HighLogic.LoadedSceneIsEditor &&
                previous != displayVolume + "|" + displayDryMass + "|" +
                    displayDryCost + "|" + displayCapacity + "|" + displayScaleSafety + "|" +
                    displayCareerLimits + "|" + displayBottomFaceTilt + "|" +
                    displayTopFaceTilt)
            {
                resourceDisplayDirty = true;
            }
        }

        // ------------------------------------------------------------------ geometry

        private Vector3 CurrentScale()
        {
            var s = model.localScale / BaseFactor;
            return new Vector3(Div(s.x, prefabModelScale.x), Div(s.y, prefabModelScale.y), Div(s.z, prefabModelScale.z));
        }

        // Read building levels on demand: a new editor session after an upgrade
        // gets the updated limit without keeping it in a save or part module.
        // Science/Sandbox and disabled Career limits are never affected.
        private static bool TryGetCareerLimits(out CareerScaleLimit limits)
        {
            limits = new CareerScaleLimit();
            if (!Settings.EnableCareerLimits || !HighLogic.LoadedSceneIsEditor ||
                HighLogic.CurrentGame == null || HighLogic.CurrentGame.Mode != Game.Modes.CAREER)
            {
                return false;
            }

            bool sph = EditorDriver.editorFacility == EditorFacility.SPH;
            var facility = sph ? SpaceCenterFacility.SpaceplaneHangar :
                SpaceCenterFacility.VehicleAssemblyBuilding;
            limits.facility = sph ? "SPH" : "VAB";
            int level = 1;
            try
            {
                // With building upgrades turned off KSP treats the facilities
                // as fully upgraded; keep the highest tier available.
                if (ScenarioUpgradeableFacilities.Instance != null &&
                    !ScenarioUpgradeableFacilities.Instance.enabled)
                {
                    level = 3;
                }
                else if (ScenarioUpgradeableFacilities.Instance != null)
                {
                    double normalized = ScenarioUpgradeableFacilities.GetFacilityLevel(facility);
                    double upgrades = ScenarioUpgradeableFacilities.GetFacilityLevelCount(facility);
                    if (upgrades <= 0d || double.IsNaN(upgrades))
                    {
                        upgrades = 2d;
                    }

                    if (!double.IsNaN(normalized) && !double.IsInfinity(normalized))
                    {
                        level = (int)Math.Round(Math.Max(0d, Math.Min(1d, normalized)) * upgrades) + 1;
                    }
                }
            }
            catch (Exception e)
            {
                // Fail conservatively at level 1 rather than silently
                // allowing an unlimited resize when the API is unavailable.
                Log.Warning("Could not read Career building level: " + e.Message);
            }
            limits.level = Math.Max(1, Math.Min(3, level));
            switch (limits.level)
            {
                case 1:
                    limits.minAxis = Settings.CareerLevel1MinScale;
                    limits.maxAxis = Settings.CareerLevel1MaxScale;
                    limits.maxVolume = Settings.CareerLevel1MaxVolume;
                    break;
                case 2:
                    limits.minAxis = Settings.CareerLevel2MinScale;
                    limits.maxAxis = Settings.CareerLevel2MaxScale;
                    limits.maxVolume = Settings.CareerLevel2MaxVolume;
                    break;
                default:
                    limits.minAxis = Settings.CareerLevel3MinScale;
                    limits.maxAxis = Settings.CareerLevel3MaxScale;
                    limits.maxVolume = Settings.CareerLevel3MaxVolume;
                    break;
            }
            // Global axis limits always remain authoritative.
            limits.minAxis = Mathf.Clamp(limits.minAxis, Settings.MinScale, Settings.MaxScale);
            limits.maxAxis = Mathf.Min(Settings.MaxScale, limits.maxAxis);
            if (limits.maxAxis < limits.minAxis)
            {
                limits.maxAxis = limits.minAxis;
            }

            return true;
        }

        // An existing craft may have axes beyond the current progression cap.
        // Do not snap those saved dimensions back when modifying a different
        // axis; permit steps TOWARDS the permitted interval, not further away.
        private static float LimitCareerAxis(float before, float desired, float min, float max)
        {
            return Mathf.Approximately(before, desired)
                ? desired
                : before < min
                ? desired < before ? before : Mathf.Min(desired, max)
                : before > max ? desired > before ? before : Mathf.Max(desired, min) : Mathf.Clamp(desired, min, max);
        }

        // All axis sources (manual edit, preset, child, symmetry, undo) use
        // one volume/mass gate. For a single-axis edit, preserve the other
        // axes if possible; for presets, reduce all three proportionally.
        private bool ValidateScaleChange(Vector3 before, string preferredAxis, bool linkedXZ = false)
        {
            if ((Target - before).sqrMagnitude < 1e-10f)
            {
                return true;
            }

            limitWarning = "";
            if (!string.IsNullOrEmpty(restrictedReason))
            {
                scaleX = before.x;
                scaleY = before.y;
                scaleZ = before.z;
                lastX = scaleX;
                lastY = scaleY;
                lastZ = scaleZ;
                limitWarning = "Restricted: " + restrictedReason;
                WarnOnce(limitWarning);
                return false;
            }

            var linkedRequested = Target;
            if (WheelProportionsRequired)
            {
                if (!ScaleMath.SameScaleFactor(Target.x / (double)before.x,
                    Target.y / (double)before.y, Target.z / (double)before.z))
                {
                    scaleX = before.x;
                    scaleY = before.y;
                    scaleZ = before.z;
                    lastX = scaleX;
                    lastY = scaleY;
                    lastZ = scaleZ;
                    limitWarning = "Wheel parts require proportional scaling";
                    WarnOnce(limitWarning);
                    return false;
                }
                linkedXZ = false;
                scaleX = LimitCareerAxis(before.x, scaleX, Settings.MinScale, Settings.MaxScale);
                scaleY = LimitCareerAxis(before.y, scaleY, Settings.MinScale, Settings.MaxScale);
                scaleZ = LimitCareerAxis(before.z, scaleZ, Settings.MinScale, Settings.MaxScale);
            }
            // TweakScale Science's allowGrow=false is meaningful for the
            // PartSculptor UI too. Do not alter already-saved craft dimensions;
            // simply block further growth past their existing value or 1x.
            if (exponentScaler != null && !exponentScaler.AllowGrow)
            {
                var wanted = Target;
                scaleX = Mathf.Min(scaleX, Mathf.Max(1f, before.x));
                scaleY = Mathf.Min(scaleY, Mathf.Max(1f, before.y));
                scaleZ = Mathf.Min(scaleZ, Mathf.Max(1f, before.z));
                if ((wanted - Target).sqrMagnitude > 1e-10f)
                {
                    limitWarning = "Behavior prohibits growth above 1x";
                    WarnOnce(limitWarning);
                }
            }

            CareerScaleLimit career;
            bool careerActive = TryGetCareerLimits(out career);
            if (careerActive)
            {
                var requested = Target;
                scaleX = LimitCareerAxis(before.x, scaleX, career.minAxis, career.maxAxis);
                scaleY = LimitCareerAxis(before.y, scaleY, career.minAxis, career.maxAxis);
                scaleZ = LimitCareerAxis(before.z, scaleZ, career.minAxis, career.maxAxis);
                if ((requested - Target).sqrMagnitude > 1e-10f)
                {
                    limitWarning = "Limited by " + career.facility + " Career level " + career.level;
                }
            }

            // The geometric limit includes TweakScale; the dry mass limit
            // constrains only the additional PartSculptor mass multiplier.
            double baseVolume = Math.Pow(BaseFactor, 3d);
            double massExponent = exponentScaler != null ? exponentScaler.MassExponent : 3d;
            double massVolumeAllowed = massExponent > 0d ?
                Math.Pow(Settings.MaxMassMultiplier, 3d / massExponent) : double.MaxValue;
            double allowed = Math.Min(massVolumeAllowed,
                Settings.MaxVolumeMultiplier / baseVolume);
            if (careerActive)
            {
                allowed = Math.Min(allowed, career.maxVolume);
            }

            // Grandfather old crafts above newly configured caps: an edit may
            // reduce their volume without being forced to shrink to today's cap.
            // Never let such an edit INCREASE above the already-saved volume.
            double oldVolume = (double)before.x * before.y * before.z;
            if (oldVolume > allowed)
            {
                allowed = oldVolume;
            }

            if (!(allowed > 0d) || double.IsNaN(allowed))
            {
                allowed = 0d;
            }

            double targetVolume = StretchVolumeFactor;
            if (WheelProportionsRequired)
            {
                // Reconcile independent safety/career clamps into one factor.
                double originalVolume = oldVolume * FaceMorphMath.VolumeFactor(GetMorphFace(0), GetMorphFace(1)) *
                    ProceduralMeshBuilder.VolumeFactor(proceduralRings) * proceduralVertexVolumeFactor;
                double requestedFactor = linkedRequested.x / (double)before.x;
                double factor = ScaleMath.LimitWheelFactor(requestedFactor,
                    scaleX / (double)before.x, scaleY / (double)before.y, scaleZ / (double)before.z,
                    originalVolume, Math.Max(allowed, originalVolume));
                scaleX = (float)(before.x * factor);
                scaleY = (float)(before.y * factor);
                scaleZ = (float)(before.z * factor);
                if (Math.Abs(factor - requestedFactor) > 1e-7d && string.IsNullOrEmpty(limitWarning))
                {
                    limitWarning = "Limited by proportional wheel scaling safety limits";
                    WarnOnce(limitWarning);
                }
            }
            else if (linkedXZ)
            {
                // Independent career/behavior clamps must not break the linked
                // aspect ratio. Limit both axes by the stricter common factor.
                // Y is fixed; volume increases as the square of that factor.
                double requestedFactor = linkedRequested.x / (double)before.x;
                // Include sculpted volume as well as the ordinary XYZ scales.
                double linkedOldVolume = oldVolume * FaceMorphMath.VolumeFactor(GetMorphFace(0), GetMorphFace(1)) *
                    ProceduralMeshBuilder.VolumeFactor(proceduralRings) * proceduralVertexVolumeFactor;
                double factor = ScaleMath.LimitLinkedXZFactor(requestedFactor,
                    scaleX / (double)before.x, scaleZ / (double)before.z,
                    linkedOldVolume, Math.Max(allowed, linkedOldVolume));
                scaleX = (float)(before.x * factor);
                scaleY = before.y;
                scaleZ = (float)(before.z * factor);
                if (factor < requestedFactor - 1e-7d && string.IsNullOrEmpty(limitWarning))
                {
                    limitWarning = careerActive && allowed <= career.maxVolume * (1d + 1e-7d)
                        ? "Limited by " + career.facility + " Career level " + career.level + " volume"
                        : "Limited by maximum mass/volume multiplier";
                    WarnOnce(limitWarning);
                }
            }
            else if (targetVolume > allowed * (1d + 1e-8d))
            {
                // Use the Career minimum for new edits, but do not force a
                // previously undersized saved axis upward just to clamp volume.
                double floorX = careerActive ? Math.Min(before.x, career.minAxis) : Settings.MinScale;
                double floorY = careerActive ? Math.Min(before.y, career.minAxis) : Settings.MinScale;
                double floorZ = careerActive ? Math.Min(before.z, career.minAxis) : Settings.MinScale;
                floorX = Math.Max(Settings.MinScale, floorX);
                floorY = Math.Max(Settings.MinScale, floorY);
                floorZ = Math.Max(Settings.MinScale, floorZ);
                double minimumPossible = floorX * floorY * floorZ;
                if (allowed < minimumPossible)
                {
                    // TweakScale may itself exceed the global volume limit;
                    // never corrupt geometry trying to solve an impossible cap.
                    scaleX = before.x;
                    scaleY = before.y;
                    scaleZ = before.z;
                    lastX = scaleX;
                    lastY = scaleY;
                    lastZ = scaleZ;
                    limitWarning = "Configured limit prevents resizing";
                    WarnOnce(limitWarning);
                    return false;
                }

                bool singleAxis = false;
                if (preferredAxis == "scaleX")
                {
                    double value = allowed / ((double)scaleY * scaleZ);
                    if (value >= floorX)
                    {
                        scaleX = Clamp((float)Math.Min(value, careerActive ?
                        Math.Max(before.x, career.maxAxis) : Settings.MaxScale));
                        singleAxis = true;
                    }
                }
                else if (preferredAxis == "scaleY")
                {
                    double value = allowed / ((double)scaleX * scaleZ);
                    if (value >= floorY)
                    {
                        scaleY = Clamp((float)Math.Min(value, careerActive ?
                        Math.Max(before.y, career.maxAxis) : Settings.MaxScale));
                        singleAxis = true;
                    }
                }
                else if (preferredAxis == "scaleZ")
                {
                    double value = allowed / ((double)scaleX * scaleY);
                    if (value >= floorZ)
                    {
                        scaleZ = Clamp((float)Math.Min(value, careerActive ?
                        Math.Max(before.z, career.maxAxis) : Settings.MaxScale));
                        singleAxis = true;
                    }
                }
                if (!singleAxis || StretchVolumeFactor > allowed * (1d + 1e-6d))
                {
                    // Binary search the greatest common reduction that fits
                    // while respecting per-axis minimums.
                    var desired = Target;
                    double low = 0d, high = 1d;
                    for (int i = 0; i < 48; i++)
                    {
                        double mid = (low + high) * 0.5d;
                        double x = Math.Max(floorX, desired.x * mid);
                        double y = Math.Max(floorY, desired.y * mid);
                        double z = Math.Max(floorZ, desired.z * mid);
                        if (x * y * z <= allowed)
                        {
                            low = mid;
                        }
                        else
                        {
                            high = mid;
                        }
                    }
                    scaleX = Clamp((float)Math.Max(floorX, desired.x * low));
                    scaleY = Clamp((float)Math.Max(floorY, desired.y * low));
                    scaleZ = Clamp((float)Math.Max(floorZ, desired.z * low));
                }
                limitWarning = careerActive && allowed <= career.maxVolume * (1d + 1e-7d)
                    ? "Limited by " + career.facility + " Career level " + career.level + " volume"
                    : "Limited by maximum mass/volume multiplier";
                WarnOnce(limitWarning);
            }
            lastX = scaleX;
            lastY = scaleY;
            lastZ = scaleZ;
            changeAlreadyValidated = true;
            return true;
        }

        private void WarnOnce(string warning)
        {
            if (warning == lastLoggedWarning)
            {
                return;
            }

            lastLoggedWarning = warning;
            if (!string.IsNullOrEmpty(warning))
            {
                Log.Warning(part.name + ": " + warning);
            }
        }

        private void UpdateSafetyStatus()
        {
            if (!string.IsNullOrEmpty(restrictedReason))
            {
                displayScaleSafety = "Restricted: " + restrictedReason;
            }
            else if (!string.IsNullOrEmpty(limitWarning))
            {
                displayScaleSafety = limitWarning;
            }
            else
            {
                double massFactor = ExponentFactor(exponentScaler != null ?
                    exponentScaler.MassExponent : 3d);
                double volumeFactor = StretchVolumeFactor * Math.Pow(BaseFactor, 3d);
                displayScaleSafety = massFactor >= Settings.WarnMassMultiplier ||
                    massFactor <= 1d / Settings.WarnMassMultiplier ||
                    volumeFactor >= Settings.WarnVolumeMultiplier ||
                    volumeFactor <= 1d / Settings.WarnVolumeMultiplier
                    ? "Warning: extreme scale (mass " +
                        massFactor.ToString("G4", CultureInfo.InvariantCulture) + "x; volume " +
                        volumeFactor.ToString("G4", CultureInfo.InvariantCulture) + "x)"
                    : "OK";
            }
            if (displayScaleSafety == "OK")
            {
                WarnOnce("");
            }
            else
            {
                WarnOnce(displayScaleSafety);
            }

            if (WheelProportionsRequired)
            {
                displayScaleSafety += "; wheel proportions locked";
            }
        }

        private static float Div(float a, float b)
        {
            return Mathf.Abs(b) < 1e-9f ? 1f : a / b;
        }

        // KSP's AttachNode.size is an integer tier, not a continuous diameter.
        // Tier 0 is nominally 0.625 m; tiers 1, 2, 3 ... represent about
        // 1.25 m, 2.5 m, 3.75 m ... . Convert to a nominal diameter, apply
        // the effective *cross-sectional* scale, then choose the nearest tier.
        // This also permits a tier-0 node to grow when the part is widened.
        private static int ScaledNodeSize(int originalSize, Vector3 normal, Vector3 totalScale)
        {
            return ScaleMath.NodeSizeTier(originalSize, normal.x, normal.y, normal.z,
                totalScale.x, totalScale.y, totalScale.z);
        }

        // Stock pistons extend along their part-local longitudinal (Y) axis.
        // Only PartSculptor's contribution is applied, not an ancestor's scale
        // or an external TweakScale factor. Rotational servos are untouched.
        private void ApplyStockPistonTravel(float axialScale, bool refreshStock)
        {
            // Restore the editor's distance convention in flight as well.
            // The native-unit experiment in 0.0.6.50 did not fix the symptom.
            float travelScale = axialScale;
            if (part == null || !ScaleMath.PositiveFinite(axialScale))
            {
                return;
            }

            PartModule piston = null;
            foreach (var module in part.Modules)
            {
                if (module != null && module.GetType().FullName ==
                    "Expansions.Serenity.ModuleRoboticServoPiston")
                {
                    piston = module;
                    break;
                }
            }

            if (piston == null)
            {
                return;
            }

            if (Mathf.Approximately(axialScale, 1f) &&
                Mathf.Approximately(pistonTravelScale, 1f) && pistonHardLimitScale < 0f)
            {
                return;
            }

            try
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public;
                var type = piston.GetType();
                var hard = type.GetField("hardMinMaxLimits", flags);
                var soft = type.GetField("softMinMaxExtension", flags);
                var target = type.GetField("targetExtension", flags);
                var launch = type.GetField("launchPosition", flags);
                if (hard == null || soft == null || target == null || launch == null)
                {
                    return;
                }

                var prefab = part.partInfo?.partPrefab;
                PartModule native = null;
                if (prefab != null && prefab != part)
                {
                    foreach (var module in prefab.Modules)
                    {
                        if (module != null && module.GetType() == type)
                        {
                            native = module;
                            break;
                        }
                    }
                }

                if (native == null)
                {
                    return;
                }

                float prior = ScaleMath.PositiveFinite(pistonTravelScale) ? pistonTravelScale : 1f;
                float ratio = travelScale / prior;
                var limits = (Vector2)hard.GetValue(native) * travelScale;
                bool changed = !Mathf.Approximately(prior, travelScale);
                bool hardChanged = !Mathf.Approximately(pistonHardLimitScale, travelScale) ||
                    ((Vector2)hard.GetValue(piston) - limits).sqrMagnitude > 1e-10f;
                if (!changed && !hardChanged && !refreshStock)
                {
                    return;
                }

                var userLimits = (Vector2)soft.GetValue(piston) * ratio;
                userLimits.x = Mathf.Clamp(userLimits.x, limits.x, limits.y);
                userLimits.y = Mathf.Clamp(userLimits.y, userLimits.x, limits.y);
                float extension = Mathf.Clamp((float)target.GetValue(piston) * ratio, userLimits.x, userLimits.y);
                float launchPosition = Mathf.Clamp((float)launch.GetValue(piston) * ratio, limits.x, limits.y);
                hard.SetValue(piston, limits);
                soft.SetValue(piston, userLimits);
                target.SetValue(piston, extension);
                launch.SetValue(piston, launchPosition);
                pistonTravelScale = travelScale;
                pistonHardLimitScale = travelScale;
                // After stock startup, also update the stock axis/PAW limits.
                // Do not rebuild or move live flight joints here.
                if (refreshStock)
                {
                    var setHard = type.GetMethod("SetHardLimits", new[] { typeof(string), typeof(Vector2) });
                    var setSoft = type.GetMethod("SetSoftLimits", new[] { typeof(string), typeof(Vector2) });
                    setHard?.Invoke(piston, new object[] { "targetExtension", limits });

                    setSoft?.Invoke(piston, new object[] { "targetExtension", userLimits });

                    target.SetValue(piston, extension);
                    if (HighLogic.LoadedSceneIsEditor && changed)
                    {
                        var modify = type.GetMethod("OnPreModifyServo", Type.EmptyTypes);
                        modify?.Invoke(piston, null);

                        if (part.PartActionWindow != null)
                        {
                            part.PartActionWindow.displayDirty = true;
                        }
                    }
                }
                ScaleDebug.Info(part, "robotics", "piston travel scene=" + (HighLogic.LoadedSceneIsFlight ? "flight" : "editor") +
                    "; model axial scale=" + axialScale + "; prior travel units=" + prior +
                    "; travel units=" + travelScale + "; hard limits=" + limits +
                    "; soft limits=" + userLimits + "; target=" + extension + "; launch=" + launchPosition);
            }
            catch (Exception e)
            {
                if (!pistonTravelWarning)
                {
                    Log.Warning("Piston travel scaling unavailable on " + part.name + ": " + e.Message);
                }

                pistonTravelWarning = true;
            }
        }

        // Correct the double-scaled midpoint only with a constrained base.
        private void CorrectPistonFlightReference()
        {
            if (PassiveFlightServo || stockServo.GetType().FullName != "Expansions.Serenity.ModuleRoboticServoPiston" ||
                part.parent == null || part.rb == null || part.vessel == null || part.vessel.packed || part.packed ||
                !ScaleMath.PositiveFinite(Target.y) || Mathf.Approximately(Target.y, 1f))
            {
                return;
            }

            try
            {
                // Do not push on a free base: wait for the actual parent joint.
                bool attached = false;
                foreach (var baseJoint in part.GetComponents<ConfigurableJoint>())
                {
                    if (baseJoint != null && baseJoint.connectedBody != null &&
                        baseJoint.connectedBody == part.parent.rb &&
                        baseJoint.xMotion != ConfigurableJointMotion.Free &&
                        baseJoint.yMotion != ConfigurableJointMotion.Free &&
                        baseJoint.zMotion != ConfigurableJointMotion.Free)
                    {
                        attached = true;
                        break;
                    }
                }
                if (!attached)
                {
                    return;
                }

                Transform moving;
                List<AttachNode> nodes;
                if (!TryGetServoGeometry(out moving, out nodes) || moving == null || prefabServoMoving == null)
                {
                    return;
                }

                ConfigurableJoint joint = null;
                foreach (var candidate in moving.GetComponents<ConfigurableJoint>())
                {
                    if (candidate == null || candidate.connectedBody == null || candidate.connectedBody != part.rb ||
                        candidate.xMotion != ConfigurableJointMotion.Limited ||
                        candidate.yMotion != ConfigurableJointMotion.Locked ||
                        candidate.zMotion != ConfigurableJointMotion.Locked)
                    {
                        continue;
                    }

                    if (joint != null)
                    {
                        return;
                    }

                    joint = candidate;
                }
                if (joint == null || joint == pistonReferenceCorrectedJoint || joint.autoConfigureConnectedAnchor ||
                    joint.anchor.sqrMagnitude > 1e-8f)
                {
                    return;
                }

                var field = stockServo.GetType().GetField("hardMinMaxLimits", BindingFlags.Instance | BindingFlags.Public);
                if (field == null)
                {
                    return;
                }

                Vector2 limits = (Vector2)field.GetValue(stockServo);
                float half = (limits.y - limits.x) * 0.5f;
                float midpoint = (limits.x + limits.y) * 0.5f;
                if (!ScaleMath.PositiveFinite(half) || Mathf.Abs(limits.x) > 0.001f ||
                    Mathf.Abs(joint.linearLimit.limit - half) > Mathf.Max(0.025f, half * 0.03f))
                {
                    return;
                }

                var axis = part.transform.up;
                if (Mathf.Abs(Vector3.Dot(moving.TransformDirection(joint.axis).normalized, axis)) < 0.99f)
                {
                    return;
                }

                var prefab = part.partInfo.partPrefab;
                var nativePivot = prefab.transform.InverseTransformPoint(prefabServoMoving.position);
                // Only handle the observed stock zero-reference geometry.
                if (Mathf.Abs(nativePivot.y) > 0.001f)
                {
                    return;
                }

                var body = joint.connectedBody;
                var anchorWorld = body.position + body.rotation * joint.connectedAnchor;
                float center = Vector3.Dot(anchorWorld - part.transform.position, axis);
                float expectedDoubleScaled = midpoint * Target.y;
                float tolerance = Mathf.Max(0.002f, half * 0.01f);
                if (Mathf.Abs(center - midpoint) <= tolerance)
                {
                    return;
                }

                if (Mathf.Abs(center - expectedDoubleScaled) > tolerance)
                {
                    return;
                }

                var before = joint.connectedAnchor;
                joint.connectedAnchor = before + Quaternion.Inverse(body.rotation) * (axis * (midpoint - center));
                pistonReferenceCorrectedJoint = joint;
                Log.Info("PartSculptor [piston-reference] " + part.name + "; scale=" + Target.y +
                    "; center=" + center + " -> " + midpoint + "; connectedAnchor=" + before + " -> " + joint.connectedAnchor);
            }
            catch (Exception e)
            {
                if (!pistonReferenceWarning)
                {
                    Log.Warning("PartSculptor [piston-reference] correction unavailable: " + e.Message);
                }

                pistonReferenceWarning = true;
            }
        }

        // Diagnostic-only: inspect the actual moving body and its joint after
        // stock flight startup. Never write joint targets, limits or anchors.
        private void LogPistonFlightSample()
        {
            if (stockServo.GetType().FullName != "Expansions.Serenity.ModuleRoboticServoPiston" ||
                pistonDiagnosticSamples >= 120 || Time.realtimeSinceStartup < pistonDiagnosticNext ||
                part.vessel == null || part.vessel.packed)
            {
                return;
            }

            pistonDiagnosticNext = Time.realtimeSinceStartup + 0.5f;
            ++pistonDiagnosticSamples;
            try
            {
                StringBuilder message = new System.Text.StringBuilder();
                message.Append(" scale=").Append(Target).Append(" units=").Append(pistonTravelScale);
                message.Append(" passive=").Append(PassiveFlightServo)
                    .Append(" partMass=").Append(ScaleDebug.Format(part.mass))
                    .Append(" prefabMass=").Append(ScaleDebug.Format(NativeDryMass(part.mass)));
                var baseBody = part.GetComponent<Rigidbody>();
                if (baseBody != null)
                {
                    message.Append(" baseBodyMass=").Append(ScaleDebug.Format(baseBody.mass));
                }

                foreach (string name in new[] { "hardMinMaxLimits", "softMinMaxExtension", "targetExtension", "launchPosition", "currentExtension" })
                {
                    var field = stockServo.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (field != null)
                    {
                        message.Append(" ").Append(name).Append("=").Append(ScaleDebug.Format(field.GetValue(stockServo)));
                    }
                }
                Transform moving;
                List<AttachNode> movingNodes;
                TryGetServoGeometry(out moving, out movingNodes);
                if (model != null)
                {
                    message.Append(" modelScale=").Append(model.lossyScale);
                }

                if (moving != null)
                {
                    var movingBody = moving.GetComponent<Rigidbody>();
                    if (movingBody != null)
                    {
                        message.Append(" movingBodyMass=").Append(ScaleDebug.Format(movingBody.mass));
                    }

                    message.Append(" moving=").Append(moving.name)
                        .Append(" partLocal=").Append(part.transform.InverseTransformPoint(moving.position).ToString("F4"))
                        .Append(" worldScale=").Append(moving.lossyScale);
                }
                // Observe the fixed base independently of the moving tip.
                // Never adjust anchors or rigidbody positions in this diagnostic.
                var parent = part.parent;
                AttachNode ownNode, parentNode;
                if (parent != null && AttachmentLoadFix.TryConnection(part, parent, out ownNode, out parentNode))
                {
                    var gap = part.transform.TransformPoint(ownNode.position) -
                        parent.transform.TransformPoint(parentNode.position);
                    message.Append(" baseNode=").Append(ownNode.id)
                        .Append(" baseNodeLocal=").Append(ownNode.position.ToString("F4"))
                        .Append(" parentNode=").Append(parentNode.id)
                        .Append(" baseGapParentLocal=").Append(parent.transform.InverseTransformDirection(gap).ToString("F4"))
                        .Append(" basePoseParentLocal=").Append(parent.transform.InverseTransformPoint(part.transform.position).ToString("F4"));
                }
                HashSet<ConfigurableJoint> joints = new HashSet<ConfigurableJoint>();
                foreach (var joint in part.GetComponentsInChildren<ConfigurableJoint>(true))
                {
                    joints.Add(joint);
                }

                if (moving != null)
                {
                    foreach (var joint in moving.GetComponentsInChildren<ConfigurableJoint>(true))
                    {
                        joints.Add(joint);
                    }
                }

                message.Append(" jointCount=").Append(joints.Count);
                foreach (var joint in joints)
                {
                    if (joint == null)
                    {
                        continue;
                    }

                    message.Append(" [joint ").Append(joint.name).Append("#").Append(joint.GetInstanceID())
                        .Append(" connected=").Append(joint.connectedBody != null ? joint.connectedBody.name : "none")
                        .Append(" axis=").Append(joint.axis).Append(" secondary=").Append(joint.secondaryAxis)
                        .Append(" motion=").Append(joint.xMotion).Append("/").Append(joint.yMotion).Append("/").Append(joint.zMotion)
                        .Append(" limit=").Append(joint.linearLimit.limit.ToString("R", CultureInfo.InvariantCulture))
                        .Append(" target=").Append(joint.targetPosition.ToString("F4"))
                        .Append(" anchor=").Append(joint.anchor.ToString("F4"))
                        .Append(" connectedAnchor=").Append(joint.connectedAnchor.ToString("F4")).Append("]");
                }
                string sample = message.ToString();
                if (sample != pistonDiagnosticLast || pistonDiagnosticSamples == 1 || pistonDiagnosticSamples % 20 == 0)
                {
                    Log.Info("PartSculptor [piston-flight] " + part.name + "#" + part.GetInstanceID() +
                        " sample=" + pistonDiagnosticSamples + sample);
                    pistonDiagnosticLast = sample;
                }
            }
            catch (Exception e)
            {
                Log.Warning("PartSculptor [piston-flight] diagnostic failed: " + e.Message);
                pistonDiagnosticSamples = 120;
            }
        }

        // Stock BaseServo maintains a list of nodes on its moving object.
        // Match its actual model transform to the prefab, not a guessed node
        // ID or a previously written (possibly already scaled) coordinate.
        private void InitializeStockServo()
        {
            stockServo = null;
            servoNodesField = null;
            servoMovingObjectMethod = null;
            prefabServoMoving = null;
            liveServoConfiguredTransform = null;
            servoMappingWarning = false;
            servoPrefabNodeIds.Clear();
            servoConfiguredMovingIds.Clear();
            servoConfiguredTransformName = null;
            foreach (var module in part.Modules)
            {
                if (module == null)
                {
                    continue;
                }

                for (var t = module.GetType(); t != null; t = t.BaseType)
                {
                    if (t.FullName != "Expansions.Serenity.BaseServo")
                    {
                        continue;
                    }

                    stockServo = module;
                    servoNodesField = t.GetField("attachNodes", BindingFlags.Instance |
                        BindingFlags.Public | BindingFlags.NonPublic);
                    servoMovingObjectMethod = t.GetMethod("MovingObject", BindingFlags.Instance |
                        BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                    // Stock's runtime list is populated lazily, but the
                    // configured list identifies moving nodes even during load.
                    var idsField = t.GetField("servoAttachNodes", BindingFlags.Instance |
                        BindingFlags.Public | BindingFlags.NonPublic);
                    var transformField = t.GetField("servoTransformName", BindingFlags.Instance |
                        BindingFlags.Public | BindingFlags.NonPublic);
                    string ids = idsField != null ? idsField.GetValue(module) as string : null;
                    if (!string.IsNullOrEmpty(ids))
                    {
                        foreach (string id in ids.Split(','))
                        {
                            if (!string.IsNullOrEmpty(id.Trim()))
                            {
                                servoConfiguredMovingIds.Add(id.Trim());
                            }
                        }
                    }

                    servoConfiguredTransformName = transformField != null ?
                        transformField.GetValue(module) as string : null;
                    foreach (string id in prefabNodePos.Keys)
                    {
                        servoPrefabNodeIds.Add(id);
                    }

                    return;
                }
            }
        }

        // Resolve lazily: the stock servo may finish initialization after us.
        // Refuse ambiguous transform names; never guess by proximity.
        private bool TryGetServoGeometry(out Transform live, out List<AttachNode> movingNodes)
        {
            live = null;
            movingNodes = null;
            if (stockServo == null || servoNodesField == null || servoMovingObjectMethod == null)
            {
                return false;
            }

            try
            {
                GameObject moving = servoMovingObjectMethod.Invoke(stockServo, null) as GameObject;
                movingNodes = servoNodesField.GetValue(stockServo) as List<AttachNode>;
                live = moving?.transform;
                // If stock has not created its moving object yet, resolve a
                // unique named transform under this part's own model. In
                // flight this fallback is only for an uninitialized relevant servo;
                // never replace a live detached moving object with it.
                if ((HighLogic.LoadedSceneIsEditor ||
                    (HighLogic.LoadedSceneIsFlight && NeedsStockServoRecovery && live == null)) &&
                    (live == null || live.name != servoConfiguredTransformName ||
                        (live != model && !live.IsChildOf(model))) &&
                    !string.IsNullOrEmpty(servoConfiguredTransformName))
                {
                    if (liveServoConfiguredTransform == null ||
                        (liveServoConfiguredTransform != model && !liveServoConfiguredTransform.IsChildOf(model)))
                    {
                        Transform named = null;
                        foreach (var candidate in model.GetComponentsInChildren<Transform>(true))
                        {
                            if (candidate.name != servoConfiguredTransformName)
                            {
                                continue;
                            }

                            if (named != null)
                            {
                                return false;
                            }

                            named = candidate;
                        }
                        liveServoConfiguredTransform = named;
                    }
                    if (liveServoConfiguredTransform != null)
                    {
                        live = liveServoConfiguredTransform;
                    }
                }
                if (live == null)
                {
                    return false;
                }
                // In flight stock can detach the moving servo body. Trust
                // only the configured transform from this servo's own
                // MovingObject(), not an unrelated same-named vessel object.
                if (HighLogic.LoadedSceneIsFlight && NeedsStockServoRecovery &&
                    !string.IsNullOrEmpty(servoConfiguredTransformName) &&
                    live.name != servoConfiguredTransformName)
                {
                    Transform named = null;
                    foreach (var candidate in live.GetComponentsInChildren<Transform>(true))
                    {
                        if (candidate.name != servoConfiguredTransformName)
                        {
                            continue;
                        }

                        if (named != null)
                        {
                            return false;
                        }

                        named = candidate;
                    }
                    if (named == null)
                    {
                        return false;
                    }

                    live = named;
                }
                if (live != model && !live.IsChildOf(model) &&
                    !IsFlightServoMovingTransform(live))
                {
                    return false;
                }

                if (prefabServoMoving == null || prefabServoMoving.name != live.name)
                {
                    var prefab = part.partInfo?.partPrefab;
                    var root = prefab?.transform.Find("model");
                    if (root == null)
                    {
                        return false;
                    }

                    Transform match = null;
                    foreach (var candidate in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (candidate.name != live.name)
                        {
                            continue;
                        }

                        if (match != null)
                        {
                            return false;
                        }

                        match = candidate;
                    }
                    prefabServoMoving = match;
                }
                return prefabServoMoving != null;
            }
            catch (Exception e)
            {
                if (!servoMappingWarning)
                {
                    Log.Warning("Robotic node mapping unavailable on " + part.name + ": " + e.Message);
                }

                servoMappingWarning = true;
                return false;
            }
        }

        // Callers only pass a transform obtained from the stock servo's own
        // MovingObject() (or its unique configured child). The editor still
        // requires the ordinary model hierarchy.
        private bool IsFlightServoMovingTransform(Transform moving)
        {
            return HighLogic.LoadedSceneIsFlight && stockServo != null &&
                moving != null && NeedsStockServoRecovery &&
                !string.IsNullOrEmpty(servoConfiguredTransformName) &&
                moving.name == servoConfiguredTransformName;
        }

        private bool IsServoMovingNode(AttachNode node, List<AttachNode> movingNodes)
        {
            if (servoConfiguredMovingIds.Contains(node.id))
            {
                return true;
            }

            if (movingNodes != null)
            {
                foreach (var item in movingNodes)
                {
                    if (item != null && item.id == node.id)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // Stock uses the original anchor when posing moving nodes. Keep it
        // native, rather than feeding an already stretched anchor back into
        // the servo's own model-space transform. Fixed nodes use normal scale.
        private Vector3 ServoOriginalPosition(AttachNode node, Vector3 total, List<AttachNode> movingNodes)
        {
            return IsServoMovingNode(node, movingNodes) ? prefabNodeOrigPos[node.id] :
                Vector3.Scale(prefabNodeOrigPos[node.id], total);
        }

        private bool TryServoNodePose(AttachNode node, Vector3 total, Transform moving,
            List<AttachNode> movingNodes, out Vector3 position, out Vector3 orientation)
        {
            position = node.position;
            orientation = node.orientation;
            if (!servoPrefabNodeIds.Contains(node.id))
            {
                return false;
            }

            if (servoConfiguredMovingIds.Count == 0 &&
                (movingNodes == null || movingNodes.Count == 0))
            {
                return false;
            }

            bool isMoving = IsServoMovingNode(node, movingNodes);
            if (!isMoving)
            {
                position = Vector3.Scale(prefabNodePos[node.id], total);
                orientation = prefabNodeOrientation[node.id];
                return true;
            }
            if (moving == null || prefabServoMoving == null ||
                (moving != model && !moving.IsChildOf(model) &&
                    !IsFlightServoMovingTransform(moving)))
            {
                return false;
            }

            var prefab = part.partInfo.partPrefab;
            var nativeWorld = prefab.transform.TransformPoint(prefabNodePos[node.id]);
            var local = prefabServoMoving.InverseTransformPoint(nativeWorld);
            // A transform-defined node can follow a piston tip or a slave
            // segment more accurately than the generic servo pivot. Require
            // the matching prefab marker and the actual moving hierarchy.
            Transform nativeMarker = null;
            foreach (var nativeNode in prefab.attachNodes)
            {
                if (nativeNode != null && nativeNode.id == node.id)
                {
                    nativeMarker = nativeNode.nodeTransform;
                    break;
                }
            }

            var liveMarker = node.nodeTransform;
            if (nativeMarker != null && liveMarker != null &&
                nativeMarker.name == liveMarker.name &&
                nativeMarker.IsChildOf(prefabServoMoving) && liveMarker.IsChildOf(moving))
            {
                position = part.transform.InverseTransformPoint(liveMarker.TransformPoint(
                    nativeMarker.InverseTransformPoint(nativeWorld)));
                var markerNormal = nativeMarker.InverseTransformDirection(
                    prefab.transform.TransformDirection(prefabNodeOrientation[node.id]));
                orientation = part.transform.InverseTransformDirection(liveMarker.TransformDirection(markerNormal));
                return true;
            }
            // The live transform already includes the scaled model. Do not
            // multiply the result by Target (or TweakScale) a second time.
            position = part.transform.InverseTransformPoint(moving.TransformPoint(local));
            var normal = prefabServoMoving.InverseTransformDirection(
                prefab.transform.TransformDirection(prefabNodeOrientation[node.id]));
            orientation = part.transform.InverseTransformDirection(moving.TransformDirection(normal));
            return true;
        }

        // Called for stock servo writes only. Never adopt their posed values
        // as native, and never move live vessel transforms during recovery.
        private void RepairStockServoNodes()
        {
            RepairStockServoNodes(false);
        }

        private void RepairStockServoNodes(bool beforeJoint)
        {
            servoRestoredNodeIds.Clear();
            if (stockServo == null || model == null || (!initialized && !beforeJoint))
            {
                return;
            }

            if (!beforeJoint && HighLogic.LoadedSceneIsFlight &&
                (part.vessel == null || part.vessel.packed))
            {
                return;
            }

            if (!NeedsStockServoRecovery)
            {
                if (!beforeJoint)
                {
                    nodeHistory.RecordFinal(part);
                }

                return;
            }
            if ((CurrentScale() - Target).sqrMagnitude > 1e-10f)
            {
                return;
            }

            Transform moving;
            List<AttachNode> movingNodes;
            bool mapped = TryGetServoGeometry(out moving, out movingNodes);
            if (!mapped)
            {
                moving = null; // fixed nodes may still be identified
            }

            if (beforeJoint)
            {
                ScaleDebug.Info(part, "robotics", "flight pre-joint servo restore; mapped=" + mapped +
                    "; model scale=" + ScaleDebug.Format(model.localScale) +
                    "; moving transform=" + (moving != null ? moving.name : "unavailable") +
                    "; detached=" + (moving != null && moving != model && !moving.IsChildOf(model)));
            }

            var total = Target * BaseFactor;
            foreach (var node in part.attachNodes)
            {
                if (node == null || string.IsNullOrEmpty(node.id) ||
                    !servoPrefabNodeIds.Contains(node.id))
                {
                    continue;
                }
                // An unscaled downstream servo retains its stock fixed
                // nodes; only its moving nodes need to be reconstructed.
                if (!HasRequestedStretch && !IsServoMovingNode(node, movingNodes))
                {
                    if (servoConfiguredMovingIds.Count != 0 ||
                        (movingNodes != null && movingNodes.Count != 0))
                    {
                        servoRestoredNodeIds.Add(node.id);
                    }

                    continue;
                }
                Vector3 position, orientation;
                if (TryServoNodePose(node, total, moving, movingNodes,
                    out position, out orientation))
                {
                    ScaleDebug.Change(part, "robotics", node.id + ".position", node.position, position);
                    if (beforeJoint)
                    {
                        ScaleDebug.Info(part, "robotics", "pre-joint node " + node.id +
                            "; old=" + ScaleDebug.Format(node.position) + "; restored=" + ScaleDebug.Format(position));
                    }

                    node.position = position;
                    node.orientation = orientation;
                    servoRestoredNodeIds.Add(node.id);
                }
                else
                {
                    if (IsServoMovingNode(node, movingNodes))
                    {
                        node.originalPosition = prefabNodeOrigPos[node.id];
                    }

                    continue;
                }
                // Restore the neutral anchor from the immutable prefab even
                // if stock has rewritten it during servo initialization.
                node.originalPosition = ServoOriginalPosition(node, total, movingNodes);
                node.size = ScaledNodeSize(prefabNodeSize[node.id], prefabNodeOrientation[node.id], total);
                nodeHistory.RecordStretched(node.id, node.position);
            }
            if (mapped)
            {
                nodeHistory.RecordFinal(part);
            }
        }

        // Called immediately before a stack join is measured, including
        // after an upstream subtree translation in the editor. Do not use a
        // stale node if the stock moving transform is not yet available.
        internal bool RefreshServoJoinForLoad(AttachNode node)
        {
            if (!NeedsStockServoRecovery)
            {
                return true;
            }

            if (node == null || !initialized)
            {
                return false;
            }

            RepairStockServoNodes();
            return servoRestoredNodeIds.Contains(node.id);
        }

        // Keep saved native baselines (including older B9 ones) instead of
        // learning a loaded craft's already-stretched or morphed node as native.
        private void InitializeNodeHistory()
        {
            foreach (var n in part.attachNodes)
            {
                if (n == null || string.IsNullOrEmpty(n.id))
                {
                    continue;
                }

                Vector3 pos, orig, direction;
                int size;
                if (!prefabNodePos.TryGetValue(n.id, out pos))
                {
                    // A part-variant module added this node after prefab
                    // construction. Treat its startup pose as unstretched.
                    float factor = BaseFactor;
                    pos = n.position / factor;
                    prefabNodePos[n.id] = pos;
                    prefabNodeOrigPos[n.id] = n.originalPosition / factor;
                    prefabNodeOrientation[n.id] = n.orientation;
                    prefabNodeSize[n.id] = n.size;
                }
                orig = prefabNodeOrigPos[n.id];
                direction = prefabNodeOrientation[n.id];
                size = prefabNodeSize[n.id];
                var record = nodeHistory.Seed(n.id,
                    pos, orig, direction, size);
                // A new-format saved craft has a stronger baseline than the
                // prefab because B9 or a stock variant may have modified it.
                if (stockServo != null && servoPrefabNodeIds.Contains(n.id))
                {
                    // Recover even craft saved after the old adoption bug.
                    record.NativePosition = pos;
                    record.NativeOriginal = orig;
                    record.NativeOrientation = direction;
                    record.NativeSize = size;
                }
                else if (record.HasWritten && stockServo == null)
                {
                    prefabNodePos[n.id] = record.NativePosition;
                    prefabNodeOrigPos[n.id] = record.NativeOriginal;
                    prefabNodeOrientation[n.id] = record.NativeOrientation;
                    prefabNodeSize[n.id] = record.NativeSize;
                }
            }
            if (hasSrfNode && part.srfAttachNode != null)
            {
                var record = nodeHistory.Seed(
                    NodeGeometryHistory.SurfaceId, prefabSrfPos, prefabSrfPos,
                    prefabSrfOrientation, prefabSrfSize);
                if (stockServo != null)
                {
                    record.NativePosition = prefabSrfPos;
                    record.NativeOriginal = prefabSrfPos;
                    record.NativeOrientation = prefabSrfOrientation;
                    record.NativeSize = prefabSrfSize;
                }
                else if (record.HasWritten)
                {
                    prefabSrfPos = record.NativePosition;
                    prefabSrfOrientation = record.NativeOrientation;
                    prefabSrfSize = record.NativeSize;
                }
            }
        }

        // Apply a foreign native baseline to the existing scaling and morph
        // pipeline. No new mesh deformation or attachment snap code is needed.
        private void AdoptExternalNode(string id, AttachNode node, float baseFactor)
        {
            var state = nodeHistory.Adopt(id, node, baseFactor);
            if (state == null)
            {
                return;
            }

            if (id == NodeGeometryHistory.SurfaceId)
            {
                prefabSrfPos = state.NativePosition;
                prefabSrfOrientation = state.NativeOrientation;
                prefabSrfSize = state.NativeSize;
            }
            else
            {
                prefabNodePos[id] = state.NativePosition;
                prefabNodeOrigPos[id] = state.NativeOriginal;
                prefabNodeOrientation[id] = state.NativeOrientation;
                prefabNodeSize[id] = state.NativeSize;
            }
            ScaleDebug.Info(part, "node", "foreign native node " + id +
                " updated to " + ScaleDebug.Format(state.NativePosition));
        }

        // A module sometimes reasserts the SAME native node but does not move
        // its neighbours. In that case retain our previously written pose as
        // the movement baseline, not the temporarily reset live node position.
        private Vector3 PreviousNodeAnchor(string id, AttachNode node, float baseFactor,
            bool foreign)
        {
            var state = nodeHistory.Find(id);
            if (!foreign || state == null || !state.HasWritten)
            {
                return node.position;
            }

            var native = state.NativePosition * baseFactor;
            return NodeGeometryHistory.Near(node.position, native)
                ? state.WrittenPosition : node.position;
        }

        private void Apply(bool moveNeighbours, bool moveChildren, bool fireModified = true,
            NodeApplyReason reason = NodeApplyReason.User)
        {
            if (model == null)
            {
                return;
            }

            partVolumeDirty = true;

            // Detect changes from symmetry, external mods, and undo. Direct
            // UI actions were validated in CommitChange(), but this path can
            // run independently of those callbacks.
            if (!changeAlreadyValidated && initialized &&
                (Target - lastAcceptedScale).sqrMagnitude > 1e-10f)
            {
                ValidateScaleChange(lastAcceptedScale, null);
            }

            changeAlreadyValidated = false;

            float f = BaseFactor;
            var oldScale = CurrentScale();
            var newScale = Target;
            // Also track edits coming from external modules, symmetry/undo,
            // rather than solely PAW callbacks and gizmo interactions.
            if (presetRestorePending)
            {
                RestorePresetDisplay();
                RefreshPresetOptions();
            }
            else if (HighLogic.LoadedSceneIsEditor && initialized &&
                (newScale - lastAcceptedScale).sqrMagnitude > 1e-10f)
            {
                SetPresetDisplay("Custom");
            }

            var total = newScale * f;   // stretch on top of TweakScale
            // A 1x part with no face morph does not own the node geometry.
            // Stock variants, B9 and TweakScale must retain control of it.
            bool preserveNativeForeignNodes = reason == NodeApplyReason.Foreign &&
                (newScale - Vector3.one).sqrMagnitude < 1e-10f &&
                !HasFaceMorph && !HasProceduralGeometry;
            Vector3 ratio = new Vector3(Div(newScale.x, oldScale.x), Div(newScale.y, oldScale.y), Div(newScale.z, oldScale.z));

            bool editor = HighLogic.LoadedSceneIsEditor && moveNeighbours;
            if (ScaleDebug.Enabled && ((newScale - oldScale).sqrMagnitude > 1e-10f ||
                !Mathf.Approximately(f, lastBase)))
            {
                ScaleDebug.Info(part, "apply", "scale " + ScaleDebug.Format(oldScale) +
                    " -> " + ScaleDebug.Format(newScale) +
                    "; base TweakScale=" + ScaleDebug.Format(f) +
                    "; volume=" + ScaleDebug.Format(StretchVolumeFactor) +
                    "; move neighbours=" + moveNeighbours +
                    "; move children=" + moveChildren);
            }

            ScaleDebug.Change(part, "geometry", "stretch axes", oldScale, newScale,
                "TweakScale=" + ScaleDebug.Format(f) +
                "; volume=" + ScaleDebug.Format(StretchVolumeFactor));

            // Work out every move in this part's local space first.
            var selfMove = Vector3.zero;
            List<KeyValuePair<Part, Vector3>> childMoves = new List<KeyValuePair<Part, Vector3>>();
            // For sculpted surfaces, the existing XYZ ratio is not enough:
            // vertex offsets and face/ring deformation can move nonlinearly.
            // Capture before model scaling or any topology replacement.
            var surfaceMotions = editor && moveChildren && !preserveNativeForeignNodes &&
                faceMorph != null && faceMorph.Valid && (HasFaceMorph || HasProceduralGeometry)
                ? faceMorph.CaptureSurfaceAttachments() : null;
            Dictionary<Part, Vector3> surfaceFallback = new Dictionary<Part, Vector3>();

            // Stock servo moving transforms must have their final scale before
            // their attachment coordinates are read. Other parts keep the
            // existing order and foreign-node behavior.
            var priorModelScale = model.localScale;
            bool servoOwned = stockServo != null;
            bool servoScaled = servoOwned && ((newScale - Vector3.one).sqrMagnitude > 1e-10f ||
                (oldScale - Vector3.one).sqrMagnitude > 1e-10f ||
                (lastAcceptedScale - Vector3.one).sqrMagnitude > 1e-10f);
            Transform servoMoving = null;
            List<AttachNode> servoMovingNodes = null;
            bool servoMapped = false;
            if (servoScaled)
            {
                model.localScale = Vector3.Scale(prefabModelScale, total);
                servoMapped = TryGetServoGeometry(out servoMoving, out servoMovingNodes);
                if (!servoMapped && !servoMappingWarning)
                {
                    Log.Warning("Robotic node transform mapping unavailable on " + part.name +
                        "; retaining live moving-node positions until mapping is available");
                    servoMappingWarning = true;
                }
            }

            // Stack nodes: distinguish last-written morphed positions from
            // writes by stock variants, B9, or another node-owning module.
            foreach (var node in part.attachNodes)
            {
                Vector3 basePos, baseOrig;
                if (node == null || string.IsNullOrEmpty(node.id))
                {
                    continue;
                }

                if (servoOwned)
                {
                    if (!servoScaled || !servoPrefabNodeIds.Contains(node.id))
                    {
                        continue;
                    }

                    var servoOld = node.position;
                    Vector3 servoPosition, servoOrientation;
                    if (TryServoNodePose(node, total, servoMapped ? servoMoving : null,
                        servoMovingNodes, out servoPosition, out servoOrientation))
                    {
                        node.position = servoPosition;
                        node.orientation = servoOrientation;
                    }
                    // A live node may already include stock's new scale.
                    // Never scale it relatively when mapping is unavailable.
                    else
                    {
                        if (IsServoMovingNode(node, servoMovingNodes))
                        {
                            node.originalPosition = prefabNodeOrigPos[node.id];
                        }

                        continue;
                    }
                    node.originalPosition = ServoOriginalPosition(node, total, servoMovingNodes);
                    node.size = ScaledNodeSize(prefabNodeSize[node.id], prefabNodeOrientation[node.id], total);
                    nodeHistory.RecordStretched(node.id, node.position);
                    ScaleDebug.Change(part, "robotics", node.id + ".position", servoOld, node.position);
                    var servoDelta = node.position - servoOld;
                    if (editor && reason == NodeApplyReason.User && node.attachedPart != null &&
                        servoDelta.sqrMagnitude > 1e-12f)
                    {
                        if (node.attachedPart == part.parent)
                        {
                            selfMove -= servoDelta;
                        }
                        else if (moveChildren && node.attachedPart.parent == part)
                        {
                            childMoves.Add(new KeyValuePair<Part, Vector3>(node.attachedPart, servoDelta));
                        }
                    }
                    continue;
                }
                if (!prefabNodePos.TryGetValue(node.id, out basePos))
                {
                    // New dynamic node, introduced after module startup.
                    // There is no prefab pose to reconstruct; a foreign write
                    // is the best available unstretched source.
                    prefabNodePos[node.id] = node.position / f;
                    prefabNodeOrigPos[node.id] = node.originalPosition / f;
                    prefabNodeOrientation[node.id] = node.orientation;
                    prefabNodeSize[node.id] = node.size;
                    basePos = prefabNodePos[node.id];
                }
                nodeHistory.Seed(node.id, basePos, prefabNodeOrigPos[node.id],
                    prefabNodeOrientation[node.id], prefabNodeSize[node.id]);
                bool foreign = reason == NodeApplyReason.Foreign &&
                    !nodeHistory.WasWritten(node.id, node);
                var oldReference = PreviousNodeAnchor(node.id, node, f, foreign);
                // Subtype NODE definitions are immutable B9-native values.
                // Re-adopting the currently visible (possibly still stretched)
                // node here would overwrite the restored subtype baseline.
                if (foreign && !b9ConfiguredStackNodes.Contains(node.id))
                {
                    AdoptExternalNode(node.id, node, f);
                }

                if (preserveNativeForeignNodes)
                {
                    nodeHistory.RecordStretched(node.id, node.position);
                    continue;
                }
                basePos = prefabNodePos[node.id];
                baseOrig = prefabNodeOrigPos[node.id];

                Vector3 newPos = Vector3.Scale(basePos, total);
                var oldPos = node.position;
                var delta = newPos - oldReference;
                var oldOriginal = node.originalPosition;
                int oldSize = node.size;
                node.position = newPos;
                node.originalPosition = Vector3.Scale(baseOrig, total);
                // Rebuild node orientation from its unmorphed prefab baseline
                // before FaceMorphSupport.RebaseNodes captures it. Otherwise
                // each ordinary scale/edit would re-morph the prior normal.
                node.orientation = prefabNodeOrientation[node.id];
                node.size = ScaledNodeSize(prefabNodeSize[node.id],
                    prefabNodeOrientation[node.id], total);
                nodeHistory.RecordStretched(node.id, node.position);
                ScaleDebug.Change(part, "attach node", node.id + ".position",
                    oldPos, node.position);
                ScaleDebug.Change(part, "attach node", node.id + ".originalPosition",
                    oldOriginal, node.originalPosition);
                ScaleDebug.Change(part, "attach node", node.id + ".size",
                    oldSize, node.size);

                if (!editor || node.attachedPart == null || delta.sqrMagnitude < 1e-12f)
                {
                    continue;
                }

                if (node.attachedPart == part.parent)
                {
                    selfMove -= delta;
                }
                else if (moveChildren && node.attachedPart.parent == part)
                {
                    childMoves.Add(new KeyValuePair<Part, Vector3>(node.attachedPart, delta));
                }
            }

            // Our own surface-attach node
            if (hasSrfNode && part.srfAttachNode != null && (!servoOwned || servoScaled))
            {
                var surface = part.srfAttachNode;
                nodeHistory.Seed(NodeGeometryHistory.SurfaceId,
                    prefabSrfPos, prefabSrfPos, prefabSrfOrientation, prefabSrfSize);
                bool foreign = !servoOwned && reason == NodeApplyReason.Foreign &&
                    !nodeHistory.WasWritten(NodeGeometryHistory.SurfaceId, surface);
                var oldReference = PreviousNodeAnchor(
                    NodeGeometryHistory.SurfaceId, surface, f, foreign);
                if (foreign && !servoOwned)
                {
                    AdoptExternalNode(NodeGeometryHistory.SurfaceId, surface, f);
                }

                if (preserveNativeForeignNodes)
                {
                    nodeHistory.RecordStretched(NodeGeometryHistory.SurfaceId, surface.position);
                }
                else
                {
                    Vector3 newPos = Vector3.Scale(prefabSrfPos, total);
                    var oldPos = surface.position;
                    var oldOriginal = surface.originalPosition;
                    int oldSize = surface.size;
                    var delta = newPos - oldReference;
                    part.srfAttachNode.position = newPos;
                    part.srfAttachNode.originalPosition = newPos;
                    part.srfAttachNode.orientation = prefabSrfOrientation;
                    part.srfAttachNode.size = ScaledNodeSize(prefabSrfSize, prefabSrfOrientation, total);
                    nodeHistory.RecordStretched(NodeGeometryHistory.SurfaceId, surface.position);
                    ScaleDebug.Change(part, "attach node", "surface.position", oldPos, part.srfAttachNode.position);
                    ScaleDebug.Change(part, "attach node", "surface.originalPosition", oldOriginal, part.srfAttachNode.originalPosition);
                    ScaleDebug.Change(part, "attach node", "surface.size", oldSize, part.srfAttachNode.size);
                    if (editor && part.parent != null && part.srfAttachNode.attachedPart == part.parent)
                    {
                        selfMove -= delta;
                    }
                }
            }

            // Children surface-attached to us: scale their attach point with our surface.
            if (editor && moveChildren && !preserveNativeForeignNodes)
            {
                foreach (var child in part.children)
                {
                    if (child == null || child.srfAttachNode == null || child.srfAttachNode.attachedPart != part)
                    {
                        continue;
                    }
                    // Stack connections already have their own motion above.
                    bool stackAttached = false;
                    foreach (var stackNode in part.attachNodes)
                    {
                        if (stackNode != null && stackNode.attachedPart == child)
                        {
                            stackAttached = true;
                            break;
                        }
                    }

                    if (stackAttached)
                    {
                        continue;
                    }

                    var attachWorld = child.transform.TransformPoint(child.srfAttachNode.position);
                    var local = part.transform.InverseTransformPoint(attachWorld);
                    var delta = Vector3.Scale(local, ratio) - local;
                    // Defer this move until the mesh mapping is available,
                    // so the child is not moved by both the ratio and the mesh.
                    surfaceFallback[child] = delta;
                }
            }

            // Scale the model (meshes + colliders).
            if (!preserveNativeForeignNodes)
            {
                model.localScale = Vector3.Scale(prefabModelScale, total);
            }

            ScaleDebug.Change(part, "geometry", "model.localScale", priorModelScale,
                model.localScale, "prefab=" + ScaleDebug.Format(prefabModelScale));
            lastAcceptedScale = Target;
            visualEffects?.Apply(newScale);

            if (faceMorph != null && faceMorph.Valid)
            {
                // PartSculptor.Apply first resets every node to its
                // conventional non-morphed position. Include the *extra*
                // morph displacement in the same existing neighbour-move
                // calculation, otherwise normal scale edits can embed pods.
                Dictionary<AttachNode, Vector3> unMorphed = new Dictionary<AttachNode, Vector3>();
                if (editor)
                {
                    foreach (var n in part.attachNodes)
                    {
                        if (n != null)
                        {
                            unMorphed[n] = n.position;
                        }
                    }

                    if (part.srfAttachNode != null)
                    {
                        unMorphed[part.srfAttachNode] = part.srfAttachNode.position;
                    }
                }
                faceMorph.RebaseNodes();
                faceMorph.Apply(GetMorphFace(0), GetMorphFace(1), false);
                if (!HighLogic.LoadedSceneIsFlight ||
                    (!flightProceduralRestorePending && string.IsNullOrEmpty(faceMorph.Error) &&
                     !faceMorph.GeometryNeedsRestore(proceduralRings.Count, proceduralVertices.Count)))
                {
                    proceduralVertexVolumeFactor = faceMorph.VertexVolumeFactor;
                }

                if (editor)
                {
                    foreach (var node in unMorphed)
                    {
                        if (node.Key == null || node.Key.attachedPart == null)
                        {
                            continue;
                        }

                        var delta = node.Key.position - node.Value;
                        if (delta.sqrMagnitude < 1e-12f)
                        {
                            continue;
                        }

                        if (node.Key.attachedPart == part.parent)
                        {
                            selfMove -= delta;
                        }
                        else if (moveChildren && node.Key.attachedPart.parent == part)
                        {
                            childMoves.Add(new KeyValuePair<Part, Vector3>(
                                node.Key.attachedPart, delta));
                        }
                    }
                }
            }

            var surfaceDeltas = surfaceMotions != null ?
                faceMorph.SurfaceAttachmentDeltas(surfaceMotions) : null;
            foreach (var fallback in surfaceFallback)
            {
                Vector3 delta;
                if (surfaceDeltas == null || !surfaceDeltas.TryGetValue(fallback.Key, out delta))
                {
                    delta = fallback.Value;
                }

                if (delta.sqrMagnitude > 1e-12f)
                {
                    childMoves.Add(new KeyValuePair<Part, Vector3>(fallback.Key, delta));
                }
            }

            // Update B9 baseVolume from its immutable native value, before
            // considering other resources. B9 owns its own managed capacities.
            // Only refresh B9 resources in the editor: its flight refresh
            // intentionally zeros the amount and must not be invoked here.
            b9Support?.ApplyBaseVolumes(part, StretchVolumeFactor,
                    HighLogic.LoadedSceneIsEditor);
            // Called for initial load, direct edits, symmetry counterparts,
            // child stretching and changes originating from TweakScale.
            if (mftVolumeSupport != null &&
                mftVolumeSupport.Apply(part, StretchVolumeFactor,
                    Math.Pow(BaseFactor, 3d), HighLogic.LoadedSceneIsEditor))
            {
                resourceDisplayDirty = true;
            }

            ApplyResourceScaling(false);
            if (b9Support != null && b9Support.ReconcileManagedCapacities(part))
            {
                resourceDisplayDirty = true;
                if (HighLogic.LoadedSceneIsEditor && part.PartActionWindow != null)
                {
                    part.PartActionWindow.displayDirty = true;
                }
            }
            if (ScaleDebug.Enabled && ((newScale - oldScale).sqrMagnitude > 1e-10f ||
                !Mathf.Approximately(f, lastBase)))
            {
                float nativeMass = NativeDryMass(part.mass);
                double targetMass = ScaledDryMassTarget(nativeMass, default(ModifierStagingSituation));
                double nativeCost = BaseDryCost(0f);
                double targetCost = (nativeCost + TweakScaleCostAdjustment((float)nativeCost,
                    default(ModifierStagingSituation))) * ExponentFactor(exponentScaler != null ?
                    exponentScaler.CostExponent : 3d);
                ScaleDebug.Info(part, "mass", "prefab=" + ScaleDebug.Format(nativeMass) +
                    "; live Part.mass=" + ScaleDebug.Format(part.mass) +
                    "; target=" + ScaleDebug.Format(targetMass) +
                    "; exponent=" + ScaleDebug.Format(exponentScaler != null ? exponentScaler.MassExponent : 3d));
                ScaleDebug.Info(part, "cost", "prefab dry cost=" + ScaleDebug.Format(nativeCost) +
                    "; target=" + ScaleDebug.Format(targetCost) +
                    "; exponent=" + ScaleDebug.Format(exponentScaler != null ? exponentScaler.CostExponent : 3d));
            }
            bool crewCapacityChanged = false;
            if (exponentScaler != null)
            {
                exponentScaler.Apply(scaleX, scaleY, scaleZ);
                if (crewCapacityScaling != null)
                {
                    crewCapacityChanged = crewCapacityScaling.Apply(StretchVolumeFactor);
                }

                UpdateCalculatedValues();
            }
            dockingPorts?.Apply(Target * BaseFactor,
                b9Support != null);
            // The final face morph can change POSITION, ORIGINALPOSITION,
            // NORMAL and SIZE again. Save all of those as our own last write.
            nodeHistory.RecordFinal(part);
            if (!editor)
            {
                if (crewCapacityChanged)
                {
                    FireEditorShipModified();
                }

                return;
            }

            // Children are transform-children of this part in the editor, so a
            // self move carries them along; child deltas are applied on top.
            if (selfMove.sqrMagnitude > 0f)
            {
                var oldPosition = part.transform.position;
                part.transform.position += part.transform.TransformVector(selfMove);
                ScaleDebug.Change(part, "position", "self world position",
                    oldPosition, part.transform.position, "attachment move");
            }
            foreach (var kv in childMoves)
            {
                var oldChildPosition = kv.Key.transform.position;
                kv.Key.transform.position += part.transform.TransformVector(kv.Value);
                ScaleDebug.Change(kv.Key, "position", "child world position",
                    oldChildPosition, kv.Key.transform.position,
                    "moved by parent " + part.name);
            }

            if (HighLogic.LoadedSceneIsEditor && !Mathf.Approximately(pistonTravelScale, newScale.y))
            {
                ApplyStockPistonTravel(newScale.y, true);
            }

            if (fireModified || crewCapacityChanged)
            {
                FireEditorShipModified();
            }
        }
    }
}
