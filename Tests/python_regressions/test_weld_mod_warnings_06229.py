"""Source contracts for installed-mod notices and the ReStock config guard."""
import unittest
from pathlib import Path
from weld_sources import method, EXPORT_SOURCE
S = EXPORT_SOURCE

class WeldModWarnings(unittest.TestCase):
    def test_detection_checks_configs_and_plugins(self):
        detection = S.split('static bool? reStockInstalled, freeIVAInstalled;', 1)[1].split('static bool IsReStockModelPath', 1)[0]
        for token in ('WeldModInstalled("ReStock")', 'WeldModInstalled("FreeIVA")', 'AssemblyLoader.loadedAssemblies', 'loaded.assembly.GetName().Name', 'loaded.url.Split', 'Directory.GetDirectories(gameData)', 'Path.GetFileName(folder)', 'StringComparison.OrdinalIgnoreCase'):
            self.assertIn(token, detection)

    def test_optional_second_tab_and_default(self):
        self.assertIn('enum WeldTab { PartSelection, ModWarnings, Instructions,', S)
        self.assertIn('(tab != WeldTab.ModWarnings || hasModWarnings)', S)
        self.assertIn('return weldReStockInstalled || weldFreeIVAInstalled;', S)
        self.assertIn('weldTab = weldReturnTab = WeldTab.PartSelection;', S)
        self.assertIn('weldTab = weldVisibleTabs[0];', S)
        self.assertIn('weldReStockInstalled = WeldedPartExporter.ReStockInstalled;', S)
        self.assertIn('weldFreeIVAInstalled = WeldedPartExporter.FreeIVAInstalled;', S)
        self.assertIn('int tabIndex = Array.IndexOf(weldVisibleTabs, weldTab);', S)
        self.assertIn('tabIndex, tabLabels', S)
        self.assertIn('requestedWeldTab = weldVisibleTabs[tab]', S)
        self.assertIn('if (weldTab == WeldTab.ModWarnings) DrawWeldModWarnings(wrap, warning);', S)

    def test_warnings_separate_and_specific(self):
        warn = method(S, 'static void DrawWeldModWarnings(')
        self.assertIn('It is recommended to remove both ReStock and FreeIVA', warn)
        self.assertIn('Restart KSP', warn)
        restock, freeiva = warn.split('if (weldFreeIVAInstalled)', 1)
        self.assertIn('if (weldReStockInstalled)', restock)
        self.assertIn('replaces the part model and all textures', restock)
        self.assertIn('generated AFTER ModuleManager has modified them', restock)
        self.assertIn('FreeIVA includes configs for B9PartSwitch which cannot be moved', freeiva)
        self.assertIn('ModuleFreeIVA', freeiva)
        self.assertIn('experimental and is not guaranteed to work', freeiva)
        self.assertNotIn('session.UseOriginalConfig =', warn)

    def test_restock_installation_forces_patched_everywhere(self):
        self.assertIn('bool required = weldReStockInstalled || EffectiveWeldSelection().Any(WeldedPartExporter.UsesReStockWeldModel);', S)
        self.assertIn('session.UseOriginalConfig && (WeldedPartExporter.ReStockInstalled || selectedParts.Any(WeldedPartExporter.UsesReStockWeldModel))', S)
        self.assertIn('bool requiresPatched = ReStockInstalled || parts.Any(UsesReStockWeldModel);', S)
        for parts in ('selected', 'effective'):
            self.assertIn('if (ReStockInstalled || ' + parts + '.Any(UsesReStockWeldModel)) useOriginalConfig = false;', S)
        self.assertIn('After ModuleManager patches (required: ReStock installed)', S)
        # FreeIVA alone does not force the patched config basis.
        req = S.split('static void RefreshWeldConfigRequirement()', 1)[1].split('static void WeldRemovalOptionsChanged()', 1)[0]
        self.assertNotIn('weldFreeIVAInstalled', req)

    def test_modules_basis_capitalized(self):
        self.assertIn('"Using After ModuleManager patches."', S)
        self.assertNotIn('using After ModuleManager', S)
        self.assertIn('ReStock installed: Using After ModuleManager patches', S)

if __name__ == '__main__': unittest.main()
