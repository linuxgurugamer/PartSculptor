"""Verify exporter ownership across runtime, planning and editor callers."""
import re
import unittest
from weld_sources import ROOT, FILES, WELD_FILES, WELDED_EXPORT, class_sources


class ExportCallers(unittest.TestCase):
    def test_welding_members_resolve_on_the_weld_exporter(self):
        weld = class_sources('WeldedPartExporter', WELD_FILES) + '\n' + WELDED_EXPORT
        for path in ROOT.rglob('*.cs'):
            source = path.read_text(encoding='utf-8-sig')
            self.assertNotIn('using Exporter = PartSculptor.MorphedPartExporter;', source)
            for member in set(re.findall(r'\b(?:WeldedPartExporter|Exporter)\.(\w+)', source)):
                self.assertRegex(weld, r'(?m)^        internal [^\n]*\b' + member + r'\b', str(path))
        self.assertNotIn('MorphedPartExporter', weld)
        self.assertFalse(class_sources('MorphedPartExporter', WELD_FILES))

    def test_runtime_and_editor_callers(self):
        for file in ('Welding/Runtime/WeldedRuntimeLoader', 'Welding/UI/WeldedPartsWindow', 'PartSculptor',
                     'Welding/WeldLiveState', 'Welding/WeldHandlerRegistry'):
            source = (ROOT / (file + '.cs')).read_text()
            self.assertNotIn('MorphedPartExporter.', source)
            self.assertIn('WeldedPartExporter.', source)
        for file in ('WeldPlanBuilder', 'WeldPlanValidator'):
            self.assertIn('using Exporter = PartSculptor.WeldedPartExporter;',
                          (ROOT / 'Welding' / (file + '.cs')).read_text())

    def test_individual_export_is_preserved(self):
        fuel = (ROOT / 'FuelSwitchConfigurator/FuelSwitchConfigurator.cs').read_text()
        self.assertIn('MorphedPartExporter.ExportFuelConfiguredPart(', fuel)
        self.assertIn('WeldedPartExporter.ReadWeldResources(', fuel)
        self.assertIn('MorphedPartExporter.Export(part, model,', FILES['MorphedPartExporter'])
        self.assertIn('MorphedPartExporter.SaveGeneratedEditorPart(', (ROOT / 'ProceduralPartGenerator.cs').read_text())
        self.assertIn('internal static bool SkipValue(', FILES['PartExportUtilities'])
        for owner in ('WeldConfigWriter', 'MorphedPartExporter'):
            self.assertIn('using static PartSculptor.PartExportUtilities;', FILES[owner])
            self.assertIn('SkipValue(', FILES[owner])
