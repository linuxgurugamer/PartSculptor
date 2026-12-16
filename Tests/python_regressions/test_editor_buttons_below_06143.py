"""Source regression checks for editor tool layout and persisted preferences."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
EDITOR = (ROOT / 'PartSculptor/EditorStretchTool.cs').read_text()
SETTINGS = (ROOT / 'PartSculptor/ScaleSettingsWindow.cs').read_text()

class EditorButtonsBelow(unittest.TestCase):
    def test_layout_and_override(self):
        self.assertNotIn('ScaleUserSettings.EditorButtonsBelow || KSPShipyardInstalled', EDITOR)
        self.assertIn('3f * (buttonWorldWidth + gapWorld)', EDITOR)
        self.assertIn('Vector3.Dot(delta, rightAxis)', EDITOR)
        self.assertIn('bottom - rowGap - buttonWorldHeight * 0.5f', EDITOR)
        self.assertIn('const string modName = "KSPShipyard"', EDITOR)
        self.assertIn('AssemblyLoader.loadedAssemblies', EDITOR)
        self.assertIn('Directory.GetDirectories(gameData)', EDITOR)
        self.assertNotIn('if (!shipyardInstalled) buttonsBelow = requestedBelow;', SETTINGS)
        self.assertIn('PartSculptor editor tools are always below the stock buttons.', SETTINGS)

    def test_persist_and_cancel(self):
        for snippet in ('n.GetValue("editorButtonsBelow")', 'node.AddValue("editorButtonsBelow", buttonsBelowValue)',
                        'editorButtonsBelow = buttonsBelowValue;', 'EditorButtonsBelow = editorButtonsBelow,',
                        'editorButtonsBelow = snapshot.EditorButtonsBelow;', 'buttonsBelow = ScaleUserSettings.EditorButtonsBelow;',
                        'buttonsBelow = opened.ButtonsBelow;', 'weldPrefix, buttonsBelow,\n                hideWeldingInstructions, out error))'):
            self.assertIn(snippet, SETTINGS)

if __name__ == '__main__':
    unittest.main()
