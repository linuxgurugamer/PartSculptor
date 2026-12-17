"""Offline source checks. Actual flight forces require KSP."""
from pathlib import Path
import unittest
root=Path(__file__).resolve().parents[2]/'PartSculptor'
s=(root/'MorphedPartExporter.cs').read_text()
class RcsEffects(unittest.TestCase):
    def test_unmapped_routes_to_yellow(self):
        self.assertIn('AddWeldWarningReason(experimentalReasons, "Unmapped live module:', s)
        self.assertNotIn('AddWeldWarningReason(reasons, "Unmapped live module:', s)
        self.assertIn('AddWeldWarningGroup(heading, experimentalReasons, part, experimental, experimentalGroups)',s)
    def test_per_controller_effect_and_transform(self):
        self.assertIn('m.GetValue("name") == "ModuleRCSFX" && s.RcsThrusterNames.ContainsKey(m)',s)
        self.assertIn('local[nozzle] = source.RcsThrusterNames[item.Module]',s)
        self.assertIn('while (!used.Add(unique))',s)
        self.assertIn('source.RcsEmitterNames.Add(item.Module, local)',s)
        self.assertIn('RemapWeldTransformReferences(local, source.RcsEmitterNames[pair.Key])',s)
        self.assertIn('copy.SetValue("runningEffectName", runningEffect, true)',s)
    def test_other_effects_still_shared(self):
        self.assertIn('if (source.UsesSharedEffects || source.PrivateRcsGroups.Contains(effect.name)) continue;',s)
        self.assertIn('if (definitions.Length == 0)',s)
        self.assertLess(s.index('PlanRcsRunningEffects(sources, identities, used)'),s.index('PlanSharedEffectTransforms(sources, identities)'))
    def test_flight_diagnostics(self):
        flight=(root/'PartSculptor.cs').read_text()
        self.assertIn('first observed thrust',flight)
        self.assertNotIn('if (!snapshot && probe.Fired) continue;',flight)
        self.assertIn('part.vessel != FlightGlobals.ActiveVessel',flight)

    def test_all_nozzles_and_zero_force_are_retained(self):
        flight=(root/'PartSculptor.cs').read_text()
        probe=flight.split('private void SampleWeldRcs()',1)[1].split('private void LateUpdate()',1)[0]
        self.assertIn('now - rcsHeldSince >= 0.4f',probe)
        self.assertIn('rcsSnapshots >= 48',probe)
        self.assertLess(probe.index('probe.Values[index] = force;'),probe.index('if (!probe.Fired && active)'))
        self.assertNotIn('RemoveAt(',probe.split('catch (Exception',1)[0])
        self.assertIn('input.X, input.Y, input.Z',probe)
        for field in ['partPosition=', 'partUp=', 'partForward=']:
            self.assertIn(field,flight)
            self.assertIn(field,s)
    def test_distinct_translation_commands(self):
        from itertools import product
        commands = [x+3*y+9*z+27*(p+3*r+9*t) for x,y,z,p,r,t in product((-1,0,1),repeat=6)]
        self.assertEqual(len(set(commands)),729)
        self.assertEqual(commands.count(0),1)

    def test_force_change_records_all_groups_without_translation(self):
        flight=(root/'PartSculptor.cs').read_text()
        self.assertIn('int command = translation + 27 * rotation;',flight)
        self.assertIn('if (!changed && !patternChanged && !settled && rcsSnapshots != 0) return;',flight)
        self.assertIn('foreach (var probe in rcsProbes)',flight)
        self.assertIn('command != 0 || anyThrust',flight)
        self.assertIn('Math.Abs(probe.Values[index])',flight)
