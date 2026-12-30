using System;
using Comfort.Common;
using Il2CppInterop.Runtime;

namespace ModProfiler.Profiling
{
    internal static unsafe class RaidProbe
    {
        internal static bool Available { get; private set; } = true;

        private static bool prepared;
        private static nint worldField;
        private static nint raidWorldClass;
        private static nint hideoutWorldClass;
        private static nint narrateWorldClass;
        internal static long World()
        {
            if (!Available)
                return 0L;
            try
            {
                if (!prepared)
                    Prepare();
                return ReadWorld();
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
                nint world = ReadWorld();
                if (world == 0)
                    return RaidPhase.Waiting;
                nint type = IL2CPP.il2cpp_object_get_class(world);
                if (!IL2CPP.il2cpp_class_is_assignable_from(raidWorldClass, type)
                    || IL2CPP.il2cpp_class_is_assignable_from(hideoutWorldClass, type)
                    || IL2CPP.il2cpp_class_is_assignable_from(narrateWorldClass, type))
                    return RaidPhase.NotRaid;
                EFT.GameWorld raidWorld = Singleton<EFT.GameWorld>.Instance;
                if (raidWorld == null || raidWorld.MainPlayer == null)
                    return RaidPhase.Waiting;
                if (!Singleton<EFT.AbstractGame>.Instantiated)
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
        internal static string Map()
        {
            try
            {
                EFT.GameWorld world = Singleton<EFT.GameWorld>.Instance;
                if (world == null)
                    return null;
                string map = world.LocationId;
                if (string.IsNullOrEmpty(map) && world.MainPlayer != null)
                    map = world.MainPlayer.Location;
                return string.IsNullOrEmpty(map) ? null : map;
            }
            catch (Exception)
            {
                return null;
            }
        }
        internal static long WorldId()
        {
            try
            {
                EFT.GameWorld world = Singleton<EFT.GameWorld>.Instance;
                return world != null ? world.GetInstanceID() : 0L;
            }
            catch (Exception)
            {
                return 0L;
            }
        }

        private static nint ReadWorld()
        {
            nint world = 0;
            IL2CPP.il2cpp_field_static_get_value(worldField, &world);
            return world;
        }

        private static void Prepare()
        {
            worldField = IL2CPP.GetIl2CppField(Il2CppClassPointerStore<Singleton<EFT.GameWorld>>.NativeClassPtr, "_instance");
            raidWorldClass = Il2CppClassPointerStore<EFT.ClientGameWorld>.NativeClassPtr;
            hideoutWorldClass = Il2CppClassPointerStore<HideoutGameWorld>.NativeClassPtr;
            narrateWorldClass = Il2CppClassPointerStore<NarrateGameWorld>.NativeClassPtr;
            if (worldField == 0 || raidWorldClass == 0 || hideoutWorldClass == 0 || narrateWorldClass == 0)
                throw new InvalidOperationException("the game's world classes were not found");
            prepared = true;
        }

        private static void GiveUp(Exception e)
        {
            Available = false;
            Plugin.Log.LogWarning("whether a raid is running cannot be read (" + e.Message
                + ") - exports will have null for raid_frames.");
        }
    }
}
