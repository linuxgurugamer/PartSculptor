"""Source-level and capacity arithmetic checks; actual editor behavior needs KSP."""
import unittest
from source_layout import SOURCES, ROOT

V = SOURCES['VolumeMath']
P = SOURCES['PresetManager']
E = SOURCES['FuelSwitchConfigurator']
U = SOURCES['EditorUi']

class WeldedVolumeAndStockPresets(unittest.TestCase):
    def test_welded_preferred_before_measurement(self):
        method = V.split('public void CalculatePartVolume()', 1)[1].split('public void RefreshMeasuredVolume()', 1)[0]
        self.assertIn('FindModuleImplementing<Welded>()', V)
        self.assertIn('existing = Math.Max(existing, UsedVolume(setup))', method)
        self.assertIn('if (IsWeldedPart && PositiveFinite(existing))', method)
        self.assertIn('editor.originalVolumeCap = editor.tankVolumeLiters = existing;', method)
        self.assertLess(method.index('return;'), method.index('RefreshMeasuredVolume();'))
        self.assertIn('if (!IsWeldedPart && editor.part.partInfo.partPrefab != null)', method)
        self.assertLess(E.index('Volume.CalculatePartVolume();'), E.index('foreach (Setup setup in setups) setup.Fuels.Clear();'))

    def test_no_measurement_or_utilization_when_capacity_known(self):
        self.assertIn('|| UsesWeldedFuelVolume) return;', V)
        self.assertIn('!instance.Volume.UsesWeldedFuelVolume', E)
        self.assertIn('editor.partVolumeLiters <= 0 || editor.utilization', V)
        self.assertIn('!editor.Volume.UsesWeldedFuelVolume', U)
        self.assertIn('Existing fuel capacity:', U)
        self.assertIn('if (editor.manualVolume > 0) return editor.manualVolume;', V)

    def test_four_presets_in_distributed_cfg(self):
        cfg = (ROOT / 'GameData/PartSculptor/PluginData/DefaultFuelPresets.cfg').read_text()
        self.assertEqual(cfg.count('    PRESET\n'), 4)
        for title, resource, weight in [('Liquid fuel','LiquidFuel','1'),('Liquid Fuel/Oxidizer','LiquidFuel','0.45'),('Oxidizer','Oxidizer','1'),('Monoprop','MonoPropellant','1')]:
            self.assertIn(f'name = {title}\n        category = Stock', cfg)
            self.assertIn(f'name = {resource}\n                weight = {weight}\n                fill = 100', cfg)
        self.assertIn('name = Oxidizer\n                weight = 0.55', cfg)
        self.assertNotIn('StockPreset(', P)

    def test_capacity_arithmetic(self):
        # 180 LF + 220 OX, 5 L/unit, is 2,000 L even if the tank is empty.
        limit = 180*5 + 220*5
        for weights in [(1,), (9,11), (1,), (1,)]:
            units = [limit*w/(5*sum(weights)) for w in weights]
            self.assertAlmostEqual(sum(units)*5, limit)
        self.assertEqual([limit*w/(5*20) for w in (9,11)], [180,220])

if __name__ == '__main__': unittest.main()
