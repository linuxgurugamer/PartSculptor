"""Source checks for the original-config welding warning."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE
DRAW = SRC.split('static void DrawWeld(int id)', 1)[1].split('// Re-scan the physical vessel', 1)[0]
MESSAGE = 'Meshes are using the loaded meshes.  If a mod replaces the meshes, then you may run into problems using the new mesh with the old config'

class WeldOriginalMeshWarning0692(unittest.TestCase):
    def test_exact_warning_only_for_original_config(self):
        warning_block = DRAW.split('session.Plan.ClearDiagnostics();', 1)[1].split('RecordDiagnostic(\"red:name\"', 1)[0].split('if (session.UseOriginalConfig && WeldSettings.WarnOriginalConfig)', 1)[1]
        self.assertIn('RecordDiagnostic("yellow:original", WeldedPartExporter.WeldOriginalMeshWarning +', warning_block)
        self.assertNotIn('session.SelectedParts', warning_block.split('if (hasCompounds)', 1)[0])
        self.assertEqual(SRC.count(MESSAGE), 1)
        self.assertIn('WeldOriginalMeshWarning = "' + MESSAGE + '";', SRC)

    def test_bold_yellow_wrapped_warning(self):
        self.assertIn('new GUIStyle(wrap) { fontStyle = FontStyle.Bold }', DRAW)
        self.assertIn('warning.normal.textColor = Color.yellow;', DRAW)
        self.assertIn('wordWrap = true', DRAW)

if __name__ == '__main__': unittest.main()
