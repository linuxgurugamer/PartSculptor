"""Source-level checks for informational notice, runtime names and IVA count."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
F = S.split('internal static WeldFeatures GetWeldFeatures(',1)[1].split('// The warning follows',1)[0]
D = S.split('if (weldTab == WeldTab.Warnings)',1)[1].split('if (weldTab == WeldTab.Errors)',1)[0]
class WeldWarningDetails(unittest.TestCase):
    def test_original_notice_not_selectable(self):
        notice = D.split('if (weldUseOriginalConfig && showAdvancedWeldWarnings)',1)[1].split('if (hasCompounds)',1)[0]
        self.assertIn('GUILayout.Label(MorphedPartExporter.WeldOriginalMeshWarning', notice)
        self.assertNotIn('Toggle(', notice)
        self.assertNotIn('DrawWeldWarning(', notice)
        self.assertNotIn('(such as Restock)', S)
    def test_names_collected_from_unmapped_modules(self):
        self.assertIn('RetainedWeldModules(p, false, config, ignoredInstances: ignores)', F)
        self.assertIn('!retained.Contains(m)', F)
        self.assertIn('!IsWeldWarningMetadata(m.moduleName)', F)
        self.assertIn('unmappedModules.Add(m.moduleName +', F)
        self.assertIn(r'string.Join("\n  ", unmappedModules.ToArray())', S)
        self.assertIn('!liveUnmappedModules.SetEquals(weldUnmappedModules)', S)
        self.assertIn('WeldWarning(feature.Key, removeWeldFunctionality, weldUnmappedModules, keepWeldIVAAndCrew)', D)
        self.assertIn('WeldWarning(features, removeFunctionality, unmappedModules, sources[0].KeepIVAAndCrew)', S)
    def test_iva_warning_only_when_removed_or_multiple(self):
        self.assertIn('configs.Values.Sum(config => config.GetNodes("INTERNAL").Length)', F)
        self.assertIn('((removeFunctionality && !keepIVAAndCrew) || ivaCount > 1) && config.GetNodes("INTERNAL").Length > 0', F)
        self.assertIn('HasWeldSeparator(p) || HasWeldCompound(p)) continue;', F)
        self.assertIn('"IVA will be removed."', S)
        self.assertIn('removeFunctionality: removeWeldFunctionality', S)
        self.assertIn('removeFunctionality: removeFunctionality', S)
if __name__ == '__main__': unittest.main()
