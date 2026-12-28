namespace ModProfiler.Profiling
{
    internal static class RuntimeCosts
    {
        internal static bool Available => false;

        internal static void Sample(out double modGcMs, out double jitMs, out double gameGcMs)
        {
            modGcMs = jitMs = gameGcMs = 0.0;
        }

        internal static void Prime()
        {
        }

        internal static bool FullCollectionInBackground() => false;

        internal static string ModGcMode() => null;
    }
}
