// Animation controllers, bindings, sampling and exported clips.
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
    internal static partial class MorphedPartExporter
    {
        // ModuleAnimateGeneric controls one Animation component. Put all the
        // retained clips on the welded MU root, but retain an independent
        // controller and clip for each source module, even for identical bays.
        internal sealed class WeldAnimationGroup
        {
            internal WeldSource Source;
            internal ConfigNode Module;
            internal string Name, OriginalName;
            internal string ConfigField = "animationName";
            internal float Duration;
            internal WrapMode Wrap;
            internal readonly List<WeldAnimationBinding> Bindings = new List<WeldAnimationBinding>();
        }
        internal sealed class WeldAnimationBinding
        {
            internal WeldSource Source;
            internal Animation Animation;
            internal AnimationClip Clip;
        }
        static bool IsWeldAnimationModule(ConfigNode module)
        { return module.GetValue("name") == "ModuleAnimateGeneric"; }
        internal static bool IsWeldLightModule(ConfigNode module)
        { return module.GetValue("name") == "ModuleLight"; }
        internal static bool IsWeldAnimationGroup(ConfigNode module)
        { return module.GetValue("name") == "ModuleAnimationGroup"; }
        // A drill is identified by a configured impact-based mining controller,
        // not by its localized title or model name.
        internal static bool HasWeldDrillImpact(WeldSource source)
        {
            ConfigNode config = source.Part.partInfo == null ? null : source.Part.partInfo.partConfig;
            return config != null && WeldConfigModules(config).Any(m =>
                (m.GetValue("name") == "ModuleResourceHarvester" ||
                 m.GetValue("name") == "ModuleAsteroidDrill" ||
                 m.GetValue("name") == "ModuleCometDrill") &&
                !string.IsNullOrEmpty(m.GetValue("ImpactTransform")));
        }
        static readonly string[] WeldGroupAnimationFields = { "deployAnimationName", "activeAnimationName" };
        internal static IEnumerable<string> WeldConfiguredAnimationNames(ConfigNode module)
        {
            if (HasWeldAnimationName(module)) yield return module.GetValue("animationName");
            if (IsWeldAnimationGroup(module))
                foreach (string field in WeldGroupAnimationFields)
                {
                    string name = module.GetValue(field);
                    if (!string.IsNullOrEmpty(name)) yield return name;
                }
        }
        // The FX controller owns a clip but does not own a thruster group.
        static bool IsRcsAnimationDriver(string type)
        { return type == "FXModuleAnimateRCS" || type == "FXModuleAdnimateRCS"; }
        internal static bool IsAnimatedWeldRcs(ConfigNode module)
        { return (IsWeldRcs(module) || IsRcsAnimationDriver(module.GetValue("name"))) &&
                !string.IsNullOrWhiteSpace(module.GetValue("animationName")); }
        static bool IsWeldAnimationController(ConfigNode module)
        { return IsAnimatedWeldRcs(module) || IsWeldAnimationModule(module) || IsWeldLightModule(module) ||
            (IsWeldNonTrackingSolar(module) && !string.IsNullOrEmpty(module.GetValue("animationName"))); }
        internal static bool HasWeldAnimationName(ConfigNode module)
        { return IsAnimatedWeldRcs(module) || IsWeldAnimationModule(module) || ((IsWeldLightModule(module) || IsWeldNonTrackingSolar(module)) && !string.IsNullOrEmpty(module.GetValue("animationName"))); }
        static bool IsWeldCargoBay(ConfigNode module)
        { return module.GetValue("name") == "ModuleCargoBay"; }

        static string WeldAnimationToken(string name)
        { return Regex.Replace(name ?? "animation", "[^A-Za-z0-9_.-]+", "_"); }

        static void PlanWeldAnimationPathNames(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(false)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values)), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                WeldSource source = sources[index];
                ConfigNode[] modules = WeldConfigModules(source.Config).ToArray();
                if (modules.Any(IsWeldAnimationController) || modules.Any(IsWeldNonTrackingSolar) || modules.Any(IsWeldAnimationGroup))
                    foreach (string name in source.Model.GetComponentsInChildren<Transform>(false)
                        .Where(t => t.GetComponentInParent<Part>() == source.Part && t.name.Contains("/")).Select(t => t.name).Distinct())
                        if (!source.TransformNames.ContainsKey(name) || source.TransformNames[name].Contains("/"))
                            ReserveWeldAnimationTransformName(source, name, index, used);
                foreach (ConfigNode light in modules.Where(IsWeldLightModule))
                {
                    ModuleLight live = FindWeldLiveLightModule(source, light);
                    if (live == null) throw new InvalidOperationException("Cannot match live ModuleLight on " + source.Part.partInfo.title);
                    var definition = Copy(light);
                    // The loaded model is authoritative, including ReStock changes.
                    definition.SetValue("lightName", live.lightName ?? "", true);
                    definition.SetValue("flareRendererName", live.flareRendererName ?? "", true);
                    definition.SetValue("movementTransformName", live.movementTransformName ?? "", true);
                    definition.SetValue("movementPitchTransformName", live.movementPitchTransformName ?? "", true);
                    definition.SetValue("movementRotateTransformName", live.movementRotateTransformName ?? "", true);
                    definition.SetValue("useAnimationDim", live.useAnimationDim.ToString(), true);
                    definition.SetValue("useAutoDim", live.useAutoDim.ToString(), true);
                    definition.SetValue("castLight", live.castLight.ToString(), true);
                    // An explicit color-controller link must be local to this original part.
                    // Do not accidentally link a dome light to the pod's color changer.
                    string colorChanger = live.colorChanger;
                    bool hasLocalColorChanger = !string.IsNullOrEmpty(colorChanger) && modules.Any(m =>
                        m.GetValue("name") == "ModuleColorChanger" && (m.GetValue("moduleID") ?? "colorChanger") == colorChanger);
                    if (hasLocalColorChanger && sources.Any(other => other != source && WeldConfigModules(other.Config).Any(m =>
                        m.GetValue("name") == "ModuleColorChanger" && (m.GetValue("moduleID") ?? "colorChanger") == colorChanger)))
                        throw new InvalidOperationException("Cannot weld light with ambiguous linked colorChanger ID '" + colorChanger + "'. Use distinct source controller IDs.");
                    definition.SetValue("colorChanger", hasLocalColorChanger ? colorChanger : "", true);
                    var renderers = source.Model.GetComponentsInChildren<MeshRenderer>(false)
                        .Where(r => r.enabled && r.GetComponentInParent<Part>() == source.Part).ToArray();
                    string renderer = live.lightMeshRendererName;
                    if (!renderers.Any(r => r.name == renderer)) renderer = renderers.FirstOrDefault()?.name;
                    if (!string.IsNullOrEmpty(renderer)) definition.SetValue("lightMeshRendererName", renderer, true);
                    // Use unique names across source parts, including nested LIGHT definitions.
                    foreach (ConfigNode node in new[] { definition }.Concat(definition.GetNodes("LIGHT")))
                        foreach (string field in new[] { "lightName", "lightMeshRendererName", "flareRendererName", "movementTransformName", "movementPitchTransformName", "movementRotateTransformName" })
                        {
                            string target = node.GetValue(field);
                            if (string.IsNullOrEmpty(target)) continue;
                            var matches = source.Model.GetComponentsInChildren<Transform>(false)
                                .Where(t => t.name == target && t.GetComponentInParent<Part>() == source.Part).ToArray();
                            if (matches.Length > 1) throw new InvalidOperationException("Ambiguous light transform '" + target + "' on " + source.Part.partInfo.title);
                            if (matches.Length == 1 && !source.TransformNames.ContainsKey(target))
                                ReserveWeldAnimationTransformName(source, target, index, used);
                            else if (matches.Length == 0)
                            {
                                // Avoid accidentally binding an identically named transform on a different part.
                                string absent = "weld_missing_light_" + index + "_" + WeldAnimationToken(target);
                                while (!used.Add(absent)) absent += "_";
                                node.SetValue(field, absent, true);
                                Log.Info("[weld-light] source target not found: " + field + "=" + target + "; part=" + source.Part.partInfo.name);
                            }
                        }
                    // Explicit module IDs prevent independent light controls from sharing identity.
                    definition.SetValue("moduleID", "weld_light_" + index.ToString(CultureInfo.InvariantCulture) + "_" + Array.IndexOf(modules, light).ToString(CultureInfo.InvariantCulture), true);
                    source.MergedDefinitions.Add(light, definition);
                }
                foreach (ConfigNode bay in modules.Where(IsWeldCargoBay))
                {
                    if (!WeldBool(bay, "useBayContainer", false)) continue;
                    string name = bay.GetValue("bayContainerName");
                    var matches = source.Model.GetComponentsInChildren<Collider>(false).Where(c => c.enabled &&
                        c.GetComponentInParent<Part>() == source.Part && c.transform.name == name).ToArray();
                    if (matches.Length != 1 || matches[0].transform.GetComponents<Collider>().Length != 1 ||
                        source.Model.GetComponentsInChildren<Transform>(false).Count(t => t.name == name && t.GetComponentInParent<Part>() == source.Part) != 1)
                        throw new InvalidOperationException("Cannot weld cargo bay: missing or ambiguous active bayContainerName '" + name + "' on " + source.Part.partInfo.title);
                    source.WeldCargoContainers.Add(matches[0]);
                    ReserveWeldAnimationTransformName(source, name, index, used);
                }
            }
        }
        static void ReserveWeldAnimationTransformName(WeldSource source, string name, int index, HashSet<string> used)
        {
            // Caller reserves only path-unsafe names and named bay containers.
            string stem = "weld_anim_path_" + index.ToString(CultureInfo.InvariantCulture) + "_" + WeldAnimationToken(name);
            string renamed = stem;
            int suffix = 0;
            while (!used.Add(renamed)) renamed = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
            source.TransformNames[name] = renamed;
        }
        // Match the selected config module to the actual live controller. A model
        // replacement can rename the clip without changing the module's identity.
        // Never guess between multiple controllers or choose an arbitrary clip.
        static ModuleAnimateGeneric FindWeldLiveAnimationModule(WeldSource source, ConfigNode module)
        {
            var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).OfType<ModuleAnimateGeneric>().ToArray();
            var configs = WeldConfigModules(source.Config).Where(IsWeldAnimationModule).ToArray();
            string name = module.GetValue("animationName");
            string id = module.GetValue("moduleID") ?? "genericAnim";
            var exact = live.Where(m => m.animationName == name && m.moduleID == id).ToArray();
            if (exact.Length == 1) return exact[0];
            if (exact.Length > 1) return null;
            var byId = live.Where(m => m.moduleID == id).ToArray();
            if (byId.Length == 1 && configs.Count(m => (m.GetValue("moduleID") ?? "genericAnim") == id) == 1)
                return byId[0];
            if (live.Length == 1 && configs.Length == 1) return live[0];
            return null;
        }
        static ModuleLight FindWeldLiveLightModule(WeldSource source, ConfigNode module)
        {
            var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).OfType<ModuleLight>().ToArray();
            var configs = WeldConfigModules(source.Config).Where(IsWeldLightModule).ToArray();
            string name = module.GetValue("lightName") ?? "toggleableLight";
            string id = module.GetValue("moduleID") ?? "lightModule";
            var exact = live.Where(m => m.lightName == name && m.moduleID == id).ToArray();
            if (exact.Length == 1 && configs.Count(m => (m.GetValue("lightName") ?? "toggleableLight") == name && (m.GetValue("moduleID") ?? "lightModule") == id) == 1) return exact[0];
            var byId = live.Where(m => m.moduleID == id).ToArray();
            if (byId.Length == 1 && configs.Count(m => (m.GetValue("moduleID") ?? "lightModule") == id) == 1) return byId[0];
            return live.Length == 1 && configs.Length == 1 ? live[0] : null;
        }
        static bool WeldAnimationRootIsUsable(WeldSource source, Animation animation)
        {
            if (animation == null || !animation.gameObject.activeInHierarchy ||
                animation.GetComponentInParent<Part>() != source.Part) return false;
            Transform root = animation.transform;
            return root == source.Model || root.IsChildOf(source.Model) || source.Model.IsChildOf(root);
        }
        static bool WeldClipUsable(AnimationClip clip)
        {
            // These clips are already registered on a legacy Animation component.
            // SampleAnimation is also usable for imported clips with legacy=false;
            // the exported MU contains newly reconstructed legacy transform curves.
            return clip != null && clip.length > 0 && !float.IsNaN(clip.length) && !float.IsInfinity(clip.length);
        }
        static AnimationClip FindWeldRegisteredClip(Animation animation, string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            AnimationClip clip = animation.GetClip(name);
            if (WeldClipUsable(clip)) return clip;
            var aliases = new List<AnimationClip>();
            foreach (AnimationState state in animation)
                if (state != null && WeldClipUsable(state.clip) && (state.name == name || state.clip.name == name) && !aliases.Contains(state.clip))
                    aliases.Add(state.clip);
            return aliases.Count == 1 ? aliases[0] : null;
        }
        static List<WeldAnimationBinding> ResolveWeldAnimationBindings(WeldSource source, ConfigNode module, out string actualName, string field = "animationName")
        {
            string requested = module.GetValue(field);
            actualName = requested;
            var bindings = new List<WeldAnimationBinding>();
            ModuleAnimateGeneric live = IsWeldAnimationModule(module) ? FindWeldLiveAnimationModule(source, module) : null;
            ModuleLight light = IsWeldLightModule(module) ? FindWeldLiveLightModule(source, module) : null;
            if (light != null) actualName = light.animationName;
            Animation controller = null;
            AnimationClip controllerClip = null;
            if (live != null)
            {
                if (!string.IsNullOrEmpty(live.animationName)) actualName = live.animationName;
                try
                {
                    controller = live.GetAnimation();
                    AnimationState state = live.GetState();
                    if (WeldAnimationRootIsUsable(source, controller) && state != null && WeldClipUsable(state.clip))
                    {
                        controllerClip = state.clip;
                        // AnimationState.name is the registered playback key, which
                        // can differ from both the config name and clip asset name.
                        if (!string.IsNullOrEmpty(state.name)) actualName = state.name;
                    }
                }
                catch (Exception ex)
                {
                    Log.Info("[weld-animation] live controller lookup failed: " + ex.Message);
                }
            }
            // Stock lookup plus the owned hierarchy: a controller can be on the
            // part root rather than below model. Inspect inactive objects for
            // diagnostics, but never export inactive variant geometry.
            var candidates = new List<Animation>();
            if (controller != null) candidates.Add(controller);
            try
            {
                Animation[] stock = source.Part.FindModelAnimators(actualName);
                if (stock != null) candidates.AddRange(stock);
            }
            catch (Exception ex) { Log.Info("[weld-animation] stock lookup failed: " + ex.Message); }
            candidates.AddRange(source.Part.GetComponentsInChildren<Animation>(true));
            foreach (Animation animation in candidates.Where(a => a != null).Distinct())
            {
                Transform owner = animation.transform;
                while (owner != null && owner.GetComponent<Part>() == null) owner = owner.parent;
                if (owner != source.Part.transform) continue;
                AnimationClip clip = animation == controller && controllerClip != null ? controllerClip : FindWeldRegisteredClip(animation, actualName);
                bool usableRoot = WeldAnimationRootIsUsable(source, animation);
                if (usableRoot && WeldClipUsable(clip))
                    bindings.Add(new WeldAnimationBinding { Source = source, Animation = animation, Clip = clip });
                else if (bindings.Count == 0)
                {
                    var names = new List<string>();
                    foreach (AnimationState state in animation)
                        if (state != null) names.Add(state.name + " -> " + (state.clip == null ? "<null>" : state.clip.name));
                    if (MorphedPartExportWindow.logAnimations) Log.Info("[weld-animation] inspected part=" + source.Part.partInfo.name + "; root=" + animation.transform.name +
                        "; active=" + animation.gameObject.activeInHierarchy + "; usableRoot=" + usableRoot + "; states=" + string.Join(", ", names.ToArray()));
                }
            }
            if (light != null && bindings.Count != 0)
            {
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var binding in bindings)
                {
                    var registered = new List<string>();
                    foreach (AnimationState state in binding.Animation)
                        if (state != null && state.clip == binding.Clip) registered.Add(state.name);
                    if (registered.Contains(actualName)) keys.Add(actualName);
                    else if (registered.Count == 1) keys.Add(registered[0]);
                    else throw new InvalidOperationException("Ambiguous registered light animation on " + source.Part.partInfo.title);
                }
                if (keys.Count != 1) throw new InvalidOperationException("Conflicting registered light animation names on " + source.Part.partInfo.title);
                actualName = keys.First();
            }
            if (MorphedPartExportWindow.logAnimations) Log.Info("[weld-animation] resolve part=" + source.Part.partInfo.name + "; configured=" + requested +
                "; live=" + (light != null ? light.animationName : (live == null ? "<unmatched>" : live.animationName)) + "; resolved=" + actualName + "; bindings=" + bindings.Count);
            foreach (var binding in bindings)
                if (MorphedPartExportWindow.logAnimations) Log.Info("[weld-animation] resolved clip=" + binding.Clip.name + "; root=" + binding.Animation.transform.name +
                    "; legacy=" + binding.Clip.legacy + "; duration=" + binding.Clip.length);
            return bindings;
        }
        // Never invent an emissive target from an arbitrary renderer. Only a named
        // source lens with one supported material and no source color controller
        // may receive the missing-animation fallback.
        static void PlanWeldLightEmissionFallback(WeldSource source, ConfigNode module, ConfigNode definition)
        {
            if (!WeldBool(definition, "castLight", true) || !string.IsNullOrEmpty(definition.GetValue("colorChanger"))) return;
            ModuleLight live = FindWeldLiveLightModule(source, module);
            string target = live == null ? null : live.lightMeshRendererName;
            if (string.IsNullOrEmpty(target) || target != definition.GetValue("lightMeshRendererName")) return;
            var matches = source.Model.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled &&
                r.name == target && r.GetComponentInParent<Part>() == source.Part).ToArray();
            if (matches.Length != 1) return;
            Material[] slots = matches[0].sharedMaterials;
            if (slots.Length != 1 || slots[0] == null || !slots[0].HasProperty("_EmissiveColor")) return;
            if (WeldConfigModules(source.Config).Any(m => m.GetValue("name") == "ModuleColorChanger" &&
                WeldColorRenderers(source, m).Any(r => r == matches[0]))) return;
            string id = definition.GetValue("moduleID");
            if (string.IsNullOrEmpty(id)) return;
            source.LightEmissionFallbackIds.Add(id);
            Log.Info("[weld-light] planned missing-animation emissive fallback; moduleID=" + id + "; lens=" + target);
        }
        static bool SetWeldLightEmissionFallback(ConfigNode cfg, ConfigNode marker, List<WeldSource> sources, bool removeFunctionality)
        {
            var planned = new HashSet<string>(sources.SelectMany(s => s.LightEmissionFallbackIds), StringComparer.Ordinal);
            string value = removeFunctionality ? "" : string.Join(",", WeldConfigModules(cfg).Where(m => IsWeldLightModule(m) &&
                planned.Contains(m.GetValue("moduleID")) && string.IsNullOrEmpty(m.GetValue("animationName")) &&
                string.IsNullOrEmpty(m.GetValue("colorChanger")) && WeldBool(m, "useAutoDim", false) &&
                !WeldBool(m, "useAnimationDim", false) && WeldBool(m, "castLight", true))
                .Select(m => m.GetValue("moduleID")).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToArray());
            string[] prior = marker.GetValues("lightEmissionFallback");
            if (value.Length == 0 && prior.Length == 0 || prior.Length == 1 && prior[0] == value) return false;
            while (marker.HasValue("lightEmissionFallback")) marker.RemoveValue("lightEmissionFallback");
            if (value.Length != 0) marker.AddValue("lightEmissionFallback", value);
            return true;
        }
        // ModuleAnimationGroup (e.g. stock drills) controls two independent clips.
        // Keep one controller definition per source module, but plan each clip
        // separately in the same global namespace as every other welded clip.
        static void PlanWeldGroupAnimations(WeldSource source, ConfigNode module,
            List<WeldAnimationGroup> groups, HashSet<string> localNames, HashSet<string> resolvedNames)
        {
            var loaded = WeldConfigModules(source.Part.partInfo.partConfig).Where(IsWeldAnimationGroup).ToArray();
            var configured = WeldConfigModules(source.Config).Where(IsWeldAnimationGroup).ToArray();
            var matching = loaded.Where(m => WeldGroupAnimationFields.All(field =>
                (m.GetValue(field) ?? "") == (module.GetValue(field) ?? ""))).ToArray();
            ConfigNode effective = matching.Length == 1 ? matching[0] :
                loaded.Length == 1 && configured.Length == 1 ? loaded[0] : null;
            if (effective == null)
                throw new InvalidOperationException("Cannot match ModuleAnimationGroup on " + source.Part.partInfo.title +
                    ". Try After ModuleManager patches.");
            ConfigNode definition = Copy(module);
            foreach (string field in WeldGroupAnimationFields)
            {
                string originalName = effective.GetValue(field) ?? "";
                if (effective.GetValues(field).Length > 1)
                    throw new InvalidOperationException("Duplicate " + field + " on " + source.Part.partInfo.title);
                while (definition.HasValue(field)) definition.RemoveValue(field);
                definition.AddValue(field, originalName);
                if (string.IsNullOrEmpty(originalName)) continue; // optional clip
                if (!localNames.Add(originalName))
                    throw new InvalidOperationException("Duplicate controller animation '" + originalName + "' on " + source.Part.partInfo.title);
                string actualName;
                var bindings = ResolveWeldAnimationBindings(source, effective, out actualName, field);
                if (bindings.Count == 0 || !resolvedNames.Add(actualName))
                    throw new InvalidOperationException("Cannot weld " + field + " '" + originalName + "' on " + source.Part.partInfo.title +
                        ": missing or ambiguous live animation. See [weld-animation] in KSP.log.");
                float duration = bindings.Max(b => b.Clip.length);
                WrapMode wrap = bindings[0].Clip.wrapMode;
                if (bindings.Any(b => Mathf.Abs(b.Clip.length - duration) > 0.0001f || b.Clip.wrapMode != wrap))
                    throw new InvalidOperationException("Incompatible animation durations or wrap modes for '" + originalName + "' on " + source.Part.partInfo.title);
                var group = new WeldAnimationGroup { Source = source, Module = module, Name = actualName,
                    OriginalName = originalName, ConfigField = field, Duration = duration, Wrap = wrap };
                group.Bindings.AddRange(bindings);
                groups.Add(group);
                source.OwnedAnimationGroups.Add(group);
            }
            source.MergedDefinitions.Add(module, definition);
            source.GeneralModuleCopies.Add(module, 1);
        }

        static void PlanWeldAnimations(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var groups = new List<WeldAnimationGroup>();
            for (int index = 0; index < sources.Count; ++index)
            {
                WeldSource source = sources[index];
                var localNames = new HashSet<string>(StringComparer.Ordinal);
                var resolvedNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (ConfigNode module in WeldConfigModules(source.Config).Where(m => IsWeldAnimationController(m) || IsWeldNonTrackingSolar(m) || IsWeldAnimationGroup(m)))
                {
                    if (IsWeldAnimationGroup(module))
                    {
                        if (RetainWeldConfigModule(source, module))
                            PlanWeldGroupAnimations(source, module, groups, localNames, resolvedNames);
                        continue;
                    }
                    if (!RetainWeldConfigModule(source, module)) continue;
                    // Each RCS controller gets a separate exported clip even when
                    // multiple controllers on this part reference the same source clip.
                    bool isRcs = IsAnimatedWeldRcs(module);
                    bool isLight = IsWeldLightModule(module);
                    bool isSolar = IsWeldNonTrackingSolar(module);
                    ConfigNode animationConfig = isSolar ? source.MergedDefinitions[module] : module;
                    string originalName = animationConfig.GetValue("animationName");
                    if (isSolar && string.IsNullOrEmpty(originalName)) continue;
                    if (!isRcs && !isLight && (string.IsNullOrEmpty(originalName) || !localNames.Add(originalName)))
                        throw new InvalidOperationException("Missing or duplicate controller animationName on " + source.Part.partInfo.title);
                    string actualName;
                    var bindings = ResolveWeldAnimationBindings(source, animationConfig, out actualName);
                    ConfigNode definition = isLight || isSolar ? source.MergedDefinitions[module] : Copy(module);
                    if (isLight && bindings.Count == 0)
                    {
                        // ModuleLight can retain a legacy animation name and dim flag
                        // even when its loaded model has no such Animation clip.
                        // Keep the light controller and use stock automatic dimming
                        // instead of inventing a clip or rejecting the entire weld.
                        bool animationDim = WeldBool(definition, "useAnimationDim", false);
                        bool autoDim = animationDim || WeldBool(definition, "useAutoDim", false);
                        while (definition.HasValue("animationName")) definition.RemoveValue("animationName");
                        definition.AddValue("animationName", "");
                        while (definition.HasValue("useAnimationDim")) definition.RemoveValue("useAnimationDim");
                        definition.AddValue("useAnimationDim", "False");
                        while (definition.HasValue("useAutoDim")) definition.RemoveValue("useAutoDim");
                        definition.AddValue("useAutoDim", autoDim.ToString());
                        if (animationDim && autoDim) PlanWeldLightEmissionFallback(source, module, definition);
                        Log.Info("[weld-light] no usable animation; using non-animation light control: part=" +
                            source.Part.partInfo.name + "; configured=" + originalName + "; resolved=" + actualName +
                            "; previousAnimationDim=" + animationDim + "; useAnimationDim=False; useAutoDim=" + autoDim);
                        continue;
                    }
                    if (bindings.Count == 0)
                        throw new InvalidOperationException("Cannot weld animation '" + originalName + "' on " + source.Part.partInfo.title +
                            ": no usable live legacy Animation clip (resolved name '" + actualName + "'). See [weld-animation] in KSP.log; check the config source or choose a static weld.");
                    if (!isRcs && !resolvedNames.Add(actualName))
                        throw new InvalidOperationException("Multiple animation modules resolve to '" + actualName + "' on " + source.Part.partInfo.title);
                    float duration = bindings.Max(b => b.Clip.length);
                    WrapMode wrap = bindings[0].Clip.wrapMode;
                    if (bindings.Any(b => Mathf.Abs(b.Clip.length - duration) > 0.0001f || b.Clip.wrapMode != wrap))
                        throw new InvalidOperationException("Animation '" + originalName + "' has incompatible durations or wrap modes on " + source.Part.partInfo.title);
                    while (definition.HasValue("animationName")) definition.RemoveValue("animationName");
                    definition.AddValue("animationName", actualName);
                    // A crew-changing airlock cannot distinguish occupants of another
                    // source cabin once both are one Part. Keep the PART capacity fixed.
                    if (IsWeldAnimationModule(module) && ConfigNumber(module, "CrewCapacity", 0) > 0 &&
                        sources.Any(other => other != source && !HasWeldSeparator(other.Part) && other.Part.CrewCapacity > 0))
                    {
                        while (definition.HasValue("CrewCapacity")) definition.RemoveValue("CrewCapacity");
                        definition.AddValue("CrewCapacity", "0");
                        source.FixedAirlockCrewModules.Add(module);
                        Log.Info("[weld-airlock] disabled dynamic crew capacity on " + source.Part.partInfo.name);
                    }
                    // Preserve remaining controller restrictions.
                    string restricted = module.GetValue("restrictedNode");
                    if (!string.IsNullOrEmpty(restricted))
                    {
                        string mapped = RemapWeldNodeName(restricted, source.AttachmentNodeNames);
                        if (mapped == restricted) mapped = ""; // original node was consumed
                        definition.SetValue("restrictedNode", mapped, true);
                    }
                    // Do not merge controllers from different source parts, even
                    // when their clip names, durations and settings are identical.
                    var group = new WeldAnimationGroup { Source = source, Module = module, Name = actualName,
                        OriginalName = originalName, Duration = duration, Wrap = wrap };
                    groups.Add(group);
                    if (!isRcs && !isLight && !isSolar) definition.SetValue("layer", groups.Count.ToString(CultureInfo.InvariantCulture), true);
                    if (!isLight && !isSolar) source.MergedDefinitions.Add(module, definition);
                    if (!isRcs) source.GeneralModuleCopies.Add(module, 1);
                    source.OwnedAnimationGroups.Add(group);
                    if (!isRcs) source.AnimationProviders.Add(module, group);
                    group.Bindings.AddRange(bindings);
                }
            }
            // Number every occurrence of a duplicate registered name, including
            // the first. Reserve all original names to avoid stealing e.g. Doors_1
            // from an independent clip. Allocation follows source/module order.
            var nameCounts = groups.GroupBy(g => g.Name, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
            var reservedNames = new HashSet<string>(nameCounts.Keys, StringComparer.Ordinal);
            var usedNames = new HashSet<string>(StringComparer.Ordinal);
            var nextSuffix = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (WeldAnimationGroup group in groups)
            {
                string name = group.Name;
                bool duplicate = nameCounts[name] > 1;
                int duplicateNumber = 0;
                bool safe = !string.IsNullOrWhiteSpace(name) && name == name.Trim() &&
                    name.IndexOfAny(new[] { '\r', '\n', '{', '}', '#' }) < 0 && !name.Contains("//");
                if (safe && nameCounts[name] == 1)
                {
                    usedNames.Add(name);
                }
                else
                {
                    string stem = safe ? name : WeldAnimationToken(name);
                    if (string.IsNullOrEmpty(stem)) stem = "animation";
                    int suffix;
                    nextSuffix.TryGetValue(stem, out suffix);
                    do
                    {
                        name = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                    }
                    while (reservedNames.Contains(name) || !usedNames.Add(name));
                    nextSuffix[stem] = suffix;
                    if (duplicate) duplicateNumber = suffix;
                }
                group.Name = name;
                ConfigNode definition = group.Source.MergedDefinitions[group.Module];
                // Remove duplicate values, including from original config files.
                if (IsWeldAnimationGroup(group.Module))
                {
                    while (definition.HasValue(group.ConfigField)) definition.RemoveValue(group.ConfigField);
                    definition.AddValue(group.ConfigField, group.Name);
                }
                else
                {
                    while (definition.HasValue("animationName")) definition.RemoveValue("animationName");
                    definition.AddValue("animationName", group.Name);
                }
                if (duplicateNumber > 0)
                    NumberWeldAnimationActions(group, definition, duplicateNumber);
                if (MorphedPartExportWindow.logAnimations) Log.Info("[weld-animation] final binding: configured=" + group.OriginalName +
                    "; exported=" + group.Name + "; " + group.ConfigField + "=" + definition.GetValue(group.ConfigField));
            }
            // Retain the first scalar ID for compatibility; disambiguate later
            // controllers sharing that ID (including the stock implicit default).
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var reserved = new HashSet<string>(groups.Select(g => g.Module.GetValue("moduleID") ?? "genericAnim"), StringComparer.Ordinal);
            foreach (WeldAnimationGroup group in groups)
            {
                if (IsAnimatedWeldRcs(group.Module)) continue;
                if (IsWeldLightModule(group.Module) || IsWeldNonTrackingSolar(group.Module) || IsWeldAnimationGroup(group.Module)) continue;
                string id = group.Module.GetValue("moduleID") ?? "genericAnim";
                if (ids.Add(id)) continue;
                string unique = group.Name;
                while (reserved.Contains(unique) || !ids.Add(unique)) unique += "_";
                group.Source.MergedDefinitions[group.Module].SetValue("moduleID", unique, true);
            }
        }
        // Use the same number as the MU clip suffix for PAW events and action groups.
        // Resolve localization before appending the suffix; a modified #autoLOC key
        // would not be recognized by the stock module.
        static void NumberWeldAnimationActions(WeldAnimationGroup group, ConfigNode definition, int number)
        {
            if (!IsWeldAnimationModule(group.Module)) return;
            ModuleAnimateGeneric live = FindWeldLiveAnimationModule(group.Source, group.Module);
            string suffix = " (" + number.ToString(CultureInfo.InvariantCulture) + ")";
            foreach (string field in new[] { "startEventGUIName", "endEventGUIName", "actionGUIName" })
            {
                string label = definition.GetValue(field);
                if (label == null && live != null)
                    label = field == "startEventGUIName" ? live.startEventGUIName :
                        field == "endEventGUIName" ? live.endEventGUIName : live.actionGUIName;
                // Stock ModuleAnimateGeneric defaults all three fields to this key.
                if (string.IsNullOrWhiteSpace(label)) label = "#autoLOC_6001354";
                label = ResolveDisplayText(label);
                if (string.IsNullOrWhiteSpace(label) || label == "#autoLOC_6001354") label = "Toggle";
                while (definition.HasValue(field)) definition.RemoveValue(field);
                definition.AddValue(field, LocalizationValue(label + suffix));
            }
        }
        // A cargo bay has a spatial shielding volume. Keep one MODULE per bay
        // and point it to the independently retained source animation controller.
        static void PlanWeldCargoBays(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            var finalIndices = new Dictionary<WeldAnimationGroup, int>();
            int index = 0;
            foreach (WeldSource source in sources)
                foreach (ConfigNode module in WeldConfigModules(source.Config))
                {
                    if (!RetainWeldConfigModule(source, module)) continue;
                    WeldAnimationGroup group;
                    if (source.AnimationProviders.TryGetValue(module, out group)) finalIndices.Add(group, index);
                    ++index;
                }
            foreach (WeldSource source in sources)
            {
                ConfigNode[] modules = WeldConfigModules(source.Config).ToArray();
                foreach (ConfigNode bay in modules.Where(IsWeldCargoBay))
                {
                    int localIndex, finalIndex;
                    WeldAnimationGroup group;
                    if (!int.TryParse(bay.GetValue("DeployModuleIndex") ?? "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out localIndex) ||
                        localIndex < 0 || localIndex >= modules.Length ||
                        !source.AnimationProviders.TryGetValue(modules[localIndex], out group) || !finalIndices.TryGetValue(group, out finalIndex))
                        throw new InvalidOperationException("Cannot weld cargo bay on " + source.Part.partInfo.title +
                            ": DeployModuleIndex does not reference a retained ModuleAnimateGeneric. Check the config source or choose a static weld.");
                    ConfigNode definition = Copy(bay);
                    definition.SetValue("DeployModuleIndex", finalIndex.ToString(CultureInfo.InvariantCulture), true);
                    Vector3 center = Vector3.zero;
                    if (bay.HasValue("lookupCenter") && !B9PartSwitchSupport.TryReadNodeVector(bay.GetValue("lookupCenter"), out center))
                        throw new InvalidOperationException("Invalid cargo bay lookupCenter on " + source.Part.partInfo.title);
                    // Source coordinates are part-local; move and rotate the
                    // center into the welded reference part's coordinate frame.
                    definition.SetValue("lookupCenter", Vector(WeldPoint(source, center)), true);
                    foreach (string field in new[] { "nodeInnerAftID", "nodeInnerForeID", "nodeOuterAftID", "nodeOuterForeID" })
                    {
                        string old = bay.GetValue(field);
                        if (string.IsNullOrEmpty(old)) continue;
                        string mapped = RemapWeldNodeName(old, source.AttachmentNodeNames);
                        definition.SetValue(field, mapped == old ? "" : mapped, true);
                    }
                    string container;
                    if (bay.HasValue("bayContainerName") && source.TransformNames.TryGetValue(bay.GetValue("bayContainerName"), out container))
                        definition.SetValue("bayContainerName", container, true);
                    source.MergedDefinitions.Add(bay, definition);
                    source.CargoAnimationProviders.Add(bay, group);
                }
            }
        }
        static bool IsWeldDockingNode(ConfigNode module)
        { return module.GetValue("name") == "ModuleDockingNode"; }

        // Resolve source-local absolute indices against the unfiltered selected config,
        // then carry the canonical exported animation name rather than a stale index.
        static void PlanWeldDockingAnimations(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality) return;
            foreach (WeldSource source in sources)
            {
                var original = source.OriginalModuleSlots;
                var originalDocks = original.Where(IsWeldDockingNode).ToArray();
                var docks = WeldConfigModules(source.Config).Where(IsWeldDockingNode).ToArray();
                var animations = WeldConfigModules(source.Config).Where(IsWeldAnimationModule).ToArray();
                for (int i = 0; i < docks.Length; ++i)
                {
                    ConfigNode dock = docks[i];
                    if (!RetainWeldConfigModule(source, dock) || !dock.HasValue("deployAnimationController")) continue;
                    int local;
                    if (docks.Length != originalDocks.Length || dock.GetValues("deployAnimationController").Length != 1 ||
                        !int.TryParse(originalDocks[i].GetValue("deployAnimationController"), NumberStyles.Integer, CultureInfo.InvariantCulture, out local))
                        throw new InvalidOperationException("Cannot resolve docking deployAnimationController on " + source.Part.partInfo.title + ". Check the config source.");
                    if (local == -1) continue; // stock no-controller sentinel
                    if (local < 0 || local >= original.Length || !IsWeldAnimationModule(original[local]))
                        throw new InvalidOperationException("Docking deployAnimationController on " + source.Part.partInfo.title +
                            " does not reference a source ModuleAnimateGeneric. Check the config source.");
                    int ordinal = original.Take(local).Count(IsWeldAnimationModule);
                    WeldAnimationGroup group;
                    if (animations.Length != original.Count(IsWeldAnimationModule) || ordinal >= animations.Length ||
                        !RetainWeldConfigModule(source, animations[ordinal]) ||
                        !source.AnimationProviders.TryGetValue(animations[ordinal], out group))
                        throw new InvalidOperationException("Cannot retain docking deployment animation on " + source.Part.partInfo.title + ". Check the config source.");
                    source.DockingAnimationProviders.Add(dock, group.Name);
                }
            }
        }

        // Use final MODULE order, after all consolidation, omission and saved fuel edits.
        // In an edited preview validate rather than silently changing the user's binding.
        static void ResolveWeldDockingIndices(ConfigNode cfg, List<WeldSource> sources, bool validateOnly)
        {
            var modules = WeldConfigModules(cfg).ToArray();
            var docks = modules.Where(IsWeldDockingNode).ToArray();
            var planned = sources.SelectMany(source => WeldConfigModules(source.Config)
                .Where(m => IsWeldDockingNode(m) && RetainWeldConfigModule(source, m))
                .Select(m => new { Source = source, Module = m })).ToArray();
            if (docks.Length != planned.Length)
                throw new InvalidOperationException("Weld docking definitions were added or removed. Reset to generated docking bindings.");
            for (int i = 0; i < docks.Length; ++i)
            {
                string clip;
                if (!planned[i].Source.DockingAnimationProviders.TryGetValue(planned[i].Module, out clip))
                {
                    // Preserve absent and explicit -1 values; do not create a controller.
                    if (validateOnly && !docks[i].GetValues("deployAnimationController").SequenceEqual(planned[i].Module.GetValues("deployAnimationController")))
                        throw new InvalidOperationException("Docking deployAnimationController was changed in the config preview. Reset to generated docking bindings.");
                    continue;
                }
                var matches = Enumerable.Range(0, modules.Length).Where(j => IsWeldAnimationModule(modules[j]) &&
                    modules[j].GetValue("animationName") == clip).ToArray();
                if (matches.Length != 1)
                    throw new InvalidOperationException("Cannot uniquely resolve welded docking animation '" + clip + "'.");
                string index = matches[0].ToString(CultureInfo.InvariantCulture);
                if (validateOnly)
                {
                    if (docks[i].GetValues("deployAnimationController").Length != 1 || docks[i].GetValue("deployAnimationController") != index)
                        throw new InvalidOperationException("Docking deployAnimationController no longer points to '" + clip + "'. Reset to generated module order or correct the index.");
                }
                else
                {
                    while (docks[i].HasValue("deployAnimationController")) docks[i].RemoveValue("deployAnimationController");
                    docks[i].AddValue("deployAnimationController", index);
                    Log.Info("[weld-docking] animation=" + clip + "; deployAnimationController=" + index);
                }
            }
        }

        // Check the native loader's registered state keys, not just the clip asset
        // names or the strings that were written into the MU file. Inactive model
        // prefabs are expected at this stage; ownership still matters on vessels.
        internal static bool CheckWeldLoadedAnimationNames(GameObject root, IEnumerable<string> expected,
            string phase, Part owner = null)
        {
            var names = expected.Distinct(StringComparer.Ordinal).ToArray();
            if (names.Length == 0) return true;
            if (root == null) return false;
            var states = new List<string>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Animation animation in root.GetComponentsInChildren<Animation>(true))
            {
                if (owner != null)
                {
                    Transform t = animation.transform;
                    while (t != null && t.GetComponent<Part>() == null) t = t.parent;
                    if (t != owner.transform) continue;
                }
                foreach (AnimationState state in animation)
                {
                    if (state == null || state.clip == null || string.IsNullOrEmpty(state.name)) continue;
                    states.Add(animation.transform.name + ":" + state.name + " -> " + state.clip.name);
                    int count;
                    counts.TryGetValue(state.name, out count);
                    counts[state.name] = count + 1;
                }
            }
            bool valid = true;
            foreach (string name in names)
            {
                int count = 0;
                if (!string.IsNullOrEmpty(name)) counts.TryGetValue(name, out count);
                if (count != 1) valid = false;
                ScaleDebug.RestoreWarning("[weld-animation] " + phase + "; animationName=" + name +
                    "; registeredStates=" + count + "; available=" + string.Join(", ", states.ToArray()));
            }
            return valid;
        }
    }

    internal sealed partial class StaticMuWriter
    {
        // Unity's runtime API exposes clips and sampling, not the UnityEditor
        // curve-binding API. Sample only transforms on an isolated hierarchy;
        // never play an animation on a live craft or mutate its source objects.
        sealed class WeldSampleNode
        {
            internal Transform Source, Sample;
            internal string Path;
            internal bool ActiveSelf, Exported;
            internal Vector3 Position, Scale;
            internal Quaternion Rotation;
            internal float[,] Values;
            internal readonly List<WeldSampleChannel> Extra = new List<WeldSampleChannel>();
            internal Light SampleLight, SourceLight;
            internal MeshRenderer SampleRenderer, SourceRenderer;
            internal Material SampleMaterial;
        }
        sealed class WeldSampleChannel
        {
            internal string Property;
            internal int BindingType;
            internal Func<float> Read;
            internal float Baseline;
            internal float[] Values;
        }
        sealed class WeldSampleCurve
        {
            internal string Path, Property;
            internal int BindingType;
            internal float[] Times, Values;
        }
        static bool WeldAnimationOwns(Part owner, Transform t)
        {
            for (; t != null; t = t.parent)
            {
                Part p = t.GetComponent<Part>();
                if (p != null) return p == owner;
            }
            return false;
        }
        static string WeldAnimationPath(MorphedPartExporter.WeldSource source, Transform target, int sourceIndex)
        {
            var segments = new List<string>();
            for (Transform t = target; t != null; t = t.parent)
            {
                string name = MorphedPartExporter.WeldExportTransformName(source, t);
                if (name.Contains("/")) throw new InvalidOperationException("Invalid welded animation path: " + name);
                if (t != source.Model)
                {
                    int matches = 0;
                    foreach (Transform sibling in t.parent)
                        if (sibling.gameObject.activeInHierarchy && WeldAnimationOwns(source.Part, sibling) &&
                            MorphedPartExporter.WeldExportTransformName(source, sibling) == name) ++matches;
                    if (matches > 1)
                    {
                        // Unity paths cannot select a sibling by ordinal. Keep the shared
                        // nozzle name and introduce an identity parent in the MU only.
                        string wrapper;
                        if (!source.AnimationParents.TryGetValue(t, out wrapper))
                        {
                            int ordinal = source.AnimationParents.Count;
                            do { wrapper = "weld_anim_node_" + (++ordinal).ToString(CultureInfo.InvariantCulture); }
                            while (source.AnimationParents.ContainsValue(wrapper) ||
                                source.LegacyTransforms.Any(x => x.Name == wrapper) ||
                                source.Model.GetComponentsInChildren<Transform>(false).Any(x =>
                                    MorphedPartExporter.WeldExportTransformName(source, x) == wrapper));
                            source.AnimationParents.Add(t, wrapper);
                        }
                        segments.Add(name);
                        segments.Add(wrapper);
                        continue;
                    }
                    if (matches == 0) throw new InvalidOperationException("Missing welded animation target: " + name);
                }
                segments.Add(name);
                if (t == source.Model)
                {
                    segments.Add(MorphedPartExporter.WeldWrapperName(source, sourceIndex));
                    segments.Reverse();
                    return string.Join("/", segments.ToArray());
                }
            }
            throw new InvalidOperationException("Animation target is outside the welded model: " + target.name);
        }
        static void BuildWeldSampleHierarchy(MorphedPartExporter.WeldSource source, Transform live, Transform sample,
            List<WeldSampleNode> nodes)
        {
            sample.localPosition = live.localPosition;
            sample.localRotation = live.localRotation;
            sample.localScale = live.localScale;
            var node = new WeldSampleNode { Source = live, Sample = sample, ActiveSelf = live.gameObject.activeSelf,
                Exported = live.gameObject.activeInHierarchy, Position = live.localPosition, Rotation = live.localRotation, Scale = live.localScale };
            nodes.Add(node);
            foreach (Transform child in live)
            {
                if (!WeldAnimationOwns(source.Part, child)) continue;
                var clone = new GameObject(child.name);
                clone.hideFlags = HideFlags.HideAndDontSave;
                clone.transform.SetParent(sample, false);
                clone.SetActive(child.gameObject.activeSelf);
                BuildWeldSampleHierarchy(source, child, clone.transform, nodes);
            }
        }
        static void AddWeldSampleChannel(WeldSampleNode node, string property, int type, Func<float> read)
        {
            node.Extra.Add(new WeldSampleChannel { Property = property, BindingType = type, Read = read, Baseline = read() });
        }
        static void CopyWeldSampleLight(Light source, Light target)
        {
            target.type = source.type; target.intensity = source.intensity;
            target.range = source.range; target.color = source.color;
            target.spotAngle = source.spotAngle; target.enabled = false;
        }
        static void PrepareWeldLightSamples(List<WeldSampleNode> nodes)
        {
            foreach (WeldSampleNode node in nodes.Where(n => n.Exported))
            {
                node.SourceLight = node.Source.GetComponent<Light>();
                if (node.SourceLight != null)
                {
                    node.SampleLight = node.Sample.gameObject.AddComponent<Light>();
                    CopyWeldSampleLight(node.SourceLight, node.SampleLight);
                    Light l = node.SampleLight;
                    AddWeldSampleChannel(node, "m_Intensity", 2, () => l.intensity);
                    AddWeldSampleChannel(node, "m_Range", 2, () => l.range);
                    AddWeldSampleChannel(node, "m_SpotAngle", 2, () => l.spotAngle);
                    foreach (string component in new[] { "r", "g", "b", "a" })
                    {
                        string c = component;
                        AddWeldSampleChannel(node, "m_Color." + c, 2, () => c == "r" ? l.color.r : c == "g" ? l.color.g : c == "b" ? l.color.b : l.color.a);
                    }
                }
                // Only single-material mesh renderers can be sampled unambiguously.
                node.SourceRenderer = node.Source.GetComponent<MeshRenderer>();
                if (node.SourceRenderer == null || !node.SourceRenderer.enabled || node.SourceRenderer.sharedMaterials.Length != 1 || node.SourceRenderer.sharedMaterial == null) continue;
                MeshFilter originalFilter = node.Source.GetComponent<MeshFilter>();
                if (originalFilter == null || originalFilter.sharedMesh == null) continue;
                node.Sample.gameObject.AddComponent<MeshFilter>().sharedMesh = originalFilter.sharedMesh;
                node.SampleRenderer = node.Sample.gameObject.AddComponent<MeshRenderer>();
                node.SampleRenderer.enabled = false;
                node.SampleMaterial = new Material(node.SourceRenderer.sharedMaterial);
                node.SampleRenderer.sharedMaterial = node.SampleMaterial;
                foreach (string property in new[] { "_EmissiveColor", "_EmissionColor", "_Color", "_TintColor" })
                {
                    string prop = property;
                    if (!node.SampleMaterial.HasProperty(prop)) continue;
                    foreach (string component in new[] { "r", "g", "b", "a" })
                    {
                        string c = component;
                        AddWeldSampleChannel(node, "material." + prop + "." + c, 1, () => {
                            Color v = node.SampleRenderer.sharedMaterial.GetColor(prop);
                            return c == "r" ? v.r : c == "g" ? v.g : c == "b" ? v.b : v.a;
                        });
                    }
                }
            }
        }
        static void ResetWeldSamplePose(List<WeldSampleNode> nodes)
        {
            foreach (WeldSampleNode node in nodes)
            {
                node.Sample.localPosition = node.Position;
                node.Sample.localRotation = node.Rotation;
                node.Sample.localScale = node.Scale;
                node.Sample.gameObject.SetActive(node.ActiveSelf);
                if (node.SampleLight != null) CopyWeldSampleLight(node.SourceLight, node.SampleLight);
                if (node.SampleRenderer != null)
                    node.SampleRenderer.sharedMaterial.CopyPropertiesFromMaterial(node.SourceRenderer.sharedMaterial);
            }
        }
        static float[] WeldPose(Transform t, Quaternion previous)
        {
            Vector3 p = t.localPosition, s = t.localScale;
            Quaternion q = t.localRotation;
            // q and -q are the same rotation; keep continuous quaternion keys.
            if (Quaternion.Dot(previous, q) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            return new[] { p.x, p.y, p.z, q.x, q.y, q.z, q.w, s.x, s.y, s.z };
        }
        static readonly string[] WeldCurveProperties = { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z",
            "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w",
            "m_LocalScale.x", "m_LocalScale.y", "m_LocalScale.z" };
        static List<WeldSampleCurve> SampleWeldAnimation(MorphedPartExporter.WeldAnimationBinding binding, int sourceIndex, float duration, bool sampleLight, bool sampleDrill)
        {
            var curves = new List<WeldSampleCurve>();
            var nodes = new List<WeldSampleNode>();
            GameObject root = new GameObject(binding.Animation.transform.name);
            root.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                BuildWeldSampleHierarchy(binding.Source, binding.Animation.transform, root.transform, nodes);
                if (sampleLight) PrepareWeldLightSamples(nodes);
                // Bone transforms are sampled by the same isolated hierarchy as rigid transforms.
                // Never sample a clip for a skin that will be baked into a rigid mesh.
                if (binding.Animation.GetComponentsInChildren<SkinnedMeshRenderer>(false).Any(r => r.enabled &&
                    WeldAnimationOwns(binding.Source.Part, r.transform) &&
                    (r.transform == binding.Source.Model || r.transform.IsChildOf(binding.Source.Model)) &&
                    !binding.Source.PreservedWeldSkins.Contains(r)))
                    throw new InvalidOperationException("Cannot export animation '" + binding.Clip.name + "': skin was not planned for native export.");
                double requested = Math.Ceiling(duration * Math.Max(60.0, binding.Clip.frameRate));
                if (double.IsNaN(requested) || double.IsInfinity(requested) || requested > 3600 || requested * (nodes.Count + nodes.Sum(n => n.Extra.Count)) > 2000000)
                    throw new InvalidOperationException("Weld animation is too large to sample safely: " + binding.Clip.name);
                int steps = Math.Max(1, (int)requested);
                float[] times = new float[steps + 1];
                foreach (WeldSampleNode node in nodes) if (node.Exported)
                {
                    node.Values = new float[steps + 1, 10];
                    foreach (var channel in node.Extra) channel.Values = new float[steps + 1];
                }
                for (int frame = 0; frame <= steps; ++frame)
                {
                    float fraction = (float)frame / steps;
                    times[frame] = duration * fraction;
                    ResetWeldSamplePose(nodes);
                    binding.Clip.SampleAnimation(root, binding.Clip.length * fraction);
                    foreach (WeldSampleNode node in nodes)
                    {
                        if (node.Sample.gameObject.activeSelf != node.ActiveSelf)
                            throw new InvalidOperationException("Animation '" + binding.Clip.name + "' changes object activation; inactive geometry is not exported.");
                        if (!node.Exported) continue;
                        Quaternion previous = frame == 0 ? node.Rotation : new Quaternion(node.Values[frame - 1, 3], node.Values[frame - 1, 4],
                            node.Values[frame - 1, 5], node.Values[frame - 1, 6]);
                        float[] pose = WeldPose(node.Sample, previous);
                        for (int axis = 0; axis < pose.Length; ++axis) node.Values[frame, axis] = pose[axis];
                        foreach (var channel in node.Extra) channel.Values[frame] = channel.Read();
                    }
                }
                foreach (WeldSampleNode node in nodes.Where(n => n.Exported))
                {
                    // Compare against the current static transform. Unanimated
                    // components stay exactly as in the live sculpted model.
                    float[] baseline = WeldPose(node.Source, node.Rotation);
                    bool[] changed = new bool[10];
                    for (int axis = 0; axis < 10; ++axis)
                        for (int frame = 0; frame <= steps; ++frame)
                            if (Mathf.Abs(node.Values[frame, axis] - baseline[axis]) > 0.000001f) { changed[axis] = true; break; }
                    if (changed.Skip(3).Take(4).Any(v => v)) for (int axis = 3; axis <= 6; ++axis) changed[axis] = true;
                    foreach (var channel in node.Extra)
                        if (channel.Values.Any(v => Mathf.Abs(v - channel.Baseline) > 0.000001f))
                            curves.Add(new WeldSampleCurve { Path = WeldAnimationPath(binding.Source, node.Source, sourceIndex),
                                Property = channel.Property, BindingType = channel.BindingType, Times = times, Values = channel.Values });
                    if (!changed.Any(v => v)) continue;
                    node.Path = WeldAnimationPath(binding.Source, node.Source, sourceIndex);
                    binding.Source.AnimatedWeldTransforms.Add(node.Source);
                    if (sampleDrill && node.Source != binding.Source.Model)
                        binding.Source.DrillAnimatedWeldTransforms.Add(node.Source);
                    for (int axis = 0; axis < 10; ++axis)
                    {
                        if (!changed[axis]) continue;
                        var values = new float[steps + 1];
                        for (int frame = 0; frame <= steps; ++frame) values[frame] = node.Values[frame, axis];
                        curves.Add(new WeldSampleCurve { Path = node.Path, Property = WeldCurveProperties[axis], Times = times, Values = values });
                    }
                }
                if (curves.Count == 0)
                    throw new InvalidOperationException("Animation '" + binding.Clip.name + "' has no exportable active " + (sampleLight ? "light, emissive or transform" : "transform") + " curves. Unsupported animation bindings cannot be welded.");
                return curves;
            }
            finally
            {
                foreach (var node in nodes)
                {
                    Material current = node.SampleRenderer == null ? null : node.SampleRenderer.sharedMaterial;
                    if (current != null && current != node.SampleMaterial && current != node.SourceRenderer.sharedMaterial)
                        UnityEngine.Object.DestroyImmediate(current);
                    if (node.SampleMaterial != null) UnityEngine.Object.DestroyImmediate(node.SampleMaterial);
                }
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
        static Dictionary<MorphedPartExporter.WeldAnimationGroup, List<WeldSampleCurve>> PrepareWeldAnimationCurves(List<MorphedPartExporter.WeldSource> sources)
        {
            var result = new Dictionary<MorphedPartExporter.WeldAnimationGroup, List<WeldSampleCurve>>();
            foreach (var group in sources.SelectMany(s => s.OwnedAnimationGroups))
            {
                var curves = new List<WeldSampleCurve>();
                var paths = new HashSet<string>(StringComparer.Ordinal);
                foreach (var binding in group.Bindings)
                    foreach (WeldSampleCurve curve in SampleWeldAnimation(binding, sources.IndexOf(binding.Source), group.Duration,
                        MorphedPartExporter.IsWeldLightModule(group.Module) || MorphedPartExporter.IsAnimatedWeldRcs(group.Module),
                        MorphedPartExporter.IsWeldAnimationGroup(group.Module) && MorphedPartExporter.HasWeldDrillImpact(group.Source)))
                    {
                        if (!paths.Add(curve.Path + "\n" + curve.Property))
                            throw new InvalidOperationException("Overlapping animation bindings for '" + group.Name + "': " + curve.Path);
                        curves.Add(curve);
                    }
                result.Add(group, curves);
            }
            return result;
        }
        void WriteWeldAnimations(BinaryWriter w, List<MorphedPartExporter.WeldSource> sources,
            Dictionary<MorphedPartExporter.WeldAnimationGroup, List<WeldSampleCurve>> animationCurves)
        {
            var groups = sources.SelectMany(s => s.OwnedAnimationGroups).ToArray();
            if (groups.Length == 0) return;
            // Native MU animation record (2): clips, then default clip and
            // autoplay byte. All paths are relative to this one welded MU root.
            w.Write(AnimationRecord); w.Write(groups.Length);
            foreach (var group in groups)
            {
                var curves = animationCurves[group];
                w.Write(group.Name);
                // Clip bounds are not used for rigid transform curves; retain
                // a finite placeholder (there is no exported skin animation).
                V(w, Vector3.zero); V(w, Vector3.zero);
                w.Write((int)group.Wrap); w.Write(curves.Count);
                foreach (WeldSampleCurve curve in curves)
                {
                    w.Write(curve.Path); w.Write(curve.Property);
                    w.Write(curve.BindingType); // MU transform (0), material (1), light (2) binding
                    w.Write((int)WrapMode.ClampForever); w.Write((int)WrapMode.ClampForever);
                    w.Write(curve.Times.Length);
                    for (int i = 0; i < curve.Times.Length; ++i)
                    {
                        float incoming = i > 0 ? (curve.Values[i] - curve.Values[i - 1]) / (curve.Times[i] - curve.Times[i - 1]) : 0;
                        float outgoing = i + 1 < curve.Times.Length ? (curve.Values[i + 1] - curve.Values[i]) / (curve.Times[i + 1] - curve.Times[i]) : 0;
                        F(w, curve.Times[i]); F(w, curve.Values[i]); F(w, incoming); F(w, outgoing); w.Write(0);
                    }
                }
                if (MorphedPartExportWindow.logAnimations) WeldVariantLog.Info("[weld-animation] clip=" + group.Name + "; original=" + group.OriginalName +
                    "; sources=" + group.Bindings.Count + "; curves=" + curves.Count + "; duration=" + group.Duration);
            }
            w.Write(groups[0].Name); w.Write((byte)0); // stock modules control playback
        }
    }
}
