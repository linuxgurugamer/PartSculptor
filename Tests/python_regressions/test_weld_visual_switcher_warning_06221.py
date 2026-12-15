"""Source-level contracts for baked visual-switcher warning severity."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
R = S.split('internal static string GetWeldModuleWarnings(', 1)[1].split('static void AddWeldWarningGroup(', 1)[0]
MSG = '"Current appearance baked: switching functionality will not be part of the welded part"'

class WeldVisualSwitcherWarning(unittest.TestCase):
    def test_visual_switcher_routes_to_yellow_only(self):
        block = R.split('else if (IsWeldVisualSwitcher(module))', 1)[1].split('else if (IsBakedWeldModule', 1)[0]
        self.assertIn('AddWeldWarningReason(experimentalReasons, ' + MSG + ', type);', block)
        self.assertIn('omitted.Add(type);', block)
        self.assertIn('continue;', block)
        self.assertNotIn('reason = ' + MSG, R)
        self.assertNotIn('AddWeldWarningReason(reasons, ' + MSG, R)
        self.assertIn('omitted.Contains(type)) continue;', R)

    def test_yellow_report_and_existing_omission_policy(self):
        self.assertIn('AddWeldWarningGroup(heading, experimentalReasons, part, experimental, experimentalGroups)', R)
        self.assertIn('foreach (var group in weldExperimentalWarningGroups)', S)
        self.assertIn('foreach (string message in yellow) writeLines("YELLOW", message);', S)
        self.assertIn('if (Baked.Contains(type) || IsWeldVisualSwitcher(module) || IsWeldCompoundModule(type)) return true;', S)
        self.assertIn('if (removeFunctionality) reason = "Static snapshot:', R)
        self.assertIn('AddWeldWarningReason(reasons, reason, type);', R)

if __name__ == '__main__': unittest.main()
