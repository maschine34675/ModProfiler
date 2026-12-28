#if TIMER_BENCHMARK && !SPT50
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using HarmonyLib;

namespace ModProfiler.Profiling
{
    internal static class TimerBenchmark
    {
        private static int sink;
        private static bool done;
        private static volatile bool benchOn = true;
        private static long patchTicks;
        private static long patchCalls;
        private static long patchExceptions;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Sink(int value)
        {
            sink += value;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int WorkNone(int n)
        {
            int a = 1, b = 2, c = 3, d = 4, e = 5, f = 6, g = 7, h = 8;
            double x = 1.0, y = 0.5;
            for (int i = 0; i < n; i++)
            {
                a += i; b ^= a; c += b >> 1; d = c * 3 + a; e += d & 0xff; f ^= e; g += f >> 2; h += g;
                x = x * 1.0000001 + y; y = y * 0.9999999 + 0.000001;
                if ((i & 63) == 0)
                    Sink(a + h);
            }
            return a + b + c + d + e + f + g + h + (int)x + (int)y;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int WorkPostA(int n)
        {
            int a = 1, b = 2, c = 3, d = 4, e = 5, f = 6, g = 7, h = 8;
            double x = 1.0, y = 0.5;
            for (int i = 0; i < n; i++)
            {
                a += i; b ^= a; c += b >> 1; d = c * 3 + a; e += d & 0xff; f ^= e; g += f >> 2; h += g;
                x = x * 1.0000001 + y; y = y * 0.9999999 + 0.000001;
                if ((i & 63) == 0)
                    Sink(a + h);
            }
            return a + b + c + d + e + f + g + h + (int)x + (int)y;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int WorkPostB(int n)
        {
            int a = 1, b = 2, c = 3, d = 4, e = 5, f = 6, g = 7, h = 8;
            double x = 1.0, y = 0.5;
            for (int i = 0; i < n; i++)
            {
                a += i; b ^= a; c += b >> 1; d = c * 3 + a; e += d & 0xff; f ^= e; g += f >> 2; h += g;
                x = x * 1.0000001 + y; y = y * 0.9999999 + 0.000001;
                if ((i & 63) == 0)
                    Sink(a + h);
            }
            return a + b + c + d + e + f + g + h + (int)x + (int)y;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int WorkFin(int n)
        {
            int a = 1, b = 2, c = 3, d = 4, e = 5, f = 6, g = 7, h = 8;
            double x = 1.0, y = 0.5;
            for (int i = 0; i < n; i++)
            {
                a += i; b ^= a; c += b >> 1; d = c * 3 + a; e += d & 0xff; f ^= e; g += f >> 2; h += g;
                x = x * 1.0000001 + y; y = y * 0.9999999 + 0.000001;
                if ((i & 63) == 0)
                    Sink(a + h);
            }
            return a + b + c + d + e + f + g + h + (int)x + (int)y;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ThrowNone() => throw new InvalidOperationException("timer benchmark");

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ThrowPost() => throw new InvalidOperationException("timer benchmark");

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ThrowFin() => throw new InvalidOperationException("timer benchmark");
        private static void BenchPrefix(out long __state)
        {
            __state = benchOn ? Stopwatch.GetTimestamp() : 0L;
        }

        private static void BenchPostfix(long __state, MethodBase __originalMethod)
        {
            if (__state == 0L)
                return;
            long elapsed = Stopwatch.GetTimestamp() - __state;
            ProfilerCore.StatsByMethod.TryGetValue(__originalMethod, out MethodStats _);
            if (Environment.CurrentManagedThreadId == ProfilerCore.MainThreadId)
            {
                Interlocked.Add(ref patchTicks, elapsed);
                Interlocked.Increment(ref patchCalls);
            }
        }

        private static void BenchFinalizer(long __state, MethodBase __originalMethod, Exception __exception)
        {
            if (__state == 0L)
                return;
            long elapsed = Stopwatch.GetTimestamp() - __state;
            ProfilerCore.StatsByMethod.TryGetValue(__originalMethod, out MethodStats _);
            if (__exception != null)
                Interlocked.Increment(ref patchExceptions);
            if (Environment.CurrentManagedThreadId == ProfilerCore.MainThreadId)
            {
                Interlocked.Add(ref patchTicks, elapsed);
                Interlocked.Increment(ref patchCalls);
            }
        }

        private delegate int Work(int n);

        internal static void Run(Harmony harmony)
        {
            if (done)
                return;
            done = true;
            Interlocked.Exchange(ref patchTicks, 0L);
            Interlocked.Exchange(ref patchCalls, 0L);
            Interlocked.Exchange(ref patchExceptions, 0L);
            try
            {
                HarmonyMethod prefix = new HarmonyMethod(AccessTools.Method(typeof(TimerBenchmark), nameof(BenchPrefix))) { priority = Priority.First };
                HarmonyMethod postfix = new HarmonyMethod(AccessTools.Method(typeof(TimerBenchmark), nameof(BenchPostfix))) { priority = Priority.Last };
                HarmonyMethod finalizer = new HarmonyMethod(AccessTools.Method(typeof(TimerBenchmark), nameof(BenchFinalizer))) { priority = Priority.Last };
                harmony.Patch(AccessTools.Method(typeof(TimerBenchmark), nameof(WorkPostA)), prefix: prefix, postfix: postfix);
                harmony.Patch(AccessTools.Method(typeof(TimerBenchmark), nameof(WorkPostB)), prefix: prefix, postfix: postfix);
                harmony.Patch(AccessTools.Method(typeof(TimerBenchmark), nameof(WorkFin)), prefix: prefix, finalizer: finalizer);
                harmony.Patch(AccessTools.Method(typeof(TimerBenchmark), nameof(ThrowPost)), prefix: prefix, postfix: postfix);
                harmony.Patch(AccessTools.Method(typeof(TimerBenchmark), nameof(ThrowFin)), prefix: prefix, finalizer: finalizer);

                Plugin.Log.LogInfo($"timer benchmark: Stopwatch.Frequency {Stopwatch.Frequency}, IsHighResolution {Stopwatch.IsHighResolution}");

                var variants = new (string Name, Work Call)[]
                {
                    ("none", WorkNone), ("postA", WorkPostA), ("postB", WorkPostB), ("fin", WorkFin)
                };
                int[] sizes = { 0, 80, 4000, 400000 };
                int[] calls = { 200000, 50000, 2000, 30 };
                const int rounds = 5;

                for (int level = 0; level < sizes.Length; level++)
                {
                    int n = sizes[level];
                    int count = calls[level];
                    foreach (var v in variants)
                        for (int i = 0; i < Math.Max(1, count / 10); i++)
                            v.Call(n);

                    var samples = new Dictionary<string, List<double>>();
                    foreach (var v in variants)
                        samples[v.Name] = new List<double>(rounds);
                    for (int round = 0; round < rounds; round++)
                    {
                        for (int k = 0; k < variants.Length; k++)
                        {
                            var v = variants[(k + round) % variants.Length];
                            long t0 = Stopwatch.GetTimestamp();
                            for (int i = 0; i < count; i++)
                                v.Call(n);
                            long t1 = Stopwatch.GetTimestamp();
                            samples[v.Name].Add((t1 - t0) * 1e9 / Stopwatch.Frequency / count);
                        }
                    }

                    double none = Min(samples["none"]), postA = Min(samples["postA"]), postB = Min(samples["postB"]), fin = Min(samples["fin"]);
                    double post = Math.Min(postA, postB);
                    var line = new StringBuilder();
                    line.Append($"timer benchmark: body n={n}: ns per call, fastest of {rounds} (median) - ");
                    foreach (var v in variants)
                        line.Append($"{v.Name} {Min(samples[v.Name]):F1} ({Median(samples[v.Name]):F1})  ");
                    line.Append($"| postfix A-B {Math.Abs(postA - postB):F1} ns (noise floor), finalizer - postfix {fin - post:F1} ns, " +
                                $"finalizer/postfix {(post > 0 ? fin / post : double.NaN):F3}, postfix - none {post - none:F1} ns");
                    Plugin.Log.LogInfo(line.ToString());
                }
                const int throws = 300;
                var throwers = new (string Name, Action Call)[]
                {
                    ("none", ThrowNone), ("post", ThrowPost), ("fin", ThrowFin)
                };
                foreach (var t in throwers)
                    for (int i = 0; i < 20; i++)
                        Swallow(t.Call);
                var throwSamples = new Dictionary<string, List<double>>();
                foreach (var t in throwers)
                    throwSamples[t.Name] = new List<double>(3);
                for (int round = 0; round < 3; round++)
                {
                    for (int k = 0; k < throwers.Length; k++)
                    {
                        var t = throwers[(k + round) % throwers.Length];
                        long t0 = Stopwatch.GetTimestamp();
                        for (int i = 0; i < throws; i++)
                            Swallow(t.Call);
                        long t1 = Stopwatch.GetTimestamp();
                        throwSamples[t.Name].Add((t1 - t0) * 1e6 / Stopwatch.Frequency / throws);
                    }
                }
                double tNone = Min(throwSamples["none"]), tPost = Min(throwSamples["post"]), tFin = Min(throwSamples["fin"]);
                Plugin.Log.LogInfo($"timer benchmark: throw path, µs per thrown call, fastest of 3 (median) - " +
                                   $"none {tNone:F2} ({Median(throwSamples["none"]):F2}), post {tPost:F2} ({Median(throwSamples["post"]):F2}), " +
                                   $"fin {tFin:F2} ({Median(throwSamples["fin"]):F2}) | finalizer - postfix {tFin - tPost:F2} µs per " +
                                   $"measured method an exception leaves; finalizer saw {Interlocked.Read(ref patchExceptions)} exceptions");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("timer benchmark failed: " + e);
            }
        }

        private static void Swallow(Action call)
        {
            try
            {
                call();
            }
            catch (InvalidOperationException)
            {
            }
        }

        private static double Min(List<double> values)
        {
            double min = double.MaxValue;
            foreach (double v in values)
                min = Math.Min(min, v);
            return min;
        }

        private static double Median(List<double> values)
        {
            var sorted = new List<double>(values);
            sorted.Sort();
            return sorted[sorted.Count / 2];
        }
    }
}
#endif
