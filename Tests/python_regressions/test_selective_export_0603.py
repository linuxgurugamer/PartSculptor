"""Source contracts for selective export; KSP runtime acceptance is separate."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
SRC = (ROOT/'PartSculptor/MorphedPartExporter.cs').read_text()

class SelectiveExport0603(unittest.TestCase):
    def test_suggest_unique_valid_name(self):
        for text in ('SuggestName(plan.SourceName)', 'SourceName = part.partInfo.name', '"[^A-Za-z0-9_-]+", "_"', '"_Morphed" : "_Morphed_"', '80 - suffix.Length', 'NameError(candidate) == null && !NameInUse(candidate, parent)'):
            self.assertIn(text, SRC)
    def test_destination_shared_by_model_and_disk(self):
        for text in ('ExportDirectory = "PartSculptor/Exports"', '"GameData"), ExportDirectory)', '"Output: GameData/" + MorphedPartExporter.ExportDirectory', 'ExportDirectory + "/" + name + "/model"', 'string destination = Path.Combine(parent, name)'):
            self.assertIn(text, SRC)
        self.assertNotIn('PartSculptorExports', SRC)
    def test_individual_selection_and_required_removal(self):
        for text in ('review = plan.HasIssues', 'choice.Remove = GUILayout.Toggle(choice.Remove, choice.Label)', 'Remove = reason != null', '!used.Contains(m)', 'used.Add(match)', 'type) + " #" + index', 'if (c.Required && !c.Remove)', 'plan.BlockReason == null'):
            self.assertIn(text, SRC)
    def test_selected_rows_only_and_mass_modifier_consistency(self):
        for text in ('if (choice.Remove) continue;', 'Copy(choice.Config)', 'CopyLiveNumbers(choice.Config, copy, choice.Live)', 'cfg.AddNode(copy)', 'c.Live == m && !c.Remove', 'plan.Keep(m)) continue;'):
            self.assertIn(text, SRC)
        self.assertNotIn('part.RemoveModule(', SRC)
    def test_independent_snapshot_options_and_revalidation(self):
        for text in ('HasEffects && !FreezeEffects', 'UnsupportedSections.Count != 0 && !DropSections', 'plan.RemoveIVA = GUILayout.Toggle', 'if (!plan.RemoveIVA)', 'plan.RemoveIVA ? "0"', 'plan.FreezeEffects, plan.RemoveIVA, morph', 'fresh.Modules[i].Live != Modules[i].Live', 'plan.Validate(part, model)'):
            self.assertIn(text, SRC)
