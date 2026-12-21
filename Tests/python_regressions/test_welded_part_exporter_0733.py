"""Check that plan output has a single owner and the window still verifies freshness."""
import unittest
import xml.etree.ElementTree as ET
from weld_sources import FILES, ROOT, WELDED_EXPORT, method


class WeldedPartExporterTests(unittest.TestCase):
    def test_compiled_standalone_exporter(self):
        project = ET.parse(ROOT / 'PartSculptor.csproj')
        self.assertEqual(sum(n.get('Include') == r'Welding\WeldedPartExporter.cs'
                             for n in project.iter() if n.tag.endswith('Compile')), 1)
        self.assertIn('internal static partial class WeldedPartExporter', WELDED_EXPORT)
        self.assertIn('internal static string Export(WeldPlan plan)', WELDED_EXPORT)
        for token in ('MorphedPartExporter', 'MorphedPartExportWindow', 'WeldSession',
                      'WeldPlanBuilder', 'PartExportPolicy', 'GetPlan('):
            self.assertNotIn(token, WELDED_EXPORT)

    def test_only_fresh_plan_reaches_writer(self):
        finish = method(FILES['WeldExporter'], 'static void FinishWeldExport()')
        steps = ['session.GetPlan(forceRefresh: true)', 'session.RefreshLiveState()',
                 '!fresh.CanExport', 'fresh.FinalConfigText, reviewed.FinalConfigText',
                 'WeldedPartExporter.Export(fresh)', 'new CompletedWeld(fresh, destination)']
        positions = [finish.index(step) for step in steps]
        self.assertEqual(positions, sorted(positions))
        sources = '\n'.join(p.read_text(encoding='utf-8-sig') for p in ROOT.rglob('*.cs'))
        self.assertNotIn('ExportWelded(', sources)
        self.assertEqual(sources.count('WeldedPartExporter.Export('), 1)
        self.assertEqual(sources.count('writer.SaveWelded('), 1)

    def test_preflight_precedes_filesystem_changes(self):
        first_write = WELDED_EXPORT.index('Directory.CreateDirectory(')
        for token in ('!plan.CanExport', 'plan.FinalConfig == null', 'plan.ReferencePart.Part == null',
                      'plan.ExportDirectory != WeldExportDirectory', 'NameError(name)',
                      'NameInUse(name, parent)', 'if (plan.SaveAsSubassembly) WeldedRuntimeLoader.ValidateNewSubassemblyName(name)'):
            self.assertLess(WELDED_EXPORT.index(token), first_write)
        self.assertIn('if (!string.IsNullOrEmpty(plan.FuelTankConfigText))', WELDED_EXPORT)
        self.assertIn('if (Directory.Exists(temporary)) Directory.Delete(temporary, true)', WELDED_EXPORT)
