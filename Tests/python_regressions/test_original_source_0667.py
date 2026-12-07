"""Source contracts; integration with KSP's ConfigNode needs in-game validation."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2]/'PartSculptor/MorphedPartExporter.cs').read_text()
class OriginalSource0667(unittest.TestCase):
    def test_default_and_switch(self):
        self.assertIn('weldUseOriginalConfig = true;', SRC)
        self.assertIn('SelectionGrid(weldUseOriginalConfig ? 0 : 1,', SRC)
        self.assertIn('new[] { "Original config files", "After ModuleManager patches" }', SRC)
        switch = SRC.split('weldUseOriginalConfig = configSource == 0;', 1)[1].split('GUILayout.Label("Active config source:', 1)[0]
        self.assertIn('ClearPreview();', switch)
        self.assertIn('++weldRevision; confirmWeldWarning = false;', switch)
    def test_raw_disk_only(self):
        load = SRC.split('static ConfigNode LoadOriginalConfig(',1)[1].split('internal static ExportPlan CreatePlan(',1)[0]
        self.assertIn('string snapshot = File.ReadAllText(path);',load)
        self.assertIn('ConfigNode.Parse(snapshot)',load)
        self.assertIn('Path.GetExtension(path)',load)
        self.assertNotIn('partConfig', load)
        self.assertIn('if (result == null)',load)
    def test_no_fallback_and_report(self):
        prepare = SRC.split('static List<WeldSource> PrepareWeld(',1)[1].split('static Vector3 WeldPoint',1)[0]
        self.assertIn('if (useOriginalConfig) throw new InvalidOperationException',prepare)
        self.assertEqual(prepare.count('source.Config ='),2) # assignment and null check
        self.assertIn('source.Config = useOriginalConfig ? originalPlan.Source : p.partInfo.partConfig;', prepare)
        self.assertIn('ReferenceEquals(source.Config, p.partInfo.partConfig)',prepare)
        self.assertIn('[weld-config]',prepare)
        self.assertIn('[live-only diagnostic]',SRC)
    def test_single_part_original_scalar_values(self):
        self.assertIn('if (!plan.UseOriginalConfig) CopyLiveNumbers(source, cfg, part, true);', SRC)
        self.assertIn('plan = replacement;\n                ClearPreview();', SRC)
if __name__ == '__main__': unittest.main()
