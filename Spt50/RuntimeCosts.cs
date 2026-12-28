using System;
using System.Runtime;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;

namespace ModProfiler.Profiling
{
    internal static class RuntimeCosts
    {
        private const ushort GcCategory = 17;

        private static TimeSpan lastPause;
        private static TimeSpan lastJit;
        private static long lastFullBlocking;
        private static bool recordersTried;
        private static ProfilerRecorder collect;
        private static ProfilerRecorder incremental;
        private static bool collectWorks;
        private static bool incrementalWorks;

        internal static bool Available => true;
        internal static void Sample(out double modGcMs, out double jitMs, out double gameGcMs)
        {
            TimeSpan pause = GC.GetTotalPauseDuration();
            modGcMs = (pause - lastPause).TotalMilliseconds;
            lastPause = pause;
            TimeSpan jit = JitInfo.GetCompilationTime(currentThread: true);
            jitMs = (jit - lastJit).TotalMilliseconds;
            lastJit = jit;

            if (!recordersTried)
                StartRecorders();
            gameGcMs = ((collectWorks ? collect.LastValue : 0L) + (incrementalWorks ? incremental.LastValue : 0L)) / 1_000_000.0;
        }
        internal static void Prime()
        {
            lastFullBlocking = GC.GetGCMemoryInfo(GCKind.FullBlocking).Index;
        }
        internal static bool FullCollectionInBackground()
        {
            long index = GC.GetGCMemoryInfo(GCKind.FullBlocking).Index;
            bool background = index == lastFullBlocking;
            lastFullBlocking = index;
            return background;
        }
        internal static string ModGcMode()
        {
            string mode = GCSettings.IsServerGC ? "server" : "workstation";
            try
            {
                if (GC.GetConfigurationVariables().TryGetValue("ConcurrentGC", out object concurrent) && concurrent is bool on)
                    mode += on ? ", concurrent" : ", not concurrent";
            }
            catch (Exception)
            {
            }
            return mode;
        }

        private static void StartRecorders()
        {
            recordersTried = true;
            collectWorks = Start("GC.Collect", out collect);
            incrementalWorks = Start("GarbageCollector.CollectIncremental", out incremental);
            if (!collectWorks || !incrementalWorks)
                Plugin.Log.LogDebug("Unity does not report the time of the game's garbage collector - spikes come without it");
        }

        private static bool Start(string marker, out ProfilerRecorder recorder)
        {
            recorder = default;
            try
            {
                ProfilerRecorderHandle handle = ProfilerRecorderHandle.Get(new ProfilerCategory(GcCategory), marker);
                if (handle.handle == 0UL || handle.handle == ulong.MaxValue)
                    return false;
                recorder = new ProfilerRecorder(handle, 1, ProfilerRecorderOptions.StartImmediately
                    | ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.WrapAroundWhenCapacityReached);
                return recorder.Valid;
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("no recorder for " + marker + ": " + e.Message);
                return false;
            }
        }
    }
}
