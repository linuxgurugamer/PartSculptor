using System;
using System.Diagnostics;
using System.Reflection;

using UnityEngine;

namespace PartSculptor
{
    // Install before entering flight, not in a PartModule lifecycle callback.
    // HarmonyKSP is optional for other PartSculptor features. Use the installed
    // Harmony 2 library without a build-time reference or bundling another DLL.
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public sealed class WeldEngineActivationHook : MonoBehaviour
    {
        private static bool attempted;
        // Staging is synchronous. Track its actual call scope even when another
        // Harmony patch makes ActivateStage appear as a dynamic stack frame.
        [ThreadStatic] private static int stageActivationDepth;
        private static readonly KSP_Log.Log Log = new KSP_Log.Log("PartSculptor", KSP_Log.Log.LEVEL.DETAIL);

        private void Awake()
        {
            if (attempted)
            {
                return;
            }

            attempted = true;
            try
            {
                Type harmonyType = null, methodType = null;
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type candidate = assembly.GetType("HarmonyLib.Harmony", false);
                    Type candidateMethod = assembly.GetType("HarmonyLib.HarmonyMethod", false);
                    if (candidate == null || candidateMethod == null)
                    {
                        continue;
                    }

                    harmonyType = candidate;
                    methodType = candidateMethod;
                    break;
                }
                if (harmonyType == null)
                {
                    Log.Info("[weld-engine] activation hook unavailable: install HarmonyKSP (CKAN Harmony2)");
                    return;
                }
                MethodInfo patch = harmonyType.GetMethod("Patch", new[]
                {
                    typeof(MethodBase), methodType, methodType, methodType, methodType
                });
                MethodInfo target = typeof(ModuleEngines).GetMethod("Activate", Type.EmptyTypes);
                if (patch == null || target == null)
                {
                    throw new MissingMethodException("Harmony Patch or ModuleEngines.Activate");
                }

                object harmony = Activator.CreateInstance(harmonyType, new object[] { "net.spacetux.partsculptor.weldactivation" });
                var flags = BindingFlags.Static | BindingFlags.NonPublic;
                object prefix = Activator.CreateInstance(methodType, new object[]
                { typeof(WeldEngineActivationHook).GetMethod(nameof(BeforeActivate), flags) });
                object finalizer = Activator.CreateInstance(methodType, new object[]
                { typeof(WeldEngineActivationHook).GetMethod(nameof(AfterActivate), flags) });
                patch.Invoke(harmony, new object[] { target, prefix, null, null, finalizer });
                Log.Info("[weld-engine] activation hook installed; MVID=" + target.Module.ModuleVersionId);
                InstallStageContext(harmony, methodType, patch);
                InstallForceActivateGuard(harmony, methodType, patch);
                InstallParachuteDiagnostics(harmony, methodType, patch);
            }
            catch (Exception ex)
            {
                Log.Info("[weld-engine] activation hook installation failed: " + ex);
            }
        }

        private static void InstallParachuteDiagnostics(object harmony, Type methodType, MethodInfo patch)
        {
            try
            {
                MethodInfo target = typeof(ModuleParachute).GetMethod("OnStart", new[] { typeof(PartModule.StartState) }) ?? throw new MissingMethodException("ModuleParachute.OnStart");

                var flags = BindingFlags.Static | BindingFlags.NonPublic;
                object prefix = Activator.CreateInstance(methodType, new object[]
                    { typeof(WeldEngineActivationHook).GetMethod(nameof(BeforeParachuteStart), flags) });
                object finalizer = Activator.CreateInstance(methodType, new object[]
                    { typeof(WeldEngineActivationHook).GetMethod(nameof(AfterParachuteStart), flags) });
                patch.Invoke(harmony, new object[] { target, prefix, null, null, finalizer });
                Log.Info("[weld-parachute] OnStart diagnostics installed");
            }
            catch (Exception ex) { Log.Info("[weld-parachute] hook installation failed: " + ex); }
        }

        private static void BeforeParachuteStart(ModuleParachute __instance)
        {
            try
            {
                if (__instance != null && IsWelded(__instance.part))
                {
                    Welded.LogParachuteStartup(__instance, "OnStart entry");
                }
            }
            catch (Exception ex) { Log.Info("[weld-parachute] prefix diagnostic failed: " + ex); }
        }

        private static Exception AfterParachuteStart(ModuleParachute __instance, Exception __exception)
        {
            if (__exception == null)
            {
                return null;
            }

            try
            {
                if (__instance != null && IsWelded(__instance.part))
                {
                    Welded.LogParachuteStartup(__instance, "OnStart exception");
                    Log.Info("[weld-parachute] OnStart exception: " + __exception);
                }
            }
            catch (Exception ex) { Log.Info("[weld-parachute] finalizer diagnostic failed: " + ex); }
            return __exception;
        }

        private static void InstallStageContext(object harmony, Type methodType, MethodInfo patch)
        {
            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            try
            {
                int count = 0;
                foreach (MethodInfo target in typeof(KSP.UI.Screens.StageManager).GetMethods(
                    BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public |
                    BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (target.Name != "ActivateStage" || target.IsAbstract || target.ContainsGenericParameters)
                    {
                        continue;
                    }

                    object prefix = Activator.CreateInstance(methodType, new object[]
                    { typeof(WeldEngineActivationHook).GetMethod(nameof(BeforeActivateStage), flags) });
                    object finalizer = Activator.CreateInstance(methodType, new object[]
                    { typeof(WeldEngineActivationHook).GetMethod(nameof(AfterActivateStage), flags) });
                    patch.Invoke(harmony, new object[] { target, prefix, null, null, finalizer });
                    count++;
                }
                Log.Info("[weld-engine] StageManager.ActivateStage context installed; overloads=" + count);
            }
            catch (Exception ex)
            {
                // Exact stock stack-frame detection remains available as a fallback.
                Log.Info("[weld-engine] staging context installation failed; using stack fallback: " + ex);
            }
        }

        private static void BeforeActivateStage(out bool __state)
        {
            __state = true;
            stageActivationDepth++;
        }

        private static Exception AfterActivateStage(bool __state, Exception __exception)
        {
            if (__state && stageActivationDepth > 0)
            {
                stageActivationDepth--;
            }

            return __exception;
        }

        // Block part-level force activation of welded engine/parachute parts except during
        // StageManager.ActivateStage. This applies both before and after startup.
        private static void InstallForceActivateGuard(object harmony, Type methodType, MethodInfo patch)
        {
            try
            {
                var target = typeof(Part).GetMethod("force_activate",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { typeof(bool) }, null) ?? throw new MissingMethodException("Part.force_activate(bool)");

                var guard = typeof(WeldEngineActivationHook).GetMethod(nameof(BeforeForceActivate),
                    BindingFlags.Static | BindingFlags.NonPublic);
                object prefix = Activator.CreateInstance(methodType, new object[] { guard });
                patch.Invoke(harmony, new object[] { target, prefix, null, null, null });
                Log.Info("[weld-engine] stage-only force_activate guard installed; engines and parachutes; overload=bool");
                // Some callers use the parameterless entry point. Protect it too,
                // rather than depending on its forwarding implementation.
                var noArgs = typeof(Part).GetMethod("force_activate",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, Type.EmptyTypes, null);
                if (noArgs != null)
                {
                    prefix = Activator.CreateInstance(methodType, new object[] { guard });
                    patch.Invoke(harmony, new object[] { noArgs, prefix, null, null, null });
                    Log.Info("[weld-engine] stage-only force_activate guard installed; engines and parachutes; overload=none");
                }
            }
            catch (Exception ex)
            {
                Log.Info("[weld-engine] stage-only force_activate guard installation failed: " + ex);
            }
        }

        private static bool BeforeForceActivate(Part __instance)
        {
            if (!HighLogic.LoadedSceneIsFlight || __instance == null)
            {
                return true;
            }

            bool hasEngine, hasParachute;
            try
            {
                if (!IsWelded(__instance))
                {
                    return true;
                }

                hasEngine = false;
                hasParachute = false;
                // Stock may force activate before the live module list exists.
                // The compiled PART config can still identify protected modules.
                if (__instance.Modules != null)
                {
                    hasEngine = __instance.FindModuleImplementing<ModuleEngines>() != null;
                    hasParachute = __instance.FindModuleImplementing<ModuleParachute>() != null ||
                        __instance.Modules.Contains("RealChuteModule") || __instance.Modules.Contains("RealChuteFAR");
                }
                ConfigNode config = __instance.partInfo?.partConfig;
                if (config != null)
                {
                    foreach (ConfigNode module in config.GetNodes("MODULE"))
                    {
                        string moduleName = module.GetValue("name");
                        hasEngine |= moduleName == "ModuleEngines" || moduleName == "ModuleEnginesFX";
                        hasParachute |= moduleName == "ModuleParachute" || moduleName == "RealChuteModule" || moduleName == "RealChuteFAR";
                    }
                }

                if (!hasEngine && !hasParachute)
                {
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log.Info("[weld-engine] force_activate guard could not identify part: " + ex);
                return true;
            }

            // Once a protected part is identified, deny unless staging is proven.
            if (stageActivationDepth > 0)
            {
                return true;
            }

            try
            {
                StackTrace trace = new System.Diagnostics.StackTrace(false);
                var frames = trace.GetFrames();
                if (frames != null)
                {
                    foreach (var frame in frames)
                    {
                        MethodBase caller = frame.GetMethod();
                        if (caller != null && caller.DeclaringType == typeof(KSP.UI.Screens.StageManager) &&
                            caller.Name == "ActivateStage")
                        {
                            return true;
                        }
                    }
                }

                Log.Info("[weld-engine] blocked non-staging force_activate; part=" +
                    __instance.name + "#" + __instance.GetInstanceID() +
                    "; started=" + __instance.started + "; packed=" + __instance.packed +
                    "; engine=" + hasEngine + "; parachute=" + hasParachute +
                    "; caller=" + trace);
            }
            catch (Exception ex)
            {
                Log.Info("[weld-engine] blocked force_activate; staging verification failed: " + ex);
            }
            // Never replay blocked requests: ignition and deployment remain under staging control.
            return false;
        }

        private static bool IsWelded(Part part)
        {
            if (part == null)
            {
                return false;
            }

            if (part.Modules != null && part.FindModuleImplementing<Welded>() != null)
            {
                return true;
            }
            // The live marker might not have been initialized/added yet.
            ConfigNode cfg = part.partInfo?.partConfig;
            if (cfg != null)
            {
                foreach (ConfigNode module in cfg.GetNodes("MODULE"))
                {
                    if (module.GetValue("name") == "Welded")
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static string Identity(ModuleEngines engine)
        {
            Part part = engine.part;
            return "engine=" + engine.moduleName + "#" + engine.GetInstanceID() +
                "; part=" + (part == null ? "null" : part.name + "#" + part.GetInstanceID()) +
                "; scene=" + HighLogic.LoadedScene +
                (part == null ? "" : "; root=" + (part.parent == null) + "; started=" + part.started +
                "; packed=" + part.packed + "; vessel=" + (part.vessel == null ? "null" : "present"));
        }

        private static string CacheState(ModuleEngines engine, string fieldName)
        {
            FieldInfo field = typeof(ModuleEngines).GetField(fieldName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return fieldName + "=" + (field == null ? "missing field" : field.GetValue(engine) == null ? "null" : "present");
        }

        // A void prefix: do not cancel, delay, retry or force an activation.
        // Repair only the exact welded engine instance at the call boundary.
        private static void BeforeActivate(ModuleEngines __instance)
        {
            try
            {
                if (__instance == null || !IsWelded(__instance.part))
                {
                    return;
                }

                Log.Info("[weld-engine] Activate entry; " + Identity(__instance) + "; " +
                    CacheState(__instance, "shutdownEvent") + "; " + CacheState(__instance, "activateEvent"));
                Welded.BindActivationEvent(__instance, "shutdownEvent", "Shutdown");
                Welded.BindActivationEvent(__instance, "activateEvent", "Activate");
                Log.Info("[weld-engine] Activate after binding; " + Identity(__instance) + "; " +
                    CacheState(__instance, "shutdownEvent") + "; " + CacheState(__instance, "activateEvent") +
                    "; caller=" + new System.Diagnostics.StackTrace(1, false));
            }
            catch (Exception ex) { Log.Info("[weld-engine] Activate prefix diagnostic failed: " + ex); }
        }

        // Log failures even on non-welded engines to identify a different failing
        // instance. Never swallow or replace a stock exception.
        private static Exception AfterActivate(ModuleEngines __instance, Exception __exception)
        {
            if (__exception == null)
            {
                return null;
            }

            try
            {
                if (__instance != null)
                {
                    Log.Info("[weld-engine] Activate exception; " + Identity(__instance) +
                        "; welded=" + IsWelded(__instance.part) + "; " + CacheState(__instance, "shutdownEvent") +
                        "; " + CacheState(__instance, "activateEvent") + "; exception=" + __exception);
                }
            }
            catch (Exception ex) { Log.Info("[weld-engine] Activate finalizer diagnostic failed: " + ex); }
            return __exception;
        }
    }
}
