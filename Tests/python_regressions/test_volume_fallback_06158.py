import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
CORE=(ROOT/'PartSculptor/FaceMorphCore.cs').read_text()
MAIN=(ROOT/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')
class VolumeFallback(unittest.TestCase):
    def test_priority(self):
        body=CORE.split('internal static PartVolumeResult Estimate(')[1].split('private struct HullFace')[0]
        self.assertLess(body.index('if (visual.ClosedShells > 0)'),body.index('Measure(colliderPoints'))
        self.assertLess(body.index('Measure(colliderPoints'),body.index('ConvexHull(points'))
        self.assertIn('!collider.Partial',body)
    def test_worker_and_labels(self):
        worker=MAIN.split('partVolumeTask = System.Threading.Tasks.Task.Run')[1].split('handedOff = true')[0]
        self.assertIn('PartVolumeCore.Estimate',worker)
        self.assertNotIn('MeshCollider',worker)
        self.assertIn('collider.isTrigger',MAIN)
        self.assertIn('(collider estimate)',MAIN)
        self.assertIn('(convex hull estimate)',MAIN)
    def test_bounded_hull_and_diagnostics(self):
        hull=CORE.split('internal static PartVolumeResult ConvexHull')[1].split('private static PartVolumeResult MeasurePass')[0]
        self.assertIn('budget.Spend()',hull)
        self.assertIn('if (n!=2)',hull)
        self.assertIn('if (best<=eps)',hull)
        for key in ('boundary edges=', 'non-manifold edges=', 'winding conflicts='):
            self.assertIn(key,MAIN)
