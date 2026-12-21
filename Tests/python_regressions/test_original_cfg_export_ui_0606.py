"""Original CFG export bypasses module selection; static model checks remain."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE, FILES
SRC = EXPORT_SOURCE
DRAW = SRC.split('static void Draw(int id)', 1)[1].split('internal static class ExportPartPathExtensions', 1)[0]
PLAN = SRC.split('internal static ExportPlan CreatePlan(', 1)[1].split('static void AddChoice(', 1)[0]
BUILD = SRC.split('static ConfigNode BuildConfig(', 1)[1].split('static void AddNode(', 1)[0]

class OriginalCfgExportUI0606(unittest.TestCase):
    def test_original_path_extension(self):
        self.assertIn('public static string GetPartFilePath(this Part part)', SRC)
        self.assertIn('Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GameData")', SRC)
        self.assertIn("part.GetPartGameDataFilePath().Replace('/', Path.DirectorySeparatorChar)", SRC)
        self.assertIn('Path.GetFullPath(part.GetPartFilePath())', FILES['PartConfigLoader'])
        self.assertIn('path.Substring(prefix.Length)', SRC)

    def test_hide_all_module_removal_controls_in_original_mode(self):
        module_ui = DRAW.split('if (plan.UseOriginalConfig)',1)[1].split('if (plan.HasEffects)',1)[0]
        raw, loaded = module_ui.split('else\n',1)
        for fragment in ('Review modules / modified static snapshot', 'Remove unsupported only', 'Remove all modules', 'choice.Remove = GUILayout.Toggle', 'plan.RemoveIVA = GUILayout.Toggle', 'Required removal:'):
            self.assertNotIn(fragment, raw)
            self.assertIn(fragment, loaded)
        self.assertIn('plan.FreezeEffects = GUILayout.Toggle', DRAW)
        self.assertIn('plan.DropSections = GUILayout.Toggle', DRAW)

    def test_original_module_definitions_are_copied_without_live_values(self):
        raw = PLAN.split('if (useOriginalConfig)',1)[1].split('PartModule match = null;',1)[0]
        self.assertIn('AddChoice(plan, ordinals, type, original, null, null);', raw)
        self.assertIn('continue;', raw)
        self.assertIn('if (!useOriginalConfig)\n                foreach (PartModule m in part.Modules)', PLAN)
        self.assertIn('if (PartExportPolicy.IsBaked(type)) continue;', PLAN)
        raw_output = BUILD.split('if (plan.UseOriginalConfig)',1)[1].split('if (choice.Remove)',1)[0]
        self.assertIn('cfg.AddNode(Copy(choice.Config));', raw_output)
        self.assertIn('continue;', raw_output)
        self.assertNotIn('CopyLiveNumbers', raw_output)

    def test_original_mode_not_blocked_by_removed_module_checks(self):
        block = SRC.split('internal string BlockReason',1)[1].split('internal void SelectUnsupported()',1)[0]
        self.assertIn('if (!UseOriginalConfig)', block)
        self.assertIn('HasEffects && !FreezeEffects', block)
        self.assertIn('UnsupportedSections.Count != 0 && !DropSections', block)
        keep = SRC.split('internal bool Keep(PartModule m)',1)[1].split('internal void Validate(',1)[0]
        self.assertIn('if (UseOriginalConfig)', keep)
        self.assertIn('c.Config.GetValue("name") == m.moduleName', keep)
        self.assertIn('return Modules.Exists(c => c.Live == m && !c.Remove);', keep)
