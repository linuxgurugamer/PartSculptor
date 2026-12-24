// Final PART assembly, metadata and configuration serialization.
using System.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using UnityEngine;

using static PartSculptor.PartExportLocalization;
using static PartSculptor.PartExportUtilities;

namespace PartSculptor
{
    internal static partial class WeldedPartExporter
    {
        // Preserve part-level config fields from every source, without copying baked geometry.
        // Numeric fields use the minimum explicitly supplied value. Non-numeric/repeated
        // fields retain the first supplying part's values (reference part comes first).
        private static bool SkipWeldValue(string key)
        {
            return SkipValue(key) || key.StartsWith("node_", StringComparison.Ordinal) ||
                key == "attachRules" || key == "description" || key == "module" || key == "author" ||
                key == "crashTolerance" || key == "maxTemp" || key == "breakingForce" ||
                key == "breakingTorque" || key == "entryCost" || key == "MODEL" || key == "modVersion" ||
                string.Equals(key, "PhysicsSignificance", StringComparison.OrdinalIgnoreCase);
        }

        private static void CopyWeldValues(ConfigNode cfg, List<WeldSource> sources, bool removeFunctionality)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var source in sources)
            {
                foreach (ConfigNode.Value field in source.Config.values)
                {
                    string key = field.name;
                    if ((HasWeldVisualOnlyPart(source.Part) && (key == "stageOffset" || key == "childStageOffset" || key == "stagingIcon" || key == "stageable")) ||
                        SkipWeldValue(key))
                    {
                        continue;
                    }

                    string[] first = WeldNativeValues(source, key, removeFunctionality);
                    if (first.Length == 0 || !seen.Add(key))
                    {
                        continue;
                    }

                    double minimum = double.PositiveInfinity;
                    bool numeric = first.Length == 1 && !IsWeldNodeReference(key);
                    foreach (var candidate in sources)
                    {
                        if (HasWeldVisualOnlyPart(candidate.Part) && (key == "stageOffset" || key == "childStageOffset" || key == "stagingIcon" || key == "stageable"))
                        {
                            continue;
                        }

                        string[] values = WeldNativeValues(candidate, key, removeFunctionality);
                        if (values.Length == 0)
                        {
                            continue;
                        }

                        double value;
                        if (values.Length != 1 || !double.TryParse(values[0], NumberStyles.Float,
                            CultureInfo.InvariantCulture, out value) || double.IsNaN(value) || double.IsInfinity(value))
                        {
                            numeric = false;
                            break;
                        }
                        minimum = Math.Min(minimum, value);
                    }
                    if (numeric)
                    {
                        cfg.AddValue(key, Number(minimum));
                    }
                    else
                    {
                        foreach (string value in first)
                        {
                            cfg.AddValue(key, IsWeldNodeReference(key) ? RemapWeldNodeName(value, source.AttachmentNodeNames) : value);
                        }
                    }
                }
            }
        }
        private static void WeldDefault(ConfigNode cfg, string key, string value)
        {
            if (cfg.GetValue(key) == null)
            {
                cfg.AddValue(key, value);
            }
        }
        // Use the literal issue URL and literal \n for paragraphs.
        internal const string WeldIssueUrl = "https://github.com/linuxgurugamer/PartSculptor/issues/new";

        private static string WeldDescriptionNotice()
        {
            return "This part was welded with GURU tools. Use at your own risk. MacGyver Kerman did his best to combine all the parts just right and is trained to stop engineers from welding any parts that don't play well. This is a moving target so if you made something broken please head to\\n" +
                WeldIssueUrl + "\\n" +  
                "and send us a bug report!" +
                "\\n\\n" + 
                "If you messed this part up you may find it under " +
                "\\GameData\\PartSculptor\\ExportedPart\\VAB or \\GameData\\PartSculptor\\ExportedPart\\SPH (legacy: \\GameData\\PartSculptor\\Exports)" +  
                " and delete it";
        }
        private static string WeldDescription(string original)
        {
            string text = (original ?? "").Replace("\r\n", "\\n").Replace("\r", "\\n").Replace("\n", "\\n");  
            if (text.Contains(WeldDescriptionNotice()))
            {
                return text;
            }
            // A previous notice may have been truncated by CFG comment parsing. Replace it rather than append twice.
            int previous = text.IndexOf("This part was welded with GURU tools. Use at your own risk.", StringComparison.Ordinal);
            if (previous >= 0)
            {
                text = text.Substring(0, previous).TrimEnd();
            }

            return (text.Length == 0 ? "" : text + "\\n\\n") + WeldDescriptionNotice();
        }
        internal static string RestoreWeldDescription(string description)
        {
            // Some CFG readers interpret a literal URL's // as a comment. Only repair
            // a truncated English notice, not an independently translated description.
            if (string.IsNullOrEmpty(description) || !description.Contains("This part was welded with GURU tools. Use at your own risk."))
            {
                return description;
            }

            string normalized = LocalizationValue(description);
            return normalized.Contains(WeldDescriptionNotice()) ? description : WeldDescription(description).Replace("\\n", "\n");
        }
        // Reinsert the required notice after preview edits, without touching other
        // lines or source comments in the ordinary, line-oriented CFG format.
        private static string EnsureWeldDescription(string text)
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
        private static string WeldTitleConfigValue(string title, string name, out string encoded)
        {
            string error = WeldTitleError(title);
            if (error != null)
            {
                throw new ArgumentException(error);
            }

            string safe = Regex.Replace(title, @"[\x00-\x1F\x7F{}=#\\<>]", " ").Replace("//", "/ /").Trim();
            // A run of three or more slashes can leave a second comment delimiter.
            while (safe.Contains("//"))
            {
                safe = safe.Replace("//", "/ /");
            }

            if (string.IsNullOrWhiteSpace(safe))
            {
                safe = name;
            }

            encoded = safe == title ? null : Convert.ToBase64String(Encoding.UTF8.GetBytes(title)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return safe;
        }
        internal static string DecodeWeldTitle(string fallback, string encoded)
        {
            if (string.IsNullOrEmpty(encoded))
            {
                return fallback;
            }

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
        private static string CurrentWeldModVersion()
        {
            return typeof(WeldedPartExporter).Assembly.GetName().Version.ToString(4);
        }

        internal static void ResolveWeldCrew(List<WeldSource> sources, bool removeFunctionality,
            WeldSession session, out int crewCapacity, out ConfigNode retainedIVA, WeldPlan plan = null)
        {
            crewCapacity = 0;
            retainedIVA = null;
            foreach (var source in sources)
            {
                var p = source.Part;
                bool keepCrew = (!removeFunctionality || source.KeepIVAAndCrew) && !HasWeldVisualOnlyPart(p);
                var owner = plan?.PartLookup[p];
                // CrewCapacityScaling already applied the volume, seat and occupancy
                // limits to the live editor part. Do not scale its capacity twice.
                if (owner != null)
                {
                    var prefab = p.partInfo.partPrefab;
                    owner.NativeCrewCapacity = prefab == null ? p.CrewCapacity : prefab.CrewCapacity;
                    owner.AppliedCrewCapacity = p.CrewCapacity;
                    owner.CrewContribution = keepCrew ? p.CrewCapacity : 0;
                }
                if (keepCrew)
                {
                    if (p.CrewCapacity < 0 || crewCapacity > int.MaxValue - p.CrewCapacity)
                    {
                        throw new InvalidOperationException("Invalid welded crew capacity.");
                    }

                    crewCapacity += p.CrewCapacity;
                }
                var interiors = source.Config.GetNodes("INTERNAL");
                for (int i = 0; i < interiors.Length; i++)
                {
                    if (keepCrew && !session.OmitInterior && retainedIVA == null &&
                        (session.InteriorSource == null || (session.InteriorSource == p && session.InteriorIndex == i)))
                    {
                        retainedIVA = Copy(interiors[i]);
                        if (plan != null)
                        {
                            plan.IVAOwner = owner;
                        }
                    }
                    else
                    {
                        owner?.RemovedInternals.Add(interiors[i]);
                    }
                }
            }
            if (retainedIVA == null && session.InteriorSource != null && !session.OmitInterior &&
                (!removeFunctionality || sources[0].KeepIVAAndCrew))
            {
                throw new InvalidOperationException("Selected IVA unavailable. Review Crew, IVA and hatches.");
            }
        }

        internal static ConfigNode BuildWeldedConfig(WeldPlan plan)
        {
            var sources = plan.Sources;
            string name = plan.PartName, title = plan.PartTitle;
            bool removeFunctionality = plan.RemoveFunctionality, subassemblyOnly = plan.SaveAsSubassembly;
            ConfigNode cfg = new ConfigNode("PART");
            var first = sources[0].Config;
            CopyWeldValues(cfg, sources, removeFunctionality);
            // A weld is one physical body, not a physicsless attachment of any one source.
            cfg.AddValue("PhysicsSignificance", "0");
            cfg.AddValue("modVersion", CurrentWeldModVersion());
            cfg.AddValue("name", name);
            cfg.AddValue("module", "Part");
            string encodedTitle;
            cfg.AddValue("title", WeldTitleConfigValue(title, name, out encodedTitle));
            cfg.AddValue("description", WeldDescription(ResolveDisplayText(first.GetValue("description"))));
            cfg.AddValue("author", "PartSculptorWelder");
            WeldDefault(cfg, "manufacturer", "PartSculptor");
            WeldDefault(cfg, "category", "Structural");
            if (subassemblyOnly)
            {
                cfg.SetValue("category", "none", true);
            }
            else if (string.Equals(cfg.GetValue("category"), "none", StringComparison.OrdinalIgnoreCase) &&
                WeldedRuntimeLoader.IsSubassemblyOnly(sources[0].Part.partInfo))
            {
                cfg.SetValue("category", "Structural", true);
            }

            WeldDefault(cfg, "subcategory", "0");
            WeldDefault(cfg, "TechRequired", "start");
            cfg.AddValue("scale", "1");
            cfg.AddValue("rescaleFactor", "1");
            cfg.AddNode("MODEL").AddValue("model", plan.ExportDirectory + "/" + name + "/model");
            double mass = plan.DryMass, cost = plan.DryCost + plan.SourceResourceCost;
            double entryCost = double.PositiveInfinity, crash = double.MaxValue, maxTemp = double.MaxValue;
            double force = double.MaxValue, torque = double.MaxValue;
            var center = Vector3.zero;
            bool stack = false;
            WeldSource surfaceSource = null;
            WeldAttachmentPlan surfaceNode = null;
            for (int i = 0; i < sources.Count; ++i)
            {
                var source = sources[i];
                var p = source.Part;
                center += (float)source.Mass * WeldPoint(source, p.CoMOffset);
                var original = source.Config;
                // Anchor first, then original absolute slot order for index-bound modules.
                foreach (var module in plan.PartLookup[p].Modules.Where(m => m.ProducesModule &&
                    m != plan.RetainedInventory).OrderBy(m => m.OriginalModuleIndex))
                {
                    cfg.AddNode(Copy(module.OutputConfig));
                }

                entryCost = Math.Min(entryCost, ConfigNumber(original, "entryCost", double.PositiveInfinity));
                crash = Math.Min(crash, ConfigNumber(original, "crashTolerance", 6));
                maxTemp = Math.Min(maxTemp, ConfigNumber(original, "maxTemp", 2000));
                force = Math.Min(force, ConfigNumber(original, "breakingForce", 50));
                torque = Math.Min(torque, ConfigNumber(original, "breakingTorque", 50));
                foreach (var node in source.Attachments.Where(n => n.Include))
                {
                    if (node.Surface)
                    {
                        surfaceSource = source;
                        surfaceNode = node;
                    }
                    else
                    {
                        AddWeldedNode(cfg, source, node);
                        stack = true;
                    }
                }
            }
            foreach (ConfigNode stanza in plan.EffectStanzas.nodes)
            {
                cfg.AddNode(Copy(stanza));
            }

            cfg.AddValue("CrewCapacity", plan.CrewCapacity.ToString(CultureInfo.InvariantCulture));
            if (plan.RetainedIVA != null)
            {
                cfg.AddNode(Copy(plan.RetainedIVA));
            }

            if (MultipleWeldSurfaces(sources))
            {
                throw new InvalidOperationException("A welded part can have only one external surface-attachment node.");
            }

            if (surfaceSource != null)
            {
                AddWeldedNode(cfg, surfaceSource, surfaceNode);
            }

            cfg.AddValue("attachRules", (stack ? "1" : "0") + "," + (surfaceSource != null ? "1" : "0") + ",1,1,0");
            foreach (var resource in plan.ResourceNodes)
            {
                cfg.AddNode(Copy(resource));
            }

            cfg.AddValue("mass", Number(mass));
            cfg.AddValue("cost", Number(Math.Max(0, cost)));
            cfg.AddValue("entryCost", Number(double.IsPositiveInfinity(entryCost) ? 0 : Math.Max(0, entryCost)));
            cfg.AddValue("CoMOffset", Vector(center / (float)mass));
            cfg.AddValue("crashTolerance", Number(crash));
            cfg.AddValue("maxTemp", Number(maxTemp));
            cfg.AddValue("breakingForce", Number(force));
            cfg.AddValue("breakingTorque", Number(torque));
            WeldDefault(cfg, "dragModelType", "default");
            WeldDefault(cfg, "maximum_drag", "0.2");
            WeldDefault(cfg, "minimum_drag", "0.2");
            WeldDefault(cfg, "angularDrag", "2");
            var weldedMarker = cfg.AddNode("MODULE");
            weldedMarker.AddValue("name", "Welded");
            weldedMarker.AddValue("version", CurrentWeldModVersion());
            if (plan.LogRcs)
            {
                weldedMarker.AddValue("rcsDiagnostics", "True");
            }

            if (subassemblyOnly)
            {
                weldedMarker.AddValue("subassemblyOnly", "True");
            }

            if (encodedTitle != null)
            {
                weldedMarker.AddValue(WeldTitleEncodedKey, encodedTitle);
            }

            SetWeldLightEmissionFallback(cfg, weldedMarker, sources, removeFunctionality);
            SetWeldAnimatedLightEmissionRefresh(cfg, weldedMarker, sources, removeFunctionality);
            RemoveWeldManagedModules(cfg);
            if (plan.InventoryConfig != null)
            {
                cfg.AddNode(Copy(plan.InventoryConfig));
            }

            EnsureExportTags(cfg);
            AddExportOrganizer(cfg);
            return cfg;
        }

        private static bool NormalizeWeldLiftingSurfaceNodes(ConfigNode cfg)
        {
            bool changed = false;
            const string prefix = "node_stack_";
            foreach (var module in WeldConfigModules(cfg))
            {
                if (module.GetValue("name") != "ModuleLiftingSurface" || !WeldBool(module, "nodeEnabled", false))
                {
                    continue;
                }

                string id = (module.GetValue("attachNodeName") ?? "").Trim();
                if (id.StartsWith(prefix, StringComparison.Ordinal))
                {
                    id = id.Substring(prefix.Length);
                }

                if (id.Length != 0 && cfg.HasValue(prefix + id))
                {
                    if (module.GetValue("attachNodeName") != id)
                    {
                        module.SetValue("attachNodeName", id, true);
                        changed = true;
                    }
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
            if (fields.Length == 1 && fields[0].name == "PhysicsSignificance" && fields[0].value == "0")
            {
                return false;
            }

            foreach (string key in fields.Select(v => v.name).Distinct(StringComparer.Ordinal))
            {
                while (cfg.HasValue(key))
                {
                    cfg.RemoveValue(key);
                }
            }

            cfg.AddValue("PhysicsSignificance", "0");
            return true;
        }
        private static string AddWeldReport(string text, WeldPlan plan, List<ConfigNode> previewJettison = null)
        {
            var sources = plan.Sources;
            bool removeFunctionality = plan.RemoveFunctionality;
            ConfigNode root = ConfigNode.Parse(text);
            var cfg = root.name == "PART" ? root : root.GetNode("PART");
            // A preview edit cannot remove, duplicate or falsify the exporter version.
            string modVersion = CurrentWeldModVersion();
            if (cfg.GetValues("modVersion").Length != 1 || cfg.GetValue("modVersion") != modVersion)
            {
                text = SetPartDisplayField(text, "modVersion", modVersion);
                root = ConfigNode.Parse(text);
                cfg = root.name == "PART" ? root : root.GetNode("PART");
                if (cfg.GetValues("modVersion").Length != 1 || cfg.GetValue("modVersion") != modVersion)
                {
                    throw new InvalidOperationException("Cannot stamp the weld version. Use one field per line in the config preview.");
                }
            }
            // Do not let copied or edited physicsless flags turn the entire weld into
            // a limited-physics attachment. Normalize only PART-level values.
            if (NormalizeWeldPhysicsSignificance(cfg))
            {
                StringBuilder normalizedPhysics = new StringBuilder();
                WriteConfigNode(normalizedPhysics, cfg, 0);
                text = normalizedPhysics.ToString();
            }
            ValidateWeldStackNodeIds(cfg);
            string validatedBodyLift = ValidateWeldBodyLiftAttachment(text, cfg);
            if (validatedBodyLift != text)
            {
                text = validatedBodyLift;
                root = ConfigNode.Parse(text);
                cfg = root.name == "PART" ? root : root.GetNode("PART");
                if (ValidateWeldBodyLiftAttachment(text, cfg) != text)
                {
                    throw new InvalidOperationException("Invalid body-lift attachment reference. Use one field per line in the config preview.");
                }
            }
            if (NormalizeWeldLiftingSurfaceNodes(cfg))
            {
                StringBuilder normalizedLift = new StringBuilder();
                WriteConfigNode(normalizedLift, cfg, 0);
                text = normalizedLift.ToString();
            }
            // Enforce the weld-only exclusion even for manually edited configs.
            var omitted = WeldConfigModules(cfg).Where(m => m.GetValues("name").Any(WeldRules.StripFromPreview)).ToArray();
            if (omitted.Length != 0)
            {
                foreach (var module in omitted)
                {
                    cfg.RemoveNode(module);
                }

                StringBuilder cleanedConfig = new StringBuilder();
                WriteConfigNode(cleanedConfig, cfg, 0);
                text = cleanedConfig.ToString();
            }
            // A manual preview edit can re-enable or add Jettison modules. Disable them too.
            var activeJettison = WeldConfigModules(cfg).Where(IsWeldJettison).ToArray();
            if (previewJettison == null)
            {
                previewJettison = new List<ConfigNode>();
            }

            if (activeJettison.Length != 0)
            {
                // Identical re-enabled source definitions are already preserved in the report.
                List<string> originals = sources.SelectMany(source => WeldConfigModules(source.Config))
                    .Where(IsWeldJettison).Select(WeldJettisonDefinition).ToList();
                foreach (var module in activeJettison)
                {
                    int index = originals.IndexOf(WeldJettisonDefinition(module));
                    if (index >= 0)
                    {
                        originals.RemoveAt(index);
                    }
                    else
                    {
                        previewJettison.Add(module);
                    }

                    cfg.RemoveNode(module);
                }
                StringBuilder cleaned = new StringBuilder();
                WriteConfigNode(cleaned, cfg, 0);
                text = cleaned.ToString();
            }
            var markers = cfg.GetNodes("MODULE").Where(m => m.GetValue("name") == "Welded").ToArray();
            bool normalizeMarker = markers.Length != 1;
            ConfigNode weldedMarker;
            if (normalizeMarker)
            {
                foreach (var marker in markers)
                {
                    cfg.RemoveNode(marker);
                }

                weldedMarker = cfg.AddNode("MODULE");
                weldedMarker.AddValue("name", "Welded");
            }
            else
            {
                weldedMarker = markers[0];
            }

            if (plan.LogRcs && weldedMarker.GetValue("rcsDiagnostics") != "True")
            {
                weldedMarker.SetValue("rcsDiagnostics", "True", true);
                normalizeMarker = true;
            }
            // Stamp the producing DLL version even after manual preview edits.
            // Keep the existing marker in place so module indices do not shift.
            if (weldedMarker.GetValues("version").Length != 1 || weldedMarker.GetValue("version") != modVersion)
            {
                while (weldedMarker.HasValue("version"))
                {
                    weldedMarker.RemoveValue("version");
                }

                weldedMarker.AddValue("version", modVersion);
                normalizeMarker = true;
            }
            if (SetWeldLightEmissionFallback(cfg, weldedMarker, sources, removeFunctionality))
            {
                normalizeMarker = true;
            }

            if (SetWeldAnimatedLightEmissionRefresh(cfg, weldedMarker, sources, removeFunctionality))
            {
                normalizeMarker = true;
            }

            if (normalizeMarker)
            {
                StringBuilder normalized = new StringBuilder();
                WriteConfigNode(normalized, cfg, 0);
                text = normalized.ToString();
            }
            // Strip only our previous generated report; preserve other preview comments where possible.
            text = Regex.Replace(text, @"(?m)^[ \t]*" + Regex.Escape(WeldCommentBegin) +
                @"[ \t]*\r?\n[\s\S]*?^[ \t]*" + Regex.Escape(WeldCommentEnd) + @"[ \t]*(?:\r?\n|$)", "");
            text = Regex.Replace(text, @"(?m)^[ \t]*" + Regex.Escape(WeldJettisonBegin) +
                @"[ \t]*\r?\n[\s\S]*?^[ \t]*" + Regex.Escape(WeldJettisonEnd) + @"[ \t]*(?:\r?\n|$)", "");
            string report = WeldReport(plan, cfg, previewJettison.Count);
            bool hasJettison = WeldRules.PreserveJettison &&
                (previewJettison.Count > 0 || sources.Any(source => WeldConfigModules(source.Config).Any(IsWeldJettison)));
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
                if (code.Length == 0)
                {
                    continue;
                }

                if (code.IndexOf('=') >= 0)
                {
                    if (depth == 2 && topNode == "MODULE" && Regex.IsMatch(code, @"^name\s*=\s*Welded$"))
                    {
                        int offset = match.Index + match.Length;
                        string reported = text.Insert(offset, (line.EndsWith("\n", StringComparison.Ordinal) ? "" : Environment.NewLine) + report);
                        if (!hasJettison)
                        {
                            return reported;
                        }

                        if (topNodeStart >= 0 && Regex.IsMatch(text.Substring(topNodeStart, match.Index - topNodeStart),
                            @"\A[ \t]*MODULE[ \t]*(?:\r?\n[ \t]*)?\{"))
                        {
                            return reported.Insert(topNodeStart, jettisonComments);
                        }

                        break; // Fall back to canonical formatting if the module start is ambiguous.
                    }
                    continue;
                }
                foreach (char ch in code)
                {
                    if (ch == '{')
                    {
                        if (depth == 1)
                        {
                            topNode = (pending ?? "").Trim();
                            topNodeStart = pendingStart;
                        }
                        ++depth;
                        pending = null;
                        pendingStart = -1;
                    }
                    else if (ch == '}')
                    {
                        --depth;
                        if (depth == 1)
                        {
                            topNode = null;
                            topNodeStart = -1;
                        }
                        pending = null;
                        pendingStart = -1;
                    }
                    else
                    {
                        if (pending == null)
                        {
                            pendingStart = match.Index;
                        }

                        pending = (pending ?? "") + ch;
                    }
                }
                if (pending != null)
                {
                    pending = pending.Trim();
                }
            }
            // Unusual preview formatting: canonical serialization guarantees a recognizable marker.
            StringBuilder canonical = new StringBuilder();
            WriteConfigNode(canonical, cfg, 0);
            string formatted = canonical.ToString();
            return formatted == text
                ? throw new InvalidOperationException("Cannot locate the Welded module for its report.")
                : AddWeldReport(formatted, plan, previewJettison);
        }

        internal static string FinalWeldDescription(string text)
        {
            return WeldDescription(ResolveDisplayText(ReadPartDisplayField(text, "description")));
        }

        internal static string WeldedTextWithFuel(WeldPlan plan, ConfigNode cfg, bool applyFuel)
        {
            var sources = plan.Sources;
            var ignoredModules = plan.IgnoredModules;
            bool removeFunctionality = plan.RemoveFunctionality;
            if (!applyFuel)
            {
                cfg = Copy(cfg);
            }
            else
            {
                var tanks = ApplyWeldFuelBlocks(cfg, plan.FuelSwitchConfig, plan.PartName,
                    removeFunctionality, plan.SaveAsSubassembly, dryCost: plan.DryCost);
                StringBuilder fuelText = new StringBuilder();
                foreach (var tank in tanks)
                {
                    WriteConfigNode(fuelText, tank, 0);
                }

                plan.FuelTankConfigText = fuelText.ToString();
            }
            if (!removeFunctionality)
            {
                ResolveWeldDockingIndices(cfg, sources, false);
            }

            if (ignoredModules != null && ignoredModules.Count != 0)
            {
                StringBuilder unfiltered = new StringBuilder();
                WriteConfigNode(unfiltered, cfg, 0);
                ValidateWeldAnimationConfig(unfiltered.ToString(), sources, removeFunctionality);
                ApplyUserIgnoredWeldModules(cfg, ignoredModules);
            }
            StringBuilder text = new StringBuilder();
            WriteConfigNode(text, cfg, 0);
            return AddWeldReport(text.ToString(), plan);
        }
    }
}
