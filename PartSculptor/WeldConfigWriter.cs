// Final PART assembly, metadata and configuration serialization.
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
        static double ConfigNumber(ConfigNode cfg, string key, double fallback)
        {
            double value;
            return double.TryParse(cfg.GetValue(key), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value) ? value : fallback;
        }
        // Preserve part-level config fields from every source, without copying baked geometry.
        // Numeric fields use the minimum explicitly supplied value. Non-numeric/repeated
        // fields retain the first supplying part's values (reference part comes first).
        static bool SkipWeldValue(string key)
        {
            return SkipValue(key) || key.StartsWith("node_", StringComparison.Ordinal) ||
                key == "attachRules" || key == "description" || key == "module" || key == "author" ||
                key == "crashTolerance" || key == "maxTemp" || key == "breakingForce" ||
                key == "breakingTorque" || key == "entryCost" || key == "MODEL" || key == "modVersion" ||
                string.Equals(key, "PhysicsSignificance", StringComparison.OrdinalIgnoreCase);
        }

        static void CopyWeldValues(ConfigNode cfg, List<WeldSource> sources, bool removeFunctionality)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (WeldSource source in sources)
            {
                foreach (ConfigNode.Value field in source.Config.values)
                {
                    string key = field.name;
                    if ((HasWeldSeparator(source.Part) && (key == "stageOffset" || key == "childStageOffset" || key == "stagingIcon" || key == "stageable")) ||
                        SkipWeldValue(key)) continue;
                    string[] first = WeldNativeValues(source, key, removeFunctionality);
                    if (first.Length == 0 || !seen.Add(key)) continue;
                    double minimum = double.PositiveInfinity;
                    bool numeric = first.Length == 1 && !IsWeldNodeReference(key);
                    foreach (WeldSource candidate in sources)
                    {
                        if (HasWeldSeparator(candidate.Part) && (key == "stageOffset" || key == "childStageOffset" || key == "stagingIcon" || key == "stageable")) continue;
                        string[] values = WeldNativeValues(candidate, key, removeFunctionality);
                        if (values.Length == 0) continue;
                        double value;
                        if (values.Length != 1 || !double.TryParse(values[0], NumberStyles.Float,
                            CultureInfo.InvariantCulture, out value) || double.IsNaN(value) || double.IsInfinity(value))
                        { numeric = false; break; }
                        minimum = Math.Min(minimum, value);
                    }
                    if (numeric) cfg.AddValue(key, Number(minimum));
                    else foreach (string value in first) cfg.AddValue(key, IsWeldNodeReference(key) ? RemapWeldNodeName(value, source.AttachmentNodeNames) : value);
                }
            }
        }
        static void WeldDefault(ConfigNode cfg, string key, string value)
        {
            if (cfg.GetValue(key) == null) cfg.AddValue(key, value);
        }
        // Use the literal issue URL and literal \n for paragraphs.
        internal const string WeldIssueUrl = "https://github.com/linuxgurugamer/PartSculptor/issues/new";
        const string WeldDescriptionNotice = "This part was welded with GURU tools. Use at your own risk. The supervisor did his best to combine all the parts just right and is trained to stop engineers from welding any parts that don't play well. This is a moving target so if you made something broken please head to\\n" +
            WeldIssueUrl + "\\n" +
            "and send us a bug report!\\n\\n" +
            "If you messed this part up you may find it under \\GameData\\PartSculptor\\ExportedPart\\VAB or \\GameData\\PartSculptor\\ExportedPart\\SPH (legacy: \\GameData\\PartSculptor\\Exports) and delete it";
        static string WeldDescription(string original)
        {
            string text = (original ?? "").Replace("\r\n", "\\n").Replace("\r", "\\n").Replace("\n", "\\n");
            if (text.Contains(WeldDescriptionNotice)) return text;
            // A previous notice may have been truncated by CFG comment parsing. Replace it rather than append twice.
            int previous = text.IndexOf("This part was welded with GURU tools. Use at your own risk.", StringComparison.Ordinal);
            if (previous >= 0) text = text.Substring(0, previous).TrimEnd();
            return (text.Length == 0 ? "" : text + "\\n\\n") + WeldDescriptionNotice;
        }
        internal static string RestoreWeldDescription(string description)
        {
            // Some CFG readers interpret a literal URL's // as a comment. Only repair
            // a truncated English notice, not an independently translated description.
            if (string.IsNullOrEmpty(description) || !description.Contains("This part was welded with GURU tools. Use at your own risk."))
                return description;
            string normalized = LocalizationValue(description);
            return normalized.Contains(WeldDescriptionNotice) ? description : WeldDescription(description).Replace("\\n", "\n");
        }
        // Reinsert the required notice after preview edits, without touching other
        // lines or source comments in the ordinary, line-oriented CFG format.
        static string EnsureWeldDescription(string text)
        {
            string description = ReadPartDisplayField(text, "description") ?? "";
            string updated = WeldDescription(ResolveDisplayText(description));
            return description == updated ? text : SetPartDisplayField(text, "description", updated);
        }
        // Titles are display text, not internal identifiers. Keep ordinary titles readable
        // in the CFG; store exact text separately if it contains CFG syntax or edge whitespace.
        internal static string WeldTitleError(string title)
        {
            return string.IsNullOrWhiteSpace(title) ? "Part title must not be empty." : null;
        }
        internal const string WeldTitleEncodedKey = "encodedPartTitle";
        static string WeldTitleConfigValue(string title, string name, out string encoded)
        {
            string error = WeldTitleError(title);
            if (error != null) throw new ArgumentException(error);
            string safe = Regex.Replace(title, @"[\x00-\x1F\x7F{}=#\\<>]", " ").Replace("//", "/ /").Trim();
            // A run of three or more slashes can leave a second comment delimiter.
            while (safe.Contains("//")) safe = safe.Replace("//", "/ /");
            if (string.IsNullOrWhiteSpace(safe)) safe = name;
            encoded = safe == title ? null : Convert.ToBase64String(Encoding.UTF8.GetBytes(title)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return safe;
        }
        internal static string DecodeWeldTitle(string fallback, string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return fallback;
            try
            {
                string padded = encoded.Replace('-', '+').Replace('_', '/').PadRight(encoded.Length + (4 - encoded.Length % 4) % 4, '=');
                string title = new UTF8Encoding(false, true).GetString(Convert.FromBase64String(padded));
                return WeldTitleError(title) == null ? title : fallback;
            }
            catch (FormatException) { return fallback; }
            catch (DecoderFallbackException) { return fallback; }
        }

        // Record the exporter assembly version, not the source part's metadata.
        static string CurrentWeldModVersion()
        {
            return typeof(MorphedPartExporter).Assembly.GetName().Version.ToString(4);
        }

        static ConfigNode BuildWeldedConfig(List<WeldSource> sources, string name, string title, bool removeFunctionality, bool subassemblyOnly = false, bool sumInventories = false)
        {
            var cfg = new ConfigNode("PART");
            ConfigNode first = sources[0].Config;
            CopyWeldValues(cfg, sources, removeFunctionality);
            // A weld is one physical body, not a physicsless attachment of any one source.
            cfg.AddValue("PhysicsSignificance", "0");
            cfg.AddValue("modVersion", CurrentWeldModVersion());
            cfg.AddValue("name", name); cfg.AddValue("module", "Part");
            string encodedTitle;
            cfg.AddValue("title", WeldTitleConfigValue(title, name, out encodedTitle));
            cfg.AddValue("description", WeldDescription(ResolveDisplayText(first.GetValue("description"))));
            cfg.AddValue("author", "PartSculptorWelder");
            WeldDefault(cfg, "manufacturer", "PartSculptor");
            WeldDefault(cfg, "category", "Structural");
            if (subassemblyOnly) cfg.SetValue("category", "none", true);
            else if (string.Equals(cfg.GetValue("category"), "none", StringComparison.OrdinalIgnoreCase) &&
                WeldedRuntimeLoader.IsSubassemblyOnly(sources[0].Part.partInfo))
                cfg.SetValue("category", "Structural", true);
            WeldDefault(cfg, "subcategory", "0");
            WeldDefault(cfg, "TechRequired", "start");
            cfg.AddValue("scale", "1"); cfg.AddValue("rescaleFactor", "1");
            int crewCapacity = 0;
            ConfigNode retainedIVA = null;
            cfg.AddNode("MODEL").AddValue("model", WeldExportDirectory + "/" + name + "/model");
            var selected = new HashSet<Part>();
            foreach (WeldSource source in sources) selected.Add(source.Part);
            var resources = new SortedDictionary<string, WeldedResource>(StringComparer.Ordinal);
            double mass = 0, cost = 0, entryCost = double.PositiveInfinity, crash = double.MaxValue, maxTemp = double.MaxValue;
            double force = double.MaxValue, torque = double.MaxValue;
            Vector3 center = Vector3.zero;
            bool stack = false;
            WeldSource surfaceSource = null;
            int externalSurfaceCount = 0;
            for (int i = 0; i < sources.Count; ++i)
            {
                WeldSource source = sources[i]; Part p = source.Part;
                mass += source.Mass; cost += source.DryCost;
                center += (float)source.Mass * WeldPoint(source, p.CoMOffset);
                ConfigNode original = source.Config;
                if (!removeFunctionality && !HasWeldSeparator(p))
                {
                    foreach (ConfigNode module in WeldConfigModules(original))
                        if (RetainWeldConfigModule(source, module))
                            cfg.AddNode(CopyWeldEngineModule(source, module));
                }
                if ((!removeFunctionality || source.KeepIVAAndCrew) && !HasWeldSeparator(p))
                {
                    crewCapacity += p.CrewCapacity;
                    // KSP PART supports one INTERNAL. Anchor comes first, then stable selection order.
                    if (retainedIVA == null && !MorphedPartExportWindow.omitInterior)
                    {
                        Part chosen = MorphedPartExportWindow.interiorSource;
                        if (chosen == null || p == chosen)
                        {
                            var node = original.GetNodes("INTERNAL").ElementAtOrDefault(chosen == null ? 0 : MorphedPartExportWindow.interiorIndex);
                            if (node != null) retainedIVA = Copy(node);
                        }
                    }
                }
                entryCost = Math.Min(entryCost, ConfigNumber(original, "entryCost", double.PositiveInfinity));
                crash = Math.Min(crash, ConfigNumber(original, "crashTolerance", 6));
                maxTemp = Math.Min(maxTemp, ConfigNumber(original, "maxTemp", 2000));
                force = Math.Min(force, ConfigNumber(original, "breakingForce", 50));
                torque = Math.Min(torque, ConfigNumber(original, "breakingTorque", 50));
                int nodeIndex = 0;
                foreach (AttachNode node in p.attachNodes)
                {
                    if (source.CompoundVisualOnly || node == null || node == p.srfAttachNode || InternalNode(node, selected)) continue;
                    // Prefix all external IDs and include an ordinal for duplicate/sanitized names.
                    AddWeldedNode(cfg, source, "node_stack_" + WeldStackNodeId(i, nodeIndex++, node), "node_stack_" + node.id, node);
                    stack = true;
                }
                AttachNode surface = p.srfAttachNode;
                if (!source.CompoundVisualOnly && surface != null && !InternalNode(surface, selected))
                {
                    if (surface.attachedPart != null)
                    {
                        ++externalSurfaceCount; surfaceSource = source;
                    }
                    else if (surfaceSource == null) surfaceSource = source;
                }
                CollectWeldResources(p, original, resources);
            }
            if (!removeFunctionality) CopyWeldEffects(cfg, sources);
            cfg.AddValue("CrewCapacity", crewCapacity.ToString(CultureInfo.InvariantCulture));
            if (retainedIVA == null && MorphedPartExportWindow.interiorSource != null && !MorphedPartExportWindow.omitInterior &&
                (!removeFunctionality || sources[0].KeepIVAAndCrew)) throw new InvalidOperationException("Selected IVA unavailable. Review Crew, IVA and hatches.");
            if (retainedIVA != null) cfg.AddNode(retainedIVA);
            if (externalSurfaceCount > 1) throw new InvalidOperationException("A welded part can have only one external surface-attachment node.");
            if (surfaceSource != null) AddWeldedNode(cfg, surfaceSource, "node_attach", "node_attach", surfaceSource.Part.srfAttachNode);
            cfg.AddValue("attachRules", (stack ? "1" : "0") + "," + (surfaceSource != null ? "1" : "0") + ",1,1,0");
            WriteWeldResources(cfg, resources, ref cost);
            cfg.AddValue("mass", Number(mass)); cfg.AddValue("cost", Number(Math.Max(0, cost)));
            cfg.AddValue("entryCost", Number(double.IsPositiveInfinity(entryCost) ? 0 : Math.Max(0, entryCost)));
            cfg.AddValue("CoMOffset", Vector(center / (float)mass));
            cfg.AddValue("crashTolerance", Number(crash)); cfg.AddValue("maxTemp", Number(maxTemp));
            cfg.AddValue("breakingForce", Number(force)); cfg.AddValue("breakingTorque", Number(torque));
            WeldDefault(cfg, "dragModelType", "default"); WeldDefault(cfg, "maximum_drag", "0.2");
            WeldDefault(cfg, "minimum_drag", "0.2"); WeldDefault(cfg, "angularDrag", "2");
            var weldedMarker = cfg.AddNode("MODULE");
            weldedMarker.AddValue("name", "Welded");
            weldedMarker.AddValue("version", CurrentWeldModVersion());
            if (MorphedPartExportWindow.logRcs) weldedMarker.AddValue("rcsDiagnostics", "True");
            if (subassemblyOnly) weldedMarker.AddValue("subassemblyOnly", "True");
            if (encodedTitle != null) weldedMarker.AddValue(WeldTitleEncodedKey, encodedTitle);
            SetWeldLightEmissionFallback(cfg, weldedMarker, sources, removeFunctionality);
            RemoveExcludedExportModules(cfg);
            if (!removeFunctionality)
            {
                ConfigNode inventory = CreateWeldInventory(sources.Select(source => source.Part), sumInventories, sources[0].InstanceIgnores);
                if (inventory != null) cfg.AddNode(inventory);
            }
            RemoveWeldPartInfoModules(cfg);
            EnsureExportTags(cfg);
            AddExportOrganizer(cfg);
            return cfg;
        }

        static bool NormalizeWeldLiftingSurfaceNodes(ConfigNode cfg)
        {
            bool changed = false;
            const string prefix = "node_stack_";
            foreach (ConfigNode module in WeldConfigModules(cfg))
            {
                if (module.GetValue("name") != "ModuleLiftingSurface" || !WeldBool(module, "nodeEnabled", false)) continue;
                string id = (module.GetValue("attachNodeName") ?? "").Trim();
                if (id.StartsWith(prefix, StringComparison.Ordinal)) id = id.Substring(prefix.Length);
                if (id.Length != 0 && cfg.HasValue(prefix + id))
                {
                    if (module.GetValue("attachNodeName") != id)
                    { module.SetValue("attachNodeName", id, true); changed = true; }
                    continue;
                }
                // The original node was consumed by welding. Do not bind to an unrelated node.
                module.SetValue("nodeEnabled", "False", true);
                changed = true;
            }
            return changed;
        }
        internal static bool NormalizeWeldPhysicsSignificance(ConfigNode cfg)
        {
            var fields = cfg.values.Cast<ConfigNode.Value>().Where(v =>
                string.Equals(v.name, "PhysicsSignificance", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (fields.Length == 1 && fields[0].name == "PhysicsSignificance" && fields[0].value == "0") return false;
            foreach (string key in fields.Select(v => v.name).Distinct(StringComparer.Ordinal))
                while (cfg.HasValue(key)) cfg.RemoveValue(key);
            cfg.AddValue("PhysicsSignificance", "0");
            return true;
        }
        static string AddWeldReport(string text, List<WeldSource> sources, bool removeFunctionality, List<ConfigNode> previewJettison = null, HashSet<string> ignoredModules = null)
        {
            ConfigNode root = ConfigNode.Parse(text);
            ConfigNode cfg = root.name == "PART" ? root : root.GetNode("PART");
            // A preview edit cannot remove, duplicate or falsify the exporter version.
            string modVersion = CurrentWeldModVersion();
            if (cfg.GetValues("modVersion").Length != 1 || cfg.GetValue("modVersion") != modVersion)
            {
                text = SetPartDisplayField(text, "modVersion", modVersion);
                root = ConfigNode.Parse(text);
                cfg = root.name == "PART" ? root : root.GetNode("PART");
                if (cfg.GetValues("modVersion").Length != 1 || cfg.GetValue("modVersion") != modVersion)
                    throw new InvalidOperationException("Cannot stamp the weld version. Use one field per line in the config preview.");
            }
            // Do not let copied or edited physicsless flags turn the entire weld into
            // a limited-physics attachment. Normalize only PART-level values.
            if (NormalizeWeldPhysicsSignificance(cfg))
            {
                var normalizedPhysics = new StringBuilder(); WriteConfigNode(normalizedPhysics, cfg, 0); text = normalizedPhysics.ToString();
            }
            ValidateWeldStackNodeIds(cfg);
            string validatedBodyLift = ValidateWeldBodyLiftAttachment(text, cfg);
            if (validatedBodyLift != text)
            {
                text = validatedBodyLift;
                root = ConfigNode.Parse(text);
                cfg = root.name == "PART" ? root : root.GetNode("PART");
                if (ValidateWeldBodyLiftAttachment(text, cfg) != text)
                    throw new InvalidOperationException("Invalid body-lift attachment reference. Use one field per line in the config preview.");
            }
            if (NormalizeWeldLiftingSurfaceNodes(cfg))
            {
                var normalizedLift = new StringBuilder(); WriteConfigNode(normalizedLift, cfg, 0); text = normalizedLift.ToString();
            }
            // Enforce the weld-only exclusion even for manually edited configs.
            if (RemoveWeldPartInfoModules(cfg))
            {
                var cleanedPartInfo = new StringBuilder(); WriteConfigNode(cleanedPartInfo, cfg, 0); text = cleanedPartInfo.ToString();
            }
            // A manual preview edit can re-enable or add Jettison modules. Disable them too.
            ConfigNode[] activeJettison = WeldConfigModules(cfg).Where(IsWeldJettison).ToArray();
            if (previewJettison == null) previewJettison = new List<ConfigNode>();
            if (activeJettison.Length != 0)
            {
                // Identical re-enabled source definitions are already preserved in the report.
                var originals = sources.SelectMany(source => WeldConfigModules(source.Config))
                    .Where(IsWeldJettison).Select(WeldJettisonDefinition).ToList();
                foreach (ConfigNode module in activeJettison)
                {
                    int index = originals.IndexOf(WeldJettisonDefinition(module));
                    if (index >= 0) originals.RemoveAt(index);
                    else previewJettison.Add(module);
                    cfg.RemoveNode(module);
                }
                var cleaned = new StringBuilder(); WriteConfigNode(cleaned, cfg, 0); text = cleaned.ToString();
            }
            var markers = cfg.GetNodes("MODULE").Where(m => m.GetValue("name") == "Welded").ToArray();
            bool normalizeMarker = markers.Length != 1;
            ConfigNode weldedMarker;
            if (normalizeMarker)
            {
                foreach (ConfigNode marker in markers) cfg.RemoveNode(marker);
                weldedMarker = cfg.AddNode("MODULE");
                weldedMarker.AddValue("name", "Welded");
            }
            else weldedMarker = markers[0];
            if (MorphedPartExportWindow.logRcs && weldedMarker.GetValue("rcsDiagnostics") != "True")
            {
                weldedMarker.SetValue("rcsDiagnostics", "True", true);
                normalizeMarker = true;
            }
            // Stamp the producing DLL version even after manual preview edits.
            // Keep the existing marker in place so module indices do not shift.
            if (weldedMarker.GetValues("version").Length != 1 || weldedMarker.GetValue("version") != modVersion)
            {
                while (weldedMarker.HasValue("version")) weldedMarker.RemoveValue("version");
                weldedMarker.AddValue("version", modVersion);
                normalizeMarker = true;
            }
            if (SetWeldLightEmissionFallback(cfg, weldedMarker, sources, removeFunctionality)) normalizeMarker = true;
            if (normalizeMarker)
            {
                var normalized = new StringBuilder(); WriteConfigNode(normalized, cfg, 0); text = normalized.ToString();
            }
            // Strip only our previous generated report; preserve other preview comments where possible.
            text = Regex.Replace(text, @"(?m)^[ \t]*" + Regex.Escape(WeldCommentBegin) +
                @"[ \t]*\r?\n[\s\S]*?^[ \t]*" + Regex.Escape(WeldCommentEnd) + @"[ \t]*(?:\r?\n|$)", "");
            text = Regex.Replace(text, @"(?m)^[ \t]*" + Regex.Escape(WeldJettisonBegin) +
                @"[ \t]*\r?\n[\s\S]*?^[ \t]*" + Regex.Escape(WeldJettisonEnd) + @"[ \t]*(?:\r?\n|$)", "");
            string report = WeldReport(sources, cfg, removeFunctionality, previewJettison.Count, ignoredModules);
            bool hasJettison = previewJettison.Count > 0 || sources.Any(source => WeldConfigModules(source.Config).Any(IsWeldJettison));
            string jettisonComments = hasJettison ? WeldJettisonComments(sources, previewJettison) : "";
            // Identify a direct PART/MODULE name value, not a nested module or a comment.
            int depth = 0;
            string pending = null, topNode = null;
            int pendingStart = -1, topNodeStart = -1;
            foreach (Match match in Regex.Matches(text, @"[^\r\n]+(?:\r?\n|$)"))
            {
                string line = match.Value;
                int comment = line.IndexOf("//", StringComparison.Ordinal);
                string code = (comment < 0 ? line : line.Substring(0, comment)).Trim();
                if (code.Length == 0) continue;
                if (code.IndexOf('=') >= 0)
                {
                    if (depth == 2 && topNode == "MODULE" && Regex.IsMatch(code, @"^name\s*=\s*Welded$"))
                    {
                        int offset = match.Index + match.Length;
                        string reported = text.Insert(offset, (line.EndsWith("\n", StringComparison.Ordinal) ? "" : Environment.NewLine) + report);
                        if (!hasJettison) return reported;
                        if (topNodeStart >= 0 && Regex.IsMatch(text.Substring(topNodeStart, match.Index - topNodeStart),
                            @"\A[ \t]*MODULE[ \t]*(?:\r?\n[ \t]*)?\{"))
                            return reported.Insert(topNodeStart, jettisonComments);
                        break; // Fall back to canonical formatting if the module start is ambiguous.
                    }
                    continue;
                }
                foreach (char ch in code)
                {
                    if (ch == '{')
                    {
                        if (depth == 1) { topNode = (pending ?? "").Trim(); topNodeStart = pendingStart; }
                        ++depth; pending = null; pendingStart = -1;
                    }
                    else if (ch == '}') { --depth; if (depth == 1) { topNode = null; topNodeStart = -1; } pending = null; pendingStart = -1; }
                    else
                    {
                        if (pending == null) pendingStart = match.Index;
                        pending = (pending ?? "") + ch;
                    }
                }
                if (pending != null) pending = pending.Trim();
            }
            // Unusual preview formatting: canonical serialization guarantees a recognizable marker.
            var canonical = new StringBuilder(); WriteConfigNode(canonical, cfg, 0);
            string formatted = canonical.ToString();
            if (formatted == text) throw new InvalidOperationException("Cannot locate the Welded module for its report.");
            return AddWeldReport(formatted, sources, removeFunctionality, previewJettison, ignoredModules);
        }

        static string WeldedText(List<WeldSource> sources, string name, string title, bool removeFunctionality, bool subassemblyOnly = false, bool sumInventories = false)
        {
            ConfigNode[] ignored;
            return WeldedTextWithFuel(sources, name, title, removeFunctionality, subassemblyOnly, sumInventories, null, out ignored);
        }
        static string WeldedTextWithFuel(List<WeldSource> sources, string name, string title, bool removeFunctionality, bool subassemblyOnly, bool sumInventories, string fuelBlocks, out ConfigNode[] tanks, HashSet<string> ignoredModules = null)
        {
            var cfg = BuildWeldedConfig(sources, name, title, removeFunctionality, subassemblyOnly, sumInventories);
            tanks = ApplyWeldFuelBlocks(cfg, fuelBlocks, name, removeFunctionality, subassemblyOnly);
            if (!removeFunctionality) ResolveWeldDockingIndices(cfg, sources, false);
            if (ignoredModules != null && ignoredModules.Count != 0)
            {
                var unfiltered = new StringBuilder(); WriteConfigNode(unfiltered, cfg, 0);
                ValidateWeldAnimationConfig(unfiltered.ToString(), sources, removeFunctionality);
                ApplyUserIgnoredWeldModules(cfg, ignoredModules);
            }
            var text = new StringBuilder(); WriteConfigNode(text, cfg, 0);
            return AddWeldReport(text.ToString(), sources, removeFunctionality, ignoredModules: ignoredModules);
        }
    }
}
