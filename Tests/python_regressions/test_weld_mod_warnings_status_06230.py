"""The Mod Warnings page need not repeat the installed-ReStock status."""
import unittest
from pathlib import Path

S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()

class WeldModWarningsStatus(unittest.TestCase):
    def test_only_redundant_status_hidden_on_mod_warnings(self):
        self.assertIn('const string WeldReStockInstalledStatus = "ReStock installed: Using After ModuleManager patches for all welded parts.";', S)
        self.assertIn('status = weldReStockInstalled\n                    ? WeldReStockInstalledStatus', S)
        self.assertIn('if (!string.IsNullOrEmpty(status) && !failed &&\n                (weldTab != WeldTab.ModWarnings || status != WeldReStockInstalledStatus))\n                GUILayout.Label(status, wrap);', S)

    def test_warning_and_error_display_preserved(self):
        self.assertIn('If ReStock is installed, the configs used will be those generated AFTER ModuleManager has modified them.', S)
        self.assertIn('if (failed && weldTab != WeldTab.Errors) GUILayout.Label("See Errors for the last operation error.", wrap);', S)

if __name__ == '__main__': unittest.main()
