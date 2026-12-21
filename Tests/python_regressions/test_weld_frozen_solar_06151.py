"""Source integration checks; actual stock deployment and power require KSP."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE, ROOT
S=EXPORT_SOURCE
class FrozenSolar(unittest.TestCase):
    def test_opt_in_selection_and_export(self):
        self.assertIn('session.FreezeSolarPanels = DefaultFreezeSolarPanels;', (ROOT / 'Welding/WeldSettings.cs').read_text())
        for text in [ 'GUILayout.Toggle(WeldRules.AllowSolarFreeze && session.FreezeSolarPanels', 'HideWeldCandidate(candidate, session.FreezeSolarPanels)', 'WeldExclusionReason(p, session.FreezeSolarPanels)', 'FrozenSolarError(p, ignoredInstances)', 'RefreshWeldCache();']:
            self.assertIn(text,S)
    def test_require_extended_in_ui_and_export(self):
        for text in ['panel.deployState.ToString(), "EXTENDED"', 'if (solarPoseError != null) RecordDiagnostic("red:solar-pose"', 'acknowledged && draft.CanExport', 'string poseError = FrozenSolarError(p, ignoredInstances);', 'if (poseError != null) throw new InvalidOperationException(poseError);']:
            self.assertIn(text,S)
    def test_frozen_config_and_unique_reference(self):
        for text in ['source.Config = Copy(source.Config);','solarConfigs[i].SetValue("isTracking", "false", true);','definition.SetValue("animationName", "", true);','definition.SetValue("retractable", "false", true);','(frozen && field == "raycastTransformName")','TryWeldFixedSolarRaycast(source, panel, target, index, used, out alias)','if (isSolar && string.IsNullOrEmpty(originalName)) continue;']:
            self.assertIn(text,S)
    def test_tracking_without_animation_not_allowed(self):
        self.assertIn('!string.IsNullOrWhiteSpace(panel.animationName) || HasConfiguredSolarAnimation(panel)',S)
        self.assertIn('panel.GetType() == typeof(ModuleDeployableSolarPanel)',S)
        self.assertIn('!panel.isTracking || (freezeSolar && CanFreezeWeldSolar(panel))',S)
if __name__=='__main__': unittest.main()
