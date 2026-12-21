// Transform aliases, attachment nodes and model references.
using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

using UnityEngine;

using static PartSculptor.RegisterToolbar;
using static PartSculptor.PartExportUtilities;

namespace PartSculptor
{
    internal static partial class WeldedPartExporter
    {
        // The original planners own naming and grouping. Index by object identity
        // because a name can designate several nozzles, including sibling nodes.
        internal static void BuildWeldTransformMap(WeldSource source, int index, WeldPlan plan = null)
        {
            var owner = plan?.PartLookup[source.Part];
            source.TransformMap.Clear();
            source.Wrapper = new WeldTransformPlan
            {
                Owner = owner,
                OutputName = WeldWrapperName(source, index),
                Include = true,
                Position = source.Position,
                Rotation = source.Rotation,
                Scale = Vector3.one
            };
            plan?.Transforms.Add(source.Wrapper);

            MapModelNode(source, source.Model, source.Wrapper, plan);
            foreach (var alias in source.LegacyTransforms)
            {
                var parent = alias.Parent == null ? source.Wrapper : source.TransformMap[alias.Parent];
                alias.Mapping = new WeldTransformPlan
                {
                    Owner = owner,
                    Parent = parent,
                    OutputName = alias.Name,
                    Include = parent.Include,
                    Position = alias.Position,
                    Rotation = alias.Rotation,
                    Scale = alias.Scale
                };
                plan?.Transforms.Add(alias.Mapping);
            }
        }

        private static void MapModelNode(WeldSource source, Transform node, WeldTransformPlan parent, WeldPlan plan)
        {
            // Traversal starts inside the source model. Stop at the first child
            // part boundary, including inactive branches.
            var part = node.GetComponent<Part>();
            if (part != null && part != source.Part)
            {
                return;
            }

            WeldTransformPlan entry = new WeldTransformPlan
            {
                Owner = parent.Owner,
                Source = node,
                Parent = parent,
                OriginalName = node.name,
                OutputName = WeldExportTransformName(source, node),
                OriginalPath = parent == source.Wrapper ? node.name : parent.OriginalPath + "/" + node.name,
                Position = node.localPosition,
                Rotation = node.localRotation,
                Scale = node.localScale,
                Include = parent.Include && node.gameObject.activeInHierarchy
            };
            source.TransformMap.Add(node, entry);
            plan?.Transforms.Add(entry);

            foreach (Transform child in node)
            {
                MapModelNode(source, child, entry, plan);
            }
        }

        internal static void AddWeldAnimationParents(WeldSource source, WeldPlan plan)
        {
            foreach (var pair in source.AnimationParents)
            {
                var node = source.TransformMap[pair.Key];
                WeldTransformPlan wrapper = new WeldTransformPlan
                {
                    Owner = node.Owner,
                    Parent = node.Parent,
                    Include = true,
                    OutputName = pair.Value,
                    Position = Vector3.zero,
                    Rotation = Quaternion.identity,
                    Scale = Vector3.one
                };
                node.Parent = wrapper;
                plan?.Transforms.Add(wrapper);
            }
        }

        internal static IEnumerable<string> WeldModuleTransformTargets(ConfigNode node)
        {
            foreach (ConfigNode.Value value in node.values)
            {
                if (!string.IsNullOrWhiteSpace(value.value) && (IsWeldTransformField(value.name) ||
                    value.name == "seatPivotName" || value.name == "lightName" || value.name == "lightMeshRendererName" ||
                    value.name == "flareRendererName" || value.name == "bayContainerName" || value.name == "ImpactTransform" ||
                    value.name == "weldFrameName" || value.name == "weldLiftPointName" || value.name == "weldPressurePointName"))
                {
                    yield return value.value;
                }
            }

            foreach (ConfigNode child in node.nodes)
            {
                foreach (string name in WeldModuleTransformTargets(child))
                {
                    yield return name;
                }
            }
        }

        private static bool IsWeldTransformField(string field)
        {
            return field.EndsWith("TransformName", StringComparison.OrdinalIgnoreCase) ||
                field.Equals("transformName", StringComparison.OrdinalIgnoreCase) ||
                field.Equals("transform", StringComparison.OrdinalIgnoreCase) ||
                field.Equals("textureQuadName", StringComparison.OrdinalIgnoreCase) ||
                field.Equals("pivotName", StringComparison.OrdinalIgnoreCase);
        }

        private static void PlanWeldEngineTransforms(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<WeldSource, HashSet<string>> modelNames = new Dictionary<WeldSource, HashSet<string>>();
            Dictionary<string, List<WeldSource>> requests = new Dictionary<string, List<WeldSource>>(StringComparer.Ordinal);
            foreach (var source in sources)
            {
                HashSet<string> names = new HashSet<string>(source.Model.GetComponentsInChildren<Transform>(false)
                    .Where(t => t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part)
                    .Select(t => t.name), StringComparer.Ordinal);
                modelNames.Add(source, names);
                used.UnionWith(names);
                var modules = WeldConfigModules(source.Config).ToArray();
                source.EngineIdentity = source.Part.partInfo.name + "\n" + string.Join("\n", modules
                    .Where(m => IsWeldEngine(m) || WeldRules.IsGimbal(m.GetValue("name")))
                    .Select(WeldSignature).Concat(WeldEffectStanzas(source.Config).Select(WeldSignature)).ToArray());
                foreach (var module in modules)
                {
                    string field = IsWeldEngine(module) ? "thrustVectorTransformName" :
                        WeldRules.IsGimbal(module.GetValue("name")) ? "gimbalTransformName" : null;
                    if (field == null)
                    {
                        continue;
                    }

                    foreach (string name in module.GetValues(field))
                    {
                        if (string.IsNullOrEmpty(name))
                        {
                            continue;
                        }

                        List<WeldSource> owners;
                        if (!requests.TryGetValue(name, out owners))
                        {
                            requests.Add(name, owners = new List<WeldSource>());
                        }

                        if (!owners.Contains(source))
                        {
                            owners.Add(source);
                        }
                    }
                }
                foreach (string name in WeldEffectStanzas(source.Config).SelectMany(WeldEffectTransforms).Distinct(StringComparer.Ordinal))
                {
                    List<WeldSource> owners;
                    if (!requests.TryGetValue(name, out owners))
                    {
                        requests.Add(name, owners = new List<WeldSource>());
                    }

                    if (!owners.Contains(source))
                    {
                        owners.Add(source);
                    }
                }
            }
            // Stable selection order, with names reserved globally to avoid collisions with existing suffixes.
            foreach (string name in requests.Keys.OrderBy(n => n, StringComparer.Ordinal))
            {
                var owners = requests[name];
                List<IGrouping<string, WeldSource>> groups = owners.GroupBy(source => source.EngineIdentity, StringComparer.Ordinal).ToList();
                bool unrelated = sources.Any(source => !owners.Contains(source) && modelNames[source].Contains(name));
                if (groups.Count <= 1 && !unrelated)
                {
                    continue;
                }

                int ordinal = 0;
                foreach (var group in groups)
                {
                    string numbered;
                    do
                    {
                        numbered = name + "_" + (++ordinal).ToString(CultureInfo.InvariantCulture);
                    }
                    while (!used.Add(numbered));
                    foreach (var source in group)
                    {
                        source.TransformNames.Add(name, numbered);
                    }
                }
            }
        }
        // Isolate each retained RCS controller. All nozzles of one controller
        // retain a shared name, because KSP resolves the full named transform group.
        private static void PlanWeldRcsTransforms(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            HashSet<string> used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(true)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values))
                .Concat(sources.SelectMany(s => s.LegacyTransforms.Select(t => t.Name)))
                .Concat(sources.Select((s, i) => WeldWrapperName(s, i))), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                var source = sources[index];
                var modules = WeldConfigModules(source.Config).Where(m => IsWeldRcs(m) && RetainWeldConfigModule(source, m)).ToArray();
                HashSet<string> bound = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < modules.Length; ++i)
                {
                    var module = modules[i];
                    string[] values = module.GetValues("thrusterTransformName");
                    string target = values.Length == 1 ? values[0] : null;
                    // Resolve an implicit default from the matching live module; do
                    // not assume a particular stock or modded thruster name.
                    if (values.Length == 0)
                    {
                        string type = module.GetValue("name");
                        var configs = modules.Where(m => m.GetValue("name") == type).ToArray();
                        var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores)
                            .Where(m => m.moduleName == type).ToArray();
                        int slot = Array.IndexOf(configs, module);
                        if (configs.Length == live.Length && slot >= 0)
                        {
                            var member = ExponentBinding.FindMember(live[slot].GetType(), "thrusterTransformName");
                            if (member != null)
                            {
                                target = ExponentBinding.Read(member, live[slot]) as string;
                            }
                        }
                    }
                    if (string.IsNullOrEmpty(target))
                    {
                        throw new InvalidOperationException("Cannot weld " + module.GetValue("name") +
                            " on " + source.Part.partInfo.title + ": missing or ambiguous thrusterTransformName. Check the config source.");
                    }

                    var matches = source.Model.GetComponentsInChildren<Transform>(false)
                        .Where(t => t.name == target && t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part).ToArray();
                    if (matches.Length == 0)
                    {
                        throw new InvalidOperationException("Cannot weld " + module.GetValue("name") + " on " +
                            source.Part.partInfo.title + ": no active thruster transform named '" + target + "'. Check the config source.");
                    }

                    string stem = "weld_rcs_" + index.ToString(CultureInfo.InvariantCulture) + "_" + i.ToString(CultureInfo.InvariantCulture);
                    string renamed = stem;
                    int suffix = 0;
                    while (!used.Add(renamed))
                    {
                        renamed = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                    }
                    // Normally rename the actual exported nozzles (including EFFECTS
                    // references). If another controller needs the original group,
                    // create coincident identity children instead: they follow the
                    // original nozzle's position, rotation, scale and animation.
                    bool first = bound.Add(target);
                    bool shared = WeldConfigModules(source.Config).Any(m => !IsWeldRcs(m) &&
                        RetainWeldConfigModule(source, m) && WeldEffectTransforms(m).Contains(target));
                    if (first && !shared)
                    {
                        source.TransformNames[target] = renamed;
                    }
                    else
                    {
                        foreach (var t in matches)
                        {
                            source.LegacyTransforms.Add(new WeldLegacyTransform
                            {
                                Name = renamed,
                                Parent = t,
                                Position = Vector3.zero,
                                Rotation = Quaternion.identity,
                                Scale = Vector3.one
                            });
                        }
                    }

                    source.RcsOriginalTargets.Add(module, target);
                    source.RcsThrusterNames.Add(module, renamed);
                    source.RcsThrusterCounts.Add(renamed, matches.Length);
                }
            }
        }

        // Rewrite known transform references in copied CFG nodes only, never the live model/config.
        private static void RemapWeldTransformReferences(ConfigNode node, Dictionary<string, string> names)
        {
            if (names.Count == 0)
            {
                return;
            }

            foreach (ConfigNode.Value value in node.values)
            {
                string replacement;
                if ((value.name.EndsWith("TransformName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("transformName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("transform", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("textureQuadName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("pivotName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("seatPivotName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("lightName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("lightMeshRendererName", StringComparison.OrdinalIgnoreCase) ||
                    value.name.Equals("flareRendererName", StringComparison.OrdinalIgnoreCase)) &&
                    !string.IsNullOrEmpty(value.value) && names.TryGetValue(value.value, out replacement))
                {
                    value.value = replacement;
                }
            }
            foreach (ConfigNode child in node.nodes)
            {
                RemapWeldTransformReferences(child, names);
            }
        }

        internal static string WeldWrapperName(WeldSource source, int index)
        {
            return "welded_part_" + source.Part.partInfo.name + "_" + index.ToString(CultureInfo.InvariantCulture);
        }
        internal static string WeldExportTransformName(WeldSource source, Transform transform)
        {
            string renamed;
            return source.TransformNames.TryGetValue(transform.name, out renamed) ? renamed : transform.name;
        }

        // Animation paths use / as a separator. KSP can name a model clone by
        // its full GameData URL, so such literal names need a safe exported name.
        // Make named cargo containers unique too, since lookup is by name.
        // Fixed panels need a raycast position/orientation, not an animated mesh
        // binding. Preserve the exact reference as an empty, uniquely named MU
        // transform when the original name cannot be safely renamed globally.
        private static bool TryWeldFixedSolarRaycast(WeldSource source, ModuleDeployableSolarPanel panel,
            string target, int index, HashSet<string> used, out string name)
        {
            name = null;
            var all = source.Model.GetComponentsInChildren<Transform>(true)
                .Where(t => t.GetComponentInParent<Part>() == source.Part).ToArray();
            var candidates = all.Where(t => t.name == target).ToArray();
            // Prefer the controller's cached runtime reference, if available.
            Transform binding = null;
            for (var type = panel.GetType(); type != null && binding == null; type = type.BaseType)
            {
                var field = type.GetField("raycastTransform", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.DeclaredOnly);
                if (field != null && typeof(Transform).IsAssignableFrom(field.FieldType))
                {
                    binding = field.GetValue(panel) as Transform;
                }
            }
            if (binding == null || !all.Contains(binding))
            {
                binding = source.Part.FindModelTransform(target);
            }

            if (binding == null || !all.Contains(binding))
            {
                var active = candidates.Where(t => t.gameObject.activeInHierarchy).ToArray();
                binding = active.Length == 1 ? active[0] : candidates.Length == 1 ? candidates[0] : null;
            }
            // Replacement models (e.g. ReStock) may use suncatcher instead
            // of the original configured name. Only accept an unambiguous
            // active reference on this source part, never a sibling panel.
            if (binding == null && candidates.Length == 0)
            {
                var catchers = all.Where(t => t.gameObject.activeInHierarchy &&
                    string.Equals(t.name, "suncatcher", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (catchers.Length == 1)
                {
                    binding = catchers[0];
                    if (WeldedPartExportWindow.session.LogSolar)
                    {
                        Log.Info("[weld-solar] replacement raycast: " + target + " -> " + binding.name +
                        "; source=" + index + "; part=" + source.Part.partInfo.name);
                    }
                }
            }
            if (binding == null)
            {
                if (WeldedPartExportWindow.session.LogSolar)
                {
                    Log.Info("[weld-solar] unresolved fixed raycast=" + target + "; candidates=" + candidates.Length +
                    "; model transforms=" + string.Join(", ", all.Select(t => t.name + (t.gameObject.activeInHierarchy ? " (active)" : " (inactive)")).ToArray()));
                }

                return false;
            }
            var parent = binding;
            while (parent != null && !parent.gameObject.activeInHierarchy)
            {
                parent = parent.parent;
            }

            if (parent == null || !all.Contains(parent))
            {
                return false;
            }

            string stem = "weld_solar_raycast_" + index.ToString(CultureInfo.InvariantCulture) + "_" + WeldAnimationToken(target);
            name = stem;
            int suffix = 0;
            while (!used.Add(name))
            {
                name = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
            }

            source.LegacyTransforms.Add(new WeldLegacyTransform
            {
                Name = name,
                Parent = parent,
                Position = parent.InverseTransformPoint(binding.position),
                Rotation = Quaternion.Inverse(parent.rotation) * binding.rotation,
                Scale = Vector3.one
            });
            if (WeldedPartExportWindow.session.LogSolar)
            {
                Log.Info("[weld-solar] fixed raycast alias: " + target + " -> " + name +
                "; selected=" + binding.name + "; active=" + binding.gameObject.activeInHierarchy +
                "; candidates=" + candidates.Length + "; parent=" + parent.name);
            }

            return true;
        }

        // Stock control surfaces resolve one transform by name, unlike engine thrust groups.
        // Each source gets a separate binding, including mirrored copies of the same winglet.
        private static bool IsWeldKerbalSeat(ConfigNode module)
        {
            return module.GetValues("name").Any(WeldRules.IsSeat);
        }

        // Each external command seat needs its own actual model pivot, even when
        // identical source parts have identical seatPivotName values.
        private static void PlanWeldKerbalSeats(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            HashSet<string> used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(true)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values))
                .Concat(sources.SelectMany(s => s.LegacyTransforms.Select(t => t.Name)))
                .Concat(sources.Select((s, i) => WeldWrapperName(s, i))), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                var source = sources[index];
                if (HasWeldVisualOnlyPart(source.Part))
                {
                    continue;
                }

                var modules = WeldConfigModules(source.Config).Where(m => IsWeldKerbalSeat(m) && RetainWeldConfigModule(source, m)).ToArray();
                var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).Where(m => WeldRules.IsSeat(m.moduleName)).ToArray();
                if (modules.Length == 0 && live.Length == 0)
                {
                    continue;
                }

                if (modules.Length != live.Length)
                {
                    throw new InvalidOperationException("Cannot match KerbalSeat configuration on " + source.Part.partInfo.title + ". Use the loaded config.");
                }

                HashSet<string> bound = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < modules.Length; ++i)
                {
                    // Prefer the live binding (e.g. after a model replacement).
                    // Read the field through the existing reflection helper, so no
                    // dependency on the visibility of the stock field is needed.
                    var member = ExponentBinding.FindMember(live[i].GetType(), "seatPivotName");
                    string target = member == null ? null : ExponentBinding.Read(member, live[i]) as string;
                    if (string.IsNullOrEmpty(target))
                    {
                        target = modules[i].GetValue("seatPivotName");
                    }

                    if (modules.Length > 1 && modules[i].GetValue("seatPivotName") != target)
                    {
                        throw new InvalidOperationException("Cannot match multiple KerbalSeat bindings on " + source.Part.partInfo.title + ". Use the loaded config.");
                    }

                    if (string.IsNullOrEmpty(target) || modules[i].GetValues("seatPivotName").Length > 1)
                    {
                        throw new InvalidOperationException("Missing or ambiguous seatPivotName on " + source.Part.partInfo.title);
                    }

                    var matches = source.Model.GetComponentsInChildren<Transform>(false)
                        .Where(t => t.name == target && t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part).ToArray();
                    if (matches.Length != 1 || !bound.Add(target))
                    {
                        throw new InvalidOperationException("Cannot weld KerbalSeat: missing, ambiguous or shared seat pivot '" + target + "' on " + source.Part.partInfo.title);
                    }

                    string renamed;
                    if (source.TransformNames.TryGetValue(target, out renamed))
                    {
                        // Preserve an existing independent mapping, but never a
                        // grouped engine binding shared with another source.
                        if (sources.Any(other => other != source && other.TransformNames.Values.Contains(renamed)))
                        {
                            throw new InvalidOperationException("KerbalSeat shares a grouped transform on " + source.Part.partInfo.title);
                        }
                    }
                    else
                    {
                        string stem = "weld_seat_" + index.ToString(CultureInfo.InvariantCulture) + "_" + i.ToString(CultureInfo.InvariantCulture);
                        renamed = stem;
                        int suffix = 0;
                        while (!used.Add(renamed))
                        {
                            renamed = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                        }

                        source.TransformNames.Add(target, renamed);
                    }
                    var definition = Copy(modules[i]);
                    definition.SetValue("seatPivotName", target, true);
                    source.MergedDefinitions.Add(modules[i], definition);
                    Log.Info("[weld-seat] " + source.Part.partInfo.name + "; source=" + index + "; seat=" + i + "; " + target + " -> " + renamed);
                }
            }
        }

        private static void PlanWeldControlSurfaces(List<WeldSource> sources, bool removeFunctionality)
        {
            if (removeFunctionality)
            {
                return;
            }

            HashSet<string> used = new HashSet<string>(sources.SelectMany(s => s.Model.GetComponentsInChildren<Transform>(true)
                .Select(t => t.name)).Concat(sources.SelectMany(s => s.TransformNames.Values))
                .Concat(sources.SelectMany(s => s.LegacyTransforms.Select(t => t.Name))), StringComparer.Ordinal);
            for (int index = 0; index < sources.Count; ++index)
            {
                var source = sources[index];
                var modules = WeldConfigModules(source.Config).Where(IsWeldControlSurface).ToArray();
                if (modules.Length == 0)
                {
                    // Prevent an unsupported raw stock schema from leaking
                    // through if the handler rule was removed. Runtime-only
                    // modules still follow the existing unmapped policy.
                    if (WeldConfigModules(source.Config).Any(m => m.GetValues("name").Any(WeldRules.IsControlSurfaceSchema)))
                    {
                        throw new InvalidOperationException("Control surface requires a ControlSurface handler on " + source.Part.partInfo.title);
                    }

                    continue;
                }
                var live = WeldInstanceLiveModules(source.Part, source.InstanceIgnores).OfType<ModuleControlSurface>().ToArray();
                if (modules.Length != live.Length || live.Any(m => !WeldRules.IsControlSurfaceController(m)))
                {
                    throw new InvalidOperationException("Cannot match control surface configuration on " + source.Part.partInfo.title);
                }

                HashSet<string> bound = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < modules.Length; ++i)
                {
                    string target = live[i].transformName;
                    if (string.IsNullOrEmpty(target))
                    {
                        target = modules[i].GetValue("transformName");
                    }

                    if (string.IsNullOrEmpty(target))
                    {
                        target = "obj_ctrlSrf";
                    }

                    var matches = source.Model.GetComponentsInChildren<Transform>(false)
                        .Where(t => t.name == target && t.gameObject.activeInHierarchy && t.GetComponentInParent<Part>() == source.Part).ToArray();
                    if (matches.Length != 1 || !bound.Add(target))
                    {
                        throw new InvalidOperationException("Cannot isolate control surface transform '" + target + "' on " + source.Part.partInfo.title);
                    }

                    string previous;
                    if (source.TransformNames.TryGetValue(target, out previous) && sources.Any(other => other != source && other.TransformNames.Values.Contains(previous)))
                    {
                        throw new InvalidOperationException("Control surface shares a grouped transform on " + source.Part.partInfo.title);
                    }

                    string stem = "weld_ctrlsurface_" + index.ToString(CultureInfo.InvariantCulture) + "_" + i.ToString(CultureInfo.InvariantCulture);
                    string renamed = stem;
                    int suffix = 0;
                    while (!used.Add(renamed))
                    {
                        renamed = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
                    }

                    source.TransformNames[target] = renamed;
                    var definition = Copy(modules[i]);
                    definition.SetValue("transformName", target, true);
                    var surface = live[i];
                    var originalFrame = ModuleWeldedControlSurface.OriginalFrame(surface);
                    if (originalFrame == null || originalFrame.GetComponentInParent<Part>() != source.Part)
                    {
                        throw new InvalidOperationException("Missing original control surface frame on " + source.Part.partInfo.title);
                    }

                    var root = source.Part.transform;
                    Vector3 lift = source.Part.CoLOffset, pressure = source.Part.CoPOffset;
                    ModuleWeldedControlSurface previouslyWelded = surface as ModuleWeldedControlSurface;
                    if (previouslyWelded != null)
                    {
                        var originalLift = source.Part.FindModelTransform(previouslyWelded.weldLiftPointName);
                        var originalPressure = source.Part.FindModelTransform(previouslyWelded.weldPressurePointName);
                        if (originalLift == null || originalPressure == null)
                        {
                            throw new InvalidOperationException("Missing original welded aerodynamic points on " + source.Part.partInfo.title);
                        }

                        lift = root.InverseTransformPoint(originalLift.position);
                        pressure = root.InverseTransformPoint(originalPressure.position);
                    }
                    definition.SetValue("name", WeldRules.ControlSurfaceOutputName, true);
                    definition.SetValue("weldFrameName", AddWeldControlMarker(source, used, renamed + "_frame",
                        root.InverseTransformPoint(originalFrame.position), Quaternion.Inverse(root.rotation) * originalFrame.rotation), true);
                    definition.SetValue("weldLiftPointName", AddWeldControlMarker(source, used, renamed + "_lift", lift, Quaternion.identity), true);
                    definition.SetValue("weldPressurePointName", AddWeldControlMarker(source, used, renamed + "_pressure", pressure, Quaternion.identity), true);
                    definition.SetValue("weldDeflectionDirection", Number(ModuleWeldedControlSurface.OriginalDirection(surface)), true);
                    definition.SetValue("ignorePitch", surface.ignorePitch.ToString(), true);
                    definition.SetValue("ignoreRoll", surface.ignoreRoll.ToString(), true);
                    definition.SetValue("ignoreYaw", surface.ignoreYaw.ToString(), true);
                    definition.SetValue("authorityLimiter", Number(surface.authorityLimiter), true);
                    definition.SetValue("ctrlSurfaceRange", Number(surface.ctrlSurfaceRange), true);
                    definition.SetValue("ctrlSurfaceArea", Number(surface.ctrlSurfaceArea), true);
                    definition.SetValue("deflectionLiftCoeff", Number(surface.deflectionLiftCoeff), true);
                    definition.SetValue("deployInvert", surface.deployInvert.ToString(), true);
                    definition.SetValue("partDeployInvert", surface.partDeployInvert.ToString(), true);
                    definition.SetValue("mirrorDeploy", surface.mirrorDeploy.ToString(), true);
                    definition.SetValue("usesMirrorDeploy", surface.usesMirrorDeploy.ToString(), true);
                    source.MergedDefinitions[modules[i]] = definition;
                    Log.Info("[weld-control-surface] " + source.Part.partInfo.name + "; source=" + index + "; " + target + " -> " + renamed);
                }
            }
        }

        private static string AddWeldControlMarker(WeldSource source, HashSet<string> used, string stem,
            Vector3 position, Quaternion rotation)
        {
            string name = stem;
            int suffix = 0;
            while (!used.Add(name))
            {
                name = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture);
            }
            // Null parent writes the marker under the source's rigid MU wrapper.
            source.LegacyTransforms.Add(new WeldLegacyTransform
            {
                Name = name,
                Parent = null,
                Position = position,
                Rotation = rotation,
                Scale = Vector3.one
            });
            return name;
        }

        internal static Vector3 WeldPoint(WeldSource source, Vector3 point)
        {
            return source.Position + source.Rotation * point;
        }
        internal static bool InternalNode(AttachNode node, HashSet<Part> selected)
        {
            return node != null && node.attachedPart != null && selected.Contains(node.attachedPart);
        }
        internal static string WeldStackNodeId(int sourceIndex, int nodeIndex, AttachNode node)
        {
            // KSP parses node_stack_<id> at underscores; p0_0_bottom loads as p0.
            // Keep the entire generated ID in a single token, even for source IDs with underscores.
            string id = Regex.Replace(node.id ?? "node", "[^A-Za-z0-9]+", "");
            return "p" + sourceIndex.ToString(CultureInfo.InvariantCulture) + "n" +
                nodeIndex.ToString(CultureInfo.InvariantCulture) + "x" + id;
        }
        // Resolve before module remapping. Both the builder and standalone
        // export use these snapshots, including the live, already scaled size.
        private static void PlanWeldAttachmentNodes(List<WeldSource> sources)
        {
            HashSet<Part> selected = new HashSet<Part>(sources.Select(s => s.Part));
            WeldAttachmentPlan surface = null;
            for (int i = 0; i < sources.Count; ++i)
            {
                var source = sources[i];
                int ordinal = 0;
                if (source.Part.attachNodes != null)
                {
                    foreach (var node in source.Part.attachNodes)
                    {
                        if (node == null || node == source.Part.srfAttachNode)
                        {
                            continue;
                        }

                        var entry = SnapshotNode(source, node, selected, false);
                        if (!entry.Include)
                        {
                            continue;
                        }

                        string renamed = WeldStackNodeId(i, ordinal++, node);
                        entry.OutputId = renamed;
                        // Module references to repeated IDs bind to the first exported node.
                        if (node.id != null && !source.AttachmentNodeNames.ContainsKey(node.id))
                        {
                            source.AttachmentNodeNames.Add(node.id, renamed);
                        }
                    }
                }
                foreach (var group in source.Attachments.GroupBy(n => n.OriginalId, StringComparer.OrdinalIgnoreCase))
                {
                    if (group.Count() > 1)
                    {
                        foreach (var entry in group)
                        {
                            entry.DuplicateId = true;
                        }
                    }
                }

                var srf = source.Part.srfAttachNode;
                if (srf == null)
                {
                    continue;
                }

                var candidate = SnapshotNode(source, srf, selected, true);
                if (!candidate.Include)
                {
                    continue;
                }
                // Sources are anchor-first. A connected external surface takes priority.
                candidate.Include = false;
                candidate.Reason = "Another surface node was selected.";
                if (surface == null || candidate.ExternallyAttached)
                {
                    surface = candidate;
                }
            }
            if (surface != null)
            {
                surface.Include = true;
                surface.OutputId = "node_attach";
                surface.Reason = null;
            }
        }

        private static WeldAttachmentPlan SnapshotNode(WeldSource source, AttachNode node, HashSet<Part> selected, bool surface)
        {
            bool connected = InternalNode(node, selected);
            WeldAttachmentPlan entry = new WeldAttachmentPlan
            {
                OriginalId = node.id,
                Surface = surface,
                Size = node.size,
                Position = WeldPoint(source, node.position),
                Orientation = source.Rotation * node.orientation,
                InternalConnection = connected,
                ExternallyAttached = !connected && node.attachedPart != null,
                Include = !connected && !source.CompoundVisualOnly,
                Reason = connected ? "Internal connection." : source.CompoundVisualOnly ? "Visual compound part." : null
            };
            source.Attachments.Add(entry);
            return entry;
        }

        internal static bool MultipleWeldSurfaces(IEnumerable<WeldSource> sources)
        {
            return sources.Where(s => !s.CompoundVisualOnly).SelectMany(s => s.Attachments)
                .Count(n => n.Surface && n.ExternallyAttached) > 1;
        }

        private static bool IsWeldNodeReference(string field)
        {
            return field == "bodyLiftOnlyAttachName" || field == "attachNodeName";
        }
        private static string RemapWeldNodeName(string value, Dictionary<string, string> names)
        {
            string renamed;
            if (value != null && names.TryGetValue(value, out renamed))
            {
                return renamed;
            }
            // Also accept the full node_stack_* spelling if supplied by a module.
            const string prefix = "node_stack_";
            return value != null && value.StartsWith(prefix, StringComparison.Ordinal) &&
                names.TryGetValue(value.Substring(prefix.Length), out renamed)
                ? prefix + renamed
                : value;
        }
        private static void RemapWeldNodeReferences(ConfigNode node, Dictionary<string, string> names)
        {
            foreach (ConfigNode.Value field in node.values)
            {
                if (IsWeldNodeReference(field.name))
                {
                    field.value = RemapWeldNodeName(field.value, names);
                }
            }

            foreach (ConfigNode child in node.nodes)
            {
                RemapWeldNodeReferences(child, names);
            }
        }
        private static void AddWeldedNode(ConfigNode cfg, WeldSource source, WeldAttachmentPlan node)
        {
            string key = node.ConfigKey;
            string text = Vector(node.Position) + ", " + Vector(node.Orientation) + ", " + node.Size.ToString(CultureInfo.InvariantCulture);
            string original = source.Config.GetValue(node.Surface ? "node_attach" : "node_stack_" + node.OriginalId);
            if (original != null)
            {
                string[] fields = original.Split(',');
                for (int i = 7; i < fields.Length; ++i)
                {
                    text += ", " + fields[i].Trim();
                }
            }
            cfg.AddValue(key, text);
        }
    }
}
