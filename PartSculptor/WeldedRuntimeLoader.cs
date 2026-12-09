using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using KSP.UI.Screens;
using UnityEngine;

namespace PartSculptor
{
    // This is intentionally opt-in: stock single-part compilation is not a supported
    // hot-reload API, and ModuleManager's complete patch pass is not run here.
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    internal sealed class WeldedRuntimeLoader : MonoBehaviour
    {
        internal sealed class Operation
        {
            internal bool Busy = true, Success, ReportBug;
            internal string Message = "Preparing the exported part...";
        }
        static WeldedRuntimeLoader instance;
        static readonly HashSet<string> attempted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        const string LockName = "PartSculptorWeldRuntimeLoad";
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        EditorLogic lockedEditor;
        Operation current;
        bool compilerStarted;
        bool assetLookupsStarted;
        GameDatabase database;
        GameObject loadedModel;
        UrlDir.UrlFile registeredModelFile;
        UrlDir registeredDirectory;
        bool removeDirectoryOnFailure;
        readonly List<GameDatabase.TextureInfo> registeredTextures = new List<GameDatabase.TextureInfo>();
        readonly List<UrlDir.UrlFile> addedFiles = new List<UrlDir.UrlFile>();

        void Awake() { instance = this; }
        void OnDestroy()
        {
            if (instance == this) instance = null;
            if (current != null && current.Busy)
            {
                StopAllCoroutines();
                if (current.Busy) Finish(new InvalidOperationException("Editor closed during experimental loading."));
            }
            ReleaseLock();
        }
        internal static bool Busy { get { return instance != null && instance.current != null && instance.current.Busy; } }
        internal static Operation InsertWeldedPart(string name, string destination)
        {
            if (instance == null || !HighLogic.LoadedSceneIsEditor || EditorLogic.fetch == null)
                throw new InvalidOperationException("The editor is not ready.");
            if (Busy) throw new InvalidOperationException("Another welded part is being loaded.");
            if (EditorLogic.SelectedPart != null) throw new InvalidOperationException("Finish placing the held part first.");
            string error = MorphedPartExporter.NameError(name);
            if (error != null) throw new ArgumentException(error);
            string normalized = Normalize(name);
            if (attempted.Contains(normalized) || FindPart(name) != null)
                throw new InvalidOperationException("This part has already been loaded or attempted. Restart KSP before retrying.");
            attempted.Add(normalized);
            var op = new Operation();
            instance.current = op;
            instance.StartCoroutine(instance.Run(name, destination));
            return op;
        }
        static string Normalize(string name) { return (name ?? "").Replace('_', '.'); }
        static AvailablePart FindPart(string name)
        {
            return PartLoader.LoadedPartsList.FirstOrDefault(p => p != null &&
                string.Equals(Normalize(p.name), Normalize(name), StringComparison.OrdinalIgnoreCase));
        }
        // Flatten nested enumerators so a loader/compiler exception cannot silently
        // strand the editor lock or report a false successful insertion.
        IEnumerator Run(string name, string destination)
        {
            yield return null; // leave the IMGUI event before locking or compiling
            Exception failure = null;
            var stack = new Stack<IEnumerator>();
            stack.Push(Register(name, destination));
            try
            {
                while (stack.Count != 0)
                {
                    object result = null;
                    bool more = false;
                    try
                    {
                        if (!HighLogic.LoadedSceneIsEditor || EditorLogic.fetch == null)
                            throw new InvalidOperationException("Editor is no longer available.");
                        more = stack.Peek().MoveNext();
                        if (more) result = stack.Peek().Current;
                    }
                    catch (Exception ex) { failure = ex; }
                    if (failure != null) break;
                    if (!more)
                    {
                        var completed = stack.Pop() as IDisposable;
                        try { if (completed != null) completed.Dispose(); }
                        catch (Exception ex) { failure = ex; break; }
                    }
                    else if (result is IEnumerator) stack.Push((IEnumerator)result);
                    else yield return result;
                }
            }
            finally
            {
                while (stack.Count != 0)
                {
                    try { (stack.Pop() as IDisposable)?.Dispose(); }
                    catch (Exception ex) { if (failure == null) failure = ex; }
                }
                if (current != null && current.Busy)
                    Finish(failure ?? (compilerStarted && current.Success ? null : new InvalidOperationException("Loading did not finish.")));
            }
        }
        void ReleaseLock()
        {
            if (lockedEditor != null) lockedEditor.Unlock(LockName);
            lockedEditor = null;
        }
        void Finish(Exception failure)
        {
            try
            {
                if (failure != null)
                {
                    current.Success = false;
                    current.ReportBug = true;
                    current.Message = "Live loading failed: " + failure.GetBaseException().Message +
                        "\nThe export is saved. Restart KSP to load it.";
                    ScaleDebug.RestoreWarning("[weld-live] " + failure);
                    // Before compilation we own only the model/texture records we added.
                    // Once stock compilation starts, its caches may reference these assets;
                    // do not destroy them underneath KSP. Require a restart on failure.
                    if (!compilerStarted && database != null)
                    {
                        // GetTexture*/GetModel* may populate modded URL caches. Once
                        // published assets have been looked up, keep them alive until
                        // restart instead of leaving cached references to destroyed assets.
                        if (assetLookupsStarted)
                        {
                            ScaleDebug.RestoreWarning("[weld-live] Keeping published assets until restart after a loading failure.");
                        }
                        else
                        {
                            if (loadedModel != null) database.databaseModel.Remove(loadedModel);
                            if (registeredModelFile != null) database.databaseModelFiles.Remove(registeredModelFile);
                            if (loadedModel != null) Destroy(loadedModel);
                            foreach (var texture in registeredTextures)
                            {
                                database.databaseTexture.Remove(texture);
                                if (texture.texture != null) Destroy(texture.texture);
                            }
                            if (registeredDirectory != null)
                            {
                                foreach (var file in addedFiles) registeredDirectory.files.Remove(file);
                                if (removeDirectoryOnFailure && registeredDirectory.parent != null)
                                    registeredDirectory.parent.children.Remove(registeredDirectory);
                            }
                        }
                    }

                }
            }
            finally
            {
                ReleaseLock();
                current.Busy = false;
                compilerStarted = false;
                assetLookupsStarted = false;
                loadedModel = null; registeredModelFile = null; registeredDirectory = null;
                removeDirectoryOnFailure = false; database = null;
                registeredTextures.Clear(); addedFiles.Clear();
            }
        }
        static bool Installed(string id)
        {
            // These are the supported simple NEEDS IDs emitted by our exporters.
            // Unknown ModuleManager aliases and complex patch syntax require a restart.
            if (!new[] { "VABOrganizer", "CryoTanks", "B9PartSwitch", "Firespitter", "InterstellarFuelSwitch" }
                .Contains(id, StringComparer.OrdinalIgnoreCase))
                throw new NotSupportedException("Unsupported live-load NEEDS identifier: " + id);
            if (AssemblyLoader.loadedAssemblies.Any(a => a.assembly != null &&
                string.Equals(a.assembly.GetName().Name, id, StringComparison.OrdinalIgnoreCase))) return true;
            string gameData = Path.Combine(KSPUtil.ApplicationRootPath, "GameData");
            return Directory.GetDirectories(gameData).Any(p =>
                string.Equals(Path.GetFileName(p).Replace(" ", ""), id, StringComparison.OrdinalIgnoreCase));
        }
        static void ResolveConditions(ConfigNode parent)
        {
            foreach (ConfigNode node in parent.nodes.Cast<ConfigNode>().ToArray())
            {
                if (node.name.IndexOf(':') >= 0)
                {
                    Match match = Regex.Match(node.name, @"^([A-Za-z0-9_]+):NEEDS\[([A-Za-z0-9_!,|]+)\]$");
                    if (!match.Success) throw new NotSupportedException("Unsupported live-load config node: " + node.name);
                    bool keep = true;
                    foreach (string clause in match.Groups[2].Value.Split(','))
                    {
                        bool any = false;
                        foreach (string term in clause.Split('|'))
                        {
                            bool not = term.StartsWith("!", StringComparison.Ordinal);
                            any |= Installed(not ? term.Substring(1) : term) != not;
                        }
                        keep &= any;
                    }
                    if (!keep) { parent.RemoveNode(node); continue; }
                    node.name = match.Groups[1].Value; // preserve module ordering
                }
                else if (node.name.Length == 0 || "@%!-+$".IndexOf(node.name[0]) >= 0)
                    throw new NotSupportedException("ModuleManager patch syntax requires a restart: " + node.name);
                ResolveConditions(node);
            }
            foreach (ConfigNode.Value value in parent.values)
                if (value.name.Length == 0 || "@%!-+$".IndexOf(value.name[0]) >= 0 || value.name.Contains(":NEEDS["))
                    throw new NotSupportedException("ModuleManager value patch requires a restart: " + value.name);
        }
        static bool ModuleNode(ConfigNode node) { return node.name == "MODULE" || node.name.StartsWith("MODULE:", StringComparison.Ordinal); }
        static void PrepareConfig(ConfigNode config, string destination)
        {
            var before = config.nodes.Cast<ConfigNode>().Where(ModuleNode).ToArray();
            ResolveConditions(config);
            var after = config.GetNodes("MODULE");
            // Conditional modules may be omitted. Preserve actual engine-provider targets.
            if (before.Length != after.Length)
                foreach (ConfigNode module in after)
                {
                    string raw = module.GetValue("thrustProviderModuleIndex");
                    if (raw == null && module.GetValue("name") != "ModuleSurfaceFX") continue;
                    int index;
                    if (!int.TryParse(raw ?? "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out index) ||
                        index < 0 || index >= before.Length || Array.IndexOf(after, before[index]) < 0)
                        throw new InvalidOperationException("Cannot resolve a conditional thrust provider for live loading.");
                    module.SetValue("thrustProviderModuleIndex", Array.IndexOf(after, before[index]).ToString(CultureInfo.InvariantCulture), true);
                }
            foreach (string field in new[] { "title", "description" })
                config.SetValue(field, MorphedPartExporter.ResolveExportLocalization(destination, config.GetValue(field)), true);
        }
        // Invoke the same stock disk loaders used at startup, not a second MU reader.
        static object CreateLoader(string typeName)
        {
            Type type = typeof(GameDatabase).Assembly.GetType(typeName, false);
            if (type == null) throw new NotSupportedException("Stock asset loader is unavailable: " + typeName);
            return Activator.CreateInstance(type, true);
        }
        static IEnumerator LoadAsset(object loader, UrlDir.UrlFile file, string path)
        {
            MethodInfo method = loader.GetType().GetMethod("Load", Members, null,
                new[] { typeof(UrlDir.UrlFile), typeof(FileInfo) }, null);
            if (method == null) throw new NotSupportedException("Unexpected stock asset-loader signature.");
            var work = method.Invoke(loader, new object[] { file, new FileInfo(path) }) as IEnumerator;
            if (work == null) throw new InvalidOperationException("Stock loader returned no coroutine: " + path);
            return work;
        }
        static object LoadedAsset(object loader)
        {
            for (Type type = loader.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField("obj", Members | BindingFlags.DeclaredOnly);
                if (field != null) return field.GetValue(loader);
                var property = type.GetProperty("obj", Members | BindingFlags.DeclaredOnly);
                if (property != null) return property.GetValue(loader, null);
            }
            throw new NotSupportedException("Stock loader result field was not found.");
        }
        static string TextureLoaderType(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".dds": return "DatabaseLoaderTexture_DDS";
                case ".png": return "DatabaseLoaderTexture_PNG";
                case ".mbm": return "DatabaseLoaderTexture_MBM";
                case ".tga": return "DatabaseLoaderTexture_TGA";
                case ".jpg": case ".jpeg": return "DatabaseLoaderTexture_JPEG";
                default: throw new NotSupportedException("Unsupported exported texture: " + path);
            }
        }
        UrlDir.UrlFile RegisterFile(string url, string path)
        {
            var file = GeneratedEditorPart.FindOrCreateFile(registeredDirectory, url, path);
            if (file.url != url) throw new InvalidOperationException("Unexpected database file URL: " + file.url);
            if (!registeredDirectory.files.Contains(file))
            { registeredDirectory.files.Add(file); addedFiles.Add(file); }
            return file;
        }
        // Complete texture registration as its own phase before constructing the MU loader.
        // The exporter writes texture_###[_NRM].ext into the same directory as model.mu.
        // KSP resolves those names without the extension, relative to the model URL.
        IEnumerator RegisterTextures(string url, string destination)
        {
            string[] paths = Directory.GetFiles(destination, "texture_*");
            Array.Sort(paths, StringComparer.OrdinalIgnoreCase);
            var files = new Dictionary<string, UrlDir.UrlFile>(StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Preflight the whole batch so a duplicate name or unsupported format cannot
            // be discovered only after the model has loaded or a texture was published.
            foreach (string path in paths)
            {
                string textureUrl = url + "/" + Path.GetFileNameWithoutExtension(path);
                TextureLoaderType(path);
                if (!names.Add(textureUrl) || database.ExistsTexture(textureUrl) ||
                    database.GetTextureInfo(textureUrl) != null)
                    throw new InvalidOperationException("Duplicate texture URL: " + textureUrl);
            }
            foreach (string path in paths)
            {
                string textureUrl = url + "/" + Path.GetFileNameWithoutExtension(path);
                files.Add(path, RegisterFile(textureUrl, path));
            }
            foreach (string path in paths)
            {
                var file = files[path];
                string textureUrl = file.url;
                current.Message = "Loading texture " + Path.GetFileName(path) + "...";
                object assetLoader = CreateLoader(TextureLoaderType(path));
                yield return LoadAsset(assetLoader, file, path);
                var texture = LoadedAsset(assetLoader) as GameDatabase.TextureInfo;
                if (texture == null || texture.texture == null)
                    throw new InvalidOperationException("Stock texture loader did not return TextureInfo: " + path);
                // Use the extensionless GameData-relative URL, not the original source
                // asset name or absolute disk filename. Keep the stock loader's flags.
                texture.file = file;
                texture.name = textureUrl;
                texture.texture.name = textureUrl;
                registeredTextures.Add(texture);
                if (!database.databaseTexture.Contains(texture)) database.databaseTexture.Add(texture);
                DontDestroyOnLoad(texture.texture);
            }
            // Only now resolve every entry using the same API used by models. ExistsTexture
            // alone does not guarantee that a normal map or model-relative lookup works.
            current.Message = "Verifying exported textures in GameDatabase...";
            foreach (var texture in registeredTextures)
            {
                string textureUrl = texture.name;
                string stem = textureUrl.Substring(url.Length + 1);
                bool normal = stem.EndsWith("_NRM", StringComparison.OrdinalIgnoreCase);
                assetLookupsStarted = true;
                var direct = database.GetTextureInfo(textureUrl);
                var relative = database.GetTextureInfoIn(url + "/model", stem);
                Texture2D resolved = database.GetTexture(textureUrl, normal);
                Texture2D modelRelative = database.GetTextureIn(url + "/model", stem, normal);
                if (!database.ExistsTexture(textureUrl) || direct != texture || relative != texture ||
                    resolved == null || modelRelative != resolved)
                    throw new InvalidOperationException("Texture not resolvable by GameDatabase before MU load: " + textureUrl);
                if (resolved != texture.texture) DontDestroyOnLoad(resolved);
                ScaleDebug.RestoreWarning("[weld-live] texture ready: " + textureUrl +
                    "; normal=" + normal + "; size=" + resolved.width + "x" + resolved.height);
            }
            ScaleDebug.RestoreWarning("[weld-live] all " + registeredTextures.Count + " exported textures ready; loading MU next");
        }
        IEnumerator Register(string name, string destination)
        {
            var loader = PartLoader.Instance;
            database = GameDatabase.Instance;
            if (loader == null || database == null || !loader.IsReady() || !database.IsReady())
                throw new InvalidOperationException("KSP's database or part loader is not ready.");
            if (EditorLogic.SelectedPart != null) throw new InvalidOperationException("Finish placing the held part first.");
            lockedEditor = EditorLogic.fetch;
            lockedEditor.Lock(true, true, true, LockName);
            MethodInfo compile = typeof(PartLoader).GetMethod("CompileParts", Members, null,
                new[] { typeof(UrlDir.UrlConfig[]) }, null);
            if (compile == null || !typeof(IEnumerator).IsAssignableFrom(compile.ReturnType))
                throw new NotSupportedException("This KSP version does not expose the expected one-part compiler.");
            string url = MorphedPartExporter.ExportDirectory + "/" + name;
            string expected = Path.GetFullPath(Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"), url));
            if (!string.Equals(expected, Path.GetFullPath(destination), Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidOperationException("Export path does not match the welded part name.");
            if (FindPart(name) != null || database.ExistsModel(url + "/model"))
                throw new InvalidOperationException("The welded part or its model is already registered.");
            string cfgPath = Path.Combine(destination, "part.cfg"), muPath = Path.Combine(destination, "model.mu");
            if (!File.Exists(cfgPath) || !File.Exists(muPath)) throw new FileNotFoundException("The completed export is missing part.cfg or model.mu.");
            var root = ConfigNode.Load(cfgPath);
            var config = root == null ? null : (root.name == "PART" ? root : root.GetNode("PART"));
            if (config == null || config.GetValue("name") != name ||
                !config.GetNodes("MODULE").Any(n => n.GetValue("name") == "Welded") ||
                config.GetNodes("MODEL").Length != 1 || config.GetNode("MODEL").GetValue("model") != url + "/model")
                throw new InvalidOperationException("Exported config is not the expected welded part.");
            PrepareConfig(config, destination); // preflight before touching GameDatabase
            removeDirectoryOnFailure = !database.root.AllDirectories.Any(d => d != null && d.url == url);
            registeredDirectory = GeneratedEditorPart.ResolveGeneratedDirectory(database.root, url, destination);
            yield return RegisterTextures(url, destination);
            current.Message = "Loading the exported model...";
            var modelFile = RegisterFile(url + "/model", muPath);
            object modelLoader = CreateLoader("DatabaseLoaderModel_MU");
            yield return LoadAsset(modelLoader, modelFile, muPath);
            loadedModel = LoadedAsset(modelLoader) as GameObject;
            if (loadedModel == null) throw new InvalidOperationException("Stock MU loader did not produce a model.");
            loadedModel.name = url + "/model";
            loadedModel.SetActive(false);
            // Stock loaders may parent the prefab to the persistent GameDatabase.
            if (loadedModel.transform.parent == null) DontDestroyOnLoad(loadedModel);
            registeredModelFile = modelFile;
            if (!database.databaseModel.Contains(loadedModel))
            {
                if (database.databaseModelFiles.Contains(modelFile))
                    throw new InvalidOperationException("Model file was registered without its prefab.");
                database.databaseModel.Add(loadedModel);
                database.databaseModelFiles.Add(modelFile);
            }
            int modelIndex = database.databaseModel.IndexOf(loadedModel);
            if (modelIndex >= database.databaseModelFiles.Count || database.databaseModelFiles[modelIndex] != modelFile)
                throw new InvalidOperationException("Model registry and file registry disagree.");
            assetLookupsStarted = true;
            if (database.GetModelPrefab(url + "/model") != loadedModel)
                throw new InvalidOperationException("GameDatabase did not recognize the new MU prefab.");
            var configFile = RegisterFile(url + "/part", cfgPath);
            if (configFile.configs.Count == 0) configFile.AddConfig(config);
            if (configFile.configs.Count != 1 || configFile.configs[0].config == null ||
                configFile.configs[0].config.name != "PART" || configFile.configs[0].config.GetValue("name") != name)
                throw new InvalidOperationException("Unexpected welded PART config in the database.");
            var source = configFile.configs[0];
            if (!ReferenceEquals(source.config, config)) PrepareConfig(source.config, destination);
            current.Message = "Compiling the welded part (experimental)...";
            var work = compile.Invoke(loader, new object[] { new[] { source } }) as IEnumerator;
            if (work == null) throw new InvalidOperationException("Part compiler returned no coroutine.");
            compilerStarted = true;
            yield return work;
            AvailablePart info = FindPart(name);
            if (info == null || info.partPrefab == null || info.partPrefab.FindModuleImplementing<Welded>() == null)
                throw new InvalidOperationException("The compiler did not register a usable welded part.");
            var marker = info.partPrefab.FindModuleImplementing<Welded>();
            info.title = MorphedPartExporter.DecodeWeldTitle(info.title, marker.encodedPartTitle);
            info.description = MorphedPartExporter.RestoreWeldDescription(info.description);
            // A catalog refresh failure must not misreport the completed compilation.
            string catalogNote = "Select it normally from the editor, either in the Welder category or by typing \"weld\" in the search.";
            try { if (EditorPartList.Instance != null) EditorPartList.Instance.Refresh(); }
            catch (Exception ex)
            {
                current.ReportBug = true;
                catalogNote = "Catalog refresh failed; change categories or reopen the editor. If necessary, restart KSP.";
                ScaleDebug.RestoreWarning("[weld-live] editor catalog refresh: " + ex);
            }
            current.Message = "Registered " + info.title + ". " + catalogNote + " ModuleManager patches require a restart.";
            current.Success = true;
            ScaleDebug.RestoreWarning("[weld-live] registered " + info.name + " (experimental; no ModuleManager pass)");
        }
    }
}
