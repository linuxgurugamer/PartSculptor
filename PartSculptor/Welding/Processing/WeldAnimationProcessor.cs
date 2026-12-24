// Plan animation controllers and bindings for the welded model.
using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

using UnityEngine;

using static PartSculptor.RegisterToolbar;
using static PartSculptor.PartExportLocalization;
using static PartSculptor.PartExportUtilities;

namespace PartSculptor
{
    internal static partial class WeldedPartExporter
    {
        private static bool IsWeldAnimationModule(ConfigNode module)
        {
            return WeldRules.IsAnimation(module.GetValue("name"));
        }
        internal static bool IsWeldLightModule(ConfigNode module)
        {
            return WeldRules.IsLight(module.GetValue("name"));
        }
        internal static bool IsWeldAnimationGroup(ConfigNode module)
        {
            return WeldRules.IsAnimationGroup(module.GetValue("name"));
        }
        // A drill is identified by a configured impact-based mining controller,
        // not by its localized title or model name.
        internal static bool HasWeldDrillImpact(WeldSource source)
        {
            var config = source.Part.partInfo?.partConfig;
            return config != null && ActiveWeldModules(source.Part, config, source.InstanceIgnores).Any(m =>
                WeldRules.IsDrill(m.GetValue("name")) &&
                !string.IsNullOrEmpty(m.GetValue("ImpactTransform")));
        }
        private static readonly string[] WeldGroupAnimationFields = { "deployAnimationName", "activeAnimationName" };
        internal static IEnumerable<string> WeldConfiguredAnimationNames(ConfigNode module)
        {
            if (HasWeldAnimationName(module))
            {
                yield return module.GetValue("animationName");
            }

            if (IsWeldAnimationGroup(module))
            {
                foreach (string field in WeldGroupAnimationFields)
                {
                    string name = module.GetValue(field);
                    if (!string.IsNullOrEmpty(name))
                    {
                        yield return name;
                    }
                }
            }
        }
        // The FX controller owns a clip but does not own a thruster group.
        internal static bool IsRcsAnimationDriver(string type)
        {
            return WeldRules.IsRcsAnimation(type);
        }
        internal static bool IsAnimatedWeldRcs(ConfigNode module)
        {
            return (IsWeldRcs(module) || IsRcsAnimationDriver(module.GetValue("name"))) &&
                !string.IsNullOrWhiteSpace(module.GetValue("animationName"));
        }
        private static bool IsWeldAnimationController(ConfigNode module)
        {
            return IsAnimatedWeldRcs(module) || IsWeldAnimationModule(module) || IsWeldLightModule(module) ||
            (IsWeldNonTrackingSolar(module) && !string.IsNullOrEmpty(module.GetValue("animationName")));
        }
        internal static bool HasWeldAnimationName(ConfigNode module)
        {
            return IsAnimatedWeldRcs(module) || IsWeldAnimationModule(module) || ((IsWeldLightModule(module) || IsWeldNonTrackingSolar(module)) && !string.IsNullOrEmpty(module.GetValue("animationName")));
        }
        private static bool IsWeldCargoBay(ConfigNode module)
        {
            return WeldRules.IsCargoBay(module.GetValue("name"));
        }

        private static string WeldAnimationToken(string name)
        {
            return Regex.Replace(name ?? "animation", "[^A-Za-z0-9_.-]+", "_");
        }

        private static void PlanWeldAnimationPathNames(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            HashSet<string> used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(false)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values)), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                var source = sources[index];
                var modules = WeldConfigModules(source.Config).ToArray();
                if (modules.Any(IsWeldAnimationController) || modules.Any(IsWeldNonTrackingSolar) || modules.Any(IsWeldAnimationGroup))
                {
                    foreach (string name in source.Model.GetComponentsInChildren<Transform>(false)
                        .Where(t => t.GetComponentInParent<Part>() == source.Part && t.name.Contains("/")).Select(t => t.name).Distinct())
                    {
                        if (!source.TransformNames.ContainsKey(name) || source.TransformNames[name].Contains("/"))
                        {
                            ReserveWeldAnimationTransformName(source, name, index, used);
                        }
                    }
                }

                foreach (var light in modules.Where(IsWeldLightModule))
                {
                    var live = FindWeldLiveLightModule(source, light) ?? throw new InvalidOperationException("Cannot match live ModuleLight on " + source.Part.partInfo.title);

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
                    {
                        throw new InvalidOperationException("Cannot weld light with ambiguous linked colorChanger ID '" + colorChanger + "'. Use distinct source controller IDs.");
                    }

                    definition.SetValue("colorChanger", hasLocalColorChanger ? colorChanger : "", true);
                    var renderers = source.Model.GetComponentsInChildren<MeshRenderer>(false)
                        .Where(r => r.enabled && r.GetComponentInParent<Part>() == source.Part).ToArray();
                    string renderer = live.lightMeshRendererName;
                    if (!renderers.Any(r => r.name == renderer))
                    {
                        renderer = renderers.FirstOrDefault()?.name;
                    }

                    if (!string.IsNullOrEmpty(renderer))
                    {
                        definition.SetValue("lightMeshRendererName", renderer, true);
                    }
                    // Use unique names across source parts, including nested LIGHT definitions.
                    foreach (var node in new[] { definition }.Concat(definition.GetNodes("LIGHT")))
                    {
                        foreach (string field in new[] { "lightName", "lightMeshRendererName", "flareRendererName", "movementTransformName", "movementPitchTransformName", "movementRotateTransformName" })
                        {
                            string target = node.GetValue(field);
                            if (string.IsNullOrEmpty(target))
                            {
                                continue;
                            }

                            var matches = source.Model.GetComponentsInChildren<Transform>(false)
                                .Where(t => t.name == target && t.GetComponentInParent<Part>() == source.Part).ToArray();
                            if (matches.Length > 1)
                            {
                                throw new InvalidOperationException("Ambiguous light transform '" + target + "' on " + source.Part.partInfo.title);
                            }

                            if (matches.Length == 1 && !source.TransformNames.ContainsKey(target))
                            {
                                ReserveWeldAnimationTransformName(source, target, index, used);
                            }
                            else if (matches.Length == 0)
                            {
                                // Avoid accidentally binding an identically named transform on a different part.
                                string absent = "weld_missing_light_" + index + "_" + WeldAnimationToken(target);
                                while (!used.Add(absent))
                                {
                                    absent += "_";
                                }

                                node.SetValue(field, absent, true);
                                Log.Info("[weld-light] source target not found: " + field + "=" + target + "; part=" + source.Part.partInfo.name);
                            }
                        }
                    }
                    // Explicit module IDs prevent independent light controls from sharing identity.
                    definition.SetValue("moduleID", "weld_light_" + index.ToString(CultureInfo.InvariantCulture) + "_" + Array.IndexOf(modules, light).ToString(CultureInfo.InvariantCulture), true);
                    source.MergedDefinitions.Add(light, definition);
                }
                foreach (var bay in modules.Where(IsWeldCargoBay))
                {
                    if (!WeldBool(bay, "useBayContainer", false))
                    {
                        continue;
                    }

                    string name = bay.GetValue("bayContainerName");
                    var matches = source.Model.GetComponentsInChildren<Collider>(false).Where(c => c.enabled &&
                        c.GetComponentInParent<Part>() == source.Part && c.transform.name == name).ToArray();
                    if (matches.Length != 1 || matches[0].transform.GetComponents<Collider>().Length != 1 ||
                        source.Model.GetComponentsInChildren<Transform>(false).Count(t => t.name == name && t.GetComponentInParent<Part>() == source.Part) != 1)
                    {
                        throw new InvalidOperationException("Cannot weld cargo bay: missing or ambiguous active bayContainerName '" + name + "' on " + source.Part.partInfo.title);
                    }

                    source.WeldCargoContainers.Add(matches[0]);
                    ReserveWeldAnimationTransformName(source, name, index, used);
                }
            }
        }
        private static void ReserveWeldAnimationTransformName(WeldSource source, string name, int index, HashSet<string> used)
        {
            // Caller reserves only path-unsafe names and named bay containers.
            string stem = "weld_anim_path_" + index.ToString(CultureInfo.InvariantCulture) + "_" + WeldAnimationToken(name);
            string renamed = stem;
            int suffix = 0;
            while (!used.Add(renamed))
            {
                renamed = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
            }

            source.TransformNames[name] = renamed;
        }
        // Match the selected config module to the actual live controller. A model
        // replacement can rename the clip without changing the module's identity.
        // Never guess between multiple controllers or choose an arbitrary clip.
        private static ModuleAnimateGeneric FindWeldLiveAnimationModule(WeldSource source, ConfigNode module)
        {
            var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).OfType<ModuleAnimateGeneric>().Where(m => WeldRules.IsAnimation(m.moduleName)).ToArray();
            var configs = WeldConfigModules(source.Config).Where(IsWeldAnimationModule).ToArray();
            string name = module.GetValue("animationName");
            string id = module.GetValue("moduleID") ?? "genericAnim";
            var exact = live.Where(m => m.animationName == name && m.moduleID == id).ToArray();
            if (exact.Length == 1)
            {
                return exact[0];
            }

            if (exact.Length > 1)
            {
                return null;
            }

            var byId = live.Where(m => m.moduleID == id).ToArray();
            return byId.Length == 1 && configs.Count(m => (m.GetValue("moduleID") ?? "genericAnim") == id) == 1
                ? byId[0]
                : live.Length == 1 && configs.Length == 1 ? live[0] : null;
        }
        private static ModuleLight FindWeldLiveLightModule(WeldSource source, ConfigNode module)
        {
            var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).OfType<ModuleLight>().Where(m => WeldRules.IsLight(m.moduleName)).ToArray();
            var configs = WeldConfigModules(source.Config).Where(IsWeldLightModule).ToArray();
            string name = module.GetValue("lightName") ?? "toggleableLight";
            string id = module.GetValue("moduleID") ?? "lightModule";
            var exact = live.Where(m => m.lightName == name && m.moduleID == id).ToArray();
            if (exact.Length == 1 && configs.Count(m => (m.GetValue("lightName") ?? "toggleableLight") == name && (m.GetValue("moduleID") ?? "lightModule") == id) == 1)
            {
                return exact[0];
            }

            var byId = live.Where(m => m.moduleID == id).ToArray();
            return byId.Length == 1 && configs.Count(m => (m.GetValue("moduleID") ?? "lightModule") == id) == 1
                ? byId[0]
                : live.Length == 1 && configs.Length == 1 ? live[0] : null;
        }
        private static bool WeldAnimationRootIsUsable(WeldSource source, Animation animation)
        {
            if (animation == null || !animation.gameObject.activeInHierarchy ||
                animation.GetComponentInParent<Part>() != source.Part)
            {
                return false;
            }

            var root = animation.transform;
            return root == source.Model || root.IsChildOf(source.Model) || source.Model.IsChildOf(root);
        }
        private static bool WeldClipUsable(AnimationClip clip)
        {
            // These clips are already registered on a legacy Animation component.
            // SampleAnimation is also usable for imported clips with legacy=false;
            // the exported MU contains newly reconstructed legacy transform curves.
            return clip != null && clip.length > 0 && !float.IsNaN(clip.length) && !float.IsInfinity(clip.length);
        }
        internal static AnimationClip FrozenWeldClip(WeldSource source, string name)
        {
            foreach (var animation in source.Part.GetComponentsInChildren<Animation>(false))
            {
                if (!WeldAnimationRootIsUsable(source, animation))
                {
                    continue;
                }

                var clip = FindWeldRegisteredClip(animation, name);
                if (clip != null)
                {
                    return clip;
                }
            }
            return null;
        }

        private static AnimationClip FindWeldRegisteredClip(Animation animation, string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            var clip = animation.GetClip(name);
            if (WeldClipUsable(clip))
            {
                return clip;
            }

            List<AnimationClip> aliases = new List<AnimationClip>();
            foreach (AnimationState state in animation)
            {
                if (state != null && WeldClipUsable(state.clip) && (state.name == name || state.clip.name == name) && !aliases.Contains(state.clip))
                {
                    aliases.Add(state.clip);
                }
            }

            return aliases.Count == 1 ? aliases[0] : null;
        }
        private static List<WeldAnimationBinding> ResolveWeldAnimationBindings(WeldSource source, ConfigNode module, out string actualName, string field = "animationName") 
        {
            string requested = module.GetValue(field);
            actualName = requested;
            List<WeldAnimationBinding> bindings = new List<WeldAnimationBinding>();
            var live = IsWeldAnimationModule(module) ? FindWeldLiveAnimationModule(source, module) : null;
            var light = IsWeldLightModule(module) ? FindWeldLiveLightModule(source, module) : null;
            if (light != null)
            {
                actualName = light.animationName;
            }

            Animation controller = null;
            AnimationClip controllerClip = null;
            if (live != null)
            {
                if (!string.IsNullOrEmpty(live.animationName))
                {
                    actualName = live.animationName;
                }

                try
                {
                    controller = live.GetAnimation();
                    var state = live.GetState();
                    if (WeldAnimationRootIsUsable(source, controller) && state != null && WeldClipUsable(state.clip))
                    {
                        controllerClip = state.clip;
                        // AnimationState.name is the registered playback key, which
                        // can differ from both the config name and clip asset name.
                        if (!string.IsNullOrEmpty(state.name))
                        {
                            actualName = state.name;
                        }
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
            List<Animation> candidates = new List<Animation>();
            if (controller != null)
            {
                candidates.Add(controller);
            }

            try
            {
                var stock = source.Part.FindModelAnimators(actualName);
                if (stock != null)
                {
                    candidates.AddRange(stock);
                }
            }
            catch (Exception ex) { Log.Info("[weld-animation] stock lookup failed: " + ex.Message); }
            candidates.AddRange(source.Part.GetComponentsInChildren<Animation>(true));
            foreach (var animation in candidates.Where(a => a != null).Distinct())
            {
                var owner = animation.transform;
                while (owner != null && owner.GetComponent<Part>() == null)
                {
                    owner = owner.parent;
                }

                if (owner != source.Part.transform)
                {
                    continue;
                }

                var clip = animation == controller && controllerClip != null ? controllerClip : FindWeldRegisteredClip(animation, actualName);
                bool usableRoot = WeldAnimationRootIsUsable(source, animation);
                if (usableRoot && WeldClipUsable(clip))
                {
                    bindings.Add(new WeldAnimationBinding { Source = source, Animation = animation, Clip = clip });
                }
                else if (bindings.Count == 0)
                {
                    List<string> names = new List<string>();
                    foreach (AnimationState state in animation)
                    {
                        if (state != null)
                        {
                            names.Add(state.name + " -> " + (state.clip == null ? "<null>" : state.clip.name));
                        }
                    }

                    if (WeldedPartExportWindow.session.LogAnimations)
                    {
                        Log.Info("[weld-animation] inspected part=" + source.Part.partInfo.name + "; root=" + animation.transform.name +
                        "; active=" + animation.gameObject.activeInHierarchy + "; usableRoot=" + usableRoot + "; states=" + string.Join(", ", names.ToArray()));
                    }
                }
            }
            if (light != null && bindings.Count != 0)
            {
                HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var binding in bindings)
                {
                    List<string> registered = new List<string>();
                    foreach (AnimationState state in binding.Animation)
                    {
                        if (state != null && state.clip == binding.Clip)
                        {
                            registered.Add(state.name);
                        }
                    }

                    if (registered.Contains(actualName))
                    {
                        keys.Add(actualName);
                    }
                    else if (registered.Count == 1)
                    {
                        keys.Add(registered[0]);
                    }
                    else
                    {
                        throw new InvalidOperationException("Ambiguous registered light animation on " + source.Part.partInfo.title);
                    }
                }
                if (keys.Count != 1)
                {
                    throw new InvalidOperationException("Conflicting registered light animation names on " + source.Part.partInfo.title);
                }

                actualName = keys.First();
            }
            if (WeldedPartExportWindow.session.LogAnimations)
            {
                Log.Info("[weld-animation] resolve part=" + source.Part.partInfo.name + "; configured=" + requested +
                "; live=" + (light != null ? light.animationName : (live == null ? "<unmatched>" : live.animationName)) + "; resolved=" + actualName + "; bindings=" + bindings.Count);
            }

            foreach (var binding in bindings)
            {
                if (WeldedPartExportWindow.session.LogAnimations)
                {
                    Log.Info("[weld-animation] resolved clip=" + binding.Clip.name + "; root=" + binding.Animation.transform.name +
                    "; legacy=" + binding.Clip.legacy + "; duration=" + binding.Clip.length);
                }
            }

            return bindings;
        }
        // Never invent an emissive target from an arbitrary renderer. Only a named
        // source lens with one supported material and no source color controller
        // may receive the missing-animation fallback.
        private static void PlanWeldLightEmissionFallback(WeldSource source, ConfigNode module, ConfigNode definition)
        {
            if (!WeldBool(definition, "castLight", true) || !string.IsNullOrEmpty(definition.GetValue("colorChanger")))
            {
                return;
            }

            var live = FindWeldLiveLightModule(source, module);
            string target = live?.lightMeshRendererName;
            if (string.IsNullOrEmpty(target) || target != definition.GetValue("lightMeshRendererName"))
            {
                return;
            }

            var matches = source.Model.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled &&
                r.name == target && r.GetComponentInParent<Part>() == source.Part).ToArray();
            if (matches.Length != 1)
            {
                return;
            }

            var slots = matches[0].sharedMaterials;
            if (slots.Length != 1 || slots[0] == null || !slots[0].HasProperty("_EmissiveColor"))
            {
                return;
            }

            if (WeldConfigModules(source.Config).Any(m => m.GetValue("name") == "ModuleColorChanger" &&
                WeldColorRenderers(source, m).Any(r => r == matches[0])))
            {
                return;
            }

            string id = definition.GetValue("moduleID");
            if (string.IsNullOrEmpty(id))
            {
                return;
            }

            source.LightEmissionFallbackIds.Add(id);
            Log.Info("[weld-light] planned missing-animation emissive fallback; moduleID=" + id + "; lens=" + target);
        }
        private static bool SetWeldLightEmissionFallback(ConfigNode cfg, ConfigNode marker, List<WeldSource> sources, bool removeFunctionality)
        {
            HashSet<string> planned = new HashSet<string>(sources.SelectMany(s => s.LightEmissionFallbackIds), StringComparer.Ordinal);
            string value = removeFunctionality ? "" : string.Join(",", WeldConfigModules(cfg).Where(m => IsWeldLightModule(m) &&
                planned.Contains(m.GetValue("moduleID")) && string.IsNullOrEmpty(m.GetValue("animationName")) &&
                string.IsNullOrEmpty(m.GetValue("colorChanger")) && WeldBool(m, "useAutoDim", false) &&
                !WeldBool(m, "useAnimationDim", false) && WeldBool(m, "castLight", true))
                .Select(m => m.GetValue("moduleID")).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToArray());
            string[] prior = marker.GetValues("lightEmissionFallback");
            if (value.Length == 0 && prior.Length == 0 || prior.Length == 1 && prior[0] == value)
            {
                return false;
            }

            while (marker.HasValue("lightEmissionFallback"))
            {
                marker.RemoveValue("lightEmissionFallback");
            }

            if (value.Length != 0)
            {
                marker.AddValue("lightEmissionFallback", value);
            }

            return true;
        }
        // Opt in only the exact animation target that has retained authored emissive
        // curves. The runtime can then repair a stale highlight override without
        // trying to animate arbitrary meshes or a competing color controller.
        private static bool SetWeldAnimatedLightEmissionRefresh(ConfigNode Config, ConfigNode Marker,
            List<WeldSource> Sources, bool RemoveFunctionality)
        {
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!RemoveFunctionality)
            {
                foreach (var source in Sources)
                {
                    foreach (var group in source.OwnedAnimationGroups.Where(g => IsWeldLightModule(g.Module)))
                    {
                        if (!source.MergedDefinitions.TryGetValue(group.Module, out var definition) ||
                            !WeldBool(definition, "useAnimationDim", false) || !WeldBool(definition, "castLight", true) ||
                            !string.IsNullOrEmpty(definition.GetValue("colorChanger")))
                            continue;

                        var targets = group.Bindings.Where(b => b.AuthoredLightCurves != null)
                            .SelectMany(b => b.AuthoredLightCurves)
                            .Where(b => b.Curve.Type == 1 && MuAnimationReader.MaterialPropertyName(b.Curve.Property) == "_EmissiveColor")
                            .Select(b => b.Target).Distinct().ToArray();
                        // Resolve the exact animation target, not ModuleLight's
                        // optional renderer-name field (which may be inferred).
                        if (targets.Length != 1 || targets[0] == null ||
                            !source.TransformMap.TryGetValue(targets[0], out var mapping) ||
                            !mapping.Include || string.IsNullOrEmpty(mapping.OutputPath))
                            continue;

                        var renderer = targets[0].GetComponent<MeshRenderer>();
                        if (renderer == null || WeldConfigModules(source.Config).Any(m =>
                            m.GetValue("name") == "ModuleColorChanger" && WeldColorRenderers(source, m).Any(r => r == renderer)))
                            continue;

                        string id = definition.GetValue("moduleID");
                        var final = WeldConfigModules(Config).Where(m => IsWeldLightModule(m) &&
                            m.GetValue("moduleID") == id).ToArray();
                        if (string.IsNullOrEmpty(id) || final.Length != 1 ||
                            final[0].GetValue("animationName") != group.Name ||
                            !WeldBool(final[0], "useAnimationDim", false) || !WeldBool(final[0], "castLight", true) ||
                            !string.IsNullOrEmpty(final[0].GetValue("colorChanger")))
                            continue;

                        // Source wrapper and animation parents disambiguate repeated
                        // mesh names. Encode the path so CFG delimiters are harmless.
                        entries[id] = mapping.OutputPath;
                    }
                }
            }

            string value = string.Join(",", entries.Where(e => entries.Values.Count(p => p == e.Value) == 1)
                .OrderBy(e => e.Key, StringComparer.Ordinal)
                .Select(e => e.Key + ":" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(e.Value))).ToArray());
            string[] previous = Marker.GetValues("lightEmissionRefresh");
            if ((value.Length == 0 && previous.Length == 0) || (previous.Length == 1 && previous[0] == value))
                return false;

            while (Marker.HasValue("lightEmissionRefresh"))
                Marker.RemoveValue("lightEmissionRefresh");

            if (value.Length != 0)
            {
                Marker.AddValue("lightEmissionRefresh", value);
                foreach (var entry in entries.Where(e => entries.Values.Count(p => p == e.Value) == 1))
                    Log.Info("[weld-light] planned authored emissive refresh; moduleID=" + entry.Key + "; lensPath=" + entry.Value);
            }

            return true;
        }

        // ModuleAnimationGroup (e.g. stock drills) controls two independent clips.
        // Keep one controller definition per source module, but plan each clip
        // separately in the same global namespace as every other welded clip.
        private static void PlanWeldGroupAnimations(WeldSource source, ConfigNode module,
            List<WeldAnimationGroup> groups, HashSet<string> localNames, HashSet<string> resolvedNames)
        {
            var loaded = ActiveWeldModules(source.Part, source.Part.partInfo.partConfig, source.InstanceIgnores).Where(IsWeldAnimationGroup).ToArray();
            var configured = WeldConfigModules(source.Config).Where(IsWeldAnimationGroup).ToArray();
            var matching = loaded.Where(m => WeldGroupAnimationFields.All(field =>
                (m.GetValue(field) ?? "") == (module.GetValue(field) ?? ""))).ToArray();
            var effective = (matching.Length == 1 ? matching[0] :
                loaded.Length == 1 && configured.Length == 1 ? loaded[0] : null) ?? throw new InvalidOperationException("Cannot match ModuleAnimationGroup on " + source.Part.partInfo.title +
                    ". Try After ModuleManager patches.");

            var definition = Copy(module);
            foreach (string field in WeldGroupAnimationFields)
            {
                string originalName = effective.GetValue(field) ?? "";
                if (effective.GetValues(field).Length > 1)
                {
                    throw new InvalidOperationException("Duplicate " + field + " on " + source.Part.partInfo.title);
                }

                while (definition.HasValue(field))
                {
                    definition.RemoveValue(field);
                }

                definition.AddValue(field, originalName);
                if (string.IsNullOrEmpty(originalName))
                {
                    continue; // optional clip
                }

                if (!localNames.Add(originalName))
                {
                    throw new InvalidOperationException("Duplicate controller animation '" + originalName + "' on " + source.Part.partInfo.title);
                }

                string actualName;
                var bindings = ResolveWeldAnimationBindings(source, effective, out actualName, field);
                if (bindings.Count == 0 || !resolvedNames.Add(actualName))
                {
                    throw new InvalidOperationException("Cannot weld " + field + " '" + originalName + "' on " + source.Part.partInfo.title +
                        ": missing or ambiguous live animation. See [weld-animation] in KSP.log.");
                }

                float duration = bindings.Max(b => b.Clip.length);
                var wrap = bindings[0].Clip.wrapMode;
                if (bindings.Any(b => Mathf.Abs(b.Clip.length - duration) > 0.0001f || b.Clip.wrapMode != wrap))
                {
                    throw new InvalidOperationException("Incompatible animation durations or wrap modes for '" + originalName + "' on " + source.Part.partInfo.title);
                }

                WeldAnimationGroup group = new WeldAnimationGroup
                {
                    Source = source,
                    Module = module,
                    Name = actualName,
                    OriginalName = originalName,
                    ConfigField = field,
                    Duration = duration,
                    Wrap = wrap
                };
                group.Bindings.AddRange(bindings);
                groups.Add(group);
                source.OwnedAnimationGroups.Add(group);
            }
            source.MergedDefinitions.Add(module, definition);
            source.GeneralModuleCopies.Add(module, 1);
        }

        private static void PlanWeldAnimations(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            List<WeldAnimationGroup> groups = new List<WeldAnimationGroup>();
            var lightReader = new WeldLightAnimationReader();
            for (int index = 0; index < sources.Count; ++index)
            {
                var source = sources[index];
                HashSet<string> localNames = new HashSet<string>(StringComparer.Ordinal);
                HashSet<string> resolvedNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (var module in WeldConfigModules(source.Config).Where(m => IsWeldAnimationController(m) || IsWeldNonTrackingSolar(m) || IsWeldAnimationGroup(m)))
                {
                    if (IsWeldAnimationGroup(module))
                    {
                        if (RetainWeldConfigModule(source, module))
                        {
                            PlanWeldGroupAnimations(source, module, groups, localNames, resolvedNames);
                        }

                        continue;
                    }
                    if (!RetainWeldConfigModule(source, module))
                    {
                        continue;
                    }
                    // Each RCS controller gets a separate exported clip even when
                    // multiple controllers on this part reference the same source clip.
                    bool isRcs = IsAnimatedWeldRcs(module);
                    bool isLight = IsWeldLightModule(module);
                    bool isSolar = IsWeldNonTrackingSolar(module);
                    var animationConfig = isSolar ? source.MergedDefinitions[module] : module;
                    string originalName = animationConfig.GetValue("animationName");
                    if (isSolar && string.IsNullOrEmpty(originalName))
                    {
                        continue;
                    }

                    if (!isRcs && !isLight && (string.IsNullOrEmpty(originalName) || !localNames.Add(originalName)))
                    {
                        throw new InvalidOperationException("Missing or duplicate controller animationName on " + source.Part.partInfo.title);
                    }

                    string actualName;
                    var bindings = ResolveWeldAnimationBindings(source, animationConfig, out actualName);
                    var definition = isLight || isSolar ? source.MergedDefinitions[module] : Copy(module);
                    string lightFallbackReason = null;
                    if (isLight && !lightReader.TryPrepare(source, bindings, actualName, out lightFallbackReason))
                    {
                        bool animationDim = WeldBool(definition, "useAnimationDim", false);
                        // Keep the failure on the source node even if fallback is disabled
                        // or another source later prevents completion of the plan.
                        WeldAnimationPlan omitted = null;
                        if (!string.IsNullOrEmpty(originalName) || !string.IsNullOrEmpty(actualName) || animationDim)
                        {
                            omitted = new WeldAnimationPlan
                            {
                                OriginalName = originalName,
                                ResolvedName = actualName,
                                ConfigField = "animationName",
                                Include = false,
                                OmissionReason = lightFallbackReason
                            };
                            source.LightAnimationOmissions[module] = omitted;
                        }
                        if (!WeldRules.AllowMissingLightAnimationFallback(module.GetValue("name")))
                        {
                            if (omitted != null)
                                omitted.OmissionReason += " Safe non-animation fallback is disabled.";
                            throw new InvalidOperationException("Cannot weld light animation '" + originalName + "' on " +
                                source.Part.partInfo.title + ": " + lightFallbackReason + " Safe non-animation fallback is disabled.");
                        }
                        // ModuleLight can retain a legacy animation name and dim flag
                        // even when its loaded model has no such Animation clip.
                        // Keep the light controller and use stock automatic dimming
                        // instead of inventing a clip or rejecting the entire weld.
                        bool autoDim = animationDim || WeldBool(definition, "useAutoDim", false);
                        while (definition.HasValue("animationName"))
                        {
                            definition.RemoveValue("animationName");
                        }

                        definition.AddValue("animationName", "");
                        while (definition.HasValue("useAnimationDim"))
                        {
                            definition.RemoveValue("useAnimationDim");
                        }

                        definition.AddValue("useAnimationDim", "False");
                        while (definition.HasValue("useAutoDim"))
                        {
                            definition.RemoveValue("useAutoDim");
                        }

                        definition.AddValue("useAutoDim", autoDim.ToString());
                        if (animationDim && autoDim)
                        {
                            PlanWeldLightEmissionFallback(source, module, definition);
                        }

                        if (omitted != null)
                            omitted.NonAnimationFallback = true;
                        Log.Info("[weld-light] no usable authored animation; using non-animation light control: part=" +
                            source.Part.partInfo.name + "; configured=" + originalName + "; resolved=" + actualName +
                            "; reason=" + lightFallbackReason + "; previousAnimationDim=" + animationDim + "; useAnimationDim=False; useAutoDim=" + autoDim);
                        continue;
                    }
                    if (isLight)
                    {
                        if (string.IsNullOrEmpty(originalName)) originalName = actualName;
                        Log.Info("[weld-light] preserving authored animation without native sampling: part=" +
                            source.Part.partInfo.name + "; clip=" + actualName +
                            "; curves=" + bindings.Sum(b => b.AuthoredLightCurves.Count));
                    }
                    if (bindings.Count == 0)
                    {
                        throw new InvalidOperationException("Cannot weld animation '" + originalName + "' on " + source.Part.partInfo.title +
                            ": no usable live legacy Animation clip (resolved name '" + actualName + "'). See [weld-animation] in KSP.log; check the config source or choose a static weld.");
                    }

                    if (!isRcs && !resolvedNames.Add(actualName))
                    {
                        throw new InvalidOperationException("Multiple animation modules resolve to '" + actualName + "' on " + source.Part.partInfo.title);
                    }

                    float duration = bindings.Max(b => b.Clip.length);
                    var wrap = bindings[0].Clip.wrapMode;
                    if (bindings.Any(b => Mathf.Abs(b.Clip.length - duration) > 0.0001f || b.Clip.wrapMode != wrap))
                    {
                        throw new InvalidOperationException("Animation '" + originalName + "' has incompatible durations or wrap modes on " + source.Part.partInfo.title);
                    }

                    while (definition.HasValue("animationName"))
                    {
                        definition.RemoveValue("animationName");
                    }

                    definition.AddValue("animationName", actualName);
                    // A crew-changing airlock cannot distinguish occupants of another
                    // source cabin once both are one Part. Keep the PART capacity fixed.
                    if (IsWeldAnimationModule(module) && ConfigNumber(module, "CrewCapacity", 0) > 0 &&
                        sources.Any(other => other != source && !HasWeldVisualOnlyPart(other.Part) && other.Part.CrewCapacity > 0))
                    {
                        while (definition.HasValue("CrewCapacity"))
                        {
                            definition.RemoveValue("CrewCapacity");
                        }

                        definition.AddValue("CrewCapacity", "0");
                        source.FixedAirlockCrewModules.Add(module);
                        Log.Info("[weld-airlock] disabled dynamic crew capacity on " + source.Part.partInfo.name);
                    }
                    // Preserve remaining controller restrictions.
                    string restricted = module.GetValue("restrictedNode");
                    if (!string.IsNullOrEmpty(restricted))
                    {
                        string mapped = RemapWeldNodeName(restricted, source.AttachmentNodeNames);
                        if (mapped == restricted)
                        {
                            mapped = ""; // original node was consumed
                        }

                        definition.SetValue("restrictedNode", mapped, true);
                    }
                    // Do not merge controllers from different source parts, even
                    // when their clip names, durations and settings are identical.
                    WeldAnimationGroup group = new WeldAnimationGroup
                    {
                        Source = source,
                        Module = module,
                        Name = actualName,
                        OriginalName = originalName,
                        Duration = duration,
                        Wrap = wrap
                    };
                    groups.Add(group);
                    if (!isRcs && !isLight && !isSolar)
                    {
                        definition.SetValue("layer", groups.Count.ToString(CultureInfo.InvariantCulture), true);
                    }

                    if (!isLight && !isSolar)
                    {
                        source.MergedDefinitions.Add(module, definition);
                    }

                    if (!isRcs)
                    {
                        source.GeneralModuleCopies.Add(module, 1);
                    }

                    source.OwnedAnimationGroups.Add(group);
                    if (!isRcs)
                    {
                        source.AnimationProviders.Add(module, group);
                    }

                    group.Bindings.AddRange(bindings);
                }
            }
            // Number every occurrence of a duplicate registered name, including
            // the first. Reserve all original names to avoid stealing e.g. Doors_1
            // from an independent clip. Allocation follows source/module order.
            Dictionary<string, int> nameCounts = groups.GroupBy(g => g.Name, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
            HashSet<string> reservedNames = new HashSet<string>(nameCounts.Keys, StringComparer.Ordinal);
            HashSet<string> usedNames = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, int> nextSuffix = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var group in groups)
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
                    if (string.IsNullOrEmpty(stem))
                    {
                        stem = "animation";
                    }

                    int suffix;
                    nextSuffix.TryGetValue(stem, out suffix);
                    do
                    {
                        name = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                    }
                    while (reservedNames.Contains(name) || !usedNames.Add(name));
                    nextSuffix[stem] = suffix;
                    if (duplicate)
                    {
                        duplicateNumber = suffix;
                    }
                }
                group.Name = name;
                var definition = group.Source.MergedDefinitions[group.Module];
                // Remove duplicate values, including from original config files.
                if (IsWeldAnimationGroup(group.Module))
                {
                    while (definition.HasValue(group.ConfigField))
                    {
                        definition.RemoveValue(group.ConfigField);
                    }

                    definition.AddValue(group.ConfigField, group.Name);
                }
                else
                {
                    while (definition.HasValue("animationName"))
                    {
                        definition.RemoveValue("animationName");
                    }

                    definition.AddValue("animationName", group.Name);
                }
                if (duplicateNumber > 0)
                {
                    NumberWeldAnimationActions(group, definition, duplicateNumber);
                }

                if (WeldedPartExportWindow.session.LogAnimations)
                {
                    Log.Info("[weld-animation] final binding: configured=" + group.OriginalName +
                    "; exported=" + group.Name + "; " + group.ConfigField + "=" + definition.GetValue(group.ConfigField));
                }
            }
            // Retain the first scalar ID for compatibility; disambiguate later
            // controllers sharing that ID (including the stock implicit default).
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> reserved = new HashSet<string>(groups.Select(g => g.Module.GetValue("moduleID") ?? "genericAnim"), StringComparer.Ordinal);
            foreach (var group in groups)
            {
                if (IsAnimatedWeldRcs(group.Module))
                {
                    continue;
                }

                if (IsWeldLightModule(group.Module) || IsWeldNonTrackingSolar(group.Module) || IsWeldAnimationGroup(group.Module))
                {
                    continue;
                }

                string id = group.Module.GetValue("moduleID") ?? "genericAnim";
                if (ids.Add(id))
                {
                    continue;
                }

                string unique = group.Name;
                while (reserved.Contains(unique) || !ids.Add(unique))
                {
                    unique += "_";
                }

                group.Source.MergedDefinitions[group.Module].SetValue("moduleID", unique, true);
            }
        }
        // Use the same number as the MU clip suffix for PAW events and action groups.
        // Resolve localization before appending the suffix; a modified #autoLOC key
        // would not be recognized by the stock module.
        private static void NumberWeldAnimationActions(WeldAnimationGroup group, ConfigNode definition, int number)
        {
            if (!IsWeldAnimationModule(group.Module))
            {
                return;
            }

            var live = FindWeldLiveAnimationModule(group.Source, group.Module);
            string suffix = " (" + number.ToString(CultureInfo.InvariantCulture) + ")";
            foreach (string field in new[] { "startEventGUIName", "endEventGUIName", "actionGUIName" })
            {
                string label = definition.GetValue(field);
                if (label == null && live != null)
                {
                    label = field == "startEventGUIName" ? live.startEventGUIName :
                        field == "endEventGUIName" ? live.endEventGUIName : live.actionGUIName;
                }
                // Stock ModuleAnimateGeneric defaults all three fields to this key.
                if (string.IsNullOrWhiteSpace(label))
                {
                    label = "#autoLOC_6001354";
                }

                label = ResolveDisplayText(label);
                if (string.IsNullOrWhiteSpace(label) || label == "#autoLOC_6001354")
                {
                    label = "Toggle";
                }

                while (definition.HasValue(field))
                {
                    definition.RemoveValue(field);
                }

                definition.AddValue(field, LocalizationValue(label + suffix));
            }
        }
        // A cargo bay has a spatial shielding volume. Keep one MODULE per bay
        // and point it to the independently retained source animation controller.
        // Cargo and thrust providers were numbered before sampling. Account for
        // dropped FX drivers in that same module order. Docking is resolved later.
        internal static void RemapAfterRcsDriverRemoval(WeldPlan plan, HashSet<ConfigNode> removed)
        {
            List<int> offsets = new List<int>();
            int skipped = 0;
            foreach (var source in plan.Sources)
            {
                foreach (var module in WeldConfigModules(source.Config))
                {
                    if (!RetainWeldConfigModule(source, module))
                    {
                        continue;
                    }

                    offsets.Add(skipped);
                    if (removed.Contains(module))
                    {
                        ++skipped;
                    }
                }
            }

            foreach (var item in plan.Modules.Where(m => m.ProducesModule && m.OutputConfig != null))
            {
                foreach (string field in new[] { "DeployModuleIndex", "thrustProviderModuleIndex" })
                {
                    int index;
                    if (int.TryParse(item.OutputConfig.GetValue(field), out index) &&
                        index >= 0 && index < offsets.Count && offsets[index] > 0)
                    {
                        item.OutputConfig.SetValue(field, (index - offsets[index]).ToString(CultureInfo.InvariantCulture), true);
                    }
                }
            }
        }

        private static void PlanWeldCargoBays(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            Dictionary<WeldAnimationGroup, int> finalIndices = new Dictionary<WeldAnimationGroup, int>();
            int index = 0;
            foreach (var source in sources)
            {
                foreach (var module in WeldConfigModules(source.Config))
                {
                    if (!RetainWeldConfigModule(source, module))
                    {
                        continue;
                    }

                    WeldAnimationGroup group;
                    if (source.AnimationProviders.TryGetValue(module, out group))
                    {
                        finalIndices.Add(group, index);
                    }

                    ++index;
                }
            }

            foreach (var source in sources)
            {
                var modules = WeldConfigModules(source.Config).ToArray();
                foreach (var bay in modules.Where(IsWeldCargoBay))
                {
                    int localIndex, finalIndex;
                    WeldAnimationGroup group;
                    if (!int.TryParse(bay.GetValue("DeployModuleIndex") ?? "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out localIndex) ||
                        localIndex < 0 || localIndex >= modules.Length ||
                        !source.AnimationProviders.TryGetValue(modules[localIndex], out group) || !finalIndices.TryGetValue(group, out finalIndex))
                    {
                        throw new InvalidOperationException("Cannot weld cargo bay on " + source.Part.partInfo.title +
                            ": DeployModuleIndex does not reference a retained ModuleAnimateGeneric. Check the config source or choose a static weld.");
                    }

                    var definition = Copy(bay);
                    definition.SetValue("DeployModuleIndex", finalIndex.ToString(CultureInfo.InvariantCulture), true);
                    var center = Vector3.zero;
                    if (bay.HasValue("lookupCenter") && !B9PartSwitchSupport.TryReadNodeVector(bay.GetValue("lookupCenter"), out center))
                    {
                        throw new InvalidOperationException("Invalid cargo bay lookupCenter on " + source.Part.partInfo.title);
                    }
                    // Source coordinates are part-local; move and rotate the
                    // center into the welded reference part's coordinate frame.
                    definition.SetValue("lookupCenter", Vector(WeldPoint(source, center)), true);
                    foreach (string field in new[] { "nodeInnerAftID", "nodeInnerForeID", "nodeOuterAftID", "nodeOuterForeID" })
                    {
                        string old = bay.GetValue(field);
                        if (string.IsNullOrEmpty(old))
                        {
                            continue;
                        }

                        string mapped = RemapWeldNodeName(old, source.AttachmentNodeNames);
                        definition.SetValue(field, mapped == old ? "" : mapped, true);
                    }
                    string container;
                    if (bay.HasValue("bayContainerName") && source.TransformNames.TryGetValue(bay.GetValue("bayContainerName"), out container))
                    {
                        definition.SetValue("bayContainerName", container, true);
                    }

                    source.MergedDefinitions.Add(bay, definition);
                    source.CargoAnimationProviders.Add(bay, group);
                }
            }
        }
        private static bool IsWeldDockingNode(ConfigNode module)
        {
            return WeldRules.IsDocking(module.GetValue("name"));
        }

        // Resolve source-local absolute indices against the unfiltered selected config,
        // then carry the canonical exported animation name rather than a stale index.
        private static void PlanWeldDockingAnimations(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            foreach (var source in sources)
            {
                var original = source.WorkingModuleSlots;
                var originalDocks = original.Where(IsWeldDockingNode).ToArray();
                var docks = WeldConfigModules(source.Config).Where(IsWeldDockingNode).ToArray();
                var animations = WeldConfigModules(source.Config).Where(IsWeldAnimationModule).ToArray();
                for (int i = 0; i < docks.Length; ++i)
                {
                    var dock = docks[i];
                    if (!RetainWeldConfigModule(source, dock) || !dock.HasValue("deployAnimationController"))
                    {
                        continue;
                    }

                    int local;
                    if (docks.Length != originalDocks.Length || dock.GetValues("deployAnimationController").Length != 1 ||
                        !int.TryParse(originalDocks[i].GetValue("deployAnimationController"), NumberStyles.Integer, CultureInfo.InvariantCulture, out local))
                    {
                        throw new InvalidOperationException("Cannot resolve docking deployAnimationController on " + source.Part.partInfo.title + ". Check the config source.");
                    }

                    if (local == -1)
                    {
                        continue; // stock no-controller sentinel
                    }

                    if (local < 0 || local >= original.Length || !IsWeldAnimationModule(original[local]))
                    {
                        throw new InvalidOperationException("Docking deployAnimationController on " + source.Part.partInfo.title +
                            " does not reference a source ModuleAnimateGeneric. Check the config source.");
                    }

                    int ordinal = original.Take(local).Count(IsWeldAnimationModule);
                    WeldAnimationGroup group;
                    if (animations.Length != original.Count(IsWeldAnimationModule) || ordinal >= animations.Length ||
                        !RetainWeldConfigModule(source, animations[ordinal]) ||
                        !source.AnimationProviders.TryGetValue(animations[ordinal], out group))
                    {
                        throw new InvalidOperationException("Cannot retain docking deployment animation on " + source.Part.partInfo.title + ". Check the config source.");
                    }

                    source.DockingAnimationProviders.Add(dock, group.Name);
                }
            }
        }

        // Use final MODULE order, after all consolidation, omission and saved fuel edits.
        // In an edited preview validate rather than silently changing the user's binding.
        private static void ResolveWeldDockingIndices(ConfigNode cfg, List<WeldSource> sources, bool validateOnly)
        {
            var modules = WeldConfigModules(cfg).ToArray();
            var docks = modules.Where(IsWeldDockingNode).ToArray();
            var planned = sources.SelectMany(source => WeldConfigModules(source.Config)
                .Where(m => IsWeldDockingNode(m) && RetainWeldConfigModule(source, m))
                .Select(m => new { Source = source, Module = m })).ToArray();
            if (docks.Length != planned.Length)
            {
                throw new InvalidOperationException("Weld docking definitions were added or removed. Reset to generated docking bindings.");
            }

            for (int i = 0; i < docks.Length; ++i)
            {
                string clip;
                if (!planned[i].Source.DockingAnimationProviders.TryGetValue(planned[i].Module, out clip))
                {
                    // Preserve absent and explicit -1 values; do not create a controller.
                    if (validateOnly && !docks[i].GetValues("deployAnimationController").SequenceEqual(planned[i].Module.GetValues("deployAnimationController")))
                    {
                        throw new InvalidOperationException("Docking deployAnimationController was changed in the config preview. Reset to generated docking bindings.");
                    }

                    continue;
                }
                int[] matches = Enumerable.Range(0, modules.Length).Where(j => IsWeldAnimationModule(modules[j]) &&
                    modules[j].GetValue("animationName") == clip).ToArray();
                if (matches.Length != 1)
                {
                    throw new InvalidOperationException("Cannot uniquely resolve welded docking animation '" + clip + "'.");
                }

                string index = matches[0].ToString(CultureInfo.InvariantCulture);
                if (validateOnly)
                {
                    if (docks[i].GetValues("deployAnimationController").Length != 1 || docks[i].GetValue("deployAnimationController") != index)
                    {
                        throw new InvalidOperationException("Docking deployAnimationController no longer points to '" + clip + "'. Reset to generated module order or correct the index.");
                    }
                }
                else
                {
                    while (docks[i].HasValue("deployAnimationController"))
                    {
                        docks[i].RemoveValue("deployAnimationController");
                    }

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
            string[] names = expected.Distinct(StringComparer.Ordinal).ToArray();
            if (names.Length == 0)
            {
                return true;
            }

            if (root == null)
            {
                return false;
            }

            List<string> states = new List<string>();
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var animation in root.GetComponentsInChildren<Animation>(true))
            {
                if (owner != null)
                {
                    var t = animation.transform;
                    while (t != null && t.GetComponent<Part>() == null)
                    {
                        t = t.parent;
                    }

                    if (t != owner.transform)
                    {
                        continue;
                    }
                }
                foreach (AnimationState state in animation)
                {
                    if (state == null || state.clip == null || string.IsNullOrEmpty(state.name))
                    {
                        continue;
                    }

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
                if (!string.IsNullOrEmpty(name))
                {
                    counts.TryGetValue(name, out count);
                }

                if (count != 1)
                {
                    valid = false;
                }

                ScaleDebug.RestoreWarning("[weld-animation] " + phase + "; animationName=" + name +
                    "; registeredStates=" + count + "; available=" + string.Join(", ", states.ToArray()));
            }
            return valid;
        }
    }
}
