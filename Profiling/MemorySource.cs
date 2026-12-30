using System;
using System.Diagnostics;
using UnityEngine.Profiling;

namespace ModProfiler.Profiling
{
    internal static class MemorySource
    {
        internal static ProcessMemory.Reading Process = ProcessMemory.Reading.None;
        internal static double MonoHeapMb = double.NaN;
        internal static double UnityReservedMb = double.NaN;
        internal static double RamAvailableMinMb = double.NaN;
        internal static double CommitAvailableMinMb = double.NaN;

        private static bool monoHeapUsable;
        private static bool unityReservedUsable;
        private static long lastSampleTicks;
        internal static void Validate()
        {
            monoHeapUsable = Probe(() => Profiler.GetMonoHeapSizeLong());
            unityReservedUsable = Probe(() => Profiler.GetTotalReservedMemoryLong());
            Refresh();
            ResetMinima();

            double usedMb = double.NaN;
            try
            {
                usedMb = Profiler.GetMonoUsedSizeLong() / 1_000_000.0;
            }
            catch (Exception)
            {
            }
            double managedMb = GC.GetTotalMemory(false) / 1_000_000.0;
            string heaps = "game heap " + Show(MonoHeapMb) + " (used " + Show(usedMb) + "), mods' heap " + Show(managedMb);
            Plugin.Log.LogInfo("Memory: process " + Show(Process.PrivateMb) + " committed (peak "
                + Show(Process.PrivatePeakMb) + "), working set " + Show(Process.WorkingSetMb)
                + "; machine " + Show(Process.RamAvailableMb) + " RAM and " + Show(Process.CommitAvailableMb)
                + " commit available; " + heaps + "; Unity reserved " + Show(UnityReservedMb));
        }
        internal static void Refresh()
        {
            lastSampleTicks = Stopwatch.GetTimestamp();
            if (ProcessMemory.Available)
            {
                Process = ProcessMemory.Read();
                RamAvailableMinMb = ProcessMemory.Lowest(RamAvailableMinMb, Process.RamAvailableMb);
                CommitAvailableMinMb = ProcessMemory.Lowest(CommitAvailableMinMb, Process.CommitAvailableMb);
            }
            if (monoHeapUsable)
                MonoHeapMb = Read(() => Profiler.GetMonoHeapSizeLong(), ref monoHeapUsable);
            if (unityReservedUsable)
                UnityReservedMb = Read(() => Profiler.GetTotalReservedMemoryLong(), ref unityReservedUsable);
        }
        internal static void ResetMinima()
        {
            RamAvailableMinMb = double.NaN;
            CommitAvailableMinMb = double.NaN;
        }
        internal static void Tick()
        {
            if (Stopwatch.GetTimestamp() - lastSampleTicks >= Stopwatch.Frequency)
                Refresh();
        }

        private static bool Probe(Func<long> counter)
        {
            try
            {
                return counter() > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static double Read(Func<long> counter, ref bool usable)
        {
            try
            {
                long bytes = counter();
                return bytes > 0 ? bytes / 1_000_000.0 : double.NaN;
            }
            catch (Exception)
            {
                usable = false;
                return double.NaN;
            }
        }

        private static string Show(double mb) => double.IsNaN(mb) ? "n/a" : mb.ToString("F0") + " MB";
    }
}
