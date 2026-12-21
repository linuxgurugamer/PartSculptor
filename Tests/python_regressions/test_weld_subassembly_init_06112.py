"""Static integration contracts; stock craft loading and staging need KSP runtime tests."""
import unittest
from pathlib import Path
R=Path(__file__).resolve().parents[2]
L=(R/'PartSculptor/Welding/Runtime/WeldedRuntimeLoader.cs').read_text()
H=(R/'PartSculptor/Welding/Runtime/WeldEngineActivationHook.cs').read_text()
S=L.split('static ConfigNode BuildSubassemblySeed(',1)[1].split("// Janitor's Closet",1)[0]
G=H.split('private static bool BeforeForceActivate(',1)[1].split('private static bool IsWelded(',1)[0]
class WeldSubassemblyInitialization(unittest.TestCase):
    def test_stock_initialization_before_save(self):
        self.assertLess(S.index('ship.LoadShip(seed)'),S.index('ShipConstruction.SaveSubassembly(ship, name)'))
        self.assertNotIn('Instantiate(',S)
        self.assertIn('ship.parts.Count != 1',S)
        self.assertIn('copy.partInfo != info',S)
    def test_seed_contains_default_part_and_resources(self):
        for token in ('craft.AddNode("PART")','part.AddValue("part", info.name + "_"','foreach (PartModule module in prefab.Modules)','node.AddValue("name", module.moduleName)','resource.Save(part.AddNode("RESOURCE"))','Versioning.GetVersionString()'):
            self.assertIn(token,S)
        self.assertNotIn('module.Save(',S)
    def test_cleanup_and_global_restore(self):
        for token in ('finally','!editorParts.Contains(copy)','copy != info.partPrefab','Destroy(copy.gameObject)','ship.vesselDeltaV != editorShip.vesselDeltaV','ShipConstruction.ShipConfig = oldConfig','ShipConstruction.ShipManifest = oldManifest','ShipConstruction.ShipType = oldType'):
            self.assertIn(token,S)
        self.assertNotIn('EditorLogic.fetch.ship =',S)
    def test_phase_diagnostics(self):
        for token in ('"build seed"','"stock LoadShip"','"stock SaveSubassembly"','"verify saved craft"','Subassembly save failed during '):
            self.assertIn(token,S)
        self.assertIn('failure.Message.StartsWith("Subassembly save failed during "',L)
    def test_both_force_activate_overloads_and_early_parachute_detection(self):
        self.assertIn('new[] { typeof(bool) }',H)
        self.assertIn('null, Type.EmptyTypes, null)',H)
        self.assertIn('patch.Invoke(harmony, new object[] { noArgs, prefix, null, null, null })',H)
        for name in ('ModuleParachute','RealChuteModule','RealChuteFAR'):
            self.assertIn('moduleName == "'+name+'"',G)
        self.assertIn('if (!hasEngine && !hasParachute) return true;',G)
        self.assertIn('if (stageActivationDepth > 0) return true;',G)
if __name__=='__main__': unittest.main()
