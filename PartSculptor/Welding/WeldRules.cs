using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PartSculptor
{
    // Loaded after ModuleManager. Handler names select known code, never reflected types.
    internal sealed class WeldRule
    {
        internal string Module, Handler, Selector, MatchValue;
        internal string Label => Selector == "module" ? Module : Selector + " = " + MatchValue;
        internal Regex Pattern;
        internal string ConfigKey, ConfigValue;
        internal bool IsPartSelector => Selector == "path" || Selector == "partName" ||
            Selector == "partNamePattern" || Selector == "partClass" || Selector == "partConfig";

        private bool MatchesPartClass(Part part)
        {
            if (part == null)
            {
                return false;
            }

            for (var type = part.GetType(); type != null && typeof(Part).IsAssignableFrom(type); type = type.BaseType)
            {
                if (string.Equals(type.Name, MatchValue, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(type.FullName, MatchValue, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        // Part rules use the loaded part definition, not a module's name or
        // the manually edited output PART. Match the prefab class as well.
        internal bool MatchesPart(Part part)
        {
            if (part == null || !IsPartSelector)
            {
                return false;
            }

            var info = part.partInfo;
            var config = info?.partConfig;
            string name = info == null ? part.name : info.name;
            switch (Selector)
            {
                case "partName":
                    return string.Equals(name, MatchValue, StringComparison.OrdinalIgnoreCase);
                case "partNamePattern":
                    return !string.IsNullOrEmpty(name) && Pattern.IsMatch(name);
                case "partClass":
                    return MatchesPartClass(part) || (info != null && MatchesPartClass(info.partPrefab));
                case "partConfig":
                    return config != null && config.GetValues(ConfigKey).Any(value =>
                        string.Equals((value ?? "").Trim(), ConfigValue, StringComparison.OrdinalIgnoreCase));
                case "path":
                    return info != null && (MatchesPath(info.partUrl) || MatchesPath(info.configFileFullName) ||
                        (config != null && config.GetNodes("MODEL").Any(m => MatchesPath(m.GetValue("model")))));
                default:
                    return false;
            }
        }

        internal bool SameSelector(WeldRule other)
        {
            return Selector == other.Selector && (Selector == "partConfig" ?
                ConfigKey == other.ConfigKey && string.Equals(ConfigValue, other.ConfigValue, StringComparison.OrdinalIgnoreCase) :
                string.Equals(MatchValue, other.MatchValue, StringComparison.OrdinalIgnoreCase));
        }

        internal bool MatchesType(Type type)
        {
            if (type == null)
            {
                return false;
            }

            if (Action == WeldModuleAction.Exclude && (Selector == "namespace" || Selector == "modulePattern"))
            {
                for (; type != null && type != typeof(PartModule); type = type.BaseType)
                {
                    if (Selector == "modulePattern" ? MatchesName(type.Name) : MatchesNamespace(type))
                    {
                        return true;
                    }
                }

                return false;
            }
            if (Selector == "namespace")
            {
                return MatchesNamespace(type);
            }

            if (Selector == "baseClass" || (Selector == "module" && (Action == WeldModuleAction.Exclude ||
                (Action == WeldModuleAction.VisualOnly && (Handler == "Separator" || Handler == "Compound")))))
            {
                for (; type != null; type = type.BaseType)
                {
                    if (string.Equals(type.Name, MatchValue, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(type.FullName, MatchValue, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private bool MatchesNamespace(Type type)
        {
            string ns = type.Namespace ?? "";
            return ns.Equals(MatchValue, StringComparison.OrdinalIgnoreCase) ||
                ns.StartsWith(MatchValue + ".", StringComparison.OrdinalIgnoreCase);
        }

        internal bool MatchesName(string name)
        {
            return string.IsNullOrEmpty(name)
                ? false
                : Selector == "module"
                ? string.Equals(Module, name, Action == WeldModuleAction.Exclude ?
                    StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
                : Selector == "modulePattern" && Pattern.IsMatch(name);
        }

        internal static string NormalizePath(string path)
        {
            return string.Join("/", (path ?? "").Replace('\\', '/').Split(new[] { '/' },
                StringSplitOptions.RemoveEmptyEntries));
        }

        internal bool MatchesPath(string path)
        {
            // Whole directory segments, including the root folder. Never match
            // Foo against FooBar or a filename containing Foo.
            string normalized = NormalizePath(path);
            int last = normalized.LastIndexOf('/');
            if (last < 0)
            {
                return false;
            }

            string directory = "/" + normalized.Substring(0, last) + "/";
            return directory.IndexOf("/" + MatchValue + "/", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        internal WeldModuleAction Action;
        internal bool Warn, PreserveAsComment, Mandatory;
        internal bool MandatoryOmission => Mandatory && (FilterSource || CommentJettison);
        internal bool CommentJettison => Module == "ModuleJettison" && Action == WeldModuleAction.Remove;
        // Variant and GlowStrip always bake. Conditional B9 baking must leave
        // resource-only subtypes available to the fuel processor.
        internal bool UnconditionalBake => Action == WeldModuleAction.Bake &&
            (Handler == null || Handler == "Variant" || Handler == "GlowStrip");
        internal bool FilterSource => Action == WeldModuleAction.Ignore ||
            (Action == WeldModuleAction.Remove && !CommentJettison) || UnconditionalBake;
        internal int? Maximum;
        internal readonly Dictionary<string, bool> BooleanOptions = new Dictionary<string, bool>(StringComparer.Ordinal);

        internal static WeldRule Parse(ConfigNode node)
        {
            string[] selectors = new[] { "module", "modulePattern", "baseClass", "namespace", "path",
                "partName", "partNamePattern", "partClass", "partConfig" };
            foreach (string key in selectors.Concat(new[] { "action", "handler", "warn", "maximum", "preserveAsComment", "mandatory" }))
            {
                if (node.GetValues(key).Length > 1)
                {
                    throw new FormatException("Repeated " + key);
                }
            }

            string[] supplied = selectors.Where(node.HasValue).ToArray();
            if (supplied.Length != 1)
            {
                throw new FormatException("Specify exactly one matching setting.");
            }

            string selector = supplied[0];
            string value = (node.GetValue(selector) ?? "").Trim();
            if (selector == "path")
            {
                value = NormalizePath(value);
            }

            if (value.Length == 0)
            {
                throw new FormatException("Empty " + selector);
            }

            string module = selector == "module" ? value : null;
            string action = (node.GetValue("action") ?? "").Trim();
            WeldRule rule = new WeldRule { Module = module, Selector = selector, MatchValue = value };
            if (selector == "partConfig")
            {
                // Match a literal top-level PART key and value separated by a
                // colon. Do not interpret a nested MODULE or patch expression.
                int colon = value.IndexOf(':');
                if (colon <= 0 || colon == value.Length - 1)
                {
                    throw new FormatException("partConfig requires key:value.");
                }

                rule.ConfigKey = value.Substring(0, colon).Trim();
                rule.ConfigValue = value.Substring(colon + 1).Trim();
                if (rule.ConfigKey.Length == 0 || rule.ConfigValue.Length == 0 ||
                    !Regex.IsMatch(rule.ConfigKey, @"^[A-Za-z_][A-Za-z0-9_.-]*$"))
                {
                    throw new FormatException("partConfig requires a literal key and nonempty value.");
                }

                rule.MatchValue = rule.ConfigKey + ":" + rule.ConfigValue;
            }
            if (selector == "modulePattern" || selector == "partNamePattern")
            {
                rule.Pattern = new Regex("\\A" + Regex.Escape(value).Replace("\\*", ".*").Replace("\\?", ".") + "\\z", 
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }

            switch (action.ToLowerInvariant())
            {
                case "ignore":
                    rule.Action = WeldModuleAction.Ignore;
                    break;
                case "retain":
                    rule.Action = WeldModuleAction.Retain;
                    break;
                case "merge":
                    rule.Action = WeldModuleAction.Merge;
                    break;
                case "remove":
                    rule.Action = WeldModuleAction.Remove;
                    break;
                case "bake":
                    rule.Action = WeldModuleAction.Bake;
                    break;
                case "convert":
                    rule.Action = WeldModuleAction.Convert;
                    break;
                case "visualonly":
                    rule.Action = WeldModuleAction.VisualOnly;
                    break;
                case "exclude":
                    rule.Action = WeldModuleAction.Exclude;
                    break;
                case "block":
                    rule.Action = WeldModuleAction.Blocked;
                    break;
                default:
                    throw new FormatException("Expected Ignore, Remove, Bake, Retain, Merge, Convert, VisualOnly, Exclude or Block");
            }
            if (selector == "path" && rule.Action != WeldModuleAction.Exclude)
            {
                throw new FormatException("path requires Exclude because it identifies an entire part.");
            }

            if (rule.IsPartSelector && rule.Action != WeldModuleAction.Exclude && rule.Action != WeldModuleAction.VisualOnly)
            {
                throw new FormatException("Part selectors require Exclude or VisualOnly.");
            }

            if (rule.IsPartSelector && (node.HasValue("maximum") || node.HasValue("mandatory") || node.HasValue("preserveAsComment")))
            {
                throw new FormatException("maximum, mandatory and preserveAsComment apply to module rules.");
            }

            if (node.HasValue("mandatory") && !bool.TryParse(node.GetValue("mandatory"), out rule.Mandatory))
            {
                throw new FormatException("Expected true or false for mandatory");
            }

            rule.Warn = rule.Action != WeldModuleAction.Ignore;
            rule.PreserveAsComment = module == "ModuleJettison" && rule.Action == WeldModuleAction.Remove;
            if (node.HasValue("preserveAsComment") && (rule.Action != WeldModuleAction.Remove ||
                !bool.TryParse(node.GetValue("preserveAsComment"), out rule.PreserveAsComment)))
            {
                throw new FormatException("preserveAsComment requires Remove and a boolean value");
            }

            if (node.HasValue("warn") && !bool.TryParse(node.GetValue("warn"), out rule.Warn))
            {
                throw new FormatException("Expected true or false for warn");
            }

            if (node.HasValue("maximum"))
            {
                int maximum;
                if (!int.TryParse(node.GetValue("maximum"), NumberStyles.Integer, CultureInfo.InvariantCulture, out maximum) || maximum < 0)
                {
                    throw new FormatException("Expected a nonnegative integer for maximum");
                }

                rule.Maximum = maximum;
            }
            string handler = (node.GetValue("handler") ?? "").Trim();
            WeldHandlerRegistry.Resolve(rule, handler);
            WeldHandlerRegistry.ReadOptions(rule, node);
            return rule;
        }
    }

    internal static class WeldRules
    {
        private static readonly Dictionary<string, WeldRule> rules = new Dictionary<string, WeldRule>(StringComparer.Ordinal);
        private static readonly List<WeldRule> patterns = new List<WeldRule>();
        private static WeldRule[] exclusions = new WeldRule[0];
        private static WeldRule[] separatorRules = new WeldRule[0];
        private static WeldRule[] visualRules = new WeldRule[0];
        private static WeldRule[] compoundRules = new WeldRule[0];
        private static WeldRule[] controlSurfaceRules = new WeldRule[0];
        private static WeldRule[] allRules = new WeldRule[0];
        private static Dictionary<string, List<Type>> moduleTypes;
        private static readonly Dictionary<string, WeldRule> resolved = new Dictionary<string, WeldRule>(StringComparer.Ordinal);
        private static readonly Dictionary<string, WeldRule> inheritedControllers =
            new Dictionary<string, WeldRule>(StringComparer.OrdinalIgnoreCase);
        private static bool needsTypes;
        private static bool loaded, warnFiltered;

        private static void Load()
        {
            if (loaded || GameDatabase.Instance == null || !GameDatabase.Instance.IsReady())
            {
                return;
            }

            foreach (var node in PartSculptorRuleConfig.Nodes("WELD_RULES"))
            {
                try
                {
                    var rule = WeldRule.Parse(node);
                    if (rule.Selector == "module")
                    {
                        if (rules.ContainsKey(rule.Module))
                        {
                            UnityEngine.Debug.LogWarning("PartSculptor: Replacing duplicate weld rule for " + rule.Label);
                        }

                        rules[rule.Module] = rule;
                    }
                    else
                    {
                        if (patterns.RemoveAll(r => r.SameSelector(rule)) > 0)
                        {
                            UnityEngine.Debug.LogWarning("PartSculptor: Replacing duplicate weld rule for " + rule.Label);
                        }

                        patterns.Add(rule);
                    }
                }
                catch (FormatException ex)
                {
                    UnityEngine.Debug.LogWarning("PartSculptor: Skipping weld rule for " +
                        (node.GetValue("module") ?? node.GetValue("modulePattern") ?? node.GetValue("baseClass") ??
                         node.GetValue("namespace") ?? node.GetValue("path") ?? node.GetValue("partName") ??
                         node.GetValue("partNamePattern") ?? node.GetValue("partClass") ?? node.GetValue("partConfig") ?? "(missing)") + ": " + ex.Message);
                }
            }
            allRules = rules.Values.Concat(patterns).ToArray();
            exclusions = allRules.Where(r => r.Action == WeldModuleAction.Exclude).ToArray();
            separatorRules = allRules.Where(r => r.Action == WeldModuleAction.VisualOnly && r.Handler == "Separator").ToArray();
            visualRules = allRules.Where(r => r.Action == WeldModuleAction.VisualOnly && r.Handler == null).ToArray();
            compoundRules = allRules.Where(r => r.Action == WeldModuleAction.VisualOnly && r.Handler == "Compound").ToArray();
            controlSurfaceRules = allRules.Where(r => r.Handler == "ControlSurface").ToArray();
            foreach (var rule in rules.Values)
            {
                if (rule.Handler == "Wheel" || rule.Handler == "Parachute" || rule.Handler == "Compound")
                {
                    inheritedControllers[rule.Module] = rule;
                }
            }

            needsTypes = inheritedControllers.Count != 0 || patterns.Any(r => r.Handler == "Wheel") || separatorRules.Length != 0 || exclusions.Length != 0 ||
                patterns.Any(r => r.Selector == "baseClass" || r.Selector == "namespace");
            warnFiltered = allRules.Any(r => r.FilterSource && r.Warn);
            loaded = true;
        }

        // Resolve configured module names without requiring a live instance.
        // The assembly index is built only if a type-based selector is configured.
        private static IEnumerable<Type> TypesFor(string name)
        {
            if (!needsTypes || string.IsNullOrEmpty(name))
            {
                return Enumerable.Empty<Type>();
            }

            if (moduleTypes == null)
            {
                moduleTypes = new Dictionary<string, List<Type>>(StringComparer.OrdinalIgnoreCase);
                foreach (var loadedAssembly in AssemblyLoader.loadedAssemblies)
                {
                    if (loadedAssembly.assembly == null)
                    {
                        continue;
                    }

                    Type[] types;
                    try
                    {
                        types = loadedAssembly.assembly.GetTypes();
                    }
                    catch (System.Reflection.ReflectionTypeLoadException ex) { types = ex.Types; }
                    catch (Exception) { continue; }
                    foreach (var type in types)
                    {
                        if (type != null && typeof(PartModule).IsAssignableFrom(type))
                        {
                            foreach (string key in new[] { type.Name, type.FullName }.Where(n => !string.IsNullOrEmpty(n)).Distinct())
                            {
                                List<Type> matches;
                                if (!moduleTypes.TryGetValue(key, out matches))
                                {
                                    moduleTypes.Add(key, matches = new List<Type>());
                                }

                                matches.Add(type);
                            }
                        }
                    }
                }
            }
            List<Type> result;
            return moduleTypes.TryGetValue(name, out result) ? result : Enumerable.Empty<Type>();
        }

        private static bool Matches(WeldRule rule, string name, Type runtimeType = null)
        {
            if (rule.IsPartSelector)
            {
                return false;
            }

            return rule.MatchesName(name)
                ? true
                : rule.Selector == "modulePattern" && rule.Action == WeldModuleAction.Exclude
                ? runtimeType != null ? rule.MatchesType(runtimeType) : TypesFor(name).Any(rule.MatchesType)
                : (rule.Selector == "namespace" || rule.Selector == "baseClass" ||
                rule.Selector == "module" && (rule.Action == WeldModuleAction.Exclude ||
                    (rule.Action == WeldModuleAction.VisualOnly && (rule.Handler == "Separator" || rule.Handler == "Compound")))) && (runtimeType != null ? rule.MatchesType(runtimeType) : TypesFor(name).Any(rule.MatchesType));
        }

        // Whole-part exclusions are independent of the module handling rule.
        // Test the loaded model/config before the connectivity and static-weld checks.
        internal static string ExcludedModule(Part part)
        {
            Load();
            return MatchPart(part, exclusions);
        }

        internal static bool IsSeparator(Part part)
        {
            Load();
            return MatchPart(part, separatorRules) != null;
        }

        // Include prefab controllers for compound parts, as well as their
        // independently configured part-level fallback rules.
        internal static bool IsCompound(Part part)
        {
            Load();
            return MatchPart(part, compoundRules) != null;
        }

        internal static string VisualOnlyReason(Part part)
        {
            Load();
            return MatchPart(part, visualRules);
        }

        internal static string VisualOnlyReason(Part part, out bool warn)
        {
            Load();
            WeldRule rule;
            string reason = MatchPart(part, visualRules, out rule);
            warn = rule != null && rule.Warn && WeldSettings.WarnModuleNotices;
            return reason;
        }

        internal static bool IsVisualOnlyModule(string name)
        {
            Load();
            return separatorRules.Any(r => Matches(r, name)) || visualRules.Any(r => Matches(r, name));
        }

        // Rules are immutable after loading. Cache both hits and misses without
        // retaining parts or their mutable configurations.
        private static readonly Dictionary<Tuple<WeldRule[], string, Type>, WeldRule> partMatches =
            new Dictionary<Tuple<WeldRule[], string, Type>, WeldRule>();

        private static WeldRule MatchModule(WeldRule[] candidates, string name, Type runtime = null)
        {
            Tuple<WeldRule[], string, Type> key = Tuple.Create(candidates, name, runtime);
            WeldRule match;
            if (!partMatches.TryGetValue(key, out match))
            {
                if (candidates == compoundRules)
                {
                    // Preserve exact module overrides and inherited controller
                    // resolution for compound controllers, independently of
                    // the part selectors that may still identify the part.
                    var rule = Find(name);
                    if (rule == null && runtime != null)
                    {
                        rule = Find(runtime.Name) ?? InheritedController(runtime);
                    }

                    match = rule?.Handler == "Compound" ? rule : null;
                }
                else
                {
                    match = candidates.FirstOrDefault(r => Matches(r, name, runtime));
                }

                partMatches[key] = match;
            }
            return match;
        }

        private static string MatchPart(Part part, WeldRule[] candidates)
        {
            WeldRule match;
            return MatchPart(part, candidates, out match);
        }

        private static string MatchPart(Part part, WeldRule[] candidates, out WeldRule matched)
        {
            matched = null;
            if (part == null || candidates.Length == 0)
            {
                return null;
            }
            // Check part selectors separately so they can never be mistaken
            // for a module rule, including in previews and module limits.
            foreach (var rule in candidates)
            {
                if (rule.IsPartSelector && rule.MatchesPart(part))
                {
                    matched = rule;
                    return rule.Label;
                }
            }

            var info = part.partInfo;
            var matchParts = candidates == compoundRules && info != null && info.partPrefab != null && info.partPrefab != part
                ? new[] { part, info.partPrefab } : new[] { part };
            foreach (var candidate in matchParts)
            {
                if (candidate.Modules != null)
                {
                    foreach (var module in candidate.Modules)
                    {
                        if (module == null)
                        {
                            continue;
                        }

                        string name = (module.moduleName ?? "").Trim();
                        var match = MatchModule(candidates, name, module.GetType());
                        if (match != null)
                        {
                            matched = match;
                            return name + " (" + match.Label + ")";
                        }
                    }
                }
            }

            if (info == null)
            {
                return null;
            }

            var config = info.partConfig;
            if (config != null)
            {
                foreach (ConfigNode node in config.nodes)
                {
                    if (node.name != "MODULE" && !node.name.StartsWith("MODULE:", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    foreach (string value in node.GetValues("name"))
                    {
                        string name = (value ?? "").Trim();
                        var match = MatchModule(candidates, name);
                        if (match != null)
                        {
                            matched = match;
                            return name + " (" + match.Label + ")";
                        }
                    }
                }
            }

            return null;
        }

        internal static WeldRule Find(string name)
        {
            Load();
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            WeldRule rule;
            if (rules.TryGetValue(name, out rule))
            {
                return rule;
            }

            if (resolved.TryGetValue(name, out rule))
            {
                return rule;
            }
            // Exact rules override broad module rules. For overlapping broad
            // selectors, the last valid rule in database order wins.
            rule = patterns.LastOrDefault(r => Matches(r, name));
            if (rule == null)
            {
                // Match inherited controllers even when only a config is available.
                WeldRule exact;
                if (inheritedControllers.TryGetValue(name, out exact) && exact.Handler != "Parachute")
                {
                    rule = exact;
                }
                else
                {
                    foreach (var type in TypesFor(name))
                    {
                        rule = InheritedController(type);
                        if (rule != null)
                        {
                            break;
                        }
                    }
                }
            }
            if (loaded)
            {
                resolved[name] = rule;
            }

            return rule;
        }

        private static WeldRule InheritedController(Type type)
        {
            for (; type != null && type != typeof(PartModule); type = type.BaseType)
            {
                WeldRule rule;
                if (inheritedControllers.TryGetValue(type.Name, out rule))
                {
                    return rule;
                }

                string typeName = type.Name;
                rule = patterns.LastOrDefault(r => r.Handler == "Wheel" && r.MatchesName(typeName));
                if (rule != null)
                {
                    return rule;
                }
            }
            return null;
        }

        private static readonly Dictionary<Type, WeldRule> liveControllers = new Dictionary<Type, WeldRule>();

        internal static string Controller(PartModule module)
        {
            if (module == null)
            {
                return null;
            }

            var rule = Find(module.moduleName);
            if (rule != null)
            {
                return rule.Handler;
            }
            // A live module can use an alias absent from the assembly name index.
            var type = module.GetType();
            if (!liveControllers.TryGetValue(type, out rule))
            {
                rule = Find(type.Name) ?? InheritedController(type);
                if (loaded)
                {
                    liveControllers[type] = rule;
                }
            }
            return rule?.Handler;
        }

        internal static bool IsEngine(string name) => Find(name)?.Handler == "Engine";
        internal static bool IsGimbal(string name) => Find(name)?.Handler == "Gimbal";
        internal static bool IsRcs(string name) => Find(name)?.Handler == "RCS";
        internal static bool IsRcsAnimation(string name) => Find(name)?.Handler == "RCSAnimation";

        internal static bool IsAnimation(string name) => Find(name)?.Handler == "Animation";
        internal static bool IsAnimationGroup(string name) => Find(name)?.Handler == "AnimationGroup";
        internal static bool IsDocking(string name) => Find(name)?.Handler == "Docking";
        internal static bool IsLight(string name) => Find(name)?.Handler == "Light";
        internal static bool IsCargoBay(string name) => Find(name)?.Handler == "CargoBay";
        internal static bool IsSeat(string name) => Find(name)?.Handler == "Seat";
        internal static bool IsDrill(string name) => Find(name)?.Handler == "Drill";
        internal static bool IsFuelSwitch(string name) => Find(name)?.Handler == "FuelSwitch";
        internal static bool IsB9PartSwitch(string name) => Find(name)?.Handler == "B9PartSwitch";
        internal static bool IsInventory(string name) => Find(name)?.Handler == "Inventory";
        internal static bool IsVariant(string name) => Find(name)?.Handler == "Variant";
        internal static bool IsSurfaceFX(string name) => Find(name)?.Handler == "SurfaceFX";
        internal static bool IsGlowStrip(string name) => Find(name)?.Handler == "GlowStrip";
        internal static bool WarnGlowStrip(string name) => IsGlowStrip(name) && Warn(name);

        internal static bool IsSolar(string name) => Find(name)?.Handler == "SolarPanel";
        internal static bool IsSolarController(PartModule module) => Controller(module) == "SolarPanel";
        internal static bool IsWheel(string name) => Find(name)?.Handler == "Wheel";

        internal static bool WarnFiltered
        {
            get
            {
                Load();
                return WeldSettings.WarnModuleNotices && WeldSettings.WarnFilteredModules && warnFiltered;
            }
        }
        // The UI selects the stock inventory group, and the writer emits its
        // known stock schema. Dispatch everywhere else uses the resolved handler.
        internal const string InventoryModuleName = nameof(ModuleInventoryPart);
        internal static bool MergeInventory => IsInventory(InventoryModuleName) &&
            WeldHandlerRegistry.BoolOption(Find(InventoryModuleName), "Inventory", "defaultMerge");

        internal static bool AllowSolarFreeze =>
            WeldHandlerRegistry.BoolOption(Find(nameof(ModuleDeployableSolarPanel)), "SolarPanel", "allowFreeze");
        internal static bool AllowEmptyRcsAnimation(string name)
        {
            var rule = Find(name);
            return WeldHandlerRegistry.BoolOption(rule, "RCS", "allowEmptyAnimation") ||
                WeldHandlerRegistry.BoolOption(rule, "RCSAnimation", "allowEmptyAnimation");
        }
        internal static bool AllowMissingLightAnimationFallback(string name) =>
            WeldHandlerRegistry.BoolOption(Find(name), "Light", "allowMissingAnimationFallback");
        internal static bool FilterSource(string name)
        {
            var rule = Find(name);
            return rule?.FilterSource == true;
        }
        internal static bool RemovesJettison(string name) =>
            Find(name)?.CommentJettison == true;
        internal static bool PreserveJettison => Find("ModuleJettison")?.PreserveAsComment == true;
        internal static bool StripFromPreview(string name)
        {
            // The output marker is owned by the writer. Jettison comments are emitted separately.
            if (name == "Welded" || RemovesJettison(name))
            {
                return false;
            }

            var rule = Find(name);
            return rule?.MandatoryOmission == true && rule.Action != WeldModuleAction.Bake;
        }
        internal static string WarningReason(string name)
        {
            switch (Find(name).Action)
            {
                case WeldModuleAction.Bake:
                    return "Current appearance baked by Rules.cfg";
                case WeldModuleAction.Remove:
                    return "Removed by Rules.cfg";
                default:
                    return "Ignored by Rules.cfg";
            }
        }
        // Recognition is a policy decision, independent of processor dispatch.
        // A conditional Bake rule can retain an eligible controller (e.g. B9).
        internal static bool HasExplicitSupport(string name)
        {
            var rule = Find(name);
            return rule != null && (rule.Action == WeldModuleAction.Retain ||
                rule.Action == WeldModuleAction.Merge || rule.Action == WeldModuleAction.Convert ||
                (rule.Action == WeldModuleAction.Bake && !rule.UnconditionalBake));
        }

        internal static bool Warn(string name) => Find(name)?.Warn ?? true;

        // Ordinary notices share one policy. Validation never uses this gate.
        internal static bool WarnModule(string name) => !string.IsNullOrEmpty(name) &&
            Warn(name) && !PartSculptorWhiteBlacklist.IgnoreModule(name);

        // Dedicated notices already explain these omissions; do not also report
        // them as generic unmapped live controllers.
        internal static bool WarnUnmapped(string name) => WarnModule(name) &&
            !FilterSource(name) && !RemovesJettison(name) &&
            Find(name)?.Handler != "Compound" && Find(name)?.Handler != "Inventory";

        // General notices are optional; WarnModule remains the original metadata
        // gate for red review rows and risk/feature detection.
        internal static bool WarnNotice(string name) => WeldSettings.WarnModuleNotices && WarnModule(name);

        internal static bool WarnUnsupported(string name) => WeldSettings.WarnUnsupportedModules &&
            WarnNotice(name) && !HasExplicitSupport(name);

        internal static bool WarnFilteredModule(string name) => WeldSettings.WarnModuleNotices &&
            WeldSettings.WarnFilteredModules && FilterSource(name) && Warn(name) &&
            !PartSculptorWhiteBlacklist.LegacyIgnoredModule(name) && !IsGlowStrip(name);

        // These are the supported stock and converted runtime schemas, not
        // independent policy lists. The handler selects all processing.
        internal const string ControlSurfaceSourceName = nameof(ModuleControlSurface);
        internal const string ControlSurfaceOutputName = nameof(ModuleWeldedControlSurface);
        internal static bool IsControlSurfaceSchema(string name) =>
            name == ControlSurfaceSourceName || name == ControlSurfaceOutputName;
        internal static bool IsControlSurfaceName(string name) => Find(name)?.Handler == "ControlSurface";
        internal static bool IsControlSurfaceController(PartModule module) =>
            module != null && IsControlSurfaceName(module.moduleName);
        internal static bool IsControlSurfaceGroup(string name) =>
            IsControlSurfaceSchema(name) || IsControlSurfaceName(name);
        internal static IEnumerable<string> ControlSurfaceGroupNames()
        {
            Load();
            return controlSurfaceRules.Select(r => r.Module).Concat(new[] { ControlSurfaceSourceName, ControlSurfaceOutputName }).Distinct();
        }

        // Count emitted definitions after exclusion and consolidation. A
        // converted and a stock surface share the same compatibility limit.
        private static string LimitName(string name) => IsControlSurfaceGroup(name) ? ControlSurfaceSourceName : name;

        // Early selection checks are safe for control surfaces because each retained
        // controller produces one output definition. Other limits are checked after merging.
        internal static string ControlSurfaceLimitError(int count)
        {
            Load();
            var rule = controlSurfaceRules.FirstOrDefault(r => r.Maximum.HasValue && count > r.Maximum.Value);
            return rule == null ? null : LimitMessage(rule, count);
        }

        internal static void ValidateLimits(WeldPlan plan)
        {
            Load();
            List<WeldModulePlan> outputs = plan.Modules.Where(m => m.Owner.Included && m.ProducesModule && m.OutputConfig != null).ToList();
            foreach (var item in plan.Modules.Where(m => m.Owner.Included && m.ProducesModule && m.OutputConfig != null))
            {
                var rule = Find(item.ModuleName);
                if (rule?.Handler == "ControlSurface" && item.OutputConfig.GetValue("name") != ControlSurfaceOutputName)
                {
                    plan.AddDiagnostic(new WeldDiagnostic
                    {
                        Code = "RULE003",
                        Severity = WeldSeverity.Error,
                        Part = item.Owner,
                        Module = item,
                        ModuleName = item.ModuleName,
                        Message = "Missing welded control surface conversion."
                    });
                }
            }
            foreach (var rule in allRules.Where(r => r.Maximum.HasValue))
            {
                List<WeldModulePlan> matches = outputs.Where(m => MatchesLimit(rule, m.OutputConfig.GetValue("name"))).ToList();
                if (matches.Count <= rule.Maximum.Value)
                {
                    continue;
                }

                WeldDiagnostic issue = new WeldDiagnostic
                {
                    Code = "RULE001",
                    Severity = WeldSeverity.Error,
                    ModuleName = rule.Module ?? rule.Label,
                    Message = LimitMessage(rule, matches.Count),
                    CanIgnoreModule = true,
                    SuggestedAction = "Ignore surplus instances or deselect their source parts."
                };
                issue.AffectedModules.AddRange(matches);
                issue.AffectedParts.AddRange(matches.Select(m => m.Owner).Distinct());
                issue.CanDeselectPart = issue.AffectedParts.Any(p => !p.IsReferencePart);
                plan.AddDiagnostic(issue);
            }
        }

        private static string LimitMessage(WeldRule rule, int count) =>
            rule.Label + " exceeds the Rules.cfg limit of " + rule.Maximum + " (" + count + " output modules).";

        private static bool MatchesLimit(WeldRule rule, string outputName)
        {
            return rule.Selector == "module" ? LimitName(rule.Module) == LimitName(outputName) : Matches(rule, outputName);
        }

        internal static void ValidateLimits(IEnumerable<ConfigNode> modules)
        {
            Load();
            foreach (string name in modules.SelectMany(m => m.GetValues("name")))
            {
                var rule = Find(name);
                if (exclusions.Any(r => Matches(r, name)))
                {
                    throw new InvalidOperationException(name + " is excluded by Rules.cfg.");
                }
                // The unconverted stock schema cannot use a welded part's
                // aerodynamic frame, even when a rule was accidentally removed.
                if (name == ControlSurfaceSourceName)
                {
                    throw new InvalidOperationException(name + " requires its converted weld definition.");
                }

                if (rule == null)
                {
                    continue;
                }

                if (rule.Action == WeldModuleAction.Blocked)
                {
                    throw new InvalidOperationException(name + " is blocked by Rules.cfg.");
                }

                if (rule.Action == WeldModuleAction.Convert)
                {
                    throw new InvalidOperationException(name + " requires its converted weld definition.");
                }
            }
            List<ConfigNode> outputs = modules.ToList();
            foreach (var rule in allRules.Where(r => r.Maximum.HasValue))
            {
                int count = outputs.Count(m => m.GetValues("name").Any(n => MatchesLimit(rule, n)));
                if (count > rule.Maximum.Value)
                {
                    throw new InvalidOperationException(LimitMessage(rule, count));
                }
            }
        }
    }
}
