"""Static contracts for collider recovery; Unity runtime verification is manual."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE
MORPH = (ROOT/'PartSculptor/FaceMorphSupport.cs').read_text()
PREP = SRC.split('void PrepareExportColliders(Transform model)',1)[1].split('void WriteObject',1)[0]
class WeldColliderRecovery(unittest.TestCase):
    def test_prefab_identity(self):
        self.assertIn('FaceMorphSupport.PrefabTransform(owner, live.transform)', SRC)
        self.assertIn('Type type = live.GetType()', SRC)
        self.assertIn('Array.IndexOf(candidates, (Component)live)', SRC)
        self.assertIn('native[index] as Collider', SRC)
        self.assertIn('if (occurrence++ == steps[i].Value)', MORPH)
    def test_restore_mesh_and_primitive(self):
        self.assertIn('original.enabled && !original.isTrigger', PREP)
        self.assertIn('c.isTrigger && !prefabSolid && !knownBody', PREP)
        self.assertIn('c is BoxCollider || c is SphereCollider || c is CapsuleCollider', SRC)
    def test_exclusions(self):
        self.assertIn('c.GetComponentInParent<Part>() != part', PREP)
        self.assertIn('!c.gameObject.activeInHierarchy', PREP)
        self.assertIn('IsSurfaceAttachHelper(c.transform)', PREP)
        self.assertIn('bool trigger = auxiliary ||', PREP)
        self.assertIn('if (trigger && (removeIVA || omitWeldSourceInteractions))', PREP)
    def test_disabled_recovery(self):
        self.assertIn('prefabSolid && SupportedCollider(c)', PREP)
        self.assertIn('if (!hasSolid) exportColliders.Add(c, false)', PREP)
        self.assertIn('morph.IsReplacedExportCollider(c)', PREP)
        self.assertIn('r.primitiveProxyActive = !identity && r.originalEnabled', MORPH)
        self.assertIn('morph.ExportProxyNative(mc)', PREP)
        self.assertIn('morph.ExportRingParent(c)', PREP)
    def test_live_geometry_not_changed(self):
        self.assertNotIn('c.enabled =', PREP)
        self.assertNotIn('c.isTrigger =', PREP)
        self.assertNotIn('SetActive(', PREP)
        self.assertIn('exportColliders.TryGetValue(c, out trigger)', SRC)
        self.assertIn('WriteMesh(w, mc.sharedMesh, false)', SRC)
    def test_diagnostics_and_export_scope(self):
        self.assertIn('Selected part has no exportable visible geometry:', SRC)
        self.assertIn('Selected part has no exportable solid collider:', SRC)
        self.assertIn('Export collider:', SRC)
        self.assertIn('foreach (string message in colliderDiagnostics) Log.Error(message);', SRC)
        self.assertIn('DumpColliderDiagnostics();', SRC)
        self.assertIn('PrepareExportColliders(source.Model)', SRC)
        self.assertIn('PrepareExportColliders(model)', SRC)
        self.assertIn('ValidateGeometry(beforeRender, beforeSolid)', SRC)
        self.assertNotIn('PrepareExportColliders', SRC.split('internal sealed partial class StaticMuWriter',1)[0])
