import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
S = (ROOT/'PartSculptor/ScaleSettingsWindow.cs').read_text()
from weld_sources import EXPORT_PATHS, EXPORT_SOURCE
E = EXPORT_SOURCE + '\n' + EXPORT_PATHS
class ExportPrefixWeldComplete(unittest.TestCase):
    def test_prefix_persistence(self):
        for key, field in [('exportPartNamePrefix','exportPrefix'),('weldPartNamePrefix','weldPrefix')]:
            self.assertIn('n.GetValue("'+key+'")', S)
            self.assertIn('node.AddValue("'+key+'", '+field+')', S)
        self.assertIn('exportPartNamePrefix = snapshot.ExportPartNamePrefix;', S)
        self.assertIn('weldPartNamePrefix = snapshot.WeldPartNamePrefix;', S)
    def test_suggestion(self):
        self.assertIn('welded ? ScaleUserSettings.WeldPartNamePrefix : ScaleUserSettings.ExportPartNamePrefix', E)
        self.assertIn('80 - prefix.Length - suffix.Length', E)
        self.assertIn('!NameInUse(candidate, parent)', E)
    def test_completion_only_on_success(self):
        draw = E.split('static void DrawWeld(int id)',1)[1].split('internal static void Open(',1)[0]
        self.assertIn('failed = false;\n                        weldCompletionPending = true;', draw)
        self.assertIn('weldCompletionPending && Event.current.type == EventType.Layout', E)
        complete = E.split('static void DrawWeldComplete(int id)',1)[1].split('static GUIStyle InvalidNameStyle(',1)[0]
        self.assertEqual(complete.count('GUI.Button('),3)
        self.assertIn('Insert part (experimental)',complete)
        self.assertIn('"Close"',complete)
        self.assertIn('status, wrap)',complete)
        self.assertIn('Confirm restart',complete)
        self.assertIn('Restart KSP to load the new part.',complete)
