using System;
using System.Globalization;
using System.IO;

using static PartSculptor.RegisterToolbar;

namespace PartSculptor
{
    // Global welding policy, read once after the patched database is ready.
    internal static class WeldSettings
    {
        private static bool loaded;
        private static int minimumParts = 2;
        private static bool requirePatchedConfigForReStock = true, warnReStock = true, warnFreeIVA = true;

        private static bool warnModuleNotices = true, warnUnsupportedModules = true, warnUnmappedModules = true,
            warnFilteredModules = true, warnOriginalConfig = true, warnCrewAndIVA = true;
        private static bool requireIntroAcknowledgment = true, allowDebugIntroBypass = true,
            requireWarningAcknowledgment = true, confirmExcludedParts = true;

        // Preferences for a new weld, not compatibility overrides. The same
        // profile is used by both reset actions so customized defaults stay consistent.
        private static string defaultConfigSource = "Original", defaultDestination = "Catalog",
            defaultFunctionality = "Retain", defaultInventory = "Rule",
            defaultSeparators = "Ask", defaultCompoundParts = "Ask";
        private static bool defaultFreezeSolarPanels, defaultOmitInterior;
        private static bool defaultReportSources = true, defaultReportWarnings = true, defaultReportComments = true;
        private static bool defaultLogDetails, defaultLogRcs, defaultLogAnimations, defaultLogSolar, defaultLogColliders;

        internal static bool DefaultFreezeSolarPanels
        {
            get
            {
                Load();
                return defaultFreezeSolarPanels && WeldRules.AllowSolarFreeze;
            }
        }

        private static bool? PartChoice(string choice)
        {
            return choice == "Ask" ? (bool?)null : choice == "Include";
        }

        internal static void ApplySessionDefaults(WeldSession session, bool requiresPatchedConfig = false)
        {
            Load();
            session.UseOriginalConfig = defaultConfigSource == "Original" && !requiresPatchedConfig;
            session.SaveAsSubassembly = defaultDestination == "Subassembly";
            session.RemoveFunctionality = defaultFunctionality != "Retain";
            session.KeepIVAAndCrew = defaultFunctionality == "RemoveKeepCrew";
            session.OmitInterior = defaultOmitInterior;
            session.FreezeSolarPanels = DefaultFreezeSolarPanels;
            session.IncludeSolarForShow = false;
            // Rule preserves legacy Inventory action and handler-option precedence.
            session.SumInventories = defaultInventory == "Merge" ||
                (defaultInventory == "Rule" && WeldRules.MergeInventory);
            session.IncludeSeparators = PartChoice(defaultSeparators);
            session.IncludeCompoundParts = PartChoice(defaultCompoundParts);
            ApplyAdvancedDefaults(session);
        }

        internal static void ApplyAdvancedDefaults(WeldSession session)
        {
            Load();
            session.ReportSources = defaultReportSources;
            session.ReportWarnings = defaultReportWarnings;
            session.ReportComments = defaultReportComments;
            session.LogDetails = defaultLogDetails;
            session.LogRcs = defaultLogRcs;
            session.LogAnimations = defaultLogAnimations;
            session.LogSolar = defaultLogSolar;
            session.LogColliders = defaultLogColliders;
        }

        internal static bool MatchesAdvancedDefaults(WeldSession session)
        {
            Load();
            return session.ReportSources == defaultReportSources &&
                session.ReportWarnings == defaultReportWarnings &&
                session.ReportComments == defaultReportComments &&
                session.LogDetails == defaultLogDetails &&
                session.LogRcs == defaultLogRcs &&
                session.LogAnimations == defaultLogAnimations &&
                session.LogSolar == defaultLogSolar &&
                session.LogColliders == defaultLogColliders;
        }

        internal static bool WarnModuleNotices
        {
            get
            {
                Load();
                return warnModuleNotices;
            }
        }
        internal static bool WarnUnsupportedModules
        {
            get
            {
                Load();
                return warnUnsupportedModules;
            }
        }
        internal static bool WarnUnmappedModules
        {
            get
            {
                Load();
                return warnUnmappedModules;
            }
        }
        internal static bool WarnFilteredModules
        {
            get
            {
                Load();
                return warnFilteredModules;
            }
        }
        internal static bool WarnOriginalConfig
        {
            get
            {
                Load();
                return warnOriginalConfig;
            }
        }
        internal static bool WarnCrewAndIVA
        {
            get
            {
                Load();
                return warnCrewAndIVA;
            }
        }
        internal static bool RequireIntroAcknowledgment
        {
            get
            {
                Load();
                return requireIntroAcknowledgment;
            }
        }
        internal static bool AllowDebugIntroBypass
        {
            get
            {
                Load();
                return allowDebugIntroBypass;
            }
        }
        internal static bool RequireWarningAcknowledgment
        {
            get
            {
                Load();
                return requireWarningAcknowledgment;
            }
        }
        internal static bool ConfirmExcludedParts
        {
            get
            {
                Load();
                return confirmExcludedParts;
            }
        }

        // Warning display is separate from functional/structural checks.
        // Feature detection remains available to the acknowledgment logic.
        internal static WeldFeatures VisibleWarningFeatures(WeldFeatures features)
        {
            if (!WarnModuleNotices)
            {
                features &= ~(WeldFeatures.ConfigModules | WeldFeatures.RuntimeModules | WeldFeatures.GlowStrip);
            }
            else if (!WarnUnmappedModules)
            {
                features &= ~WeldFeatures.RuntimeModules;
            }

            if (!WarnCrewAndIVA)
            {
                features &= ~(WeldFeatures.Crew | WeldFeatures.IVA);
            }

            return features;
        }

        internal static bool NeedsWarningAcknowledgment(bool useOriginalConfig, WeldFeatures features,
            string moduleWarnings, string experimentalWarnings)
        {
            return RequireWarningAcknowledgment && (useOriginalConfig || features != WeldFeatures.None ||
                !string.IsNullOrEmpty(moduleWarnings) || !string.IsNullOrEmpty(experimentalWarnings));
        }

        internal static bool HasIntroAcknowledgment(bool sessionAcknowledged)
        {
            if (!RequireIntroAcknowledgment || sessionAcknowledged)
            {
                return true;
            }
            // Check the marker on demand: removing it restores the notice
            // unless the player actually acknowledged it during this session.
            return AllowDebugIntroBypass && File.Exists(Path.Combine(
                Path.Combine(KSPUtil.ApplicationRootPath, "GameData/PartSculptor"), "debug.txt"));
        }

        internal static bool NeedsExcludedPartConfirmation(int omittedCount) => ConfirmExcludedParts && omittedCount > 0;

        internal static int MinimumParts
        {
            get
            {
                Load();
                return minimumParts;
            }
        }
        internal static bool RequirePatchedConfigForReStock
        {
            get
            {
                Load();
                return requirePatchedConfigForReStock;
            }
        }
        internal static bool WarnReStock
        {
            get
            {
                Load();
                return warnReStock;
            }
        }
        internal static bool WarnFreeIVA
        {
            get
            {
                Load();
                return warnFreeIVA;
            }
        }

        private static void Load()
        {
            if (loaded || GameDatabase.Instance == null || !GameDatabase.Instance.IsReady())
            {
                return;
            }

            foreach (var node in GameDatabase.Instance.GetConfigNodes("PARTSCULPTOR_WELD_SETTINGS"))
            {
                if (node.HasValue("minimumParts"))
                {
                    int value;
                    if (node.GetValues("minimumParts").Length == 1 && int.TryParse(node.GetValue("minimumParts"), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= 2)
                    {
                        minimumParts = value;
                    }
                    else
                    {
                        Invalid("minimumParts");
                    }
                }
                requirePatchedConfigForReStock = ReadBool(node, "requirePatchedConfigForReStock", requirePatchedConfigForReStock);
                warnReStock = ReadBool(node, "warnReStock", warnReStock);
                warnFreeIVA = ReadBool(node, "warnFreeIVA", warnFreeIVA);
                warnModuleNotices = ReadBool(node, "warnModuleNotices", warnModuleNotices);
                warnUnsupportedModules = ReadBool(node, "warnUnsupportedModules", warnUnsupportedModules);
                warnUnmappedModules = ReadBool(node, "warnUnmappedModules", warnUnmappedModules);
                warnFilteredModules = ReadBool(node, "warnFilteredModules", warnFilteredModules);
                warnOriginalConfig = ReadBool(node, "warnOriginalConfig", warnOriginalConfig);
                warnCrewAndIVA = ReadBool(node, "warnCrewAndIVA", warnCrewAndIVA);
                requireIntroAcknowledgment = ReadBool(node, "requireIntroAcknowledgment", requireIntroAcknowledgment);
                allowDebugIntroBypass = ReadBool(node, "allowDebugIntroBypass", allowDebugIntroBypass);
                requireWarningAcknowledgment = ReadBool(node, "requireWarningAcknowledgment", requireWarningAcknowledgment);
                confirmExcludedParts = ReadBool(node, "confirmExcludedParts", confirmExcludedParts);

                defaultConfigSource = ReadChoice(node, "defaultConfigSource", defaultConfigSource, "Original", "Patched");
                defaultDestination = ReadChoice(node, "defaultDestination", defaultDestination, "Catalog", "Subassembly");
                defaultFunctionality = ReadChoice(node, "defaultFunctionality", defaultFunctionality, "Retain", "RemoveKeepCrew", "Static");
                defaultInventory = ReadChoice(node, "defaultInventory", defaultInventory, "Rule", "Largest", "Merge");
                defaultSeparators = ReadChoice(node, "defaultSeparators", defaultSeparators, "Ask", "Include", "Exclude");
                defaultCompoundParts = ReadChoice(node, "defaultCompoundParts", defaultCompoundParts, "Ask", "Include", "Exclude");
                defaultFreezeSolarPanels = ReadBool(node, "defaultFreezeSolarPanels", defaultFreezeSolarPanels);
                defaultOmitInterior = ReadBool(node, "defaultOmitInterior", defaultOmitInterior);
                defaultReportSources = ReadBool(node, "defaultReportSources", defaultReportSources);
                defaultReportWarnings = ReadBool(node, "defaultReportWarnings", defaultReportWarnings);
                defaultReportComments = ReadBool(node, "defaultReportComments", defaultReportComments);
                defaultLogDetails = ReadBool(node, "defaultLogDetails", defaultLogDetails);
                defaultLogRcs = ReadBool(node, "defaultLogRcs", defaultLogRcs);
                defaultLogAnimations = ReadBool(node, "defaultLogAnimations", defaultLogAnimations);
                defaultLogSolar = ReadBool(node, "defaultLogSolar", defaultLogSolar);
                defaultLogColliders = ReadBool(node, "defaultLogColliders", defaultLogColliders);
            }
            loaded = true;
        }

        private static string ReadChoice(ConfigNode node, string key, string previous, params string[] allowed)
        {
            if (!node.HasValue(key))
            {
                return previous;
            }

            if (node.GetValues(key).Length == 1)
            {
                string value = (node.GetValue(key) ?? "").Trim();
                foreach (string choice in allowed)
                {
                    if (string.Equals(choice, value, StringComparison.OrdinalIgnoreCase))
                    {
                        return choice;
                    }
                }
            }
            Invalid(key);
            return previous;
        }

        private static bool ReadBool(ConfigNode node, string key, bool previous)
        {
            if (!node.HasValue(key))
            {
                return previous;
            }

            bool value;
            if (node.GetValues(key).Length == 1 && bool.TryParse(node.GetValue(key), out value))
            {
                return value;
            }

            Invalid(key);
            return previous;
        }

        private static void Invalid(string key)
        {
            Log.Warning("PartSculptor: Invalid global weld setting " + key + "; keeping previous value.");
        }
    }
}
