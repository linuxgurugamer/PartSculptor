"""Updated separator contracts; Unity runtime testing remains necessary."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
SRC = (ROOT / 'PartSculptor/MorphedPartExporter.cs').read_text()
LOADER = (ROOT / 'PartSculptor/WeldedRuntimeLoader.cs').read_text()
class WeldDecouple(unittest.TestCase):
    def test_choice(self):
        for name in ('ModuleDecouple', 'ModuleAnchoredDecoupler', 'ModuleDecouplerBase', 'ModuleDynamicNodes'):
            self.assertIn('string.Equals(name, "'+name+'", StringComparison.OrdinalIgnoreCase)', SRC)
        self.assertIn('!includeWeldSeparators.HasValue', SRC)
        self.assertIn('includeWeldSeparators != false || !MorphedPartExporter.HasWeldSeparator(p)', SRC)
        self.assertIn('Engine plate, decoupler or separator removed by choice', SRC)
        self.assertIn('ClearPreview();', SRC.split('if (choice != includeWeldSeparators)',1)[1].split('GUILayout.Label',1)[0])
    def test_removal_label(self):
        self.assertIn("Remove engine plates, decouplers, separators, and anything downstream from the top welded part from the weld", SRC)
        self.assertIn("new GUIStyle(GUI.skin.toggle) { wordWrap = true }", SRC)
        self.assertIn("Removing also excludes branches no longer connected to the welding reference part.", SRC)
    def test_config_guards(self):
        for arg in ('source.Config', 'previewText', 'configText'):
            self.assertIn('ValidateWeldDecoupleConfig(' + arg + ');', SRC)
        self.assertIn('ValidateWeldDecoupleConfig(config);', LOADER)
        self.assertIn('Any(IsWeldSeparatorModule)', SRC)
        self.assertIn('source.Config = Copy(source.Config);', SRC)
        self.assertIn('if (!IsWeldJettison(module)) source.Config.RemoveNode(module);', SRC)
        self.assertIn('source.CompoundVisualOnly = HasWeldCompound(p);', SRC)
        self.assertIn('if (!removeFunctionality && !HasWeldSeparator(p))', SRC)
