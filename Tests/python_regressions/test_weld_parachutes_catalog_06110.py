"""Source integration checks only; run KSP to verify the live behavior."""
import unittest
from pathlib import Path
R=Path(__file__).resolve().parents[2]
H=(R/'PartSculptor/Welding/Runtime/WeldEngineActivationHook.cs').read_text()
L=(R/'PartSculptor/Welding/Runtime/WeldedRuntimeLoader.cs').read_text()
C=(R/'PartSculptor/Welding/Runtime/KBFilter.cs').read_text().split('public class KBFilter : MonoBehaviour',1)[1]
G=H.split('private static bool BeforeForceActivate(',1)[1].split('private static bool IsWelded(',1)[0]
class WeldParachuteCatalog(unittest.TestCase):
    def test_stock_and_mod_parachutes_protected_even_without_engine(self):
        for t in ('FindModuleImplementing<ModuleParachute>() != null','Modules.Contains("RealChuteModule")','Modules.Contains("RealChuteFAR")','if (!hasEngine && !hasParachute) return true;'):
            self.assertIn(t,G)
        self.assertIn('if (stageActivationDepth > 0) return true;',G)
        self.assertIn('!IsWelded(__instance)',G)
        self.assertIn('"; parachute=" + hasParachute',G)
    def test_refresh_late_and_recheck_category(self):
        self.assertLess(L.index('RestoreSessionParts("editor ready", true);'), L.index('RestoreSessionParts("editor settled", true);'))
        self.assertIn('new WaitForSecondsRealtime(1f)',L)
        self.assertGreaterEqual(L.count('KBFilter.EnsureWelderCategory();'),2)
        self.assertIn('registeredCategorizer == categorizer && registeredParent == filter',C)
        self.assertIn('registeredWelder.button != null',C)
    def test_category_config_fallback(self):
        self.assertIn('part.partPrefab.Modules.Contains("Welded")',C)
        self.assertIn('part.partConfig.GetNodes("MODULE")',C)
    def test_live_search_tags_preserve_existing_tags(self):
        self.assertGreaterEqual(L.count('EnsureRuntimeSearchTags(info);'),2)
        self.assertIn('new[] { "weld", "welded" }',L)
        self.assertIn('if (words.Add(tag)) tags +=',L)
        self.assertIn('info.tags = tags;',L)
    def test_read_only_catalog_diagnostics(self):
        self.assertIn('GetComponentsInChildren<EditorPartIcon>(true)',L)
        self.assertIn('icon.HasIconOrThumbnail',L)
        self.assertIn('icon.isGrey',L)
        for t in ('list.ExcludeFilters','list.CategorizerFilters','list.GreyoutFilters','new List<AvailablePart> { info }','probe.FilterList(candidate)','if (state == lastCatalogState) return;'):
            self.assertIn(t,L)
        self.assertNotIn('.RemoveFilter(',L)
        self.assertNotIn('lastCatalogStatePlaceholder',L)
if __name__=='__main__': unittest.main()
