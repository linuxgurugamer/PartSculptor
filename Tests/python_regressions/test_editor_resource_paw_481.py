"""Current editor PAW resource-refresh contracts (supersedes 0.0.4.81)."""
import unittest
from paw_resource_contract import method, assert_display_only


class EditorResourcePaw481(unittest.TestCase):
    def test_editor_refresh_is_independent_of_ship_notification(self):
        update = method('public void Update()')
        self.assertRegex(update, r'if \(!HighLogic\.LoadedSceneIsEditor\) return;')
        editor = update.split('if (!HighLogic.LoadedSceneIsEditor) return;', 1)[1]
        self.assertRegex(editor, r'if \(resourceDisplayDirty\)\s*\{\s*resourceDisplayDirty = false;\s*if \(part\.PartActionWindow != null\)\s*part\.PartActionWindow\.displayDirty = true;\s*\}')
        self.assertNotIn('shipNotificationPending', editor)

    def test_capacity_summary_reads_live_maxima_without_writing_resources(self):
        summary = method('void UpdateCalculatedValues()')
        self.assertIn('foreach (PartResource resource in part.Resources)', summary)
        self.assertIn('resource.maxAmount.ToString(', summary)
        self.assertIn('displayCapacity = capacity.Count', summary)
        self.assertNotIn('prefabResourceCapacity', summary)
        assert_display_only(self, summary)

    def test_reset_to_one_uses_normal_capacity_update_path(self):
        reset = method('public void ResetScale()')
        self.assertIn('scaleX = scaleY = scaleZ = 1f;', reset)
        self.assertIn('CommitChange(before, null);', reset)
        self.assertLess(reset.index('scaleX = scaleY = scaleZ = 1f;'), reset.index('CommitChange(before, null);'))
        self.assertIn('m.Apply(true, true, false);', method('void CommitChange('))
        apply = method('void Apply(')
        self.assertIn('ApplyResourceScaling(false);', apply)
        rescale = method('void ApplyResourceScaling(')
        self.assertIn('data.nativeCapacity * totalVolume', rescale)
        self.assertIn('if (!AlmostEqual(resource.maxAmount, desired))', rescale)
        self.assertIn('resource.maxAmount = desired;', rescale)
        self.assertRegex(rescale, r'if \(!changed && !structureChanged\) return;[\s\S]*?resourceDisplayDirty = true;')
        # No non-1x condition on the dirty flag: resetting to stock is a change too.
        gate = rescale.split('if (!changed && !structureChanged) return;', 1)[1]
        self.assertLess(gate.index('resourceDisplayDirty = true;'), gate.index('if (!HighLogic.LoadedSceneIsEditor) return;'))

    def test_editor_refresh_is_display_only_and_null_safe(self):
        update = method('public void Update()')
        block = update.split('if (resourceDisplayDirty)', 1)[1].split('if (matchNodeSizes', 1)[0]
        self.assertIn('if (part.PartActionWindow != null)', block)
        self.assertIn('part.PartActionWindow.displayDirty = true;', block)
        self.assertNotIn('MonoUtilities.RefreshPartContextWindow', block)
        assert_display_only(self, block)

    def test_resource_events_reconcile_without_feedback_loop(self):
        event = method('public void OnPartResourceChanged(')
        self.assertRegex(event, r'if \(!writingResources && initialized\)\s*resourceCheckPending = true;')
        update = method('public void Update()')
        self.assertRegex(update, r'if \(resourceCheckPending \|\|[\s\S]*?resourceCheckPending = false;[\s\S]*?ApplyResourceScaling\(false\);')
        rescale = method('void ApplyResourceScaling(')
        self.assertRegex(rescale, r'writingResources = true;[\s\S]*?part\.SendEvent\("OnPartResourceChanged", details, 0\);[\s\S]*?finally \{ writingResources = false; \}')


if __name__ == '__main__':
    unittest.main()
