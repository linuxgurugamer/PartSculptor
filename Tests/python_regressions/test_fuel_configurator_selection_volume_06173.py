"""Offline structural checks. Live Unity/KSP interaction requires a game test."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2] / 'PartSculptor'
HOST = (ROOT / 'FuelSwitchConfigurator/FuelSwitchConfigurator.cs').read_text()
UI = (ROOT / 'FuelSwitchConfigurator/EditorUi.cs').read_text()
VOL = (ROOT / 'FuelSwitchConfigurator/VolumeMath.cs').read_text()
MAIN = (ROOT / 'PartSculptor.cs').read_text()
TOOL = (ROOT / 'EditorStretchTool.cs').read_text()
class IntegratedSelectionAndVolume(unittest.TestCase):
    def test_mode_and_click(self):
        self.assertIn('instance.selectingParts = true;', HOST)
        self.assertIn('if (!selectingParts) return;', HOST)
        self.assertIn('EditorStretchTool.PickPart(Input.mousePosition)', HOST)
        self.assertIn('selected == part && !externalImport', HOST)
        self.assertIn('selectingParts = visible = true;', HOST)
        self.assertNotIn('"Select part"', UI)
        self.assertIn('SuspendForOtherTool()', TOOL)
    def test_confirm_dirty_only(self):
        self.assertIn('cleanFingerprint != CaptureEdit().Fingerprint', HOST)
        self.assertIn('if (DirtyConfiguration)', HOST)
        self.assertIn('else Select(selected);', HOST)
        self.assertIn('if (discard && IsCraftPart(target))', HOST)
        self.assertIn('if (!sculptedMode && !pendingSculptedMode) Select(target);', HOST)
        self.assertIn('else SelectForMode(target, pendingSculptedMode);', HOST)
        self.assertIn('"Discard and switch"', UI)
        self.assertIn('"Cancel") | WindowCloseButton.Draw(editor.discardRect)) editor.partSelectionDecision = 2', UI)
        self.assertIn('editor.pendingPartSelection == null', UI)
        self.assertGreaterEqual(HOST.count('MarkConfigurationClean();'), 4)
    def test_shared_numeric_volume(self):
        self.assertIn('FuelSwitchConfigurator.EditorWindow.NeedsPartVolume(part)', MAIN)
        self.assertIn('(!fuelRequested && !pawVisible)', MAIN)
        self.assertIn('partVolumeCubicMetres = measurement.ClosedShells > 0', MAIN)
        self.assertIn('module.TryGetMeasuredPartVolume(out cubicMetres, out description)', VOL)
        self.assertIn('double liters = cubicMetres * 1000.0;', VOL)
        self.assertIn('if (editor.imported == null)', VOL)
        self.assertNotIn('GetComponentsInChildren<MeshFilter>', VOL)
        self.assertNotIn('DrawGeometryOptions', UI)
        self.assertIn('VolumeMath.MeasuringMessage', HOST)
    def test_second_row(self):
        self.assertNotIn('ScaleUserSettings.EditorButtonsBelow || KSPShipyardInstalled', TOOL)
        self.assertIn('bottom - rowGap - buttonWorldHeight * 0.5f', TOOL)
        self.assertIn('3f * (buttonWorldWidth + gapWorld)', TOOL)
