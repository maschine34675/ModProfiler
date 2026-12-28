using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;

namespace ModProfiler.Profiling
{
    internal static class Timers
    {
        internal const string OwnerId = Plugin.PluginGuid + ".timing";

        private static Harmony _harmony;
        internal static void BeginScan()
        {
            if (_harmony == null)
                _harmony = new Harmony(OwnerId);
        }
        internal static void EndScan()
        {
        }
        internal static void Apply(MethodBase target)
        {
            _harmony.Patch(target,
                prefix: new HarmonyMethod(AccessTools.Method(typeof(Timers), nameof(TimerPrefix)))
                {
                    priority = Priority.First
                },
                finalizer: new HarmonyMethod(AccessTools.Method(typeof(Timers), nameof(TimerFinalizer)))
                {
                    priority = Priority.Last
                });
        }
        internal static void Bind(MethodBase target, MethodStats row)
        {
        }
        internal static void Rebuild(HashSet<MethodBase> originals)
        {
        }

        internal static void Calibrate() => Calibration.Run(_harmony);
        private static void TimerPrefix(out long __state)
        {
            __state = ProfilerCore.Active ? Stopwatch.GetTimestamp() : 0L;
        }
        private static void TimerFinalizer(long __state, MethodBase __originalMethod, Exception __exception)
        {
            if (__state == 0L)
                return;
            long elapsed = Stopwatch.GetTimestamp() - __state;
            if (ProfilerCore.StatsByMethod.TryGetValue(__originalMethod, out MethodStats stats))
                stats.Record(elapsed, elapsed, Environment.CurrentManagedThreadId == ProfilerCore.MainThreadId,
                    __exception != null, 0L, 0L);
        }
    }
}
