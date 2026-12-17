import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]/'PartSculptor'
from weld_sources import EXPORT_SOURCE, MARKER_SOURCE
WRITER=EXPORT_SOURCE
MARKER = MARKER_SOURCE
class WeldGeometryDiagnostics(unittest.TestCase):
    def test_source_and_export(self):
        self.assertIn('Welded.LogGeometryInventory(part, source.Model, "weld-source"', WRITER)
        self.assertIn('exportedBounds ', WRITER)
        self.assertIn('liveWorldBounds ', WRITER)
        self.assertIn('child.gameObject.activeInHierarchy && child.GetComponentInParent<Part>() == part', WRITER)
    def test_loaded_config_and_geometry(self):
        for marker in ('cfg.GetNodes("MODEL")','part.partInfo.partPrefab','"editor OnStart"','"editor settled"','GetComponentsInChildren<Renderer>(true)','mesh.bounds','renderer.bounds','lossyScale'):
            self.assertIn(marker,MARKER)
    def test_read_only(self):
        for marker in ('SetActive(', '.enabled =', '.localScale =', '.sharedMesh ='):
            self.assertNotIn(marker,MARKER)
if __name__=='__main__': unittest.main()
