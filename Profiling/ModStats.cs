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
        internal readonly long[] MainSelfWindow = new long[ProfilerCore.WindowSize];
        internal readonly long[] CallsWindow = new long[ProfilerCore.WindowSize];
        internal readonly long[] SelfBytesWindow = new long[ProfilerCore.WindowSize];

        internal long TotalSelfTicks;
        internal long TotalMainSelfTicks;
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
            long selfMain = 0L;
            long calls = 0L;
            long bytes = 0L;
            for (int i = 0; i < Methods.Count; i++)
            {
                Methods[i].FlushFrame(slot, out long main, out long off, out long c, out long b);
                self += main + off;
                selfMain += main;
                offSelfTicks += off;
                calls += c;
                bytes += b;
            }
            mainSelfTicks += selfMain;
            SelfWindow[slot] = self;
            MainSelfWindow[slot] = selfMain;
            CallsWindow[slot] = calls;
            SelfBytesWindow[slot] = bytes;
            TotalSelfTicks += self;
            TotalMainSelfTicks += selfMain;
            TotalCalls += calls;
        }
        internal void FlushTotalsOnly(ref long mainSelfTicks, ref long offSelfTicks)
        {
            for (int i = 0; i < Methods.Count; i++)
            {
                Methods[i].FlushTotalsOnly(out long main, out long off, out long calls);
                TotalSelfTicks += main + off;
                TotalMainSelfTicks += main;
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
            Array.Clear(MainSelfWindow, 0, MainSelfWindow.Length);
            Array.Clear(CallsWindow, 0, CallsWindow.Length);
            Array.Clear(SelfBytesWindow, 0, SelfBytesWindow.Length);
            for (int i = 0; i < Methods.Count; i++)
                Methods[i].ResetWindow();
        }

        internal void ResetTotals()
        {
            TotalSelfTicks = 0L;
            TotalMainSelfTicks = 0L;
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
            return ProfilerCore.Max(MainSelfWindow, frames) * ProfilerCore.MsPerTick;
        }
        internal double WindowMainAvgMs(int frames)
        {
            return ProfilerCore.Sum(MainSelfWindow, frames) * ProfilerCore.MsPerTick / frames;
        }
        internal MethodStats TopOfFrame(int slot)
        {
            MethodStats top = null;
            long most = 0L;
            for (int i = 0; i < Methods.Count; i++)
            {
                long main = Methods[i].MainSelfAt(slot);
                if (main > most)
                {
                    most = main;
                    top = Methods[i];
                }
            }
            return top;
        }

        internal double WindowCallsPerFrame(int frames)
        {
            return (double)ProfilerCore.Sum(CallsWindow, frames) / frames;
        }

        internal double WindowKbPerFrame(int frames)
        {
            return ProfilerCore.Sum(SelfBytesWindow, frames) / 1000.0 / frames;
        }
        internal MethodStats TopAllocator(int frames)
        {
            MethodStats top = null;
            double most = 0.1;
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
