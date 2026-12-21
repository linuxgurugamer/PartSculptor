"""Updated separator contracts; Unity runtime testing remains necessary."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE + (ROOT / 'PartSculptor/Welding/WeldPlanBuilder.cs').read_text()
LOADER = (ROOT / 'PartSculptor/Welding/Runtime/WeldedRuntimeLoader.cs').read_text()
class WeldDecouple(unittest.TestCase):
    def test_choice(self):
        for name in ('ModuleDecouple', 'ModuleAnchoredDecoupler', 'ModuleDecouplerBase', 'ModuleDynamicNodes'):
            self.assertIn('module = '+name+'\n        action = VisualOnly\n        handler = Separator', (Path(__file__).resolve().parents[2]/'GameData/PartSculptor/Rules.cfg').read_text())
        from weld_sources import ROOT
        self.assertIn('bool? IncludeSeparators;', (ROOT / 'Welding/WeldSession.cs').read_text())
        self.assertNotIn('!session.KeepSeparators.HasValue', SRC)
        self.assertIn('if (session.IncludeSeparators == false)', SRC)
        self.assertIn('Engine plate, decoupler or separator removed by choice', SRC)
        self.assertIn('ClearPreview();', SRC.split('if (separatorChoice != session.IncludeSeparators)',1)[1].split('GUILayout.Label',1)[0])
    def test_removal_label(self):
        self.assertIn('bool keep = GUILayout.Toggle(session.IncludeSeparators == true, "Include engine plates, decouplers, separators, wheels and landing gear without functionality");', SRC)
        self.assertIn('GUILayout.Toggle(session.IncludeSeparators == false', SRC)
        self.assertIn("Removal excludes branches disconnected from the reference part.", SRC)
    def test_config_guards(self):
        for arg in ('source.Config', 'previewText', 'configText'):
            self.assertIn('ValidateWeldDecoupleConfig(' + arg + ');', SRC)
        self.assertIn('ValidateWeldDecoupleConfig(config);', LOADER)
        self.assertIn('Any(WeldRules.IsVisualOnlyModule)', SRC)
        self.assertIn('source.Config = Copy(source.InputConfig);', SRC)
        self.assertIn('if (!IsWeldJettison(module)) source.Config.RemoveNode(module);', SRC)
        self.assertIn('source.CompoundVisualOnly = HasWeldCompound(p);', SRC)
        self.assertIn('plan.PartLookup[p].Modules.Where(m => m.ProducesModule', SRC)
