using System;
using Comfort.Common;

namespace ModProfiler.Profiling
{
    internal static class VanillaMethods
    {
        private const string Listener = "EFT.GameWorldUnityTickListener";
        private const string WorldRoots = Listener + ".Update or " + Listener + ".FixedUpdate";
        private const string BotRoot = "EFT.BotsController.UpdateByUnity";

        internal static readonly VanillaEntryPoint[] EntryPoints =
        {
            new VanillaEntryPoint(Listener, "Update", Type.EmptyTypes, "WorldTick", null),
            new VanillaEntryPoint(Listener, "FixedUpdate", Type.EmptyTypes, "WorldTick", null),
            new VanillaEntryPoint(Listener, "LateUpdate", Type.EmptyTypes, "WorldLate", null),
            new VanillaEntryPoint("EFT.Player", "LateUpdate", Type.EmptyTypes, "PlayerVisual", null),
            new VanillaEntryPoint("EFT.BotsController", "UpdateByUnity", Type.EmptyTypes, "BotAI", null),

            new VanillaEntryPoint("EFT.GameWorld", "DoWorldTick", new[] { typeof(float) }, "WorldTick", WorldRoots),
            new VanillaEntryPoint("EFT.Player", "UpdateTick", Type.EmptyTypes, "PlayerUpdate", WorldRoots),
            new VanillaEntryPoint("EFT.Player", "FixedUpdateTick", Type.EmptyTypes, "PlayerUpdate", WorldRoots),
            new VanillaEntryPoint("EFT.Ballistics.BallisticsCalculator", "ManualUpdate", new[] { typeof(float) }, "Ballistics", WorldRoots),
            new VanillaEntryPoint("EFT.SpeakerManager", "ManualUpdate", new[] { typeof(float) }, "Audio", WorldRoots),
            new VanillaEntryPoint("AICoreController", "Update", Type.EmptyTypes, "BotAI-Goals", BotRoot),
            new VanillaEntryPoint("BotsList", "UpdateByUnity", Type.EmptyTypes, "BotAI-Bots", BotRoot),
            new VanillaEntryPoint("EFT.BotOwner", "UpdateManual", Type.EmptyTypes, "BotAI-Mechanics", BotRoot),
        };

        private static bool _updateQueueLogged;
        internal static void LogUpdateQueueOnce(EFT.GameWorld gameWorld)
        {
            if (_updateQueueLogged)
                return;
            _updateQueueLogged = true;
            try
            {
                Plugin.Log.LogDebug($"GameWorld.UpdateQueue = {gameWorld.UpdateQueue} "
                    + "(determines whether DoWorldTick runs in Update or FixedUpdate this raid)");
            }
            catch
            {
            }
        }
        internal static EFT.GameWorld RaidWorld()
        {
            if (!Singleton<EFT.GameWorld>.Instantiated)
                return null;
            EFT.GameWorld world = Singleton<EFT.GameWorld>.Instance;
            if (world == null || world.TryCast<EFT.ClientGameWorld>() == null
                || world.TryCast<HideoutGameWorld>() != null || world.TryCast<NarrateGameWorld>() != null)
                return null;
            return world.MainPlayer != null ? world : null;
        }
    }
}
