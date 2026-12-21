"""Source contracts; Unity runtime geometry still needs in-game verification."""
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
S=EXPORT_SOURCE + (ROOT / 'PartSculptor/Welding/WeldPlanBuilder.cs').read_text()
class CompoundWeld(unittest.TestCase):
    def test_choice_and_effective_selection(self):
        for name in ('CModuleStrut','CModuleLinkedMesh','CModuleFuelLine'):
            self.assertIn('module = '+name+'\n        action = VisualOnly\n        handler = Compound', (ROOT/'GameData/PartSculptor/Rules.cfg').read_text())
        self.assertIn('!session.IncludeCompoundParts.HasValue',S)
        self.assertIn('"Include them for show"',S)
        self.assertIn('"Remove them from the weld"',S)
        self.assertIn('resolved.Connected.Contains(candidate)',S)
        self.assertIn('"Compound part removed by choice"',S)
        self.assertIn('"Disconnected from the reference part after exclusions"',S)
        self.assertIn('BuildWeldedConfig(WeldPlan plan)',S)
        self.assertIn('WeldedPartExporter.Export(fresh)',S)
    def test_visual_only(self):
        self.assertIn('IsWeldVisualSwitcher(module) || IsWeldCompoundModule(type)',S)
        self.assertIn('source.CompoundVisualOnly = HasWeldCompound(p)',S)
        self.assertIn('if (source.CompoundVisualOnly) ValidateGeometry(beforeRender, beforeSolid, true)',S)
        self.assertIn('if (!visualOnly && solidCount == beforeSolid)',S)
        self.assertIn('if (solidCount == 0) throw',S)
        self.assertIn('else PrepareExportColliders(source.Model)',S)
        self.assertIn('ValidateWeldCompoundConfig(configText)',S)
        self.assertIn('ValidateWeldCompoundConfig(previewText)',S)
        self.assertIn('ValidateWeldCompoundConfig(config)',(ROOT/'PartSculptor/Welding/Runtime/WeldedRuntimeLoader.cs').read_text())
