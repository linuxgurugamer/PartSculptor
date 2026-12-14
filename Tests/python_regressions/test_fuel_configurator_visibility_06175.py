"""Source checks; Unity lifecycle behavior must be tested in KSP."""
from pathlib import Path
import unittest
ROOT = Path(__file__).resolve().parents[2] / 'PartSculptor'
TOOL = (ROOT / 'EditorStretchTool.cs').read_text()
HOST = (ROOT / 'FuelSwitchConfigurator/FuelSwitchConfigurator.cs').read_text()

class FuelVisibility(unittest.TestCase):
    def test_visible_widget_required(self):
        self.assertIn('EditorLogic.fetch.ship.parts.Count > 0', TOOL)
        self.assertIn('current.fuelToolObject.activeInHierarchy', TOOL)
        self.assertIn('current.stockReference.gameObject.activeInHierarchy', TOOL)
        self.assertIn('if (!HasCraft || !stockReference.gameObject.activeInHierarchy)', TOOL)
        self.assertIn('if (instance == null || !EditorStretchTool.FuelWidgetVisible) return;', HOST)
        self.assertNotIn('With no craft, keep', HOST)

    def test_hidden_closes_and_prevents_gui_and_updates(self):
        for method, next_method in [('void OnGUI()', 'class Fuel'), ('void Update()', 'static bool IsCraftPart')]:
            body = HOST.split(method, 1)[1].split(next_method, 1)[0]
            self.assertIn('if (!EditorStretchTool.FuelWidgetVisible)', body)
            self.assertIn('CloseForHiddenWidgets();\n                return;', body)
        self.assertIn('fuelToolObject.SetActive(false);\n                    FuelSwitchConfigurator.EditorWindow.CloseForHiddenWidgets();', TOOL)
        self.assertIn('current = null;\n                FuelSwitchConfigurator.EditorWindow.CloseForHiddenWidgets();', TOOL)

    def test_release_lock_and_keep_edits(self):
        body = HOST.split('internal static void CloseForHiddenWidgets()', 1)[1].split('internal static bool SuspendForOtherTool()', 1)[0]
        for token in ['instance.selectingParts = instance.visible = false;', 'instance.pendingPartSelection = null;', 'instance.partSelectionDecision = 0;', 'instance.consumeSelectionClick = false;', 'instance.RefreshEditorLock();']:
            self.assertIn(token, body)
        self.assertNotIn('ClearConfiguration()', body)
        self.assertNotIn('HideWindow()', body)
