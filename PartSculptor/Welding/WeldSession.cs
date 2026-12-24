using System;
using System.Collections.Generic;

using UnityEngine;

namespace PartSculptor
{
    internal sealed class WeldSession
    {
        private Part referencePart;
        internal Part ReferencePart
        {
            get
            {
                return referencePart;
            }
            set
            {
                if (ReferenceEquals(referencePart, value))
                {
                    return;
                }

                referencePart = value;
                Invalidate();
            }
        }
        internal readonly List<Part> Candidates = new List<Part>();
        internal readonly HashSet<Part> SelectedParts = new HashSet<Part>();
        private readonly Dictionary<Part, int> sourceIds = new Dictionary<Part, int>();

        // Refreshing the visible candidate list must not recycle a source ID.
        internal void AddCandidate(Part part)
        {
            if (!ReferenceEquals(part, null))
            {
                RegisterSource(part);
            }

            Candidates.Add(part);
        }

        internal int RegisterSource(Part part)
        {
            if (ReferenceEquals(part, null))
            {
                throw new ArgumentNullException(nameof(part));
            }

            if (!sourceIds.ContainsKey(part))
            {
                sourceIds.Add(part, sourceIds.Count + 1);
            }

            return sourceIds[part];
        }

        internal int SourceId(Part part, int fallback = 0)
        {
            int id;
            return !ReferenceEquals(part, null) && sourceIds.TryGetValue(part, out id) ? id : fallback;
        }

        internal string PartName = "", PartTitle = "", Description = "";
        internal bool UseOriginalConfig = true;
        internal bool SaveAsSubassembly, RemoveFunctionality, KeepIVAAndCrew;
        internal bool FreezeSolarPanels, SumInventories;
        internal bool IncludeSolarForShow;
        internal bool? IncludeSeparators;
        internal bool? IncludeCompoundParts;
        internal bool KeepSeparators => IncludeSeparators == true;
        internal Collider SelectedHatch;
        internal bool OmitInterior;
        internal Part InteriorSource;
        internal int InteriorIndex;

        internal readonly HashSet<string> IgnoredModules = new HashSet<string>(StringComparer.Ordinal);
        internal readonly WeldInstanceIgnores IgnoredInstances =
            new WeldInstanceIgnores();
        internal readonly WeldInstanceIgnores Exclusions;

        internal WeldSession()
        {
            Exclusions = WeldInstanceIgnores.Combine(IgnoredInstances, IgnoredModules);
        }

        // Opening the active editor session and resetting all options use the
        // same configured defaults. No selected parts, IDs or edits are changed here.
        internal void ApplyDefaults(bool requiresPatchedConfig = false)
        {
            WeldSettings.ApplySessionDefaults(this, requiresPatchedConfig);
        }

        internal string FuelSwitchConfig, FuelBasis, EditedConfig, EditBaseline;
        internal int SavedRevision;
        internal bool ReportSources = true, ReportWarnings = true, ReportComments = true;
        internal bool LogDetails, LogRcs, LogAnimations, LogSolar, LogColliders;

        internal readonly WeldConfigCache Configs = new WeldConfigCache();
        internal WeldPlan Plan;
        internal int Revision
        {
            get; private set;
        }

        private WeldLiveState previous, sample = new WeldLiveState();

        internal bool RefreshLiveState()
        {
            sample.Capture(this);
            bool changed = previous != null && !sample.Matches(previous);
            var spare = previous;
            previous = sample;
            sample = spare ?? new WeldLiveState();
            if (changed)
            {
                Invalidate();
            }

            return changed;
        }

        internal WeldPlan GetPlan(bool forceRefresh = false)
        {
            // A forced recheck must not make saved edits stale by itself.
            // An explicit recheck must also catch files replaced with identical metadata.
            if (forceRefresh)
            {
                Configs.Clear();
            }

            if (forceRefresh || Plan == null || Plan.SessionRevision != Revision || Plan.State == WeldPlanState.Stale)
            {
                Plan = WeldPlanBuilder.Build(this);
            }

            return Plan;
        }

        // A rejected fuel setup must leave the cached plan and saved edits intact.
        internal void ValidateFuelCandidate(string blocks, string basis)
        {
            var savedPlan = Plan;
            string savedBlocks = FuelSwitchConfig, savedBasis = FuelBasis;
            try
            {
                FuelSwitchConfig = blocks;
                FuelBasis = basis;
                var candidate = WeldPlanBuilder.Build(this);
                if (!candidate.CanExport || candidate.FuelBasis != basis)
                {
                    throw new InvalidOperationException(candidate.BuildDiagnostics.Find(d => d.Severity == WeldSeverity.Error)?.Message
                        ?? "Weld changed during fuel editing. Reopen Fuel Switch Configurator.");
                }
            }
            finally
            {
                Plan = savedPlan;
                FuelSwitchConfig = savedBlocks;
                FuelBasis = savedBasis;
            }
        }

        internal void Invalidate()
        {
            Revision++;
            if (Plan != null)
            {
                Plan.State = WeldPlanState.Stale;
            }
        }
    }
}
