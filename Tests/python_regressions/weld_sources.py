"""Read the production partial classes for the source-level integration tests."""
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2] / 'PartSculptor'
WELD_FILES = (
    'WeldSession', 'WeldPartSelector', 'WeldPlan', 'WeldDiagnostics', 'WeldWindow',
    'WeldModuleProcessor', 'WeldResourceProcessor', 'WeldEffectsProcessor',
    'WeldTransformMapper', 'WeldAnimationProcessor', 'WeldValidator',
    'WeldConfigWriter', 'WeldExporter', 'WeldModelWriter',
)
FILES = {name: (ROOT / (name + '.cs')).read_text(encoding='utf-8-sig')
         for name in ('MorphedPartExporter', *WELD_FILES, 'PartSculptor')}

def class_sources(name, files):
    """Group top-level declarations by owner without mixing nested types or unrelated classes."""
    pattern = re.compile(r'^    (?:public|internal) [^\n]*?class ' + re.escape(name) + r'\b.*?^    \}$', re.M | re.S)
    return '\n'.join(match.group() for file in files for match in pattern.finditer(FILES[file]))

EXPORT_SOURCE = '\n'.join(class_sources(owner, ('MorphedPartExporter', *WELD_FILES))
                          for owner in ('ModulePartSculptor', 'MorphedPartExportWindow',
                                        'ExportPartPathExtensions', 'MorphedPartExporter', 'StaticMuWriter'))
MARKER_SOURCE = class_sources('Welded', ('PartSculptor', 'WeldDiagnostics'))

def method(source, signature):
    """Scope a check to a top-level C# method, independent of the next member."""
    start = source.index(signature)
    return source[start:source.index('\n        }', start) + len('\n        }')]
