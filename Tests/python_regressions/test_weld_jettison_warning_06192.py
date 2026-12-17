"""Source-level contracts for intentional jettison omission severity."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
BODY = S.split('internal static string GetWeldModuleWarnings(', 1)[1].split('internal static string WeldRemoveLabel(', 1)[0]
MSG = '"Jettison disabled: functionality will not be part of the welded part"'

class WeldJettisonWarning(unittest.TestCase):
    def test_configured_jettison_is_yellow_and_not_reported_again(self):
        block = BODY.split('if (IsWeldJettison(module))', 1)[1].split('string reason = null;', 1)[0]
        self.assertIn('omitted.Add(type);', block)
        self.assertIn('AddWeldWarningReason(experimentalReasons, ' + MSG + ', type);', block)
        self.assertIn('continue;', block)
        self.assertNotIn('AddWeldWarningReason(reasons, ' + MSG, BODY)
        self.assertNotIn('reason = ' + MSG, BODY)
    def test_runtime_only_jettison_is_yellow(self):
        runtime = BODY.split('foreach (PartModule module in WeldInstanceLiveModules(part, ignores))', 1)[1]
        block = runtime.split('if (type == "ModuleJettison")', 1)[1].split('if (removeFunctionality', 1)[0]
        self.assertIn('omitted.Contains(type)) continue;', runtime)
        self.assertIn('AddWeldWarningReason(experimentalReasons, ' + MSG + ', type);', block)
        self.assertIn('continue;', block)
    def test_yellow_group_shared_with_ui_and_report(self):
        self.assertIn('AddWeldWarningGroup(heading, experimentalReasons, part, experimental, experimentalGroups)', BODY)
        self.assertIn('foreach (var group in weldExperimentalWarningGroups)', S)
        self.assertIn('experimentalWarnings: yellow, removeWheelModules: sources[0].RemoveWheelModules, ignores: sources[0].InstanceIgnores);', S)
        self.assertIn('foreach (string message in yellow) writeLines("YELLOW", message);', S)
        self.assertIn('if (IsWeldJettison(config)) continue;', S)

if __name__ == '__main__': unittest.main()
