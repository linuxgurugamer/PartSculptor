"""Source-level contracts; actual ConfigNode and Unity behavior require KSP."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2]/'PartSculptor/MorphedPartExporter.cs').read_text()
REPORT = SRC.split('static string WeldReport(',1)[1].split('static string AddWeldReport(',1)[0]
class WeldReport0663(unittest.TestCase):
    def test_provenance(self):
        for token in ('sources.GroupBy', 'group.Count()', 'group.Key.Name', 'group.Key.Title', 'Source #'):
            self.assertIn(token, REPORT)
    def test_module_inventory(self):
        for token in ('WeldConfigModules(original)', 'part.Modules.Cast<PartModule>()', 'configured.Keys.Union(runtime.Keys)', 'finalConfig.nodes', 'after any preview edits'):
            self.assertIn(token, REPORT)
        self.assertIn('type != "Welded" && !Baked.Contains(type)', SRC)
    def test_omission_comments_suppressed(self):
        self.assertNotIn("Live instances omitted.", REPORT)
        self.assertNotIn("Unmapped live instances omitted.", REPORT)
        self.assertIn("Configured instances retained by generated weld.", REPORT)
    def test_preview_and_save(self):
        self.assertIn('return AddWeldReport(text.ToString(), sources, removeFunctionality);', SRC)
        self.assertIn('configText = AddWeldReport(configText, sources, removeFunctionality);', SRC)
        self.assertIn('depth == 2 && topNode == "MODULE"', SRC)
        self.assertIn('Regex.Escape(WeldCommentBegin)', SRC)
        self.assertNotIn('AddValue("Comment",', SRC)
if __name__ == '__main__': unittest.main()
