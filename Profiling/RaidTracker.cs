using System;

namespace ModProfiler.Profiling
{
    internal enum RaidPhase
    {
        NotRaid,
        Waiting,
        Running,
    }
    internal sealed class RaidTracker
    {
        private long world;
        private bool settled;
        private bool running;
        internal bool Feed(long worldNow, Func<RaidPhase> classify)
        {
            if (worldNow == 0L)
            {
                Forget();
                return false;
            }
            if (worldNow != world)
            {
                world = worldNow;
                settled = false;
                running = false;
            }
            if (!settled)
            {
                RaidPhase phase = classify();
                running = phase == RaidPhase.Running;
                settled = phase != RaidPhase.Waiting;
            }
            return running;
        }
        internal void Forget()
        {
            world = 0L;
            settled = false;
            running = false;
        }
    }
}
