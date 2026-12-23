using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Linq;

using RatioScanner = EngineRatioScanner.EngineRatioScanner;

using UnityEngine;

namespace PartSculptor
{
    // Config generation only: no hard references to the optional switcher DLLs.
    internal sealed class GeneratedFuelConfig
    {
        internal enum Switcher
        {
            None, B9PartSwitch, Firespitter, InterstellarFuelSwitch
        }
        // Start with no resource outputs; Add Resources enables all four formats.
        private bool stock, b9, fs, ifs;
        private bool Enabled => stock || b9 || fs || ifs;
        private bool HasSwitcher => b9 || fs || ifs;
        private bool Requested(Switcher mode)
        {
            return mode == Switcher.B9PartSwitch ? b9 : mode == Switcher.Firespitter ? fs : ifs;
        }
        internal string Utilization = "85";
        internal sealed class Resource
        {
            internal string Name, Litres, Units = "0", Fill = "100", CapacityEditText;
            internal bool DefinedVolume;
            internal double UnitCost;
        }
        internal sealed class Setup
        {
            internal string Name = "Tank1";
            internal readonly List<Resource> Resources = new List<Resource>();
        }
        internal readonly List<Setup> Setups = new List<Setup>();
        private readonly List<Resource> catalog = new List<Resource>();
        private string filter = "";
        private int active;
        private Setup pickerSetup;
        private readonly HashSet<string> selected = new HashSet<string>(StringComparer.Ordinal);
        private Vector2 pickerScroll;
        private Setup ratioSetup;
        private RatioScanner.TankMixture selectedRatio;
        private string ratioSearch = "", pickerStatus = "", capacityStatus = "";
        private Vector2 ratioScroll, setupScroll;
        private GeneratedPrimitive pickerGeometry;
        internal bool PickerOpen => pickerSetup != null || ratioSetup != null;
        internal void ApplyPendingChanges()
        {
            if (Event.current.type != EventType.Layout || pendingChange == null)
            {
                return;
            }

            var change = pendingChange;
            pendingChange = null;
            change();
        }
        internal void CancelPicker()
        {
            pickerSetup = null;
            ratioSetup = null;
            selectedRatio = null;
            pickerStatus = "";
            pickerGeometry = null;
            selected.Clear();
        }
        private Action pendingChange;
        private void Queue(Action change)
        {
            pendingChange += change;
        }
        private static readonly string[] Modules = { "", "ModuleB9PartSwitch", "FSfuelSwitch", "InterstellarFuelSwitch" };
        private static readonly string[] Conditions = { "", "B9PartSwitch", "Firespitter", "InterstellarFuelSwitch" };
        private const string Needs = ":NEEDS[";
        private static readonly Switcher[] Switchers = { Switcher.B9PartSwitch, Switcher.Firespitter, Switcher.InterstellarFuelSwitch };

        private static string Number(double n)
        {
            return double.IsNaN(n) || double.IsInfinity(n)
                ? throw new InvalidOperationException("Non-finite resource value.")
                : n.ToString("R", CultureInfo.InvariantCulture);
        }
        private static bool Positive(double n)
        {
            return n > 0 && !double.IsInfinity(n) && !double.IsNaN(n);
        }
        private static double Read(string value, string label, bool positive, double max = double.MaxValue)
        {
            double n;
            return !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out n) || double.IsNaN(n) || double.IsInfinity(n) || n < 0 || (positive && n == 0) || n > max
                ? throw new InvalidOperationException("Invalid " + label + ".")
                : n;
        }
        private static bool CryoTanksInstalled()
        {
            if (AssemblyLoader.loadedAssemblies.Any(a => a.assembly != null &&
                string.Equals(a.assembly.GetName().Name, "CryoTanks", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            string gameData = System.IO.Path.Combine(KSPUtil.ApplicationRootPath, "GameData");
            return System.IO.Directory.Exists(gameData) && System.IO.Directory.GetDirectories(gameData)
                .Any(path => string.Equals(System.IO.Path.GetFileName(path).Replace(" ", ""), "CryoTanks", StringComparison.OrdinalIgnoreCase));
        }
        private static string ExcludeSwitcher(string id)
        {
            return id == "B9PartSwitch" ? "!B9PartSwitch|CryoTanks" : "!" + id;
        }
        private static bool Installed(Switcher mode)
        {
            if (mode == Switcher.None)
            {
                return true;
            }

            string module = Modules[(int)mode];
            foreach (var assembly in AssemblyLoader.loadedAssemblies)
            {
                if (assembly.assembly == null)
                {
                    continue;
                }

                try
                {
                    foreach (var type in assembly.assembly.GetTypes())
                    {
                        if (type.Name == module && typeof(PartModule).IsAssignableFrom(type))
                        {
                            return true;
                        }
                    }
                }
                catch (System.Reflection.ReflectionTypeLoadException ex)
                {
                    foreach (var type in ex.Types)
                    {
                        if (type != null && type.Name == module && typeof(PartModule).IsAssignableFrom(type))
                        {
                            return true;
                        }
                    }
                }
                catch (Exception) { }
            }
            return false;
        }
        private void LoadCatalog()
        {
            if (catalog.Count != 0)
            {
                return;
            }
            // Match the scanner/configurator volume defaults. Explicit game definitions win.
            Dictionary<string, double> volumes = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var node in GameDatabase.Instance.GetConfigNodes("RESOURCE_DEFINITION"))
            {
                double volume;
                string name = node.GetValue("name");
                if (!string.IsNullOrEmpty(name) && double.TryParse(node.GetValue("volume"), NumberStyles.Float, CultureInfo.InvariantCulture, out volume) && Positive(volume))
                {
                    volumes[name] = volume;
                }
            }
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var definition in PartResourceLibrary.Instance.resourceDefinitions)
            {
                if (definition == null || string.IsNullOrEmpty(definition.name) || !names.Add(definition.name))
                {
                    continue;
                }

                string name = definition.name;
                double litres;
                bool known = definition.Config != null && definition.Config.HasValue("volume") && Positive(definition.volume);
                if (known)
                {
                    litres = definition.volume;
                }
                else
                {
                    known = volumes.TryGetValue(name, out litres);
                }

                if (!known)
                {
                    switch (name)
                    {
                        case "LiquidFuel":
                        case "Oxidizer":
                        case "MonoPropellant":
                        case "SolidFuel":
                        case "Ore":
                            litres = 5;
                            known = true;
                            break;
                        default:
                            litres = 1;
                            break;
                    }
                }
                catalog.Add(new Resource { Name = name, Litres = Number(litres), DefinedVolume = known, UnitCost = Positive(definition.unitCost) ? definition.unitCost : 0 });
            }
            catalog.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        }
        private static Resource NewResource(Resource definition, double units)
        {
            return new Resource { Name = definition.Name, Litres = definition.Litres, DefinedVolume = definition.DefinedVolume, UnitCost = definition.UnitCost, Units = Number(units) };
        }
        private void OpenPicker(Setup setup, GeneratedPrimitive geometry)
        {
            LoadCatalog();
            pickerSetup = setup;
            pickerGeometry = geometry;
            pickerStatus = "";
            selected.Clear();
            foreach (var resource in setup.Resources)
            {
                selected.Add(resource.Name);
            }

            filter = "";
            pickerScroll = Vector2.zero;
        }
        private void CommitPicker()
        {
            if (pickerSetup == null)
            {
                return;
            }

            var setup = pickerSetup;
            try
            {
                Setup proposed = new Setup();
                proposed.Resources.AddRange(setup.Resources.Where(r => selected.Contains(r.Name)));
                var added = catalog.FindAll(r => selected.Contains(r.Name) && !proposed.Resources.Exists(old => old.Name == r.Name));
                double free = SafeBudget(pickerGeometry) - UsedVolume(proposed);
                if (added.Count > 0 && !(free > 0))
                {
                    throw new InvalidOperationException("No free tank volume. Reduce capacities or deselect resources first.");
                }

                foreach (var r in added)
                {
                    proposed.Resources.Add(NewResource(r, Math.Min(100, free / added.Count / UnitVolume(r))));
                }

                setup.Resources.Clear();
                setup.Resources.AddRange(proposed.Resources);
                CancelPicker();
            }
            catch (Exception ex) { pickerStatus = ex.Message; }
        }
        private void OpenRatioPicker(Setup setup, GeneratedPrimitive geometry)
        {
            LoadCatalog();
            ratioSetup = setup;
            pickerGeometry = geometry;
            selectedRatio = null;
            ratioSearch = pickerStatus = "";
            ratioScroll = Vector2.zero;
        }
        private Setup RatioProposal()
        {
            if (selectedRatio == null)
            {
                throw new InvalidOperationException("Select a tank ratio.");
            }
            // Use precisely the same unit volumes for ratio application and validation.
            List<Resource> rows = new List<Resource>();
            double total = 0;
            foreach (var resource in selectedRatio.Resources)
            {
                var definition = catalog.Find(r => r.Name == resource.Name);
                if (definition == null || !Positive(resource.FuelRatio))
                {
                    throw new InvalidOperationException("Invalid resource: " + resource.Name);
                }

                var old = ratioSetup.Resources.Find(r => r.Name == resource.Name);
                var row = NewResource(old ?? definition, 0);
                rows.Add(row);
                total += resource.FuelRatio * UnitVolume(row);
            }
            if (!Positive(total))
            {
                throw new InvalidOperationException("Invalid mixture volume.");
            }

            Setup proposed = new Setup();
            double budget = SafeBudget(pickerGeometry);
            if (!Positive(budget))
            {
                throw new InvalidOperationException("No usable tank volume.");
            }

            for (int i = 0; i < rows.Count; i++)
            {
                double units = budget * (selectedRatio.Resources[i].FuelRatio / total) * (1 - 1e-14);
                if (!Positive(units))
                {
                    throw new InvalidOperationException("Invalid mixture capacity.");
                }

                rows[i].Units = Number(units);
                proposed.Resources.Add(rows[i]);
            }
            return UsedVolume(proposed) > budget ? throw new InvalidOperationException("Mixture exceeds tank capacity.") : proposed;
        }
        private void ApplyTankRatio()
        {
            try
            {
                if (ratioSetup == null || !Setups.Contains(ratioSetup))
                {
                    return;
                }

                var proposed = RatioProposal();
                ratioSetup.Resources.Clear();
                ratioSetup.Resources.AddRange(proposed.Resources);
                capacityStatus = "Applied tank ratio: " + selectedRatio.Label;
                CancelPicker();
            }
            catch (Exception ex) { pickerStatus = ex.Message; }
        }
        private void DrawRatioPicker(Rect window, GUIStyle wrap)
        {
            GUILayout.BeginArea(new Rect(12, 27, window.width - 24, window.height - 82));
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Select_a_mixture_Apply_re_DUP1"), wrap);
            if (!RatioScanner.IsReady)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Engine_ratio_scan_unavail"), wrap);
            }
            else if (RatioScanner.Ratios.Count == 0)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_No_tank_ratios_found"), wrap);
            }

            string next = GUILayout.TextField(ratioSearch);
            if (next != ratioSearch)
            {
                Queue(() => { ratioSearch = next; ratioScroll = Vector2.zero; });
            }

            ratioScroll = GUILayout.BeginScrollView(ratioScroll);
            foreach (var mixture in RatioScanner.Ratios)
            {
                if (mixture.Label.IndexOf(ratioSearch, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                if (GUILayout.Toggle(selectedRatio == mixture, mixture.Label + " (" + mixture.Occurrences + ")") && selectedRatio != mixture)
                {
                    var chosen = mixture;
                    Queue(() => { selectedRatio = chosen; pickerStatus = ""; });
                }
            }
            GUILayout.EndScrollView();
            if (selectedRatio != null)
            {
                try
                {
                    foreach (var r in RatioProposal().Resources)
                    {
                        GUILayout.Label(r.Name + ": " + Read(r.Units, r.Name, true).ToString("N1", CultureInfo.InvariantCulture) + " units");
                    }
                }
                catch (Exception ex) { GUILayout.Label(ex.Message, wrap); }
            }
            GUILayout.Label(pickerStatus, wrap);
            GUILayout.EndArea();
            float width = (window.width - 30) / 2;
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && selectedRatio != null;
            if (GUI.Button(new Rect(10, window.height - 42, width, 32), global::KSP.Localization.Localizer.Format("#PartSculptor_Apply")))
            {
                Queue(ApplyTankRatio);
            }

            GUI.enabled = enabled;
            if (GUI.Button(new Rect(20 + width, window.height - 42, width, 32), global::KSP.Localization.Localizer.Format("#PartSculptor_Cancel")) | WindowCloseButton.Draw(window))
            {
                Queue(CancelPicker);
            }
        }
        internal void DrawPicker(Rect window, GUIStyle wrap)
        {
            if (ratioSetup != null)
            {
                DrawRatioPicker(window, wrap);
                return;
            }
            GUILayout.BeginArea(new Rect(12, 27, window.width - 24, window.height - 82));
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Select_desired_resources_"), wrap);
            GUILayout.BeginHorizontal();
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Search"), GUILayout.Width(80));
            string next = GUILayout.TextField(filter);
            GUILayout.EndHorizontal();
            if (next != filter)
            {
                Queue(() => { filter = next; pickerScroll = Vector2.zero; });
            }

            GUILayout.Label(selected.Count + " selected");
            GUILayout.Label(pickerStatus, wrap);
            pickerScroll = GUILayout.BeginScrollView(pickerScroll);
            foreach (var r in catalog)
            {
                if (r.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                bool before = selected.Contains(r.Name);
                bool after = GUILayout.Toggle(before, r.Name);
                if (after != before)
                {
                    if (after)
                    {
                        selected.Add(r.Name);
                    }
                    else
                    {
                        selected.Remove(r.Name);
                    }
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            float width = (window.width - 30) / 2;
            if (GUI.Button(new Rect(10, window.height - 42, width, 32), global::KSP.Localization.Localizer.Format("#PartSculptor_WeldIntro_OK")))
            {
                Queue(CommitPicker);
            }

            if (GUI.Button(new Rect(20 + width, window.height - 42, width, 32), global::KSP.Localization.Localizer.Format("#PartSculptor_Cancel")) | WindowCloseButton.Draw(window))
            {
                Queue(CancelPicker);
            }
        }
        private void AddSetup()
        {
            int number = 1;
            while (Setups.Any(x => string.Equals(x.Name, "Tank" + number, StringComparison.OrdinalIgnoreCase)))
            {
                number++;
            }

            Setups.Add(new Setup { Name = "Tank" + number });
            active = Setups.Count - 1;
            capacityStatus = "";
        }
        private void EditCapacity(GeneratedPrimitive geometry, Setup setup, Resource row)
        {
            string control = "PS_GeneratedCapacity_" + active + "_" + row.Name;
            bool focused = GUI.GetNameOfFocusedControl() == control;
            if (!focused || row.CapacityEditText == null)
            {
                row.CapacityEditText = Read(row.Units, row.Name, false).ToString("F1", CultureInfo.InvariantCulture);
            }

            GUI.SetNextControlName(control);
            string next = GUILayout.TextField(row.CapacityEditText, GUILayout.Width(110));
            if (next == row.CapacityEditText)
            {
                return;
            }

            row.CapacityEditText = next;
            double units;
            if (!double.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out units) || double.IsNaN(units) || double.IsInfinity(units) || units < 0)
            {
                return;
            }

            try
            {
                double max = Math.Max(0, SafeBudget(geometry) - UsedVolume(setup, row)) / UnitVolume(row);
                row.Units = Number(Math.Min(units, max));
                if (units > max)
                {
                    row.CapacityEditText = max.ToString("G9", CultureInfo.InvariantCulture);
                    capacityStatus = "Capacity limited to remaining tank space.";
                }
                else
                {
                    capacityStatus = "";
                }
            }
            catch (InvalidOperationException ex) { capacityStatus = ex.Message; }
        }
        internal void Draw(GeneratedPrimitive geometry, GUIStyle wrap, GUIStyle error)
        {
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Resource_fuel_switch_conf"), GUI.skin.box);
            if (!Enabled)
            {
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Add_Resources")))
                {
                    Queue(() => stock = b9 = fs = ifs = true);
                }

                return;
            }
            GUILayout.BeginHorizontal();
            bool nextStock = GUILayout.Toggle(stock, "");
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Normal_resources"));
            GUILayout.FlexibleSpace();
            bool nextB9 = GUILayout.Toggle(b9, "");
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_B9_Part_Switch"));
            GUILayout.FlexibleSpace();
            bool nextFs = GUILayout.Toggle(fs, "");
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Firespitter"));
            GUILayout.FlexibleSpace();
            bool nextIfs = GUILayout.Toggle(ifs, "");
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Interstellar"));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (nextStock != stock || nextB9 != b9 || nextFs != fs || nextIfs != ifs)
            {
                Queue(() => { stock = nextStock; b9 = nextB9; fs = nextFs; ifs = nextIfs; });
            }

            if (HasSwitcher)
            {
                List<string> priority = new List<string>();
                if (b9)
                {
                    priority.Add("B9");
                }

                if (fs)
                {
                    priority.Add("Firespitter");
                }

                if (ifs)
                {
                    priority.Add("Interstellar");
                }

                if (stock)
                {
                    priority.Add("stock fallback");
                }

                GUILayout.Label("Selected switchers can be generated even if not installed. Priority: " + string.Join(" > ", priority.ToArray()) + ".", wrap);
            }
            if (geometry == null || !Positive(geometry.StorageVolume))
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_No_closed_storage_volume_"), error);
            }
            else
            {
                GUILayout.Label(string.Format(CultureInfo.InvariantCulture, "Maximum storage volume: {0:F3} L ({1})", geometry.StorageVolume * 1000, geometry.StorageDescription), wrap);
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Usable_volume"), GUILayout.Width(208));
            Utilization = GUILayout.TextField(Utilization);
            GUILayout.EndHorizontal();
            if (Setups.Count == 0)
            {
                AddSetup();
            }

            active = HasSwitcher ? Math.Max(0, Math.Min(active, Setups.Count - 1)) : 0;
            if (HasSwitcher)
            {
                GUILayout.BeginHorizontal();
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && Setups.Count < 64;
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Add_setup")))
                {
                    Queue(AddSetup);
                }

                GUI.enabled = enabled && Setups.Count > 1;
                if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Remove_setup")))
                {
                    Queue(() => { Setups.RemoveAt(active); active = Math.Max(0, active - 1); capacityStatus = ""; });
                }

                GUI.enabled = enabled;
                GUILayout.EndHorizontal();
            }
            var setup = Setups[active];
            try
            {
                double budget = Budget(geometry), used = UsedVolume(setup);
                GUILayout.Label(string.Format(CultureInfo.InvariantCulture, "Tank limit: {0:N1} L | Used: {1:N1} L | Free: {2:N1} L", budget, used, Math.Max(0, SafeBudget(geometry) - used)), wrap);
                if (used > SafeBudget(geometry))
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Setup_exceeds_capacity_re"), error);
                }
            }
            catch (InvalidOperationException ex) { GUILayout.Label(ex.Message, error); }
            GUILayout.BeginHorizontal();
            if (HasSwitcher)
            {
                GUILayout.BeginVertical(GUILayout.Width(125));
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Setups"));
                setupScroll = GUILayout.BeginScrollView(setupScroll, GUILayout.Height(180));
                for (int i = 0; i < Setups.Count; i++)
                {
                    int index = i;
                    if (GUILayout.Toggle(active == i, Setups[i].Name, GUI.skin.button) && active != i)
                    {
                        Queue(() => { active = index; capacityStatus = ""; GUI.FocusControl(null); });
                    }
                }
                GUILayout.EndScrollView();
                GUILayout.EndVertical();
            }
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            GUILayout.BeginHorizontal();
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Setup_name"), GUILayout.Width(90));
            setup.Name = GUILayout.TextField(setup.Name);
            GUILayout.EndHorizontal();
            if (setup.Resources.Count > 0)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Resource"), GUILayout.ExpandWidth(true));
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Volume_units"), GUILayout.Width(110));
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Fill"), GUILayout.Width(65));
                GUILayout.EndHorizontal();
            }
            foreach (var row in setup.Resources)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(row.Name, GUILayout.ExpandWidth(true));
                EditCapacity(geometry, setup, row);
                row.Fill = GUILayout.TextField(row.Fill, GUILayout.Width(65));
                GUILayout.EndHorizontal();
                if (!row.DefinedVolume)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(row.Name + " L/unit (estimated)", GUILayout.ExpandWidth(true));
                    row.Litres = GUILayout.TextField(row.Litres, GUILayout.Width(110));
                    GUILayout.EndHorizontal();
                }
            }
            if (GUILayout.Button(setup.Resources.Count == 0 ? global::KSP.Localization.Localizer.Format("#PartSculptor_Add_resources") : global::KSP.Localization.Localizer.Format("#PartSculptor_Change_resources")))
            {
                Queue(() => OpenPicker(setup, geometry));
            }

            if (GUILayout.Button(global::KSP.Localization.Localizer.Format("#PartSculptor_Apply_tank_ratio")))
            {
                Queue(() => OpenRatioPicker(setup, geometry));
            }

            if (!RatioScanner.IsReady)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Engine_ratio_scan_unavail"), wrap);
            }

            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            if (capacityStatus.Length > 0)
            {
                GUILayout.Label(capacityStatus, wrap);
            }

            try
            {
                Validate(geometry);
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_All_enabled_setups_fit"), wrap);
            }
            catch (InvalidOperationException ex) { GUILayout.Label(ex.Message, error); }
        }
        private double Budget(GeneratedPrimitive geometry)
        {
            return geometry == null || !Positive(geometry.StorageVolume)
                ? throw new InvalidOperationException("This shape has no closed storage volume.")
                : FuelSwitchMath.GeneratedBudget(geometry.StorageVolume, Read(Utilization, "usable volume percentage (0-100)", true, 100));
        }
        // Reserve the existing rounding guard even for direct resource-unit entries.
        private double SafeBudget(GeneratedPrimitive geometry)
        {
            return Budget(geometry) * 0.99999;
        }
        private static double UnitVolume(Resource r)
        {
            return Read(r.Litres, r.Name + " litres per unit", true);
        }
        private static double UsedVolume(Setup setup, Resource exclude = null)
        {
            double used = 0;
            foreach (var r in setup.Resources)
            {
                if (r != exclude)
                {
                    used += Read(r.Units, r.Name + " capacity", false) * UnitVolume(r);
                }
            }

            return used;
        }
        private static double Capacity(GeneratedPrimitive geometry, Resource r)
        {
            return Read(r.Units, r.Name + " capacity", true);
        }
        private static bool SafeSetupName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.IndexOf("//", StringComparison.Ordinal) < 0 && name.All(c => char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-' || c == '.' || c == '/');
        }
        private static string SetupId(string name)
        {
            return name.Replace("_", "_u").Replace(" ", "_s").Replace("/", "_f");
        }
        private void Validate(GeneratedPrimitive geometry)
        {
            if (!Enabled)
            {
                return;
            }

            double budget = Budget(geometry);
            if (!Positive(budget) || budget < 1e-30 || budget > float.MaxValue)
            {
                throw new InvalidOperationException("Usable volume is outside supported numeric range.");
            }

            if (Setups.Count == 0)
            {
                throw new InvalidOperationException("Add a tank setup.");
            }

            HashSet<string> setupNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < (HasSwitcher ? Setups.Count : 1); ++i)
            {
                var setup = Setups[i];
                string name = setup.Name.Trim();
                if (!SafeSetupName(name) || !setupNames.Add(name))
                {
                    throw new InvalidOperationException("Setup names must be nonempty and unique; use letters, numbers, spaces, underscores, hyphens, periods or single slashes.");
                }

                if (setup.Resources.Count == 0 && (fs || ifs || !b9))
                {
                    throw new InvalidOperationException("Add resources to setup " + name + "." + (b9 ? " Empty setups are supported only when B9 is the sole selected switcher." : ""));
                }

                HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var r in setup.Resources)
                {
                    if (!names.Add(r.Name) || r.Name.IndexOfAny(new[] { ',', ';', '\r', '\n', '{', '}', '=' }) >= 0 || r.Name.Contains("//") || PartResourceLibrary.Instance.GetDefinition(r.Name) == null)
                    {
                        throw new InvalidOperationException("Unsupported or duplicate resource name: " + r.Name);
                    }

                    UnitVolume(r);
                    double capacity = Capacity(geometry, r);
                    if (!Positive(capacity) || capacity > float.MaxValue || capacity < 1e-30 || !Positive(capacity / budget) || capacity / budget > float.MaxValue || capacity / budget < 1e-30)
                    {
                        throw new InvalidOperationException("Resource capacity is outside supported numeric range: " + r.Name);
                    }

                    Read(r.Fill, r.Name + " initial fill (0-100)", false, 100);
                }
                double used = UsedVolume(setup);
                if (used > SafeBudget(geometry) + Math.Max(1e-30, budget * 1e-14))
                {
                    throw new InvalidOperationException("Setup " + name + " exceeds available volume; reduce resource capacities.");
                }
            }
        }
        // The saved config is portable. MM resolves these mutually exclusive nodes
        // on restart. Live editor compilation bypasses MM, so ResolveForLiveCompile
        // applies exactly the same selection using loaded PartModule types.
        internal void Append(ConfigNode cfg, GeneratedPrimitive geometry)
        {
            if (!Enabled)
            {
                return;
            }

            Validate(geometry);
            double budget = Budget(geometry);
            cfg.SetValue("category", "FuelTank", true);
            cfg.SetValue("description", "Procedurally generated resource tank.", true);
            double fuelCost = 0;
            if (stock)
            {
                foreach (var r in Setups[0].Resources)
                {
                    fuelCost += Capacity(geometry, r) * r.UnitCost;
                }
            }

            List<Switcher> requested = new List<Switcher>();
            foreach (var mode in Switchers)
            {
                if (Requested(mode))
                {
                    requested.Add(mode);
                }
            }

            List<string> preceding = new List<string>();
            foreach (var mode in requested)
            {
                string condition = Conditions[(int)mode];
                if (mode == Switcher.B9PartSwitch)
                {
                    condition += ",!CryoTanks";
                }

                foreach (string earlier in preceding)
                {
                    condition += "," + ExcludeSwitcher(earlier);
                }

                var module = cfg.AddNode("MODULE" + Needs + condition + "]");
                module.AddValue("name", Modules[(int)mode]);
                if (mode == Switcher.B9PartSwitch)
                {
                    AppendB9(module, geometry, budget, fuelCost);
                }
                else
                {
                    AppendArraySwitcher(cfg, module, geometry, mode);
                }

                preceding.Add(Conditions[(int)mode]);
            }
            // Normal resources are the optional fallback, just as in FuelSwitchConfigurator.
            string stockNode = preceding.Count == 0 ? "RESOURCE" : "RESOURCE" + Needs + string.Join(",", preceding.Select(ExcludeSwitcher).ToArray()) + "]";
            double cost = Read(cfg.GetValue("cost"), "part cost", false);
            if (stock)
            {
                foreach (var r in Setups[0].Resources)
                {
                    double capacity = Capacity(geometry, r);
                    var resource = cfg.AddNode(stockNode);
                    resource.AddValue("name", r.Name);
                    resource.AddValue("maxAmount", Number(capacity));
                    resource.AddValue("amount", Number(capacity * Read(r.Fill, "initial fill", false, 100) / 100));
                }
            }

            cfg.SetValue("cost", Number(cost + fuelCost), true);
        }
        private void AppendB9(ConfigNode module, GeneratedPrimitive geometry, double budget, double stockFuelCost)
        {
            module.AddValue("moduleID", "PartSculptorFuel");
            module.AddValue("switcherDescription", "Tank setup");
            module.AddValue("baseVolume", Number(budget));
            module.AddValue("switchInFlight", "false");
            module.AddValue("affectDragCubes", "false");
            module.AddValue("affectFARVoxels", "false");
            for (int i = 0; i < Setups.Count; ++i)
            {
                var subtype = module.AddNode("SUBTYPE");
                subtype.AddValue("name", SetupId(Setups[i].Name.Trim()));
                subtype.AddValue("title", Setups[i].Name.Trim());
                subtype.AddValue("tankType", "Structural");
                subtype.AddValue("defaultSubtypePriority", i == 0 ? "1" : "0");
                subtype.AddValue("addedCost", Number(-stockFuelCost));
                foreach (var r in Setups[i].Resources)
                {
                    var res = subtype.AddNode("RESOURCE");
                    res.AddValue("name", r.Name);
                    res.AddValue("unitsPerVolume", Number(Capacity(geometry, r) / budget));
                    res.AddValue("percentFilled", Number(Read(r.Fill, "initial fill", false, 100)));
                }
            }
        }
        private void AppendArraySwitcher(ConfigNode cfg, ConfigNode module, GeneratedPrimitive geometry, Switcher mode)
        {
            List<string> names = new List<string>();
            List<string> amounts = new List<string>();
            List<string> initial = new List<string>();
            List<string> titles = new List<string>();
            List<string> zeros = new List<string>();
            foreach (var setup in Setups)
            {
                List<string> n = new List<string>();
                List<string> a = new List<string>();
                List<string> f = new List<string>();
                foreach (var r in setup.Resources)
                {
                    double capacity = Capacity(geometry, r), fill = Read(r.Fill, "initial fill", false, 100) / 100;
                    n.Add(r.Name);
                    a.Add(Number(capacity));
                    f.Add(Number(capacity * fill));
                }
                names.Add(string.Join(",", n.ToArray()));
                amounts.Add(string.Join(",", a.ToArray()));
                initial.Add(string.Join(",", f.ToArray()));
                titles.Add(setup.Name.Trim());
                zeros.Add("0");
            }
            module.AddValue("resourceNames", string.Join(";", names.ToArray()));
            module.AddValue("resourceAmounts", string.Join(";", amounts.ToArray()));
            module.AddValue("initialResourceAmounts", string.Join(";", initial.ToArray()));
            module.AddValue("basePartMass", cfg.GetValue("mass"));
            module.AddValue("tankMass", string.Join(";", zeros.ToArray()));
            module.AddValue("hasGUI", "true");
            module.AddValue("availableInEditor", "true");
            module.AddValue("availableInFlight", "false");
            if (mode == Switcher.Firespitter)
            {
                module.AddValue("tankGuiNames", string.Join(";", titles.ToArray()));
            }

            if (mode == Switcher.InterstellarFuelSwitch)
            {
                module.AddValue("tankSwitchNames", string.Join(";", titles.ToArray()));
                module.AddValue("resourceGui", string.Join(";", titles.ToArray()));
                module.AddValue("overrideMassWithTankDividers", "false");
            }
        }
        private static string BaseName(string name)
        {
            int index = name.IndexOf(':');
            return index < 0 ? name : name.Substring(0, index);
        }
        private static bool Managed(ConfigNode node)
        {
            string kind = BaseName(node.name);
            if (kind == "RESOURCE")
            {
                return true;
            }

            if (kind != "MODULE")
            {
                return false;
            }

            string name = node.GetValue("name");
            return Array.IndexOf(Modules, name) > 0 || name == "ModuleFuelTanks";
        }
        internal static void ResolveForLiveCompile(ConfigNode cfg)
        {
            Dictionary<string, bool> availability = new Dictionary<string, bool>(StringComparer.Ordinal);
            List<ConfigNode> conditional = new List<ConfigNode>();
            foreach (ConfigNode node in cfg.nodes)
            {
                if (Managed(node) && node.name.IndexOf(Needs, StringComparison.Ordinal) >= 0)
                {
                    conditional.Add(node);
                }
            }

            HashSet<string> removed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in conditional)
            {
                if (removed.Add(node.name))
                {
                    cfg.RemoveNodes(node.name);
                }
            }

            foreach (var node in conditional)
            {
                int start = node.name.IndexOf(Needs, StringComparison.Ordinal) + Needs.Length;
                string[] terms = node.name.Substring(start, node.name.Length - start - 1).Split(',');
                bool keep = true;
                foreach (string clause in terms)
                {
                    bool matched = false;
                    foreach (string term in clause.Split('|'))
                    {
                        bool negated = term.StartsWith("!", StringComparison.Ordinal);
                        string id = negated ? term.Substring(1) : term;
                        bool installed;
                        if (!availability.TryGetValue(id, out installed))
                        {
                            int index = Array.IndexOf(Conditions, id);
                            installed = id == "CryoTanks" ? CryoTanksInstalled() : index > 0 && Installed((Switcher)index);
                            availability[id] = installed;
                        }
                        if (installed != negated)
                        {
                            matched = true;
                            break;
                        }
                    }
                    if (!matched)
                    {
                        keep = false;
                        break;
                    }
                }
                if (keep)
                {
                    node.name = BaseName(node.name);
                    cfg.AddNode(node);
                }
            }
        }
        private static void Fingerprint(StringBuilder sb, ConfigNode node)
        {
            sb.Append(node.name).Append('{');
            foreach (ConfigNode.Value v in node.values)
            {
                sb.Append(v.name).Append('=').Append(v.value).Append('\n');
            }

            foreach (ConfigNode child in node.nodes)
            {
                Fingerprint(sb, child);
            }

            sb.Append('}');
        }
        private static string ManagedConfig(string text)
        {
            ConfigNode root = ConfigNode.Parse(text);
            var cfg = root.name == "PART" ? root : root.GetNode("PART");
            StringBuilder sb = new StringBuilder();
            foreach (ConfigNode node in cfg.nodes)
            {
                if (Managed(node))
                {
                    Fingerprint(sb, node);
                }
            }

            return sb.ToString();
        }
        internal void ValidatePreview(string edited, string baseline)
        {
            if (Enabled && ManagedConfig(edited) != ManagedConfig(baseline))
            {
                throw new InvalidOperationException("Change fuel switchers and resources in the resource configuration section, not in the CFG preview. This keeps every setup within the volume limit.");
            }
        }
    }
}
