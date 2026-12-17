"""Source-level contracts for unsupported functional wheel welding."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
class WheelGuard(unittest.TestCase):
    def test_detection(self):
        self.assertIn('HasWeldWheelModules(p.partInfo.partPrefab)', S)
        self.assertIn('HasWeldWheelConfig(p.partInfo.partConfig)', S)
        self.assertIn('ModulePartSculptor.IsWheelModuleName(type.Name)', S)
        self.assertIn('m.GetValues("name").Any(ModulePartSculptor.IsWheelModuleName)', S)
    def test_ui(self):
        self.assertIn('bool wheelError = !removeWeldFunctionality && !includeWeldSeparators && effectiveSelection.Any(p => MorphedPartExporter.HasWeldWheel(p, WeldExclusions))', S)
        self.assertIn('DrawWeldWarning("red:wheel"', S)
        self.assertEqual(S.count('&& !deployableError && !wheelError &&'), 2)
    def test_export_and_preview_guards(self):
        self.assertIn('if (!removeFunctionality && !removeWheelModules && result.Any(source => HasWeldWheel(source.Part, ignoredInstances) ||', S)
        self.assertIn('HasWeldWheelConfig(source.Config)))', S)
        self.assertIn('ValidateWeldWheelConfig(cfg);', S)
        self.assertIn('ValidateWeldWheelConfig(wheelRoot.name', S)
        self.assertIn('if (!removeWeldFunctionality && !includeWeldSeparators && selectedParts.Any(p => MorphedPartExporter.HasWeldWheel(p, WeldExclusions)))', S)
if __name__ == '__main__': unittest.main()
