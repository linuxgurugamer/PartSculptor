"""Source-level contracts; confirm actual KSP ConfigNode parsing in game."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
EXPORT = (ROOT / 'PartSculptor/MorphedPartExporter.cs').read_text()
INSPECTOR = (ROOT / 'PartSculptor/VesselInspector.cs').read_text()

class WeldJettisonControls0672(unittest.TestCase):
    def test_inspector_opens_selected_controls_outside_gui(self):
        draw = INSPECTOR.split('void Draw(int id)', 1)[-1]
        self.assertIn('"Open controls window..."', draw)
        self.assertIn('GUI.enabled = controlsEnabled && controlsTarget != null;', draw)
        self.assertIn('queuedControlsOwner = controlsTarget;', draw)
        update = INSPECTOR.split('void Update()', 1)[1].split('SyncInspectOnlyLock();', 1)[0]
        self.assertIn('IsCurrentCraftPart(controlsTarget.part)', update)
        self.assertIn('if (ModulePartSculptor.ControlsWindowVisible)', update)
        self.assertIn('ModulePartSculptor.RequestControlsWindowPart(controlsTarget.part);', update)
        self.assertIn('else\n                    controlsTarget.ToggleControlsWindow();', update)
        self.assertGreaterEqual(INSPECTOR.count('queuedControlsOwner = null;'), 3)

    def test_weld_does_not_retain_active_jettison(self):
        match = EXPORT.split('static bool IsWeldJettison(', 1)[1].split('const string WeldJettisonBegin', 1)[0]
        self.assertIn('module.name.StartsWith("MODULE:", StringComparison.Ordinal)', match)
        self.assertIn('module.GetValues("name").Any(n => n == "ModuleJettison")', match)
        self.assertIn('if (IsWeldJettison(config)) continue;', EXPORT)
        retain = EXPORT.split('static bool RetainWeldConfigModule(', 1)[1].split('static void RemapWeldThrustProviderIndex(', 1)[0]
        self.assertIn('!IsWeldJettison(module)', retain)
        self.assertIn('!source.DuplicateEngineModules.Contains(module) && !source.MergedModules.Contains(module)', retain)
        self.assertIn('if (RetainWeldConfigModule(source, module))', EXPORT)
        self.assertNotIn('"ModuleJettison"', EXPORT.split('static readonly HashSet<string> AlwaysOmit', 1)[1].split('internal const string ExportDirectory', 1)[0])

    def test_preserves_full_source_definitions_and_reports(self):
        comments = EXPORT.split('static string WeldJettisonComments(', 1)[1].split('static string WeldReport(', 1)[0]
        self.assertIn('WeldConfigModules(source.Config).Where(IsWeldJettison)', comments)
        self.assertIn('while ((line = reader.ReadLine()) != null)', comments)
        self.assertIn('text.Append("\\t// ").AppendLine(line);', comments)
        self.assertIn('WeldCommentSafe(source.Config.GetValue("name")', comments)
        self.assertIn('WriteConfigNode(text, module, 0);', EXPORT)
        self.assertIn('ModuleJettison definition(s) commented out; not active in the welded part.', EXPORT)
        self.assertIn('reported.Insert(topNodeStart, jettisonComments)', EXPORT)

    def test_preview_edits_disabled_and_report_regenerated(self):
        report = EXPORT.split('static string AddWeldReport(', 1)[1].split('static string WeldedText(', 1)[0]
        self.assertIn('WeldConfigModules(cfg).Where(IsWeldJettison).ToArray()', report)
        self.assertIn('cfg.RemoveNode(module);', report)
        self.assertIn('else previewJettison.Add(module);', report)
        self.assertIn('Regex.Escape(WeldJettisonBegin)', report)
        self.assertIn('Regex.Escape(WeldJettisonEnd)', report)
        self.assertIn('WeldReport(sources, cfg, removeFunctionality, previewJettison.Count)', report)
        self.assertIn('return AddWeldReport(text.ToString(), sources, removeFunctionality);', EXPORT)
        self.assertIn('configText = AddWeldReport(configText, sources, removeFunctionality);', EXPORT)

if __name__ == '__main__': unittest.main()
