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
            internal bool Busy = true, Success, ReportBug, SubassemblyOnly;
            internal string Message = "Preparing the exported part...";
        }
        private static WeldedRuntimeLoader instance;
        private static readonly HashSet<string> attempted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // The editor addon is destroyed on launch/revert; remember only successfully
        // compiled records for the lifetime of the current database and part loader.
        private sealed class SessionPart
        {
            internal AvailablePart Info;
            internal GameDatabase Database;
            internal PartLoader Loader;
            internal int InitialAmount;
            internal UrlDir.UrlConfig Source;
        }
        private static readonly Dictionary<string, SessionPart> sessionParts =
            new Dictionary<string, SessionPart>(StringComparer.OrdinalIgnoreCase);
        private static GameObject persistentPrefabs;
        private const string LockName = "PartSculptorWeldRuntimeLoad";
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private EditorLogic lockedEditor;
        private Operation current;
        private bool compilerStarted;
        private float nextCatalogCheck;
        private string lastCatalogState;
        private bool assetLookupsStarted;
        private GameDatabase database;
        private GameObject loadedModel;
        private UrlDir.UrlFile registeredModelFile;
        private UrlDir registeredDirectory;
        private bool removeDirectoryOnFailure;
        private readonly List<GameDatabase.TextureInfo> registeredTextures = new List<GameDatabase.TextureInfo>();
        private readonly List<UrlDir.UrlFile> addedFiles = new List<UrlDir.UrlFile>();

        private void Awake()
        {
            instance = this;
            // Restore missing records as early as possible, before editor catalog setup.
            RestoreSessionParts("editor Awake", false);
        }
        private IEnumerator Start()
        {
            if (sessionParts.Count == 0)
            {
                yield break;
            }
            // Revert constructs a fresh catalog. Wait for the new categorizer to
            // finish populating it instead of refreshing the previous editor's list.
            float deadline = Time.realtimeSinceStartup + 30f;
            while (HighLogic.LoadedSceneIsEditor && Time.realtimeSinceStartup < deadline &&
                (!DatabaseReady() || EditorLogic.fetch == null || EditorPartList.Instance == null || !PartCategorizer.Ready))
            {
                yield return null;
            }

            if (!HighLogic.LoadedSceneIsEditor)
            {
                yield break;
            }

            if (!DatabaseReady() || EditorLogic.fetch == null || EditorPartList.Instance == null || !PartCategorizer.Ready)
            {
                ScaleDebug.RestoreWarning("[weld-live] editor catalog not ready after scene change; restart KSP if parts are missing.");
                yield break;
            }
            yield return null;
            if (!HighLogic.LoadedSceneIsEditor || EditorPartList.Instance == null)
            {
                yield break;
            }

            RestoreSessionParts("editor ready", true);
            // Other editor add-ons can rebuild their filters after toolbar readiness.
            yield return new WaitForSecondsRealtime(1f);
            if (!HighLogic.LoadedSceneIsEditor || EditorLogic.fetch == null ||
                EditorPartList.Instance == null || !PartCategorizer.Ready)
            {
                yield break;
            }

            RestoreSessionParts("editor settled", true);
        }
        private static bool DatabaseReady()
        {
            return PartLoader.Instance != null && GameDatabase.Instance != null &&
                PartLoader.Instance.IsReady() && GameDatabase.Instance.IsReady();
        }
        private static void PreservePrefab(GameObject prefab)
        {
            if (prefab == null)
            {
                throw new InvalidOperationException("Compiled prefab is missing.");
            }
            // Do not move already-persistent stock objects, and never mark an
            // entire editor scene root as persistent just because it owns a prefab.
            if (prefab.scene.name == "DontDestroyOnLoad")
            {
                return;
            }

            if (persistentPrefabs == null)
            {
                persistentPrefabs = new GameObject("PartSculptor Welded Prefabs");
                persistentPrefabs.SetActive(false);
                DontDestroyOnLoad(persistentPrefabs);
            }
            // Inactive parent preserves activeSelf and keeps the prefab dormant.
            // Keep its local transform, as stock cloning expects prefab geometry.
            prefab.transform.SetParent(persistentPrefabs.transform, false);
            ScaleDebug.RestoreWarning("[weld-live] preserved prefab: " + prefab.name +
                "; scene=" + prefab.scene.name);
        }
        private static void RememberSessionPart(AvailablePart info, GameDatabase db, PartLoader loader)
        {
            PreservePrefab(info.partPrefab.gameObject);
            if (info.iconPrefab != null || !IsSubassemblyOnly(info))
            {
                PreservePrefab(info.iconPrefab);
            }

            EnsureRuntimeSearchTags(info);
            sessionParts[Normalize(info.name)] = new SessionPart { Info = info, Database = db, Loader = loader, InitialAmount = info.amountAvailable };
            ScaleDebug.RestoreWarning("[weld-live] retained session part " + info.name + "; amountAvailable=" + info.amountAvailable);
        }
        // The config already contains these tags, but keep the live record searchable
        // if a catalog rebuild regenerates the tags from the source part metadata.
        private static void EnsureRuntimeSearchTags(AvailablePart info)
        {
            string tags = info.tags ?? "";
            HashSet<string> words = new HashSet<string>(Regex.Split(tags.Trim(), @"\s+"), StringComparer.OrdinalIgnoreCase);
            foreach (string tag in new[] { "weld", "welded" })
            {
                if (words.Add(tag))
                {
                    tags += (tags.Length == 0 ? "" : " ") + tag;
                }
            }

            if (tags != info.tags)
            {
                info.tags = tags;
                ScaleDebug.RestoreWarning("[weld-live] restored live search tags for " + info.name);
            }
        }
        private static void RestoreSessionParts(string phase, bool refresh)
        {
            if (sessionParts.Count == 0 || !DatabaseReady())
            {
                return;
            }

            bool available = false;
            foreach (var pair in sessionParts.ToArray())
            {
                var saved = pair.Value;
                try
                {
                    if (saved.Database != GameDatabase.Instance || saved.Loader != PartLoader.Instance)
                    {
                        // A full database reload supersedes all old runtime assets.
                        sessionParts.Remove(pair.Key);
                        continue;
                    }
                    var info = FindPart(pair.Key);
                    if (info == null)
                    {
                        if (saved.Info.partPrefab == null || (saved.Info.iconPrefab == null && !IsSubassemblyOnly(saved.Info)) ||
                            saved.Info.partPrefab.FindModuleImplementing<Welded>() == null)
                        {
                            ScaleDebug.RestoreWarning("[weld-live] " + phase + ": lost prefab for " + pair.Key + "; restart KSP.");
                            continue;
                        }
                        // Reuse the original AvailablePart, not a second compilation.
                        PartLoader.LoadedPartsList.Add(saved.Info);
                        info = saved.Info;
                        ScaleDebug.RestoreWarning("[weld-live] " + phase + ": restored registration for " + info.name);
                    }
                    if (info.partPrefab == null || (info.iconPrefab == null && !IsSubassemblyOnly(info)) ||
                        info.partPrefab.FindModuleImplementing<Welded>() == null)
                    {
                        ScaleDebug.RestoreWarning("[weld-live] " + phase + ": invalid registered part " + pair.Key + "; restart KSP.");
                        continue;
                    }
                    // Do not override a valid newer entry with our cached object.
                    // Stock normal sandbox has unlimited part availability. Restore
                    // only a previously unlimited record if the rebuilt catalog reset it
                    // to zero. Do not change limited stock, mission or career/R&D rules.
                    if (refresh && ReferenceEquals(info, saved.Info) && HighLogic.CurrentGame != null &&
                        HighLogic.CurrentGame.Mode == Game.Modes.SANDBOX &&
                        saved.InitialAmount == int.MaxValue && info.amountAvailable == 0)
                    {
                        info.amountAvailable = saved.InitialAmount;
                        ScaleDebug.RestoreWarning("[weld-live] restored unlimited sandbox stock for " + info.name);
                    }
                    EnsureRuntimeSearchTags(info);
                    if (refresh)
                    {
                        SyncJanitorsCloset(info, saved.Source);
                    }

                    available = true;
                    var lookup = PartLoader.getPartInfoByName(info.name);
                    ScaleDebug.RestoreWarning("[weld-live] " + phase + ": " + info.name +
                        "; prefabScene=" + info.partPrefab.gameObject.scene.name +
                        "; iconScene=" + (info.iconPrefab == null ? "none" : info.iconPrefab.scene.name) + "; nameLookup=" + (lookup == info) +
                        "; amountAvailable=" + info.amountAvailable + "; category=" + info.category);
                    if (refresh && HighLogic.CurrentGame != null && HighLogic.CurrentGame.Mode != Game.Modes.SANDBOX)
                    {
                        ScaleDebug.RestoreWarning("[weld-live] " + info.name + "; techAvailable=" +
                            ResearchAndDevelopment.PartTechAvailable(info) + "; purchased=" + ResearchAndDevelopment.PartModelPurchased(info));
                    }
                }
                catch (Exception ex) { ScaleDebug.RestoreWarning("[weld-live] " + phase + ": " + pair.Key + ": " + ex); }
            }
            if (refresh && available && EditorPartList.Instance != null)
            {
                try
                {
                    KBFilter.EnsureWelderCategory();
                    EditorPartList.Instance.Refresh();
                    ScaleDebug.RestoreWarning("[weld-live] editor catalog refreshed after scene change");
                }
                catch (Exception ex) { ScaleDebug.RestoreWarning("[weld-live] editor catalog refresh after scene change: " + ex); }
            }
        }
        // Observe the catalog after refresh and when a user changes the category/search.
        // Probe filters using disposable lists: never remove or bypass an installed filter.
        private void Update()
        {
            if (sessionParts.Count == 0 || Busy || !HighLogic.LoadedSceneIsEditor ||
                !PartCategorizer.Ready || Time.realtimeSinceStartup < nextCatalogCheck)
            {
                return;
            }

            nextCatalogCheck = Time.realtimeSinceStartup + 1f;
            var list = EditorPartList.Instance;
            if (list == null || list.partGrid == null)
            {
                return;
            }

            try
            {
                var icons = list.partGrid.GetComponentsInChildren<EditorPartIcon>(true);
                HashSet<AvailablePart> active = new HashSet<AvailablePart>(icons.Where(i => i != null && i.gameObject.activeInHierarchy && i.AvailPart != null)
                    .Select(i => i.AvailPart));
                var infos = sessionParts.Values.Select(v => FindPart(v.Info.name)).Where(p => p != null && !IsSubassemblyOnly(p)).ToArray();
                string state = FilterKey(list.ExcludeFilters) + "|" + FilterKey(list.CategorizerFilters) + "|" +
                    FilterKey(list.GreyoutFilters) + "|" + active.Count + "|" +
                    string.Join(";", infos.Select(p => p.name + ":" + active.Contains(p) + ":" + p.amountAvailable));
                if (state == lastCatalogState)
                {
                    return;
                }

                lastCatalogState = state;
                foreach (var info in infos)
                {
                    var icon = icons.FirstOrDefault(i => i != null && i.AvailPart == info && i.gameObject.activeInHierarchy);
                    ScaleDebug.RestoreWarning("[weld-live] catalog visibility: " + info.name +
                        "; activeIcon=" + (icon != null) + "; hasIcon=" + (icon != null && icon.HasIconOrThumbnail) +
                        "; grey=" + (icon != null && icon.isGrey) + "; stock=" + info.amountAvailable +
                        "; techHidden=" + info.TechHidden + "; category=" + info.category + "; tags=" + info.tags +
                        "; activeCategory=" + FilterKey(list.CategorizerFilters) +
                        "; prefabPartInfoMatches=" + (info.partPrefab != null && info.partPrefab.partInfo == info));
                    LogRejectingFilters("exclude", list.ExcludeFilters, info);
                    LogRejectingFilters("category", list.CategorizerFilters, info);
                    LogRejectingFilters("greyout", list.GreyoutFilters, info);
                    // A search predicate may be installed but inactive. Report it
                    // separately rather than claiming it is an active exclusion.
                    if (list.SearchFilterParts != null)
                    {
                        EditorPartListFilterList<AvailablePart> search = new EditorPartListFilterList<AvailablePart>();
                        search.AddFilter(list.SearchFilterParts);
                        LogRejectingFilters("search (if active)", search, info);
                    }
                }
            }
            catch (Exception ex) { ScaleDebug.RestoreWarning("[weld-live] catalog diagnostic failed: " + ex); }
        }
        private static string FilterKey(EditorPartListFilterList<AvailablePart> filters)
        {
            return filters == null ? "none" : filters.GetFilterKey();
        }
        private static void LogRejectingFilters(string kind, EditorPartListFilterList<AvailablePart> filters, AvailablePart info)
        {
            if (filters == null)
            {
                return;
            }

            for (int i = 0; i < filters.Count; i++)
            {
                try
                {
                    EditorPartListFilterList<AvailablePart> probe = new EditorPartListFilterList<AvailablePart>();
                    probe.AddFilter(filters[i]);
                    List<AvailablePart> candidate = new List<AvailablePart> { info };
                    probe.FilterList(candidate);
                    if (!candidate.Contains(info))
                    {
                        ScaleDebug.RestoreWarning("[weld-live] catalog filter rejected: " + info.name +
                            "; kind=" + kind + "; filter=" + probe.GetFilterKey());
                    }
                }
                catch (Exception ex) { ScaleDebug.RestoreWarning("[weld-live] catalog filter probe failed: " + kind + "; " + ex); }
            }
        }
        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }

            if (current != null && current.Busy)
            {
                StopAllCoroutines();
                if (current.Busy)
                {
                    Finish(new InvalidOperationException("Editor closed during experimental loading."));
                }
            }
            ReleaseLock();
        }
        internal static bool Busy => instance != null && instance.current != null && instance.current.Busy;
        internal static Operation InsertWeldedPart(string name, string destination)
        {
            if (instance == null || !HighLogic.LoadedSceneIsEditor || EditorLogic.fetch == null)
            {
                throw new InvalidOperationException("The editor is not ready.");
            }

            if (Busy)
            {
                throw new InvalidOperationException("Another welded part is being loaded.");
            }

            if (EditorLogic.SelectedPart != null)
            {
                throw new InvalidOperationException("Finish placing the held part first.");
            }

            string error = PartExportPaths.NameError(name);
            if (error != null)
            {
                throw new ArgumentException(error);
            }

            string normalized = Normalize(name);
            if (attempted.Contains(normalized) || FindPart(name) != null)
            {
                throw new InvalidOperationException("This part has already been loaded or attempted. Restart KSP before retrying.");
            }

            attempted.Add(normalized);
            Operation op = new Operation();
            instance.current = op;
            instance.StartCoroutine(instance.Run(name, destination));
            return op;
        }
        // Subassembly-only parts remain registered for stock craft loading. Only their
        // catalog presentation changes; never mark their technology as unavailable.
        internal static bool IsSubassemblyOnly(AvailablePart info)
        {
            if (info == null)
            {
                return false;
            }

            var marker = info.partPrefab?.FindModuleImplementing<Welded>();
            return marker != null && marker.subassemblyOnly || info.partConfig != null && info.partConfig.GetNodes("MODULE").Any(n =>
            {
                bool value;
                return n.GetValue("name") == "Welded" && bool.TryParse(n.GetValue("subassemblyOnly"), out value) && value;
            });
        }
        private static string SubassemblyPath(string name)
        {
            string error = PartExportPaths.NameError(name);
            return error != null
                ? throw new ArgumentException(error)
                : HighLogic.CurrentGame == null || string.IsNullOrEmpty(HighLogic.SaveFolder)
                ? throw new InvalidOperationException("No current saved game is available for a subassembly.")
                : Path.Combine(Path.Combine(Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath,
                "saves"), HighLogic.SaveFolder), "Subassemblies"), name + ".craft");
        }
        internal static void ValidateNewSubassemblyName(string name)
        {
            if (File.Exists(SubassemblyPath(name)) || ShipConstruction.SubassemblyExists(name))
            {
                throw new IOException("A subassembly already has that name. Choose a new name.");
            }
        }
        // A raw Instantiate of a dormant Part prefab does not perform stock craft
        // initialization (including Part/module caches). Build a one-part craft seed
        // and let ShipConstruct.LoadShip create the temporary instance instead.
        private static ConfigNode BuildSubassemblySeed(AvailablePart info)
        {
            if (info == null || info.partPrefab == null)
            {
                throw new InvalidOperationException("The registered welded prefab is missing.");
            }

            var prefab = info.partPrefab;
            ConfigNode craft = new ConfigNode();
            craft.AddValue("ship", info.title);
            craft.AddValue("description", info.description ?? "");
            craft.AddValue("version", Versioning.GetVersionString());
            craft.AddValue("type", EditorDriver.editorFacility.ToString());
            craft.AddValue("size", "0,0,0"); // stock serializer calculates the actual size
            craft.AddValue("steamPublishedFileId", "0");
            craft.AddValue("persistentId", "0");
            craft.AddValue("rot", "0,0,0,1");
            var editorShip = EditorLogic.fetch?.ship;
            craft.AddValue("missionFlag", editorShip != null && !string.IsNullOrEmpty(editorShip.missionFlag)
                ? editorShip.missionFlag : "Squad/Flags/default");
            craft.AddValue("vesselType", "Debris");
            var part = craft.AddNode("PART");
            uint id = BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0);
            if (id == 0)
            {
                id = 1;
            }

            part.AddValue("part", info.name + "_" + id.ToString(CultureInfo.InvariantCulture));
            part.AddValue("partName", "Part");
            part.AddValue("persistentId", "0");
            foreach (string key in new[] { "pos", "attPos", "attPos0", "modSize" })
            {
                part.AddValue(key, "0,0,0");
            }

            foreach (string key in new[] { "rot", "attRot", "attRot0" })
            {
                part.AddValue(key, "0,0,0,1");
            }

            part.AddValue("mir", "1,1,1");
            part.AddValue("symMethod", "Radial");
            part.AddValue("autostrutMode", "Off");
            part.AddValue("rigidAttachment", "False");
            foreach (string key in new[] { "istg", "sidx", "sqor", "sepI" })
            {
                part.AddValue(key, "-1");
            }

            foreach (string key in new[] { "resPri", "dstg", "attm", "modCost", "modMass" })
            {
                part.AddValue(key, "0");
            }

            part.AddNode("EVENTS");
            part.AddNode("ACTIONS");
            part.AddNode("PARTDATA");
            // Use the compiled prefab defaults, not the original vessel's runtime
            // state. Preserve module ordering, including repeated module names.
            // Do not call PartModule.OnSave on the shared prefab.
            foreach (PartModule module in prefab.Modules)
            {
                if (module == null)
                {
                    continue;
                }

                var node = part.AddNode("MODULE");
                node.AddValue("name", module.moduleName);
                node.AddNode("EVENTS");
                node.AddNode("ACTIONS");
                node.AddNode("UPGRADESAPPLIED");
            }
            foreach (PartResource resource in prefab.Resources)
            {
                resource?.Save(part.AddNode("RESOURCE"));
            }

            return craft;
        }

        private static string SaveWeldedSubassembly(AvailablePart info, string name)
        {
            ValidateNewSubassemblyName(name);
            string path = SubassemblyPath(name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var oldConfig = ShipConstruction.ShipConfig;
            var oldManifest = ShipConstruction.ShipManifest;
            var oldType = ShipConstruction.ShipType;
            // Never install the temporary ShipConstruct as the editor's vessel.
            var editorShip = EditorLogic.fetch?.ship;
            HashSet<Part> editorParts = new HashSet<Part>(editorShip == null || editorShip.parts == null ? new List<Part>() : editorShip.parts);
            ShipConstruct ship = null;
            string phase = "build seed";
            try
            {
                ScaleDebug.RestoreWarning("[weld-live] subassembly phase: " + phase);
                var seed = BuildSubassemblySeed(info);
                phase = "stock LoadShip";
                ScaleDebug.RestoreWarning("[weld-live] subassembly phase: " + phase);
                ship = new ShipConstruct(EditorDriver.editorFacility);
                if (!ship.LoadShip(seed) || ship.parts == null || ship.parts.Count != 1)
                {
                    throw new InvalidOperationException("KSP could not initialize a one-part subassembly.");
                }

                var copy = ship.parts[0];
                if (copy == null || copy == info.partPrefab || editorParts.Contains(copy) || copy.partInfo != info)
                {
                    throw new InvalidOperationException("Stock craft loading returned an unexpected part.");
                }

                phase = "stock SaveSubassembly";
                ScaleDebug.RestoreWarning("[weld-live] subassembly phase: " + phase +
                    "; part=" + copy.partInfo.name + "; modules=" + copy.Modules.Count);
                ship.shipName = info.title;
                ship.shipDescription = info.description ?? "";
                ValidateNewSubassemblyName(name); // never overwrite a file created during initialization
                ShipConstruction.SaveSubassembly(ship, name);
                phase = "verify saved craft";
                var saved = File.Exists(path) ? ConfigNode.Load(path) : null;
                var parts = saved == null ? new ConfigNode[0] : saved.GetNodes("PART");
                if (parts == null || parts.Length != 1 || parts[0] == null ||
                    !(parts[0].GetValue("part") ?? "").StartsWith(info.name + "_", StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException("KSP did not save a valid one-part subassembly at " + path);
                }

                ScaleDebug.RestoreWarning("[weld-live] subassembly saved: " + path);
                return path;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Subassembly save failed during " + phase + ": " + ex.Message, ex);
            }
            finally
            {
                // LoadShip constructs a VesselDeltaV as well as the temporary parts.
                // Clean up only our own instances, even when stock loading fails.
                try
                {
                    if (ship != null && ship != editorShip)
                    {
                        if (ship.vesselDeltaV != null && (editorShip == null || ship.vesselDeltaV != editorShip.vesselDeltaV))
                        {
                            Destroy(ship.vesselDeltaV.gameObject);
                        }

                        if (ship.parts != null)
                        {
                            foreach (Part copy in ship.parts)
                            {
                                if (copy != null && copy != info.partPrefab && !editorParts.Contains(copy))
                                {
                                    Destroy(copy.gameObject);
                                }
                            }
                        }
                    }
                }
                finally
                {
                    ShipConstruction.ShipConfig = oldConfig;
                    ShipConstruction.ShipManifest = oldManifest;
                    ShipConstruction.ShipType = oldType;
                }
            }
        }
        // Janitor's Closet builds static mod/size/resource/module indexes once per
        // session. Feed the new AvailablePart to its own scanner, so its existing
        // filters can classify it. Never remove filters or force their toggles on.
        private static void SyncJanitorsCloset(AvailablePart info, UrlDir.UrlConfig source)
        {
            try
            {
                var type = AssemblyLoader.loadedAssemblies.Where(a => a.assembly != null)
                    .Select(a => a.assembly.GetType("JanitorsCloset.ModFilterWindow", false)).FirstOrDefault(t => t != null);
                if (type == null)
                {
                    return;
                }

                const BindingFlags statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                var ready = type.GetField("initted", statics);
                var instanceField = type.GetField("instance", statics);
                var infosField = type.GetField("partInfos", statics);
                var configsField = type.GetField("configs", statics);
                var scan = type.GetMethod("InitialPartsScan", Members, null, new[] { typeof(List<AvailablePart>) }, null);
                if (ready == null || instanceField == null || infosField == null || configsField == null || scan == null ||
                    ready.FieldType != typeof(bool) || configsField.FieldType != typeof(UrlDir.UrlConfig[]))
                {
                    ScaleDebug.RestoreWarning("[weld-live] JanitorsCloset index API unavailable; restart KSP or update Janitor's Closet.");
                    return;
                }
                if (!(bool)ready.GetValue(null))
                {
                    return; // normal initialization will scan it
                }

                MonoBehaviour window = instanceField.GetValue(null) as MonoBehaviour;
                IDictionary infos = infosField.GetValue(null) as IDictionary;
                if (window == null || infos == null || source == null)
                {
                    return;
                }
                // The four hash tables are keyed by AvailablePart, not by part name.
                var hashes = new[] { "modHash", "sizeHash", "resourceHash", "partModuleHash" }
                    .Select(key => type.GetField(key, statics)?.GetValue(null) as IDictionary).ToArray();
                if (hashes.Any(h => h == null))
                {
                    return;
                }

                Func<IDictionary, bool> contains = h => h.Values.Cast<object>().OfType<HashSet<AvailablePart>>().Any(set => set.Contains(info));
                if (infos.Contains(info.name) && hashes.All(contains))
                {
                    return;
                }
                // Include the precise UrlConfig from our compile even if a mod caches GetConfigs.
                var configs = (configsField.GetValue(null) as UrlDir.UrlConfig[]) ?? new UrlDir.UrlConfig[0];
                var liveConfigs = GameDatabase.Instance.GetConfigs("PART") ?? new UrlDir.UrlConfig[0];
                configsField.SetValue(null, configs.Concat(liveConfigs).Concat(new[] { source }).Distinct().ToArray());
                int defaultPosition = infos.Count + 1;
                scan.Invoke(window, new object[] { new List<AvailablePart> { info } });
                // The scanner starts its local ordering at 1; append the new part instead.
                object entry = infos[info.name];
                var position = entry?.GetType().GetField("defaultPos", Members);
                if (position != null && position.FieldType == typeof(int))
                {
                    position.SetValue(entry, defaultPosition);
                }

                ScaleDebug.RestoreWarning("[weld-live] JanitorsCloset indexed " + info.name +
                    "; mod=" + contains(hashes[0]) + "; size=" + contains(hashes[1]) +
                    "; resource=" + contains(hashes[2]) + "; module=" + contains(hashes[3]));
            }
            catch (Exception ex)
            {
                ScaleDebug.RestoreWarning("[weld-live] JanitorsCloset indexing failed; restart KSP or check Janitor's Closet filters: " + ex.GetBaseException().Message);
            }
        }
        private static string Normalize(string name)
        {
            return (name ?? "").Replace('_', '.');
        }
        private static AvailablePart FindPart(string name)
        {
            return PartLoader.LoadedPartsList.FirstOrDefault(p => p != null &&
                string.Equals(Normalize(p.name), Normalize(name), StringComparison.OrdinalIgnoreCase));
        }
        // Flatten nested enumerators so a loader/compiler exception cannot silently
        // strand the editor lock or report a false successful insertion.
        private IEnumerator Run(string name, string destination)
        {
            yield return null; // leave the IMGUI event before locking or compiling
            Exception failure = null;
            Stack<IEnumerator> stack = new Stack<IEnumerator>();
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
                        {
                            throw new InvalidOperationException("Editor is no longer available.");
                        }

                        more = stack.Peek().MoveNext();
                        if (more)
                        {
                            result = stack.Peek().Current;
                        }
                    }
                    catch (Exception ex) { failure = ex; }
                    if (failure != null)
                    {
                        break;
                    }

                    if (!more)
                    {
                        IDisposable completed = stack.Pop() as IDisposable;
                        try
                        {
                            completed?.Dispose();
                        }
                        catch (Exception ex) { failure = ex; break; }
                    }
                    else if (result is IEnumerator)
                    {
                        stack.Push((IEnumerator)result);
                    }
                    else
                    {
                        yield return result;
                    }
                }
            }
            finally
            {
                while (stack.Count != 0)
                {
                    try
                    {
                        (stack.Pop() as IDisposable)?.Dispose();
                    }
                    catch (Exception ex)
                    {
                        if (failure == null)
                        {
                            failure = ex;
                        }
                    }
                }
                if (current != null && current.Busy)
                {
                    Finish(failure ?? (compilerStarted && current.Success ? null : new InvalidOperationException("Loading did not finish.")));
                }
            }
        }
        private void ReleaseLock()
        {
            lockedEditor?.Unlock(LockName);

            lockedEditor = null;
        }
        private void Finish(Exception failure)
        {
            try
            {
                if (failure != null)
                {
                    current.Success = false;
                    current.ReportBug = true;
                    current.Message = "Live loading failed: " + (failure.Message.StartsWith("Subassembly save failed during ", StringComparison.Ordinal) ? failure.Message : failure.GetBaseException().Message) +
                        "\nThe export is saved. Restart KSP to load it.";
                    if (current.SubassemblyOnly)
                    {
                        current.Message += "\nA failed subassembly save may leave no usable .craft file. To recover the underlying part as a regular catalog part, set category to a normal part category and subassemblyOnly = False in part.cfg before restarting.";
                    }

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
                            if (loadedModel != null)
                            {
                                database.databaseModel.Remove(loadedModel);
                            }

                            if (registeredModelFile != null)
                            {
                                database.databaseModelFiles.Remove(registeredModelFile);
                            }

                            if (loadedModel != null)
                            {
                                Destroy(loadedModel);
                            }

                            foreach (var texture in registeredTextures)
                            {
                                database.databaseTexture.Remove(texture);
                                if (texture.texture != null)
                                {
                                    Destroy(texture.texture);
                                }
                            }
                            if (registeredDirectory != null)
                            {
                                foreach (var file in addedFiles)
                                {
                                    registeredDirectory.files.Remove(file);
                                }

                                if (removeDirectoryOnFailure && registeredDirectory.parent != null)
                                {
                                    registeredDirectory.parent.children.Remove(registeredDirectory);
                                }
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
                loadedModel = null;
                registeredModelFile = null;
                registeredDirectory = null;
                removeDirectoryOnFailure = false;
                database = null;
                registeredTextures.Clear();
                addedFiles.Clear();
            }
        }
        private static bool Installed(string id)
        {
            // These are the supported simple NEEDS IDs emitted by our exporters.
            // Unknown ModuleManager aliases and complex patch syntax require a restart.
            if (!new[] { "VABOrganizer", "CryoTanks", "B9PartSwitch", "Firespitter", "InterstellarFuelSwitch" }
                .Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                throw new NotSupportedException("Unsupported live-load NEEDS identifier: " + id);
            }

            if (AssemblyLoader.loadedAssemblies.Any(a => a.assembly != null &&
                string.Equals(a.assembly.GetName().Name, id, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            string gameData = Path.Combine(KSPUtil.ApplicationRootPath, "GameData");
            return Directory.GetDirectories(gameData).Any(p =>
                string.Equals(Path.GetFileName(p).Replace(" ", ""), id, StringComparison.OrdinalIgnoreCase));
        }
        private static void ResolveConditions(ConfigNode parent)
        {
            foreach (ConfigNode node in parent.nodes.Cast<ConfigNode>().ToArray())
            {
                if (node.name.IndexOf(':') >= 0)
                {
                    Match match = Regex.Match(node.name, @"^([A-Za-z0-9_]+):NEEDS\[([A-Za-z0-9_!,|]+)\]$");
                    if (!match.Success)
                    {
                        throw new NotSupportedException("Unsupported live-load config node: " + node.name);
                    }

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
                    if (!keep)
                    {
                        parent.RemoveNode(node);
                        continue;
                    }
                    node.name = match.Groups[1].Value; // preserve module ordering
                }
                else if (node.name.Length == 0 || "@%!-+$".IndexOf(node.name[0]) >= 0)
                {
                    throw new NotSupportedException("ModuleManager patch syntax requires a restart: " + node.name);
                }

                ResolveConditions(node);
            }
            foreach (ConfigNode.Value value in parent.values)
            {
                if (value.name.Length == 0 || "@%!-+$".IndexOf(value.name[0]) >= 0 || value.name.Contains(":NEEDS["))
                {
                    throw new NotSupportedException("ModuleManager value patch requires a restart: " + value.name);
                }
            }
        }
        private static bool ModuleNode(ConfigNode node)
        {
            return node.name == "MODULE" || node.name.StartsWith("MODULE:", StringComparison.Ordinal);
        }
        private static void PrepareConfig(ConfigNode config, string destination)
        {
            var before = config.nodes.Cast<ConfigNode>().Where(ModuleNode).ToArray();
            ResolveConditions(config);
            var after = config.GetNodes("MODULE");
            // Conditional modules may be omitted. Preserve actual engine-provider targets.
            if (before.Length != after.Length)
            {
                foreach (ConfigNode module in after)
                {
                    string raw = module.GetValue("thrustProviderModuleIndex");
                    if (raw == null && module.GetValue("name") != "ModuleSurfaceFX")
                    {
                        continue;
                    }

                    int index;
                    if (!int.TryParse(raw ?? "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out index) ||
                        index < 0 || index >= before.Length || Array.IndexOf(after, before[index]) < 0)
                    {
                        throw new InvalidOperationException("Cannot resolve a conditional thrust provider for live loading.");
                    }

                    module.SetValue("thrustProviderModuleIndex", Array.IndexOf(after, before[index]).ToString(CultureInfo.InvariantCulture), true);
                }
            }

            foreach (string field in new[] { "title", "description" })
            {
                config.SetValue(field, PartExportLocalization.ResolveExportLocalization(destination, config.GetValue(field)), true);
            }
        }
        // Invoke the same stock disk loaders used at startup, not a second MU reader.
        private static object CreateLoader(string typeName)
        {
            Type type = typeof(GameDatabase).Assembly.GetType(typeName, false) ?? throw new NotSupportedException("Stock asset loader is unavailable: " + typeName);

            return Activator.CreateInstance(type, true);
        }
        private static IEnumerator LoadAsset(object loader, UrlDir.UrlFile file, string path)
        {
            MethodInfo method = loader.GetType().GetMethod("Load", Members, null,
                new[] { typeof(UrlDir.UrlFile), typeof(FileInfo) }, null) ?? throw new NotSupportedException("Unexpected stock asset-loader signature.");

            IEnumerator work = method.Invoke(loader, new object[] { file, new FileInfo(path) }) as IEnumerator ?? throw new InvalidOperationException("Stock loader returned no coroutine: " + path);

            return work;
        }
        private static object LoadedAsset(object loader)
        {
            for (Type type = loader.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField("obj", Members | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    return field.GetValue(loader);
                }

                var property = type.GetProperty("obj", Members | BindingFlags.DeclaredOnly);
                if (property != null)
                {
                    return property.GetValue(loader, null);
                }
            }
            throw new NotSupportedException("Stock loader result field was not found.");
        }
        private static string TextureLoaderType(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".dds":
                    return "DatabaseLoaderTexture_DDS";
                case ".png":
                    return "DatabaseLoaderTexture_PNG";
                case ".mbm":
                    return "DatabaseLoaderTexture_MBM";
                case ".tga":
                    return "DatabaseLoaderTexture_TGA";
                case ".jpg":
                case ".jpeg":
                    return "DatabaseLoaderTexture_JPEG";
                default:
                    throw new NotSupportedException("Unsupported exported texture: " + path);
            }
        }
        private UrlDir.UrlFile RegisterFile(string url, string path)
        {
            var file = GeneratedEditorPart.FindOrCreateFile(registeredDirectory, url, path);
            if (file.url != url)
            {
                throw new InvalidOperationException("Unexpected database file URL: " + file.url);
            }

            if (!registeredDirectory.files.Contains(file))
            {
                registeredDirectory.files.Add(file);
                addedFiles.Add(file);
            }
            return file;
        }
        // Complete texture registration as its own phase before constructing the MU loader.
        // The exporter writes texture_###[_NRM].ext into the same directory as model.mu.
        // KSP resolves those names without the extension, relative to the model URL.
        private IEnumerator RegisterTextures(string url, string destination)
        {
            string[] paths = Directory.GetFiles(destination, "texture_*");
            Array.Sort(paths, StringComparer.OrdinalIgnoreCase);
            Dictionary<string, UrlDir.UrlFile> files = new Dictionary<string, UrlDir.UrlFile>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Preflight the whole batch so a duplicate name or unsupported format cannot
            // be discovered only after the model has loaded or a texture was published.
            foreach (string path in paths)
            {
                string textureUrl = url + "/" + Path.GetFileNameWithoutExtension(path);
                TextureLoaderType(path);
                if (!names.Add(textureUrl) || database.ExistsTexture(textureUrl) ||
                    database.GetTextureInfo(textureUrl) != null)
                {
                    throw new InvalidOperationException("Duplicate texture URL: " + textureUrl);
                }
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
                GameDatabase.TextureInfo texture = LoadedAsset(assetLoader) as GameDatabase.TextureInfo;
                if (texture == null || texture.texture == null)
                {
                    throw new InvalidOperationException("Stock texture loader did not return TextureInfo: " + path);
                }
                // Use the extensionless GameData-relative URL, not the original source
                // asset name or absolute disk filename. Keep the stock loader's flags.
                texture.file = file;
                texture.name = textureUrl;
                texture.texture.name = textureUrl;
                registeredTextures.Add(texture);
                if (!database.databaseTexture.Contains(texture))
                {
                    database.databaseTexture.Add(texture);
                }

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
                {
                    throw new InvalidOperationException("Texture not resolvable by GameDatabase before MU load: " + textureUrl);
                }

                if (resolved != texture.texture)
                {
                    DontDestroyOnLoad(resolved);
                }

                ScaleDebug.RestoreWarning("[weld-live] texture ready: " + textureUrl +
                    "; normal=" + normal + "; size=" + resolved.width + "x" + resolved.height);
            }
            ScaleDebug.RestoreWarning("[weld-live] all " + registeredTextures.Count + " exported textures ready; loading MU next");
        }
        private IEnumerator Register(string name, string destination)
        {
            var loader = PartLoader.Instance;
            database = GameDatabase.Instance;
            if (loader == null || database == null || !loader.IsReady() || !database.IsReady())
            {
                throw new InvalidOperationException("KSP's database or part loader is not ready.");
            }

            if (EditorLogic.SelectedPart != null)
            {
                throw new InvalidOperationException("Finish placing the held part first.");
            }

            lockedEditor = EditorLogic.fetch;
            lockedEditor.Lock(true, true, true, LockName);
            MethodInfo compile = typeof(PartLoader).GetMethod("CompileParts", Members, null,
                new[] { typeof(UrlDir.UrlConfig[]) }, null);
            if (compile == null || !typeof(IEnumerator).IsAssignableFrom(compile.ReturnType))
            {
                throw new NotSupportedException("This KSP version does not expose the expected one-part compiler.");
            }

            string url = PartExportPaths.WeldExportUrl(name, destination);
            if (FindPart(name) != null || database.ExistsModel(url + "/model"))
            {
                throw new InvalidOperationException("The welded part or its model is already registered.");
            }

            if (File.Exists(Path.Combine(destination, "FuelTankTypes.cfg")))
            {
                throw new InvalidOperationException("This weld defines new B9 tank types. Restart KSP to load the part and its fuel definitions.");
            }

            string cfgPath = Path.Combine(destination, "part.cfg"), muPath = Path.Combine(destination, "model.mu");
            if (!File.Exists(cfgPath) || !File.Exists(muPath))
            {
                throw new FileNotFoundException("The completed export is missing part.cfg or model.mu.");
            }

            ConfigNode root = ConfigNode.Load(cfgPath);
            var config = root == null ? null : (root.name == "PART" ? root : root.GetNode("PART"));
            if (config == null || config.GetValue("name") != name ||
                !config.GetNodes("MODULE").Any(n => n.GetValue("name") == "Welded") ||
                config.GetNodes("MODEL").Length != 1 || config.GetNode("MODEL").GetValue("model") != url + "/model")
            {
                throw new InvalidOperationException("Exported config is not the expected welded part.");
            }

            bool subassemblyOnly;
            bool.TryParse(config.GetNodes("MODULE").First(n => n.GetValue("name") == "Welded").GetValue("subassemblyOnly"), out subassemblyOnly);
            current.SubassemblyOnly = subassemblyOnly;
            if (subassemblyOnly)
            {
                ValidateNewSubassemblyName(name);
            }
            // Reject older or manually edited unsafe exports before stock drag cube rendering.
            WeldedPartExporter.ValidateWeldDeployableConfig(config);
            WeldedPartExporter.ValidateWeldDecoupleConfig(config);
            WeldedPartExporter.ValidateWeldCompoundConfig(config);
            PrepareConfig(config, destination); // preflight before touching GameDatabase
            removeDirectoryOnFailure = !database.root.AllDirectories.Any(d => d != null && d.url == url);
            registeredDirectory = GeneratedEditorPart.ResolveGeneratedDirectory(database.root, url, destination);
            yield return RegisterTextures(url, destination);
            current.Message = "Loading the exported model...";
            var modelFile = RegisterFile(url + "/model", muPath);
            object modelLoader = CreateLoader("DatabaseLoaderModel_MU");
            yield return LoadAsset(modelLoader, modelFile, muPath);
            loadedModel = LoadedAsset(modelLoader) as GameObject ?? throw new InvalidOperationException("Stock MU loader did not produce a model.");
            // Verify the actual keys registered by the native MU loader before
            // compiling the PART. Do not guess a replacement if the clip is absent.
            if (!WeldedPartExporter.CheckWeldLoadedAnimationNames(loadedModel,
                config.GetNodes("MODULE").SelectMany(WeldedPartExporter.WeldConfiguredAnimationNames), "native MU load"))
            {
                throw new InvalidOperationException("Welded animationName does not match a unique loaded animation state. See [weld-animation] in KSP.log.");
            }

            loadedModel.name = url + "/model";
            loadedModel.SetActive(false);
            // Stock loaders may parent the prefab to the persistent GameDatabase.
            PreservePrefab(loadedModel);
            registeredModelFile = modelFile;
            if (!database.databaseModel.Contains(loadedModel))
            {
                if (database.databaseModelFiles.Contains(modelFile))
                {
                    throw new InvalidOperationException("Model file was registered without its prefab.");
                }

                database.databaseModel.Add(loadedModel);
                database.databaseModelFiles.Add(modelFile);
            }
            int modelIndex = database.databaseModel.IndexOf(loadedModel);
            if (modelIndex >= database.databaseModelFiles.Count || database.databaseModelFiles[modelIndex] != modelFile)
            {
                throw new InvalidOperationException("Model registry and file registry disagree.");
            }

            assetLookupsStarted = true;
            if (database.GetModelPrefab(url + "/model") != loadedModel)
            {
                throw new InvalidOperationException("GameDatabase did not recognize the new MU prefab.");
            }

            var configFile = RegisterFile(url + "/part", cfgPath);
            if (configFile.configs.Count == 0)
            {
                configFile.AddConfig(config);
            }

            if (configFile.configs.Count != 1 || configFile.configs[0].config == null ||
                configFile.configs[0].config.name != "PART" || configFile.configs[0].config.GetValue("name") != name)
            {
                throw new InvalidOperationException("Unexpected welded PART config in the database.");
            }

            var source = configFile.configs[0];
            if (!ReferenceEquals(source.config, config))
            {
                PrepareConfig(source.config, destination);
            }

            current.Message = "Compiling the welded part (experimental)...";
            IEnumerator work = compile.Invoke(loader, new object[] { new[] { source } }) as IEnumerator ?? throw new InvalidOperationException("Part compiler returned no coroutine.");

            compilerStarted = true;
            yield return work;
            AvailablePart info = FindPart(name);
            if (info == null || info.partPrefab == null || info.partPrefab.FindModuleImplementing<Welded>() == null)
            {
                throw new InvalidOperationException("The compiler did not register a usable welded part.");
            }

            var marker = info.partPrefab.FindModuleImplementing<Welded>();
            info.title = WeldedPartExporter.DecodeWeldTitle(info.title, marker.encodedPartTitle);
            info.description = WeldedPartExporter.RestoreWeldDescription(info.description);
            // Preserve the compiled prefab and its separate icon before the editor
            // scene is unloaded. The original MU and textures are already retained.
            RememberSessionPart(info, database, loader);
            sessionParts[Normalize(info.name)].Source = source;
            SyncJanitorsCloset(info, source);
            string subassemblyPath = null;
            if (subassemblyOnly)
            {
                current.Message = "Saving the welded subassembly...";
                subassemblyPath = SaveWeldedSubassembly(info, name);
            }
            // A catalog refresh failure must not misreport the completed compilation.
            string catalogNote = "Select it normally from the editor, either in the Welder category or by typing \"weld\" in the search.";
            if (subassemblyPath != null)
            {
                catalogNote = "Saved to " + subassemblyPath + ". Open the editor's advanced Subassemblies category to select it.";
            }

            try
            {
                KBFilter.EnsureWelderCategory();
                EditorPartList.Instance?.Refresh();

                if (subassemblyPath != null && EditorPartList.Instance != null)
                {
                    EditorPartList.Instance.RefreshSubassemblies();
                }
            }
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
