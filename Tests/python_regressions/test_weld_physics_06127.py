"""Source contracts for full-physics welded exports and launch diagnostics."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
E = (ROOT/'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
S = (ROOT/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')
MARKER = S.split('public class Welded: PartModule',1)[1].split('public partial class ModulePartSculptor',1)[0]

class WeldPhysics(unittest.TestCase):
    def test_weld_excludes_inherited_physics_flag(self):
        skip = E.split('static bool SkipWeldValue(',1)[1].split('static bool IsNativeEngineEffect',1)[0]
        self.assertIn('string.Equals(key, "PhysicsSignificance", StringComparison.OrdinalIgnoreCase)', skip)
        build = E.split('static ConfigNode BuildWeldedConfig(',1)[1].split('const string WeldCommentBegin',1)[0]
        self.assertIn('CopyWeldValues(cfg, sources, removeFunctionality);', build)
        self.assertIn('cfg.AddValue("PhysicsSignificance", "0");', build)
    def test_edited_config_normalized(self):
        normal = E.split('internal static bool NormalizeWeldPhysicsSignificance(',1)[1].split('static string AddWeldReport',1)[0]
        for t in ['StringComparison.OrdinalIgnoreCase', 'fields.Length == 1', 'fields[0].value == "0"', 'while (cfg.HasValue(key)) cfg.RemoveValue(key);', 'cfg.AddValue("PhysicsSignificance", "0");']:
            self.assertIn(t,normal)
        self.assertIn('if (NormalizeWeldPhysicsSignificance(cfg))', E.split('static string AddWeldReport(',1)[1])
        self.assertIn('configText = AddWeldReport(configText, sources, removeFunctionality);', E)
    def test_only_welds_affected(self):
        single = E.split('static bool SkipValue(',1)[1].split('static void CopyLiveNumbers',1)[0]
        self.assertNotIn('PhysicsSignificance', single)
        self.assertNotIn('PhysicsSignificance =', MARKER)
    def test_export_diagnostics_show_physical_geometry(self):
        weld = E.split('internal void SaveWelded(',1)[1].split('static void F(',1)[0]
        for t in ['selectedConfigPhysics=', 'livePhysics=', 'writtenSolidColliders=', 'exportedTrigger=', 'liveEnabled=', 'Welded.GeometryBounds(c.bounds)']:
            self.assertIn(t,weld)
    def test_read_only_packed_and_unpacked_diagnostics(self):
        snapshot = MARKER.split('private void LogWeldPhysicsSnapshot(',1)[1].split('private void LateUpdate()',1)[0]
        for t in ['part.PhysicsSignificance', 'part.rb', 'v.GetSrfVelocity().magnitude', 'v.obt_speed', 'v.packed', 'body.velocity', 'body.inertiaTensor', 'solidWrongBody=', 'physicsSamples >= 8', 'first unpacked flight-ready']:
            self.assertIn(t,snapshot)
        for t in ['!ScaleDebug.Enabled', 'body.velocity =', 'c.enabled =', 'c.isTrigger =', 'part.PhysicsSignificance =']:
            self.assertNotIn(t,snapshot)
        self.assertIn('LogWeldPhysicsSnapshot("OnLoad", false);',MARKER)
        self.assertIn('LogWeldPhysicsSnapshot("OnStart", false);',MARKER)
        self.assertIn('SampleWeldPhysicsStartup();',MARKER)

if __name__ == '__main__': unittest.main()
