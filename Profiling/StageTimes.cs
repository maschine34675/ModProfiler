using System;

namespace ModProfiler.Profiling
{
    internal sealed class StageTimes
    {
        internal const int EarlyUpdate = 0;
        internal const int FixedUpdate = 1;
        internal const int PreUpdate = 2;
        internal const int Update = 3;
        internal const int PreLateUpdate = 4;
        internal const int PostLateUpdate = 5;
        internal const int Count = 6;
        internal const int Other = 6;
        internal static readonly string[] JsonNames =
        {
            "early_update_ms", "fixed_update_ms", "pre_update_ms", "update_ms",
            "pre_late_update_ms", "post_late_update_ms", "other_ms",
        };

        private const int RequiredEachFrame =
            (1 << EarlyUpdate) | (1 << PreUpdate) | (1 << Update) | (1 << PreLateUpdate) | (1 << PostLateUpdate);
        private readonly long[] open = new long[Count];
        private readonly long[] ticks = new long[Count];
        private int completed;
        private int fixedStarts;
        private int fixedEnds;
        private bool broken;

        internal void Start(int stage, long now)
        {
            if (open[stage] != 0)
                broken = true;
            open[stage] = now;
            if (stage == FixedUpdate)
                fixedStarts++;
        }

        internal void End(int stage, long now)
        {
            long started = open[stage];
            if (started == 0)
            {
                broken = true;
                return;
            }
            ticks[stage] += now - started;
            open[stage] = 0;
            completed |= 1 << stage;
            if (stage == FixedUpdate)
                fixedEnds++;
        }
        internal bool Collect(double frameMs, double msPerTick, double[] ms, int fixedSteps)
        {
            bool valid = !broken && (completed & RequiredEachFrame) == RequiredEachFrame
                         && fixedStarts == fixedEnds && fixedEnds >= fixedSteps;
            for (int i = 0; i < Count; i++)
            {
                if (open[i] != 0)
                    valid = false;
            }
            if (valid)
            {
                double sum = 0.0;
                for (int i = 0; i < Count; i++)
                {
                    ms[i] = ticks[i] * msPerTick;
                    sum += ms[i];
                }
                ms[Other] = Math.Max(0.0, frameMs - sum);
            }
            Array.Clear(open, 0, Count);
            Array.Clear(ticks, 0, Count);
            completed = 0;
            fixedStarts = 0;
            fixedEnds = 0;
            broken = false;
            return valid;
        }
    }
}
