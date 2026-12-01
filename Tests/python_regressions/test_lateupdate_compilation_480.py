"""Unity callback ownership for current resource PAW refresh (supersedes 0.0.4.80)."""
import re
import unittest
from paw_resource_contract import SOURCE, method


class LateUpdateCompilation480(unittest.TestCase):
    def test_one_update_and_late_update_signature(self):
        for name in ('Update', 'LateUpdate'):
            signatures = re.findall(r'\b(?:public|private|protected|internal)\s+void\s+' + name + r'\s*\(\s*\)', SOURCE)
            self.assertEqual(len(signatures), 1, signatures)
            self.assertIn('public void ' + name + '()', SOURCE)

    def test_flight_refresh_runs_from_update_before_flight_returns(self):
        update = method('public void Update()')
        self.assertRegex(update, r'if \(HighLogic\.LoadedSceneIsFlight\)\s*\{\s*RefreshFlightResourceDisplay\(\);')
        self.assertEqual(update.count('RefreshFlightResourceDisplay();'), 1)
        self.assertNotIn('RefreshFlightResourceDisplay();', method('public void LateUpdate()'))
        self.assertLess(update.index('RefreshFlightResourceDisplay();'), update.index('if (!HighLogic.LoadedSceneIsEditor) return;'))

    def test_late_update_retains_independent_editor_notification(self):
        late = method('public void LateUpdate()')
        self.assertRegex(late, r'if \(!shipNotificationPending \|\| dispatchingShipNotification \|\|\s*!HighLogic\.LoadedSceneIsEditor \|\|[\s\S]*?return;')
        self.assertIn('shipNotificationPending = false;', late)
        self.assertIn('GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);', late)
        self.assertIn('finally { dispatchingShipNotification = false; }', late)
        self.assertNotIn('resourceDisplayDirty', late)


if __name__ == '__main__':
    unittest.main()
