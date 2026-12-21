"""Source contracts; integration with KSP's ConfigNode needs in-game validation."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE, FILES, method
SRC = EXPORT_SOURCE
UTIL = FILES['PartExportUtilities']
PARSER = method(UTIL, 'internal static ConfigNode ParseOriginalFile(') + method(UTIL, 'internal static ConfigNode FindOriginalPart(')
class OriginalSource0667(unittest.TestCase):
    def test_default_and_switch(self):
        from weld_sources import ROOT
        self.assertIn('UseOriginalConfig = true;', (ROOT / 'Welding/WeldSession.cs').read_text())
        self.assertIn('SelectionGrid(session.UseOriginalConfig ? 0 : 1,', SRC)
        self.assertIn('new[] { "Original config files", "After ModuleManager patches" }', SRC)
        switch = SRC.split('session.UseOriginalConfig = configSource == 0;', 1)[1].split('GUILayout.Label("Active config source:', 1)[0]
        self.assertIn('ClearPreview();', switch)
        self.assertIn('session.Invalidate(); confirmWeldWarning = false;', switch)
    def test_raw_disk_only(self):
        load = FILES['PartConfigLoader']
        self.assertIn('return File.ReadAllText(path);',load)
        self.assertIn('Resolve(part.partInfo, path, text, ParseOriginalFile(path, text))', load)
        self.assertIn('FindOriginalPart(info, path, root)', load)
        self.assertIn('ConfigNode.Parse(snapshot)', PARSER)
        self.assertIn('Path.GetExtension(path)', PARSER)
        self.assertNotIn('partConfig', load + PARSER)
        self.assertIn('if (result == null)', PARSER)
    def test_no_fallback_and_report(self):
        prepare = SRC.split('static List<WeldSource> PrepareWeld(',1)[1].split('static Vector3 WeldPoint',1)[0]
        self.assertIn('if (useOriginalConfig) throw new InvalidOperationException',prepare)
        self.assertEqual(prepare.count('source.Config ='),2) # assignment and null check
        self.assertIn('source.Config = useOriginalConfig ? original.Config : p.partInfo.partConfig;', prepare)
        self.assertIn('ReferenceEquals(source.Config, p.partInfo.partConfig)',prepare)
        self.assertIn('[weld-config]',prepare)
        self.assertIn('[live-only diagnostic]',SRC)
    def test_single_part_original_scalar_values(self):
        self.assertIn('if (!plan.UseOriginalConfig) CopyLiveNumbers(source, cfg, part, true);', SRC)
        self.assertIn('plan = replacement;\n                ClearPreview();', SRC)
if __name__ == '__main__': unittest.main()
