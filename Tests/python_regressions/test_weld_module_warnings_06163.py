"""Source-level contracts for welding warnings; actual IMGUI/runtime needs KSP."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE
REPORT = SRC.split('internal static string GetWeldModuleWarnings(',1)[1].split('internal static string WeldRemoveLabel(',1)[0]
DRAW = SRC.split('static void DrawWeld(int id)',1)[1].split('// Re-scan the physical vessel',1)[0]
ACTION = SRC.split('static void ValidateWeldWarning()',1)[1].split('static void OpenPreview()',1)[0]
class ModuleWarnings(unittest.TestCase):
    def test_report_uses_effective_config_and_live_modules(self):
        self.assertIn('PartConfigLoader.LoadOriginal(part)', REPORT)
        self.assertIn('RetainedWeldModules(part, removeFunctionality, source, ignoredInstances: ignores)', REPORT)
        for check in ('IsBakedWeldModule(part, module)', 'IsWeldJettison(module)', 'IsWeldManagedModule(module)'):
            self.assertIn(check, REPORT)
        self.assertIn('!retained.Contains(module)', REPORT)
        self.assertIn('WeldRules.IsInventory(type) && inventory', REPORT)
        self.assertIn('title + " (" + part.partInfo.name', REPORT)
        self.assertIn('will not be part of the welded part', REPORT)
        self.assertIn('definition is retained experimentally', REPORT)
    def test_boxed_separate_red_and_yellow_warnings(self):
        self.assertIn('foreach (var group in weldRedWarningGroups)', DRAW)
        self.assertIn('RecordDiagnostic("red:parachute", WeldedPartExporter.WeldParachuteError,', DRAW)
        self.assertIn('RecordDiagnostic("red:control-surface", controlSurfaceError,', DRAW)
        self.assertIn('return "* " + pair.Key.Substring(0, newline)', REPORT)
        self.assertIn('"  * " + pair.Key + ": "', REPORT)
        self.assertIn('string.Join("\\n", messages.Select(message => "* " + message).ToArray())', SRC)
    def test_refresh_and_acknowledgement(self):
        self.assertIn('GetWeldModuleWarnings(EffectiveWeldSelection(), session.UseOriginalConfig, session.RemoveFunctionality, weldRedWarningParts, weldRedWarningGroups, experimental, weldExperimentalWarningGroups, session.KeepSeparators, WeldExclusions, session.Configs)', SRC)
        self.assertIn('RefreshWeldModuleWarnings();', SRC.split('static void DrawSettings(')[1].split('static void DrawWeld(int id)')[0])
        self.assertIn('!string.Equals(liveModuleWarnings, weldModuleWarnings, StringComparison.Ordinal)', ACTION)
        self.assertIn('!string.Equals(liveExperimentalWarnings, weldExperimentalModuleWarnings, StringComparison.Ordinal)', ACTION)
        self.assertIn('WeldSettings.NeedsWarningAcknowledgment(session.UseOriginalConfig, liveFeatures, liveModuleWarnings, liveExperimentalWarnings)', ACTION)
        self.assertIn('(!hasFunctionality || confirmWeldWarning)', DRAW)
if __name__ == '__main__': unittest.main()
