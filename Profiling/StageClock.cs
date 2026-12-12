using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace ModProfiler.Profiling
{
    internal static class StageClock
    {
        private struct EarlyUpdateEnd { }
        private struct FixedUpdateStart { }
        private struct FixedUpdateEnd { }
        private struct PreUpdateStart { }
        private struct PreUpdateEnd { }
        private struct UpdateStart { }
        private struct UpdateEnd { }
        private struct PreLateUpdateStart { }
        private struct PreLateUpdateEnd { }
        private struct PostLateUpdateStart { }
        private struct PostLateUpdateEnd { }

        private struct Mark
        {
            internal Type Phase;
            internal Type Type;
            internal bool AtEnd;
            internal PlayerLoopSystem.UpdateFunction Callback;
        }

        private const int MaxInstalls = 5;
        private static readonly Mark[] Marks =
        {
            new Mark { Phase = typeof(UnityEngine.PlayerLoop.EarlyUpdate), Type = typeof(EarlyUpdateEnd), AtEnd = true, Callback = OnEarlyUpdateEnd },
            new Mark { Phase = typeof(UnityEngine.PlayerLoop.FixedUpdate), Type = typeof(FixedUpdateStart), Callback = OnFixedUpdateStart },
            new Mark { Phase = typeof(UnityEngine.PlayerLoop.FixedUpdate), Type = typeof(FixedUpdateEnd), AtEnd = true, Callback = OnFixedUpdateEnd },
            new Mark { Phase = typeof(UnityEngine.PlayerLoop.PreUpdate), Type = typeof(PreUpdateStart), Callback = OnPreUpdateStart },
            new Mark { Phase = typeof(UnityEngine.PlayerLoop.PreUpdate), Type = typeof(PreUpdateEnd), AtEnd = true, Callback = OnPreUpdateEnd },
            new Mark { Phase = typeof(UnityEngine.PlayerLoop.Update), Type = typeof(UpdateStart), Callback = OnUpdateStart },
            new Mark { Phase = typeof(UnityEngine.PlayerLoop.Update), Type = typeof(UpdateEnd), AtEnd = true, Callback = OnUpdateEnd },
            new Mark { Phase = typeof(PreLateUpdate), Type = typeof(PreLateUpdateStart), Callback = OnPreLateUpdateStart },
            new Mark { Phase = typeof(PreLateUpdate), Type = typeof(PreLateUpdateEnd), AtEnd = true, Callback = OnPreLateUpdateEnd },
            new Mark { Phase = typeof(PostLateUpdate), Type = typeof(PostLateUpdateStart), Callback = OnPostLateUpdateStart },
            new Mark { Phase = typeof(PostLateUpdate), Type = typeof(PostLateUpdateEnd), AtEnd = true, Callback = OnPostLateUpdateEnd },
        };
        private const int FixedBits = (1 << 1) | (1 << 2);
        private const int ExpectedEachCheck = 0x7FF & ~FixedBits;

        internal static readonly StageTimes Times = new StageTimes();

        private static int ranSinceCheck;
        private static bool fixedStepSinceCheck;
        private static int installs;
        private static int presentButSilent;
        private static bool running;
        private static bool gaveUp;
        private static bool reportedError;
        internal static string State =>
            gaveUp ? "gave_up" : !running ? "missing" : !FrameClock.Aligned ? "no_frame_start" : "running";
        internal static void FixedStepRan()
        {
            fixedStepSinceCheck = true;
        }
        internal static void OnFrameStart()
        {
            if (ProfilerCore.Active && !gaveUp)
                Times.Start(StageTimes.EarlyUpdate, Stopwatch.GetTimestamp());
        }
        internal static void Check()
        {
            if (gaveUp)
                return;
            int ran = ranSinceCheck;
            ranSinceCheck = 0;
            int expected = fixedStepSinceCheck ? ExpectedEachCheck | FixedBits : ExpectedEachCheck;
            fixedStepSinceCheck = false;
            if ((ran & expected) == expected)
            {
                running = true;
                presentButSilent = 0;
                return;
            }
            running = false;
            Repair();
        }

        private static void Repair()
        {
            try
            {
                PlayerLoopSystem root = PlayerLoop.GetCurrentPlayerLoop();
                bool missing = false;
                foreach (Mark mark in Marks)
                    missing |= !Contains(root, mark.Type);
                if (!missing)
                {
                    if (++presentButSilent >= 3)
                        GiveUp("the frame stage marks are in Unity's player loop but do not run - spikes are logged without stages");
                    return;
                }
                presentButSilent = 0;

                if (installs >= MaxInstalls)
                {
                    GiveUp("the frame stage marks keep being removed from Unity's player loop (another mod resets it) - " +
                           "spikes are logged without stages");
                    return;
                }

                bool any = false;
                foreach (Mark mark in Marks)
                {
                    if (!Contains(root, mark.Type))
                        any |= Insert(ref root, mark);
                }
                if (!any)
                {
                    GiveUp("no player-loop phases found to mark - spikes are logged without stages");
                    return;
                }
                PlayerLoop.SetPlayerLoop(root);
                installs++;
                ranSinceCheck = 0;
                if (installs > 1)
                    Plugin.Log.LogInfo("the frame stage marks had been removed from Unity's player loop and were inserted again");
            }
            catch (Exception e)
            {
                GiveUp("could not insert the frame stage marks into Unity's player loop (" + e.Message +
                       ") - spikes are logged without stages");
            }
        }

        private static void GiveUp(string reason)
        {
            gaveUp = true;
            running = false;
            Plugin.Log.LogWarning(reason);
        }

        private static bool Contains(PlayerLoopSystem system, Type markType)
        {
            if (system.type == markType)
                return true;
            if (system.subSystemList == null)
                return false;
            foreach (PlayerLoopSystem sub in system.subSystemList)
            {
                if (Contains(sub, markType))
                    return true;
            }
            return false;
        }

        private static bool Insert(ref PlayerLoopSystem root, Mark mark)
        {
            if (root.subSystemList == null)
                return false;
            for (int i = 0; i < root.subSystemList.Length; i++)
            {
                if (root.subSystemList[i].type != mark.Phase)
                    continue;
                PlayerLoopSystem target = root.subSystemList[i];
                var list = new List<PlayerLoopSystem>(target.subSystemList ?? new PlayerLoopSystem[0]);
                var system = new PlayerLoopSystem { type = mark.Type, updateDelegate = mark.Callback };
                if (mark.AtEnd)
                    list.Add(system);
                else
                    list.Insert(0, system);
                target.subSystemList = list.ToArray();
                root.subSystemList[i] = target;
                return true;
            }
            return false;
        }

        private static void Start(int bit, int stage)
        {
            ranSinceCheck |= 1 << bit;
            if (!ProfilerCore.Active || gaveUp)
                return;
            Times.Start(stage, Stopwatch.GetTimestamp());
        }

        private static void End(int bit, int stage)
        {
            ranSinceCheck |= 1 << bit;
            if (!ProfilerCore.Active || gaveUp)
                return;
            Times.End(stage, Stopwatch.GetTimestamp());
        }
        private static void OnEarlyUpdateEnd() => End(0, StageTimes.EarlyUpdate);
        private static void OnFixedUpdateStart() => Start(1, StageTimes.FixedUpdate);
        private static void OnFixedUpdateEnd() => End(2, StageTimes.FixedUpdate);
        private static void OnPreUpdateStart() => Start(3, StageTimes.PreUpdate);
        private static void OnPreUpdateEnd() => End(4, StageTimes.PreUpdate);
        private static void OnUpdateStart() => Start(5, StageTimes.Update);
        private static void OnUpdateEnd() => End(6, StageTimes.Update);
        private static void OnPreLateUpdateStart() => Start(7, StageTimes.PreLateUpdate);
        private static void OnPreLateUpdateEnd() => End(8, StageTimes.PreLateUpdate);
        private static void OnPostLateUpdateStart() => Start(9, StageTimes.PostLateUpdate);
        private static void OnPostLateUpdateEnd() => End(10, StageTimes.PostLateUpdate);
        internal static void LogCost()
        {
            if (gaveUp)
                return;
            try
            {
                const int Rounds = 20000;
                var scratch = new StageTimes();
                var ms = new double[StageTimes.Count + 1];
                double best = double.MaxValue;
                for (int pass = 0; pass < 5; pass++)
                {
                    long t0 = Stopwatch.GetTimestamp();
                    for (int i = 0; i < Rounds; i++)
                    {
                        for (int s = 0; s < StageTimes.Count; s++)
                        {
                            scratch.Start(s, Stopwatch.GetTimestamp());
                            scratch.End(s, Stopwatch.GetTimestamp());
                        }
                        scratch.Collect(16.0, ProfilerCore.MsPerTick, ms, 0);
                    }
                    long t1 = Stopwatch.GetTimestamp();
                    best = Math.Min(best, (t1 - t0) * ProfilerCore.MsPerTick * 1000.0 / Rounds);
                }
                Plugin.Log.LogInfo($"frame stage marks: about {best:F2} µs per measured frame for twelve marks " +
                                   "(the native call into each comes on top)");
            }
            catch (Exception e)
            {
                if (!reportedError)
                {
                    reportedError = true;
                    Plugin.Log.LogWarning("could not time the frame stage marks: " + e.Message);
                }
            }
        }
    }
}
