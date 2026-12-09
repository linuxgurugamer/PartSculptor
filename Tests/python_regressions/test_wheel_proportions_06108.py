"""Source integration checks for mandatory wheel scale lock."""
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2] / 'PartSculptor'
S = (R/'PartSculptor.cs').read_text()
U = (R/'PartSculptorControlsWindow.cs').read_text()
M = (R/'ScaleMath.cs').read_text()
class WheelProportions(unittest.TestCase):
    def test_detect_modules_and_owned_components(self):
        self.assertIn('name.StartsWith("ModuleWheel",', S)
        self.assertIn('name.StartsWith("KSPWheel",', S)
        self.assertIn('IsWheelModuleName(module.moduleName)', S)
        self.assertIn('part.GetComponentsInChildren<Component>(true)', S)
        self.assertIn('component.GetComponentInParent<Part>() == part', S)
    def test_lock_in_ui(self):
        self.assertIn('WheelProportionsRequired || lockAxes', S)
        self.assertIn('Fields["lockAxes"].guiActiveEditor = false;', S)
        self.assertIn('GUI.enabled = lockEnabled && !WheelProportionsRequired;', U)
        self.assertIn('if (!morph && WheelProportionsRequired) return;', U)
    def test_gizmo_override(self):
        body = S.split('bool temporaryLockProportions, bool temporaryLockXZ)',1)[1].split('internal void SetGizmoScale',1)[0]
        self.assertIn('temporaryLockProportions = true;', body)
        self.assertIn('temporaryLockXZ = false;', body)
    def test_all_changes_validated(self):
        body = S.split('bool ValidateScaleChange(',1)[1].split('void WarnOnce',1)[0]
        self.assertIn('ScaleMath.SameScaleFactor(Target.x / (double)before.x', body)
        self.assertIn('ScaleMath.LimitWheelFactor(requestedFactor,', body)
        self.assertIn('scaleY = (float)(before.y * factor);', body)
        self.assertIn('scaleZ = (float)(before.z * factor);', body)
        self.assertIn('ValidateScaleChange(lastAcceptedScale, null)', S)
    def test_children_and_node_matching(self):
        self.assertIn('if (!ScaleMath.SameScaleFactor(factors.x, factors.y, factors.z)) return false;', S)
        body = S.split('void MatchNewStackNodeSize(',1)[1].split('public void MatchFaceToParentNow',1)[0]
        self.assertIn('if (WheelProportionsRequired)', body)
        self.assertIn('0, before.x * ratio, true, Settings.MinScale, Settings.MaxScale', body)
    def test_volume_cap_cubic(self):
        self.assertIn('Math.Pow(Math.Max(1d, allowedVolume / oldVolume), 1d / 3d)', M)
if __name__ == '__main__': unittest.main()
