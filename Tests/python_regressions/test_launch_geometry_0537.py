"""Static lifecycle integration checks; not a Unity flight simulation."""
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
MAIN=(ROOT/'PartSculptor/PartSculptor.cs').read_text()
MORPH=(ROOT/'PartSculptor/FaceMorphSupport.cs').read_text()
PREP=MAIN.split('private void PrepareFlightStaticGeometry()',1)[1].split('private void LogLaunchGeometryBounds',1)[0]
DIAG=MAIN.split('private void LogLaunchGeometryBounds',1)[1].split('private void CapturePrefabNodes',1)[0]
class LaunchGeometry537(unittest.TestCase):
    def test_restore_in_initialize_not_after_joint_creation(self):
        init=MAIN.split('public override void OnInitialize()',1)[1].split('public override void OnStartBeforePartAttachJoint',1)[0]
        self.assertIn('base.OnInitialize();',init)
        self.assertIn('PrepareFlightServoModel();',init)
        self.assertIn('PrepareFlightStaticGeometry();',init)
        self.assertGreaterEqual(MAIN.count('PrepareFlightStaticGeometry();'),3)
    def test_early_restore_scope(self):
        for x in ('!HighLogic.LoadedSceneIsFlight','IsKerbalOrFlagPart(part)','HasStockServo(part)','prefab == part','!HasRequestedStretch && !HasFaceMorph && !HasProceduralGeometry','B9FaceMorphCompatibility.IsB9(other)','TweakScale','ModuleWheel','ModuleAnimateGeneric','LaunchClamp'):
            self.assertIn(x,PREP)
        self.assertIn('model.localScale = Vector3.Scale(prefabModelScale, requested);',PREP)
        self.assertNotIn('model.localScale *=',PREP)
    def test_mesh_only_apply_before_node_updates(self):
        self.assertIn('faceMorph.Apply(GetMorphFace(0), GetMorphFace(1), false, geometryOnly: true);',PREP)
        a=MORPH.split('internal void Apply(MorphFace bottom, MorphFace top, bool moveAttachments,',1)[1]
        self.assertLess(a.index('ApplyPreparedSurface(shape, identity, individual);'),a.index('if (geometryOnly) return;'))
        self.assertLess(a.index('if (geometryOnly) return;'),a.index('node.position ='))
        self.assertLess(PREP.index('TryEvaluateVertexVolume'),PREP.index('SetProceduralGeometry'))
        self.assertLess(PREP.index('faceMorph.Apply'),PREP.index('Physics.SyncTransforms();'))
        for x in ('part.transform.position =','part.orgPos =','ApplyResourceScaling(', 'SetPosition(', 'MoveSubtree('):
            self.assertNotIn(x,PREP)
    def test_normal_full_initialization_is_retained(self):
        post=MAIN.split('public override void OnStartFinished(StartState state)',1)[1].split('void HideFields()',1)[0]
        self.assertIn('Apply(false, false, false, NodeApplyReason.Load);',post)
        self.assertIn('nodeHistory.RecordFinal(part);',post)
        self.assertIn('LogLaunchGeometryBounds("post-start");',post)
        self.assertIn('if (faceMorph != null) return faceMorph.Valid;',MAIN)
    def test_diagnostics_read_only_and_bounded(self):
        for x in ('ScaleDebug.Enabled','c.GetComponentInParent<Part>() != part','b.center - part.transform.position','b.size','c.enabled','c.isTrigger','part.vessel.altitude'):
            self.assertIn(x,DIAG)
        self.assertNotIn('GetPartColliders()',DIAG)
        self.assertIn('LogLaunchGeometryBounds("frame+" + (Time.frameCount - geometryInitializedFrame));',MAIN)
        self.assertIn('Time.frameCount - geometryInitializedFrame == 10 || Time.frameCount - geometryInitializedFrame == 60',MAIN)
