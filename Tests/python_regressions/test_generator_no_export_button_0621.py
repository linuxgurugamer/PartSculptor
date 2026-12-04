"""Generator UI source contracts (not in-game IMGUI tests)."""
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
GEN=(ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
EXP=(ROOT/'PartSculptor/MorphedPartExporter.cs').read_text()
class GeneratorNoExportButton0621(unittest.TestCase):
    def test_generator_omits_output_label(self):
        self.assertNotIn('GUILayout.Label("Output:',GEN)
        self.assertNotIn('"Output: GameData/"+MorphedPartExporter.ExportDirectory',GEN)
    def test_other_exporters_remain_available(self):
        self.assertIn('internal static string Export(Part part,',EXP)
        self.assertIn('internal static string ExportGenerated(',EXP)
        self.assertIn('internal static string SaveGeneratedEditorPart(',EXP)
