"""Source contracts for the optional experimental runtime loader (not Unity execution)."""
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2]
L = (R/'PartSculptor/Welding/Runtime/WeldedRuntimeLoader.cs').read_text()
from weld_sources import EXPORT_SOURCE
E = EXPORT_SOURCE
G = (R/'PartSculptor/ProceduralPartGenerator.cs').read_text()
C = (R/'PartSculptor/Welding/Runtime/KBFilter.cs').read_text()

class WeldRuntimeInsert(unittest.TestCase):
    def test_only_completed_export(self):
        draw = E.split('static void DrawWeldComplete(int id)',1)[1].split('static GUIStyle InvalidNameStyle',1)[0]
        for token in ('Insert part (experimental)', 'completedWeld.Destination', 'weldLiveLoad == null', 'WeldedRuntimeLoader.InsertWeldedPart(completedWeld.PartName, completedWeld.Destination)', 'enabled && !loading', 'Restart game...', 'Close'):
            self.assertIn(token, draw)
        self.assertLess(E.index('string destination = WeldedPartExporter.Export('), E.index('weldCompletionPending = true;'))
    def test_completion_survives_session_reset(self):
        from weld_sources import method
        finish = method(E, 'static void FinishWeldExport()')
        steps = ['WeldedPartExporter.Export(fresh)', 'completedWeld = new CompletedWeld(fresh, destination)',
                 'weldCompletionPending = true']
        positions = [finish.index(step) for step in steps]
        self.assertEqual(positions, sorted(positions))
        reset = method(E, 'static void ClearWeldCache()')
        self.assertIn('session = new WeldSession()', reset)
        self.assertNotIn('completedWeld =', reset)
        draw = method(E, 'static void DrawWeldComplete(int id)')
        self.assertNotIn('session.', draw)
        self.assertIn('completedWeld.SaveAsSubassembly ? "Insert subassembly', draw)
        self.assertIn('PartName = plan.PartName;', E)
        self.assertIn('SaveAsSubassembly = plan.SaveAsSubassembly;', E)
        self.assertIn('Destination = destination;', E)
        self.assertIn('PartExportPaths.NameError(name)', L)

    def test_single_export_and_stock_loaders(self):
        for token in ('PartExportPaths.WeldExportUrl(name, destination)', 'DatabaseLoaderModel_MU', 'Directory.GetFiles(destination, "texture_*")', 'LoadAsset(assetLoader, file, path)', 'database.databaseTexture.Add(texture)', 'database.databaseModel.Add(loadedModel)', 'typeof(UrlDir.UrlConfig[])', 'new object[] { new[] { source } }', 'database.GetModelPrefab(url + "/model") != loadedModel'):
            self.assertIn(token,L)
        self.assertLess(L.index('database.databaseTexture.Add(texture)'),L.index('CreateLoader("DatabaseLoaderModel_MU")'))
        for forbidden in ('StartLoad(', 'Recompile =', 'SpawnPart(', 'OnPodSpawn(', 'AddExperimentalPart('):
            self.assertNotIn(forbidden,L)
    def test_guard_duplicate_and_lock(self):
        for token in ('attempted.Contains(normalized)', 'FindPart(name) != null', 'EditorLogic.SelectedPart != null', 'lockedEditor.Lock(true, true, true, LockName)', 'lockedEditor.Unlock(LockName)', 'finally', 'StopAllCoroutines()'):
            self.assertIn(token,L)
    def test_conditional_configs_and_localization(self):
        for token in ('ResolveConditions(config)', 'node.name = match.Groups[1].Value', 'parent.RemoveNode(node)', 'Array.IndexOf(after, before[index])', 'ResolveExportLocalization(destination', 'Unsupported live-load NEEDS identifier'):
            self.assertIn(token,L)
        self.assertLess(L.index('PrepareConfig(config, destination);'),L.index('GeneratedEditorPart.ResolveGeneratedDirectory('))
    def test_verified_prefab_and_catalog(self):
        self.assertIn('FindModuleImplementing<Welded>() == null',L)
        self.assertIn('EditorPartList.Instance.Refresh()',L)
        self.assertIn('return HasWeldedModule(avPart);',C)
        self.assertNotIn('parts.Contains(avPart)',C)
        self.assertIn('internal static UrlDir ResolveGeneratedDirectory(',G)
        self.assertIn('internal static UrlDir.UrlFile FindOrCreateFile(',G)
    def test_failure_preserves_export(self):
        self.assertIn('if (!compilerStarted && database != null)',L)
        self.assertIn('The export is saved. Restart KSP to load it.',L)
        self.assertNotIn('Directory.Delete(',L)
        self.assertNotIn('File.Delete(',L)
        self.assertIn('Welding/Runtime/WeldedRuntimeLoader.cs',(R/'PartSculptor/PartSculptor.csproj').read_text().replace(chr(92), '/'))

if __name__ == '__main__': unittest.main()
