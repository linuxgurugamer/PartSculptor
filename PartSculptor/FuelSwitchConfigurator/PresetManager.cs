using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using UnityEngine;

using RatioScanner = global::EngineRatioScanner.EngineRatioScanner;

namespace PartSculptor.FuelSwitchConfigurator
{
    public partial class EditorWindow
    {
        // ConfigNode preset library, portable JSON sharing and setup application.
        private sealed class PresetManager
        {
            private readonly EditorWindow editor;
            public PresetManager(EditorWindow editor)
            {
                this.editor = editor;
            }

            public readonly List<FuelPreset> presets = new List<FuelPreset>();
            public bool presetsLoaded, showPresetRatios;
            private string presetDiskText;
            public string presetName = "", presetCategory = "General", presetFilter = "", presetFile = "FuelPresets.json", presetRatioSearch = "";
            public FuelPreset selectedPreset, pendingDeletePreset;
            public RatioScanner.TankMixture presetRatio;
            public Vector2 presetListScroll, presetDetailScroll, presetRatioScroll;
            private Action pendingPresetAction;
            private const int MaxPresetBytes = 4 * 1024 * 1024;
            private string PresetLibraryPath()
            {
                return Path.Combine(KSPUtil.ApplicationRootPath, "GameData/PartSculptor/PluginData/FuelPresets.cfg");
            }
            private string DefaultPresetLibraryPath()
            {
                return Path.Combine(KSPUtil.ApplicationRootPath, "GameData/PartSculptor/PluginData/DefaultFuelPresets.cfg");
            }
            public string PresetSharePath()
            {
                string name = presetFile.Trim();
                if (name.Length == 0)
                {
                    throw new Exception("Enter a preset filename.");
                }

                if (!name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    name += ".json";
                }

                if (name.Length > 128 || !Safe(name) || name.StartsWith(".") || name.Contains(".."))
                {
                    throw new Exception("Enter a JSON filename without a directory path.");
                }

                string stem = name.Split('.')[0].ToUpperInvariant();
                return new[] { "CON", "PRN", "AUX", "NUL" }.Contains(stem) ||
                    (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && stem[3] >= '1' && stem[3] <= '9')
                    ? throw new Exception("Reserved preset filename.")
                    : Path.Combine(KSPUtil.ApplicationRootPath, "FuelSwitchConfiguratorPresets", name);
            }
            private static void ValidatePresetDocument(PresetDocument doc)
            {
                if (doc == null || doc.version != 1 || doc.presets == null || doc.presets.Length > 1000)
                {
                    throw new Exception("Invalid or unsupported preset document.");
                }

                foreach (var p in doc.presets)
                {
                    if (p == null || string.IsNullOrWhiteSpace(p.name) || p.name.Length > 200 || string.IsNullOrWhiteSpace(p.category) || p.category.Length > 100 ||
                        p.setups == null || p.setups.Length == 0 || p.setups.Length > 200 || (!p.group && p.setups.Length != 1))
                    {
                        throw new Exception("Invalid preset name, category or setup count.");
                    }

                    HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var s in p.setups)
                    {
                        if (s == null || !SafeSetupName(s.name) || s.name.Length > 200 || !names.Add(s.name) || s.fuels == null || s.fuels.Length > 200)
                        {
                            throw new Exception("Invalid preset setup.");
                        }

                        HashSet<string> resources = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var f in s.fuels)
                        {
                            if (f == null || !Safe(f.name) || !resources.Add(f.name) || !PositiveFinite(f.weight) || double.IsNaN(f.fill) || f.fill < 0 || f.fill > 100)
                            {
                                throw new Exception("Invalid preset resource.");
                            }
                        }

                        if (s.fuels.Length > 0 && !PositiveFinite(s.fuels.Sum(f => f.weight)))
                        {
                            throw new Exception("Invalid resource ratio sum.");
                        }
                    }
                }
            }
            public static string EncodePresets(IEnumerable<FuelPreset> entries)
            {
                PresetDocument doc = new PresetDocument { version = 1, presets = entries.ToArray() };
                ValidatePresetDocument(doc);
                string text = JsonUtility.ToJson(doc, true);
                return Encoding.UTF8.GetByteCount(text) > MaxPresetBytes ? throw new Exception("Preset document exceeds 4 MB.") : text;
            }
            public static FuelPreset[] DecodePresets(string text)
            {
                if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > MaxPresetBytes)
                {
                    throw new Exception("Empty or oversized preset document.");
                }

                var doc = JsonUtility.FromJson<PresetDocument>(text);
                ValidatePresetDocument(doc);
                return doc.presets;
            }
            public static string ReadPresetFile(string path)
            {
                FileInfo info = new FileInfo(path);
                return info.Length > MaxPresetBytes || (info.Attributes & FileAttributes.ReparsePoint) != 0
                    ? throw new Exception("Oversized or linked preset file.")
                    : File.ReadAllText(path);
            }
            private static void WritePresetFile(string path, string expected, string text)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = Path.Combine(Path.GetDirectoryName(path), ".fsc-preset-" + Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    File.WriteAllText(temp, text, new UTF8Encoding(false));
                    if (expected == null)
                    {
                        File.Move(temp, path); // Fails if a new file appeared.
                    }
                    else
                    {
                        if (!File.Exists(path) || ReadPresetFile(path) != expected)
                        {
                            throw new Exception("Preset file changed on disk; reload before saving.");
                        }

                        File.Replace(temp, path, null);
                    }
                }
                finally
                {
                    if (File.Exists(temp))
                    {
                        File.Delete(temp);
                    }
                }
            }
            // Use a named ConfigNode root, with repeated PRESET, SETUP and RESOURCE children.
            private const string LibraryNode = "PARTSCULPTOR_FUEL_PRESETS";
            private static bool SafeConfigValue(string value)
            {
                return !string.IsNullOrWhiteSpace(value) && value == value.Trim() &&
                    !value.Contains("//") && !value.Contains("{") && !value.Contains("}") &&
                    !value.Contains("=") && !value.Any(char.IsControl);
            }

            private static string RequiredPresetValue(ConfigNode node, string key)
            {
                string[] values = node.GetValues(key);
                return values.Length != 1 || string.IsNullOrWhiteSpace(values[0])
                    ? throw new Exception("Expected one " + key + " value in " + node.name + ".")
                    : values[0];
            }
            private static string EncodeLibrary(IEnumerable<FuelPreset> entries)
            {
                PresetDocument doc = new PresetDocument { version = 1, presets = entries.ToArray() };
                ValidatePresetDocument(doc);
                ConfigNode root = new ConfigNode(LibraryNode);
                root.AddValue("version", "1");
                foreach (var preset in doc.presets)
                {
                    if (!SafeConfigValue(preset.name) || !SafeConfigValue(preset.category))
                    {
                        throw new Exception("Preset names and categories must be plain KSP config values (no braces, equals signs, comments or control characters).");
                    }

                    var node = root.AddNode("PRESET");
                    node.AddValue("name", preset.name);
                    node.AddValue("category", preset.category);
                    node.AddValue("group", preset.group ? "true" : "false");
                    foreach (var setup in preset.setups)
                    {
                        if (!SafeConfigValue(setup.name))
                        {
                            throw new Exception("Invalid KSP config setup name.");
                        }

                        var setupNode = node.AddNode("SETUP");
                        setupNode.AddValue("name", setup.name);
                        foreach (var fuel in setup.fuels)
                        {
                            var resource = setupNode.AddNode("RESOURCE");
                            resource.AddValue("name", fuel.name);
                            resource.AddValue("weight", Fmt(fuel.weight));
                            resource.AddValue("fill", Fmt(fuel.fill));
                        }
                    }
                }
                string text = ConfigEmitter.NodeText(root);
                return Encoding.UTF8.GetByteCount(text) > MaxPresetBytes ? throw new Exception("Preset document exceeds 4 MB.") : text;
            }
            private static FuelPreset[] DecodeLibrary(string text)
            {
                if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > MaxPresetBytes)
                {
                    throw new Exception("Empty or oversized preset document.");
                }

                var parsed = ConfigNode.Parse(text) ?? throw new Exception("Cannot read preset library.");

                var roots = parsed.name == LibraryNode ? new[] { parsed } : parsed.GetNodes(LibraryNode);
                if (roots.Length != 1 || RequiredPresetValue(roots[0], "version") != "1")
                {
                    throw new Exception("Invalid or unsupported preset library.");
                }

                List<FuelPreset> entries = new List<FuelPreset>();
                foreach (var node in roots[0].GetNodes("PRESET"))
                {
                    bool group;
                    if (!bool.TryParse(RequiredPresetValue(node, "group"), out group))
                    {
                        throw new Exception("Invalid preset group flag.");
                    }

                    entries.Add(new FuelPreset
                    {
                        name = RequiredPresetValue(node, "name"),
                        category = RequiredPresetValue(node, "category"),
                        group = group,
                        setups = node.GetNodes("SETUP").Select(setup => new PresetSetup
                        {
                            name = RequiredPresetValue(setup, "name"),
                            fuels = setup.GetNodes("RESOURCE").Select(resource => new PresetFuel
                            {
                                name = RequiredPresetValue(resource, "name"),
                                weight = Parse(RequiredPresetValue(resource, "weight")),
                                fill = Parse(RequiredPresetValue(resource, "fill"))
                            }).ToArray()
                        }).ToArray()
                    });
                }
                PresetDocument doc = new PresetDocument { version = 1, presets = entries.ToArray() };
                ValidatePresetDocument(doc);
                return doc.presets;
            }
            public void ReloadPresets()
            {
                string path = PresetLibraryPath();
                string userText = File.Exists(path) ? ReadPresetFile(path) : null;
                string text = userText;
                if (userText == null)
                {
                    string defaultsPath = DefaultPresetLibraryPath();
                    if (File.Exists(defaultsPath))
                    {
                        text = ReadPresetFile(defaultsPath);
                    }
                }
                var entries = text == null ? new FuelPreset[0] : DecodeLibrary(text);
                // Track only the user file for optimistic concurrency, not the defaults.
                // An existing empty user library takes precedence over the defaults.
                presets.Clear();
                presets.AddRange(entries);
                presetDiskText = userText;
                presetsLoaded = true;
                selectedPreset = null;
                pendingDeletePreset = null;
            }
            private void CommitPresets(List<FuelPreset> entries)
            {
                if (!presetsLoaded)
                {
                    throw new Exception("Reload the preset library first.");
                }

                string text = EncodeLibrary(entries);
                WritePresetFile(PresetLibraryPath(), presetDiskText, text);
                presets.Clear();
                presets.AddRange(entries);
                presetDiskText = text;
            }
            private static PresetSetup MakePresetSetup(Setup setup)
            {
                var fuels = setup.Fuels.Select(f => new PresetFuel { name = f.Name, weight = Parse(f.Capacity), fill = Parse(f.Fill) }).ToArray();
                double sum = fuels.Sum(f => f.weight);
                if (fuels.Length > 0 && !PositiveFinite(sum))
                {
                    throw new Exception("Invalid setup capacity.");
                }

                foreach (var f in fuels)
                {
                    f.weight /= sum;
                }

                return new PresetSetup { name = setup.Name.Trim(), fuels = fuels };
            }
            private static FuelPreset CopyPreset(FuelPreset source)
            {
                return new FuelPreset
                {
                    name = source.name,
                    category = source.category,
                    group = source.group,
                    setups = source.setups.Select(s => new PresetSetup
                    {
                        name = s.name,
                        fuels = s.fuels.Select(f => new PresetFuel { name = f.name, weight = f.weight, fill = f.fill }).ToArray()
                    }).ToArray()
                };
            }
            // A manually saved name must be unique across presets and groups, regardless of category.
            public string SaveNameProblem
            {
                get
                {
                    if (!presetsLoaded)
                    {
                        return "Load the preset library first.";
                    }

                    string name = (presetName ?? "").Trim();
                    if (name.Length == 0)
                    {
                        return "Enter a unique preset or group name.";
                    }

                    if (name.Length > 200)
                    {
                        return "Preset or group name is too long.";
                    }

                    return !SafeConfigValue(name)
                        ? "Enter a plain KSP config name (no braces, equals signs, comments or control characters)."
                        : !string.IsNullOrWhiteSpace(presetCategory) && !SafeConfigValue(presetCategory.Trim())
                        ? "Enter a plain KSP config category."
                        : presets.Any(p => string.Equals(p.name.Trim(), name, StringComparison.OrdinalIgnoreCase))
                        ? "That name is already used by a preset or group."
                        : null;
                }
            }
            private string RequireSaveName()
            {
                string problem = SaveNameProblem;
                return problem != null ? throw new Exception(problem) : presetName.Trim();
            }
            public void SelectPreset(FuelPreset preset)
            {
                selectedPreset = preset;
                pendingDeletePreset = null;
            }
            public void RequestDeletePreset(FuelPreset preset)
            {
                if (!presetsLoaded || preset == null || preset != selectedPreset || !presets.Contains(preset))
                {
                    throw new Exception("Select a preset or group first.");
                }

                pendingDeletePreset = preset;
            }
            public void DeletePreset(FuelPreset preset)
            {
                if (!presetsLoaded || preset == null || preset != pendingDeletePreset || preset != selectedPreset || !presets.Contains(preset))
                {
                    throw new Exception("Select the preset or group and confirm deletion first.");
                }

                List<FuelPreset> entries = new List<FuelPreset>(presets);
                entries.Remove(preset);
                CommitPresets(entries);
                selectedPreset = null;
                pendingDeletePreset = null;
                editor.SetStatus((preset.group ? "Group deleted: " : "Preset deleted: ") + preset.name, false);
            }
            public void AddPresets(IEnumerable<FuelPreset> incoming, bool requireUniqueName = false)
            {
                var validated = incoming.ToArray();
                ValidatePresetDocument(new PresetDocument { version = 1, presets = validated });
                List<FuelPreset> entries = new List<FuelPreset>(presets);
                FuelPreset last = null;
                foreach (var source in validated)
                {
                    var p = CopyPreset(source);
                    if (requireUniqueName)
                    {
                        p.name = p.name.Trim();
                        if (entries.Any(x => string.Equals(x.name.Trim(), p.name, StringComparison.OrdinalIgnoreCase)))
                        {
                            throw new Exception("That name is already used by a preset or group.");
                        }
                    }
                    else
                    {
                        // Preserve the existing import collision handling for shared files.
                        string stem = p.name;
                        int n = 2;
                        while (entries.Any(x => string.Equals(x.name, p.name, StringComparison.OrdinalIgnoreCase) && string.Equals(x.category, p.category, StringComparison.OrdinalIgnoreCase)))
                        {
                            p.name = stem.Substring(0, Math.Min(stem.Length, 180)) + " (" + n++ + ")";
                        }
                    }
                    entries.Add(p);
                    last = p;
                }
                CommitPresets(entries);
                selectedPreset = last;
                presetFilter = "";
                pendingDeletePreset = null;
                editor.SetStatus("Preset library saved.", false);
            }
            public void SaveSetupPreset(bool group)
            {
                if (!editor.HasConfiguration || editor.setups.Count == 0)
                {
                    throw new Exception("Select a part and setup first.");
                }

                var items = group ? editor.setups.ToArray() : new[] { editor.setups[editor.tab] };
                AddPresets(new[] { new FuelPreset { name = RequireSaveName(),
                    category = string.IsNullOrWhiteSpace(presetCategory) ? "General" : presetCategory.Trim(), group = group, setups = items.Select(MakePresetSetup).ToArray() } }, requireUniqueName: true);
            }
            // A live tank is distinct from the editable setup (stock tanks initially have empty setups).
            public bool CanCopyCurrentTank => !editor.weldedMode && !editor.externalImport && editor.loadedGeneratedPath == null && IsCraftPart(editor.part);
            public void SaveCurrentTankPreset()
            {
                if (!CanCopyCurrentTank)
                {
                    throw new Exception("Select a live craft tank first.");
                }

                Setup setup = new Setup { Name = "Current tank" };
                foreach (var resource in editor.part.Resources)
                {
                    double capacity = resource.maxAmount;
                    double amount = resource.amount;
                    if (double.IsNaN(capacity) || double.IsInfinity(capacity) || capacity < 0 ||
                        double.IsNaN(amount) || double.IsInfinity(amount))
                    {
                        throw new Exception("Invalid current tank resource: " + resource.resourceName);
                    }

                    if (capacity == 0)
                    {
                        continue;
                    }

                    double fill = 100 * Math.Max(0, Math.Min(capacity, amount)) / capacity;
                    setup.Fuels.Add(new Fuel(resource.resourceName, Fmt(capacity), Fmt(fill)));
                }
                if (setup.Fuels.Count == 0)
                {
                    throw new Exception("The selected part has no resources with positive capacity.");
                }

                AddPresets(new[] { new FuelPreset
                {
                    name = RequireSaveName(),
                    category = string.IsNullOrWhiteSpace(presetCategory) ? "General" : presetCategory.Trim(),
                    group = false,
                    setups = new[] { MakePresetSetup(setup) }
                } }, requireUniqueName: true);
                editor.SetStatus("Current tank saved as preset: " + selectedPreset.name, false);
            }
            public void SaveRatioPreset()
            {
                if (presetRatio == null || !RatioScanner.IsReady)
                {
                    throw new Exception("Select an engine ratio first.");
                }

                Setup s = new Setup { Name = string.Join(" + ", presetRatio.Resources.Select(r => r.Name)).Replace("+", "-") };
                foreach (var r in presetRatio.Resources)
                {
                    s.Fuels.Add(new Fuel(r.Name, Fmt(r.FuelRatio), "100"));
                }
                // Use a valid setup name even when a scanner label contains unusual characters.
                if (!SafeSetupName(s.Name) || s.Name.Length > 200)
                {
                    s.Name = "Engine mixture";
                }

                AddPresets(new[] { new FuelPreset { name = RequireSaveName(),
                    category = string.IsNullOrWhiteSpace(presetCategory) ? "Engine ratios" : presetCategory.Trim(), setups = new[] { MakePresetSetup(s) } } }, requireUniqueName: true);
            }
            public void ApplySelectedPreset(bool add)
            {
                if (!editor.HasConfiguration || selectedPreset == null || editor.setups.Count == 0)
                {
                    throw new Exception("Select a part and preset first.");
                }

                if (!add)
                {
                    if (selectedPreset.group)
                    {
                        throw new Exception("Use Add group as setups for a preset group.");
                    }

                    var target = editor.setups[editor.tab];
                    var resources = editor.Volume.ScalePreset(selectedPreset.setups[0], target);
                    if (editor.RestrictedEdit && !target.Fuels.Select(f => f.Name).SequenceEqual(resources.Select(f => f.Name)))
                    {
                        throw new Exception("Restricted editing requires identical resource names and order.");
                    }

                    target.Fuels = resources; // Preserve all destination metadata.
                }
                else
                {
                    if (editor.RestrictedEdit)
                    {
                        throw new Exception("Cannot add setups to a restricted import.");
                    }

                    List<Setup> additions = new List<Setup>();
                    HashSet<string> names = new HashSet<string>(editor.setups.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
                    foreach (var source in selectedPreset.setups)
                    {
                        Setup target = new Setup { Name = source.name };
                        int n = 2;
                        while (!names.Add(target.Name))
                        {
                            target.Name = source.name + " " + n++;
                        }

                        target.Fuels = editor.Volume.ScalePreset(source, target);
                        additions.Add(target);
                    }
                    editor.tab = editor.setups.Count;
                    editor.setups.AddRange(additions); // Commit the entire group only after validation.
                }
                editor.SetStatus("Preset applied at destination tank capacity.", false);
            }
            public void ExportPresets(bool all)
            {
                if (!all && selectedPreset == null)
                {
                    throw new Exception("Select a preset first.");
                }

                string text = EncodePresets(all ? presets.ToArray() : new[] { selectedPreset });
                string path = PresetSharePath();
                string expected = File.Exists(path) ? ReadPresetFile(path) : null;
                Action write = () => { WritePresetFile(path, expected, text); editor.SetStatus("Exported presets: " + path, false); };
                if (expected != null)
                {
                    editor.RequestOverwrite(path, write);
                }
                else
                {
                    write();
                }
            }
            public void QueuePreset(Action action)
            {
                pendingPresetAction = action;
            }
            public void CancelPending()
            {
                pendingPresetAction = null;
                pendingDeletePreset = null;
            }
            public void ProcessPending()
            {
                if (pendingPresetAction == null)
                {
                    return;
                }

                var action = pendingPresetAction;
                pendingPresetAction = null;
                RunPresetAction(action);
            }
            public void RunPresetAction(Action action)
            {
                try
                {
                    action();
                }
                catch (Exception e) { editor.SetStatus("Preset: " + e.Message, true); }
            }
        }
    }
}
