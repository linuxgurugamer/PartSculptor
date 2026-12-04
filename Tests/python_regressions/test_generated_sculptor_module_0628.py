"""Source integration contracts; KSP runtime behavior requires an in-game test."""
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
EXP=(ROOT/'PartSculptor/MorphedPartExporter.cs').read_text()
GEN=(ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
BUILD=EXP.split('internal static string BuildGeneratedConfigText(',1)[1].split('internal static string ExportGenerated(',1)[0]
VALIDATE=EXP.split('internal static void ValidateEditedConfig(',1)[1].split('static ConfigNode Copy',1)[0]
class GeneratedSculptor0628(unittest.TestCase):
    def test_generated_config_includes_one_explicit_module(self):
        self.assertEqual(BUILD.count('cfg.AddNode("MODULE").AddValue("name","ModulePartSculptor")'),1)
        self.assertNotIn('ExcludePartSculptor',BUILD)
        self.assertNotIn('PartSculptorBakedExport',BUILD)
        self.assertIn('ModulePartSculptorDoor',BUILD)
        self.assertIn('fuelConfig.Append(cfg,primitive)',BUILD)
    def test_generated_validation_requires_module_and_rejects_optouts(self):
        self.assertIn('generated && type == "ModulePartSculptor"',VALIDATE)
        self.assertIn('sculptors != 1 || markers != 0 || cfg.GetValues("PartSculptorBakedExport").Length != 0',VALIDATE)
        self.assertIn('else if (markers > 1',VALIDATE)
        self.assertIn('else if (Baked.Contains(type))',VALIDATE)
        self.assertEqual(EXP.count('ValidateEditedConfig(cfg,name,generated: true)'),2)
        self.assertIn('ValidateEditedConfig(draft,exportPartName,generated: true)',GEN)
    def test_prefab_verified_before_either_placement_path(self):
        body=GEN.split('IEnumerator InstantiateGenerated(',1)[1].split('void OnGUI()',1)[0]
        self.assertLess(body.index('SaveGeneratedEditorPart('),body.index('GeneratedEditorPart.Register('))
        for call in ('OnPodSpawn(info)','SpawnPart(info)'):
            self.assertLess(body.index('info.partPrefab.FindModuleImplementing<ModulePartSculptor>()'),body.index(call))
    def test_weld_exclusion_still_path_based(self):
        path=EXP.split('static string WeldPathExclusion(',1)[1].split('internal static string WeldExclusionReason(',1)[0]
        self.assertIn('GeneratedPartsDirectory',path)
        self.assertIn('return "Procedural part"',path)
