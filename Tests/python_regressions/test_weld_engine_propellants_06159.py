"""Source integration checks; runtime validation requires KSP."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
HELPER = SRC.split('static void PreserveWeldEnginePropellants(', 1)[1].split('// Compare propulsion configuration', 1)[0]
class WeldEnginePropellants(unittest.TestCase):
    def test_effective_fuel_before_planning(self):
        self.assertIn('source.Part.partInfo.partConfig', HELPER)
        self.assertIn('foreach (var propellant in live[i].propellants)', HELPER)
        self.assertIn('definitions.Where(n => n.GetValue("name") == propellant.name)', HELPER)
        self.assertIn('propellant.ratio.ToString("R", CultureInfo.InvariantCulture)', HELPER)
        self.assertLess(SRC.index('PreserveWeldEnginePropellants(source, removeFunctionality, syncColliders)'), SRC.index('ValidateWeldEngineConfigs(result);'))
    def test_copy_and_replace_not_append(self):
        self.assertIn('source.Config = Copy(source.Config);', SRC.split('static List<WeldSource> PrepareWeld(', 1)[1].split('ApplySourceInstanceIgnores(source, removeFunctionality);', 1)[0])
        self.assertIn('var node = Copy(matches[0]);', HELPER)
        self.assertLess(HELPER.index('target.RemoveNode(node)'), HELPER.index('target.AddNode(node)'))
        self.assertIn('matches.Length != 1', HELPER)
        self.assertIn('if (removeFunctionality || HasWeldSeparator(source.Part)) return;', HELPER)
    def test_live_fuels_in_engine_identity(self):
        self.assertIn('signature.Append("\\npropellant:").Append(propellant.name)', SRC)
        self.assertIn('[weld-engine-fuel]', HELPER)
if __name__ == '__main__': unittest.main()
