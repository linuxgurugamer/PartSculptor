"""Source contracts; Unity runtime geometry still needs in-game verification."""
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
S=(ROOT/'PartSculptor/MorphedPartExporter.cs').read_text()
class CompoundWeld(unittest.TestCase):
    def test_choice_and_effective_selection(self):
        for name in ('CModuleStrut','CModuleLinkedMesh','CModuleFuelLine'):
            self.assertIn('string.Equals(name, "'+name+'"', S)
        self.assertIn('!includeWeldCompounds.HasValue',S)
        self.assertIn('"Include them for show"',S)
        self.assertIn('"Remove them from the weld"',S)
        self.assertIn('selected.RemoveAll(p => !effective.Contains(p))',S)
        self.assertIn('"Compound part removed by choice"',S)
        self.assertIn('"Disconnected by compound removal"',S)
        self.assertIn('BuildWeldedConfigText(weldAnchor, SelectedWeldParts()',S)
        self.assertIn('ExportWelded(weldAnchor, SelectedWeldParts()',S)
    def test_visual_only(self):
        self.assertIn('IsWeldVisualSwitcher(module) || IsWeldCompoundModule(type)',S)
        self.assertIn('source.CompoundVisualOnly = HasWeldCompound(p)',S)
        self.assertIn('if (source.CompoundVisualOnly) ValidateGeometry(beforeRender, beforeSolid, true)',S)
        self.assertIn('if (!visualOnly && solidCount == beforeSolid)',S)
        self.assertIn('if (solidCount == 0) throw',S)
        self.assertIn('else PrepareExportColliders(source.Model)',S)
        self.assertIn('ValidateWeldCompoundConfig(configText)',S)
        self.assertIn('ValidateWeldCompoundConfig(previewText)',S)
        self.assertIn('ValidateWeldCompoundConfig(config)',(ROOT/'PartSculptor/WeldedRuntimeLoader.cs').read_text())
