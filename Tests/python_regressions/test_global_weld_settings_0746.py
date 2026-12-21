import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
W = ROOT / 'PartSculptor/Welding'

class GlobalWeldSettingsTests(unittest.TestCase):
    def test_defaults(self):
        cfg = (ROOT / 'GameData/PartSculptor/WeldSettings.cfg').read_text()
        for value in ('minimumParts = 2', 'requirePatchedConfigForReStock = true', 'warnReStock = true', 'warnFreeIVA = true'):
            self.assertIn(value, cfg)
    def test_loader(self):
        s = (W / 'WeldSettings.cs').read_text()
        for value in ('IsReady()', 'PARTSCULPTOR_WELD_SETTINGS', 'value >= 2', 'bool.TryParse', 'Length == 1', 'loaded = true'):
            self.assertIn(value, s)
    def test_minimum(self):
        for f in ('WeldPlan.cs','WeldPlanValidator.cs','WeldPlanBuilder.cs','UI/WeldPartSelector.cs','UI/WeldedPartExportWindow.cs','Processing/WeldSourcePreparation.cs'):
            self.assertIn('< WeldSettings.MinimumParts', (W / f).read_text(), f)
    def test_restock(self):
        for f in ('Processing/WeldDiagnostics.cs','Processing/WeldSourcePreparation.cs','Processing/WeldValidator.cs','UI/WeldWindowState.cs'):
            self.assertIn('WeldSettings.RequirePatchedConfigForReStock &&', (W / f).read_text(), f)
    def test_advisories(self):
        for f in ('UI/WeldWindowState.cs','UI/WeldedPartExportWindow.cs'):
            for key in ('WarnReStock','WarnFreeIVA'):
                self.assertIn('WeldSettings.' + key, (W / f).read_text())
    def test_project(self):
        self.assertIn(r'Welding\WeldSettings.cs', (ROOT / 'PartSculptor/PartSculptor.csproj').read_text())
