using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;

namespace ModProfiler.Profiling
{
    internal static class ProfilerCore
    {
        internal const int WindowSize = 150;

        internal static readonly double MsPerTick = 1000.0 / Stopwatch.Frequency;
        internal static volatile bool Active;
        internal static bool Instrumented;
        internal static int PatchFailures;
        internal static readonly Guid SessionId = Guid.NewGuid();
        internal static readonly DateTime SessionStart = DateTime.Now;
        internal static int MainThreadId;
        internal static long TotalFrames;
        internal static double MeasuredSeconds;
        internal static long SkippedFrames;
        internal static long RaidFrames;
        internal static readonly RaidLog Raids = new RaidLog();
        internal static long SpikeCount;
        internal static long RaidSpikeCount;
        internal static int ResetCount;
        internal static int RescanCount;
        internal static int GcCollectionsAtReset;
        internal static int ExportIndex;
        internal static int ExportCommitted;
        internal static long ExportFrames;
        internal static double ExportSeconds;
        internal static long ExportRaidFrames;
        internal static long ExportSpikeCount;
        internal static long ExportRaidSpikeCount;
        internal static long ExportModAllocBytes;
        internal static string ExportFile;
        internal static bool ResetSinceExport = true;

        internal sealed class PatchFailure
        {
            internal string Mod;
            internal string Method;
            internal string Reason;
        }
        internal static readonly List<PatchFailure> PatchFailureDetails = new List<PatchFailure>();
        internal const int MaxPatchFailureDetails = 200;
        internal static readonly List<PatchFailure> NotMeasurable = new List<PatchFailure>();
        internal static int NotMeasurableCount;
        internal static volatile Dictionary<MethodBase, MethodStats> StatsByMethod =
            new Dictionary<MethodBase, MethodStats>();

        internal static readonly List<ModStats> Mods = new List<ModStats>();

        internal static readonly float[] FrameMsWindow = new float[WindowSize];
        internal static readonly FrameTimeHistogram FrameTimes = new FrameTimeHistogram();
        internal static readonly FrameTimeHistogram RaidFrameTimes = new FrameTimeHistogram();
        private static readonly double[] StageMs = new double[StageTimes.Count + 1];
        internal static readonly FrameLimit Limit = new FrameLimit(WindowSize);
        private static readonly FrameLimit.Timing[] timings = new FrameLimit.Timing[FrameTimings.Max];
        private static long flushedAt;
        private static long ignoreTimingsBefore;
        private static readonly long[] FrozenFrames = new long[4];
        private static int frozenCursor;
        internal static int Cursor;
        internal static int FramesObserved;
        internal static bool GcModeEnabled;
        internal static double HeapMb;
        internal static double HeapPeakMb;
        internal static double AllocMbS;
        internal static double GcPerSecond;
        internal static double ModHeapMb;
        internal static double ModAllocMbS;
        internal static long ModAllocBytes;
        internal static int ModGcCount;
        internal static int ModGcMeasured;
        internal static int ModGcGen1Measured;
        internal static int ModGcGen2Measured;
        private static int lastModGen1;
        private static int lastModGen2;
        internal static double ModGcPerMinute => ModGcMeasured * 60.0 / Math.Max(60.0, MeasuredSeconds);
        internal static double ModGcPauseMs;
        internal static double ModGcPauseMaxMs;
        internal static double JitMs;
        internal static double JitMaxMs;

        private static readonly long[] ModAllocBytesWindow = new long[WindowSize];
        private static long lastModAllocBytes;
        private static readonly long[] MainSelfWindow = new long[WindowSize];
        private static readonly long[] OffSelfWindow = new long[WindowSize];
        internal static double ProfiledMainMs =>
            FramesObserved > 0 ? Sum(MainSelfWindow, FramesObserved) * MsPerTick / FramesObserved : 0.0;
        internal static double ProfiledOffMs =>
            FramesObserved > 0 ? Sum(OffSelfWindow, FramesObserved) * MsPerTick / FramesObserved : 0.0;
        private static double GameMainMs
        {
            get
            {
                ModStats game = Instrumenter.VanillaMod;
                return game != null && FramesObserved > 0
                    ? Sum(game.MainSelfWindow, FramesObserved) * MsPerTick / FramesObserved
                    : 0.0;
            }
        }
        private static double GameOffMs
        {
            get
            {
                ModStats game = Instrumenter.VanillaMod;
                return game != null && FramesObserved > 0
                    ? (Sum(game.SelfWindow, FramesObserved) - Sum(game.MainSelfWindow, FramesObserved)) * MsPerTick / FramesObserved
                    : 0.0;
            }
        }
        internal static double ModsMainMs => Math.Max(0.0, ProfiledMainMs - GameMainMs);
        internal static double ModsOffMs => Math.Max(0.0, ProfiledOffMs - GameOffMs);
        internal static long TotalMainSelfTicks;
        internal static long TotalOffSelfTicks;

        private static readonly long[] AllocBytesWindow = new long[WindowSize];
        private static readonly int[] GcCountWindow = new int[WindowSize];
        private static long lastAllocBytes;
        private static int lastRateGcCount;

        private static bool lastGcModeForLog;
        private static double lastGcModeLogTime = double.NegativeInfinity;
        private static bool lastGcModeLogPrimed;
        internal static void SetActive(bool on)
        {
            if (Activity.SetWindow(on))
                ApplyActivity();
        }
        internal const int HoldHeadless = 1;
        internal static void SetHold(int bit, bool on)
        {
            if (Activity.SetHold(bit, on))
                ApplyActivity();
        }
        internal static bool CaptureHeld => Activity.Held;

        private static readonly ActivityArbiter Activity = new ActivityArbiter();
        private static void ApplyActivity()
        {
            bool on = Activity.Active;
            Active = on;
            DropPending();
            if (on)
            {
                DiscardNextFlush = true;
                lastAllocBytes = GcHeapSource.SampleBytes();
                lastModAllocBytes = GcHeapSource.ModAllocatedBytes();
                ModGcCount = GcHeapSource.ModCollections();
                lastModGen1 = GcHeapSource.ModCollections(1);
                lastModGen2 = GcHeapSource.ModCollections(2);
                RuntimeCosts.Prime();
                Raid.Forget();
                Raids.Resume();
            }
        }

        private static readonly RaidTracker Raid = new RaidTracker();
        private static readonly Func<RaidPhase> ClassifyWorld = RaidProbe.Classify;
        private static readonly Func<string> AskMap = RaidProbe.Map;
        private static readonly Func<long> AskWorldId = RaidProbe.WorldId;
        private static bool lastFrameInRaid;
        internal static bool RaidUnscanned =>
            !Instrumenter.ScannedInRaid
            && RaidProbe.World() != 0L && RaidProbe.Classify() == RaidPhase.Running;
        private static void CountRaidFrame()
        {
            long world = RaidProbe.World();
            lastFrameInRaid = Raid.Feed(world, ClassifyWorld);
            if (!lastFrameInRaid)
                return;
            RaidFrames++;
            Raids.Count(world, TotalFrames, AskMap, AskWorldId);
        }
        internal static bool DiscardNextFlush;

        internal static void DropPending()
        {
            for (int i = 0; i < Mods.Count; i++)
                Mods[i].DropPending();
            pendingFixedSteps = 0;
        }
        private static int pendingFixedSteps;
        internal static long TotalFixedSteps;
        internal static void CountFixedStep()
        {
            if (Active)
                pendingFixedSteps++;
        }
        private static int lastGcCount;
        internal static bool SkipNextFlush;
        internal static void FlushFrame(float frameMs, bool frameStart = false)
        {
            bool stagesValid = StageClock.Times.Collect(frameMs, MsPerTick, StageMs, pendingFixedSteps) && frameStart;

            int gc = GcCount();
            bool gcRan = gc != lastGcCount;
            lastGcCount = gc;

            long previousFlush = flushedAt;
            flushedAt = Stopwatch.GetTimestamp();
            if (DiscardNextFlush)
                ignoreTimingsBefore = flushedAt;
            else if (SkipNextFlush)
                FrozenFrames[frozenCursor++ % FrozenFrames.Length] = previousFlush + (flushedAt - previousFlush) / 2;
            TakeFrameTimings();
            GcModeEnabled = UnityEngine.Scripting.GarbageCollector.GCMode
                          == UnityEngine.Scripting.GarbageCollector.Mode.Enabled;
            HeapMb = GcHeapSource.Available ? GcHeapSource.UsedBytes() / 1_000_000.0 : double.NaN;
            if (!(HeapMb <= HeapPeakMb))
                HeapPeakMb = HeapMb;
            MemorySource.Tick();
            long allocNow = GcHeapSource.SampleBytes();
            long deltaBytes = Math.Max(0L, allocNow - lastAllocBytes);
            lastAllocBytes = allocNow;
            long modAllocBytes = 0L;
            int modCollections = 0;
            int modGen1 = 0;
            int modGen2 = 0;
            bool modGcBackground = false;
            ModHeapMb = GcHeapSource.ModUsedBytes() / 1_000_000.0;
            long modAllocNow = GcHeapSource.ModAllocatedBytes();
            modAllocBytes = Math.Max(0L, modAllocNow - lastModAllocBytes);
            lastModAllocBytes = modAllocNow;
            int modCount = GcHeapSource.ModCollections();
            modCollections = modCount - ModGcCount;
            ModGcCount = modCount;
            if (modCollections != 0)
            {
                int gen1 = GcHeapSource.ModCollections(1);
                int gen2 = GcHeapSource.ModCollections(2);
                modGen1 = gen1 - lastModGen1;
                modGen2 = gen2 - lastModGen2;
                lastModGen1 = gen1;
                lastModGen2 = gen2;
                if (modGen2 > 0)
                    modGcBackground = RuntimeCosts.FullCollectionInBackground();
            }
            RuntimeCosts.Sample(out double modGcMs, out double jitMs, out double gameGcMs);
            int gcDelta = gc - lastRateGcCount;
            lastRateGcCount = gc;
            if (!lastGcModeLogPrimed)
            {
                lastGcModeLogPrimed = true;
            }
            else if (GcModeEnabled != lastGcModeForLog && MeasuredSeconds - lastGcModeLogTime >= 5.0)
            {
                Plugin.Log.LogInfo($"GC mode changed: {(lastGcModeForLog ? "on" : "off")} "
                                  + $"-> {(GcModeEnabled ? "on" : "off")}");
                lastGcModeLogTime = MeasuredSeconds;
            }
            lastGcModeForLog = GcModeEnabled;

            if (DiscardNextFlush)
            {
                DiscardNextFlush = false;
                SkipNextFlush = false;
                DropPending();
                return;
            }

            if (SkipNextFlush)
            {
                SkipNextFlush = false;
                for (int i = 0; i < Mods.Count; i++)
                    Mods[i].FlushTotalsOnly(ref TotalMainSelfTicks, ref TotalOffSelfTicks);
                TotalFrames++;
                SkippedFrames++;
                CountRaidFrame();
                TotalFixedSteps += pendingFixedSteps;
                pendingFixedSteps = 0;
                return;
            }

            int slot = Cursor;
            FrameMsWindow[slot] = frameMs;
            AllocBytesWindow[slot] = deltaBytes;
            ModAllocBytesWindow[slot] = modAllocBytes;
            ModAllocBytes += modAllocBytes;
            ModGcMeasured += modCollections;
            ModGcGen1Measured += modGen1;
            ModGcGen2Measured += modGen2;
            ModGcPauseMs += modGcMs;
            ModGcPauseMaxMs = Math.Max(ModGcPauseMaxMs, modGcMs);
            JitMs += jitMs;
            JitMaxMs = Math.Max(JitMaxMs, jitMs);
            GcCountWindow[slot] = gcDelta;
            long mainSelf = 0L;
            long offSelf = 0L;
            for (int i = 0; i < Mods.Count; i++)
                Mods[i].FlushFrame(slot, ref mainSelf, ref offSelf);
            MainSelfWindow[slot] = mainSelf;
            OffSelfWindow[slot] = offSelf;
            TotalMainSelfTicks += mainSelf;
            TotalOffSelfTicks += offSelf;
            Cursor = (slot + 1) % WindowSize;
            if (FramesObserved < WindowSize)
                FramesObserved++;
            TotalFrames++;
            CountRaidFrame();
            TotalFixedSteps += pendingFixedSteps;
            pendingFixedSteps = 0;
            MeasuredSeconds += frameMs / 1000.0;
            FrameTimes.Record(frameMs);
            if (lastFrameInRaid)
                RaidFrameTimes.Record(frameMs);

            double windowSeconds = Sum(FrameMsWindow, FramesObserved) / 1000.0;
            if (windowSeconds > 0.0)
            {
                AllocMbS = Sum(AllocBytesWindow, FramesObserved) / 1_000_000.0 / windowSeconds;
                ModAllocMbS = Sum(ModAllocBytesWindow, FramesObserved) / 1_000_000.0 / windowSeconds;
                GcPerSecond = Sum(GcCountWindow, FramesObserved) / windowSeconds;
            }

            if (MeasuredSeconds - growthSampledAt >= GrowthSampleSeconds)
                SampleGrowth();
            Instrumenter.CheckVanillaCoverageIfDue();
            float threshold = Plugin.SpikeThresholdMs.Value;
            if (threshold > 0f && FramesObserved >= 30
                && frameMs >= threshold && frameMs >= AverageFrameMs() * 1.5f)
            {
                CaptureSpike(slot, frameMs, gcRan, stagesValid);
                SpikeEntry spike = Spikes[Spikes.Count - 1];
                spike.ModGcMs = modGcMs;
                spike.ModGcGen = modGen2 > 0 ? 2 : modGen1 > 0 ? 1 : modCollections > 0 ? 0 : -1;
                spike.ModGcBackground = modGcBackground;
                spike.JitMs = jitMs;
                spike.GameGcMs = gameGcMs;
                Spikes[Spikes.Count - 1].Middle = previousFlush + (flushedAt - previousFlush) / 2;
            }
        }
        private static void TakeFrameTimings()
        {
            int count = FrameTimings.Read(timings);
            for (int i = 0; i < count; i++)
            {
                if (timings[i].Start < ignoreTimingsBefore)
                    continue;
                FrameLimit.Clean(ref timings[i]);
                long end = timings[i].Start + (long)(timings[i].FrameMs / MsPerTick);
                bool frozen = false;
                foreach (long middle in FrozenFrames)
                    frozen |= middle >= timings[i].Start && middle < end;
                if (frozen)
                    continue;
                Limit.Record(timings[i]);
                for (int k = Spikes.Count - 1; k >= 0 && k >= Spikes.Count - 8; k--)
                    if (Spikes[k].Middle >= timings[i].Start && Spikes[k].Middle < end)
                        Spikes[k].Timing = timings[i];
            }
        }
        internal const double GrowthSampleSeconds = 20.0;

        private static double growthSampledAt;
        private static long growthFrames;
        private static long growthFixedSteps;
        private static void SampleGrowth()
        {
            long frames = TotalFrames - growthFrames;
            long steps = TotalFixedSteps - growthFixedSteps;
            growthSampledAt = MeasuredSeconds;
            growthFrames = TotalFrames;
            growthFixedSteps = TotalFixedSteps;

            for (int i = 0; i < Mods.Count; i++)
            {
                List<MethodStats> methods = Mods[i].Methods;
                for (int k = 0; k < methods.Count; k++)
                {
                    MethodStats m = methods[k];
                    if (m.Growth == null)
                        continue;
                    long calls = m.TotalCalls - m.GrowthCalls;
                    m.GrowthCalls = m.TotalCalls;
                    if (!m.GrowthPrimed)
                    {
                        m.GrowthPrimed = true;
                        continue;
                    }
                    long per = m.Kind == "FixedUpdate" ? steps : frames;
                    if (per > 0L)
                        m.Growth.Feed((double)calls / per, MeasuredSeconds);
                }
            }
        }
        internal const int MaxSpikes = 200;
        internal const int SpikesInSnapshot = 20;

        internal sealed class SpikeEntry
        {
            internal string Time;
            internal DateTime When;
            internal long Frame;
            internal double Seconds;
            internal float FrameMs;
            internal bool? InRaid;
            internal bool Gc;
            internal double ModGcMs = double.NaN;
            internal int ModGcGen = -1;
            internal bool ModGcBackground;
            internal double JitMs = double.NaN;
            internal double GameGcMs = double.NaN;
            internal long Middle;
            internal FrameLimit.Timing? Timing;
            internal List<SpikeContributor> Top;
            internal double[] Stages;
        }

        internal sealed class SpikeContributor
        {
            internal string Mod;
            internal double Ms;
            internal double AllThreadsMs;
            internal string Method;
            internal double MethodMs;
            internal double MethodAllThreadsMs;
        }
        internal static readonly List<SpikeEntry> Spikes = new List<SpikeEntry>();

        private static void CaptureSpike(int slot, float frameMs, bool gcRan, bool stagesValid)
        {
            var mods = new List<ModStats>();
            for (int i = 0; i < Mods.Count; i++)
                if (Mods[i].MainSelfWindow[slot] * MsPerTick >= 0.05)
                    mods.Add(Mods[i]);
            mods.Sort((a, b) => b.MainSelfWindow[slot].CompareTo(a.MainSelfWindow[slot]));
            if (mods.Count > 3)
                mods.RemoveRange(3, mods.Count - 3);
            var contributors = new List<SpikeContributor>(mods.Count);
            foreach (ModStats mod in mods)
            {
                MethodStats top = mod.TopOfFrame(slot);
                contributors.Add(new SpikeContributor
                {
                    Mod = mod.Name,
                    Ms = mod.MainSelfWindow[slot] * MsPerTick,
                    AllThreadsMs = mod.SelfWindow[slot] * MsPerTick,
                    Method = top?.DisplayName,
                    MethodMs = top != null ? top.MainSelfAt(slot) * MsPerTick : 0.0,
                    MethodAllThreadsMs = top != null ? top.SelfWindow[slot] * MsPerTick : 0.0,
                });
            }

            DateTime now = DateTime.Now;
            Spikes.Add(new SpikeEntry
            {
                Time = now.ToString("HH:mm:ss"),
                When = now,
                Frame = TotalFrames,
                Seconds = MeasuredSeconds,
                FrameMs = frameMs,
                InRaid = RaidProbe.Available ? lastFrameInRaid : (bool?)null,
                Gc = gcRan,
                Top = contributors,
                Stages = stagesValid ? (double[])StageMs.Clone() : null,
            });
            SpikeCount++;
            if (lastFrameInRaid)
                RaidSpikeCount++;
            if (Spikes.Count > MaxSpikes)
                Spikes.RemoveAt(0);
        }
        internal static void ResetWindows()
        {
            Array.Clear(FrameMsWindow, 0, WindowSize);
            Array.Clear(AllocBytesWindow, 0, WindowSize);
            Array.Clear(ModAllocBytesWindow, 0, WindowSize);
            Array.Clear(MainSelfWindow, 0, WindowSize);
            Array.Clear(OffSelfWindow, 0, WindowSize);
            Array.Clear(GcCountWindow, 0, WindowSize);
            for (int i = 0; i < Mods.Count; i++)
                Mods[i].ResetWindow();
            Limit.ClearWindow();
            Cursor = 0;
            FramesObserved = 0;
        }
        internal static void ResetAll()
        {
            if (CaptureHeld)
                Plugin.Log.LogInfo("counters reset while a headless capture is running - "
                    + "the next export starts over (reset_count goes up, its delta is since the reset)");
            ResetWindows();
            Spikes.Clear();
            SpikeCount = 0L;
            RaidSpikeCount = 0L;
            Raids.Reset();
            FrameTimes.Reset();
            RaidFrameTimes.Reset();
            MemorySource.ResetMinima();
            Limit.Reset();
            for (int i = 0; i < Mods.Count; i++)
                Mods[i].ResetTotals();
            TotalMainSelfTicks = 0L;
            TotalOffSelfTicks = 0L;
            TotalFrames = 0L;
            MeasuredSeconds = 0.0;
            RaidFrames = 0L;
            ModAllocBytes = 0L;
            TotalFixedSteps = 0L;
            growthSampledAt = 0.0;
            growthFrames = 0L;
            growthFixedSteps = 0L;
            ResetCount++;
            GcCollectionsAtReset = GcCount();
            ModGcMeasured = 0;
            ModGcGen1Measured = 0;
            ModGcGen2Measured = 0;
            ModGcPauseMs = 0.0;
            ModGcPauseMaxMs = 0.0;
            JitMs = 0.0;
            JitMaxMs = 0.0;
            HeapPeakMb = HeapMb;
            lastGcModeLogTime = double.NegativeInfinity;
            SkippedFrames = 0L;
            DiscardNextFlush = true;
            ExportFrames = 0L;
            ExportSeconds = 0.0;
            ExportRaidFrames = 0L;
            ExportSpikeCount = 0L;
            ExportRaidSpikeCount = 0L;
            ExportModAllocBytes = 0L;
            ResetSinceExport = true;
        }
        internal static int GcCount() => GcHeapSource.Collections();

        internal static float AverageFrameMs()
        {
            int n = FramesObserved;
            if (n == 0)
                return 0f;
            float sum = 0f;
            for (int i = 0; i < n; i++)
                sum += FrameMsWindow[i];
            return sum / n;
        }

        internal static long Sum(long[] window, int frames)
        {
            long sum = 0L;
            for (int i = 0; i < frames; i++)
                sum += window[i];
            return sum;
        }

        internal static int Sum(int[] window, int frames)
        {
            int sum = 0;
            for (int i = 0; i < frames; i++)
                sum += window[i];
            return sum;
        }

        internal static float Sum(float[] window, int frames)
        {
            float sum = 0f;
            for (int i = 0; i < frames; i++)
                sum += window[i];
            return sum;
        }

        internal static long Max(long[] window, int frames)
        {
            long max = 0L;
            for (int i = 0; i < frames; i++)
                if (window[i] > max)
                    max = window[i];
            return max;
        }
    }
}
