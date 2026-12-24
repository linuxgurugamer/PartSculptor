using System;
using System.Collections.Generic;

using UnityEngine;

namespace PartSculptor
{
    // Fresh welded PART, with optional retention of configured functionality.
    // The native model is mostly a static snapshot; supported generic transform clips are experimental.
    internal sealed class WeldSource
    {
        internal Part Part;
        internal Transform Model;
        internal FaceMorphSupport Morph;
        internal Vector3 Position;
        internal Quaternion Rotation;
        internal double Mass, DryCost;
        internal ConfigNode Config;
        // Keep the chosen source's original slots before ignored modules are removed.
        internal ConfigNode[] OriginalModuleSlots;
        internal ConfigNode[] WorkingModuleSlots;
        internal ConfigNode InputConfig;
        internal bool RequiresPatchedConfig;
        internal string ActiveVariant;
        internal Renderer[] ActiveRenderers;
        internal float InitialMass;
        internal double InitialDryCost;
        internal WeldInstanceIgnores InstanceIgnores;
        internal readonly HashSet<string> OrphanedDrivers = new HashSet<string>(StringComparer.Ordinal);
        internal readonly HashSet<string> ExcludedSlots = new HashSet<string>(StringComparer.Ordinal);
        internal readonly Dictionary<ConfigNode, WeldEngineModuleGroup> MergeProviders = new Dictionary<ConfigNode, WeldEngineModuleGroup>();
        internal readonly Dictionary<string, ConfigNode> InstanceModules = new Dictionary<string, ConfigNode>(StringComparer.Ordinal);
        internal readonly Dictionary<ConfigNode, string> DockingAnimationProviders = new Dictionary<ConfigNode, string>();
        internal readonly HashSet<ConfigNode> FixedAirlockCrewModules = new HashSet<ConfigNode>();
        internal string OriginalPath, OriginalText, OriginalReadError;
        internal bool UseOriginalConfig;
        internal bool CompoundVisualOnly;
        internal bool KeepIVAAndCrew, RemoveWheelModules;
        internal readonly HashSet<ConfigNode> RemovedWheelModules = new HashSet<ConfigNode>();
        // ConfigNodes may be shared by repeated source parts; track decisions per instance.
        internal readonly HashSet<ConfigNode> DuplicateEngineModules = new HashSet<ConfigNode>();
        internal readonly Dictionary<ConfigNode, int> EngineModuleCopies = new Dictionary<ConfigNode, int>();
        internal readonly Dictionary<ConfigNode, double> EngineHeatTotals = new Dictionary<ConfigNode, double>();
        internal readonly Dictionary<ConfigNode, WeldEngineModuleGroup> DuplicateEngineProviders = new Dictionary<ConfigNode, WeldEngineModuleGroup>();
        internal readonly Dictionary<ConfigNode, int> WeldEngineIndices = new Dictionary<ConfigNode, int>();
        internal readonly Dictionary<ConfigNode, int> ThrustProviderIndices = new Dictionary<ConfigNode, int>();
        internal readonly List<string> ThrustProviderWarnings = new List<string>();
        internal readonly HashSet<ConfigNode> MergedModules = new HashSet<ConfigNode>();
        // Merged B9 modules still contribute through the combined runtime switcher.
        internal readonly HashSet<ConfigNode> MergedB9Modules = new HashSet<ConfigNode>();
        internal readonly Dictionary<ConfigNode, ConfigNode> MergedDefinitions = new Dictionary<ConfigNode, ConfigNode>();
        internal readonly HashSet<ConfigNode> FrozenSolarModules = new HashSet<ConfigNode>();
        internal readonly Dictionary<ConfigNode, int> GeneralModuleCopies = new Dictionary<ConfigNode, int>();
        internal readonly List<WeldAttachmentPlan> Attachments = new List<WeldAttachmentPlan>();
        internal readonly Dictionary<string, string> AttachmentNodeNames = new Dictionary<string, string>(StringComparer.Ordinal);
        internal WeldTransformPlan Wrapper;
        internal readonly Dictionary<Transform, WeldTransformPlan> TransformMap = new Dictionary<Transform, WeldTransformPlan>();
        internal readonly Dictionary<string, string> TransformNames = new Dictionary<string, string>(StringComparer.Ordinal);
        // RCS modules are independent controllers, not additive engine copies.
        internal readonly Dictionary<ConfigNode, string> RcsThrusterNames = new Dictionary<ConfigNode, string>();
        internal readonly Dictionary<string, int> RcsThrusterCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly Dictionary<ConfigNode, string> RcsOriginalTargets = new Dictionary<ConfigNode, string>();
        internal readonly Dictionary<ConfigNode, string> RcsRunningEffects = new Dictionary<ConfigNode, string>();
        internal readonly Dictionary<ConfigNode, Dictionary<string, string>> RcsEmitterNames = new Dictionary<ConfigNode, Dictionary<string, string>>();
        internal readonly HashSet<string> PrivateRcsGroups = new HashSet<string>(StringComparer.Ordinal);
        internal bool UsesSharedEffects;
        internal WeldSource SharedEffectOwner;
        internal Dictionary<string, string> EffectTransformNames;
        internal readonly Dictionary<string, string> EffectNames = new Dictionary<string, string>(StringComparer.Ordinal);
        internal readonly List<WeldLegacyTransform> LegacyTransforms = new List<WeldLegacyTransform>();
        // Record omittable and blocked light clips by exact source module node,
        // independently of whether the warning policy is enabled.
        internal readonly Dictionary<ConfigNode, WeldAnimationPlan> LightAnimationOmissions = new Dictionary<ConfigNode, WeldAnimationPlan>();
        // Explicit opt-in for a lens whose original animation could not be exported.
        internal readonly HashSet<string> LightEmissionFallbackIds = new HashSet<string>(StringComparer.Ordinal);
        internal readonly List<WeldAnimationGroup> OwnedAnimationGroups = new List<WeldAnimationGroup>();
        internal readonly Dictionary<ConfigNode, WeldAnimationGroup> AnimationProviders = new Dictionary<ConfigNode, WeldAnimationGroup>();
        internal readonly Dictionary<ConfigNode, WeldAnimationGroup> CargoAnimationProviders = new Dictionary<ConfigNode, WeldAnimationGroup>();
        internal readonly HashSet<Collider> WeldCargoContainers = new HashSet<Collider>();
        internal readonly Dictionary<Transform, string> AnimationParents = new Dictionary<Transform, string>();
        internal readonly HashSet<Transform> AnimatedWeldTransforms = new HashSet<Transform>();
        internal readonly HashSet<Transform> DrillAnimatedWeldTransforms = new HashSet<Transform>();
        internal readonly HashSet<SkinnedMeshRenderer> PreservedWeldSkins = new HashSet<SkinnedMeshRenderer>();
        internal string EngineIdentity;
    }
}
