#if false
using KSP.UI.Screens;
using RUI.Icons.Selectable;
using RUI.Icons.Simple;
using System.Collections.Generic;
using System.Reflection;
using ToolbarControl_NS;
using UnityEngine;
using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class WeldedPartCategoryAddon : MonoBehaviour
    {
        private const string FilterName = "PartSculptor_WeldedParts";
        private PartCategorizer registered;
        private bool registering;
        private float nextAttempt;

        private void Awake()
        {
            DontDestroyOnLoad(this);
            GameEvents.onGUIEditorToolbarReady.Add(OnPartCategorizerReady);
            Log.Info("[PartSculptor] Welded category event registered.");
        }

        private void OnDestroy()
        {
            GameEvents.onGUIEditorToolbarReady.Remove(OnPartCategorizerReady);
        }

        private void Update()
        {
            if (!HighLogic.LoadedSceneIsEditor)
            {
                registered = null;
                nextAttempt = 0;
                return;
            }
            if (Time.realtimeSinceStartup >= nextAttempt && PartCategorizer.Ready)
                OnPartCategorizerReady();
        }

        private static bool HasWeldedModule(AvailablePart part)
        {
            return part != null && part.partPrefab != null &&
                part.partPrefab.Modules != null && part.partPrefab.Modules.Contains("Welded");
        }

        private void OnPartCategorizerReady()
        {
            var categorizer = PartCategorizer.Instance;
            if (categorizer == null || registered == categorizer || registering)
                return;
            nextAttempt = Time.realtimeSinceStartup + 2f;
            registering = true;
            try
            {
                Log.Info("[PartSculptor] Registering Welded category.");
                var normal = new Texture2D(2, 2);
                var selected = new Texture2D(2, 2);
                bool normalLoaded = ToolbarControl.LoadImageFromFile(ref normal, "GameData/PartSculptor/PluginData/Icons/welder_button");
                if (!ToolbarControl.LoadImageFromFile(ref selected, "GameData/PartSculptor/PluginData/Icons/welder_button_selected"))
                    selected = normal;
                if (!normalLoaded)
                {
                    Log.Warning("[PartSculptor] Welded category icon not found.");
                    return;
                }
                var icon = new RUI.Icons.Selectable.Icon(FilterName, normal, selected != null ? selected : normal, false);
                var category = PartCategorizer.AddCustomFilter(FilterName, "Welded", icon, categorizer.colorFilterModule);
                if (category == null)
                {
                     Log.Warning("[PartSculptor] AddCustomFilter returned null for Welded.");
                    return;
                }
                // Do not create another main category if a subsequent operation fails.
                registered = categorizer;
                PartCategorizer.AddCustomSubcategoryFilter(category, FilterName + "_All", "All Welded", icon, HasWeldedModule);

                normal = GameDatabase.Instance.GetTexture("Squad/PartList/SimpleIcons/R&D_node_icon_veryheavyrocketry", false);
                 selected = GameDatabase.Instance.GetTexture("Squad/PartList/SimpleIcons/R&D_node_icon_veryheavyrocketry", false);
                icon = new RUI.Icons.Selectable.Icon(FilterName, normal, selected != null ? selected : normal, false);
              
                PartCategorizer.AddCustomSubcategoryFilter(category, FilterName + "_Pods", "Pods", icon, HasWeldedModule);

                Log.Info("[PartSculptor] Welded category registered successfully.");
            }
            catch (System.Exception ex)
            {
                Log.Error("[PartSculptor] Welded category registration failed: " + ex);
            }
            finally { registering = false; }
        }
    }
}
#endif

using KSP.UI.Screens;

using RUI.Icons.Selectable;

using System.Collections.Generic;
using System.IO;
using System.Reflection;

using UnityEngine;

using ToolbarControl_NS;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{

    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class KBFilter : MonoBehaviour
    {
        private static KBFilter instance;
        private PartCategorizer.Category registeredParent, registeredWelder;
        private PartCategorizer registeredCategorizer;
        private EditorPartList filteredPartList;
        private EditorPartListFilterList<AvailablePart> filteredPartFilters;
        internal static void EnsureWelderCategory()
        {
            instance?.SubCategories();
        }
        internal string category = "Filter by function";
        internal bool filter = true;

        protected string Manufacturer
        {
            get
            {
                return "Welder";
            }// part manufacturer in cfgs and agents files 
            set
            {
            }
        }
        protected string categoryTitle
        {
            get
            {
                return "Welder";
            } // the category name 
            set
            {
            }
        }

        private void Awake()
        {
            // Subscribe even when there are no welded parts yet. The filter must
            // also recognize parts compiled later in the editor.
            instance = this;
            GameEvents.onGUIEditorToolbarReady.Add(SubCategories);
            DontDestroyOnLoad(this);

        }
        private static bool HasWeldedModule(AvailablePart part)
        {
            if (part == null || part.partPrefab == null)
            {
                return false;
            }

            if (part.partPrefab.Modules != null && part.partPrefab.Modules.Contains("Welded"))
            {
                return true;
            }
            // Rebuilt catalog records may be examined before the live module list is ready.
            return part.partConfig != null && System.Array.Exists(part.partConfig.GetNodes("MODULE"),
                module => module.GetValue("name") == "Welded");
        }

        private void OnDestroy()
        {
            GameEvents.onGUIEditorToolbarReady.Remove(SubCategories);
            if (instance == this)
            {
                instance = null;
            }
        }

        private bool EditorItemsFilter(AvailablePart avPart)
        {
            return !WeldedRuntimeLoader.IsSubassemblyOnly(avPart) && HasWeldedModule(avPart);
        }

        private void SubCategories()
        {
            var categorizer = PartCategorizer.Instance;
            if (categorizer == null)
            {
                return;
            }

            var list = EditorPartList.Instance;
            if (list != null && list.ExcludeFilters != null &&
                (filteredPartList != list || filteredPartFilters != list.ExcludeFilters))
            {
                list.ExcludeFilters.AddFilter(new EditorPartListFilter<AvailablePart>(
                    "PartSculptor subassembly-only", p => !WeldedRuntimeLoader.IsSubassemblyOnly(p)));
                filteredPartList = list;
                filteredPartFilters = list.ExcludeFilters;
            }
            var filter = categorizer.filters.Find(f => f != null && f.button != null &&
                f.button.categorydisplayName == "#autoLOC_453547");
            if (filter == null)
            {
                return;
            }

            if (registeredCategorizer == categorizer && registeredParent == filter &&
                registeredWelder != null && registeredWelder.button != null)
            {
                return;
            }

            try
            {
                var icon = GetIcon(categoryTitle);
                var added = PartCategorizer.AddCustomSubcategoryFilter(filter, categoryTitle, categoryTitle, icon, EditorItemsFilter);
                if (added == null)
                {
                    return;
                }

                registeredCategorizer = categorizer;
                registeredParent = filter;
                registeredWelder = added;
                Log.Info("[weld-live] Welder category registered for editor " + categorizer.GetInstanceID());
            }
            catch (System.Exception ex)
            {
                Log.Error("[weld-live] Welder category registration failed: " + ex);
            }
        }

        private Icon GetIcon(string iconName)
        {
            Texture2D normIcon = new Texture2D(2, 2);
            if (!ToolbarControl.LoadImageFromFile(ref normIcon, "GameData/PartSculptor/PluginData/Icons/welder_button"))
            {
                Log.Info("Error loading: " + iconName + "_off.png");
            }

            Texture2D selIcon = new Texture2D(2, 2);
            if (!ToolbarControl.LoadImageFromFile(ref selIcon, "GameData/PartSculptor/PluginData/Icons/welder_button_selected"))
            {
                Log.Info("Error loading: " + iconName + "_on.png");
            }

            Icon icon = new Icon(iconName + "Icon", normIcon, selIcon);

            return icon;

        }
    }

}