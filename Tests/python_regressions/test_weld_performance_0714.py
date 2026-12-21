"""Source integration checks. Timings and editor scenarios are in Tests/WeldCache.md."""
import unittest
from weld_sources import ROOT, FILES, method

SESSION = (ROOT/'Welding/WeldSession.cs').read_text()
CACHE = (ROOT/'Welding/WeldConfigCache.cs').read_text()
LIVE = (ROOT/'Welding/WeldLiveState.cs').read_text()
SELECT = FILES['WeldPartSelector']
WINDOW = FILES['WeldWindow']
STATE = FILES['WeldSession']


class WeldPerformance714(unittest.TestCase):
    def test_idle_poll_skips_full_scan(self):
        poll = method(SELECT, 'static void PollWeldCache(')
        for token in ('!weldCacheDirty', 'now < nextWeldFullCheck', '!session.RefreshLiveState()',
                      '!InvalidateChangedWeldFiles()', 'nextWeldRefresh = now + WeldRefreshInterval'):
            self.assertLess(poll.index(token), poll.index('return;'))
        self.assertLess(poll.index('return;'), poll.index('RefreshWeldCache();'))
        self.assertIn('nextWeldFullCheck = now + WeldFullCheckInterval;', SELECT)
        for token in ('ship.parts.Count', 'Identity(part.parent)', 'Identity(part.airlock)', 'Identity(module)'):
            self.assertIn(token, LIVE)

    def test_file_and_part_identity(self):
        self.assertIn('Welding\\WeldConfigCache.cs', (ROOT/'PartSculptor.csproj').read_text())
        self.assertLess(CACHE.index('files.TryGetValue(path'), CACHE.index('PartConfigLoader.ReadText(path)'))
        self.assertIn('if (file.Root == null)', CACHE)
        self.assertIn('file.Parts.TryGetValue(name, out original)', CACHE)
        self.assertIn('PartConfigLoader.Resolve(part.partInfo, path, file.Text, file.Root)', CACHE)
        self.assertIn('source.Config = Copy(source.InputConfig)', FILES['WeldPlan'])
        self.assertIn('session = new WeldSession()', method(STATE, 'static void ClearWeldCache('))

    def test_changed_and_missing_files(self):
        check = method(CACHE, 'internal bool EvictChanged(')
        for token in ('!info.Exists && pair.Value.Text == null', 'info.Length == pair.Value.Length',
                      'info.LastWriteTimeUtc.Ticks == pair.Value.WriteTime', 'files.Remove(path)'):
            self.assertIn(token, check)
        self.assertIn('Length = -1', CACHE)
        self.assertIn('session.Invalidate()', method(SELECT, 'static bool InvalidateChangedWeldFiles('))
        self.assertIn('InvalidateChangedWeldFiles()', method(SELECT, 'static void RefreshWeldCache('))

    def test_text_and_vessel_events(self):
        self.assertEqual(WINDOW.count('DeferWeldTextBuild();'), 2)
        due = method(STATE, 'static bool WeldBuildDue(')
        self.assertIn('if (weldCacheDirty) return false;', due)
        self.assertIn('weldTextRevision != session.Revision', due)
        self.assertIn('Time.realtimeSinceStartup >= weldTextDeadline', due)
        self.assertIn('&& WeldBuildDue()', WINDOW)
        check = method(FILES['WeldValidator'], 'static string WeldNameError(')
        self.assertLess(check.index('NameError(session.PartName)'), check.index('now < weldTextDeadline'))
        self.assertLess(check.index('now < weldTextDeadline'), check.index('WeldNameInUse('))

    def test_export_bypasses_cached_inputs(self):
        get = method(SESSION, 'internal WeldPlan GetPlan(')
        self.assertLess(get.index('if (forceRefresh) Configs.Clear()'), get.index('WeldPlanBuilder.Build(this)'))
        self.assertIn('session.GetPlan(forceRefresh: true)', FILES['WeldExporter'])
        self.assertIn('session.Configs.Clear()', method(STATE, 'static void RequestWeldRefresh('))
        self.assertIn('var actionConfigs = new WeldConfigCache()', FILES['WeldValidator'])
        self.assertEqual(FILES['WeldValidator'].count('configsCache: actionConfigs'), 2)
