using System;
using Comfort.Common;

namespace ModProfiler.Profiling
{
    internal static class RaidProbe
    {
        internal static bool Available { get; private set; } = true;
        internal static long World()
        {
            if (!Available)
                return 0L;
            try
            {
                if (!Singleton<EFT.GameWorld>.Instantiated)
                    return 0L;
                EFT.GameWorld world = Singleton<EFT.GameWorld>.Instance;
                return world != null ? world.GetInstanceID() : 0L;
            }
            catch (Exception e)
            {
                GiveUp(e);
                return 0L;
            }
        }
        internal static RaidPhase Classify()
        {
            try
            {
                if (!Singleton<EFT.GameWorld>.Instantiated)
                    return RaidPhase.Waiting;
                EFT.GameWorld world = Singleton<EFT.GameWorld>.Instance;
                if (world == null)
                    return RaidPhase.Waiting;
                if (!(world is EFT.ClientGameWorld) || world is HideoutGameWorld || world is NarrateGameWorld)
                    return RaidPhase.NotRaid;
                if (world.MainPlayer == null || !Singleton<EFT.AbstractGame>.Instantiated)
                    return RaidPhase.Waiting;
                EFT.AbstractGame game = Singleton<EFT.AbstractGame>.Instance;
                if (game == null)
                    return RaidPhase.Waiting;
                EFT.GameTimer timer = game.GameTimer;
                return timer != null && timer.Status != EFT.GameTimer.EGameTimerStatus.Unknown
                    ? RaidPhase.Running
                    : RaidPhase.Waiting;
            }
            catch (Exception e)
            {
                GiveUp(e);
                return RaidPhase.NotRaid;
            }
        }

        private static void GiveUp(Exception e)
        {
            Available = false;
            Plugin.Log.LogWarning("whether a raid is running cannot be read (" + e.Message
                + ") - exports will have null for raid_frames.");
        }
    }
}
