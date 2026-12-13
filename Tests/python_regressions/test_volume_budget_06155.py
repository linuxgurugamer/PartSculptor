import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
MAIN = (ROOT/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')
CORE = (ROOT/'PartSculptor/FaceMorphCore.cs').read_text()
class VolumeBudget(unittest.TestCase):
    def test_stock_and_failed_measurements_cached(self):
        self.assertIn('!partVolumeDirty && (!modified || partVolumeBudgetExceeded)', MAIN)
        self.assertIn('Unavailable (complex mesh)', MAIN)
        self.assertIn('PartVolumeCore.Measure(points, triangles, partial)', MAIN)
        self.assertIn('mesh.GetIndexCount(sub)', MAIN)
    def test_budget_covers_nonmanifold_edges_and_shell_pairs(self):
        self.assertIn('foreach (EdgeUse use in uses)\n                        {\n                            if (!budget.Spend()) return TooComplex();', CORE)
        self.assertIn('if (budget.Exhausted) return TooComplex();', CORE)
        self.assertIn('if (!budget.Spend()) return false;', CORE)
    def test_shared_notification_preserved(self):
        body = MAIN.split('public void LateUpdate()')[1].split('internal static void RefreshPresetOptionsAll()')[0]
        self.assertIn('GameEvents.onEditorShipModified.Fire', body)
        self.assertIn('faceMorph != null && HasProceduralGeometry', body)
        self.assertIn('Profiler.EndSample()', body)
