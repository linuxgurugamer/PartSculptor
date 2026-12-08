import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
class ExportTags(unittest.TestCase):
    def test_builders(self):
        for method, end in [('static ConfigNode BuildConfig(', 'static void AddNode('), ('static ConfigNode BuildWeldedConfig(', 'static string WeldedText(')]:
            body = SRC.split(method, 1)[1].split(end, 1)[0]
            self.assertIn('EnsureExportTags(cfg);', body)
    def test_edited_exports(self):
        body = SRC.split('static string EnsureExportOrganizer(', 1)[1].split('static void WriteConfigNode(', 1)[0]
        self.assertIn('bool tagsChanged = EnsureExportTags(cfg);', body)
        self.assertIn('if (!modulesRemoved && !tagsChanged && previous ==', body)
        self.assertEqual(SRC.count('configText = EnsureExportOrganizer(configText);'), 2)
        self.assertIn('SaveGeneratedAssets(primitive,name,EnsureExportOrganizer(cfg),parent,', SRC)
    def test_missing_and_existing_tags(self):
        body = SRC.split('static bool EnsureExportTags(', 1)[1].split('static string EnsureExportOrganizer(', 1)[0]
        for token in ['cfg.GetValue("tags") ?? ""', 'StringComparer.OrdinalIgnoreCase', '"weld", "welded"', 'if (words.Add(tag))', 'cfg.SetValue("tags", updated, true)']:
            self.assertIn(token, body)
