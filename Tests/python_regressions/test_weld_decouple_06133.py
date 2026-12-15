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
        self.assertIn('includeWeldSeparators = false;', SRC)
        self.assertNotIn('!includeWeldSeparators.HasValue', SRC)
        self.assertIn('includeWeldSeparators != false || !MorphedPartExporter.HasWeldSeparator(p)', SRC)
        self.assertIn('Engine plate, decoupler or separator removed by choice', SRC)
        self.assertIn('ClearPreview();', SRC.split('if (keep != includeWeldSeparators)',1)[1].split('GUILayout.Label',1)[0])
    def test_removal_label(self):
        self.assertIn('bool keep = GUILayout.Toggle(includeWeldSeparators, "Include engine plates, decouplers, seperators, wheels and landing gear without functionality");', SRC)
        self.assertNotIn('GUILayout.Toggle(includeWeldSeparators == false', SRC)
        self.assertIn("When unchecked, engine plates, decouplers, separators and branches disconnected from the reference part are excluded.", SRC)
    def test_config_guards(self):
        for arg in ('source.Config', 'previewText', 'configText'):
            self.assertIn('ValidateWeldDecoupleConfig(' + arg + ');', SRC)
        self.assertIn('ValidateWeldDecoupleConfig(config);', LOADER)
        self.assertIn('Any(IsWeldSeparatorModule)', SRC)
        self.assertIn('source.Config = Copy(source.Config);', SRC)
        self.assertIn('if (!IsWeldJettison(module)) source.Config.RemoveNode(module);', SRC)
        self.assertIn('source.CompoundVisualOnly = HasWeldCompound(p);', SRC)
        self.assertIn('if (!removeFunctionality && !HasWeldSeparator(p))', SRC)
