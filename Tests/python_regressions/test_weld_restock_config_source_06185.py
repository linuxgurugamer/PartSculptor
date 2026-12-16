"""Source-level checks for the mandatory patched config basis on ReStock welds."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()

class WeldReStockConfigSource06185(unittest.TestCase):
    def test_model_path_fallback_detection(self):
        detection = SRC.split('static bool IsReStockModelPath(string path)', 1)[1].split('static string WeldPathExclusion', 1)[0]
        self.assertIn('normalized.StartsWith("ReStock/", StringComparison.OrdinalIgnoreCase)', detection)
        self.assertIn('normalized.StartsWith("GameData/", StringComparison.OrdinalIgnoreCase)', detection)
        self.assertIn('config.GetNodes("MODEL").Any(node => IsReStockModelPath(node.GetValue("model")))', detection)
        self.assertIn('IsReStockModelPath(model.GetChild(i).name)', detection)
        self.assertNotIn('partUrl', detection)
    def test_selection_and_preview_invalidation(self):
        refresh = SRC.split('static void RefreshWeldConfigRequirement()', 1)[1].split('static void RefreshWeldModuleWarnings()', 1)[0]
        for token in ('EffectiveWeldSelection().Any(MorphedPartExporter.UsesReStockWeldModel)', 'weldRequiresPatchedConfig = required;', 'if (required && weldUseOriginalConfig)', 'weldUseOriginalConfig = false;', 'ClearPreview();', 'confirmWeldWarning = false;'):
            self.assertIn(token, refresh)
        self.assertNotIn('weldUseOriginalConfig = true', refresh)
        self.assertIn('RefreshWeldConfigRequirement();\n            RefreshWeldModuleWarnings();', SRC)
    def test_hidden_original_choice_and_export_guard(self):
        draw = SRC.split('static void DrawWeld(int id)', 1)[1].split('bool staticOnly =', 1)[0]
        self.assertRegex(draw, r'if \(weldRequiresPatchedConfig\)\s+GUILayout.Label')
        self.assertRegex(draw, r'else\s+\{\s+int configSource = GUILayout.SelectionGrid')
        prepare = SRC.split('static List<WeldSource> PrepareWeld(', 1)[1]
        self.assertLess(prepare.index('if (ReStockInstalled || parts.Any(UsesReStockWeldModel)) useOriginalConfig = false;'), prepare.index('source.Config = useOriginalConfig ?'))
        validate = SRC.split('static void ValidateWeldWarning()', 1)[1].split('static void OpenPreview()', 1)[0]
        self.assertIn('selectedParts.Any(MorphedPartExporter.UsesReStockWeldModel)', validate)

if __name__ == '__main__': unittest.main()
