import unittest
from pathlib import Path
MAIN = (Path(__file__).resolve().parents[2]/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')
BODY = MAIN.split('private void RefreshPartVolumeDisplay()')[1].split('void UpdateCalculatedValues()')[0]
class VolumeWorker(unittest.TestCase):
    def test_worker_uses_managed_snapshot_only(self):
        worker = BODY.split('Task.Run(() =>')[1].split('handedOff = true')[0]
        self.assertIn('PartVolumeCore.Measure(points, triangles, partial)', worker)
        for token in ('part.', 'mesh.', 'Time.', 'PublishPartVolume', '40)'):
            self.assertNotIn(token, worker)
    def test_one_worker_and_release(self):
        self.assertIn('CompareExchange(ref partVolumeWorkerBusy, 1, 0)', BODY)
        self.assertEqual(BODY.count('Exchange(ref partVolumeWorkerBusy, 0)'), 2)
    def test_results_polled_and_invalidated(self):
        self.assertIn('if (!partVolumeTask.IsCompleted) return;', BODY)
        self.assertIn('partVolumeDirty || partVolumeDiscardPending', BODY)
        self.assertIn('if (opening) partVolumeDirty = true;', BODY)
        self.assertIn('completed.Result', BODY)
