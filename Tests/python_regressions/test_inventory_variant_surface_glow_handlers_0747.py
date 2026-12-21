"""Source integration checks for the four rule-selected handlers.
KSP runtime behavior still requires the in-game scenarios in Tests/WeldHandlers.md.
"""
import re
import unittest
from weld_sources import ROOT, method

W = ROOT / 'Welding'
def read(path):
    return (W / path).read_text()

RULES = read('WeldRules.cs')
PLAN = read('WeldPlanBuilder.cs')
PROCESS = read('Processing/WeldModuleProcessor.cs')
RESOURCES = read('Processing/WeldResourceProcessor.cs')
DIAGNOSTICS = read('Processing/WeldDiagnostics.cs')
VALIDATOR = read('Processing/WeldValidator.cs')


class WeldHandlers747(unittest.TestCase):
    def test_shipped_rules_and_safe_handler_actions(self):
        cfg = (ROOT.parent / 'GameData/PartSculptor/Rules.cfg').read_text()
        rules = {}
        for block in re.findall(r'WELD_RULES\s*\{([^{}]+)\}', re.sub(r'//.*', '', cfg)):
            values = dict(tuple(x.strip() for x in line.split('=', 1)) for line in block.splitlines() if line.strip())
            if 'module' in values:
                name = values.pop('module')
                self.assertNotIn(name, rules)
                rules[name] = values
        self.assertEqual(rules['ModuleInventoryPart'], dict(action='Merge', handler='Inventory'))
        self.assertEqual(rules['ModulePartVariants'], dict(action='Bake', handler='Variant', warn='false'))
        self.assertEqual(rules['ModuleSurfaceFX'], dict(action='Retain', handler='SurfaceFX', warn='true'))
        self.assertEqual(rules['GlowStripX'], dict(action='Bake', handler='GlowStrip', mandatory='true', warn='true'))
        parse = method(RULES, 'static WeldRule Parse(')
        registry = read('WeldHandlerRegistry.cs')
        self.assertIn('WeldHandlerRegistry.Resolve(rule, handler)', parse)
        self.assertIn('Retain(rule) && rule.Module == WeldRules.InventoryModuleName', registry)
        self.assertIn('if (rule.Module == WeldRules.InventoryModuleName)\n                        required = "Inventory";', registry)
        for handler in ('Variant','GlowStrip'):
            self.assertIn('add("' + handler + '", r => Exact(r) && Bake(r))', registry)
        self.assertIn('"SurfaceFX"', registry)

    def test_inventory_default_and_runtime_selection(self):
        self.assertIn('WeldHandlerRegistry.BoolOption(Find(InventoryModuleName), "Inventory", "defaultMerge")', RULES)
        self.assertIn('WeldRules.IsInventory(m.ModuleName)', method(PLAN, 'static void ProcessInventory('))
        self.assertIn('session.SumInventories, session.Exclusions', PLAN)
        self.assertIn('WeldRules.IsInventory(m.GetValue("name"))', method(PLAN, 'static void ReadFinalTotals('))
        self.assertIn('WeldRules.IsInventory(name) || WeldRules.StripFromPreview(name)', PROCESS)
        self.assertIn('!WeldRules.IsInventory(item.ModuleName)', PROCESS)
        self.assertIn('.OfType<ModuleInventoryPart>().Where(m => WeldRules.IsInventory(m.moduleName)', RESOURCES)
        self.assertIn('WeldInstanceLiveModules(p, ignoredInstances)', RESOURCES)
        self.assertIn('inventory.AddValue("name", WeldRules.InventoryModuleName)', RESOURCES)
        self.assertIn('!WeldInstanceIgnores.IsTypeIgnored(inventory.moduleName, ignoredModules)', read('Processing/WeldExportFlow.cs'))
        self.assertIn('session.IgnoredModules.Add(WeldRules.InventoryModuleName)', read('UI/WeldedPartExportWindow.cs'))

    def test_bakes_are_unconditional_except_b9(self):
        bake = RULES.split('internal bool UnconditionalBake =>',1)[1].split('internal int? Maximum;',1)[0]
        self.assertIn('Handler == "Variant" || Handler == "GlowStrip"', bake)
        self.assertIn('|| UnconditionalBake', bake)
        self.assertNotIn('B9PartSwitch', bake)
        self.assertIn('if (rule.UnconditionalBake) return true;', PROCESS)
        self.assertIn('rule.Handler != "B9PartSwitch"', PROCESS)
        exclusions = method(PLAN, 'static void ApplyModuleExclusions(')
        self.assertIn('if (rule?.Handler != null)', exclusions)
        self.assertIn('rule.UnconditionalBake ||', exclusions)
        self.assertLess(exclusions.index('rule?.MandatoryOmission == true'), exclusions.index('session.RemoveFunctionality'))

    def test_variants_are_captured_and_invalidate_cache(self):
        self.assertIn('WeldRules.IsVariant(m.moduleName)', read('Processing/WeldSourcePreparation.cs'))
        self.assertIn('source.ActiveVariant = WeldVariantName(variants)', read('Processing/WeldSourcePreparation.cs'))
        live = read('WeldLiveState.cs')
        self.assertIn('WeldRules.IsVariant(module.moduleName)', live)
        self.assertIn('WeldedPartExporter.WeldVariantName(module)', live)
        self.assertIn('WeldRules.IsInventory(module.moduleName)', live)

    def test_surface_fx_uses_same_dispatch_for_all_four_index_paths(self):
        self.assertIn('raw == null && !WeldRules.IsSurfaceFX(module.GetValue("name"))', PROCESS)
        self.assertIn('field == "thrustProviderModuleIndex" && WeldRules.IsSurfaceFX(item.ModuleName)', PROCESS)
        self.assertIn('field == "thrustProviderModuleIndex" && WeldRules.IsSurfaceFX(node.GetValue("name"))', PROCESS)
        self.assertIn('raw == null && !WeldRules.IsSurfaceFX(module.GetValue("name"))', read('Runtime/WeldedRuntimeLoader.cs'))
        self.assertIn('int.TryParse(raw ?? "0"', PROCESS)
        self.assertIn('source.WeldEngineIndices.TryGetValue(modules[localIndex], out finalIndex)', PROCESS)

    def test_glowstrip_warning_and_validation_are_independent(self):
        self.assertIn('WarnGlowStrip(string name) => IsGlowStrip(name) && Warn(name)', RULES)
        self.assertIn('WeldRules.WarnGlowStrip(module.moduleName)', VALIDATOR)
        self.assertIn('Any(WeldRules.WarnGlowStrip)', VALIDATOR)
        self.assertIn('if (HasWeldGlowStrip(p)) partFeatures |= WeldFeatures.GlowStrip;', DIAGNOSTICS)
        validation = method(VALIDATOR, 'static void ValidateWeldGlowStripConfig(ConfigNode cfg)')
        self.assertIn('FirstOrDefault(IsWeldGlowStrip)', validation)
        self.assertIn('throw new InvalidOperationException', validation)
        self.assertNotIn('Warn', validation.replace('WeldGlowStripWarning',''))
        self.assertIn('Exporter.ValidateWeldGlowStripConfig(cfg)', read('WeldPlanValidator.cs'))
        self.assertIn('ValidateWeldGlowStripConfig(finalPart)', read('Processing/WeldExportFlow.cs'))
        self.assertIn('WeldRules.WarnGlowStrip(type)', DIAGNOSTICS)

    def test_no_duplicate_name_dispatch_in_welding(self):
        for path in W.rglob('*.cs'):
            text = path.read_text()
            for name in ('ModuleInventoryPart','ModulePartVariants','ModuleSurfaceFX','GlowStripX'):
                self.assertNotIn('"' + name + '"', text, str(path))

if __name__ == '__main__':
    unittest.main()
