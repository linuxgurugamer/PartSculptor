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
                var normal = GameDatabase.Instance.GetTexture("PartSculptor/Icons/welder_button", false);
                var selected = GameDatabase.Instance.GetTexture("PartSculptor/Icons/welder_button_selected", false);
                if (normal == null)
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
        private readonly List<AvailablePart> parts = new List<AvailablePart>();
        internal string category = "Filter by function";
        internal bool filter = true;

        protected string Manufacturer
        {
            get { return "Welder"; }// part manufacturer in cfgs and agents files 
            set { }
        }
        protected string categoryTitle
        {
            get { return "Welder"; } // the category name 
            set { }
        }

        void Awake()
        {
            parts.Clear();
            var count = PartLoader.LoadedPartsList.Count;
            for (int i = 0; i < count; ++i)
            {
                //var avPart = PartLoader.LoadedPartsList[i];
                //if (!avPart.partPrefab) continue;
                //if (avPart.manufacturer == Manufacturer)
                if (HasWeldedModule(PartLoader.LoadedPartsList[i]))
                {
                    parts.Add(PartLoader.LoadedPartsList[i]);
                }
            }
            if (parts.Count > 0)
                GameEvents.onGUIEditorToolbarReady.Add(SubCategories);
            DontDestroyOnLoad(this);

        }
        private static bool HasWeldedModule(AvailablePart part)
        {
            return part != null && part.partPrefab != null &&
                part.partPrefab.Modules != null && part.partPrefab.Modules.Contains("Welded");
        }

#if false
        void OnDestroy()
        {
            if (parts.Count > 0)
                GameEvents.onGUIEditorToolbarReady.Remove(SubCategories);

        }
#endif

        private bool EditorItemsFilter(AvailablePart avPart)
        {
            return parts.Contains(avPart);
        }

        private void SubCategories()
        {
            Log.Info("SubCategories called");
            var icon = GetIcon(categoryTitle);
            var filter = PartCategorizer.Instance.filters.Find(f => f.button.categorydisplayName == "#autoLOC_453547");
            PartCategorizer.AddCustomSubcategoryFilter(filter, categoryTitle, categoryTitle, icon, EditorItemsFilter);
        }

        private Icon GetIcon(string iconName)
        {
            Texture2D normIcon = new Texture2D(2, 2);
            if (!ToolbarControl.LoadImageFromFile(ref normIcon, "GameData/PartSculptor/Icons/welder_button"))
            {
                Log.Info("Error loading: " + iconName + "_off.png");
            }

            Texture2D selIcon = new Texture2D(2, 2);
            if (!ToolbarControl.LoadImageFromFile(ref selIcon, "GameData/PartSculptor/Icons/welder_button_selected"))
            {
                Log.Info("Error loading: " + iconName + "_on.png");
            }

            Icon icon = new Icon(iconName + "Icon", normIcon, selIcon);

            return icon;

        }
    }

}