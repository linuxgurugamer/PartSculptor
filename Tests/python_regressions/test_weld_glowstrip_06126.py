"""Source checks for weld-only omission of the incompatible GlowStrips controller."""
import unittest
from pathlib import Path
E = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
class WeldGlowStrip(unittest.TestCase):
    def test_exact_weld_only_name(self):
        body = E.split('static bool IsWeldGlowStrip(',1)[1].split('static bool HasWeldGlowStrip(',1)[0]
        self.assertIn('return type == "GlowStripX";', body)
        self.assertNotIn('ModuleLight', body)
        self.assertNotIn('GlowStripX', E.split('HashSet<string> AlwaysOmit',1)[1].split('};',1)[0])
    def test_omission_before_index_planning(self):
        baked = E.split('static bool IsBakedWeldModule(',1)[1].split('static IEnumerable<ConfigNode> WeldConfigModules(',1)[0]
        self.assertIn('if (IsWeldGlowStrip(type)) return true;', baked)
        retained = E.split('static bool RetainWeldConfigModule(',1)[1].split('static void RemapWeldThrustProviderIndex(',1)[0]
        self.assertIn('!IsBakedWeldModule(source.Part, module)', retained)
        self.assertIn('if (RetainWeldConfigModule(source, module))', E.split('static ConfigNode BuildWeldedConfig(',1)[1])
    def test_warning_for_live_or_configured_module(self):
        self.assertIn('if (HasWeldGlowStrip(p)) result |= WeldFeatures.GlowStrip;', E)
        self.assertIn('if ((features & WeldFeatures.GlowStrip) != 0)\n                messages.Add(WeldGlowStripWarning);', E)
        detect = E.split('static bool HasWeldGlowStrip(',1)[1].split('internal static void ValidateWeldGlowStripConfig(',1)[0]
        self.assertIn('IsWeldGlowStrip(module.moduleName)', detect)
        self.assertIn('WeldConfigModules(cfg)', detect)
    def test_preview_and_export_cannot_readd(self):
        self.assertIn('MorphedPartExporter.ValidateWeldGlowStripConfig(previewText);', E)
        self.assertIn('ValidateWeldGlowStripConfig(configText);', E)
        validator = E.split('internal static void ValidateWeldGlowStripConfig(',1)[1].split('static bool IsWeldPartInfo(',1)[0]
        self.assertIn('m.GetValues("name").Any(IsWeldGlowStrip)', validator)
        self.assertIn('throw new InvalidOperationException', validator)
    def test_report_describes_limitation(self):
        self.assertIn('else if (IsWeldGlowStrip(type)) comment("    " + WeldGlowStripWarning);', E)
        self.assertIn('interactive color, brightness and on/off controls are not retained', E)
if __name__ == '__main__': unittest.main()
