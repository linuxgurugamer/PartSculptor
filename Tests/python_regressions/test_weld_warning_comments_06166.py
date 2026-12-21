"""Source-level contracts for recording welding warnings in the marker report."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE
S = EXPORT_SOURCE
W = S.split('static void WriteWeldWarningComments(',1)[1].split('static string WeldReport(',1)[0]
R = S.split('static string WeldReport(',1)[1].split('static void ValidateWeldStackNodeIds(',1)[0]
class WeldWarningComments(unittest.TestCase):
    def test_final_parts_and_shared_warning_builders(self):
        for token in ('sources.Select(source => source.Part).ToArray()', 'WeldWarning(features, removeFunctionality, unmappedModules, sources[0].KeepIVAAndCrew)', 'GetWeldModuleWarnings(parts, useOriginalConfig, removeFunctionality, experimentalWarnings: yellow, removeWheelModules: sources[0].RemoveWheelModules, ignores: sources[0].InstanceIgnores, configsCache: cache)', 'if (useOriginalConfig && WeldSettings.WarnOriginalConfig)', 'WeldOriginalMeshWarning', 'parts.Any(HasWeldCompound)', 'parts.Any(HasWeldSeparator)'):
            self.assertIn(token, W)
    def test_separate_severity_comment_lines(self):
        for token in ('new StringReader(message)', 'reader.ReadLine()', 'comment("[" + severity + "] " + line)', 'writeLines("YELLOW", message)', 'writeLines("RED", red)', 'comment("  None.")'):
            self.assertIn(token, W)
        self.assertIn('Append("// ").AppendLine(WeldCommentSafe(line))', R)
        self.assertIn('WriteWeldWarningComments(comment, sources, removeFunctionality, plan.Configs);', R)
    def test_regenerated_inside_marker(self):
        self.assertIn('Regex.Escape(WeldCommentBegin)', S)
        self.assertIn('depth == 2 && topNode == "MODULE"', S)
        self.assertIn('return AddWeldReport(text.ToString(), sources, removeFunctionality);', S)
        self.assertIn('configText = AddWeldReport(configText, sources, removeFunctionality);', S)
if __name__ == '__main__': unittest.main()
