"""Source contracts for installed-mod notices and the ReStock config guard."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()

class WeldModWarnings(unittest.TestCase):
    def test_detection_checks_configs_and_plugins(self):
        detection = S.split('static bool? reStockInstalled, freeIVAInstalled;', 1)[1].split('static bool IsReStockModelPath', 1)[0]
        for token in ('WeldModInstalled("ReStock")', 'WeldModInstalled("FreeIVA")', 'AssemblyLoader.loadedAssemblies', 'loaded.assembly.GetName().Name', 'loaded.url.Split', 'Directory.GetDirectories(gameData)', 'Path.GetFileName(folder)', 'StringComparison.OrdinalIgnoreCase'):
            self.assertIn(token, detection)

    def test_optional_first_tab_and_default(self):
        self.assertIn('enum WeldTab { ModWarnings, PartSelection,', S)
        self.assertIn('WeldTabLabelsWithoutModWarnings = WeldTabLabels.Skip(1).ToArray()', S)
        self.assertIn('return weldReStockInstalled || weldFreeIVAInstalled;', S)
        self.assertIn('weldTab = WeldTab.PartSelection;', S)
        self.assertIn('if (HasWeldModWarnings) weldTab = WeldTab.ModWarnings;', S)
        self.assertIn('weldReStockInstalled = MorphedPartExporter.ReStockInstalled;', S)
        self.assertIn('weldFreeIVAInstalled = MorphedPartExporter.FreeIVAInstalled;', S)
        self.assertIn('int tabOffset = HasWeldModWarnings ? 0 : 1;', S)
        self.assertIn('(int)weldTab - tabOffset, tabLabels', S)
        self.assertIn('requestedWeldTab = (WeldTab)(tab + tabOffset)', S)
        self.assertIn('if (weldTab == WeldTab.ModWarnings) DrawWeldModWarnings(wrap, warning);', S)

    def test_warnings_separate_and_specific(self):
        warn = S.split('static void DrawWeldModWarnings(', 1)[1].split('static void DrawWeld(int id)', 1)[0]
        self.assertIn('It is recommended to remove both ReStock and FreeIVA', warn)
        self.assertIn('Restart KSP', warn)
        restock, freeiva = warn.split('if (weldFreeIVAInstalled)', 1)
        self.assertIn('if (weldReStockInstalled)', restock)
        self.assertIn('replaces the part model and all textures', restock)
        self.assertIn('generated AFTER ModuleManager has modified them', restock)
        self.assertIn('FreeIVA includes configs for B9PartSwitch which cannot be moved', freeiva)
        self.assertIn('ModuleFreeIVA', freeiva)
        self.assertIn('experimental and is not guaranteed to work', freeiva)
        self.assertNotIn('weldUseOriginalConfig =', warn)

    def test_restock_installation_forces_patched_everywhere(self):
        self.assertIn('bool required = weldReStockInstalled || EffectiveWeldSelection().Any(MorphedPartExporter.UsesReStockWeldModel);', S)
        self.assertIn('weldUseOriginalConfig && (MorphedPartExporter.ReStockInstalled || selectedParts.Any(MorphedPartExporter.UsesReStockWeldModel))', S)
        for parts in ('selected', 'effective', 'parts'):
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
