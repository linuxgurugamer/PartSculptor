"""Source integration checks plus a float32 precision reference case.
These tests do not execute Unity or KSP lifecycle callbacks.
"""
import struct
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
SRC = ROOT / 'PartSculptor'
MAIN = (SRC / 'PartSculptor.cs').read_text()
MORPH = (SRC / 'FaceMorphSupport.cs').read_text()
DEBUG = (SRC / 'ScaleDebug.cs').read_text()
SETTINGS = (SRC / 'Settings.cs').read_text()

class FlightProceduralRestore538(unittest.TestCase):
    def test_diagnostics_use_shared_logger(self):
        write = DEBUG.split('internal static void Write(string message)',1)[1].split('internal static void RestoreWarning',1)[0]
        self.assertIn('if (Settings.DebugLogChanges)', write)
        self.assertIn('Log.Info("PartSculptor: " + message)', write)
        self.assertNotIn('Log.Debug(', DEBUG)
        warn = DEBUG.split('internal static void RestoreWarning',1)[1].split('static string PartLabel',1)[0]
        self.assertIn('Log.Warning(', warn)
        self.assertNotIn('if (', warn)
        self.assertIn('Log.Info("PartSculptor: settings path=', SETTINGS)
        self.assertNotIn('UnityEngine.Debug.Log(', SETTINGS)
        self.assertNotIn('UnityEngine.Debug.Log', DEBUG)
        self.assertIn('"; debugLogChanges=" + DebugLogChanges', SETTINGS)
        self.assertIn('"; generateVertexCollisionFallback=" + GenerateVertexCollisionFallback', SETTINGS)

    def test_relative_transform_never_round_trips_geometry_through_world(self):
        relative = MORPH.split('private Matrix4x4 MeshToPart',1)[1].split('internal bool GeometryNeedsRestore',1)[0]
        self.assertIn('Matrix4x4.TRS(cursor.localPosition, cursor.localRotation,', relative)
        self.assertIn('cursor.localScale) * relative', relative)
        self.assertIn('cursor == part.transform ? relative', relative)
        surface = MORPH.split('private PreparedSurface PrepareSurface',1)[1].split('private static bool CompatibleSurfaces',1)[0]
        self.assertIn('toPart.MultiplyPoint3x4(native[i])', surface)
        self.assertIn('fromPart.MultiplyPoint3x4(newP)', surface)
        self.assertNotIn('TransformPoint(', surface)
        self.assertIn('MeshToPart(r.transform).inverse', MORPH)

    def test_float32_world_roundtrip_reference(self):
        # At a representative large scene coordinate, a millimetre-sized
        # displacement can vanish during a float32 world->local round trip.
        f32 = lambda x: struct.unpack('f', struct.pack('f', x))[0]
        world = f32(600000.)
        self.assertEqual(f32(f32(world + .001) - world), 0.)
        self.assertAlmostEqual(f32(.001), .001, places=8)

    def test_complete_saved_geometry_preflight_and_retry(self):
        restore = MAIN.split('private bool RestoreFlightProceduralState',1)[1].split('private void RetryFlightProceduralState',1)[0]
        self.assertIn('TryEvaluateVertexVolume(proceduralRings, proceduralVertices,', restore)
        self.assertIn('SetProceduralGeometry(proceduralRings, proceduralVertices, out error)', restore)
        self.assertNotIn('new List<ProceduralVertex>()', restore)
        self.assertIn('flightProceduralRestorePending = !restored;', restore)
        self.assertIn('ScaleDebug.RestoreWarning', restore)
        start = MAIN.split('public override void OnStartFinished',1)[1].split('private bool RestoreFlightProceduralState',1)[0]
        self.assertIn('if (HighLogic.LoadedSceneIsFlight && (HasFaceMorph || HasProceduralGeometry))', start)
        self.assertIn('RestoreFlightProceduralState("post-start preflight");', start)
        self.assertIn('flightProceduralRestorePending |=', start)

    def test_retry_is_bounded_and_does_not_move_vessel(self):
        retry = MAIN.split('private void RetryFlightProceduralState',1)[1].split('void HideFields()',1)[0]
        self.assertIn('flightGeometryRetries >= MaxFlightGeometryRetries', retry)
        self.assertIn('++flightGeometryRetries;', retry)
        self.assertIn('Apply(false, false, false, NodeApplyReason.Load);', retry)
        self.assertIn('Physics.SyncTransforms();', retry)
        self.assertNotIn('SetPosition(', retry)
        self.assertNotIn('part.transform.position =', retry)
        self.assertIn('MaxFlightGeometryRetries = 4;', MAIN)
        self.assertIn('Time.frameCount - geometryInitializedFrame < 120', MAIN)
        self.assertIn('RetryFlightProceduralState();', MAIN)

    def test_missing_or_overwritten_meshes_detected_and_rebound(self):
        needs = MORPH.split('internal bool GeometryNeedsRestore',1)[1].split('private void RecalculateBounds',1)[0]
        for x in ('proceduralRings.Count != ringCount', 'proceduralVertices.Count != vertexCount', 'r.filter.sharedMesh != r.instance', 'r.collider.sharedMesh !=', 'r.generatedCollider.sharedMesh != r.generatedMesh', 'c == null || c.sharedMesh == null'):
            self.assertIn(x, needs)
        self.assertIn('if (r.filter.sharedMesh != r.instance) r.filter.sharedMesh = r.instance;', MORPH)
        self.assertIn('if (r.ringColliders.Exists(c => c == null)) RemoveRingColliders(r);', MORPH)
        self.assertIn('!flightProceduralRestorePending && string.IsNullOrEmpty(faceMorph.Error)', MAIN)

    def test_prejoint_recheck_does_not_query_stock_collider_cache(self):
        joint = MAIN.split('public override void OnStartBeforePartAttachJoint',1)[1].split('internal bool FlightServoNodeReady',1)[0]
        self.assertIn('PrepareFlightStaticGeometry();', joint)
        self.assertIn('parentModule.PrepareFlightStaticGeometry();', joint)
        self.assertIn('Collider[] stock = HighLogic.LoadedSceneIsEditor ? part.GetPartColliders() : null;', MORPH)
        self.assertIn('"not queried"', MORPH)
        self.assertIn('"; rings=" + proceduralRings.Count + "; vertices=" + proceduralVertices.Count', MAIN)
