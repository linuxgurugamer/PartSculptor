"""Offline integration checks, not a Unity/KSP execution test."""
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path
import struct
ROOT = Path(__file__).resolve().parents[2]
SRC = ROOT/'PartSculptor'
TOOL = (SRC/'EditorStretchTool.cs').read_text()
HOST = (SRC/'FuelSwitchConfigurator/FuelSwitchConfigurator.cs').read_text()
UI = (SRC/'FuelSwitchConfigurator/EditorUi.cs').read_text()

class FuelConfiguratorWidget(unittest.TestCase):
    def test_source_and_single_lifecycle(self):
        includes = {n.attrib['Include'] for n in ET.parse(SRC/'PartSculptor.csproj').findall('.//{*}Compile')}
        files = ('FuelSwitchConfigurator', 'EditorUi', 'VolumeMath', 'ConfigEmitter', 'SnapshotSerializer', 'PresetManager')
        for name in files:
            self.assertIn('FuelSwitchConfigurator\\'+name+'.cs', includes)
            self.assertIn('namespace PartSculptor.FuelSwitchConfigurator', (SRC/'FuelSwitchConfigurator'/(name+'.cs')).read_text())
        self.assertEqual(HOST.count('[KSPAddon(KSPAddon.Startup.EditorAny, false)]'),1)
        self.assertNotIn('AddToAllToolbars', HOST)
        self.assertNotIn('toolbarControl', HOST+UI)
        self.assertIn('void Awake() { instance = this; }', HOST)
        self.assertIn('if (instance == this) instance = null;', HOST)
        self.assertIn('InputLockManager.RemoveControlLock(EditorLockId)', HOST)

    def test_button_open_and_layout(self):
        for token in ('fuelButton.onClick.AddListener(OpenFuelSwitchConfigurator)', 'FuelSwitchConfigurator.EditorWindow.OpenFromWidget()', '3f * (buttonWorldWidth + gapWorld)', 'IncludeButtonBounds(fuelToolRect,', 'fuelToolObject.SetActive(false)', 'fuelToolObject.SetActive(true)', 'Destroy(fuelToolObject)', 'Destroy(ownedFuelTexture)', 'fuelToolObject == null))', 'fuelToolRect.rotation = stockReference.rotation'):
            self.assertIn(token,TOOL)
        self.assertIn('instance.selectingParts = true;',HOST)
        self.assertIn('selectingParts = visible = true;',HOST)
        self.assertIn('editor.HideWindow();',UI)
        icon=(ROOT/'GameData/PartSculptor/PluginData/Icons/fuel_switch_38.png').read_bytes()
        self.assertEqual(icon[:8],b'\x89PNG\r\n\x1a\n')
        self.assertEqual(struct.unpack('>II',icon[16:24]),(38,38))

    def test_old_data_and_lock(self):
        self.assertIn('GameData/FuelSwitchConfigurator/Generated',HOST)
        self.assertIn('FuelSwitchConfiguratorExports',HOST)
        self.assertIn('PartSculptor_FuelSwitchConfigurator',HOST)
        self.assertIn('FuelSwitchConfigurator/PluginData/FuelPresets.json',(SRC/'FuelSwitchConfigurator/PresetManager.cs').read_text())
        self.assertIn('HasEditorInteraction',TOOL)
        self.assertIn('EventSystem.current.IsPointerOverGameObject()',HOST)

if __name__=='__main__': unittest.main()
