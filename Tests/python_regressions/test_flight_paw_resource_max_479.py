"""Current flight PAW deferred refresh contracts (supersedes 0.0.4.79)."""
import json
import unittest
from paw_resource_contract import ROOT, method, assert_display_only


class FlightPawResourceMax479(unittest.TestCase):
    def test_startup_queues_scaled_resource_bearing_parts_even_if_max_is_correct(self):
        startup = method('public override void OnStartFinished(')
        self.assertRegex(startup, r'if \(HighLogic\.LoadedSceneIsFlight && part\.Resources != null &&\s*Math\.Abs\(StretchVolumeFactor - 1d\) > 1e-6d\)\s*\{\s*foreach \(PartResource resource in part\.Resources\)\s*\{\s*if \(resource == null\) continue;\s*resourceDisplayDirty = true;\s*break;')
        self.assertLess(startup.index('initialized = true;'), startup.rindex('resourceDisplayDirty = true;'))

    def test_flight_rebuild_uses_stock_controls_for_live_part(self):
        refresh = method('private void RefreshFlightResourceDisplay()')
        self.assertIn('part.PartActionWindow.displayDirty = true;', refresh)
        self.assertEqual(refresh.count('MonoUtilities.RefreshPartContextWindow(part);'), 1)
        self.assertLess(refresh.index('part.PartActionWindow.displayDirty = true;'), refresh.index('MonoUtilities.RefreshPartContextWindow(part);'))
        assert_display_only(self, refresh)

    def test_refresh_does_not_change_fuel_amount_or_initiate_transfers(self):
        refresh = method('private void RefreshFlightResourceDisplay()')
        assert_display_only(self, refresh)
        self.assertNotIn('part.Resources', refresh)
        rescale = method('void ApplyResourceScaling(')
        # Stock amount updates are tied to actual capacity changes, not PAW refreshes.
        block = rescale.split('if (!AlmostEqual(resource.maxAmount, desired))', 1)[1].split('data.lastWrittenCapacity = resource.maxAmount;', 1)[0]
        self.assertIn('double previousAmount = resource.amount;', block)
        self.assertIn('previousAmount / originalMax', block)
        self.assertIn('changed = true;', block)
        self.assertEqual(rescale.count('resource.amount ='), block.count('resource.amount ='))

    def test_pending_refresh_survives_closed_or_inactive_window(self):
        refresh = method('private void RefreshFlightResourceDisplay()')
        self.assertRegex(refresh, r'^\s*if \(!resourceDisplayDirty \|\| part == null \|\| part\.PartActionWindow == null \|\|\s*!part\.PartActionWindow\.gameObject\.activeInHierarchy\)\s*return;\s*resourceDisplayDirty = false;')
        self.assertEqual(refresh.count('resourceDisplayDirty = false;'), 1)
        # The pending refresh is consumed on first active opening; subsequent
        # reopening/rendering is handled by KSP stock UI, tested manually.
        self.assertIn('MonoUtilities.RefreshPartContextWindow(part);', refresh)

    def test_no_repeated_rebuild_for_unchanged_capacity_or_consumption(self):
        rescale = method('void ApplyResourceScaling(')
        self.assertIn('bool changed = false;', rescale)
        self.assertIn('bool structureChanged = false;', rescale)
        self.assertRegex(rescale, r'if \(!changed && !structureChanged\) return;[\s\S]*?resourceDisplayDirty = true;')
        self.assertNotIn('resourceDisplayDirty = true;', rescale.split('if (!changed && !structureChanged) return;', 1)[0])
        summary = method('void UpdateCalculatedValues()')
        self.assertRegex(summary, r'if \(initialized && HighLogic\.LoadedSceneIsEditor &&[\s\S]*?resourceDisplayDirty = true;')
        self.assertNotIn('resourceDisplayDirty = true;', summary.split('if (initialized && HighLogic.LoadedSceneIsEditor &&', 1)[0])
        refresh = method('private void RefreshFlightResourceDisplay()')
        self.assertLess(refresh.index('resourceDisplayDirty = false;'), refresh.index('MonoUtilities.RefreshPartContextWindow(part);'))
        self.assertNotIn('resourceDisplayDirty = true;', refresh)

    def test_version_and_manual_plan(self):
        versions = [json.loads((ROOT / path).read_text())['VERSION'] for path in
                    ('PartSculptor.version', 'GameData/PartSculptor/PartSculptor.version')]
        self.assertEqual(versions[0], versions[1])
        version = '.'.join(str(versions[0][key]) for key in ('MAJOR', 'MINOR', 'PATCH', 'BUILD'))
        self.assertIn('AssemblyVersion("' + version + '")', (ROOT / 'PartSculptor/AssemblyVersion.cs').read_text())
        self.assertIn('AssemblyFileVersion("' + version + '")', (ROOT / 'PartSculptor/AssemblyVersion.cs').read_text())
        self.assertTrue((ROOT / 'Tests/FLIGHT_PAW_RESOURCE_MAX_0.0.4.79.md').is_file())
        self.assertTrue((ROOT / 'Tests/PAW_RESOURCE_REFRESH_0.0.5.46.md').is_file())


if __name__ == '__main__':
    unittest.main()
