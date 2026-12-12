"""Source integration checks; Unity runtime behavior needs in-game testing."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
F = S.split('static bool TryWeldFixedSolarRaycast(',1)[1].split('static void PlanWeldSolarPanels(',1)[0]
class SolarReplacement(unittest.TestCase):
    def test_source_local_unique_active_fallback(self):
        self.assertIn('t.GetComponentInParent<Part>() == source.Part', F)
        self.assertIn('if (binding == null && candidates.Length == 0)', F)
        self.assertIn('all.Where(t => t.gameObject.activeInHierarchy &&', F)
        self.assertIn('string.Equals(t.name, "suncatcher", StringComparison.OrdinalIgnoreCase)', F)
        self.assertIn('if (catchers.Length == 1)', F)
        self.assertLess(F.index('binding = catchers[0]'), F.index('unresolved fixed raycast='))
    def test_independent_aliases(self):
        self.assertIn('"weld_solar_raycast_" + index.ToString', F)
        self.assertIn('while (!used.Add(name))', F)
        self.assertIn('Position = parent.InverseTransformPoint(binding.position)', F)
        self.assertIn('Rotation = Quaternion.Inverse(parent.rotation) * binding.rotation', F)
        self.assertIn('definition.SetValue(field, alias, true)', S)
if __name__ == '__main__': unittest.main()
