using System;
using System.Collections.Generic;
using System.Reflection;

namespace ModProfiler.Profiling
{
    internal sealed class ModStats
    {
        internal readonly string Name;
        internal readonly Assembly Assembly;
        internal readonly List<MethodStats> Methods = new List<MethodStats>();
        internal readonly long[] SelfWindow = new long[ProfilerCore.WindowSize];
        internal readonly long[] CallsWindow = new long[ProfilerCore.WindowSize];
        internal readonly long[] SelfBytesWindow = GcHeapSource.ModHeapIsSeparate ? new long[ProfilerCore.WindowSize] : null;

        internal long TotalSelfTicks;
        internal long TotalCalls;

        internal ModStats(string name, Assembly assembly)
        {
            Name = name;
            Assembly = assembly;
        }
        internal long TotalExceptions()
        {
            long sum = 0L;
            for (int i = 0; i < Methods.Count; i++)
                if (Methods[i].NestedUnder == null)
                    sum += Methods[i].TotalExceptions;
            return sum;
        }
        internal void FlushFrame(int slot, ref long mainSelfTicks, ref long offSelfTicks)
        {
            long self = 0L;
            long calls = 0L;
            long bytes = 0L;
            for (int i = 0; i < Methods.Count; i++)
            {
                Methods[i].FlushFrame(slot, out long main, out long off, out long c, out long b);
                self += main + off;
                mainSelfTicks += main;
                offSelfTicks += off;
                calls += c;
                bytes += b;
            }
            SelfWindow[slot] = self;
            CallsWindow[slot] = calls;
            if (SelfBytesWindow != null)
                SelfBytesWindow[slot] = bytes;
            TotalSelfTicks += self;
            TotalCalls += calls;
        }
        internal void FlushTotalsOnly(ref long mainSelfTicks, ref long offSelfTicks)
        {
            for (int i = 0; i < Methods.Count; i++)
            {
                Methods[i].FlushTotalsOnly(out long main, out long off, out long calls);
                TotalSelfTicks += main + off;
                mainSelfTicks += main;
                offSelfTicks += off;
                TotalCalls += calls;
            }
        }

        internal void DropPending()
        {
            for (int i = 0; i < Methods.Count; i++)
                Methods[i].DropPending();
        }

        internal void ResetWindow()
        {
            Array.Clear(SelfWindow, 0, SelfWindow.Length);
            Array.Clear(CallsWindow, 0, CallsWindow.Length);
            if (SelfBytesWindow != null)
                Array.Clear(SelfBytesWindow, 0, SelfBytesWindow.Length);
            for (int i = 0; i < Methods.Count; i++)
                Methods[i].ResetWindow();
        }

        internal void ResetTotals()
        {
            TotalSelfTicks = 0L;
            TotalCalls = 0L;
            for (int i = 0; i < Methods.Count; i++)
                Methods[i].ResetTotals();
        }

        internal double WindowAvgMs(int frames)
        {
            return ProfilerCore.Sum(SelfWindow, frames) * ProfilerCore.MsPerTick / frames;
        }

        internal double WindowMaxMs(int frames)
        {
            return ProfilerCore.Max(SelfWindow, frames) * ProfilerCore.MsPerTick;
        }

        internal double WindowCallsPerFrame(int frames)
        {
            return (double)ProfilerCore.Sum(CallsWindow, frames) / frames;
        }

        internal double WindowKbPerFrame(int frames)
        {
            return SelfBytesWindow == null ? 0.0 : ProfilerCore.Sum(SelfBytesWindow, frames) / 1000.0 / frames;
        }
        internal MethodStats TopAllocator(int frames)
        {
            MethodStats top = null;
            double most = 0.1;
            if (SelfBytesWindow != null)
                for (int i = 0; i < Methods.Count; i++)
                {
                    double kb = Methods[i].WindowKbPerFrame(frames);
                    if (kb >= most)
                    {
                        most = kb;
                        top = Methods[i];
                    }
                }
            return top;
        }
    }
}
