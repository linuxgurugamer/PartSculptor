"""Source contracts for accurate weld warning categories (KSP runtime test separately)."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
FEATURES = SRC.split('internal static WeldFeatures GetWeldFeatures(',1)[1].split('internal static string WeldRemoveLabel',1)[0]
WARN = SRC.split('internal static string WeldWarning(',1)[1].split('// Match configured instances',1)[0]
LABEL = SRC.split('internal static string WeldRemoveLabel(',1)[1].split('internal static string WeldWarning',1)[0]
class WeldWarning0641(unittest.TestCase):
    def test_iva_and_crew_detected_independently(self):
        self.assertIn('if (p.CrewCapacity > 0) partFeatures |= WeldFeatures.Crew;', FEATURES)
        self.assertIn('if (((removeFunctionality && !keepIVAAndCrew) || ivaCount > 1) && config.GetNodes("INTERNAL").Length > 0)', FEATURES)
        self.assertNotIn('return true', FEATURES)
    def test_iva_text_only_inside_iva_guard(self):
        self.assertIn('if ((features & WeldFeatures.IVA) != 0)\n                messages.Add(removeFunctionality && !keepIVAAndCrew ? "IVA will be removed."', WARN)
        self.assertIn('if ((features & WeldFeatures.IVA) != 0) items.Add("IVA");', LABEL)
        self.assertNotIn('Functional modules and one IVA are retained', SRC)
    def test_module_warnings_distinguish_config_and_runtime(self):
        self.assertIn('!IsBakedWeldModule(p, m)', FEATURES)
        self.assertIn('!retained.Contains(m)', FEATURES)
        self.assertIn('if ((features & WeldFeatures.ConfigModules) != 0)', WARN)
        self.assertIn('if ((features & WeldFeatures.RuntimeModules) != 0)', WARN)
    def test_cached_warning_and_live_revalidation(self):
        self.assertIn('features != weldFeatures', SRC)
        self.assertIn('string retainWarning = MorphedPartExporter.WeldWarning(features, false, weldUnmappedModules);', SRC)
        self.assertIn('if (liveFeatures != weldFeatures || !liveUnmappedModules.SetEquals(weldUnmappedModules))', SRC)
        self.assertIn('weldCacheDirty = true;', SRC.split('static void ValidateWeldWarning()',1)[1].split('static void OpenPreview()',1)[0])
    def test_plain_parts_no_warning(self):
        self.assertIn('if (features == WeldFeatures.None) return null;', WARN)
        self.assertIn('bool hasFunctionality = weldUseOriginalConfig || weldFeatures != MorphedPartExporter.WeldFeatures.None || !string.IsNullOrEmpty(weldModuleWarnings) || !string.IsNullOrEmpty(weldExperimentalModuleWarnings);', SRC)
        self.assertIn('(!hasFunctionality || confirmWeldWarning)', SRC)
