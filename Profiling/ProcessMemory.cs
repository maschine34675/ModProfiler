using System;
using System.Runtime.InteropServices;

namespace ModProfiler.Profiling
{
    internal static class ProcessMemory
    {
        internal struct Reading
        {
            internal double PrivateMb;
            internal double PrivatePeakMb;
            internal double WorkingSetMb;
            internal double RamAvailableMb;
            internal double CommitAvailableMb;

            internal static Reading None => new Reading
            {
                PrivateMb = double.NaN,
                PrivatePeakMb = double.NaN,
                WorkingSetMb = double.NaN,
                RamAvailableMb = double.NaN,
                CommitAvailableMb = double.NaN,
            };
        }
        internal static double Lowest(double soFar, double reading)
        {
            if (double.IsNaN(reading))
                return soFar;
            return double.IsNaN(soFar) || reading < soFar ? reading : soFar;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct ProcessMemoryCountersEx
        {
            internal uint Cb;
            internal uint PageFaultCount;
            internal UIntPtr PeakWorkingSetSize;
            internal UIntPtr WorkingSetSize;
            internal UIntPtr QuotaPeakPagedPoolUsage;
            internal UIntPtr QuotaPagedPoolUsage;
            internal UIntPtr QuotaPeakNonPagedPoolUsage;
            internal UIntPtr QuotaNonPagedPoolUsage;
            internal UIntPtr PagefileUsage;
            internal UIntPtr PeakPagefileUsage;
            internal UIntPtr PrivateUsage;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MemoryStatusEx
        {
            internal uint Length;
            internal uint MemoryLoad;
            internal ulong TotalPhys;
            internal ulong AvailPhys;
            internal ulong TotalPageFile;
            internal ulong AvailPageFile;
            internal ulong TotalVirtual;
            internal ulong AvailVirtual;
            internal ulong AvailExtendedVirtual;
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool K32GetProcessMemoryInfo(IntPtr process, ref ProcessMemoryCountersEx counters, uint cb);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

        internal static readonly uint CountersSize = (uint)Marshal.SizeOf(typeof(ProcessMemoryCountersEx));
        internal static readonly uint StatusSize = (uint)Marshal.SizeOf(typeof(MemoryStatusEx));
        private static bool processCallable = true;
        private static bool systemCallable = true;
        internal static bool Available => processCallable || systemCallable;

        internal static Reading Read()
        {
            Reading r = Reading.None;
            if (processCallable)
            {
                try
                {
                    var counters = new ProcessMemoryCountersEx { Cb = CountersSize };
                    if (K32GetProcessMemoryInfo(GetCurrentProcess(), ref counters, CountersSize))
                    {
                        r.PrivateMb = Mb(Committed(counters.PrivateUsage, counters.PagefileUsage));
                        r.PrivatePeakMb = Mb(counters.PeakPagefileUsage);
                        r.WorkingSetMb = Mb(counters.WorkingSetSize);
                    }
                }
                catch (Exception e) when (CannotCall(e))
                {
                    processCallable = false;
                }
                catch (Exception)
                {
                }
            }
            if (systemCallable)
            {
                try
                {
                    var status = new MemoryStatusEx { Length = StatusSize };
                    if (GlobalMemoryStatusEx(ref status))
                    {
                        r.RamAvailableMb = status.AvailPhys / 1_000_000.0;
                        r.CommitAvailableMb = status.AvailPageFile / 1_000_000.0;
                    }
                }
                catch (Exception e) when (CannotCall(e))
                {
                    systemCallable = false;
                }
                catch (Exception)
                {
                }
            }
            return r;
        }
        internal static UIntPtr Committed(UIntPtr privateUsage, UIntPtr pagefileUsage) =>
            privateUsage.ToUInt64() != 0 ? privateUsage : pagefileUsage;
        private static bool CannotCall(Exception e) =>
            e is DllNotFoundException || e is EntryPointNotFoundException
            || e is MarshalDirectiveException || e is NotSupportedException;
        private static double Mb(UIntPtr bytes)
        {
            ulong value = bytes.ToUInt64();
            return value == 0 ? double.NaN : value / 1_000_000.0;
        }
    }
}
