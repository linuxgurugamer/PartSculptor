"""Shared export helper ownership and integration contracts."""
import re
import unittest
from weld_sources import ROOT, FILES, EXPORT_SOURCE

UTIL = FILES['PartExportUtilities']

class PartExportUtilities0726(unittest.TestCase):
    def test_shared_definitions(self):
        self.assertIn('Compile Include="Export\\PartExportUtilities.cs"', (ROOT/'PartSculptor.csproj').read_text())
        self.assertIn('internal static partial class PartExportUtilities', UTIL)
        for name in ('Number', 'Vector', 'Copy', 'WriteConfigNode', 'NormalizePartName',
                     'ConfigNumber', 'ParseOriginalFile', 'FindOriginalPart', 'PartDisplayFields',
                     'ReadPartDisplayField', 'SetPartDisplayField'):
            declaration = r'static \S+ ' + name + r'\('
            self.assertEqual(len(re.findall(declaration, UTIL)), 2 if name == 'Copy' else 1)
            self.assertNotRegex(EXPORT_SOURCE, declaration)
        self.assertNotIn('MorphedPartExporter.', UTIL)

    def test_callers(self):
        for n in ('MorphedPartExporter', 'WeldConfigWriter', 'WeldValidator', 'WeldModuleProcessor'):
            self.assertIn('using static PartSculptor.PartExportUtilities;', FILES[n])
        for n in ('Welding/WeldPlanBuilder.cs', 'FuelSwitchConfigurator/FuelSwitchConfigurator.cs'):
            self.assertIn('PartExportUtilities.ConfigNumber(', (ROOT/n).read_text())
        cache = (ROOT/'Welding/WeldConfigCache.cs').read_text()
        self.assertIn('PartExportUtilities.ParseOriginalFile(', cache)
        self.assertIn('PartConfigLoader.Resolve(', cache)
        self.assertIn('FindOriginalPart(info, path, root)', FILES['PartConfigLoader'])

    def test_numeric_and_display_field_guards(self):
        for fragment in ('n.ToString("R", CultureInfo.InvariantCulture)', 'double.IsInfinity(n)',
                         'NumberStyles.Float, CultureInfo.InvariantCulture', 'double.IsNaN(value)',
                         'depth == 1', 'code.StartsWith("//"', 'oldLine.IndexOf(" //"',
                         'WriteConfigNode(text, child, depth + 1)'):
            self.assertIn(fragment, UTIL)
