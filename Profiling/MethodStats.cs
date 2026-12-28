using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;

namespace ModProfiler.Profiling
{
    internal sealed class MethodStats
    {
        internal readonly MethodBase Method;
        internal string DisplayName;
        internal readonly string Category;
        internal string Kind;
        internal readonly ModStats Mod;
        internal string NestedUnder;
        internal List<MethodBase> Targets;
        internal long FramesAtCreation;
        private long _mainTicks;
        private long _mainSelfTicks;
        private long _mainCalls;
        private long _mainExceptions;
        private long _mainBytes;
        private long _mainSelfBytes;
        private long _offTicks;
        private long _offSelfTicks;
        private long _offCalls;
        private long _offExceptions;
        private long _offBytes;
        private long _offSelfBytes;
        internal readonly long[] TicksWindow = new long[ProfilerCore.WindowSize];
        internal readonly long[] SelfWindow = new long[ProfilerCore.WindowSize];
        internal readonly long[] CallsWindow = new long[ProfilerCore.WindowSize];
        internal readonly long[] SelfBytesWindow = GcHeapSource.ModHeapIsSeparate ? new long[ProfilerCore.WindowSize] : null;

        internal long TotalTicks;
        internal long TotalSelfTicks;
        internal long TotalCalls;
        internal long TotalBytes;
        internal long TotalSelfBytes;
        internal long OffThreadTicks;
        internal long OffThreadCalls;
        internal long TotalExceptions;
        internal long MaxMainFrameTicks;
        internal long ExportTicks;
        internal long ExportSelfTicks;
        internal long ExportCalls;
        internal long ExportExceptions;
        internal long ExportBytes;
        internal long ExportSelfBytes;
        internal int SeenAtExport;
        internal readonly GrowthTracker Growth;
        internal long GrowthCalls;
        internal bool GrowthPrimed;

        internal MethodStats(MethodBase method, string displayName, string category, string kind, ModStats mod,
            string nestedUnder = null)
        {
            Method = method;
            DisplayName = displayName;
            Category = category;
            Kind = kind;
            Mod = mod;
            NestedUnder = nestedUnder;
            FramesAtCreation = ProfilerCore.TotalFrames;
            if (category == "Unity" && (kind == "Update" || kind == "LateUpdate" || kind == "FixedUpdate"))
                Growth = new GrowthTracker();
        }
        internal void Record(long ticks, long selfTicks, bool mainThread, bool threw, long bytes, long selfBytes)
        {
            if (mainThread)
            {
                _mainTicks += ticks;
                _mainSelfTicks += selfTicks;
                _mainCalls++;
                _mainBytes += bytes;
                _mainSelfBytes += selfBytes;
                if (threw)
                    _mainExceptions++;
                return;
            }

            Interlocked.Add(ref _offTicks, ticks);
            Interlocked.Add(ref _offSelfTicks, selfTicks);
            Interlocked.Increment(ref _offCalls);
            if (threw)
                Interlocked.Increment(ref _offExceptions);
            if (bytes != 0L)
                Interlocked.Add(ref _offBytes, bytes);
            if (selfBytes != 0L)
                Interlocked.Add(ref _offSelfBytes, selfBytes);
        }
        internal void FlushFrame(int slot, out long mainSelfTicks, out long offSelfTicks, out long calls, out long selfBytes)
        {
            Drain(out long ticks, out mainSelfTicks, out offSelfTicks, out calls, out selfBytes);
            TicksWindow[slot] = ticks;
            SelfWindow[slot] = mainSelfTicks + offSelfTicks;
            CallsWindow[slot] = calls;
            if (SelfBytesWindow != null)
                SelfBytesWindow[slot] = selfBytes;
        }
        internal void FlushTotalsOnly(out long mainSelfTicks, out long offSelfTicks, out long calls)
        {
            Drain(out long _, out mainSelfTicks, out offSelfTicks, out calls, out long _);
        }

        private void Drain(out long ticks, out long mainSelfTicks, out long offSelfTicks, out long calls, out long selfBytes)
        {
            TotalExceptions += _mainExceptions + Interlocked.Exchange(ref _offExceptions, 0L);
            _mainExceptions = 0L;

            long mainTicks = _mainTicks;
            long mainCalls = _mainCalls;
            mainSelfTicks = _mainSelfTicks;
            long bytes = _mainBytes;
            selfBytes = _mainSelfBytes;
            _mainTicks = 0L;
            _mainCalls = 0L;
            _mainSelfTicks = 0L;
            _mainBytes = 0L;
            _mainSelfBytes = 0L;

            long offTicks = Interlocked.Exchange(ref _offTicks, 0L);
            long offCalls = Interlocked.Exchange(ref _offCalls, 0L);
            offSelfTicks = Interlocked.Exchange(ref _offSelfTicks, 0L);
            bytes += Interlocked.Exchange(ref _offBytes, 0L);
            selfBytes += Interlocked.Exchange(ref _offSelfBytes, 0L);

            ticks = mainTicks + offTicks;
            calls = mainCalls + offCalls;
            TotalTicks += ticks;
            TotalSelfTicks += mainSelfTicks + offSelfTicks;
            TotalCalls += calls;
            TotalBytes += bytes;
            TotalSelfBytes += selfBytes;
            OffThreadTicks += offTicks;
            OffThreadCalls += offCalls;
            if (mainTicks > MaxMainFrameTicks)
                MaxMainFrameTicks = mainTicks;
        }
        internal void DropPending()
        {
            _mainTicks = 0L;
            _mainSelfTicks = 0L;
            _mainCalls = 0L;
            _mainExceptions = 0L;
            _mainBytes = 0L;
            _mainSelfBytes = 0L;
            Interlocked.Exchange(ref _offTicks, 0L);
            Interlocked.Exchange(ref _offSelfTicks, 0L);
            Interlocked.Exchange(ref _offCalls, 0L);
            Interlocked.Exchange(ref _offExceptions, 0L);
            Interlocked.Exchange(ref _offBytes, 0L);
            Interlocked.Exchange(ref _offSelfBytes, 0L);
        }

        internal void ResetWindow()
        {
            DropPending();
            Array.Clear(TicksWindow, 0, TicksWindow.Length);
            Array.Clear(SelfWindow, 0, SelfWindow.Length);
            Array.Clear(CallsWindow, 0, CallsWindow.Length);
            if (SelfBytesWindow != null)
                Array.Clear(SelfBytesWindow, 0, SelfBytesWindow.Length);
        }

        internal void ResetTotals()
        {
            TotalTicks = 0L;
            TotalSelfTicks = 0L;
            TotalCalls = 0L;
            TotalBytes = 0L;
            TotalSelfBytes = 0L;
            OffThreadTicks = 0L;
            OffThreadCalls = 0L;
            TotalExceptions = 0L;
            MaxMainFrameTicks = 0L;
            FramesAtCreation = 0L;
            ExportTicks = 0L;
            ExportSelfTicks = 0L;
            ExportCalls = 0L;
            ExportExceptions = 0L;
            ExportBytes = 0L;
            ExportSelfBytes = 0L;
            Growth?.Reset();
            GrowthCalls = 0L;
            GrowthPrimed = false;
        }
        internal long FramesSeen()
        {
            long frames = ProfilerCore.TotalFrames - FramesAtCreation;
            return frames > 0L ? frames : 0L;
        }
        internal double WindowAvgMs(int frames)
        {
            return ProfilerCore.Sum(SelfWindow, frames) * ProfilerCore.MsPerTick / frames;
        }

        internal double WindowMaxMs(int frames)
        {
            return ProfilerCore.Max(SelfWindow, frames) * ProfilerCore.MsPerTick;
        }
        internal double WindowInclusiveMs(int frames)
        {
            return ProfilerCore.Sum(TicksWindow, frames) * ProfilerCore.MsPerTick / frames;
        }

        internal double WindowCallsPerFrame(int frames)
        {
            return (double)ProfilerCore.Sum(CallsWindow, frames) / frames;
        }
        internal double WindowKbPerFrame(int frames)
        {
            return SelfBytesWindow == null ? 0.0 : ProfilerCore.Sum(SelfBytesWindow, frames) / 1000.0 / frames;
        }
    }
}
