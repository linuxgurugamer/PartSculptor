import unittest
from source_layout import SOURCES

class CylinderAxis(unittest.TestCase):
    def test_cylinder_controls_removed(self):
        ui = SOURCES['EditorUi']
        self.assertNotIn('VolumeShape.Cylinder', ui)
        self.assertNotIn('ApplyCylinder', ui)
    def test_shared_measurement_replaces_dimensions(self):
        volume = SOURCES['VolumeMath']
        self.assertNotIn('CylinderDimensions(', volume)
        self.assertIn('module.TryGetMeasuredPartVolume', volume)
    def test_axis_snapshot_and_history(self):
        host, codec = SOURCES['FuelSwitchConfigurator'], SOURCES['SnapshotSerializer']
        self.assertIn('CylinderWidthAxis = cylinderWidthAxis', host)
        self.assertIn('cylinderWidthAxis = state.CylinderWidthAxis;', host)
        self.assertIn('add(cylinderWidthAxis.ToString())', host)
        self.assertIn('w.Write(s.CylinderWidthAxis);', codec)
        self.assertIn('if (version >= 4)', codec)
        self.assertIn('s.CylinderWidthAxis = r.ReadInt32();', codec)
        self.assertIn('else if (s.Shape == VolumeShape.Cylinder)', codec)
