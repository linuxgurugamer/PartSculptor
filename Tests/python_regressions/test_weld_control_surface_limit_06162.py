"""Source integration checks; actual welding requires KSP."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()

class ControlSurfaceLimitTests(unittest.TestCase):
    def test_counts_modules_not_parts_or_double_counted_configs(self):
        helper = SRC.split('internal static int CountWeldControlSurfaces(', 1)[1].split('static void ValidateWeldControlSurfaceConfig(', 1)[0]
        self.assertIn('m is ModuleControlSurface', helper)
        self.assertIn('IsWeldControlSurfaceName(m.moduleName)', helper)
        self.assertIn('Math.Max(live, configured)', helper)
        self.assertIn('if (total > 1) return WeldControlSurfaceError;', helper)
        self.assertIn('name == "ModuleControlSurface" || name == "ModuleWeldedControlSurface"', SRC)
        self.assertIn('WeldConfigModules(config).Count(IsWeldControlSurface)', SRC)

    def test_preview_export_and_confirmation_block_invalid_selection(self):
        self.assertIn('WeldControlSurfaceSelectionError(effectiveSelection, WeldExclusions)', SRC)
        self.assertIn('if (controlSurfaceError != null) DrawWeldWarning("red:control-surface", controlSurfaceError', SRC)
        self.assertIn('&& controlSurfaceError == null &&', SRC)
        action = SRC.split('static void ValidateWeldWarning()', 1)[1].split('static void OpenPreview()', 1)[0]
        self.assertIn('WeldControlSurfaceSelectionError(selectedParts, WeldExclusions)', action)
        self.assertIn('throw new InvalidOperationException(controlSurfaceError)', action)
        prepare = SRC.split('static List<WeldSource> PrepareWeld(', 1)[1]
        self.assertLess(prepare.index('WeldControlSurfaceSelectionError(parts, ignoredInstances)'), prepare.index('GetWeldMorph('))
        self.assertLess(prepare.index('result.Sum(source => CountWeldControlSurfaceConfig(source.Config)) > 1'), prepare.index('PlanWeldControlSurfaces(result'))

    def test_reject_extra_modules_in_edited_and_final_config(self):
        self.assertIn('if (welded) ValidateWeldControlSurfaceConfig(cfg);', SRC)
        self.assertIn('if (CountWeldControlSurfaceConfig(config) > 1)', SRC)
        self.assertIn('ValidateWeldControlSurfaceConfig(configText);', SRC)
        self.assertIn('module.GetValues("name").Any(IsWeldControlSurfaceName)', SRC)

if __name__ == '__main__': unittest.main()
