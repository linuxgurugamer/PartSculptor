"""Source integration checks; Unity/KSP and Janitor's Closet must be tested in-game."""
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
E = EXPORT_SOURCE
L = (R/'PartSculptor/Welding/Runtime/WeldedRuntimeLoader.cs').read_text()
C = (R/'PartSculptor/Welding/Runtime/KBFilter.cs').read_text()
P = (R/'PartSculptor/PartSculptor.cs').read_text()
class WeldSubassemblyAndJanitor(unittest.TestCase):
    def test_optional_destination_and_preview(self):
        for t in ('session.SaveAsSubassembly = false;', 'Save as subassembly instead of a regular catalog part (experimental)', 'SaveAsSubassembly = plan.SaveAsSubassembly;', 'ValidateWeldDestination(previewText, session.SaveAsSubassembly)', 'ValidateWeldDestination(configText, subassemblyOnly)', 'completedWeld.SaveAsSubassembly ? "Insert subassembly (experimental)"'):
            self.assertIn(t,E)
        self.assertIn('session.SaveAsSubassembly = subassembly;\n                    session.Invalidate();\n                    ClearPreview();\n                    confirmWeldWarning = false;',E)
    def test_hidden_definition_is_still_registered(self):
        self.assertIn('if (subassemblyOnly) cfg.SetValue("category", "none", true);', E)
        self.assertIn('weldedMarker.AddValue("subassemblyOnly", "True")',E)
        self.assertIn('[KSPField] public bool subassemblyOnly = false;',P)
        self.assertIn('p => !WeldedRuntimeLoader.IsSubassemblyOnly(p)',C)
        self.assertIn('if (WeldedRuntimeLoader.IsSubassemblyOnly(avPart)) return false;',C)
        self.assertLess(L.index('RememberSessionPart(info, database, loader);'),L.index('subassemblyPath = SaveWeldedSubassembly(info, name);'))
    def test_subassembly_stock_save_and_collision_guard(self):
        s=L.split('static string SaveWeldedSubassembly(',1)[1].split('static void SyncJanitorsCloset(',1)[0]
        for t in ('ValidateNewSubassemblyName(name);','BuildSubassemblySeed(info)','ship.LoadShip(seed)','ship.parts.Count != 1','ShipConstruction.SaveSubassembly(ship, name);','saved.GetNodes("PART")','Destroy(copy.gameObject);','ShipConstruction.ShipConfig = oldConfig;'):
            self.assertIn(t,s)
        self.assertIn('File.Exists(SubassemblyPath(name)) || ShipConstruction.SubassemblyExists(name)',L)
        self.assertIn('if (subassemblyPath != null && EditorPartList.Instance != null) EditorPartList.Instance.RefreshSubassemblies();',L)
        self.assertNotIn('EditorLogic.fetch.ship =',s)
    def test_janitor_index_uses_existing_scanner_and_current_config(self):
        s=L.split('static void SyncJanitorsCloset(',1)[1].split('static string Normalize(',1)[0]
        for t in ('JanitorsCloset.ModFilterWindow','InitialPartsScan','"modHash", "sizeHash", "resourceHash", "partModuleHash"','hashes.All(contains)','configs.Concat(liveConfigs).Concat(new[] { source })','scan.Invoke(window, new object[] { new List<AvailablePart> { info } })'):
            self.assertIn(t,s)
        self.assertNotIn('RemoveFilter',s)
        self.assertNotIn('resetAll',s)
        self.assertNotIn('enabledState',s)
        self.assertIn('if (refresh) SyncJanitorsCloset(info, saved.Source);',L)
        self.assertIn('SyncJanitorsCloset(info, source);',L)
    def test_failure_recovery_and_success(self):
        self.assertIn('current.SubassemblyOnly = subassemblyOnly;',L)
        self.assertIn('set category to a normal part category and subassemblyOnly = False',L)
        self.assertIn('Open the editor\'s advanced Subassemblies category to select it.',L)
        self.assertLess(L.index('subassemblyPath = SaveWeldedSubassembly(info, name);'),L.index('current.Success = true;'))
if __name__=='__main__': unittest.main()
