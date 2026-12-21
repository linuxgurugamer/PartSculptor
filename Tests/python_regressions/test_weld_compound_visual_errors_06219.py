"""Source-level regression checks; actual Unity/PAW behavior needs KSP."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE
S = EXPORT_SOURCE

def section(start, end):
    return S.split(start, 1)[1].split(end, 1)[0]

class VisualOnlyCompoundErrors(unittest.TestCase):
    def test_omitted_controllers_do_not_enter_error_or_warning_groups(self):
        report = section('internal static string GetWeldModuleWarnings(', 'static void AddWeldWarningGroup(')
        self.assertLess(report.index('|| HasWeldCompound(part)) continue;'), report.index('PartConfigLoader.LoadOriginal(part)'))
        self.assertLess(report.index('|| HasWeldCompound(part)) continue;'), report.index('AddWeldWarningReason('))
        features = section('internal static WeldFeatures GetWeldFeatures(', 'static bool IsWeldWarningMetadata(')
        self.assertLess(features.index('|| HasWeldCompound(p)) continue;'), features.index('configs[p] = config'))
        self.assertIn('GetWeldModuleWarnings(EffectiveWeldSelection()', S)
        self.assertIn('GetWeldModuleWarnings(selectedParts,', S)
        self.assertIn('GetWeldModuleWarnings(parts, useOriginalConfig, removeFunctionality, experimentalWarnings: yellow, removeWheelModules: sources[0].RemoveWheelModules, ignores: sources[0].InstanceIgnores, configsCache: cache)', S)

    def test_discarded_controllers_do_not_trigger_functional_validation(self):
        for start, end, guard in (
            ('internal static bool HasWeldParachute(', 'internal static void ValidateWeldParachuteConfig(', 'HasWeldCompound(p) || HasWeldVisualOnlyPart(p)) return false;'),
            ('internal static bool HasWeldDeployable(', 'internal static bool HasWeldSeparator(', 'HasWeldCompound(p) || HasWeldVisualOnlyPart(p)) return false;'),
            ('internal static int CountWeldControlSurfaces(', 'internal static string WeldControlSurfaceSelectionError(', 'HasWeldCompound(p) || HasWeldVisualOnlyPart(p)) return 0;'),
            ('internal static string WeldEngineConfigIdentity(', 'static string WeldEngineMismatch(', 'HasWeldCompound(part) || HasWeldVisualOnlyPart(part)) return null;'),
            ('internal static string FrozenSolarError(', 'internal static string WeldExclusionReason(', 'HasWeldCompound(p)'),
            ('internal static List<Collider> GetWeldHatches(', 'internal static string WeldHatchLabel(', 'WeldedPartExporter.HasWeldCompound(owner) || WeldedPartExporter.HasWeldVisualOnlyPart(owner)) continue;'),
            ('static void PlanWeldSolarPanels(', 'static void ', 'if (source.CompoundVisualOnly) continue;'),
        ):
            self.assertIn(guard, section(start, end))

    def test_actual_export_checks_and_choice_preserved(self):
        self.assertIn('if (draft.Selection.NeedCompound)', S)
        self.assertIn('RecordDiagnostic("yellow:compound",', S)
        self.assertIn('if (source.CompoundVisualOnly) ValidateGeometry(beforeRender, beforeSolid, true)', S)
        self.assertIn('if (solidCount == 0) throw', S)
        self.assertIn('Selected part has no exportable visible geometry', S)
        self.assertIn('ValidateWeldCompoundConfig(configText)', S)

if __name__ == '__main__': unittest.main()
