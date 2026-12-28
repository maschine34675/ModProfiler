using System;
using Il2CppInterop.Runtime;

namespace ModProfiler.Profiling
{
    internal static class GcHeapSource
    {
        internal static bool Available { get; private set; } = true;
        internal static bool PerThreadCounter => false;
        internal static string SourceName => "heap-delta";
        internal static bool ModHeapIsSeparate => true;

        internal static void Validate()
        {
            try
            {
                Available = IL2CPP.il2cpp_gc_get_used_size() > 0L;
                Il2CppSystem.GC.CollectionCount(0);
            }
            catch (Exception e)
            {
                Available = false;
                Plugin.Log.LogWarning("the size of the game's heap cannot be read (" + e.Message + ") - it will read as n/a.");
            }
        }
        internal static long UsedBytes() => Available ? IL2CPP.il2cpp_gc_get_used_size() : 0L;
        internal static int Collections() => Available ? Il2CppSystem.GC.CollectionCount(0) : 0;
        internal static long SampleBytes() => UsedBytes();
        internal static long ModUsedBytes() => GC.GetTotalMemory(false);
        internal static int ModCollections() => GC.CollectionCount(0);
        internal static int ModCollections(int generation) => GC.CollectionCount(generation);
        internal static long ModAllocatedBytes() => GC.GetTotalAllocatedBytes(false);
    }
}
