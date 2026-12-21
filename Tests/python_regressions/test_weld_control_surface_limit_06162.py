"""Source integration checks; actual welding requires KSP."""
from weld_sources import ROOT as validation_root
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE

class ControlSurfaceLimitTests(unittest.TestCase):
    def test_counts_modules_not_parts_or_double_counted_configs(self):
        helper = SRC.split('internal static int CountWeldControlSurfaces(', 1)[1].split('static void ValidateWeldAnimationConfig(', 1)[0]
        self.assertIn('m is ModuleControlSurface', helper)
        self.assertIn('WeldRules.IsControlSurfaceController(m)', helper)
        self.assertIn('Math.Max(live, configured)', helper)
        self.assertIn('WeldRules.ControlSurfaceLimitError(total)', helper)
        self.assertIn('name == ControlSurfaceSourceName || name == ControlSurfaceOutputName', (validation_root/'Welding/WeldRules.cs').read_text())
        self.assertIn('WeldConfigModules(config).Count(IsWeldControlSurface)', SRC)

    def test_preview_export_and_confirmation_block_invalid_selection(self):
        self.assertIn('WeldControlSurfaceSelectionError(effectiveSelection, WeldExclusions)', SRC)
        self.assertIn('if (controlSurfaceError != null) RecordDiagnostic("red:control-surface", controlSurfaceError', SRC)
        self.assertIn('GUI.enabled = enabled && acknowledged && draft.CanExport && draft.SessionRevision == session.Revision', SRC)
        action = SRC.split('static void ValidateWeldWarning()', 1)[1].split('static void OpenPreview()', 1)[0]
        self.assertIn('WeldControlSurfaceSelectionError(selectedParts, WeldExclusions)', action)
        self.assertIn('throw new InvalidOperationException(controlSurfaceError)', action)
        prepare = SRC.split('static List<WeldSource> PrepareWeld(', 1)[1]
        self.assertLess(prepare.index('WeldControlSurfaceSelectionError(parts, ignoredInstances)'), prepare.index('ApplySourceInstanceIgnores('))
        self.assertLess(prepare.index('WeldRules.ControlSurfaceLimitError(result.Sum(source => CountWeldControlSurfaceConfig(source.Config)))'), prepare.index('PlanWeldControlSurfaces(result'))

    def test_reject_extra_modules_in_edited_and_final_config(self):
        self.assertIn('WeldRules.ValidateLimits(Exporter.WeldConfigModules(cfg));', (validation_root / 'Welding/WeldPlanValidator.cs').read_text())
        self.assertIn('WeldRules.ValidateLimits(WeldConfigModules(cfg))', SRC)
        self.assertIn('ValidateIgnoredWeldModules(configText);', SRC)
        self.assertIn('module.GetValues("name").Any(WeldRules.IsControlSurfaceName)', SRC)

if __name__ == '__main__': unittest.main()
