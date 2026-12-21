"""Source integration contracts; manual runtime cases are in Tests/WeldHandlers.md."""
import re
import unittest
from weld_sources import ROOT, method

W = ROOT / 'Welding'
def read(path):
    return (W / path).read_text()
RULES = read('WeldRules.cs')
VALIDATOR = read('Processing/WeldValidator.cs')
PROCESS = read('Processing/WeldModuleProcessor.cs')
BUILDER = read('WeldPlanBuilder.cs')
CONFIG = (ROOT.parent / 'GameData/PartSculptor/Rules.cfg').read_text()

class ControlSolarPartHandlers748(unittest.TestCase):
    def test_part_rules_have_independent_scope(self):
        parsing = method(RULES, 'static WeldRule Parse(')
        for name in ('partName','partNamePattern','partClass','partConfig'):
            self.assertIn('"' + name + '"', parsing)
        self.assertIn('Part selectors require Exclude or VisualOnly.', parsing)
        self.assertIn('if (rule.IsPartSelector) return false;', method(RULES, 'static bool Matches('))
        self.assertIn('partConfig requires key:value.', parsing)
        self.assertIn('ConfigKey == other.ConfigKey', RULES)
        self.assertIn('rule.IsPartSelector && rule.MatchesPart(part)', RULES)
        self.assertIn('r.SameSelector(rule)', RULES)
        self.assertIn('if (rule.IsPartSelector && (node.HasValue("maximum")', parsing)

    def test_part_matching_semantics(self):
        matching = method(RULES, 'internal bool MatchesPart(Part part)')
        for token in ('info.name','case "partNamePattern"','Pattern.IsMatch(name)',
                      'MatchesPartClass(info.partPrefab)','config.GetValues(ConfigKey)',
                      'StringComparison.OrdinalIgnoreCase'):
            self.assertIn(token, matching)
        self.assertIn('typeof(Part).IsAssignableFrom(type)', method(RULES,'bool MatchesPartClass('))
        self.assertIn('type.BaseType', method(RULES,'bool MatchesPartClass('))
        self.assertIn('selector == "modulePattern" || selector == "partNamePattern"', RULES)
        self.assertIn('Regex.Escape(value)', RULES)

    def test_default_compound_fallbacks_and_connectivity(self):
        for selector, value in [('partClass','CompoundPart'),('partName','fuelLine'),('partConfig','module:CompoundPart')]:
            self.assertRegex(CONFIG, re.escape(selector + ' = ' + value) + r'\s+action = VisualOnly\s+handler = Compound')
        selector = read('UI/WeldPartSelector.cs')
        self.assertIn('return WeldRules.IsCompound(p);', selector)
        self.assertNotIn('"CompoundPart"', selector)
        self.assertNotIn('"fuelLine"', selector)
        self.assertIn('new[] { part, info.partPrefab }', RULES)
        self.assertIn('match = rule?.Handler == "Compound" ? rule : null', RULES)
        selection = method(BUILDER,'static WeldSelection ResolveSelection(')
        self.assertLess(selection.index('Exporter.WeldExclusionReason'), selection.index('Exporter.ConnectedWeldParts'))
        self.assertIn('session.IncludeCompoundParts == false', selection)

    def test_control_surface_handler_covers_both_schemas(self):
        self.assertRegex(CONFIG,r'module = ModuleControlSurface\s+action = Convert\s+handler = ControlSurface\s+maximum = 1')
        self.assertRegex(CONFIG,r'module = ModuleWeldedControlSurface\s+action = Retain\s+handler = ControlSurface')
        self.assertIn('rule.Module == WeldRules.ControlSurfaceSourceName)\n                rule.Action = WeldModuleAction.Convert;', read("WeldHandlerRegistry.cs"))
        self.assertIn('Find(name)?.Handler == "ControlSurface"', RULES)
        self.assertIn('controlSurfaceRules.FirstOrDefault(r => r.Maximum.HasValue', RULES)
        self.assertIn('IsControlSurfaceGroup(name) ? ControlSurfaceSourceName : name', RULES)
        self.assertIn('item.OutputConfig.GetValue("name") != ControlSurfaceOutputName', RULES)
        self.assertIn('if (name == ControlSurfaceSourceName)', RULES)
        mapper=read('Processing/WeldTransformMapper.cs')
        self.assertIn('definition.SetValue("name", WeldRules.ControlSurfaceOutputName, true)', mapper)
        self.assertIn('ModuleWeldedControlSurface.OriginalFrame(surface)', mapper)
        self.assertIn('weldLiftPointName', mapper)
        self.assertIn('ignoredModules.Any(WeldRules.IsControlSurfaceGroup)', read('WeldInstanceIgnores.cs'))
        self.assertIn('session.IgnoredModules.RemoveWhere(WeldRules.IsControlSurfaceGroup)', read('UI/WeldedPartExportWindow.cs'))
        self.assertIn('names.UnionWith(WeldRules.ControlSurfaceGroupNames())', VALIDATOR)

    def test_solar_selection_and_instance_match(self):
        supported=method(VALIDATOR,'static bool IsSupportedWeldSolar(')
        self.assertIn('panel.GetType() == typeof(ModuleDeployableSolarPanel)', supported)
        self.assertIn('!panel.isTracking || (freezeSolar && CanFreezeWeldSolar(panel))', supported)
        self.assertIn('return !IsSupportedWeldSolar(module, freezeSolar);', VALIDATOR)
        self.assertIn('HasUnsupportedWeldSolar(p, freezeSolar)', read('UI/WeldPartSelector.cs'))
        self.assertIn('!IsSupportedWeldSolar(m, freezeSolar)', PROCESS)
        cfg=method(VALIDATOR,'static bool FrozenSolarConfig(')
        self.assertIn('Array.IndexOf(configs, module)', cfg)
        self.assertIn('live.Length == configs.Length && index >= 0', cfg)
        self.assertIn('CanFreezeWeldSolar(live[index] as ModuleDeployableSolarPanel)', cfg)
        self.assertNotIn('Any(CanFreezeWeldSolar)', cfg)
        self.assertIn('panel.deployState.ToString(), "EXTENDED"', VALIDATOR)
        self.assertIn('tracking.Length == 1 && bool.TryParse(tracking[0], out value) && !value', VALIDATOR)

    def test_frozen_solar_conversion_and_cache(self):
        self.assertIn('PrepareWeldSolarConfigs(source, removeFunctionality, freezeSolar)', read('Processing/WeldSourcePreparation.cs'))
        self.assertIn('source.FrozenSolarModules.Add(module)', PROCESS)
        self.assertIn('source.FrozenSolarModules.Contains(node)', PROCESS)
        self.assertIn('Solar panel converted to fixed generation;', PROCESS)
        self.assertIn('definition.SetValue("retractable", "false", true)', PROCESS)
        self.assertIn('item.Action == WeldModuleAction.Convert && item.OutputConfig != null', BUILDER)
        live = read('WeldLiveState.cs')
        for token in ('WeldRules.IsSolarController(solar)', 'solar.isTracking', 'solar.animationName',
                      'solar.raycastTransformName', 'solar.pivotName'):
            self.assertIn(token, live)

if __name__ == '__main__':
    unittest.main()
