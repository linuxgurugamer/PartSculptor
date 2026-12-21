"""Source integration contracts; KSP runtime behavior requires an in-game test."""
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
EXP=EXPORT_SOURCE
GEN=(ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
BUILD=EXP.split('internal static string BuildGeneratedConfigText(',1)[1].split('internal static string ExportGenerated(',1)[0]
from weld_sources import ROOT as source_dir
VALIDATE = ''.join((source_dir / f).read_text() for f in ('Export/PartExportValidator.cs', 'Export/Morphed/MorphedPartValidator.cs', 'Export/GeneratedPartValidator.cs'))
class GeneratedSculptor0628(unittest.TestCase):
    def test_generated_config_includes_one_explicit_module(self):
        self.assertEqual(BUILD.count('cfg.AddNode("MODULE").AddValue("name","ModulePartSculptor")'),1)
        self.assertNotIn('ExcludePartSculptor',BUILD)
        self.assertNotIn('PartSculptorBakedExport',BUILD)
        self.assertIn('ModulePartSculptorDoor',BUILD)
        self.assertIn('fuelConfig.Append(cfg,primitive)',BUILD)
    def test_generated_validation_requires_module_and_rejects_optouts(self):
        self.assertIn('type == "ModulePartSculptor"',VALIDATE)
        self.assertIn('sculptors != 1 || markers != 0 || cfg.GetValues("PartSculptorBakedExport").Length != 0',VALIDATE)
        self.assertIn('if (markers > 1',VALIDATE)
        self.assertIn('if (PartExportPolicy.IsBaked(type) && !PartExportPolicy.ShouldOmit(type))',VALIDATE)
        self.assertEqual(EXP.count('GeneratedPartValidator.Validate(cfg,name)'),2)
        self.assertIn('GeneratedPartValidator.Validate(draft, exportPartName)',GEN)
    def test_prefab_verified_before_either_placement_path(self):
        body=GEN.split('IEnumerator InstantiateGenerated(',1)[1].split('void OnGUI()',1)[0]
        self.assertLess(body.index('SaveGeneratedEditorPart('),body.index('GeneratedEditorPart.Register('))
        for call in ('OnPodSpawn(info)','SpawnPart(info)'):
            self.assertLess(body.index('info.partPrefab.FindModuleImplementing<ModulePartSculptor>()'),body.index(call))
    def test_weld_exclusion_still_path_based(self):
        cfg=(ROOT/'GameData/PartSculptor/Rules.cfg').read_text()
        self.assertIn('path = PartSculptor/GeneratedParts\n        action = Exclude',cfg)
        self.assertIn('WeldRules.ExcludedModule(p)',EXP)
