"""The welding partials must be compiled and own their assigned entry points."""
import unittest
import xml.etree.ElementTree as ET

from weld_sources import SOURCE_PATHS, FILES, ROOT, WELD_FILES, method


class WeldSourceLayout(unittest.TestCase):
    def test_project_includes_each_partial_once(self):
        project = ET.parse(ROOT / 'PartSculptor.csproj')
        includes = [node.get('Include') for node in project.iter()
                    if node.tag.split('}')[-1] == 'Compile']
        for owner in WELD_FILES:
            with self.subTest(owner=owner):
                self.assertEqual(includes.count(SOURCE_PATHS[owner].replace('/', chr(92))), 1)

    def test_responsibilities(self):
        signatures = {
            'WeldWindow': 'void DrawWeld(',
            'WeldSession': 'void ClearWeldCache(',
            'WeldPlan': 'List<WeldSource> PrepareWeld(',
            'WeldPartSelector': 'void DrawPartSelection(',
            'WeldValidator': 'void ValidateWeldRcsConfig(',
            'WeldDiagnostics': 'void WriteWeldWarningComments(',
            'WeldModuleProcessor': 'void PlanGeneralWeldModules(',
            'WeldSystemHeatProcessor': 'void PlanWeldSystemHeat(',
            'WeldResourceProcessor': 'void CollectWeldResources(',
            'WeldTransformMapper': 'void PlanWeldRcsTransforms(',
            'WeldAnimationProcessor': 'void PlanWeldAnimations(',
            'WeldEffectsProcessor': 'void PlanWeldEffects(',
            'WeldConfigWriter': 'ConfigNode BuildWeldedConfig(',
            'WeldModelWriter': 'void PlanWeldSkinnedMeshes(',
            'WeldExporter': 'void FinishWeldExport(',
        }
        self.assertEqual(set(signatures), set(WELD_FILES))
        for owner, signature in signatures.items():
            with self.subTest(owner=owner):
                self.assertIn(signature, FILES[owner])
                self.assertEqual(sum(src.count(signature) for src in FILES.values()), 1)

    def test_config_consolidates_resources_before_writing(self):
        body = method(FILES['WeldConfigWriter'], 'static ConfigNode BuildWeldedConfig(')
        self.assertIn('plan.ResourceNodes', body)
        self.assertNotIn('CollectWeldResources(', body)
        body = method(FILES['WeldResourceProcessor'], 'static void PlanWeldResources(')
        collect = 'CollectWeldResources(owner.Part,'
        write = 'WriteWeldResources(cfg, totals, ref cost);'
        self.assertEqual(body.count(collect), 1)
        self.assertEqual(body.count(write), 1)
        self.assertLess(body.index(collect), body.index(write))
        self.assertIn('void WriteWeldResources(', FILES['WeldResourceProcessor'])

    def test_selection_controls_belong_to_window(self):
        from weld_sources import class_sources

        window = class_sources('WeldedPartExportWindow', WELD_FILES)
        self.assertIn('static void DrawPartSelection(GUIStyle wrap)', window)
        self.assertIn('DrawPartSelection(wrap);', method(window, 'static void DrawWeld('))
        for prop in ('SelectedParts', 'ReferencePart', 'Candidates'):
            self.assertIn('session.' + prop, window)
        for field in ('weldRowStates', 'weldRowLabels',
                      'weldIncompatibleEngines', 'weldFrontier', 'weldEligible'):
            self.assertRegex(window, r'(?m)^        static [^\n(=]+ ' + field + r'\s*[;=]')
        for handler in ('UpdateWeldSelection', 'SelectConnectedWeldParts',
                        'SelectBranch', 'RefreshWeldDisplay'):
            self.assertIn('static void ' + handler + '(', window)
