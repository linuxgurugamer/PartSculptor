"""Static integration contracts and independent analytic mesh reference checks."""
import math
import unittest
from pathlib import Path
from test_procedural_part_generator_0611 import signed_volume, frustum

GEN=(Path(__file__).resolve().parents[2]/'PartSculptor/ProceduralPartGenerator.cs').read_text()
DOME=GEN.split('static GeneratedPrimitive BuildHemisphere(',1)[1].split('internal static GeneratedPrimitive Build(',1)[0]

def direction(i,j,n,m):
    if j==m: return (0.,1.,0.)
    a=2*math.pi*(i%n)/n; b=math.pi*j/(2*m)
    return (math.cos(b)*math.cos(a),math.sin(b),math.cos(b)*math.sin(a))

def point(i,j,n,m,r,outer):
    x,y,z=direction(i,j,n,m); return (r*x,r*y-outer/2,r*z)

def shell(n,m,outer,inner=0):
    tris=[]
    def tri(a,b,c,reverse=False):
        if len({a,b,c})==3: tris.append((a,c,b) if reverse else (a,b,c))
    def quad(a,b,c,d,reverse=False):
        tri(a,b,c,reverse);tri(a,c,d,reverse)
    for r,reverse in [(outer,False)]+([(inner,True)] if inner else []):
        for j in range(m):
            for i in range(n):
                quad(point(i,j,n,m,r,outer),point(i,j+1,n,m,r,outer),point(i+1,j+1,n,m,r,outer),point(i+1,j,n,m,r,outer),reverse)
    for i in range(n):
        a=point(i,0,n,m,inner,outer) if inner else (0.,-outer/2,0.)
        b=point(i,0,n,m,outer,outer);c=point(i+1,0,n,m,outer,outer)
        if inner: quad(a,b,c,point(i+1,0,n,m,inner,outer))
        else: tri(a,b,c)
    return tris

def poly_volume(n,m,r):
    lat=[math.pi*j/(2*m) for j in range(m+1)]
    return sum(frustum(n,r*math.cos(a),r*math.cos(b),r*(math.sin(b)-math.sin(a))) for a,b in zip(lat,lat[1:]))

def sub(a,b): return tuple(x-y for x,y in zip(a,b))
def cross(a,b):return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
def dot(a,b):return sum(x*y for x,y in zip(a,b))

class Hemisphere0620(unittest.TestCase):
    def test_both_shapes_integrate_with_grid_and_existing_export(self):
        for token in ['SolidHemisphere, HollowHemisphere','"Solid hemisphere","Hollow hemisphere"','new Texture2D[Shapes.Length+Doors.Length]','int shapeRows=(Shapes.Length+1)/2','if(p.Hemisphere)return BuildHemisphere(p);','MakeShapeThumbnail(p.Kind)','pendingPrimitive=preview']:
            self.assertIn(token,GEN)
    def test_controls_and_validation(self):
        for token in ['Range(Latitude,2,32','Angular*Latitude>256','p.OuterRadius,p.Tube||dome','p.InnerRadius,hollow&&!p.UseWall','p.Wall,hollow&&p.UseWall','p.Latitude,dome','p.Height,!dome','p.BottomRadius,!dome']:
            self.assertIn(token,GEN)
    def test_solid_and_hollow_volume(self):
        for n,m in [(3,2),(12,4),(32,8),(96,32)]:
            for r,inner in [(1,0),(2,.8),(.625,.45)]:
                self.assertAlmostEqual(signed_volume(shell(n,m,r,inner)),poly_volume(n,m,r)-poly_volume(n,m,inner),places=10)
        self.assertLess(abs(poly_volume(96,32,1)-2*math.pi/3),.01)
    def test_closed_material_surface_and_winding(self):
        for inner in [0,.8]:
            edges={}
            for t in shell(12,4,1,inner):
                for a,b in zip(t,t[1:]+t[:1]):
                    edges[(a,b)]=edges.get((a,b),0)+1
            self.assertTrue(all(count==1 and edges.get((b,a))==1 for (a,b),count in edges.items()))
        self.assertIn('if(p.HollowHemisphere)DomeSide(m,p,inner,true)',DOME)
        self.assertIn('m.Quad(a,b,c,d)',DOME)
    def test_wall_cell_inner_plane_excludes_cavity(self):
        # All eight vertices of each wall cell are on/outside its inner
        # chord plane. Convexification cannot introduce the sphere center.
        for n,m in [(3,2),(32,8),(8,32)]:
            for j in range(m):
                for i in range(n):
                    a=direction(i,j,n,m);b=direction(i,j+1,n,m);c=direction(i+1,j,n,m)
                    normal=cross(sub(b,a),sub(c,a));offset=dot(normal,a)*.8
                    self.assertGreater(offset,0)
                    for r in [.8,1.]:
                        for k in [j,j+1]:
                            for l in [i,i+1]:
                                self.assertGreaterEqual(dot(normal,tuple(r*x for x in direction(l,k,n,m))),offset-1e-12)
        self.assertIn('cloud.Add(DomePoint(p,l,k,inner))',DOME)
        self.assertIn('ExactHull(cloud)',DOME)
    def test_attachment_and_smooth_normals(self):
        for token in ['result.BottomNode=center','result.TopNode=Vector3.up*(outer*.5f)','result.BottomDiameter=result.Diameter=2*outer','result.TopDiameter=0','result.SurfaceNormal=Vector3.Cross']:
            self.assertIn(token,DOME)
        self.assertIn('if(latitude==bands)return Vector3.up;',GEN)
        self.assertIn('m.NormalOverrides[index]=(inner?-1f:1f)*DomeDirection',GEN)
        self.assertIn('normals[item.Key]=item.Value',GEN)
