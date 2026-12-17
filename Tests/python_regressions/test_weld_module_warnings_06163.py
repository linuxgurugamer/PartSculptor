"""Source-level contracts for welding warnings; actual IMGUI/runtime needs KSP."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
REPORT = SRC.split('internal static string GetWeldModuleWarnings(',1)[1].split('internal static string WeldRemoveLabel(',1)[0]
DRAW = SRC.split('static void DrawWeld(int id)',1)[1].split('// Re-scan the physical vessel',1)[0]
ACTION = SRC.split('static void ValidateWeldWarning()',1)[1].split('static void OpenPreview()',1)[0]
class ModuleWarnings(unittest.TestCase):
    def test_report_uses_effective_config_and_live_modules(self):
        self.assertIn('LoadOriginalConfig(part, new ExportPlan())', REPORT)
        self.assertIn('RetainedWeldModules(part, removeFunctionality, source, ignoredInstances: ignores)', REPORT)
        for check in ('IsBakedWeldModule(part, module)', 'IsWeldJettison(module)', 'IsExcludedExportModule(module)'):
            self.assertIn(check, REPORT)
        self.assertIn('!retained.Contains(module)', REPORT)
        self.assertIn('type == "ModuleInventoryPart" && inventory', REPORT)
        self.assertIn('title + " (" + part.partInfo.name', REPORT)
        self.assertIn('will not be part of the welded part', REPORT)
        self.assertIn('definition is retained experimentally', REPORT)
    def test_boxed_separate_red_and_yellow_warnings(self):
        self.assertIn('foreach (var group in weldRedWarningGroups)', DRAW)
        self.assertIn('DrawWeldWarning("red:parachute", MorphedPartExporter.WeldParachuteError, chuteErrorStyle,', DRAW)
        self.assertIn('DrawWeldWarning("red:control-surface", controlSurfaceError, InvalidNameStyle(wrap),', DRAW)
        self.assertIn('return "* " + pair.Key.Substring(0, newline)', REPORT)
        self.assertIn('"  * " + pair.Key + ": "', REPORT)
        self.assertIn('string.Join("\\n", messages.Select(message => "* " + message).ToArray())', SRC)
    def test_refresh_and_acknowledgement(self):
        self.assertIn('GetWeldModuleWarnings(EffectiveWeldSelection(), weldUseOriginalConfig, removeWeldFunctionality, weldRedWarningParts, weldRedWarningGroups, experimental, weldExperimentalWarningGroups, includeWeldSeparators, WeldExclusions)', SRC)
        self.assertIn('RefreshWeldModuleWarnings();', SRC.split('static void DrawSettings(')[1].split('static void DrawWeld(int id)')[0])
        self.assertIn('!string.Equals(liveModuleWarnings, weldModuleWarnings, StringComparison.Ordinal)', ACTION)
        self.assertIn('!string.Equals(liveExperimentalWarnings, weldExperimentalModuleWarnings, StringComparison.Ordinal)', ACTION)
        self.assertIn('!string.IsNullOrEmpty(liveModuleWarnings)', ACTION)
        self.assertIn('(!hasFunctionality || confirmWeldWarning)', DRAW)
if __name__ == '__main__': unittest.main()
