"""Static integration contracts and independent geometry-reference calculations.
These are not a Unity runtime or MU importer test.
"""
import math
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
GEN=(ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
EXPORT=(ROOT/'PartSculptor/MorphedPartExporter.cs').read_text()
HULL=(ROOT/'PartSculptor/FaceMorphSupport.cs').read_text()

def area(n,r):
    return n*r*r*math.sin(2*math.pi/n)/2

def frustum(n,r0,r1,h):
    a,b=area(n,r0),area(n,r1)
    return h*(a+b+math.sqrt(a*b))/3

def signed_volume(tris):
    return sum((a[0]*(b[1]*c[2]-b[2]*c[1])+a[1]*(b[2]*c[0]-b[0]*c[2])+a[2]*(b[0]*c[1]-b[1]*c[0]))/6 for a,b,c in tris)

def reference(n,r0,r1,h,inner=0,cap_bottom=0,cap_top=0,sweep=360,offset=(0,0)):
    """Independent side/cap winding reference, including cavity and sector cut faces."""
    angles=[math.radians(sweep*i/n) for i in range(n+1)]
    def point(a,y,r): return (r*math.cos(a)+offset[0]*y/h,y-h/2,r*math.sin(a)+offset[1]*y/h)
    def center(y): return point(0,y,0)
    tris=[]
    def tri(a,b,c,rev=False): tris.append((a,c,b) if rev else (a,b,c))
    def quad(a,b,c,d,rev=False): tri(a,b,c,rev);tri(a,c,d,rev)
    def side(lo,hi,rl,rh,rev=False):
        for a,b in zip(angles,angles[1:]):quad(point(a,lo,rl),point(a,hi,rh),point(b,hi,rh),point(b,lo,rl),rev)
    def cap(y,r,up,bore=0):
        for a,b in zip(angles,angles[1:]):
            if bore:quad(point(a,y,bore),point(a,y,r),point(b,y,r),point(b,y,bore),up)
            else:tri(center(y),point(a,y,r),point(b,y,r),up)
    side(0,h,r0,r1)
    cap(0,r0,False,inner if not cap_bottom else 0);cap(h,r1,True,inner if not cap_top else 0)
    if inner:
        side(cap_bottom,h-cap_top,inner,inner,True)
        if cap_bottom:cap(cap_bottom,inner,True)
        if cap_top:cap(h-cap_top,inner,False)
    if sweep!=360:
        levels=sorted(set([0,h,cap_bottom,h-cap_top]))
        for lo,hi in zip(levels,levels[1:]):
            bore=inner if cap_bottom<(lo+hi)/2<h-cap_top else 0
            for angle,rev in [(angles[0],False),(angles[-1],True)]:
                quad(point(angle,lo,bore),point(angle,hi,bore),point(angle,hi,r0+(r1-r0)*hi/h),point(angle,lo,r0+(r1-r0)*lo/h),rev)
    return signed_volume(tris)

class ProceduralGenerator0611(unittest.TestCase):
    def test_dialog_independent_of_part(self):
        self.assertIn('KSPAddon.Startup.EditorAny',GEN)
        self.assertIn('GenerateProceduralPart()',GEN)
        self.assertIn('ProceduralPartWindow.Open()', (ROOT/'PartSculptor/VesselInspector.cs').read_text())
        self.assertIn('GenerateProceduralPart();',(ROOT/'PartSculptor/PartSculptorControlsWindow.cs').read_text())
        self.assertIn('Compile Include="ProceduralPartGenerator.cs"',(ROOT/'PartSculptor/PartSculptor.csproj').read_text())
    def test_requested_controls_and_bounds(self):
        for label in ['Width','Height','Depth','Number of sides','Top radius','Bottom / prism radius','Inner radius','Outer radius','Wall thickness','Corner radius','End chamfer size','Angular resolution','Vertical subdivisions','Horizontal subdivisions','Start angle','End angle','Top X offset','Bottom Z offset','Open bottom','Open top','Smooth shading']:
            self.assertIn(label,GEN)
        for text in ['p.Validate();','float.IsNaN','65535','>256','Range(End-Start,1,360','UseWall ? OuterRadius-Wall : InnerRadius']:
            self.assertIn(text,GEN)
    def test_frustums_and_apex_reference(self):
        for n in [3,4,6,32,96]:
            for radii in [(1,1),(1,.4),(1,0),(0,1)]:
                self.assertAlmostEqual(reference(n,*radii,2,offset=(.3,-.7)),frustum(n,*radii,2),places=10)
        self.assertIn('if(Scale(p,y,innerDisk)==0f)return;',GEN)
    def test_chamfered_end_band_reference(self):
        n=12; radius=1; bevel=.15; height=2
        expected=2*frustum(n,radius-bevel,radius,bevel)+area(n,radius)*(height-2*bevel)
        actual=(reference(n,radius-bevel,radius,bevel)+reference(n,radius,radius,height-2*bevel)+reference(n,radius,radius-bevel,bevel))
        self.assertAlmostEqual(actual,expected,places=10)
        self.assertIn('b.Add(p.Chamfer); b.Add(p.Height-p.Chamfer)',GEN)
        self.assertIn('Mathf.Max(0,p.Chamfer-Mathf.Min(y,p.Height-y))',GEN)
    def test_open_and_capped_tube_volume_reference(self):
        for lower,upper in [(0,0),(.2,0),(0,.2),(.2,.2)]:
            expected=area(32,1)*2-area(32,.8)*(2-lower-upper)
            self.assertAlmostEqual(reference(32,1,1,2,.8,lower,upper,offset=(.1,.2)),expected,places=10)
        self.assertIn('Side(m,p,q,innerY,true,full)',GEN)
        self.assertIn('if(!p.OpenBottom)Cap(m,p,q,low,true,false,true)',GEN)
        self.assertIn('if(!p.OpenTop)Cap(m,p,q,high,false,false,true)',GEN)
    def test_partial_sector_volume_reference(self):
        n=12;sweep=135
        expected=n*(1-.6**2)*math.sin(math.radians(sweep/n))
        self.assertAlmostEqual(reference(n,1,1,2,.6,sweep=sweep),expected,places=10)
        self.assertIn('CutWall(m,p,q[0]',GEN)
        self.assertIn('CutWall(m,p,q[q.Count-1]',GEN)
    def test_colliders_do_not_fill_bore_or_sector(self):
        self.assertIn('if(full&&!p.Tube)',GEN)
        self.assertIn('if(hole){cloud.Add(Point(p,a,h,true));cloud.Add(Point(p,b,h,true));}else cloud.Add(Center(p,h));',GEN)
        self.assertIn('ProceduralConvexHull.TryExact(points,out hull)',GEN)
        exact=HULL.split('internal static bool TryExact(',1)[1].split('internal static bool TryPair',1)[0]
        self.assertNotIn('Sample(',exact)
        self.assertIn('BuildConditioned(points, true, out hull)',exact)
    def test_preview_and_config_editing(self):
        for text in ['DrawWireframe(view)','geometryKey','savedGeometryKey!=geometryKey','ValidateEditedConfig(draft,exportPartName,generated: true)','Reset to generated','"Save"','"Cancel"','requestedConfig.HasValue']:
            self.assertIn(text,GEN)
    def test_export_config_and_atomic_assets(self):
        cfg=EXPORT.split('internal static string BuildGeneratedConfigText(',1)[1].split('internal static string ExportGenerated(',1)[0]
        for field in ['"name"','"title"','"mass"','"cost"','"node_stack_top"','"node_stack_bottom"','"node_attach"','"ModulePartSculptor"','"MODEL"','"Structural"']:
            self.assertIn(field,cfg)
        export=EXPORT.split('internal static string ExportGenerated(',1)[1].split('internal static string BuildConfigText',1)[0]
        for text in ['ValidateEditedConfig(cfg,name,generated: true)','NameInUse(name,parent)','StaticMuWriter.SaveGenerated','Directory.Move(temporary,destination)','Directory.Delete(temporary,true)']:
            self.assertIn(text,export)
        writer=EXPORT.split('internal static void SaveGenerated(',1)[1].split('internal void SaveWelded',1)[0]
        for text in ['w.Write(76543);w.Write(5)','primitive.Visual.ToMesh(true)','primitive.Colliders','MeshColliderRecord','"KSP/Diffuse"','"generated.png"','UnityEngine.Object.Destroy']:
            self.assertIn(text,writer)

if __name__=='__main__':unittest.main()
