"""Source contracts for closing the inspector on all generator entry paths."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
GEN = (ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
INS = (ROOT/'PartSculptor/VesselInspector.cs').read_text()

class GeneratorClosesInspector0618(unittest.TestCase):
    def test_shared_open_closes_inspector_before_request(self):
        method = GEN.split('internal static void Open()', 1)[1].split('void Awake()', 1)[0]
        self.assertLess(method.index('if(instance==null||!HighLogic.LoadedSceneIsEditor)return;'), method.index('VesselInspectorHost.CloseForGenerator();'))
        self.assertLess(method.index('VesselInspectorHost.CloseForGenerator();'), method.index('instance.requestedOpen=true;'))
    def test_close_reuses_existing_cleanup_and_toolbar(self):
        method = INS.split('internal static void CloseForGenerator()', 1)[1].split('void CloseFromWindow()', 1)[0]
        self.assertIn('FindObjectOfType<EditorVesselInspector>()', method)
        self.assertIn('if (host.visible) host.CloseFromWindow();', method)
        close = INS.split('void CloseFromWindow()', 1)[1].split('protected void OnDisable()', 1)[0]
        self.assertIn('Hide();', close)
        self.assertIn('toolbarControl.SetFalse();', close)
        hide = INS.split('void Hide()', 1)[1].split('internal static void CloseForGenerator()', 1)[0]
        self.assertIn('ReleaseInspectOnlyLock();', hide)
        self.assertIn('visible = false;', hide)
