"""Independent geometry-reference checks plus source integration contracts.
Does not execute Unity C# or validate KSP collider motion.
"""
import math
import unittest
from collections import Counter
from pathlib import Path
from test_procedural_part_generator_0611 import signed_volume
from test_hemisphere_generator_0620 import cross, dot, sub, direction
ROOT=Path(__file__).resolve().parents[2]
GEN=(ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
EXP=(ROOT/'PartSculptor/MorphedPartExporter.cs').read_text()

def mul(v,k): return tuple(k*x for x in v)
def unit(v): return mul(v,1/math.sqrt(dot(v,v)))
def geodesic(f):
    eq=[(1,0,0),(0,0,1),(-1,0,0),(0,0,-1)]
    for q,a in enumerate(eq):
        b=(0,1,0); c=eq[(q+1)%4]
        def p(i,j): return unit(tuple((f-i-j)*x+i*y+j*z for x,y,z in zip(a,b,c)))
        for i in range(f):
            for j in range(f-i):
                v,u,w=p(i,j),p(i+1,j),p(i,j+1)
                yield v,u,w
                if i+j<f-1: yield u,p(i+1,j+1),w

def close_shell(tris,inner):
    boundary=Counter(); output=[]
    for t in tris:
        output.append(t)
        if inner: output.append(tuple(mul(t[i],inner) for i in (0,2,1)))
        for a,b in zip(t,t[1:]+t[:1]):
            if boundary[b,a]: boundary[b,a]-=1
            else: boundary[a,b]+=1
    for (a,b),count in boundary.items():
        for _ in range(count):
            ia,ib=mul(a,inner),mul(b,inner)
            output.append((b,a,ia))
            if inner: output.append((b,ia,ib))
    return output

def closed(tris):
    edges=Counter((a,b) for t in tris for a,b in zip(t,t[1:]+t[:1]))
    return all(count==1 and edges[b,a]==1 for (a,b),count in edges.items())

class GeoDoors0622(unittest.TestCase):
    def test_geodesic_frequency_count_winding_and_boundary(self):
        for f in range(1,9):
            t=list(geodesic(f)); self.assertEqual(len(t),4*f*f)
            self.assertTrue(all(dot(cross(sub(b,a),sub(c,a)),a)>0 for a,b,c in t))
            self.assertTrue(closed(close_shell(t,0)))
            self.assertTrue(closed(close_shell(t,.8)))
        self.assertIn('GeoFrequency',GEN);self.assertIn('4L*p.GeoFrequency*p.GeoFrequency',GEN)
    def test_shell_volume_and_convex_cells_exclude_center(self):
        for f in (1,2,4,8):
            t=list(geodesic(f)); solid=signed_volume(close_shell(t,0))
            self.assertGreater(solid,0);self.assertLess(solid,2*math.pi/3)
            self.assertAlmostEqual(signed_volume(close_shell(t,.8)),solid*(1-.8**3),places=12)
            for a,b,c in t:
                n=cross(sub(b,a),sub(c,a)); offset=.8*dot(n,a)
                self.assertGreater(offset,0)
                self.assertTrue(all(dot(n,mul(v,r))>=offset-1e-12 for v in (a,b,c) for r in (.8,1)))
        self.assertIn('TriangleShell(tris,center,outer,p.HollowHemisphere?p.Bore:0,false',GEN)
    def test_dome_petals_closed_and_cover_dome(self):
        for petals in (2,3):
            n=24; bands=4; pieces=[]
            for leaf in range(petals):
                tris=[]
                for j in range(bands):
                    for i in range(leaf*n//petals,(leaf+1)*n//petals):
                        a,b,c,d=(direction(i,j,n,bands),direction(i,j+1,n,bands),direction(i+1,j+1,n,bands),direction(i+1,j,n,bands))
                        if j<bands-1: tris.append((a,b,c))
                        tris.append((a,c,d))
                part=close_shell(tris,.9);self.assertTrue(closed(part));pieces.extend(tris)
                self.assertGreater(signed_volume(part),0)
            self.assertEqual(len(pieces),n*(2*bands-1))
        self.assertIn('Mathf.CeilToInt(DoorAngular/(float)Petals)*(2*DoorLatitude-1)>256',GEN)
    def test_triangle_panels_partition_and_hinge(self):
        v=[(math.cos(2*math.pi*i/3),0,math.sin(2*math.pi*i/3)) for i in range(3)]
        mid=mul(tuple(a+b for a,b in zip(v[1],v[2])),.5)
        def area(t):return math.sqrt(dot(cross(sub(t[1],t[0]),sub(t[2],t[0])),cross(sub(t[1],t[0]),sub(t[2],t[0]))))/2
        self.assertAlmostEqual(sum(map(area,[(v[0],v[1],mid),(v[0],mid,v[2])])),area(v))
        self.assertAlmostEqual(sum(area(((0,0,0),v[i],v[(i+1)%3])) for i in range(3)),area(v))
        self.assertIn('Vector3.ProjectOnPlane(mid-',GEN)
        self.assertIn('Vector3.Cross(inward,Vector3.up).normalized',GEN)
    def test_all_doors_and_separate_ui(self):
        for token in ('DoorCircle','DoorTriangle','DoorDome','DoorSquare','DoorOctagon','DoorCylinderQuarter','DoorCylinderHalf','"Doors",GUI.skin.button','"Petals (2 or 3)"','"Opening angle"','"Opening speed (degrees/sec)"'):
            self.assertIn(token,GEN)
        self.assertIn('End=p.Kind==PrimitiveKind.DoorCylinderQuarter?90:180',GEN)
    def test_leaf_mesh_hierarchy_and_config(self):
        for token in ('geometry.Leaves.Count>0','hinge.transform.localPosition=leaf.Pivot','face.transform.SetParent(hinge.transform,false)','child.transform.SetParent(hinge.transform,false)','leaf.Visual.Points[i]-=leaf.Pivot'):
            self.assertIn(token,GEN)
        for token in ('primitive.Leaves.Count>0','"door_leaf_"+leafIndex++,leaf.Pivot','leaf.Visual.ToMesh(true)','foreach(var section in leaf.Colliders)','"ModulePartSculptorDoor"','"hingeAxes"','"0,1,0,0,0"'):
            self.assertIn(token,EXP)
    def test_door_state_and_action(self):
        for token in ('public class ModulePartSculptorDoor : PartModule','[KSPField(isPersistant=true)] public bool doorOpen','[KSPField(isPersistant=true)] public float doorPosition','guiName="Open / Close door"','[KSPAction("Toggle door")]','Quaternion.AngleAxis','Mathf.MoveTowards','Physics.SyncTransforms()'):
            self.assertIn(token,GEN)
