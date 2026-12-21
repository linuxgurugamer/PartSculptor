"""Guard the boundary between single-part export policy and welding."""
import unittest
from weld_sources import SOURCE_PATHS, ROOT


class WeldPolicy(unittest.TestCase):
    def test_no_individual_policy_in_weld_paths(self):
        paths = list((ROOT / 'Welding').rglob('*.cs'))
        paths.append(ROOT / 'Export/PartExportValidator.cs')
        for path in paths:
            source = path.read_text()
            for token in ('PartExportPolicy.', 'IsExcludedExportModule(', 'RemoveExcludedExportModules(',
                          'PartExportValidator.ValidateBaked', 'MorphedPartValidator.ValidateBaked'):
                self.assertNotIn(token, source, path.name)

    def test_preview_routes_cleanup_by_export_kind(self):
        window = (ROOT / 'Welding/UI/WeldedPartExportWindow.cs').read_text()
        self.assertIn('WeldedPartExporter.StripWeldPreviewModules(previewText)', window)
        self.assertNotIn('StripExcludedExportModules', window)
        self.assertIn('MorphedPartExporter.StripExcludedExportModules(previewText)', (ROOT / 'Export/Morphed/MorphedPartExportWindow.cs').read_text())
        audit = (ROOT / 'Welding/Processing/WeldDiagnostics.cs').read_text()
        self.assertIn('PartExportLocalization.EnsureExportOrganizer(edited, RemoveWeldManagedModules)', audit)
        self.assertIn('WeldRules.HasExplicitSupport(type)', audit)

    def test_inventory_replacement(self):
        processor = (ROOT / 'Welding/Processing/WeldModuleProcessor.cs').read_text()
        self.assertIn('WeldConfigModules(cfg).Where(IsWeldManagedModule).ToArray()', processor)
        self.assertIn('module.GetValues("name").Any(IsWeldManagedSource)', processor)
        for file, expression in [('WeldResourceProcessor', 'cfg.AddNode(Copy(inventory))'),
                                 ('WeldConfigWriter', 'cfg.AddNode(Copy(plan.InventoryConfig))')]:
            body = (ROOT / SOURCE_PATHS.get(file, file + '.cs')).read_text()
            self.assertLess(body.index('RemoveWeldManagedModules(cfg)'), body.index(expression))
