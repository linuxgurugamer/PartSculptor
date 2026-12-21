"""Source-level regression contracts; Unity/KSP UI and export require runtime testing."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE
S = EXPORT_SOURCE
DRAW = S.split('static void DrawWeld(int id)', 1)[1].split('// Re-scan the physical vessel', 1)[0]
YELLOW = DRAW.split('session.Plan.ClearDiagnostics();', 1)[1].split('RecordDiagnostic(\"red:name\"', 1)[0]
RED = DRAW.split('RecordDiagnostic("red:name"', 1)[1].split('GUILayout.Label("Parts to weld: "', 1)[0]
FUEL = S.split('if (Fold(Section.Fuel,',1)[1].split('if (Fold(Section.Advanced,',1)[0]
REPORT = S.split('internal static string GetWeldModuleWarnings(', 1)[1].split('internal static string WeldRemoveLabel(', 1)[0]

class WeldTabDetails(unittest.TestCase):
    def test_error_intro(self):
        self.assertIn('Parts listed here cannot be welded due to the specified errors.', RED)
        self.assertNotIn('Parts listed here cannot be welded due to the specified errors.', YELLOW)
    def test_severity_groups_and_deselection(self):
        self.assertIn('AddWeldWarningReason(experimentalReasons, "No explicit welding support:', REPORT)
        self.assertNotIn('AddWeldWarningReason(reasons, "No explicit welding support:', REPORT)
        self.assertIn('AddWeldWarningGroup(heading, reasons, part, warnings, warningGroups)', REPORT)
        self.assertIn('AddWeldWarningGroup(heading, experimentalReasons, part, experimental, experimentalGroups)', REPORT)
        self.assertIn('foreach (var group in weldExperimentalWarningGroups)', YELLOW)
        self.assertIn('WarningPanelText(reason), group.Value);', YELLOW)
        self.assertNotIn('weldExperimentalWarningGroups', RED)
    def test_comments_and_acknowledgment(self):
        self.assertIn('experimentalWarnings.Add(experimentalText);', REPORT)
        self.assertIn('return FormatWeldWarningGroups(warnings);', REPORT)
        self.assertIn('experimentalWarnings: yellow, removeWheelModules: sources[0].RemoveWheelModules, ignores: sources[0].InstanceIgnores, configsCache: cache);', S)
        self.assertIn('WeldSettings.NeedsWarningAcknowledgment(session.UseOriginalConfig, liveFeatures, liveModuleWarnings, liveExperimentalWarnings)', S)
    def test_saved_fuel_display(self):
        self.assertIn('if (session.FuelSwitchConfig != null &&', FUEL)
        self.assertIn('GUILayout.Label(fuelContents ??', FUEL)
        self.assertNotIn('FormatSavedWeldFuelConfig(', FUEL)
        self.assertIn('string display = WeldedPartExporter.FormatSavedWeldFuelConfig(blocks, session.PartName);', S)
        self.assertIn('weldFuelDisplay = display;', S)
        self.assertEqual(S.count('session.FuelSwitchConfig = weldFuelSnapshot = session.FuelBasis = weldFuelDisplay = null;'), 3)
        formatter = S.split('internal static string FormatSavedWeldFuelConfig(',1)[1].split('static ConfigNode[] ApplyWeldFuelBlocks(',1)[0]
        self.assertIn('ApplyIndependentFuelBlocks(cfg, fuelBlocks, name)', formatter)
        self.assertIn('foreach (ConfigNode tank in tanks) WriteConfigNode', formatter)
        self.assertIn('No fuel resources or switcher modules', formatter)

if __name__ == '__main__': unittest.main()
