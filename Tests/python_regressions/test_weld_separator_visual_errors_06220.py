"""Source-level contracts for separator warning reporting; runtime needs KSP."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
R = S.split('internal static string GetWeldModuleWarnings(', 1)[1].split('static void AddWeldWarningGroup(', 1)[0]

class SeparatorVisualErrors(unittest.TestCase):
    def test_configured_separator_modules_not_reported_as_visual_only(self):
        config = R.split('foreach (ConfigNode module in configured)',1)[1].split('foreach (PartModule module in WeldInstanceLiveModules(part, ignores))',1)[0]
        self.assertIn('bool separator = HasWeldSeparator(part);', R)
        self.assertLess(config.index('else if (separator) { omitted.Add(type); continue; }'), config.index('Visual-only part:'))
        self.assertLess(config.index('if (removeFunctionality)'), config.index('else if (separator)'))

    def test_live_separator_modules_not_reported_as_visual_only(self):
        live = R.split('foreach (PartModule module in WeldInstanceLiveModules(part, ignores))',1)[1]
        self.assertLess(live.index('if (separator && !removeFunctionality) continue;'), live.index('Visual-only part:'))
        self.assertIn('omitted.Contains(type)', live)
        self.assertIn('!retained.Contains(module)', live)

    def test_choice_notice_and_validation_remain(self):
        self.assertIn('DrawWeldWarning("yellow:separator",', S)
        self.assertIn('yellow.Add("* " + WeldSeparatorChoiceWarning', S)
        self.assertIn('ValidateWeldDecoupleConfig(configText)', S)
        self.assertIn('Selected part has no exportable solid collider', S)
        self.assertIn('Jettison disabled:', R)
        self.assertIn('GetWeldModuleWarnings(parts, useOriginalConfig, removeFunctionality, experimentalWarnings: yellow, removeWheelModules: sources[0].RemoveWheelModules, ignores: sources[0].InstanceIgnores)', S)

if __name__ == '__main__': unittest.main()
