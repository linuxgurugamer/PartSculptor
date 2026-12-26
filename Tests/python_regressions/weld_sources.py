"""Read the production partial classes for the source-level integration tests."""
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2] / 'PartSculptor'
PART_EXPORT_POLICY = (ROOT / 'Export/Morphed/PartExportPolicy.cs').read_text(encoding='utf-8-sig')
EXPORT_LOCALIZATION = (ROOT / 'Export/PartExportLocalization.cs').read_text(encoding='utf-8-sig')
EXPORT_PATHS = (ROOT / 'Export/PartExportPaths.cs').read_text(encoding='utf-8-sig')
WELDED_EXPORT = (ROOT / 'Welding/WeldedPartExporter.cs').read_text(encoding='utf-8-sig')
WELD_FILES = (
    'WeldSession', 'WeldPartSelector', 'WeldPlan', 'WeldDiagnostics', 'WeldWindow',
    'WeldModuleProcessor', 'WeldResourceProcessor', 'WeldEffectsProcessor', 'WeldSystemHeatProcessor',
    'WeldTransformMapper', 'WeldAnimationProcessor', 'WeldValidator',
    'WeldConfigWriter', 'WeldExporter', 'WeldModelWriter',
)
SOURCE_PATHS = {
    'PartExportKind': 'Export/PartExportKind.cs',
    'PartExportPaths': 'Export/PartExportPaths.cs',
    'PartExportLocalization': 'Export/PartExportLocalization.cs',
    'PartExportUtilities': 'Export/PartExportUtilities.cs',
    'PartExportValidator': 'Export/PartExportValidator.cs',
    'PartConfigLoader': 'Export/PartConfigLoader.cs',
    'OriginalPartConfig': 'Export/OriginalPartConfig.cs',
    'ExportConfigPreview': 'Export/ExportConfigPreview.cs',
    'GeneratedPartValidator': 'Export/GeneratedPartValidator.cs',
    'MorphedPartExporter': 'Export/Morphed/MorphedPartExporter.cs',
    'MorphedPartExportWindow': 'Export/Morphed/MorphedPartExportWindow.cs',
    'MorphedPartValidator': 'Export/Morphed/MorphedPartValidator.cs',
    'PartExportPolicy': 'Export/Morphed/PartExportPolicy.cs',
    'WeldWindow': 'Welding/UI/WeldedPartExportWindow.cs',
    'WeldSession': 'Welding/UI/WeldWindowState.cs',
    'WeldPartSelector': 'Welding/UI/WeldPartSelector.cs',
    'WeldedPartsWindow': 'Welding/UI/WeldedPartsWindow.cs',
    'WeldPlan': 'Welding/Processing/WeldSourcePreparation.cs',
    'WeldAnimationProcessor': 'Welding/Processing/WeldAnimationProcessor.cs',
    'WeldConfigWriter': 'Welding/Processing/WeldConfigWriter.cs',
    'WeldDiagnostics': 'Welding/Processing/WeldDiagnostics.cs',
    'WeldEffectsProcessor': 'Welding/Processing/WeldEffectsProcessor.cs',
    'WeldExporter': 'Welding/Processing/WeldExportFlow.cs',
    'WeldModelWriter': 'Welding/Processing/WeldModelWriter.cs',
    'WeldModuleProcessor': 'Welding/Processing/WeldModuleProcessor.cs',
    'WeldResourceProcessor': 'Welding/Processing/WeldResourceProcessor.cs',
    'WeldSystemHeatProcessor': 'Welding/Processing/WeldSystemHeatProcessor.cs',
    'WeldTransformMapper': 'Welding/Processing/WeldTransformMapper.cs',
    'WeldValidator': 'Welding/Processing/WeldValidator.cs',
    'WeldedRuntimeLoader': 'Welding/Runtime/WeldedRuntimeLoader.cs',
    'WeldEngineActivationHook': 'Welding/Runtime/WeldEngineActivationHook.cs',
    'ModuleWeldedControlSurface': 'Welding/Runtime/ModuleWeldedControlSurface.cs',
    'KBFilter': 'Welding/Runtime/KBFilter.cs',
}

FILES = {name: (ROOT / SOURCE_PATHS.get(name, name + '.cs')).read_text(encoding='utf-8-sig')
         for name in ('MorphedPartExportWindow', 'ExportConfigPreview', 'MorphedPartExporter', 'PartExportUtilities', 'PartConfigLoader', *WELD_FILES, 'PartSculptor')}

def class_sources(name, files):
    """Group top-level declarations by owner without mixing nested types or unrelated classes."""
    pattern = re.compile(r'^    (?:public|internal) [^\n]*?class ' + re.escape(name) + r'\b.*?^    \}$', re.M | re.S)
    return '\n'.join(match.group() for file in files for match in pattern.finditer(FILES[file]))

MU_FILES = ('StaticMuWriter', 'StaticMuWriter.Single', 'StaticMuWriter.Generated',
            'StaticMuWriter.Colliders', 'StaticMuWriter.Hierarchy', 'StaticMuWriter.Meshes',
            'StaticMuWriter.Materials', 'StaticMuWriter.Textures', 'StaticMuWriter.Animations',
            'StaticMuWriter.Welded', 'StaticMuWriter.WeldColliders', 'StaticMuWriter.WeldMaterials')
FILES.update({name: (ROOT / 'MuWriter' / (name + '.cs')).read_text() for name in MU_FILES})
MU_SOURCE = class_sources('StaticMuWriter', MU_FILES)
EXPORT_SOURCE = '\n'.join(class_sources(owner, ('MorphedPartExporter', 'MorphedPartExportWindow', 'ExportConfigPreview', *WELD_FILES))
                          for owner in ('ModulePartSculptor', 'MorphedPartExportWindow', 'WeldedPartExportWindow', 'ExportConfigPreview',
                                        'ExportPartPathExtensions', 'MorphedPartExporter', 'WeldedPartExporter')) + '\n' + MU_SOURCE
MARKER_SOURCE = class_sources('Welded', ('PartSculptor', 'WeldDiagnostics'))

def method(source, signature):
    """Scope a check to a top-level C# method, independent of the next member."""
    start = source.index(signature)
    return source[start:source.index('\n        }', start) + len('\n        }')]
