"""Check scene unit selection and conversion invariants; not a physics test."""
from pathlib import Path
import unittest
CORE = (Path(__file__).resolve().parents[2] / 'PartSculptor' / 'PartSculptor.cs').read_text()

class PistonFlightUnits(unittest.TestCase):
    def test_scene_units(self):
        for expected in ('float travelScale = axialScale;',
                         'float ratio = travelScale / prior;',
                         'pistonTravelScale = travelScale;',
                         'pistonHardLimitScale = travelScale;',
                         '(Vector2)hard.GetValue(native) * travelScale',
                         '(float)launch.GetValue(piston) * ratio'):
            self.assertIn(expected, CORE)

    def test_round_trip(self):
        for scale in (0.5, 1.0, 2.0, 3.0):
            for fraction in (0.0, 0.25, 1.0):
                value, prior = fraction, 1.0
                for units in (scale, scale, scale, scale, scale, scale, scale):
                    value *= units / prior
                    prior = units
                    self.assertAlmostEqual(value, fraction * units)
