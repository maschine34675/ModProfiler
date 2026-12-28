using System;
using Comfort.Common;

namespace ModProfiler.Profiling
{
    internal static class VanillaMethods
    {
        private const string GameWorldType = "EFT.GameWorld";
        private const string DoWorldTickMethod = "DoWorldTick";
        private const string DoOtherWorldTickMethod = "DoOtherWorldTick";

        private const string DoWorldTickDisplayName = GameWorldType + "." + DoWorldTickMethod;
        private const string DoOtherWorldTickDisplayName = GameWorldType + "." + DoOtherWorldTickMethod;

        internal static readonly VanillaEntryPoint[] EntryPoints =
        {
            new VanillaEntryPoint(GameWorldType, DoWorldTickMethod,
                new[] { typeof(float) }, "WorldTick", null),
            new VanillaEntryPoint(GameWorldType, DoOtherWorldTickMethod,
                new[] { typeof(float) }, "WorldTick", null),
            new VanillaEntryPoint("AICoreController", "Update",
                Type.EmptyTypes, "BotAI-Goals", null),
            new VanillaEntryPoint("EFT.BotOwner", "UpdateManual",
                Type.EmptyTypes, "BotAI-Mechanics", null),
            new VanillaEntryPoint("EFT.UI.InteractionButtonsContainer", "Update",
                Type.EmptyTypes, "UI", null),
            new VanillaEntryPoint("EFT.Player", "ComplexUpdate",
                new[] { typeof(EFT.EUpdateQueue), typeof(float) }, "PlayerUpdate",
                DoWorldTickDisplayName + " or " + DoOtherWorldTickDisplayName),
            new VanillaEntryPoint("EFT.Ballistics.BallisticsCalculator", "ManualUpdate",
                new[] { typeof(float) }, "Ballistics",
                DoWorldTickDisplayName),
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
            if (!(world is EFT.ClientGameWorld) || world is HideoutGameWorld || world is NarrateGameWorld)
                return null;
            return world.MainPlayer != null ? world : null;
        }
    }
}
