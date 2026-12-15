"""Source integration checks for configured wheel scaling exceptions."""
import unittest
from pathlib import Path

SOURCE = (Path(__file__).resolve().parents[2] / 'PartSculptor' / 'PartSculptor.cs').read_text()
HELPER = SOURCE.split('private static bool AllowsUnlockedWheelScaling(ConfigNode config)', 1)[1].split('private void DetectWheelProportions()', 1)[0]
DETECT = SOURCE.split('private void DetectWheelProportions()', 1)[1].split('[KSPField', 1)[0]

class WheelScalingExceptions(unittest.TestCase):
    def test_explicit_locked_brake_exception(self):
        self.assertIn('"KSPWheelBrakes", StringComparison.OrdinalIgnoreCase', HELPER)
        self.assertIn('"KSPSWheelBrakes", StringComparison.OrdinalIgnoreCase', HELPER)
        self.assertIn('bool.TryParse(module.GetValue("brakesLocked"), out locked) && locked', HELPER)

    def test_explicit_leg_exception(self):
        self.assertIn('"ModuleWheelBase", StringComparison.OrdinalIgnoreCase) &&', HELPER)
        self.assertIn('(module.GetValue("wheelType") ?? "").Trim(), "LEG"', HELPER)
        self.assertIn('if (config == null) return false;', HELPER)
        self.assertIn('foreach (ConfigNode module in config.GetNodes("MODULE"))', HELPER)
        self.assertTrue(HELPER.strip().endswith('return false;\n        }'))

    def test_exceptions_precede_all_mandatory_lock_checks(self):
        exception = 'if (AllowsUnlockedWheelScaling(config))\n                return;'
        self.assertIn(exception, DETECT)
        self.assertLess(DETECT.index(exception), DETECT.index('foreach (PartModule'))
        self.assertLess(DETECT.index(exception), DETECT.index('part.GetComponentsInChildren<Component>(true)'))
        self.assertIn('WheelProportionsRequired = true;', DETECT)
        self.assertLess(DETECT.index('WheelProportionsRequired = false;'), DETECT.index(exception))
        self.assertNotIn('if (WheelProportionsRequired ||', DETECT)
        self.assertNotIn('lockAxes = true', DETECT)
        self.assertNotIn('lockAxes = false', DETECT)
        self.assertIn('WheelProportionsRequired || lockAxes', SOURCE)
        self.assertIn('if (Settings.RestrictWheels &&', SOURCE)

    def test_loaded_nonleg_wheel_requires_lock_before_live_initialization(self):
        self.assertIn('ConfigNode config = part.partInfo == null ? null : part.partInfo.partConfig;', DETECT)
        config_check = 'if (IsWheelModuleName(module.GetValue("name")))'
        self.assertIn(config_check, DETECT)
        self.assertLess(DETECT.index('if (AllowsUnlockedWheelScaling(config))'), DETECT.index(config_check))
        self.assertLess(DETECT.index(config_check), DETECT.index('foreach (PartModule'))
        self.assertIn(config_check + '\n                    {\n                        WheelProportionsRequired = true;\n                        return;', DETECT)
        self.assertIn('WheelProportionsRequired || lockAxes', SOURCE)

    def test_mandatory_lock_does_not_modify_user_preference(self):
        self.assertNotIn('lockAxes = true;', SOURCE)
        controls = (Path(__file__).resolve().parents[2] / 'PartSculptor' / 'PartSculptorControlsWindow.cs').read_text()
        self.assertIn('else other.lockAxes = enabled;', controls)
        self.assertNotIn('other.lockAxes = other.WheelProportionsRequired || enabled;', controls)
        self.assertIn('GUI.enabled = lockEnabled && !WheelProportionsRequired;', controls)

    def test_rechecks_after_startup(self):
        self.assertEqual(SOURCE.count('DetectWheelProportions();'), 2)
        self.assertIn('IsWheelModuleName(module.moduleName)', DETECT)
        self.assertIn('string.Equals(name, "KSPSWheelBrakes", StringComparison.OrdinalIgnoreCase)', SOURCE)
        self.assertIn('WheelProportionsRequired || lockAxes', SOURCE)

if __name__ == '__main__':
    unittest.main()
