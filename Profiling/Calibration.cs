using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;

namespace ModProfiler.Profiling
{
    internal static class Calibration
    {
        private const int Warmup = 10000;
        private const int Calls = 30000;
        private const int Rounds = 3;

#if SPT50
        private const MethodImplOptions Compiled = MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization;
#else
        private const MethodImplOptions Compiled = MethodImplOptions.NoInlining;
#endif

        private static bool patched;
        private static bool failed;
        private static bool twinUsable;
        private static volatile bool on;
        private static long recordedTicks;
        private static long recordedCalls;
        private static long twinCalls;
        private static int probeCounter;
        internal static double FloorUs = double.NaN;
        internal static double DetourUs = double.NaN;
        internal static double FinalizerExtraNs = double.NaN;

        [MethodImpl(Compiled)]
        private static void Probe()
        {
            probeCounter++;
        }

        [MethodImpl(Compiled)]
        private static void Baseline()
        {
            probeCounter++;
        }

        [MethodImpl(Compiled)]
        private static void Twin()
        {
            probeCounter++;
        }

#if SPT50
        internal static bool On => on;
        internal static MethodStats Lookup;
        internal static void Record(long elapsed, long selfTicks, bool mainThread, bool threw, long bytes, long selfBytes)
        {
            if (mainThread)
            {
                recordedTicks += elapsed;
                recordedSelf += selfTicks;
                recordedCalls++;
                recordedBytes += bytes;
                recordedBytes += selfBytes;
                if (threw)
                    probeCounter++;
            }
        }

        private static long recordedSelf;
        private static long recordedBytes;

        private static void Patch()
        {
            Timers.ApplyProbe(AccessTools.Method(typeof(Calibration), nameof(Probe)));
        }
#else
        private static void TwinPostfix(long __state, MethodBase __originalMethod)
        {
            if (__state == 0L)
                return;
            long elapsed = Stopwatch.GetTimestamp() - __state;
            ProfilerCore.StatsByMethod.TryGetValue(__originalMethod, out MethodStats _);
            if (Environment.CurrentManagedThreadId == ProfilerCore.MainThreadId)
            {
                Interlocked.Add(ref probeTicksSink, elapsed);
                Interlocked.Increment(ref twinCalls);
            }
        }

        private static long probeTicksSink;

        private static void ProbePrefix(out long __state)
        {
            __state = on ? Stopwatch.GetTimestamp() : 0L;
        }

        private static void ProbeFinalizer(long __state, MethodBase __originalMethod, Exception __exception)
        {
            if (__state == 0L)
                return;
            long elapsed = Stopwatch.GetTimestamp() - __state;
            ProfilerCore.StatsByMethod.TryGetValue(__originalMethod, out MethodStats _);
            if (__exception != null)
                Interlocked.Increment(ref probeCounter);
            if (Environment.CurrentManagedThreadId == ProfilerCore.MainThreadId)
            {
                Interlocked.Add(ref recordedTicks, elapsed);
                Interlocked.Increment(ref recordedCalls);
            }
        }

        private static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(Calibration), nameof(Probe)),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(Calibration), nameof(ProbePrefix))) { priority = Priority.First },
                finalizer: new HarmonyMethod(AccessTools.Method(typeof(Calibration), nameof(ProbeFinalizer))) { priority = Priority.Last });
            try
            {
                harmony.Patch(AccessTools.Method(typeof(Calibration), nameof(Twin)),
                    prefix: new HarmonyMethod(AccessTools.Method(typeof(Calibration), nameof(ProbePrefix))) { priority = Priority.First },
                    postfix: new HarmonyMethod(AccessTools.Method(typeof(Calibration), nameof(TwinPostfix))) { priority = Priority.Last });
                twinUsable = true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("calibration: the postfix twin could not be patched: " + e.Message);
            }
        }
#endif
#if SPT50
        [MethodImpl(Compiled)]
        internal static void Run()
#else
        internal static void Run(Harmony harmony)
#endif
        {
            if (failed)
                return;
            try
            {
                if (!patched)
                {
#if SPT50
                    Patch();
#else
                    Patch(harmony);
#endif
                    patched = true;
                }

                on = true;
                for (int i = 0; i < Warmup; i++)
                {
                    Probe();
                    Twin();
                    Baseline();
                }
                double usPerTick = 1000000.0 / Stopwatch.Frequency;
                double floor = double.MaxValue;
                double withTimers = double.MaxValue;
                double withTwin = double.MaxValue;
                double without = double.MaxValue;
                for (int round = 0; round < Rounds; round++)
                {
                    Interlocked.Exchange(ref recordedTicks, 0L);
                    Interlocked.Exchange(ref recordedCalls, 0L);
                    Interlocked.Exchange(ref twinCalls, 0L);
                    long t0 = Stopwatch.GetTimestamp();
                    for (int i = 0; i < Calls; i++)
                        Probe();
                    long t1 = Stopwatch.GetTimestamp();
                    for (int i = 0; i < Calls; i++)
                        Baseline();
                    long t2 = Stopwatch.GetTimestamp();
                    if (twinUsable)
                        for (int i = 0; i < Calls; i++)
                            Twin();
                    long t3 = Stopwatch.GetTimestamp();

                    if (Interlocked.Read(ref recordedCalls) != Calls)
                        throw new InvalidOperationException("the probe's timers did not run on every call");
                    if (twinUsable && Interlocked.Read(ref twinCalls) != Calls)
                        twinUsable = false;
                    floor = Math.Min(floor, Interlocked.Read(ref recordedTicks) * usPerTick / Calls);
                    withTimers = Math.Min(withTimers, (t1 - t0) * usPerTick / Calls);
                    without = Math.Min(without, (t2 - t1) * usPerTick / Calls);
                    withTwin = Math.Min(withTwin, (t3 - t2) * usPerTick / Calls);
                }
                on = false;

                FloorUs = floor;
                DetourUs = Math.Max(0.0, withTimers - without);
                FinalizerExtraNs = twinUsable ? (withTimers - withTwin) * 1000.0 : double.NaN;
                Plugin.Log.LogInfo($"measurement cost on this machine: at least {FloorUs:F3} µs of every measured call " +
                                   $"lands inside its value, {DetourUs:F3} µs per call in total" +
                                   (twinUsable ? $" ({FinalizerExtraNs:F1} ns of it for counting exceptions)" : ""));
#if TIMER_BENCHMARK && !SPT50
                TimerBenchmark.Run(harmony);
#endif
            }
            catch (Exception e)
            {
                on = false;
                failed = true;
                Plugin.Log.LogWarning("could not calibrate the measurement cost: " + e.Message);
            }
        }
    }
}
