import math
import unittest
from source_layout import SOURCES

class VolumeGeometry(unittest.TestCase):
    def test_formula_wiring_and_reference_values(self):
        v = SOURCES['VolumeMath']
        for formula in ('1000.0 * width * height * length', '1000.0 * Math.PI / 4.0 * width * length * height', '1000.0 * Math.PI / 6.0 * width * width * width'):
            self.assertIn(formula, v)
        self.assertAlmostEqual(1000 * 2 * 3 * 4, 24000)
        self.assertAlmostEqual(1000 * math.pi / 4 * 2 * 4 * 3, 6000 * math.pi)
        self.assertAlmostEqual(1000 * math.pi / 6 * 2**3, 4000 * math.pi / 3)
    def test_precedence_and_validation(self):
        v = SOURCES['VolumeMath']
        self.assertLess(v.index('if (editor.manualVolume > 0)'), v.index('if (editor.part == null && editor.geometryOverride)'))
        self.assertIn('Math.Min(selected, cap)', v)
        self.assertIn('GeometryLiters(editor.volumeShape, editor.geometryWidth, editor.geometryHeight, editor.geometryLength)', v)
        self.assertIn('Math.Min(setup.OriginalCapacityLiters, EffectiveTankVolume)', v)
        self.assertIn('double.IsInfinity(result)', v)
    def test_snapshot_and_history(self):
        host, codec = SOURCES['FuelSwitchConfigurator'], SOURCES['SnapshotSerializer']
        self.assertIn('version != 1 && version != 2 && version != 3', codec)
        self.assertIn('if (version >= 3)', codec)
        self.assertIn('w.Write(4); w.Write(s.Stock);', codec)
        for name in ('GeometryWidth', 'GeometryHeight', 'GeometryLength', 'BoundsWidth', 'BoundsHeight', 'BoundsLength', 'GeometryOverride'):
            self.assertIn('w.Write(s.' + name + ')', codec)
            self.assertIn('s.' + name + ' = r.Read', codec)
            self.assertIn('state.' + name, host)
        self.assertIn('add(volumeShape.ToString())', host)
    def test_ui(self):
        ui = SOURCES['EditorUi']
        for label in ('Cube / Box', 'Volume shape', 'Width X (m)', 'Height Y (m)', 'Length Z (m)', 'Diameter (m)', 'Apply shape', 'Auto bounds'):
            self.assertNotIn(label, ui)
        self.assertIn('Model volume:', ui)
