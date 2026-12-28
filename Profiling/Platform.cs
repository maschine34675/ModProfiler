using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;

namespace ModProfiler.Profiling
{
    internal static class Platform
    {
        internal const string SptPluginFolder = @"\plugins\spt\";
        internal const string SptCoreGuid = "com.SPT.core";

        internal static IEnumerable<PluginInfo> Plugins => Chainloader.PluginInfos.Values;

        internal static bool TryGetPlugin(string guid, out PluginInfo info) =>
            Chainloader.PluginInfos.TryGetValue(guid, out info);

        internal static Version VersionOf(PluginInfo info) => info.Metadata.Version;
    }
}

namespace Il2CppInterop.Runtime.Attributes
{
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Property)]
    internal sealed class HideFromIl2CppAttribute : Attribute
    {
    }
}
