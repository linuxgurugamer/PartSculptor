"""Source checks for the common title-bar X and each window's close action."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2] / 'PartSculptor'

class WindowCloseButtonTests(unittest.TestCase):
    def test_shared_style_and_project(self):
        s = (ROOT / 'WindowCloseButton.cs').read_text()
        styles = (ROOT / 'RegisterToolbar.cs').read_text()
        for text in ('styleButtonSettingsStyle = new GUIStyle(GUI.skin.button)',
                     'new RectOffset(1, 1, 1, 1)', 'styleButtonSettingsStyle.active.background',
                     'TextAnchor.MiddleCenter', 'new Color32(177, 193, 205, 255)', 'FontStyle.Bold'):
            self.assertIn(text, styles)
        for text in ('new Rect(modWindowRect.width - 32, 2, 30, 20), "X"',
                     'new Rect(2, 2, 30, 20), "?"', 'GUI.Button(rect, label, Styles.styleButtonSettingsStyle)'):
            self.assertIn(text, s)
        self.assertIn('Compile Include="WindowCloseButton.cs"', (ROOT/'PartSculptor.csproj').read_text())

    def test_every_window_and_picker_has_close_button(self):
        expected = {'ScaledValuesWindow.cs': 1, 'ProceduralPartGenerator.cs': 2,
                    'GeneratedFuelConfig.cs': 2, 'FuelSwitchConfigurator/EditorUi.cs': 6,
                    'ScaleSettingsWindow.cs': 1, 'VesselInspector.cs': 1,
                    'PartSculptorControlsWindow.cs': 2, 'ScalePresetEditor.cs': 1,
                    'ScalePresetsWindow.cs': 1, 'Export/Morphed/MorphedPartExportWindow.cs': 1, 'Welding/UI/WeldedPartExportWindow.cs': 5,
                    'Export/ExportConfigPreview.cs': 1,
                    'Welding/UI/WeldedPartsWindow.cs': 1}
        for name, count in expected.items():
            with self.subTest(file=name):
                self.assertEqual((ROOT/name).read_text().count('WindowCloseButton.Draw('), count)

    def test_existing_close_and_cancel_paths(self):
        cases = {'ScaleSettingsWindow.cs': ['WindowCloseButton.Draw(windowRect)) cancelPending = true;'],
                 'VesselInspector.cs': ['WindowCloseButton.Draw(windowRect)) CloseFromWindow();'],
                 'Welding/UI/WeldedPartExportWindow.cs': ['WindowCloseButton.Draw(weldIntroWindow)) CloseFor(owner);',
                     'if (action == PreviewAction.Cancel)\n                requestedPreview = false;',
                     'WindowCloseButton.Draw(window))\n                requestedWeldConfirmation = false;'],
                 'Export/ExportConfigPreview.cs': ['WindowCloseButton.Draw(previewWindow))\n                action = PreviewAction.Cancel;'],
                 'GeneratedFuelConfig.cs': ['WindowCloseButton.Draw(window)) Queue(CancelPicker);'],
                 'FuelSwitchConfigurator/EditorUi.cs': ['WindowCloseButton.Draw(editor.overwriteRect)) editor.overwriteDecision = -1;',
                     'WindowCloseButton.Draw(editor.discardRect)) editor.partSelectionDecision = 2;',
                     'WindowCloseButton.Draw(editor.generatedRect))\n                {\n                    if (editor.GeneratedDirty)',
                     'WindowCloseButton.Draw(editor.rect);', 'if (closeRequested)\n                {\n                    editor.HideWindow();']}
        for name, strings in cases.items():
            for value in strings:
                self.assertIn(value, (ROOT/name).read_text(), name)

if __name__ == '__main__': unittest.main()
