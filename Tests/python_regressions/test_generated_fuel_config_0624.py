"""Source contracts and independent capacity/rounding reference tests.
The executable C# runner also exercises the production FuelSwitchMath helpers.
KSP and switcher runtime validation requires the manual checklist.
"""
import math
import random
import struct
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
FUEL=(ROOT/'PartSculptor/GeneratedFuelConfig.cs').read_text()
GEN=(ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
EXP=(ROOT/'PartSculptor/MorphedPartExporter.cs').read_text()
MATH=(ROOT/'PartSculptor/FuelSwitchMath.cs').read_text()

def f32(n):return struct.unpack('f',struct.pack('f',n))[0]
def capacity(budget,share,litres):return budget*share/100/litres*.99999

class GeneratedFuelConfig0624(unittest.TestCase):
    def test_installed_resource_catalog_and_switchers(self):
        for token in ['PartResourceLibrary.Instance.resourceDefinitions','definition.volume','definition.Config','definition.unitCost','!row.DefinedVolume','PartResourceLibrary.Instance.GetDefinition(r.Name)','ModuleB9PartSwitch','FSfuelSwitch','InterstellarFuelSwitch','typeof(PartModule).IsAssignableFrom(type)']:
            self.assertIn(token,FUEL)
        self.assertIn('Compile Include="GeneratedFuelConfig.cs"',(ROOT/'PartSculptor/PartSculptor.csproj').read_text())
    def test_storage_volume_is_not_hollow_material_volume(self):
        body=GEN.split('internal static GeneratedPrimitive Build(PrimitiveParameters p)',1)[1].split('static GeneratedPrimitive BuildGeometry',1)[0]
        for token in ['if(p.Door||p.HollowHemisphere) return result','if(!full||p.OpenBottom||p.OpenTop)return result','twiceArea+=(double)a.x*b.y-(double)b.x*a.y','p.Height-2d*(p.OuterRadius-p.Bore)','Math.Abs(twiceArea)*.5*bore*bore*clearHeight','result.StorageVolume=result.MaterialVolume']:
            self.assertIn(token,body)
        for n in (3,6,32,96):
            outer=1;inner=.8;h=2
            cavity=n*math.sin(2*math.pi/n)/2*inner**2*(h-2*(outer-inner))
            self.assertGreater(cavity,0)
            self.assertLess(cavity,math.pi*inner**2*h)
    def test_mixed_capacity_and_fill_reference(self):
        budget=1*1000*.85
        lf,ox=capacity(budget,45,5),capacity(budget,55,5)
        self.assertAlmostEqual(lf,76.499235)
        self.assertAlmostEqual(ox,93.499065)
        self.assertLessEqual((lf+ox)*5,budget)
        self.assertLessEqual(lf*.25,lf)
        self.assertIn('Budget(geometry) * 0.99999',FUEL)
        self.assertIn('litres * sharePercent / 100 / litresPerUnit * 0.99999',MATH)
    def test_float_rounding_for_all_switchers(self):
        rnd=random.Random(624)
        for _ in range(500):
            budget=10**rnd.uniform(-4,8)
            split=rnd.uniform(.01,99.99)
            shares=[split,100-split]
            litres=[10**rnd.uniform(-3,4) for i in shares]
            capacities=[capacity(budget,s,l) for s,l in zip(shares,litres)]
            # FS/IFS maxAmounts and B9 baseVolume and unitsPerVolume can be floats.
            self.assertLessEqual(sum(f32(c)*l for c,l in zip(capacities,litres)),budget)
            self.assertLessEqual(sum(f32(f32(budget)*f32(c/budget))*l for c,l in zip(capacities,litres)),budget)
    def test_reject_overallocated_and_invalid_setups(self):
        for token in ['totalShare <= 100','usedLitres <= budget','utilizationPercent > 100','!FinitePositive(litresPerUnit)']:
            self.assertIn(token,MATH)
        for token in ['used > SafeBudget(geometry)','Setups.Count == 0','setup.Resources.Count == 0','!names.Add(r.Name)','Read(r.Fill,r.Name+" initial fill (0-100)",false,100)','double.IsNaN(n)','double.IsInfinity(n)']:
            self.assertIn(token,FUEL)
    def test_native_b9_subtype_resource_fields(self):
        b9=FUEL.split('void AppendB9(',1)[1].split('void AppendArraySwitcher(',1)[0]
        for token in ['"baseVolume", Number(budget)','"SUBTYPE"','"tankType", "Structural"','"unitsPerVolume", Number(Capacity(geometry, r) / budget)','"percentFilled", Number(Read(r.Fill, "initial fill", false, 100))','"switchInFlight", "false"']:
            self.assertIn(token,b9)
        self.assertNotIn('B9_TANK_TYPE',b9)
    def test_fs_and_ifs_arrays_and_initial_resources(self):
        for token in ['"resourceNames", string.Join(";", names.ToArray())','"resourceAmounts", string.Join(";", amounts.ToArray())','"initialResourceAmounts", string.Join(";", initial.ToArray())','string.Join(",", n.ToArray())','"tankSwitchNames"','"availableInFlight", "false"','Setups[0].Resources','"maxAmount", Number(capacity)','"amount", Number(capacity * Read(r.Fill']:
            self.assertIn(token,FUEL)
    def test_preview_protects_generated_resource_capacity_and_instantiation(self):
        for token in ['fuelConfig.Draw(preview,wrap,error)','BuildGeneratedConfigText(preview,exportPartName,fuelConfig)','fuelConfig.ValidatePreview(draft,generatedConfig)','fuelConfig.ValidatePreview(savedConfig??cfg,cfg)','savedBaseline!=cfg']:
            self.assertIn(token,GEN)
        self.assertIn('if(fuelConfig!=null)fuelConfig.Append(cfg,primitive)',EXP)
        self.assertIn('Validate(geometry);',FUEL)
        self.assertIn('ManagedConfig(edited)!=ManagedConfig(baseline)',FUEL)
        self.assertIn('if (kind == "RESOURCE") return true',FUEL)
        self.assertIn('name == "ModuleFuelTanks"',FUEL)
    def test_optional_and_multiple_alternative_setups(self):
        for token in ['None, B9PartSwitch, Firespitter, InterstellarFuelSwitch','if (!Enabled) return','Setups.Add(new Setup { Name =','Setups.RemoveAt(active)','Setups','Add resources','Usable volume (%)','active = index','for (int i = 0; i < Setups.Count; ++i)']:
            self.assertIn(token,FUEL)
