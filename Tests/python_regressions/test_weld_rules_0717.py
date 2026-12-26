"""Check shipped KSP nodes and integration with the production weld paths."""
import re
import unittest
from weld_sources import ROOT, FILES, method

RULES = (ROOT / 'Welding/WeldRules.cs').read_text()
REGISTRY = (ROOT / 'Welding/WeldHandlerRegistry.cs').read_text()
BUILDER = (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()
VALIDATOR = (ROOT / 'Welding/WeldPlanValidator.cs').read_text()
CFG = (ROOT.parent / 'GameData/PartSculptor/Rules.cfg').read_text()


class WeldRules717(unittest.TestCase):
    def test_mandatory_rule_priority(self):
        self.assertIn('bool.TryParse(node.GetValue("mandatory"), out rule.Mandatory)', RULES)
        self.assertIn('MandatoryOmission => Mandatory && (FilterSource || CommentJettison)', RULES)
        policy = method(BUILDER, 'static void ApplyModuleExclusions(')
        decision = policy.index('rule?.MandatoryOmission == true')
        self.assertLess(policy.index('WeldModuleAction.Blocked'), decision)
        self.assertLess(decision, policy.index('session.RemoveFunctionality'))
        self.assertIn('Decide(item, WeldModuleRule.Compatibility, rule.Action,', policy)
        self.assertNotIn('MandatoryWeldOmission', FILES['WeldModuleProcessor'])

    def test_rule_driven_preview_cleanup(self):
        strip = method(RULES, 'static bool StripFromPreview(')
        self.assertIn('rule?.MandatoryOmission == true', strip)
        self.assertIn('name == "Welded" || RemovesJettison(name)', strip)
        processor = FILES['WeldModuleProcessor']
        self.assertIn('WeldRules.StripFromPreview(name)', processor)
        self.assertNotIn('"ModuleCargoPart"', processor)
        self.assertNotIn('"ModulePartInfo"', processor)
        self.assertIn('Any(WeldRules.StripFromPreview)', FILES['WeldConfigWriter'])

    def test_shipped_database_nodes(self):
        source = re.sub(r'//.*', '', CFG)
        blocks = re.findall(r'WELD_RULES\s*\{([^{}]+)\}', source)
        self.assertEqual(len(blocks), 114)
        parsed = {}
        for block in blocks:
            fields = dict(line.strip().split(' = ') for line in block.splitlines() if line.strip())
            if 'module' not in fields:
                if any(k in fields for k in ('partClass', 'partName', 'partNamePattern', 'partConfig')):
                    self.assertEqual(fields.pop('action'), 'VisualOnly')
                    self.assertEqual(fields.pop('handler'), 'Compound')
                    self.assertEqual(len(fields), 1)
                    continue
                if 'handler' in fields:
                    self.assertEqual(fields.pop('action'), 'Retain')
                    self.assertIn(fields.pop('handler'), ('Wheel', 'Deployable'))
                else:
                    self.assertEqual(fields.pop('action'), 'Exclude')
                self.assertEqual(len(fields), 1)
                continue
            parsed[fields.pop('module')] = fields
        self.assertEqual(len(parsed), 79)
        mandatory = {name for name, fields in parsed.items() if fields.pop("mandatory", None) == "true"}
        self.assertEqual(mandatory, {"Welded", "ModuleJettison", "ModulePartInfo", "ModuleCargoPart", "GlowStripX"})
        self.assertEqual(parsed['ModuleTestSubject'], {'action': 'Retain'})
        general = {k:v['handler'] for k,v in parsed.items() if v['action'] == 'Merge' and v.get('handler') != 'Inventory'}
        self.assertEqual(set(general), set("ModuleCommand ModuleSAS ModuleProbeControlPoint ModuleReactionWheel ModuleColorChanger ModuleScienceContainer ModuleDataTransmitter ModuleLiftingSurface FlagDecal FXModuleAnimateThrottle ModuleAlternator ModuleSystemHeatRadiator".split()))
        processor = FILES["WeldModuleProcessor"]
        registrations = {module:handler for handler,module in re.findall(r'AddMerge\(result, "(\w+)", "(\w+)"', REGISTRY)}
        self.assertEqual(general, registrations)
        self.assertNotIn("GeneralWeldMergeTypes", processor)
        self.assertNotIn("GeneralMergeHandler(", processor)
        for name in ('LaunchClamp', 'ModuleCargoPart', 'ModulePartInfoInPaw', 'ModuleDragModifier', 'ModuleTripLogger'):
            self.assertEqual(parsed[name], {'action': 'Ignore', 'warn': 'false'})
        self.assertEqual(parsed['ModuleInventoryPart'], {'action': 'Merge', 'handler': 'Inventory'})
        self.assertEqual(parsed['ModuleControlSurface'], {'action': 'Convert', 'handler': 'ControlSurface', 'maximum': '1'})
        self.assertEqual(parsed['ModuleJettison'], {'action': 'Remove', 'warn': 'true', 'preserveAsComment': 'true'})
        self.assertEqual(parsed['ModuleB9PartSwitch'], {'action': 'Bake', 'handler': 'B9PartSwitch', 'warn': 'true'})
        for name in ('TweakScale', 'ModulePartVariants', 'ModulePartSculptor', 'ExcludePartSculptor',
                     'FStextureSwitch2', 'FStextureSwitch', 'FSmeshSwitch', 'KSPTextureSwitch', 'GlowStripX'):
            self.assertEqual(parsed[name]['action'], 'Bake')
        for name in ('ModulePartInfo', 'Welded'):
            self.assertEqual(parsed[name]['action'], 'Remove')
        for name in ("ModuleDecouple", "ModuleAnchoredDecoupler", "ModuleDecouplerBase", "ModuleDynamicNodes"):
            self.assertEqual(parsed[name], {"action": "VisualOnly", "handler": "Separator"})
        self.assertIn('Welding\\WeldRules.cs', (ROOT/'PartSculptor.csproj').read_text())

    def test_loader_and_validation(self):
        load = method(RULES, 'static void Load(')
        self.assertLess(load.index('IsReady()'), load.index('PartSculptorRuleConfig.Nodes("WELD_RULES")'))
        self.assertLess(load.index('WeldRule.Parse(node)'), load.index('rules[rule.Module] = rule'))
        for token in ('catch (FormatException', 'Log.Warning', 'loaded = true'):
            self.assertIn(token, load)
        for token in ('maximum < 0', 'bool.TryParse', 'node.GetValues(key).Length > 1',
                      'WeldHandlerRegistry.Resolve(rule, handler)'):
            self.assertIn(token, RULES)

    def test_ignored_slots_and_warning_selection(self):
        self.assertIn('WeldRules.FilterSource(moduleName)', (ROOT/'PartSculptorWhiteBlacklist.cs').read_text())
        self.assertIn('rule?.Action == WeldModuleAction.Ignore', BUILDER)
        self.assertIn('owner.Source.ExcludedSlots.Add(item.InstanceKey)', BUILDER)
        self.assertIn('WeldRules.FilterSource(name) && WeldRules.Warn(name)', FILES['WeldDiagnostics'])
        self.assertIn('!WeldRules.Warn(type)', FILES['WeldDiagnostics'])
        self.assertIn('WeldRules.Warn(type)', FILES['WeldDiagnostics'])

    def test_handlers_and_user_override(self):
        self.assertIn('WeldHandlerRegistry.BoolOption(Find(InventoryModuleName), "Inventory", "defaultMerge")', RULES)
        self.assertIn('(defaultInventory == "Rule" && WeldRules.MergeInventory)', (ROOT / 'Welding/WeldSettings.cs').read_text())
        self.assertIn('session.SumInventories = choice == 1;', FILES['WeldWindow'])
        self.assertIn('item.HandlerName = rule.Handler;', BUILDER)
        group = method(FILES['WeldModuleProcessor'], 'static void PlanGeneralWeldModules(')
        self.assertLess(group.index('WeldHandlerRegistry.MergeHandler(rule)'), group.index('GeneralWeldKey(module, handler)'))
        self.assertIn('handler.FinalizeDefinition?.Invoke(definition, group, sources, used)', group)
        self.assertIn('finalizeDefinition: WeldedPartExporter.ScopeWeldColorChanger', REGISTRY)

    def test_maximum_for_plan_preview_and_final(self):
        self.assertIn('WeldRules.ValidateLimits(plan)', VALIDATOR)
        self.assertIn('m.Owner.Included && m.ProducesModule', RULES)
        self.assertIn('issue.AffectedModules.AddRange(matches)', RULES)
        self.assertIn('IsControlSurfaceGroup(name) ? ControlSurfaceSourceName', RULES)
        self.assertIn('WeldRules.ValidateLimits(WeldConfigModules(cfg))', FILES['WeldValidator'])
        self.assertIn('ValidateIgnoredWeldModules(previewText)', FILES['WeldWindow'])
        self.assertIn('ValidateIgnoredWeldModules(configText)', FILES['WeldExporter'])

    def test_new_actions_and_block_precedence(self):
        for action in ('ignore', 'retain', 'remove', 'merge', 'convert', 'bake', 'visualonly', 'exclude', 'block'):
            self.assertIn('case "' + action + '":', RULES)
        policy = method(BUILDER, 'static void ApplyModuleExclusions(')
        block = policy.index('rule?.Action == WeldModuleAction.Blocked')
        self.assertLess(policy.index('if (!owner.Included)'), block)
        self.assertLess(block, policy.index('session.RemoveFunctionality'))
        self.assertLess(block, policy.index('WeldInstanceIgnores.IsTypeIgnored'))
        self.assertIn('Code = "RULE002", Severity = WeldSeverity.Error', policy)
        self.assertIn('rule.Action == WeldModuleAction.Blocked', RULES)
        self.assertIn('is blocked by Rules.cfg', RULES)

    def test_source_filters_and_handlers(self):
        self.assertIn('rule.Warn = rule.Action != WeldModuleAction.Ignore', RULES)
        self.assertIn('Action == WeldModuleAction.Bake &&', RULES)
        self.assertIn('Action == WeldModuleAction.Remove && !CommentJettison', RULES)
        self.assertIn('Exporter.IsBakedWeldModule(owner.Part, item.OriginalConfig)', BUILDER)
        self.assertIn('add("ControlSurface"', REGISTRY)
        self.assertIn('item.OutputConfig.GetValue("name") != ControlSurfaceOutputName', RULES)
        self.assertIn('definition.SetValue("name", WeldRules.ControlSurfaceOutputName', FILES['WeldTransformMapper'])
        self.assertIn('!PartSculptorWhiteBlacklist.IgnoreModule(m.moduleName)', FILES['WeldModuleProcessor'])
        self.assertIn('IsIgnoredWeldModule(pair.Value)', FILES['WeldModuleProcessor'])

    def test_comment_preservation_uses_original_slots(self):
        self.assertIn('preserveAsComment requires Remove', RULES)
        self.assertIn('bool hasJettison = WeldRules.PreserveJettison', FILES['WeldConfigWriter'])
        report = method(FILES['WeldDiagnostics'], 'static string WeldReport(')
        self.assertIn('m.OriginalModuleIndex >= 0', report)
        self.assertIn('WeldRules.Find(m.ModuleName)?.PreserveAsComment == true', report)
        self.assertIn('WeldJettisonDefinition(item.OriginalConfig)', report)
        self.assertIn('while ((line = reader.ReadLine()) != null) comment(line);', report)

    def test_selector_parsing_and_scope(self):
        parse = method(RULES, 'static WeldRule Parse(')
        for selector in ('module', 'modulePattern', 'baseClass', 'namespace', 'path'):
            self.assertIn('"' + selector + '"', parse)
        self.assertIn('supplied.Length != 1', parse)
        self.assertIn('Regex.Escape(value)', parse)
        self.assertIn('RegexOptions.IgnoreCase | RegexOptions.CultureInvariant', parse)
        self.assertIn('selector == "path" && rule.Action != WeldModuleAction.Exclude', parse)
        self.assertIn('Specialized handlers require an exact module name', REGISTRY)

    def test_type_index_and_precedence(self):
        match = method(RULES, 'internal bool MatchesType(')
        self.assertIn('type.BaseType', match)
        self.assertIn('type.FullName', match)
        self.assertIn('ns.StartsWith(MatchValue + "."', method(RULES, "bool MatchesNamespace("))
        types = method(RULES, 'static IEnumerable<Type> TypesFor(')
        self.assertIn('AssemblyLoader.loadedAssemblies', types)
        self.assertIn('typeof(PartModule).IsAssignableFrom(type)', types)
        find = method(RULES, 'internal static WeldRule Find(')
        self.assertLess(find.index('rules.TryGetValue'), find.index('patterns.LastOrDefault'))
        self.assertIn('if (loaded) resolved[name] = rule', find)
        self.assertIn('patterns.RemoveAll', RULES)

    def test_path_segment_matching_and_exclude(self):
        match = method(RULES, 'internal bool MatchesPath(')
        self.assertIn('NormalizePath(path)', match)
        self.assertIn('normalized.LastIndexOf', match)
        self.assertIn('directory.IndexOf("/" + MatchValue + "/"', match)
        exclude = method(RULES, 'internal bool MatchesPart(Part part)')
        self.assertIn('rule.IsPartSelector && rule.MatchesPart(part)', RULES)
        for token in ('info.partUrl', 'info.configFileFullName', 'config.GetNodes("MODEL")', 'm.GetValue("model")'):
            self.assertIn(token, exclude)
        self.assertIn('exclusions.Any(r => Matches(r, name))', RULES)

    def test_broad_limits_cover_plan_and_preview(self):
        self.assertIn('allRules.Where(r => r.Maximum.HasValue)', RULES)
        self.assertIn('outputs.Where(m => MatchesLimit(rule, m.OutputConfig.GetValue("name")))', RULES)
        self.assertIn('outputs.Count(m => m.GetValues("name").Any(n => MatchesLimit(rule, n)))', RULES)

    def test_visual_only_handler_and_selection(self):
        self.assertIn('case "visualonly": rule.Action = WeldModuleAction.VisualOnly;', RULES)
        self.assertIn('add("Separator", Visual)', REGISTRY)
        self.assertIn('return MatchPart(part, separatorRules) != null;', RULES)
        self.assertIn('return MatchPart(part, visualRules);', RULES)
        self.assertIn('return WeldRules.IsSeparator(p);', FILES['WeldValidator'])
        self.assertIn('HasWeldSeparator(p) || WeldRules.VisualOnlyReason(p) != null', FILES['WeldValidator'])
        self.assertIn('if (reason == null && Exporter.HasWeldSeparator(part))', BUILDER)
        self.assertIn('if (session.IncludeSeparators == false)', BUILDER)
        self.assertIn('selection.Separators.Contains(part) || Exporter.HasWeldVisualOnlyPart(part) ? WeldPartAction.VisualOnly', BUILDER)

    def test_visual_only_export_filters(self):
        preparation = FILES['WeldPlan']
        self.assertIn('if (HasWeldVisualOnlyPart(p))', preparation)
        self.assertIn('source.Config.RemoveNode(module)', preparation)
        self.assertIn('source.Config.RemoveNode(effects)', preparation)
        self.assertIn('while (source.Config.HasValue(key)) source.Config.RemoveValue(key);', preparation)
        self.assertIn('!HasWeldVisualOnlyPart(p)', FILES['WeldConfigWriter'])
        self.assertIn('WeldRules.IsVisualOnlyModule', FILES['WeldValidator'])
        self.assertIn('omitWeldSourceInteractions = WeldedPartExporter.HasWeldVisualOnlyPart(source.Part)', FILES['StaticMuWriter.Welded'])
