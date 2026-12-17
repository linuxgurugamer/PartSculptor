"""Source contracts for early event caching, not a KSP runtime test."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2]/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')
B = S.split('private static void BindWeldEngineEvent(',1)[1].split('private void BindWeldEngineEvents()',1)[0]
G = S.split('private void BindWeldEngineEvents()',1)[1].split('public override void OnLoad(',1)[0]
class EarlyEngineEvents(unittest.TestCase):
    def test_cached_events_are_existing_per_engine_events(self):
        for token in ('typeof(ModuleEngines).GetField', 'field.FieldType != typeof(BaseEvent)', 'field.IsInitOnly', 'if (field.GetValue(engine) != null) return;', 'engine.Events[eventName]', 'if (registered == null)', 'field.SetValue(engine, registered)'):
            self.assertIn(token, B)
        self.assertNotIn('new BaseEvent', B)
    def test_both_event_caches_repaired_for_welded_flight_only(self):
        for token in ('!HighLogic.LoadedSceneIsFlight', 'foreach (PartModule module in part.Modules)', 'module as ModuleEngines', 'BindWeldEngineEvent(engine, "shutdownEvent", "Shutdown")', 'BindWeldEngineEvent(engine, "activateEvent", "Activate")'):
            self.assertIn(token, G)
        self.assertLess(S.index('public partial class Welded: PartModule'), S.index('private void BindWeldEngineEvents()'))
        self.assertLess(S.index('private void BindWeldEngineEvents()'), S.index('public partial class ModulePartSculptor'))
    def test_runs_during_load_without_activating_engine(self):
        load = S.split('public override void OnLoad(ConfigNode node)',1)[1].split('public override void OnStart(',1)[0]
        self.assertIn('BindWeldEngineEvents();', load)
        for token in ('.Activate(', '.Shutdown(', 'EngineIgnited =', '.active =', 'force_activate', 'ModulesOnActivate('):
            self.assertNotIn(token, B+G+load)
    def test_logging_on_missing_or_failed_binding(self):
        for token in ('early event cache unavailable', 'early event not registered', 'early event binding failed', 'early event bound'):
            self.assertIn(token, B)
if __name__ == '__main__': unittest.main()
