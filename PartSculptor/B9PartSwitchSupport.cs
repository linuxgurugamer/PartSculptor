// Optional B9PartSwitch integration. No B9 DLL reference is required.
// baseVolume is updated from an immutable native baseline. B9 then owns the
// resources created from that volume; PartSculptor must not rescale them again.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    internal sealed class B9PartSwitchSupport
    {
        private sealed class VolumeBinding
        {
            internal PartModule Module;
            internal MemberInfo BaseVolumeMember;
            internal MethodInfo UpdateVolumeMethod;
            internal MethodInfo IsManagedResourceMethod;
            internal MemberInfo ManagesResourcesMember;
            internal string Key;
            internal double Native;
        }

        // B9 child switchers may add (or subtract) subtype-specific tank volume
        // from another B9 switcher via parentID. Each subtype needs a native,
        // unscaled baseline, independent of which subtype is selected.
        private sealed class ParentVolumeBinding
        {
            internal PartModule Child;
            internal object Subtype;
            internal MemberInfo ValueMember;
            internal string ParentId;
            internal string Key;
            internal double Native;
        }

        private readonly List<PartModule> switchers = new List<PartModule>();
        private readonly List<VolumeBinding> volumes = new List<VolumeBinding>();
        private readonly List<ParentVolumeBinding> parentVolumes = new List<ParentVolumeBinding>();
        private bool queryingMass;
        private bool queryingCost;

        private static bool IsB9(PartModule module)
        {
            return module != null &&
                (string.Equals(module.moduleName, "ModuleB9PartSwitch", StringComparison.Ordinal) ||
                 string.Equals(module.GetType().Name, "ModuleB9PartSwitch", StringComparison.Ordinal));
        }

        private static double Number(object target, string name, double fallback = 0d)
        {
            if (target == null)
            {
                return fallback;
            }

            try
            {
                var member = ExponentBinding.FindMember(target.GetType(), name);
                if (member == null)
                {
                    return fallback;
                }

                object value = ExponentBinding.Read(member, target);
                return value == null ? fallback : Convert.ToDouble(value, CultureInfo.InvariantCulture);
            }
            catch { return fallback; }
        }

        private static bool FiniteNonNegative(double value)
        {
            return value >= 0d && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool FiniteSigned(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) &&
                value >= -float.MaxValue && value <= float.MaxValue;
        }

        // The same native signed adjustment must be reused for every morph,
        // stretch, subtype switch, craft reload and undo. Never use an already
        // scaled runtime value as the source for the next adjustment.
        internal static double ScaleParentVolume(double native, double volumeFactor)
        {
            return ScaleMath.B9ParentVolume(native, volumeFactor);
        }

        internal static string ParentVolumeKey(int index, string moduleId,
            string subtypeName)
        {
            return ResourceKey(VolumeKey(index, moduleId), subtypeName);
        }

        private static IEnumerable<object> Subtypes(PartModule module)
        {
            if (module == null)
            {
                yield break;
            }

            var member = ExponentBinding.FindMember(module.GetType(), "subtypes");
            if (member == null)
            {
                yield break;
            }

            IEnumerable entries = null;
            try
            {
                entries = ExponentBinding.Read(member, module) as IEnumerable;
            }
            catch { }
            if (entries == null)
            {
                yield break;
            }

            foreach (object entry in entries)
            {
                if (entry != null)
                {
                    yield return entry;
                }
            }
        }

        private static string SubtypeName(object subtype)
        {
            if (subtype == null)
            {
                return "";
            }

            try
            {
                // Actual B9 PartSubtype exposes Name and subtypeName.
                var name = ExponentBinding.FindMember(subtype.GetType(), "Name") ??
                    ExponentBinding.FindMember(subtype.GetType(), "subtypeName");
                object value = name != null ? ExponentBinding.Read(name, subtype) : null;
                return value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : "";
            }
            catch { return ""; }
        }

        private static bool NativeSubtypeVolume(Part part, int switchIndex,
            int subtypeIndex, string subtypeName, out double native)
        {
            native = 0d;
            var config = part != null && part.partInfo != null ?
                part.partInfo.partConfig : null;
            if (config == null)
            {
                return false;
            }

            int index = 0;
            foreach (var moduleNode in config.GetNodes("MODULE"))
            {
                if (!string.Equals(moduleNode.GetValue("name"), "ModuleB9PartSwitch",
                    StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (index++ != switchIndex)
                {
                    continue;
                }

                int subtypeOrdinal = 0;
                foreach (var subtypeNode in moduleNode.GetNodes("SUBTYPE"))
                {
                    if (subtypeOrdinal++ != subtypeIndex)
                    {
                        continue;
                    }

                    if (!string.Equals(subtypeNode.GetValue("name") ?? "", subtypeName,
                        StringComparison.Ordinal))
                    {
                        return false;
                    }

                    string source = subtypeNode.GetValue("volumeAddedToParent");
                    if (string.IsNullOrEmpty(source))
                    {
                        native = 0d;
                        return true;
                    }
                    return double.TryParse(source, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out native) && FiniteSigned(native);
                }
                return false;
            }
            return false;
        }

        private void CaptureParentVolumes(Part part,
            IDictionary<string, double> saved, double currentStretchVolume,
            IList<PartModule> prefabSwitchers)
        {
            for (int i = 0; i < switchers.Count; ++i)
            {
                var module = switchers[i];
                string parentId = Value(module, "parentID");
                if (string.IsNullOrEmpty(parentId))
                {
                    continue;
                }
                // B9's source has a public `subtypes` List<PartSubtype> and a
                // public float PartSubtype.volumeAddedToParent. Reflect them to
                // avoid a hard B9PartSwitch assembly dependency.
                List<object> prefabSubtypes = new List<object>();
                if (i < prefabSwitchers.Count)
                {
                    prefabSubtypes.AddRange(Subtypes(prefabSwitchers[i]));
                }

                int ordinal = 0;
                foreach (object subtype in Subtypes(module))
                {
                    string name = SubtypeName(subtype);
                    if (string.IsNullOrEmpty(name))
                    {
                        ++ordinal;
                        continue;
                    }
                    var field = ExponentBinding.FindMember(subtype.GetType(),
                        "volumeAddedToParent");
                    if (field == null)
                    {
                        ++ordinal;
                        continue;
                    }
                    double live;
                    try
                    {
                        live = Convert.ToDouble(ExponentBinding.Read(field, subtype),
                        CultureInfo.InvariantCulture);
                    }
                    catch { ++ordinal; continue; }
                    if (!FiniteSigned(live))
                    {
                        ++ordinal;
                        continue;
                    }
                    string key = ParentVolumeKey(i, Value(module, "moduleID"), name);
                    double native;
                    if (saved != null && saved.TryGetValue(key, out native) &&
                        FiniteSigned(native))
                    {
                    }
                    else if (NativeSubtypeVolume(part, i, ordinal, name, out native))
                    {
                    }
                    else
                    {
                        native = ordinal < prefabSubtypes.Count &&
                        string.Equals(SubtypeName(prefabSubtypes[ordinal]), name,
                            StringComparison.Ordinal) &&
                        FiniteSigned(Number(prefabSubtypes[ordinal],
                            "volumeAddedToParent", double.NaN))
                            ? Number(prefabSubtypes[ordinal], "volumeAddedToParent")
                            : live / (ScaleMath.PositiveFinite(currentStretchVolume) ?
                            currentStretchVolume : 1d);
                    }

                    if (FiniteSigned(native))
                    {
                        if (saved != null)
                        {
                            saved[key] = native;
                        }

                        parentVolumes.Add(new ParentVolumeBinding
                        {
                            Child = module,
                            Subtype = subtype,
                            ValueMember = field,
                            ParentId = parentId,
                            Key = key,
                            Native = native
                        });
                    }
                    ++ordinal;
                }
            }
        }


        private static double CurrentVolume(VolumeBinding binding)
        {
            try
            {
                object value = ExponentBinding.Read(binding.BaseVolumeMember, binding.Module);
                return Convert.ToDouble(value, CultureInfo.InvariantCulture);
            }
            catch { return double.NaN; }
        }

        // The index is the ordinal among B9 switchers (not among all modules).
        // This remains stable across subtype switches and craft reloads.
        internal static string VolumeKey(int index, string moduleId)
        {
            moduleId = moduleId ?? "";
            return index.ToString(CultureInfo.InvariantCulture) + ":" +
                moduleId.Length.ToString(CultureInfo.InvariantCulture) + ":" + moduleId;
        }

        private B9PartSwitchSupport(Part part, IDictionary<string, double> saved,
            IDictionary<string, double> savedParentVolumes, double currentStretchVolume)
        {
            if (part == null || part.Modules == null)
            {
                return;
            }

            foreach (var module in part.Modules)
            {
                if (IsB9(module))
                {
                    switchers.Add(module);
                }
            }

            List<PartModule> prefabSwitchers = new List<PartModule>();
            var prefab = part.partInfo?.partPrefab;
            if (prefab != null && prefab.Modules != null)
            {
                foreach (var module in prefab.Modules)
                {
                    if (IsB9(module))
                    {
                        prefabSwitchers.Add(module);
                    }
                }
            }

            CaptureParentVolumes(part, savedParentVolumes, currentStretchVolume,
                prefabSwitchers);
            for (int i = 0; i < switchers.Count; ++i)
            {
                var module = switchers[i];
                var member = ExponentBinding.FindMember(module.GetType(), "baseVolume");
                if (member == null)
                {
                    continue;
                }

                var update = module.GetType().GetMethod("UpdateVolume",
                    BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                string key = VolumeKey(i, Value(module, "moduleID"));
                double native;
                double live;
                try
                {
                    live = Convert.ToDouble(ExponentBinding.Read(member, module),
                    CultureInfo.InvariantCulture);
                }
                catch { continue; }
                if (!FiniteNonNegative(live))
                {
                    continue;
                }

                if (saved != null && saved.TryGetValue(key, out native) &&
                    FiniteNonNegative(native))
                {
                    // Saved native volume wins over a changed prefab / scaled live field.
                }
                else if (i < prefabSwitchers.Count &&
                    FiniteNonNegative(Number(prefabSwitchers[i], "baseVolume", double.NaN)))
                {
                    native = Number(prefabSwitchers[i], "baseVolume");
                }
                else
                {
                    // Legacy craft without snapshots or an available prefab.
                    native = live / (ScaleMath.PositiveFinite(currentStretchVolume) ?
                        currentStretchVolume : 1d);
                }
                if (!FiniteNonNegative(native))
                {
                    continue;
                }

                if (saved != null)
                {
                    saved[key] = native;
                }

                volumes.Add(new VolumeBinding
                {
                    Module = module,
                    BaseVolumeMember = member,
                    UpdateVolumeMethod = update,
                    IsManagedResourceMethod = module.GetType().GetMethod("IsManagedResource",
                        BindingFlags.Public | BindingFlags.Instance,
                        null, new[] { typeof(string) }, null),
                    ManagesResourcesMember = ExponentBinding.FindMember(module.GetType(), "ManagesResources"),
                    Key = key,
                    Native = native
                });
            }
        }

        internal static B9PartSwitchSupport Create(Part part,
            IDictionary<string, double> savedVolumes,
            IDictionary<string, double> savedParentVolumes, double currentStretchVolume)
        {
            B9PartSwitchSupport result = new B9PartSwitchSupport(part, savedVolumes,
                savedParentVolumes, currentStretchVolume);
            return result.switchers.Count != 0 ? result : null;
        }

        // B9's SUBTYPE/NODE modifiers change stack-node geometry, but they do
        // not toggle nodes: SUBTYPE's separate `node = id` field does that.
        // For any node controlled by a NODE modifier on ANY subtype, resolve
        // every subtype from its immutable, post-ModuleManager PART config.
        // This prevents a previous subtype's stretched/morphed node from
        // becoming the next subtype's native baseline.
        //
        // B9 2.16 supports position, positionOffset, size and exact/glob/regex
        // selectors. This deliberately does not take ownership of visibility.
        internal bool TryGetConfiguredStackNode(Part part, string id,
            out UnityEngine.Vector3 nativePosition, out int nativeSize)
        {
            nativePosition = UnityEngine.Vector3.zero;
            nativeSize = 0;
            if (part == null || part.partInfo == null ||
                part.partInfo.partConfig == null || string.IsNullOrEmpty(id))
            {
                return false;
            }

            var prefab = part.partInfo.partPrefab;
            if (prefab == null)
            {
                return false;
            }

            AttachNode prefabNode = null;
            foreach (var candidate in prefab.attachNodes)
            {
                if (candidate != null && string.Equals(candidate.id, id, StringComparison.Ordinal))
                {
                    prefabNode = candidate;
                    break;
                }
            }

            if (prefabNode == null)
            {
                return false;
            }

            var defaultPosition = prefabNode.position;
            int defaultSize = prefabNode.size;

            var partConfig = part.partInfo.partConfig;
            // KSP's PART rescaleFactor may already have transformed the prefab
            // attach-node coordinates; convert the raw NODE config by the same
            // factor. Prefer a corresponding nonzero config-to-prefab vector.
            float configToPrefab = 1f;
            UnityEngine.Vector3 configDefault;
            if (TryReadNodeVector(partConfig.GetValue("node_stack_" + id), out configDefault) &&
                configDefault.sqrMagnitude > 1e-10f && defaultPosition.sqrMagnitude > 1e-10f)
            {
                configToPrefab = defaultPosition.magnitude / configDefault.magnitude;
            }

            bool owned = false;
            int index = 0;
            foreach (var switchConfig in partConfig.GetNodes("MODULE"))
            {
                if (!string.Equals(switchConfig.GetValue("name"), "ModuleB9PartSwitch",
                    StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (index >= switchers.Count)
                {
                    break;
                }

                var module = switchers[index++];
                string selectedSubtype = SelectedSubtype(module);
                bool controlsThisNode = false;
                ConfigNode activeModifier = null;
                foreach (var subtype in switchConfig.GetNodes("SUBTYPE"))
                {
                    bool active = string.Equals(subtype.GetValue("name"), selectedSubtype,
                        StringComparison.Ordinal);
                    foreach (var modifier in subtype.GetNodes("NODE"))
                    {
                        string selector = modifier.GetValue("name");
                        if (!NodeNameMatches(selector, id) ||
                            (!modifier.HasValue("position") &&
                             !modifier.HasValue("positionOffset") &&
                             !modifier.HasValue("size")))
                        {
                            continue;
                        }

                        controlsThisNode = true;
                        if (active)
                        {
                            // Ambiguous matching modifiers cannot be safely
                            // reconstructed as an immutable native baseline.
                            if (activeModifier != null)
                            {
                                return false;
                            }

                            activeModifier = modifier;
                        }
                    }
                }
                if (!controlsThisNode)
                {
                    continue;
                }
                // B9 can be installed with multiple independent switchers.
                // Two switchers defining the same node are ambiguous here:
                // let B9 supply the runtime position in that case.
                if (owned)
                {
                    return false;
                }

                owned = true;
                nativePosition = defaultPosition;
                nativeSize = defaultSize;
                if (activeModifier == null)
                {
                    continue;  // Original PART defaults.
                }

                UnityEngine.Vector3 vector;
                if (activeModifier.HasValue("position"))
                {
                    if (!TryReadNodeVector(activeModifier.GetValue("position"), out vector))
                    {
                        return false;
                    }

                    nativePosition = vector * configToPrefab;
                }
                if (activeModifier.HasValue("positionOffset"))
                {
                    if (!TryReadNodeVector(activeModifier.GetValue("positionOffset"), out vector))
                    {
                        return false;
                    }

                    nativePosition += vector * configToPrefab;
                }
                if (activeModifier.HasValue("size"))
                {
                    int configuredSize;
                    if (!int.TryParse(activeModifier.GetValue("size"), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out configuredSize) || configuredSize < 0)
                    {
                        return false;
                    }

                    nativeSize = configuredSize;
                }
            }
            return owned;
        }

        // Retain the previously exposed position-only entry point for existing
        // integrations; production now also reads the configured size.
        internal bool TryGetConfiguredStackNodePosition(Part part, string id,
            out UnityEngine.Vector3 nativePosition)
        {
            int size;
            return TryGetConfiguredStackNode(part, id, out nativePosition, out size);
        }

        // B9 node names may be literal, globs (* and ?) or /regex/. The
        // escaped leading slash (\/...) denotes a literal slash in B9.
        internal static bool NodeNameMatches(string selector, string nodeId)
        {
            if (string.IsNullOrWhiteSpace(selector) || string.IsNullOrEmpty(nodeId))
            {
                return false;
            }

            selector = selector.Trim();
            if (selector.StartsWith(@"\/", StringComparison.Ordinal) &&
                selector.EndsWith("/", StringComparison.Ordinal))
            {
                selector = selector.Substring(1);
            }

            try
            {
                if (selector.Length > 1 && selector[0] == '/' &&
                    selector[selector.Length - 1] == '/')
                {
                    return Regex.IsMatch(nodeId, selector.Substring(1, selector.Length - 2),
                        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
                }

                if (selector.IndexOf('*') >= 0 || selector.IndexOf('?') >= 0)
                {
                    StringBuilder pattern = new StringBuilder("^");
                    foreach (char c in selector)
                    {
                        pattern.Append(c == '*' ? ".*" : c == '?' ? "." : Regex.Escape(c.ToString()));
                    }

                    pattern.Append('$');
                    return Regex.IsMatch(nodeId, pattern.ToString(),
                        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
                }
                return string.Equals(selector, nodeId, StringComparison.Ordinal);
            }
            catch (ArgumentException) { return false; }
            catch (RegexMatchTimeoutException) { return false; }
        }

        internal static bool TryReadNodeVector(string source, out UnityEngine.Vector3 result)
        {
            result = UnityEngine.Vector3.zero;
            if (string.IsNullOrEmpty(source))
            {
                return false;
            }

            string[] fields = source.Split(',');
            if (fields.Length < 3)
            {
                return false;
            }

            float x, y, z;
            if (!float.TryParse(fields[0].Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out x) ||
                !float.TryParse(fields[1].Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out y) ||
                !float.TryParse(fields[2].Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out z) ||
                float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z) ||
                float.IsInfinity(x) || float.IsInfinity(y) || float.IsInfinity(z))
            {
                return false;
            }

            result = new UnityEngine.Vector3(x, y, z);
            return true;
        }

        internal string Signature
        {
            get
            {
                List<string> entries = new List<string>(switchers.Count);
                for (int i = 0; i < switchers.Count; ++i)
                {
                    var module = switchers[i];
                    string id = Value(module, "moduleID");
                    string subtype = SelectedSubtype(module);
                    entries.Add(i.ToString(CultureInfo.InvariantCulture) + ":" +
                        (id ?? "").Length + ":" + id + ":" +
                        (subtype ?? "").Length + ":" + subtype);
                }
                return string.Join("|", entries.ToArray());
            }
        }

        internal string SelectedSubtypes
        {
            get
            {
                List<string> names = new List<string>();
                foreach (var module in switchers)
                {
                    string id = Value(module, "moduleID");
                    names.Add((string.IsNullOrEmpty(id) ? "B9" : id) + ": " +
                        SelectedSubtype(module));
                }
                return string.Join(", ", names.ToArray());
            }
        }

        // B9's serialized NodeData field is a property named
        // CurrentSubtypeName, not a member named currentSubtype. The latter
        // is only a config-node alias. Use the property for change detection.
        internal static string SelectedSubtype(PartModule module)
        {
            string subtype = Value(module, "CurrentSubtypeName");
            if (string.IsNullOrEmpty(subtype))
            {
                subtype = Value(module, "currentSubtype");
            }

            if (string.IsNullOrEmpty(subtype))
            {
                subtype = Value(module, "currentSubtypeIndex");
            }

            return subtype;
        }

        private static string Value(PartModule module, string key)
        {
            try
            {
                var member = ExponentBinding.FindMember(module.GetType(), key);
                if (member == null)
                {
                    return "";
                }

                object value = ExponentBinding.Read(member, module);
                return value == null ? "" : Convert.ToString(value, CultureInfo.InvariantCulture);
            }
            catch { return ""; }
        }

        internal static string ResourceKey(string signature, string name)
        {
            return (signature ?? "") + "\u001f" + (name ?? "");
        }

        internal static bool SplitResourceKey(string key, out string signature, out string name)
        {
            signature = name = null;
            if (string.IsNullOrEmpty(key))
            {
                return false;
            }

            int index = key.LastIndexOf('\u001f');
            if (index < 0)
            {
                return false;
            }

            signature = key.Substring(0, index);
            name = key.Substring(index + 1);
            return !string.IsNullOrEmpty(signature) && !string.IsNullOrEmpty(name);
        }

        // A B9 parent tank can have baseVolume=0 and still have tank volume
        // contributed by a child switcher's volumeAddedToParent. It is B9-
        // managed in that case and must not be scaled a second time.
        private bool HasChildVolume(PartModule parent)
        {
            string id = Value(parent, "moduleID");
            if (string.IsNullOrEmpty(id))
            {
                return false;
            }

            foreach (var child in parentVolumes)
            {
                if (string.Equals(child.ParentId, id, StringComparison.Ordinal) &&
                    Math.Abs(child.Native) > 1e-9d)
                {
                    return true;
                }
            }

            return false;
        }

        // Only skip PartSculptor's separate PartResource scaling if B9 can
        // actually update resources from a managed positive baseVolume or
        // a subtype contribution from a child switcher.
        internal bool OwnsScaledResource(string resourceName)
        {
            foreach (var binding in volumes)
            {
                if ((binding.Native <= 0d && !HasChildVolume(binding.Module)) ||
                    binding.UpdateVolumeMethod == null ||
                    binding.IsManagedResourceMethod == null ||
                    binding.ManagesResourcesMember == null)
                {
                    continue;
                }

                try
                {
                    object enabled = ExponentBinding.Read(binding.ManagesResourcesMember,
                        binding.Module);
                    if (!(enabled is bool) || !(bool)enabled)
                    {
                        continue;
                    }

                    object managed = binding.IsManagedResourceMethod.Invoke(binding.Module,
                        new object[] { resourceName });
                    if (managed is bool && (bool)managed)
                    {
                        return true;
                    }
                }
                catch (Exception e)
                {
                    Log.Warning("B9 resource ownership check failed: " +
                        e.Message);
                }
            }
            return false;
        }

        // Invoked before PartSculptor's normal resource pass. On a B9 tank,
        // UpdateVolume changes capacities and fills tanks in the editor, so
        // preserve current fill fractions across an ordinary resize. Never
        // invoke UpdateVolume in flight: B9 zeros resources in that path.
        internal void ApplyBaseVolumes(Part part, double stretchVolume, bool editor)
        {
            if (!ScaleMath.PositiveFinite(stretchVolume))
            {
                return;
            }

            HashSet<PartModule> refresh = new HashSet<PartModule>();
            HashSet<PartModule> changedParents = new HashSet<PartModule>();

            // Update ALL child subtypes from native signed values, not merely
            // the currently selected subtype. B9 reads the active child's
            // volumeAddedToParent when the parent calculates its tank volume.
            // Scale negative contributions as well as positive ones.
            foreach (var child in parentVolumes)
            {
                double next = ScaleParentVolume(child.Native, stretchVolume);
                if (!FiniteSigned(next))
                {
                    continue;
                }

                double previous;
                try
                {
                    previous = Convert.ToDouble(ExponentBinding.Read(
                    child.ValueMember, child.Subtype), CultureInfo.InvariantCulture);
                }
                catch { continue; }
                if (Math.Abs(next - previous) <=
                    Math.Max(1e-5d, Math.Abs(next) * 1e-6d))
                {
                    continue;
                }

                if (!ExponentBinding.Write(child.ValueMember, child.Subtype, (float)next))
                {
                    continue;
                }

                ScaleDebug.Change(part, "B9", child.Key + ".volumeAddedToParent",
                    previous, next, "native=" + ScaleDebug.Format(child.Native) +
                    "; stretch/morph volume=" + ScaleDebug.Format(stretchVolume));
                foreach (var candidate in switchers)
                {
                    if (string.Equals(Value(candidate, "moduleID"), child.ParentId,
                        StringComparison.Ordinal))
                    {
                        changedParents.Add(candidate);
                        break;
                    }
                }
            }

            foreach (var binding in volumes)
            {
                double next = ScaleMath.B9BaseVolume(binding.Native, stretchVolume);
                if (!FiniteNonNegative(next) || next > float.MaxValue)
                {
                    continue;
                }

                double previous = CurrentVolume(binding);
                if (!FiniteNonNegative(previous) ||
                    Math.Abs(next - previous) <= Math.Max(1e-5d, next * 1e-6d))
                {
                    continue;
                }

                if (!ExponentBinding.Write(binding.BaseVolumeMember, binding.Module,
                        (float)next))
                {
                    continue;
                }

                ScaleDebug.Change(part, "B9", binding.Key + ".baseVolume", previous,
                    next, "native=" + ScaleDebug.Format(binding.Native) +
                    "; stretch volume=" + ScaleDebug.Format(stretchVolume));
                refresh.Add(binding.Module);
            }

            // In B9 2.20, `VolumeFromChildren` is cached on the parent and is
            // normally recomputed by its private UpdateVolumeFromChildren().
            // Refresh only that cache here, INCLUDING IN FLIGHT. Never call
            // B9.UpdateVolume in flight: it can reset fuel amounts to zero.
            foreach (var parent in changedParents)
            {
                try
                {
                    var recompute = parent.GetType().GetMethod(
                        "UpdateVolumeFromChildren", BindingFlags.NonPublic |
                        BindingFlags.Instance, null, Type.EmptyTypes, null);
                    recompute?.Invoke(parent, null);
                }
                catch (Exception e)
                {
                    Log.Warning("B9 parent volume cache refresh failed: " +
                        e.Message);
                }
                refresh.Add(parent);
            }

            if (!editor || refresh.Count == 0)
            {
                return;
            }
            // A parent can have baseVolume AND child contributions change in
            // one morph gesture: refresh each B9 switcher only once. Preserve
            // editor tank fill fractions across B9.UpdateVolume calls.
            Dictionary<string, double> fillFractions = new Dictionary<string, double>(StringComparer.Ordinal);
            if (part != null && part.Resources != null)
            {
                foreach (var resource in part.Resources)
                {
                    if (resource != null && resource.maxAmount > 0d &&
                        OwnsScaledResource(resource.resourceName))
                    {
                        fillFractions[resource.resourceName] = Math.Max(0d,
                            Math.Min(1d, resource.amount / resource.maxAmount));
                    }
                }
            }

            foreach (var binding in volumes)
            {
                if (!refresh.Remove(binding.Module) || binding.UpdateVolumeMethod == null)
                {
                    continue;
                }

                try
                {
                    binding.UpdateVolumeMethod.Invoke(binding.Module, null);
                }
                catch (Exception e)
                {
                    Log.Warning("B9 UpdateVolume failed on " +
                        binding.Key + ": " + e.Message);
                }
            }
            if (part == null || part.Resources == null)
            {
                return;
            }

            foreach (var resource in part.Resources)
            {
                double fraction;
                if (resource != null && fillFractions.TryGetValue(resource.resourceName,
                    out fraction))
                {
                    resource.amount = Math.Min(resource.maxAmount,
                        resource.maxAmount * fraction);
                }
            }
        }

        // OnStart/Start and subtype initialization in B9 can recreate its
        // PartResources after PartSculptor has already applied the stretched
        // baseVolume.  Its flight UpdateVolume() must NOT be called here:
        // ResourceModifier.UpdateVolumeFlight() sets fill amounts to zero.
        // Instead read the currently selected tank's authoritative total
        // volume and per-resource unitsPerVolume, and repair only maxAmount.
        // This is also safe after a resource subtype switch: do not resurrect
        // resources that the active subtype does not contain.
        internal bool ReconcileManagedCapacities(Part part)
        {
            if (part == null || part.Resources == null)
            {
                return false;
            }

            bool changed = false;
            foreach (var binding in volumes)
            {
                if ((binding.Native <= 0d && !HasChildVolume(binding.Module)) ||
                    binding.IsManagedResourceMethod == null ||
                    binding.ManagesResourcesMember == null)
                {
                    continue;
                }

                try
                {
                    object manages = ExponentBinding.Read(binding.ManagesResourcesMember,
                        binding.Module);
                    if (!(manages is bool) || !(bool)manages)
                    {
                        continue;
                    }

                    var moduleType = binding.Module.GetType();
                    var subtypeMember = ExponentBinding.FindMember(moduleType,
                        "CurrentSubtype");
                    var tankMember = ExponentBinding.FindMember(moduleType,
                        "CurrentTankType");
                    if (subtypeMember == null || tankMember == null)
                    {
                        continue;
                    }

                    object subtype = ExponentBinding.Read(subtypeMember, binding.Module);
                    IEnumerable tankResources = ExponentBinding.Read(tankMember,
                        binding.Module) as IEnumerable;
                    if (subtype == null || tankResources == null)
                    {
                        continue;
                    }

                    // B9's GetTotalVolume accounts for subtype volumeMultiplier,
                    // volumeAdded, child volume and TweakScale's own VolumeScale.
                    // Multiplying just baseVolume would be wrong for those tanks.
                    var volumeMethod = moduleType.GetMethod("GetTotalVolume",
                        BindingFlags.Public | BindingFlags.Instance, null,
                        new[] { subtype.GetType() }, null);
                    if (volumeMethod == null)
                    {
                        continue;
                    }

                    double volume = Convert.ToDouble(volumeMethod.Invoke(binding.Module,
                        new[] { subtype }), CultureInfo.InvariantCulture);
                    if (!FiniteNonNegative(volume))
                    {
                        continue;
                    }

                    foreach (object tankResource in tankResources)
                    {
                        if (tankResource == null)
                        {
                            continue;
                        }

                        var resourceNameMember = ExponentBinding.FindMember(
                            tankResource.GetType(), "ResourceName");
                        if (resourceNameMember == null)
                        {
                            continue;
                        }

                        string name = Convert.ToString(ExponentBinding.Read(
                            resourceNameMember, tankResource), CultureInfo.InvariantCulture);
                        if (string.IsNullOrEmpty(name))
                        {
                            continue;
                        }

                        double unitsPerVolume = Number(tankResource, "unitsPerVolume",
                            double.NaN);
                        double expected = ScaleMath.B9ManagedCapacity(volume,
                            unitsPerVolume);
                        if (!FiniteNonNegative(expected))
                        {
                            continue;
                        }

                        // B9 owns this resource. Do not add absent resources or
                        // interfere with resources managed by another switcher.
                        object managed = binding.IsManagedResourceMethod.Invoke(
                            binding.Module, new object[] { name });
                        if (!(managed is bool) || !(bool)managed)
                        {
                            continue;
                        }

                        foreach (var resource in part.Resources)
                        {
                            if (resource == null || !string.Equals(resource.resourceName,
                                name, StringComparison.Ordinal))
                            {
                                continue;
                            }

                            if (Math.Abs(resource.maxAmount - expected) <=
                                Math.Max(1e-5d, expected * 1e-6d))
                            {
                                break;
                            }

                            double oldMaximum = resource.maxAmount;
                            resource.maxAmount = expected;
                            // Preserve the current amount: never refill a tank
                            // or zero the contents in flight. Clamp only if a
                            // capacity reduction would otherwise overfill it.
                            if (resource.amount > expected)
                            {
                                resource.amount = expected;
                            }

                            ScaleDebug.Change(part, "B9 resource",
                                name + ".maxAmount", oldMaximum, expected,
                                "active subtype capacity; no refill");
                            changed = true;
                            break;
                        }
                    }
                }
                catch (Exception e)
                {
                    Log.Warning("B9 capacity reconciliation failed on " +
                        binding.Key + ": " + e.Message);
                }
            }
            return changed;
        }

        // Native contributions from the currently selected child subtypes.
        // B9 exposes a *scaled* VolumeFromChildren cache, so it must never be
        // used for BOTH sides of the native-to-current mass/cost ratio.
        private double NativeVolumeFromChildren(PartModule parent)
        {
            string id = Value(parent, "moduleID");
            if (string.IsNullOrEmpty(id))
            {
                return 0d;
            }

            double total = 0d;
            foreach (var child in parentVolumes)
            {
                if (!string.Equals(child.ParentId, id, StringComparison.Ordinal))
                {
                    continue;
                }

                var subtypeMember = ExponentBinding.FindMember(
                    child.Child.GetType(), "CurrentSubtype");
                object selected = null;
                try
                {
                    if (subtypeMember != null)
                    {
                        selected = ExponentBinding.Read(subtypeMember, child.Child);
                    }
                }
                catch { }
                if (object.ReferenceEquals(selected, child.Subtype))
                {
                    total += child.Native;
                }
            }
            return total;
        }

        // B9 already scales its volume-derived mass/cost after baseVolume is
        // written. Correct only the difference between that live contribution
        // and a prefab-anchored exponent target (including child subtype
        // volumeAddedToParent contributions). Never multiply its live total twice.
        private double ExtraForBinding(VolumeBinding binding, double liveModifier,
            double exponentFactor, bool cost)
        {
            if (binding.Native <= 0d && !HasChildVolume(binding.Module))
            {
                return liveModifier * (exponentFactor - 1d);
            }

            object subtype = null;
            try
            {
                var member = ExponentBinding.FindMember(binding.Module.GetType(),
                    "CurrentSubtype");
                subtype = member == null ? null : ExponentBinding.Read(member, binding.Module);
            }
            catch { /* No additional subtype information. */ }
            if (subtype == null)
            {
                return liveModifier * (exponentFactor - 1d);
            }

            double multiplier = Number(subtype, "volumeMultiplier", 1d);
            double added = Number(subtype, "volumeAdded");
            double liveChildren = Number(binding.Module, "VolumeFromChildren");
            double nativeChildren = NativeVolumeFromChildren(binding.Module);
            double volumeScale = Number(binding.Module, "VolumeScale", 1d);
            double fixedModifier = Number(subtype, cost ? "addedCost" : "addedMass") * volumeScale;
            double liveBase = CurrentVolume(binding);
            double currentTotal = liveBase * multiplier + added + liveChildren;
            double nativeTotal = binding.Native * multiplier + added + nativeChildren;
            return !ScaleMath.PositiveFinite(currentTotal) ||
                !FiniteNonNegative(nativeTotal)
                ? liveModifier * (exponentFactor - 1d)
                : ScaleMath.B9ModifierExtra(liveModifier, fixedModifier,
                nativeTotal / currentTotal, exponentFactor);
        }

        internal double ExtraMass(float nativeMass, ModifierStagingSituation situation,
            double exponentFactor)
        {
            if (queryingMass)
            {
                return 0d;
            }

            queryingMass = true;
            try
            {
                double total = 0d;
                foreach (var module in switchers)
                {
                    if (!module.isEnabled)
                    {
                        continue;
                    }

                    IPartMassModifier modifier = module as IPartMassModifier;
                    if (modifier == null)
                    {
                        continue;
                    }

                    try
                    {
                        double live = modifier.GetModuleMass(nativeMass, situation);
                        var binding = volumes.Find(v => v.Module == module);
                        total += binding == null ? live * (exponentFactor - 1d) :
                            ExtraForBinding(binding, live, exponentFactor, false);
                    }
                    catch (Exception e)
                    {
                        Log.Warning("B9 mass delta failed: " + e.Message);
                    }
                }
                return total;
            }
            finally { queryingMass = false; }
        }

        internal double ExtraCost(float nativeCost, ModifierStagingSituation situation,
            double exponentFactor)
        {
            if (queryingCost)
            {
                return 0d;
            }

            queryingCost = true;
            try
            {
                double total = 0d;
                foreach (var module in switchers)
                {
                    if (!module.isEnabled)
                    {
                        continue;
                    }

                    IPartCostModifier modifier = module as IPartCostModifier;
                    if (modifier == null)
                    {
                        continue;
                    }

                    try
                    {
                        double live = modifier.GetModuleCost(nativeCost, situation);
                        var binding = volumes.Find(v => v.Module == module);
                        total += binding == null ? live * (exponentFactor - 1d) :
                            ExtraForBinding(binding, live, exponentFactor, true);
                    }
                    catch (Exception e)
                    {
                        Log.Warning("B9 cost delta failed: " + e.Message);
                    }
                }
                return total;
            }
            finally { queryingCost = false; }
        }

        internal float GetMassModifier(float nativeMass, ModifierStagingSituation situation)
        {
            if (queryingMass)
            {
                return 0f;
            }

            queryingMass = true;
            try
            {
                float total = 0f;
                foreach (var module in switchers)
                {
                    if (!module.isEnabled)
                    {
                        continue;
                    }

                    IPartMassModifier modifier = module as IPartMassModifier;
                    if (modifier == null)
                    {
                        continue;
                    }

                    try
                    {
                        total += modifier.GetModuleMass(nativeMass, situation);
                    }
                    catch (Exception e)
                    {
                        Log.Warning("B9 mass modifier failed: " + e.Message);
                    }
                }
                return total;
            }
            finally { queryingMass = false; }
        }

        internal float GetCostModifier(float nativeCost, ModifierStagingSituation situation)
        {
            if (queryingCost)
            {
                return 0f;
            }

            queryingCost = true;
            try
            {
                float total = 0f;
                foreach (var module in switchers)
                {
                    if (!module.isEnabled)
                    {
                        continue;
                    }

                    IPartCostModifier modifier = module as IPartCostModifier;
                    if (modifier == null)
                    {
                        continue;
                    }

                    try
                    {
                        total += modifier.GetModuleCost(nativeCost, situation);
                    }
                    catch (Exception e)
                    {
                        Log.Warning("B9 cost modifier failed: " + e.Message);
                    }
                }
                return total;
            }
            finally { queryingCost = false; }
        }

        internal void CollectVolumeValues(List<ScaledValue> values)
        {
            foreach (var binding in volumes)
            {
                values.Add(new ScaledValue("B9PartSwitch", binding.Key + " baseVolume",
                    binding.Native, CurrentVolume(binding), "B9 tank volume units"));
            }

            foreach (var binding in parentVolumes)
            {
                double current;
                try
                {
                    current = Convert.ToDouble(ExponentBinding.Read(
                    binding.ValueMember, binding.Subtype), CultureInfo.InvariantCulture);
                }
                catch { continue; }
                values.Add(new ScaledValue("B9PartSwitch",
                    binding.Key + " volumeAddedToParent", binding.Native, current,
                    "B9 child subtype contribution to parent tank (signed)"));
            }
        }
    }
}
