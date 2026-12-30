using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using HarmonyLib.Public.Patching;
using MonoMod.Core.Platforms;
using UnityEngine;

namespace ModProfiler.Profiling
{
    internal static class InlineGuard
    {
        private static readonly HashSet<MethodInfo> MarkedInTime = new HashSet<MethodInfo>();
        internal static void MarkAll()
        {
            try
            {
                long started = Stopwatch.GetTimestamp();
                int marked = 0;
                int failed = 0;
                foreach (Assembly assembly in Instrumenter.PluginAssemblies())
                    foreach (Type type in Instrumenter.TypesOf(assembly))
                    {
                        try { marked += Mark(type); }
                        catch { failed++; }
                    }
                foreach (MethodBase original in Harmony.GetAllPatchedMethods().ToList())
                {
                    try { MarkPatchesOf(original); }
                    catch { failed++; }
                }
                Plugin.Log.LogDebug($"{marked} Unity messages, coroutine steps and overrides and {MarkedInTime.Count} patches of mods kept from being inlined"
                    + (failed > 0 ? $", {failed} types or methods could not be read" : "") + " in "
                    + $"{(Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency:F0} ms");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("could not keep the methods Unity calls on mod components from being inlined - short ones may "
                    + "show no calls: " + e.Message);
            }
        }
        internal static bool MayHoldInlinedPatches(MethodBase original, Patches patches)
        {
            return !IsGameMethod(original)
                || patches.Prefixes.Concat(patches.Postfixes).Concat(patches.Finalizers)
                    .Any(p => p.owner != Timers.OwnerId && !MarkedInTime.Contains(p.PatchMethod));
        }
        private static bool IsGameMethod(MethodBase original) =>
            original.GetMethodPatcher().GetType().Name == "Il2CppDetourMethodPatcher";

        private static int Mark(Type type)
        {
            int marked = 0;
            foreach (MethodInfo method in Instrumenter.UnityMessagesOf(type)
                         .Append(Instrumenter.StateMachineStepOf(type))
                         .Concat(Instrumenter.OverridesOf(type)))
                if (method != null && PlatformTriple.Current.TryDisableInlining(method))
                    marked++;
            return marked;
        }

        private static void MarkPatchesOf(MethodBase original)
        {
            Patches patches = Harmony.GetPatchInfo(original);
            if (patches == null)
                return;
            foreach (Patch patch in patches.Prefixes.Concat(patches.Postfixes).Concat(patches.Finalizers))
                if (PlatformTriple.Current.TryDisableInlining(patch.PatchMethod))
                    MarkedInTime.Add(patch.PatchMethod);
        }
    }
}
