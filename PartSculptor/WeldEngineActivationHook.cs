using System;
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
        private static readonly KSP_Log.Log Log = new KSP_Log.Log("PartSculptor", KSP_Log.Log.LEVEL.DETAIL);

        private void Awake()
        {
            if (attempted) return;
            attempted = true;
            try
            {
                Type harmonyType = null, methodType = null;
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type candidate = assembly.GetType("HarmonyLib.Harmony", false);
                    Type candidateMethod = assembly.GetType("HarmonyLib.HarmonyMethod", false);
                    if (candidate == null || candidateMethod == null) continue;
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
                if (patch == null || target == null) throw new MissingMethodException("Harmony Patch or ModuleEngines.Activate");
                object harmony = Activator.CreateInstance(harmonyType, new object[] { "net.spacetux.partsculptor.weldactivation" });
                var flags = BindingFlags.Static | BindingFlags.NonPublic;
                object prefix = Activator.CreateInstance(methodType, new object[]
                { typeof(WeldEngineActivationHook).GetMethod(nameof(BeforeActivate), flags) });
                object finalizer = Activator.CreateInstance(methodType, new object[]
                { typeof(WeldEngineActivationHook).GetMethod(nameof(AfterActivate), flags) });
                patch.Invoke(harmony, new object[] { target, prefix, null, null, finalizer });
                Log.Info("[weld-engine] activation hook installed; MVID=" + target.Module.ModuleVersionId);
                InstallLabStartupGuard(harmony, methodType, patch);
            }
            catch (Exception ex)
            {
                Log.Info("[weld-engine] activation hook installation failed: " + ex);
            }
        }

        // NE_Science.Lab.OnStart calls Part.force_activate on its host part.
        // On a weld this would also activate the engine, before startup completes.
        // Guard the part-level call (not just the engine) so stock does not mark
        // the part active or consume staging as a side effect of lab startup.
        private static void InstallLabStartupGuard(object harmony, Type methodType, MethodInfo patch)
        {
            try
            {
                var target = typeof(Part).GetMethod("force_activate",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { typeof(bool) }, null);
                if (target == null) throw new MissingMethodException("Part.force_activate(bool)");
                var guard = typeof(WeldEngineActivationHook).GetMethod(nameof(BeforeForceActivate),
                    BindingFlags.Static | BindingFlags.NonPublic);
                object prefix = Activator.CreateInstance(methodType, new object[] { guard });
                patch.Invoke(harmony, new object[] { target, prefix, null, null, null });
                Log.Info("[weld-engine] lab startup activation guard installed");
            }
            catch (Exception ex)
            {
                Log.Info("[weld-engine] lab startup activation guard installation failed: " + ex);
            }
        }

        private static bool BeforeForceActivate(Part __instance)
        {
            try
            {
                if (!HighLogic.LoadedSceneIsFlight || __instance == null || __instance.started ||
                    !IsWelded(__instance) || __instance.Modules == null) return true;
                if (__instance.FindModuleImplementing<ModuleEngines>() == null) return true;
                // Check the exact caller reported in the flight trace. Do not
                // suppress staging or other mods' explicit activation requests.
                var frames = new System.Diagnostics.StackTrace(false).GetFrames();
                if (frames == null) return true;
                foreach (var frame in frames)
                {
                    MethodBase caller = frame.GetMethod();
                    if (caller == null || caller.DeclaringType == null ||
                        caller.DeclaringType.FullName != "NE_Science.Lab" || caller.Name != "OnStart") continue;
                    Log.Info("[weld-engine] blocked NE_Science.Lab.OnStart force_activate; part=" +
                        __instance.name + "#" + __instance.GetInstanceID() +
                        "; started=" + __instance.started + "; packed=" + __instance.packed);
                    // Intentionally never replay this request after startup:
                    // the player must retain control of engine ignition.
                    return false;
                }
            }
            catch (Exception ex) { Log.Info("[weld-engine] lab startup activation guard failed: " + ex); }
            return true;
        }

        private static bool IsWelded(Part part)
        {
            if (part == null) return false;
            if (part.Modules != null && part.FindModuleImplementing<Welded>() != null) return true;
            // The live marker might not have been initialized/added yet.
            ConfigNode cfg = part.partInfo == null ? null : part.partInfo.partConfig;
            if (cfg != null)
                foreach (ConfigNode module in cfg.GetNodes("MODULE"))
                    if (module.GetValue("name") == "Welded") return true;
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
                if (__instance == null || !IsWelded(__instance.part)) return;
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
            if (__exception == null) return null;
            try
            {
                if (__instance != null)
                    Log.Info("[weld-engine] Activate exception; " + Identity(__instance) +
                        "; welded=" + IsWelded(__instance.part) + "; " + CacheState(__instance, "shutdownEvent") +
                        "; " + CacheState(__instance, "activateEvent") + "; exception=" + __exception);
            }
            catch (Exception ex) { Log.Info("[weld-engine] Activate finalizer diagnostic failed: " + ex); }
            return __exception;
        }
    }
}
