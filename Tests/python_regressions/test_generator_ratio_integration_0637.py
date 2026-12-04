"""Generator integration source checks and independent ratio/volume references."""
import itertools
import math
import random
import struct
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
FUEL=(ROOT/'PartSculptor/GeneratedFuelConfig.cs').read_text()
SCAN=(ROOT/'EngineRatioScanner/EngineRatioScanner.cs').read_text()

def f32(value): return struct.unpack('f', struct.pack('f',value))[0]

class GeneratorRatioIntegration(unittest.TestCase):
    def test_scanner_independent_project_and_build(self):
        ns={'m':'http://schemas.microsoft.com/developer/msbuild/2003'}
        project=ET.parse(ROOT/'PartSculptor/PartSculptor.csproj')
        self.assertTrue(any('EngineRatioScanner.csproj' in n.attrib['Include'] for n in project.findall('.//m:ProjectReference',ns)))
        scanner=ET.parse(ROOT/'EngineRatioScanner/EngineRatioScanner.csproj')
        self.assertEqual(scanner.find('.//m:AssemblyName',ns).text,'EngineRatioScanner')
        self.assertIn('EngineRatioScanner/EngineRatioScanner.csproj',(ROOT/'PartSculptor.slnx').read_text())
        self.assertIn('2:EngineRatioScanner,EngineRatioScanner/EngineRatioScanner.csproj',(ROOT/'jenkins.txt').read_text())
        for script in ('deploy.bat','buildRelease.bat'):
            self.assertIn('copy /Y "%1EngineRatioScanner.dll"',(ROOT/script).read_text())
        self.assertIn('KSPAssemblyDependency("EngineRatioScanner", 1, 0)',(ROOT/'PartSculptor/Properties/AssemblyInfo.cs').read_text())
    def test_no_existing_part_import(self):
        for token in ('ImportExisting','OriginalSubtype','OriginalTank','replaceExisting','EmitExistingB9','Save ModuleManager patch','importProblem','conversionProblems','replacementProblem'):
            self.assertNotIn(token,FUEL)
        self.assertIn('GeneratedPrimitive geometry',FUEL)
    def test_ratio_picker_and_scan_contract(self):
        for token in ('RatioScanner.Ratios','RatioScanner.IsReady','selectedRatio.Resources','RatioProposal()','ratioSetup.Resources.Clear()','ratioSetup.Resources.AddRange(proposed.Resources)','resource.FuelRatio * UnitVolume(row)','selectedRatio.Resources[i].FuelRatio / total','Queue(ApplyTankRatio)','Apply tank ratio...'):
            self.assertIn(token,FUEL)
        for token in ('IntakeAir','ElectricCharge','uniqueMixtures','VolumeFraction','MassFraction','KSPAddon.Startup.MainMenu','FuelConfiguration','ModuleManager.ConfigCache'):
            self.assertIn(token,SCAN)
    def test_named_setups_and_outputs(self):
        for token in ('Normal resources','Setup name','setupNames.Add(name)','SetupId(Setups[i].Name.Trim())','tankGuiNames','tankSwitchNames','titles.Add(setup.Name.Trim())','if (stock) foreach (Resource r in Setups[0].Resources)'):
            self.assertIn(token,FUEL)
    def test_default_formats_and_single_toggle_row(self):
        self.assertIn('bool stock, b9, fs, ifs;', FUEL)
        self.assertIn('if (GUILayout.Button("Add Resources")) Queue(() => { stock = b9 = fs = ifs = true; });', FUEL)
        self.assertNotIn('Normal resources (no switcher)', FUEL)
        start = FUEL.index('GUILayout.BeginHorizontal();', FUEL.index('internal void Draw(GeneratedPrimitive'))
        end = FUEL.index('GUILayout.EndHorizontal();', start)
        row = FUEL[start:end]
        for flag, label in (('stock', 'Normal resources'), ('b9', 'B9 Part Switch'), ('fs', 'Firespitter'), ('ifs', 'Interstellar')):
            self.assertIn('GUILayout.Toggle(' + flag + ', "")', row)
            self.assertIn('GUILayout.Label("' + label + '")', row)
        self.assertEqual(row.count('GUILayout.BeginHorizontal();'), 1)
        self.assertEqual(row.count('GUILayout.Toggle('), 4)
        self.assertIn('stock = nextStock; b9 = nextB9; fs = nextFs; ifs = nextIfs;', FUEL)
    def test_initial_resource_section_collapsed_and_output_disabled(self):
        start = FUEL.index('internal void Draw(GeneratedPrimitive')
        end = FUEL.index('GUILayout.BeginHorizontal();', start)
        collapsed = FUEL[start:end]
        self.assertIn('if (!Enabled)', collapsed)
        self.assertIn('GUILayout.Button("Add Resources")', collapsed)
        self.assertIn('return;', collapsed)
        self.assertIn('if (!Enabled) return;', FUEL.split('internal void Append(ConfigNode',1)[1].split('Validate(geometry);',1)[0])
        self.assertIn('Event.current.type != EventType.Layout', FUEL)
    def test_b9_guidance_only_for_selected_b9(self):
        self.assertIn('if (b9) priority.Add("B9");', FUEL)
        self.assertIn('if (fs) priority.Add("Firespitter");', FUEL)
        self.assertIn('if (ifs) priority.Add("Interstellar");', FUEL)
        self.assertIn('(b9 ? " Empty setups are supported only when B9 is the sole selected switcher." : "")', FUEL)
        self.assertNotIn('Priority: B9 >', FUEL)
    def test_absolute_capacity_clamps_and_fallback_volumes(self):
        for token in ('SafeBudget(geometry) - UsedVolume(setup, row)','Math.Min(units, max)','Math.Min(100, free / added.Count / UnitVolume(r))','used > SafeBudget(geometry)','case "Ore": litres = 5','default: litres = 1','L/unit (estimated)'):
            self.assertIn(token,FUEL)
        budget=850*.99999
        self.assertAlmostEqual(min(500,(budget-50*5)/5),119.9983)
    def test_mixture_preserves_unit_ratio_and_float_capacity_guard(self):
        rng=random.Random(637)
        for _ in range(300):
            budget=10**rng.uniform(-3,8)
            ratio=[10**rng.uniform(-2,2) for _ in range(3)]
            volumes=[10**rng.uniform(-2,3) for _ in ratio]
            total=sum(r*v for r,v in zip(ratio,volumes))
            units=[budget*.99999*r/total*(1-1e-14) for r in ratio]
            self.assertLessEqual(sum(u*v for u,v in zip(units,volumes)),budget)
            self.assertLessEqual(sum(f32(u)*v for u,v in zip(units,volumes)),budget)
            self.assertLessEqual(sum(f32(f32(budget)*f32(u/budget))*v for u,v in zip(units,volumes)),budget)
            for i in range(1,len(ratio)):
                self.assertTrue(math.isclose(units[i]/units[0],ratio[i]/ratio[0],rel_tol=1e-12))
