"""Offline structural checks for session clearing; runtime testing requires KSP."""
import unittest
from pathlib import Path
from source_layout import S, section
class ClearSession(unittest.TestCase):
    def test_reset(self):
        clear = section('void ClearConfiguration()')
        for token in ('part = null', 'imported = null', 'externalImport = false', 'setups.Clear()', 'previewSections.Clear()', 'undo.Clear(); redo.Clear()', 'historyRestored = true', 'activePane = requestedPane = EditorPane.Part', 'RefreshEditorLock()', 'pickingResources = pickingRatio = false', 'replacementProblems.Clear()', 'SetStatus("", false)'):
            self.assertIn(token, clear)
        for token in ('PlayerPrefs', 'File.Delete', 'systemCopyBuffer', 'consumeSelectionClick = false'):
            self.assertNotIn(token, clear)
    def test_close_and_clear(self):
        self.assertIn('internal static void OpenFromWidget()', S)
        self.assertNotIn('AddToAllToolbars(', S)
        self.assertIn('visible = false;\n            sculptedMode = weldedMode = false;', S)
        self.assertIn('saveWeldedFuel = null;\n            ClearConfiguration();', S)
        self.assertIn('GUILayout.Button("Clear", GUILayout.Width(70))', S)
        self.assertIn('if (clearRequested && Event.current.type == EventType.Layout)\n                ClearConfiguration();', S)
        self.assertIn('if (closeRequested)\n            {\n                HideWindow();', S)
