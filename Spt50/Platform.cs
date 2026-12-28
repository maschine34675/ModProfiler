using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Unity.IL2CPP;
[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

namespace ModProfiler.Profiling
{
    internal static class Platform
    {
        internal const string SptPluginFolder = @"\plugins\sptushonka\";
        internal const string SptCoreGuid = "com.sptushonka.core";

        internal static IEnumerable<PluginInfo> Plugins => IL2CPPChainloader.Instance.Plugins.Values;

        internal static bool TryGetPlugin(string guid, out PluginInfo info) =>
            IL2CPPChainloader.Instance.Plugins.TryGetValue(guid, out info);
        internal static Version VersionOf(PluginInfo info)
        {
            var version = info.Metadata.Version;
            return new Version(version.Major, version.Minor, version.Patch);
        }
    }
}
