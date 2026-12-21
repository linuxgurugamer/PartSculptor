"""Source-level integration contracts for shared export metadata."""
import unittest
from weld_sources import SOURCE_PATHS, ROOT, FILES, EXPORT_LOCALIZATION as LOC, method


class ExportLocalization0728(unittest.TestCase):
    def test_ownership(self):
        self.assertIn('Compile Include="Export\\PartExportLocalization.cs"', (ROOT/'PartSculptor.csproj').read_text())
        self.assertIn('internal static class PartExportLocalization', LOC)
        for name in ('ResolveDisplayText', 'LocalizationKey', 'LocalizationValue',
                     'WriteLocalizedPartConfig', 'ResolveExportLocalization',
                     'AddExportOrganizer', 'IsExportOrganizerNode', 'EnsureExportTags'):
            signature = r'static \w+ ' + name + r'\('
            self.assertRegex(LOC, signature)
            self.assertNotRegex(FILES['MorphedPartExporter'], signature)
        for token in ('WeldDescriptionNotice', 'encodedPartTitle', 'modVersion'):
            self.assertIn(token, FILES['WeldConfigWriter'])
            self.assertNotIn(token, LOC)

    def test_reader_and_writer(self):
        for name in ('ProceduralPartGenerator', 'WeldedPartsWindow', 'WeldedRuntimeLoader'):
            src = (ROOT/SOURCE_PATHS.get(name, name + '.cs')).read_text()
            self.assertIn('PartExportLocalization.ResolveExportLocalization(', src)
        reader = method(LOC, 'internal static string ResolveExportLocalization(')
        self.assertLess(reader.index('File.ReadLines(path)'), reader.index('return ResolveDisplayText(value)'))
        self.assertIn('name.Replace("_", "_5F").Replace("-", "_2D")', LOC)
        writer = method(LOC, 'internal static void WriteLocalizedPartConfig(')
        self.assertEqual(writer.count('new UTF8Encoding(false)'), 2)
        self.assertIn('WriteLocalizedPartConfig(temporary, name, text.ToString(), source.partInfo.title', FILES['MorphedPartExporter'])

    def test_edited_config_preservation(self):
        self.assertIn('PartExportLocalization.EnsureExportOrganizer(text, RemoveExcludedExportModules)', FILES['MorphedPartExporter'])
        body = method(LOC, 'internal static string EnsureExportOrganizer(')
        self.assertEqual(body.count('ConfigNode.Parse(text)'), 1)
        self.assertIn('bool modulesRemoved = removeExcludedModules(cfg);', body)
        self.assertLess(body.index('return text;'), body.index('WriteConfigNode('))
        self.assertNotIn('PartExportPolicy.', LOC)
