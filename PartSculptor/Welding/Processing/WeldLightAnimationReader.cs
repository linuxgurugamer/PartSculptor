using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PartSculptor
{
    // A build-local cache of authored clips, not cached live Unity objects.
    // ModuleLight is deliberately never passed to AnimationClip.SampleAnimation.
    internal sealed class WeldLightAnimationReader
    {
        internal sealed class Binding
        {
            internal Transform Target;
            internal MuAnimationReader.Curve Curve;
        }

        private readonly Dictionary<string, List<MuAnimationReader.Clip>> Models =
            new Dictionary<string, List<MuAnimationReader.Clip>>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> Failures =
            new Dictionary<string, string>(StringComparer.Ordinal);

        internal bool TryPrepare(WeldSource Source, List<WeldAnimationBinding> Bindings, string RegisteredName, out string Reason)
        {
            Reason = "No usable live light animation.";
            if (Bindings.Count == 0) return false;

            try
            {
                var clips = new List<MuAnimationReader.Clip>();
                var issues = new List<string>();
                foreach (string path in ModelPaths(Source))
                {
                    if (!Models.TryGetValue(path, out var model) && !Failures.ContainsKey(path))
                    {
                        try { Models.Add(path, model = MuAnimationReader.Read(path)); }
                        catch (Exception ex) when (ex is IOException || ex is InvalidDataException ||
                            ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                        {
                            Failures.Add(path, ex.Message);
                        }
                    }

                    if (model != null) clips.AddRange(model);
                    else if (Failures.TryGetValue(path, out var failure)) issues.Add(Path.GetFileName(path) + ": " + failure);
                }

                // Commit only after every registered component has exactly one
                // matching authored clip. Do not export an incomplete group.
                var prepared = new List<List<Binding>>();
                foreach (var binding in Bindings)
                {
                    var matches = new List<List<Binding>>();
                    foreach (var clip in clips.Where(c => c.Name == binding.Clip.name || c.Name == RegisteredName))
                    {
                        if (TryMatch(binding, clip, out var mapped, out var why))
                            matches.Add(mapped);
                        else
                            issues.Add(clip.Name + ": " + why);
                    }
                    if (matches.Count != 1)
                    {
                        Reason = matches.Count > 1 ? "Ambiguous authored light clip '" + binding.Clip.name + "'." :
                            "No matching authored light clip '" + binding.Clip.name + "'.";
                        if (issues.Count != 0) Reason += " " + string.Join("; ", issues.Distinct().ToArray());
                        return false;
                    }
                    prepared.Add(matches[0]);
                }
                var targets = new HashSet<Tuple<Transform, string>>();
                foreach (var item in prepared.SelectMany(p => p))
                {
                    if (!targets.Add(Tuple.Create(item.Target, BindingKey(item.Curve))))
                    {
                        Reason = "Overlapping authored light animation targets.";
                        return false;
                    }
                }
                for (int i = 0; i < Bindings.Count; i++)
                    Bindings[i].AuthoredLightCurves = prepared[i];
                Reason = null;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException ||
                ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException ||
                ex is InvalidOperationException)
            {
                Reason = ex.Message;
                return false;
            }
        }

        private static IEnumerable<string> ModelPaths(WeldSource Source)
        {
            // The patched config is authoritative for the loaded model (ReStock
            // and ModuleManager included), even with original module configs.
            var config = Source.Part.partInfo.partConfig;
            string gameData = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"))
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var modelNodes = config.GetNodes("MODEL");
            var paths = new HashSet<string>(StringComparer.Ordinal);
            if (modelNodes.Length != 0)
            {
                foreach (var node in modelNodes)
                {
                    string url = node.GetValue("model");
                    if (string.IsNullOrWhiteSpace(url)) continue;
                    string file = url.EndsWith(".mu", StringComparison.OrdinalIgnoreCase) ? url : url + ".mu";
                    AddPath(paths, gameData, file);
                }
            }
            else
            {
                string original = Source.Part.GetPartGameDataFilePath();
                string directory = Path.GetDirectoryName(original) ?? "";
                string mesh = config.GetValue("mesh");
                if (!string.IsNullOrWhiteSpace(mesh) && Path.GetExtension(mesh).Equals(".mu", StringComparison.OrdinalIgnoreCase))
                    AddPath(paths, gameData, Path.Combine(directory, mesh));
                else if (string.IsNullOrWhiteSpace(mesh))
                    AddPath(paths, gameData, Path.Combine(directory, "model.mu"));
            }
            return paths;
        }

        private static void AddPath(HashSet<string> Paths, string GameData, string Relative)
        {
            string path = Path.GetFullPath(Path.Combine(GameData, Relative.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(GameData, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("MU model path is outside GameData.");
            Paths.Add(path);
        }

        private static bool TryMatch(WeldAnimationBinding AnimationBinding, MuAnimationReader.Clip Clip,
            out List<Binding> Mapped, out string Reason)
        {
            Mapped = new List<Binding>();
            Reason = "Animation root does not match loaded model.";
            var source = AnimationBinding.Source;
            var root = AnimationBinding.Animation.transform;
            // The MU's outer object can be renamed by KSP; match its nested
            // animation root using exact hierarchy segments, not just leaf names.
            if (Clip.RootPath.Length != 0)
            {
                var current = root;
                foreach (string segment in Clip.RootPath.Split('/').Reverse())
                {
                    if (current == null || current == source.Model || current.name != segment) return false;
                    current = current.parent;
                }
                if (current == null || (current != source.Model && !current.IsChildOf(source.Model))) return false;
            }

            float duration = 0f;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var curve in Clip.Curves)
            {
                string description = "Curve '" + (curve.Path.Length == 0 ? "(animation root)" : curve.Path) +
                    ":" + curve.Property + "' (binding type " + curve.Type + ")";
                Reason = description + " has invalid or missing keys.";
                if (curve.Times.Length == 0) return false;
                for (int i = 0; i < curve.Times.Length; i++)
                {
                    if (!Finite(curve.Times[i]) || curve.Times[i] < 0 ||
                        (i != 0 && curve.Times[i] <= curve.Times[i - 1]) ||
                        !Finite(curve.Values[i]) || float.IsNaN(curve.InTangents[i]) || float.IsNaN(curve.OutTangents[i]))
                        return false;
                }
                duration = Math.Max(duration, curve.Times[curve.Times.Length - 1]);
                Transform target = root;
                Reason = description + " has a missing or ambiguous transform path.";
                if (curve.Path.Length != 0)
                {
                    foreach (string segment in curve.Path.Split('/'))
                    {
                        if (string.IsNullOrEmpty(segment)) return false;
                        var children = new List<Transform>();
                        foreach (Transform child in target)
                            if (child.name == segment) children.Add(child);
                        if (children.Count != 1) return false;
                        target = children[0];
                    }
                }
                if (target == null || (target != source.Model && !target.IsChildOf(source.Model)) ||
                    target.GetComponentInParent<Part>() != source.Part)
                    return false;

                // Known inactive variants are absent from the exported model.
                if (!target.gameObject.activeInHierarchy) continue;
                if (!SupportedTarget(target, curve, out var targetReason))
                {
                    Reason = description + " at '" + target.name + "': " + targetReason;
                    return false;
                }
                if (!seen.Add(curve.Path + "\n" + BindingKey(curve)))
                {
                    Reason = description + " is duplicated.";
                    return false;
                }
                Mapped.Add(new Binding { Target = target, Curve = curve });
            }
            Reason = "Authored clip length does not match the live clip.";
            if (Math.Abs(duration - AnimationBinding.Clip.length) > 0.02f) return false;
            Reason = "No active supported light, material or transform curves.";
            return Mapped.Count != 0;
        }

        private static string BindingKey(MuAnimationReader.Curve Curve) =>
            Curve.Type + "\n" + (Curve.Type == 1 ? MuAnimationReader.MaterialBindingProperty(Curve.Property) : Curve.Property);

        private static bool Finite(float Value) => !float.IsNaN(Value) && !float.IsInfinity(Value);

        private static bool SupportedTarget(Transform Target, MuAnimationReader.Curve Curve, out string Reason)
        {
            Reason = "Unsupported property or binding type.";
            string property = Curve.Property;
            switch (Curve.Type)
            {
                case 0:
                    // Preserve local transform bindings only; object activation
                    // and unsupported component bindings cannot be round-tripped.
                    return new[] { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z",
                        "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w",
                        "m_LocalScale.x", "m_LocalScale.y", "m_LocalScale.z" }.Contains(property);
                case 1:
                    var renderer = Target.GetComponent<MeshRenderer>();
                    var filter = Target.GetComponent<MeshFilter>();
                    Reason = "No enabled mesh renderer with exactly one material on the target.";
                    if (renderer == null || !renderer.enabled || filter == null || filter.sharedMesh == null ||
                        renderer.sharedMaterials.Length != 1 || renderer.sharedMaterial == null) return false;
                    // Stock MU files may store bare shader properties such as
                    // _EmissiveColor.r. Other exporters use material._EmissiveColor.r.
                    // Normalize only the lookup, not the authored output binding.
                    var materialProperty = MuAnimationReader.MaterialPropertyName(property);
                    Reason = "Invalid material property component.";
                    if (materialProperty == null) return false;
                    Reason = "The target material does not define '" + materialProperty + "'.";
                    return renderer.sharedMaterial.HasProperty(materialProperty);
                case 2:
                    Reason = "Missing Light component or unsupported light property.";
                    return Target.GetComponent<Light>() != null &&
                        (property == "m_Intensity" || property == "m_Range" || property == "m_SpotAngle" ||
                        property == "m_Enabled" || property == "m_Color.r" || property == "m_Color.g" ||
                        property == "m_Color.b" || property == "m_Color.a");
                default: return false;
            }
        }
    }
}
