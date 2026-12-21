"""Static integration checks; scene lifetime and KSP catalog behavior need in-game testing."""
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2]
L = (R/'PartSculptor/Welding/Runtime/WeldedRuntimeLoader.cs').read_text()
P = L.split('IEnumerator Register(string name, string destination)',1)[1]
RESTORE = L.split('static void RestoreSessionParts(',1)[1].split('void OnDestroy()',1)[0]

class WeldRuntimeRevert(unittest.TestCase):
    def test_remember_only_verified_compiled_part(self):
        self.assertLess(P.index('yield return work;'), P.index('RememberSessionPart(info, database, loader);'))
        self.assertLess(P.index('FindModuleImplementing<Welded>() == null'), P.index('RememberSessionPart(info, database, loader);'))
        self.assertLess(P.index('RememberSessionPart(info, database, loader);'), P.index('EditorPartList.Instance.Refresh()'))
    def test_keep_model_part_and_icon(self):
        for token in ('PreservePrefab(loadedModel);', 'PreservePrefab(info.partPrefab.gameObject);', 'PreservePrefab(info.iconPrefab);', 'DontDestroyOnLoad(persistentPrefabs);', 'persistentPrefabs.SetActive(false);', 'prefab.transform.SetParent(persistentPrefabs.transform, false);', 'prefab.scene.name == "DontDestroyOnLoad"'):
            self.assertIn(token,L)
    def test_session_registry_survives_editor_destroy(self):
        self.assertIn('static readonly Dictionary<string, SessionPart> sessionParts',L)
        destroy = L.split('void OnDestroy()',1)[1].split('internal static bool Busy',1)[0]
        self.assertNotIn('sessionParts.Clear()',destroy)
        self.assertNotIn('Destroy(persistentPrefabs)',destroy)
        self.assertIn('saved.Database != GameDatabase.Instance || saved.Loader != PartLoader.Instance',RESTORE)
    def test_restore_only_missing_record(self):
        self.assertLess(RESTORE.index('var info = FindPart(pair.Key);'), RESTORE.index('if (info == null)'))
        self.assertLess(RESTORE.index('saved.Info.partPrefab == null'), RESTORE.index('PartLoader.LoadedPartsList.Add(saved.Info);'))
        self.assertNotIn('CompileParts',RESTORE)
        self.assertNotIn('LoadedPartsList.Clear',RESTORE)
    def test_wait_for_new_catalog(self):
        self.assertIn('RestoreSessionParts("editor Awake", false);',L)
        start=L.split('IEnumerator Start()',1)[1].split('static bool DatabaseReady()',1)[0]
        self.assertIn('!PartCategorizer.Ready',start)
        self.assertIn('RestoreSessionParts("editor ready", true);',start)
        self.assertIn('if (refresh && available && EditorPartList.Instance != null)',RESTORE)
        self.assertIn('EditorPartList.Instance.Refresh();',RESTORE)
    def test_keep_gameplay_restrictions(self):
        self.assertIn('HighLogic.CurrentGame.Mode == Game.Modes.SANDBOX',RESTORE)
        self.assertIn('saved.InitialAmount == int.MaxValue && info.amountAvailable == 0',RESTORE)
        self.assertIn('ResearchAndDevelopment.PartTechAvailable(info)',RESTORE)
        self.assertIn('ResearchAndDevelopment.PartModelPurchased(info)',RESTORE)
        self.assertNotIn('AddExperimentalPart(',L)
        self.assertNotIn('PurchasePart(',L)

if __name__ == '__main__': unittest.main()
