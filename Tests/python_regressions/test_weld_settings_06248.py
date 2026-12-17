"""Welding window contracts. The screen cases check the bounds arithmetic without Unity."""
from pathlib import Path
import re
import unittest
D = Path(__file__).resolve().parents[2] / 'PartSculptor'
from weld_sources import EXPORT_SOURCE
W = EXPORT_SOURCE
F = (D / 'FuelSwitchConfigurator/FuelSwitchConfigurator.cs').read_text()
UI = (D / 'FuelSwitchConfigurator/EditorUi.cs').read_text()

class Settings(unittest.TestCase):
    def test_sections(self):
        sections = re.findall(r'Fold\(Section\.(\w+), "', W)
        self.assertEqual(sections, ['General','Modules','ModuleList','Crew','Inventory','Solar','Special','Fuel','Advanced'])
        for old in ['WeldTab.Modules','WeldTab.WeldOptions','WeldTab.FuelSwitchConfigs']:
            self.assertNotIn(old,W)
        for token in ['expanded.UnionWith(nextExpanded)', 'nextExpanded.Add(Section.General)',
                      'nextExpanded.Add(Section.Crew)', 'nextExpanded.Add(Section.Special)',
                      'nextExpanded.Add(target)', 'focusSection = target']:
            self.assertIn(token,W)

    def test_current_fuel(self):
        for token in ['ReadWeldOutput(savedConfig', 'ReadWeldOutputBase(current, false)',
                      'DescribeWeldFuel(cfg, useSnapshot ? weldFuelSnapshot : null',
                      'Open Fuel Switch Configurator','GUILayout.Label(fuelContents','ValidateWeldFuelBasis();']:
            self.assertIn(token,W)
        self.assertIn('ConfigEmitter.OriginalFuelConfig(definition, switches, tanks)',F)
        self.assertIn('SnapshotSerializer.DecodeSnapshot(snapshot)',F)

    def test_screen_fit(self):
        self.assertIn('FitWeldFuelWindow(parentWindow.x, parentWindow.y)',F)
        self.assertIn('FitWeldFuelWindow(moved.x, moved.y)',UI)
        self.assertIn('GUILayout.BeginScrollView(weldViewport',UI)
        self.assertIn('Mathf.Clamp(x, 0f, Screen.width - width)',F)
        self.assertIn('Mathf.Clamp(y, 0f, Screen.height - height)',F)
        sizes = re.findall(r'Mathf.Min\((\d+)f, Screen\.(?:width|height)\)',F)
        self.assertEqual(sizes[:2],['720','600'])
        for w,h,x,y,expected in [(1920,1080,155,92,(155,92)),(1024,768,500,270,(304,168)),
                (1280,720,600,30,(560,30)),(640,480,55,55,(0,0)),(720,600,-15,-15,(0,0))]:
            self.assertEqual(tuple(max(0,min(a,b-min(b,int(c)))) for a,b,c in zip((x,y),(w,h),sizes)),expected)

    def test_export_options(self):
        for key in ['omitInterior','interiorSource','interiorIndex','reportComments','reportSources','reportWarnings','logRcs']:
            self.assertIn('MorphedPartExportWindow.'+key,W)
        self.assertIn('weldIgnoredModules.Add("ModuleInventoryPart")',W)
        self.assertIn('if (rcsDiagnostics) SampleWeldRcs();',(D/'PartSculptor.cs').read_text())

    def test_status_uses_current_weld(self):
        status = W.split('static void DrawWeldStatus(',1)[1].split('static void DrawWeld(int id)',1)[0]
        for text in ['weldPhysicalParts.Count', 'weldModulesRevision == weldRevision', 'weldModules.HasFinal',
                     'weldModules.Rows.Sum(r => r.Final)', 'Ready to Weld', 'Confirm Warning', 'Review Errors']:
            self.assertIn(text, status)
        self.assertIn('DrawWeldStatus(effectiveSelection.Count, errors, warnings, hasFunctionality && !confirmWeldWarning)', W)
        self.assertIn('WeldReasonCount(weldExperimentalWarningGroups.Keys)', W)
        self.assertIn('WeldReasonCount(weldRedWarningGroups.Keys)', W)
        self.assertIn('if (welding) weldModulesDirty = true;', W)

    def test_functionality_is_exclusive(self):
        modes = W.split('int mode = !removeWeldFunctionality',1)[1].split('Fold(Section.ModuleList',1)[0]
        self.assertIn('int chosen = mode;',modes)
        self.assertEqual(modes.count('GUILayout.Toggle('),3)
        for index in range(3):
            self.assertIn('GUILayout.Toggle(mode == %d,' % index,modes)
            self.assertIn('&& mode != %d) chosen = %d;' % (index,index),modes)
        self.assertEqual(modes.count('WeldRemovalOptionsChanged();'),1)

    def test_fuel_row(self):
        fuel = W.split('if (Fold(Section.Fuel,',1)[1].split('if (Fold(Section.Advanced,',1)[0]
        row = fuel.split('using (new GUILayout.HorizontalScope())',1)[1].split('if (weldModulesError',1)[0]
        self.assertIn('GUILayout.Space(24f)',row)
        self.assertLess(row.index('GUILayout.Button(openLabel'),row.index('GUI.enabled = enabled;'))
        self.assertLess(row.index('GUI.enabled = enabled;'),row.index('GUILayout.Button(refreshLabel'))
        self.assertEqual(row.count('GUILayout.Width(actionWidth), GUILayout.Height(actionHeight)'),2)

    def test_compact_action_pairs(self):
        self.assertIn('width = Mathf.Max(1f, usable / 3f);', W)
        for left, right in [('openLabel','refreshLabel'), ('advancedLabel','allLabel')]:
            start = W.index('WeldActionStyle(' + left + ', ' + right)
            row = W[W.rindex('using (new GUILayout.HorizontalScope())',0,start):W.index('\n                }',start)]
            self.assertIn('GUILayout.Space(24f);', row)
            self.assertLess(row.index('GUILayout.Button(' + left), row.index('GUILayout.FlexibleSpace();'))
            self.assertLess(row.index('GUILayout.FlexibleSpace();'), row.index('GUILayout.Button(' + right))
            self.assertEqual(row.count('GUILayout.Width(actionWidth), GUILayout.Height(actionHeight)'), 2)
        self.assertIn('GUILayout.Height(actionHeight))) resetConfirm = true;',W)
