"""Regression examples from the supplied ReStock Vector weld/load logs."""
import math
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2]/'PartSculptor/MorphedPartExporter.cs').read_text()

def error(size, center, live_size, live_center):
    return (math.dist(size,live_size)+math.dist(center,live_center))/max(math.sqrt(sum(x*x for x in live_size)),1e-5)

def correct(raw, pose):
    return raw > .05 and pose < raw*.8

class WeldSkinScale(unittest.TestCase):
    def test_restock_pipes(self):
        scale=8.5168
        live=(1.1174,.6514,.9739)
        raw=(9.5171,5.5479,8.2944)
        self.assertTrue(correct(error(raw,(0,0,0),live,(0,0,0)), error(tuple(x/scale for x in raw),(0,0,0),live,(0,0,0))))
        self.assertAlmostEqual(raw[0]/scale,live[0],places=3)
    def test_restock_boot(self):
        live=(.9773,.1255,.9773)
        raw=(9.7732,1.2330,9.7732)
        self.assertTrue(correct(error(raw,(0,0,0),live,(0,0,0)),error(tuple(x/10 for x in raw),(0,0,0),live,(0,0,0))))
    def test_already_local_mesh_unchanged(self):
        self.assertFalse(correct(0, .9))
        self.assertFalse(correct(.02,0))
    def test_production_path(self):
        self.assertIn('skin.BakeMesh(bakedMesh);\n                NormalizeBakedSkin(skin, bakedMesh);\n                WriteVisualMesh(w, skin, bakedMesh);',SRC)
        self.assertIn('t.worldToLocalMatrix * poseOnly',SRC)
        self.assertIn('correction.MultiplyVector(vertices[i])',SRC)
        self.assertIn('correction.inverse.transpose',SRC)
        self.assertIn('mesh.RecalculateBounds();',SRC)
        self.assertIn('[weld-skin]',SRC)
        self.assertIn('rawError > 0.05f && poseError < rawError * 0.8f',SRC)
