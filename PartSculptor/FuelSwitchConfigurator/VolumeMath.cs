using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using RatioScanner = global::EngineRatioScanner.EngineRatioScanner;

namespace PartSculptor.FuelSwitchConfigurator
{
    public partial class EditorWindow
    {
        // Tank geometry, resource-volume lookup, capacity limits and proportional scaling.
        private sealed class VolumeMath
        {
            private readonly EditorWindow editor;
            public VolumeMath(EditorWindow editor)
            {
                this.editor = editor;
            }

            private readonly Dictionary<string, double> litersPerUnit = new Dictionary<string, double>(StringComparer.Ordinal);
            public Dictionary<string, double> CaptureResourceVolumes()
            {
                return new Dictionary<string, double>(litersPerUnit);
            }

            public void RestoreResourceVolumes(Dictionary<string, double> entries)
            {
                litersPerUnit.Clear();
                foreach (var entry in entries)
                {
                    litersPerUnit[entry.Key] = entry.Value;
                }
            }

            public double EffectiveTankVolume
            {
                get
                {
                    if (editor.manualVolume > 0)
                    {
                        return editor.manualVolume;
                    }
                    // Legacy shape overrides are retained only for offline saved snapshots.
                    if (editor.part == null && editor.geometryOverride)
                    {
                        double selected = GeometryLiters(editor.volumeShape, editor.geometryWidth, editor.geometryHeight, editor.geometryLength) * editor.utilization;
                        double cap = editor.imported != null || editor.partVolumeLiters <= 0 ? editor.tankVolumeLiters : editor.originalVolumeCap;
                        return cap > 0 ? Math.Min(selected, cap) : selected;
                    }
                    // Imported nominal limits and geometry-unavailable fallbacks are authoritative.
                    if (editor.imported != null || editor.partVolumeLiters <= 0 || editor.utilization == DefaultUtilization)
                    {
                        return editor.tankVolumeLiters;
                    }

                    double estimate = editor.partVolumeLiters * editor.utilization;
                    return editor.originalVolumeCap > 0 ? Math.Min(estimate, editor.originalVolumeCap) : estimate;
                }
            }

            public static double GeometryLiters(VolumeShape shape, double width, double height, double length)
            {
                if (!(width > 0) || !(height > 0) || !(length > 0) ||
                    double.IsInfinity(width) || double.IsInfinity(height) || double.IsInfinity(length))
                {
                    throw new Exception("Geometry dimensions must be positive finite meters.");
                }

                double result;
                switch (shape)
                {
                    case VolumeShape.Box:
                        result = 1000.0 * width * height * length;
                        break;
                    case VolumeShape.Cylinder:
                        result = 1000.0 * Math.PI / 4.0 * width * length * height;
                        break;
                    case VolumeShape.Sphere:
                        result = 1000.0 * Math.PI / 6.0 * width * width * width;
                        break;
                    default:
                        throw new Exception("Unknown volume shape.");
                }
                return !(result > 0) || double.IsInfinity(result) ? throw new Exception("Invalid geometry volume.") : result;
            }

            internal const string MeasuringMessage = "Calculating shared PartSculptor model volume...";

            internal const string WeldedCapacityMessage = "Welded fuel capacity: existing resource setup (no model measurement).";

            private bool IsWeldedPart => editor.weldedMode || (editor.part != null && editor.part.FindModuleImplementing<Welded>() != null);

            public bool UsesWeldedFuelVolume => IsWeldedPart && PositiveFinite(editor.originalVolumeCap) && editor.partVolumeLiters <= 0;

            public void CalculatePartVolume()
            {
                editor.partVolumeLiters = editor.tankVolumeLiters = 0;
                double existing = 0;
                foreach (var setup in editor.setups)
                {
                    existing = Math.Max(existing, UsedVolume(setup));
                }
                // Welded geometry can include engines and structural parts. The imported
                // switcher setups (or live stock resource maxima) describe its usable tank.
                // Capture this once before the editor clears or changes any setup.
                if (IsWeldedPart && PositiveFinite(existing))
                {
                    editor.originalVolumeCap = editor.tankVolumeLiters = existing;
                    editor.volumeProblem = WeldedCapacityMessage;
                    return;
                }
                if (!IsWeldedPart && editor.part.partInfo.partPrefab != null)
                {
                    double prefabCapacity = 0;
                    foreach (var resource in editor.part.partInfo.partPrefab.Resources)
                    {
                        prefabCapacity += resource.maxAmount * ResourceVolume(resource.resourceName);
                    }

                    existing = Math.Max(existing, prefabCapacity);
                }
                editor.originalVolumeCap = existing;
                editor.tankVolumeLiters = existing;
                editor.volumeProblem = MeasuringMessage;
                RefreshMeasuredVolume();
            }

            public void RefreshMeasuredVolume()
            {
                if (editor.part == null || editor.externalImport || editor.loadedGeneratedPath != null || UsesWeldedFuelVolume)
                {
                    return;
                }

                var module = editor.part.FindModuleImplementing<ModulePartSculptor>();
                double cubicMetres;
                string description;
                if (module == null)
                {
                    editor.volumeProblem = "PartSculptor model volume unavailable; using existing capacity if available.";
                    return;
                }
                if (!module.TryGetMeasuredPartVolume(out cubicMetres, out description))
                {
                    return;
                }

                double liters = cubicMetres * 1000.0;
                double previous = editor.partVolumeLiters;
                editor.partVolumeLiters = liters;
                // Existing switcher capacities remain authoritative for imported definitions.
                if (editor.imported == null)
                {
                    double estimate = liters * editor.utilization;
                    editor.tankVolumeLiters = liters > 0 ?
                        (editor.originalVolumeCap > 0 ? Math.Min(estimate, editor.originalVolumeCap) : estimate) : editor.originalVolumeCap;
                }
                editor.volumeProblem = liters > 0 ? "Shared model volume: " + description :
                    "PartSculptor model volume unavailable; using existing capacity if available.";
                if (previous != liters)
                {
                    editor.preview = "";
                    editor.previewSections.Clear();
                }
            }

            public void LoadResourceVolumes()
            {
                litersPerUnit.Clear();
                foreach (var node in GameDatabase.Instance.GetConfigNodes("RESOURCE_DEFINITION"))
                {
                    string name = node.GetValue("name");
                    double volume;
                    if (!string.IsNullOrEmpty(name) && double.TryParse(node.GetValue("volume"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out volume) && volume > 0 && !double.IsInfinity(volume))
                    {
                        litersPerUnit[name] = volume;
                    }
                }
            }

            public double ResourceVolume(string name)
            {
                double volume;
                if (litersPerUnit.TryGetValue(name, out volume))
                {
                    return volume;
                }

                switch (name)
                {
                    case "LiquidFuel":
                    case "Oxidizer":
                    case "MonoPropellant":
                    case "SolidFuel":
                    case "Ore":
                        return 5;
                    default:
                        return 1;
                }
            }

            public double UsedVolume(Setup setup, Fuel exclude = null)
            {
                double used = 0;
                foreach (var fuel in setup.Fuels)
                {
                    if (fuel == exclude)
                    {
                        continue;
                    }

                    double units = Parse(fuel.Capacity);
                    if (units < 0)
                    {
                        throw new Exception("Negative resource capacity.");
                    }

                    used += units * ResourceVolume(fuel.Name);
                }
                return used;
            }

            public double SetupLimit(Setup setup)
            {
                return editor.manualVolume > 0
                    ? editor.manualVolume
                    : (editor.EditB9 || editor.RestrictedOutput) && setup != null && setup.OriginalCapacityLiters > 0
                    ? (editor.part == null && editor.geometryOverride ? Math.Min(setup.OriginalCapacityLiters, EffectiveTankVolume) : setup.OriginalCapacityLiters) : EffectiveTankVolume;
            }

            public double MaxUnits(Setup setup, Fuel fuel)
            {
                return Math.Max(0, SetupLimit(setup) - UsedVolume(setup, fuel)) / ResourceVolume(fuel.Name);
            }

            // Calculate all new amounts before committing, so errors cannot partially change a setup.
            public bool ScaleCapacities(Setup setup, double factor, bool clamp)
            {
                try
                {
                    double used = UsedVolume(setup), limit = SetupLimit(setup);
                    if (!(used > 0) || !(limit > 0) || !(factor > 0) || double.IsInfinity(factor))
                    {
                        throw new Exception("Positive capacities, tank volume and multiplier are required.");
                    }

                    double maximum = limit / used;
                    bool limited = factor > maximum;
                    if (limited && !clamp)
                    {
                        throw new Exception("Multiplier exceeds available tank volume.");
                    }

                    factor = Math.Min(factor, maximum);
                    double[] values = setup.Fuels.Select(f => Parse(f.Capacity) * factor).ToArray();
                    if (values.Any(v => !(v > 0) || double.IsInfinity(v)))
                    {
                        throw new Exception("Invalid scaled capacity.");
                    }

                    double total = values.Select((v, i) => v * ResourceVolume(setup.Fuels[i].Name)).Sum();
                    if (total > limit + Math.Max(1e-9, limit * 1e-10))
                    {
                        throw new Exception("Scaled capacities exceed tank volume.");
                    }

                    for (int i = 0; i < values.Length; i++)
                    {
                        setup.Fuels[i].Capacity = Fmt(values[i]);
                        setup.Fuels[i].CapacityEditText = null;
                    }
                    editor.SetStatus(limited ? "Capacities limited proportionally to available tank volume." : "Capacities scaled.", limited);
                    return true;
                }
                catch (Exception e) { editor.SetStatus(e.Message, true); return false; }
            }

            // Retain existing resource objects and their exact capacities; allocate only new entries.
            public bool TryAllocateResources(Setup target, HashSet<string> selected, string[] available, out List<Fuel> resources)
            {
                Setup proposed = new Setup();
                proposed.Fuels.AddRange(target.Fuels.Where(x => selected.Contains(x.Name)));
                string[] added = available.Where(name => selected.Contains(name) &&
                    !proposed.Fuels.Any(x => x.Name == name)).ToArray();
                double free = SetupLimit(target) - UsedVolume(proposed);
                resources = null;
                if (added.Length > 0 && !(free > 0))
                {
                    return false;
                }

                foreach (string name in added)
                {
                    double units = Math.Min(100, free / added.Length / ResourceVolume(name));
                    proposed.Fuels.Add(new Fuel(name, Fmt(units)));
                }
                resources = proposed.Fuels;
                return true;
            }

            public double MixtureVolume(RatioScanner.TankMixture mixture)
            {
                return mixture.Resources.Sum(r => r.FuelRatio * ResourceVolume(r.Name));
            }

            public List<Fuel> BuildRatioResources(RatioScanner.TankMixture mixture, Setup target)
            {
                // Use the same volume definitions as the editor's capacity validator.
                double total = MixtureVolume(mixture);
                if (!(total > 0) || double.IsInfinity(total))
                {
                    throw new Exception("Invalid mixture volume.");
                }

                Setup proposed = new Setup();
                foreach (var resource in mixture.Resources)
                {
                    if (PartResourceLibrary.Instance.GetDefinition(resource.Name) == null)
                    {
                        throw new Exception("Unknown resource: " + resource.Name);
                    }

                    double units = SetupLimit(target) * (resource.FuelRatio / total);
                    if (!(units > 0) || double.IsInfinity(units))
                    {
                        throw new Exception("Invalid resource capacity.");
                    }

                    proposed.Fuels.Add(new Fuel(resource.Name, Fmt(units), "100"));
                }
                if (UsedVolume(proposed) > SetupLimit(target))
                {
                    double factor = SetupLimit(target) / UsedVolume(proposed) * (1 - 1e-14);
                    foreach (var fuel in proposed.Fuels)
                    {
                        fuel.Capacity = Fmt(Parse(fuel.Capacity) * factor);
                    }
                }
                return UsedVolume(proposed) > SetupLimit(target) ? throw new Exception("Mixture exceeds tank capacity.") : proposed.Fuels;
            }

            public List<Fuel> ScalePreset(PresetSetup source, Setup target)
            {
                double limit = SetupLimit(target);
                if (source.fuels.Length == 0)
                {
                    return editor.fs || editor.ifs ? throw new Exception("Empty setups are not supported by Firespitter or IFS.") : new List<Fuel>();
                }
                if (!PositiveFinite(limit))
                {
                    throw new Exception("No usable destination tank volume.");
                }

                foreach (var f in source.fuels)
                {
                    if (PartResourceLibrary.Instance.GetDefinition(f.name) == null)
                    {
                        throw new Exception("Missing resource: " + f.name);
                    }
                }

                double volume = source.fuels.Sum(f => f.weight * ResourceVolume(f.name));
                if (!PositiveFinite(volume))
                {
                    throw new Exception("Invalid preset volume.");
                }

                List<Fuel> result = source.fuels.Select(f => new Fuel(f.name, Fmt(limit * (f.weight / volume)), Fmt(f.fill))).ToList();
                return result.Any(f => !PositiveFinite(Parse(f.Capacity))) || UsedVolume(new Setup { Fuels = result }) > limit + Math.Max(1e-9, limit * 1e-10)
                    ? throw new Exception("Scaled preset exceeds tank capacity or has an invalid resource amount.")
                    : result;
            }
        }
    }
}
