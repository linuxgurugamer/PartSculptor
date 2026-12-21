"""Configuration validation ownership and routing contracts."""
import unittest
from weld_sources import SOURCE_PATHS, ROOT


def source(name):
    return (ROOT / SOURCE_PATHS.get(name, name + '.cs')).read_text()


class ExportValidation(unittest.TestCase):
    def test_common_checks(self):
        common = source('PartExportValidator')
        for token in ('PartExportPaths.NameError(name)', 'depth != 0', 'parts.Length != 1',
                      'cfg.GetValue("name") != name', 'models.Length != 1', 'cfg.GetValue("mesh")',
                      'scale != 1d', 'module.GetValues("name").Length != 1',
                      '!(mass > 0)', 'double.IsInfinity(mass)'):
            self.assertIn(token, common)
        self.assertNotIn('ValidateWeld', common)
        self.assertNotIn('ValidateEditedConfig', source('MorphedPartExporter'))

    def test_sculpted_and_generated(self):
        exporter = source('MorphedPartExporter')
        self.assertIn('MorphedPartValidator.Validate(editedConfig, name)', exporter)
        self.assertIn('MorphedPartValidator.Validate(previewText, partName)', source('MorphedPartExportWindow'))
        self.assertIn('ValidateBakedModules(cfg)', source('MorphedPartValidator'))
        self.assertEqual(exporter.count('GeneratedPartValidator.Validate(cfg,name)'), 2)
        self.assertIn('GeneratedPartValidator.Validate(draft, exportPartName)', source('ProceduralPartGenerator'))
        self.assertIn('sculptors != 1 || markers != 0', source('GeneratedPartValidator'))

    def test_weld_plan_path_and_bindings(self):
        validator = source('Welding/WeldPlanValidator')
        for caller in ('WeldWindow', 'WeldDiagnostics'):
            self.assertIn('WeldPlanValidator.ValidateEditedConfig(', source(caller))
        for check in ('WeldRules.ValidateLimits(Exporter.WeldConfigModules(cfg))', 'ValidateWeldWheelConfig(cfg)',
                      'Exporter.IsWeldVisualSwitcher(module)'):
            self.assertIn(check, validator)
        self.assertLess(validator.index('PartExportValidator.Validate(plan.FinalConfigText, plan.PartName, plan.ExportDirectory)'),
                        validator.index('Exporter.ValidatePreparedWeld(cfg,'))
        self.assertIn('ValidateEditedBindings(plan, final)', validator)
