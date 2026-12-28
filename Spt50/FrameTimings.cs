using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace ModProfiler.Profiling
{
    internal static class FrameTimings
    {
        internal const int Max = 4;
        private static Il2CppStructArray<FrameTiming> buffer;
        private static ulong lastStart;
        private static bool failed;
        private static bool capFailed;
        private static ProfilerRecorder mainThread;
        private static ProfilerRecorder graphicsCard;
        internal static int Read(FrameLimit.Timing[] into)
        {
            if (failed)
                return 0;
            try
            {
                if (buffer == null)
                {
                    mainThread = Start("CPU Main Thread Frame Time");
                    graphicsCard = Start("GPU Frame Time");
                    buffer = new Il2CppStructArray<FrameTiming>(Max);
                }
                FrameTimingManager.CaptureFrameTimings();
                int read = (int)FrameTimingManager.GetLatestTimings(Max, buffer);
                int capSource = read > 0 ? CapSource() : FrameLimit.CapElsewhere;
                int count = 0;
                for (int i = read - 1; i >= 0; i--)
                {
                    FrameTiming t = buffer[i];
                    if (t.frameStartTimestamp <= lastStart)
                        continue;
                    lastStart = t.frameStartTimestamp;
                    into[count++] = new FrameLimit.Timing
                    {
                        Start = (long)t.frameStartTimestamp,
                        FrameMs = t.cpuFrameTime,
                        MainMs = t.cpuMainThreadFrameTime,
                        WaitMs = t.cpuMainThreadPresentWaitTime,
                        RenderMs = t.cpuRenderThreadFrameTime,
                        GpuMs = t.gpuFrameTime,
                        CapSource = capSource,
                    };
                }
                return count;
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogWarning("Unity's frame timing cannot be read (" + e.Message + ") - what limits the frame will not be shown");
                return 0;
            }
        }
        private static int CapSource()
        {
            if (capFailed)
                return FrameLimit.CapElsewhere;
            try
            {
                if (QualitySettings.vSyncCount > 0)
                    return FrameLimit.CapVsync;
                return Application.targetFrameRate > 0 ? FrameLimit.CapFpsLimit : FrameLimit.CapElsewhere;
            }
            catch (Exception e)
            {
                capFailed = true;
                Plugin.Log.LogDebug("VSync and the frame rate limit cannot be read (" + e.Message + ") - a capped frame rate is shown without its source");
                return FrameLimit.CapElsewhere;
            }
        }

        private static ProfilerRecorder Start(string counter)
        {
            return new ProfilerRecorder(ProfilerRecorderHandle.Get(ProfilerCategory.Render, counter), 1,
                ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.WrapAroundWhenCapacityReached);
        }
    }
}
