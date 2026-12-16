"""Source-level integration checks; KSP runtime behavior requires game testing."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2]/'PartSculptor/MorphedPartExporter.cs').read_text()
class WeldConfigSource0664(unittest.TestCase):
    def test_choice_and_preview_invalidation(self):
        for token in ('weldUseOriginalConfig = true;', 'After ModuleManager patches', 'Original config files', 'weldUseOriginalConfig = configSource == 0;', '++weldRevision; confirmWeldWarning = false;', 'name, weldTitle, removeWeldFunctionality, weldUseOriginalConfig, weldAsSubassembly, selectedWeldHatch)', 'savedBaseline, removeWeldFunctionality, weldUseOriginalConfig, weldAsSubassembly, selectedWeldHatch)'):
            self.assertIn(token, SRC)
    def test_selected_source_used(self):
        for token in ('source.Config = useOriginalConfig ? originalPlan.Source : p.partInfo.partConfig;', 'if (useOriginalConfig) throw new InvalidOperationException', 'RetainedWeldModules(p, removeFunctionality, source.Config, omitted, source.InstanceIgnores)', 'source.Config.values', 'WeldNativeValues(candidate, key, removeFunctionality)', 'ConfigNode original = source.Config;', 'WeldConfigModules(original)', 'ConfigNode first = sources[0].Config;'):
            self.assertIn(token, SRC)
    def test_comments_in_both_modes_and_after_edit(self):
        for token in ('originalPlan.OriginalFileText = File.ReadAllText', 'source.OriginalText = originalPlan.OriginalFileText;', 'sources.GroupBy(source => source.OriginalPath', 'line.IndexOf("//", StringComparison.Ordinal)', 'if (start >= 0) comment("  " + line);', 'Original comments unavailable:', 'configText = AddWeldReport(configText, sources, removeFunctionality);'):
            self.assertIn(token, SRC)
    def test_live_values_retained(self):
        for token in ('foreach (PartResource r in p.Resources)', 'welded.Amount += r.amount;', 'crewCapacity += p.CrewCapacity;', 'mass += source.Mass; cost += source.DryCost;'):
            self.assertIn(token, SRC)
if __name__ == '__main__': unittest.main()
