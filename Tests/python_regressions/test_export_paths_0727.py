"""Source-level checks for exported part destinations and naming."""
import re
import unittest
from weld_sources import ROOT, EXPORT_PATHS, EXPORT_SOURCE, FILES, method

class ExportPaths0727(unittest.TestCase):
    def test_project_and_ownership(self):
        project = (ROOT/'PartSculptor.csproj').read_text()
        for name in ('PartExportPaths','PartExportKind'):
            self.assertIn('Compile Include="Export\\' + name + '.cs"', project)
        for name in ('NameInUse','NameError','SuggestName','WeldExportUrl','WeldExportPath'):
            self.assertRegex(EXPORT_PATHS, r'static \w+ ' + name + r'\(')
            self.assertNotRegex(EXPORT_SOURCE, r'static \w+ ' + name + r'\(')
        for path in ROOT.rglob('*.cs'):
            self.assertNotRegex(path.read_text(encoding='utf-8-sig'), r'\b(?:MorphedPartExporter|WeldedPartExporter|Exporter)\.(?:NameInUse|NameError|SuggestName|SuggestGeneratedName|WeldExportUrl|WeldExportPath|WeldExportDirectory|GeneratedPartsDirectory|ExportDirectory)\b')

    def test_all_kinds(self):
        parent = method(EXPORT_PATHS,'internal static string ParentFor(')
        for kind in ('Sculpted','Welded','Generated','FuelConfigured'):
            self.assertIn('case PartExportKind.' + kind + ':',parent)
        self.assertIn('editorPlacement ? GeneratedPartsParent() : ExportParent()',parent)
        self.assertIn('SuggestName(plan.SourceName, PartExportKind.Sculpted)', EXPORT_SOURCE)
        self.assertIn('SuggestName(anchor.partInfo.name, PartExportKind.Welded)',EXPORT_SOURCE)
        self.assertIn('SuggestName(null, PartExportKind.Generated)',(ROOT/'ProceduralPartGenerator.cs').read_text())
        self.assertIn('SuggestName(source.partInfo.name, PartExportKind.FuelConfigured)',EXPORT_SOURCE)

    def test_fuel_and_procedural_names(self):
        fuel = method(EXPORT_PATHS, 'static string SuggestFuelName(')
        self.assertIn('stem.Substring(0, 55)',fuel)
        self.assertIn('stem + "_Fuel"',fuel)
        self.assertIn('!NameInUse(candidate, parent)',fuel)
        generated = method(EXPORT_PATHS,'static string SuggestGeneratedName(')
        self.assertIn('"ProceduralPart" : "ProceduralPart_"',generated)
        self.assertIn('!NameInUse(candidate, parent)',generated)
        self.assertIn('ValidAttachmentId(string key) => ValidName.IsMatch(key)',EXPORT_PATHS)
        self.assertIn('!ValidAttachmentId(key)',FILES['MorphedPartExporter'])
