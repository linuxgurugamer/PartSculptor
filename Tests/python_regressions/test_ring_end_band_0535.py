"""Offline source checks and affine-volume reference; KSP physics unverified."""
from pathlib import Path
import unittest
ROOT=Path(__file__).resolve().parents[2]
SUPPORT=(ROOT/'PartSculptor/FaceMorphSupport.cs').read_text()
UI=(ROOT/'PartSculptor/ProceduralGeometryTool.cs').read_text()
MAIN=(ROOT/'PartSculptor/PartSculptor.cs').read_text()

class RingEndBand0535(unittest.TestCase):
    def test_neutral_profile_is_exact_and_only_colliders_skip(self):
        self.assertIn('ring.Width != 1f || ring.Depth != 1f || ring.TiltX != 0f || ring.TiltZ != 0f',SUPPORT)
        self.assertIn('r.collider != null && edits.Count == 0 && NeutralRingProfile(rings) ? NoRings : rings',SUPPORT)
        self.assertIn('return NeutralRingProfile(rings) || PrepareRingCollisions(surfaces, rings, out error);',SUPPORT)
        self.assertIn('FaceMorphMath.IsIdentity(top) && NeutralRingProfile(proceduralRings);',SUPPORT)

    def test_dry_run_commit_and_topology_share_collision_policy(self):
        for begin,end in [('internal bool CanSetProceduralGeometry','internal bool SetProceduralRings'),('private bool RebuildTopology','internal void RebaseNodes'),('internal bool TryEvaluateVertexVolume','private void MoveNodeWithVertices')]:
            method=SUPPORT.split(begin,1)[1].split(end,1)[0]
            self.assertIn('MeshRings(r,',method)
            self.assertIn('TryBuild(r.native, toPart, meshRings,',method)
            self.assertIn('RawConvexBudget(r, meshRings)',method)
        self.assertIn('TopologyKey(meshRings, toPart, bounds, r, edits)',SUPPORT)
        self.assertIn('else RemoveRingColliders(r);',SUPPORT)

    def test_affine_retry_before_sampling_exact_coordinate_restore(self):
        self.assertIn('out original, out edited, true)',SUPPORT)
        body=SUPPORT.split('private static bool BuildConditioned',1)[1].split('internal static bool TryPair',1)[0]
        self.assertIn('if (Build(points, out hull)) return true;',body)
        self.assertIn('q.x / span.x, q.y / span.y, q.z / span.z',body)
        self.assertIn('if (!Build(normalized, out candidate)) return false;',body)
        self.assertIn('candidate.Vertices[i] = originals[candidate.Vertices[i]];',body)
        pair=SUPPORT.split('internal static bool TryPair',1)[1]
        self.assertLess(pair.index('BuildConditioned(before'),pair.index('Sample(before'))
        self.assertIn('if (!(candidate.Volume() > 0d)) return false;',body)

    def test_thin_band_reference(self):
        # Unit box transformed into a 2.5 m wide tank's 1.501% end band.
        # Affine conditioning must not change its restored dimensions.
        lo=(-1.25,-1.5,-1.25); span=(2.5,3*.01501,2.5)
        import itertools,math
        points=[tuple(lo[i]+span[i]*q[i] for i in range(3)) for q in itertools.product((0.,1.),repeat=3)]
        normalized=[tuple((p[i]-lo[i])/span[i] for i in range(3)) for p in points]
        for p,q in zip(points,normalized):
            for i in range(3): self.assertAlmostEqual(p[i],lo[i]+q[i]*span[i])
        self.assertAlmostEqual(math.prod(span),.2814375)

    def test_errors_logged_and_no_parent_match_in_commit(self):
        commit=UI.split('private void Commit(List<ProceduralRing>',1)[1].split('private void AddRing',1)[0]
        self.assertIn('PartSculptorScreenMessages.Post(selectedModule.part, status,',commit)
        self.assertIn('"ProceduralGeometryTool.Commit"',commit)
        self.assertIn('PG ring collision rejected:',SUPPORT)
        self.assertIn('lowY.ToString("G6")',SUPPORT)
        geom=MAIN.split('private bool TrySetProceduralGeometry',1)[1].split('private void RefreshProceduralResources',1)[0]
        self.assertNotIn('MatchNewStackFace',geom)
