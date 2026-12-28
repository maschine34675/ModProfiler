using System;

namespace ModProfiler.Profiling
{
    internal sealed class FrameLimit
    {
        internal const int MainThread = 0;
        internal const int RenderThread = 1;
        internal const int Gpu = 2;
        internal const int Cap = 3;
        internal const int Balanced = 4;
        internal const int Unknown = 5;
        internal const int Count = 6;
        internal static readonly string[] JsonNames = { "main_thread", "render_thread", "gpu", "frame_cap", "balanced", "unknown" };
        internal const int CapElsewhere = 0;
        internal const int CapFpsLimit = 1;
        internal const int CapVsync = 2;
        internal const int CapSources = 3;

        private const double NearFull = 0.8;
        private const double WaitedMs = 0.5;
        internal struct Timing
        {
#pragma warning disable CS0649
            internal long Start;
            internal int CapSource;
#pragma warning restore CS0649
            internal double FrameMs;
            internal double MainMs;
            internal double WaitMs;
            internal double RenderMs;
            internal double GpuMs;
        }

        private readonly Timing[] window;
        private readonly int[] verdicts;
        private int cursor;
        internal int Observed { get; private set; }
        internal readonly long[] Totals = new long[Count];
        internal Timing Sum;
        internal long TotalFrames { get; private set; }
        internal long GpuFrames { get; private set; }
        internal readonly long[] CapTotals = new long[CapSources];

        internal FrameLimit(int size)
        {
            window = new Timing[size];
            verdicts = new int[size];
        }
        internal const double NoTimeMs = 3600000.0;
        internal static void Clean(ref Timing t)
        {
            t.FrameMs = Clean(t.FrameMs);
            t.MainMs = Clean(t.MainMs);
            t.WaitMs = Clean(t.WaitMs);
            t.RenderMs = Clean(t.RenderMs);
            t.GpuMs = Clean(t.GpuMs);
        }
        private static double Clean(double ms) => ms >= 0.0 && ms < NoTimeMs ? ms : 0.0;

        internal static int Judge(in Timing t)
        {
            if (t.GpuMs <= 0.0 || t.MainMs <= 0.0 || t.FrameMs <= 0.0)
                return Unknown;
            double full = t.FrameMs * NearFull;
            bool cpu = t.MainMs > full || t.RenderMs > full;
            bool gpu = t.GpuMs > full;
            if (gpu != cpu)
                return gpu ? Gpu : t.MainMs >= t.RenderMs ? MainThread : RenderThread;
            return !gpu && t.WaitMs > WaitedMs ? Cap : Balanced;
        }

        internal void Record(in Timing t)
        {
            int verdict = Judge(t);
            window[cursor] = t;
            verdicts[cursor] = verdict;
            cursor = (cursor + 1) % window.Length;
            if (Observed < window.Length)
                Observed++;
            Totals[verdict]++;
            TotalFrames++;
            Sum.FrameMs += t.FrameMs;
            Sum.MainMs += t.MainMs;
            Sum.WaitMs += t.WaitMs;
            Sum.RenderMs += t.RenderMs;
            Sum.GpuMs += t.GpuMs;
            if (t.GpuMs > 0.0)
                GpuFrames++;
            if (verdict == Cap)
                CapTotals[Source(t)]++;
        }

        private static int Source(in Timing t) => t.CapSource > 0 && t.CapSource < CapSources ? t.CapSource : CapElsewhere;
        internal int CapSourceInWindow()
        {
            int vsync = 0;
            int limit = 0;
            int elsewhere = 0;
            for (int i = 0; i < Observed; i++)
            {
                if (verdicts[i] != Cap)
                    continue;
                int source = Source(window[i]);
                if (source == CapVsync)
                    vsync++;
                else if (source == CapFpsLimit)
                    limit++;
                else
                    elsewhere++;
            }
            if (vsync > limit && vsync > elsewhere)
                return CapVsync;
            return limit > elsewhere ? CapFpsLimit : CapElsewhere;
        }
        internal bool Summary(out int verdict, out double share, out Timing average)
        {
            verdict = Unknown;
            share = 0.0;
            average = default;
            if (Observed == 0)
                return false;
            for (int v = 0; v < Count; v++)
            {
                int n = 0;
                for (int i = 0; i < Observed; i++)
                    if (verdicts[i] == v)
                        n++;
                if (n > share * Observed)
                {
                    verdict = v;
                    share = (double)n / Observed;
                }
            }
            int gpuFrames = 0;
            for (int i = 0; i < Observed; i++)
            {
                average.FrameMs += window[i].FrameMs / Observed;
                average.MainMs += window[i].MainMs / Observed;
                average.WaitMs += window[i].WaitMs / Observed;
                average.RenderMs += window[i].RenderMs / Observed;
                average.GpuMs += window[i].GpuMs;
                if (window[i].GpuMs > 0.0)
                    gpuFrames++;
            }
            if (gpuFrames > 0)
                average.GpuMs /= gpuFrames;
            return true;
        }

        internal void ClearWindow()
        {
            cursor = 0;
            Observed = 0;
        }

        internal void Reset()
        {
            ClearWindow();
            Array.Clear(Totals, 0, Count);
            Sum = default;
            TotalFrames = 0L;
            GpuFrames = 0L;
            Array.Clear(CapTotals, 0, CapSources);
        }
    }
}
