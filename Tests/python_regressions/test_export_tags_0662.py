import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE, EXPORT_LOCALIZATION
SRC = EXPORT_SOURCE
class ExportTags(unittest.TestCase):
    def test_builders(self):
        for method, end in [('static ConfigNode BuildConfig(', 'static void AddNode('), ('static ConfigNode BuildWeldedConfig(', 'static string WeldedTextWithFuel(')]:
            body = SRC.split(method, 1)[1].split(end, 1)[0]
            self.assertIn('EnsureExportTags(cfg);', body)
    def test_edited_exports(self):
        body = EXPORT_LOCALIZATION.split('static string EnsureExportOrganizer(', 1)[1]
        self.assertIn('bool tagsChanged = EnsureExportTags(cfg);', body)
        self.assertIn('if (!modulesRemoved && !tagsChanged && previous ==', body)
        self.assertIn('configText = EnsureExportOrganizer(configText);', SRC)
        self.assertIn('RestoreWeldInventory(PartExportLocalization.EnsureExportOrganizer(edited, RemoveWeldManagedModules), plan.InventoryConfig)', SRC)
        self.assertIn('SaveGeneratedAssets(primitive,name,EnsureExportOrganizer(cfg),parent,', SRC)
    def test_missing_and_existing_tags(self):
        body = EXPORT_LOCALIZATION.split('static bool EnsureExportTags(', 1)[1].split('static string EnsureExportOrganizer(', 1)[0]
        for token in ['cfg.GetValue("tags") ?? ""', 'StringComparer.OrdinalIgnoreCase', '"weld", "welded"', 'if (words.Add(tag))', 'cfg.SetValue("tags", updated, true)']:
            self.assertIn(token, body)
