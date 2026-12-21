"""Source-level contracts for unsupported functional wheel welding."""
from weld_sources import ROOT as validation_root
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE
S = EXPORT_SOURCE
class WheelGuard(unittest.TestCase):
    def test_detection(self):
        self.assertIn('HasWeldWheelModules(p.partInfo.partPrefab)', S)
        self.assertIn('HasWeldWheelConfig(p.partInfo.partConfig)', S)
        self.assertIn('WeldRules.Controller(module) == "Wheel"', S)
        self.assertIn('m.GetValues("name").Any(WeldRules.IsWheel)', S)
    def test_ui(self):
        self.assertIn('wheelError = !session.RemoveFunctionality && !session.KeepSeparators && effectiveSelection.Any(p => WeldedPartExporter.HasWeldWheel(p, WeldExclusions))', S)
        self.assertIn('RecordDiagnostic("red:wheel"', S)
        self.assertIn('acknowledged && draft.CanExport', S)
        self.assertIn('acknowledged && draft.CanPreview', S)
    def test_export_and_preview_guards(self):
        self.assertIn('if (!removeFunctionality && !removeWheelModules && result.Any(source => HasWeldWheel(source.Part, ignoredInstances) ||', S)
        self.assertIn('HasWeldWheelConfig(source.Config)))', S)
        self.assertIn('ValidateWeldWheelConfig(cfg);', S)
        self.assertIn('Exporter.ValidatePreparedWeld(cfg, plan.FinalConfigText', (validation_root / 'Welding/WeldPlanValidator.cs').read_text())
        self.assertIn('ValidateWeldWheelConfig(finalPart);', S)
        self.assertIn('if (!session.RemoveFunctionality && !session.KeepSeparators && selectedParts.Any(p => WeldedPartExporter.HasWeldWheel(p, WeldExclusions)))', S)
if __name__ == '__main__': unittest.main()
