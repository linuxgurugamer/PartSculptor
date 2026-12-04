"""Independent arc reference math and source integration contracts.
Does not run Unity mesh cooking or the KSP runtime.
"""
import math
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
GEN=(ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
EXP=(ROOT/'PartSculptor/MorphedPartExporter.cs').read_text()

def tangent(h,v,t):
    a,b=math.radians(h*t),math.radians(v*t)
    return math.sin(a)*math.cos(b),math.sin(b),math.cos(a)*math.cos(b)

def stations(length,h,v,n):
    ds=length/n
    half=math.radians(abs(h)+abs(v))/(2*n)
    if (h==0 or v==0) and half>1e-6: ds*=math.sin(half)/half
    result=[(0.,0.,0.)]
    for i in range(n):
        result.append(tuple(a+ds*b for a,b in zip(result[-1],tangent(h,v,(i+.5)/n))))
    return result

class ArcAndPetal0623(unittest.TestCase):
    def test_flat_and_vertical_circular_stations(self):
        r=2/(math.pi/2)
        for h,v in [(90,0),(-90,0),(0,90),(0,-90)]:
            pts=stations(2,h,v,24)
            for i,(x,y,z) in enumerate(pts):
                a=math.pi*i/48
                self.assertAlmostEqual(x,math.copysign(r*(1-math.cos(a)),h) if h else 0)
                self.assertAlmostEqual(y,math.copysign(r*(1-math.cos(a)),v) if v else 0)
                self.assertAlmostEqual(z,r*math.sin(a))
        self.assertIn('ds*=Mathf.Sin(halfStep)/halfStep',GEN)
    def test_combined_bend_and_tangent(self):
        end=stations(3,90,45,48)[-1]
        self.assertTrue(all(x>0 for x in end))
        tx,ty,tz=tangent(90,45,1)
        self.assertAlmostEqual(tx,math.sqrt(.5));self.assertAlmostEqual(ty,math.sqrt(.5));self.assertAlmostEqual(tz,0)
        self.assertIn('Quaternion.AngleAxis(p.ArcHorizontal*t,Vector3.up)*Quaternion.AngleAxis(-p.ArcVertical*t,Vector3.right)',GEN)
        self.assertIn('result.BottomNormal=-(frames[0]*Vector3.forward);result.TopNormal=frames[n]*Vector3.forward',GEN)
        self.assertIn('Vector(primitive.TopNormal)',EXP);self.assertIn('Vector(primitive.BottomNormal)',EXP)
    def test_arc_cells_and_visible_surface(self):
        for token in ('var cloud=new List<Vector3>(rings[i]);cloud.AddRange(rings[i+1])','var hull=ExactHull(cloud)','result.Colliders.Add(hull)','if(i>0&&InRing(a,rings[i])','if(i<n-1&&InRing(a,rings[i+1])','Face(result.Visual,a,b,c)','result.MaterialVolume=result.Visual.Volume()'):
            self.assertIn(token,GEN)
        self.assertIn('ArcSegments,1,128',GEN)
        self.assertIn('Arc cross-section is too large for the bend radius',GEN)
    def test_single_petal_selected(self):
        door=GEN.split('static GeneratedPrimitive BuildDoor',1)[1].split('static Quaternion ArcFrame',1)[0]
        self.assertIn('result.Leaves.Add(DomeLeaf(p,p.PetalNumber-1,steps));',door)
        self.assertIn('if(p.PetalNumber==1)result.Leaves.Add(FlatLeaf',door)
        self.assertIn('else result.Leaves.Add(FlatLeaf',door)
        self.assertIn('int i=p.PetalNumber-1;Vector3 pivot=',door)
        self.assertNotIn('for(int i=0;i<p.Petals;i++)',door)
        self.assertNotIn('else for(int i=0;i<3;i++)',door)
        self.assertIn('Range(PetalNumber,1,Petals,"Petal number")',GEN)
        self.assertIn('Mathf.CeilToInt(DoorAngular/(float)Petals)*(2*DoorLatitude-1)>256',GEN)
    def test_ui_and_integration(self):
        for token in ('Arc (flat / vertical / combined)','Arc centerline length (m)','Horizontal bend (degrees)','Vertical bend (degrees)','Arc width (m)','Arc thickness (m)','Arc segments','if(p.Arc)return BuildArc(p)','Petal number to generate','Only one petal is generated per part'):
            self.assertIn(token,GEN)
        self.assertIn('internal Vector3 BottomNormal=Vector3.down, TopNormal=Vector3.up',GEN)
        self.assertIn('primitive.Leaves.Count>0',EXP)
