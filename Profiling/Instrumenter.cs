using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace ModProfiler.Profiling
{
    internal static class Instrumenter
    {
        private static readonly HashSet<MethodBase> Patched = new HashSet<MethodBase>();
        private static readonly Dictionary<Assembly, ModStats> ModsByAssembly = new Dictionary<Assembly, ModStats>();
        private static readonly HashSet<MethodBase> RebuildPending = new HashSet<MethodBase>();

        private static readonly List<MethodInfo> NoMethods = new List<MethodInfo>();
        private static readonly HashSet<MethodInfo> DelegateScratch = new HashSet<MethodInfo>();
        private static bool _delegatesFailed;
        internal static PatchAudit Audit;

        private const BindingFlags DeclaredInstance =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        internal static int InstrumentAll()
        {
            bool wasActive = ProfilerCore.Active;
            ProfilerCore.Active = false;
            long scanStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                Timers.BeginScan();
                RebuildPending.Clear();
                ProfilerCore.NotMeasurable.Clear();
                ProfilerCore.NotMeasurableCount = 0;
                NotMeasurableSeen.Clear();

                bool rescan = ProfilerCore.Instrumented;
                if (rescan)
                    ProfilerCore.RescanCount++;
                else
                    ProfilerCore.GcCollectionsAtReset = ProfilerCore.GcCount();

                RefreshModMap();

                var stats = new Dictionary<MethodBase, MethodStats>(ProfilerCore.StatsByMethod);
                int before = stats.Count;

                int repaired = rescan ? RepairLostTimers(stats) : 0;
                long prepared = System.Diagnostics.Stopwatch.GetTimestamp();
                Audit = null;
                if (Plugin.ProfileHarmonyPatches.Value)
                    ScanHarmonyPatches(stats);
                long patchesDone = System.Diagnostics.Stopwatch.GetTimestamp();
                if (Plugin.ProfileMonoBehaviours.Value || Plugin.ProfileCoroutines.Value || Plugin.ProfileOverrides.Value)
                    ScanTypes(stats);
                long typesDone = System.Diagnostics.Stopwatch.GetTimestamp();
                int delegates = Plugin.ProfileDelegates.Value ? ScanDelegates(stats) : 0;
                long delegatesDone = System.Diagnostics.Stopwatch.GetTimestamp();
                if (Plugin.ProfileVanilla.Value)
                    InstrumentVanilla(stats);
                long vanillaDone = System.Diagnostics.Stopwatch.GetTimestamp();

                Timers.Rebuild(RebuildPending);
                long rebuilt = System.Diagnostics.Stopwatch.GetTimestamp();

                ProfilerCore.StatsByMethod = stats;
                ProfilerCore.Instrumented = true;
                Timers.Calibrate();
                StageClock.LogCost();
                patchesNoted = PatchAudit.NewPatchMethods(SeenPatchMethods, IsOfAMod,
                    remember: Plugin.ProfileHarmonyPatches.Value) >= 0;
                long lookStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                patchedSinceScan = patchesNoted
                    ? Math.Max(0, PatchAudit.NewPatchMethods(SeenPatchMethods, IsOfAMod, remember: false))
                    : 0;
                patchedCheckedAt = System.Diagnostics.Stopwatch.GetTimestamp();
                double lookMs = (patchedCheckedAt - lookStarted) * ProfilerCore.MsPerTick;
                if (RaidProbe.World() != 0L && RaidProbe.Classify() == RaidPhase.Running)
                    ScannedInRaid = true;

                int added = stats.Count - before;
                Plugin.Log.LogInfo(
                    $"instrumented {stats.Count} methods across {ProfilerCore.Mods.Count} mods " +
                    $"(+{added} new, {ProfilerCore.PatchFailures} failures" +
                    (ProfilerCore.NotMeasurableCount > 0 ? $", {ProfilerCore.NotMeasurableCount} not measurable" : "") +
                    (repaired > 0 ? $", {repaired} timers reinstated" : "") + ") in " +
                    ((System.Diagnostics.Stopwatch.GetTimestamp() - scanStarted) * ProfilerCore.MsPerTick / 1000.0)
                        .ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s");
                Plugin.Log.LogDebug(
                    $"scan steps in ms: mods {(prepared - scanStarted) * ProfilerCore.MsPerTick:F0}, " +
                    $"patches {(patchesDone - prepared) * ProfilerCore.MsPerTick:F0}, " +
                    $"components {(typesDone - patchesDone) * ProfilerCore.MsPerTick:F0}, " +
                    $"delegates {(delegatesDone - typesDone) * ProfilerCore.MsPerTick:F0} ({delegates} of mods), " +
                    $"game methods {(vanillaDone - delegatesDone) * ProfilerCore.MsPerTick:F0}, " +
                    $"wrappers {(rebuilt - vanillaDone) * ProfilerCore.MsPerTick:F0}; " +
                    (patchesNoted
                        ? $"{SeenPatchMethods.Count} patch methods noted, a look for new ones costs {lookMs.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} ms"
                        : "Harmony could not list its patches"));
                return added;
            }
            finally
            {
                Timers.EndScan();
                ProfilerCore.Active = wasActive;
                ProfilerCore.SkipNextFlush = true;
            }
        }
        private static readonly HashSet<MethodBase> SeenPatchMethods = new HashSet<MethodBase>();
        private static bool patchesNoted;
        private static int patchedSinceScan;
        private static long patchedCheckedAt;
        private static readonly Func<MethodInfo, bool> IsOfAMod = OfAMod;
        private static readonly Dictionary<Assembly, bool> LateAssemblies = new Dictionary<Assembly, bool>();

        private static bool OfAMod(MethodInfo method)
        {
            Type type = method.DeclaringType;
            if (type == null)
                return false;
            Assembly asm = type.Assembly;
            if (ModsByAssembly.ContainsKey(asm))
                return true;
            if (!LateAssemblies.TryGetValue(asm, out bool late))
                LateAssemblies[asm] = late = IsLoosePluginAssembly(asm)
                    && (Plugin.IncludeSptPlugins.Value || !IsSptAssembly(asm));
            return late;
        }
        internal static bool ScannedInRaid { get; private set; }
        internal static int PatchedSinceScan(bool now = false)
        {
            if (!patchesNoted || !Plugin.ProfileHarmonyPatches.Value)
                return 0;
            if (now)
            {
                int count = PatchAudit.NewPatchMethods(SeenPatchMethods, IsOfAMod, remember: false);
                if (count >= 0)
                    patchedSinceScan = count;
                patchedCheckedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            }
            return patchedSinceScan;
        }
        private const int PatchLookStep = 64;
        internal static void WatchPatches()
        {
            if (!patchesNoted || !Plugin.ProfileHarmonyPatches.Value)
                return;
            if (!PatchAudit.LookUnderWay
                && System.Diagnostics.Stopwatch.GetTimestamp() - patchedCheckedAt < 2 * System.Diagnostics.Stopwatch.Frequency)
                return;
            if (PatchAudit.LookStep(SeenPatchMethods, IsOfAMod, PatchLookStep, out int count))
                patchedSinceScan = count;
            if (!PatchAudit.LookUnderWay)
                patchedCheckedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        }
        internal static bool HasTimer(MethodBase method)
        {
            try
            {
                Patches info = Harmony.GetPatchInfo(method);
                return info != null && info.Owners.Contains(Timers.OwnerId);
            }
            catch
            {
                return false;
            }
        }
        internal static bool TimersIntact(int sampleSize)
        {
            Dictionary<MethodBase, MethodStats> stats = ProfilerCore.StatsByMethod;
            if (stats.Count == 0)
                return true;
            int stride = Math.Max(1, stats.Count / Math.Max(1, sampleSize));
            int i = 0;
            foreach (MethodBase method in stats.Keys)
            {
                if (i++ % stride != 0)
                    continue;
                if (!HasTimer(method))
                    return false;
            }
            return true;
        }
        private static int RepairLostTimers(Dictionary<MethodBase, MethodStats> stats)
        {
            int repaired = 0;
            foreach (KeyValuePair<MethodBase, MethodStats> pair in stats)
            {
                if (HasTimer(pair.Key))
                    continue;
                Patched.Remove(pair.Key);
                if (ApplyTimer(pair.Key, out string reason))
                {
                    Patched.Add(pair.Key);
                    if (pair.Value.Targets != null)
                        RebuildPending.UnionWith(pair.Value.Targets);
                    repaired++;
                }
                else
                {
                    RecordFailure(pair.Value.Mod, pair.Value.DisplayName,
                        "reinstating the timer failed: " + (reason ?? "no method body"));
                    Plugin.Log.LogWarning($"could not reinstate the timer on {pair.Value.DisplayName}: {reason}");
                }
            }
            if (repaired > 0)
                Plugin.Log.LogWarning(
                    $"{repaired} timer patches had been removed by another mod's unpatch and were reinstated - " +
                    "the affected rows measured nothing in between");
            return repaired;
        }

        private static void RefreshModMap()
        {
            Assembly self = typeof(Instrumenter).Assembly;
            LateAssemblies.Clear();

            foreach (PluginInfo info in Platform.Plugins)
            {
                object instance = info.Instance;
                if (instance == null)
                    continue;
                Assembly asm = instance.GetType().Assembly;
                if (asm == self || ModsByAssembly.ContainsKey(asm))
                    continue;
                if (!Plugin.IncludeSptPlugins.Value && IsSptAssembly(asm))
                    continue;
                AddMod(asm, info.Metadata.Name);
            }
            foreach (Assembly asm in PluginAssemblies())
            {
                if (ModsByAssembly.ContainsKey(asm))
                    continue;
                if (!Plugin.IncludeSptPlugins.Value && IsSptAssembly(asm))
                    continue;
                AddMod(asm, asm.GetName().Name);
            }
        }
        internal static List<Assembly> PluginAssemblies()
        {
            var found = new List<Assembly>();
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (IsLoosePluginAssembly(asm))
                    found.Add(asm);
            }
            return found;
        }
        private static bool IsLoosePluginAssembly(Assembly asm)
        {
            if (asm.IsDynamic || asm == typeof(Instrumenter).Assembly)
                return false;
            string location = SafeLocation(asm);
            return !string.IsNullOrEmpty(location)
                && location.StartsWith(BepInEx.Paths.PluginPath, StringComparison.OrdinalIgnoreCase);
        }

        private static void AddMod(Assembly asm, string name)
        {
            var mod = new ModStats(name, asm);
            ModsByAssembly[asm] = mod;
            ProfilerCore.Mods.Add(mod);
        }

        private static string SafeLocation(Assembly asm)
        {
            try { return asm.Location; }
            catch { return null; }
        }

        private static bool IsSptAssembly(Assembly asm)
        {
            string location = SafeLocation(asm);
            return location != null &&
                   location.IndexOf(Platform.SptPluginFolder, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void ScanHarmonyPatches(Dictionary<MethodBase, MethodStats> stats)
        {
            List<MethodBase> originals;
            try
            {
                originals = Harmony.GetAllPatchedMethods().ToList();
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"could not enumerate patched methods: {e.Message}");
                return;
            }

            var audit = new PatchAudit(
                patch => ModsByAssembly.TryGetValue(patch.DeclaringType.Assembly, out ModStats owner) ? owner.Name : null,
                TargetName);
            foreach (MethodBase original in originals)
            {
                Patches info;
                try { info = Harmony.GetPatchInfo(original); }
                catch { continue; }
                if (info == null)
                    continue;

                CollectPatches(info.Prefixes, "prefix", original, stats);
                CollectPatches(info.Postfixes, "postfix", original, stats);
                CollectPatches(info.Finalizers, "finalizer", original, stats);
                audit.Add(original, info);
            }
            audit.Finish();
            Audit = audit;
            if (audit.Rewrites.Count > 0 || audit.SharedTargets.Count > 0)
                Plugin.Log.LogInfo(
                    $"{audit.Rewrites.Count} transpilers or IL manipulators from {audit.RewritingMods()} mods change " +
                    $"code no row can time, and {audit.SharedTargets.Count} methods are patched by more than one mod - " +
                    "both are listed in the export sidecar");
        }

        private static void CollectPatches(ReadOnlyCollection<Patch> patches, string kind,
            MethodBase original, Dictionary<MethodBase, MethodStats> stats)
        {
            if (patches == null)
                return;
            foreach (Patch patch in patches)
            {
                MethodInfo method = patch.PatchMethod;
                if (method == null || method.DeclaringType == null)
                    continue;
                if (!ModsByAssembly.TryGetValue(method.DeclaringType.Assembly, out ModStats mod))
                    continue;

                Instrument(method, HarmonyDisplayName(method, kind, new[] { original }),
                    "Harmony", kind, original, mod, stats);
            }
        }
        internal static string TargetName(MethodBase original)
        {
            return original.DeclaringType != null
                ? original.DeclaringType.Name + "." + original.Name
                : original.Name;
        }

        private static string HarmonyDisplayName(MethodBase patch, string kind, IEnumerable<MethodBase> targets)
        {
            return $"{patch.DeclaringType.Name}.{patch.Name} ({kind} → {string.Join(", ", targets.Select(TargetName))})";
        }

        private static void ScanTypes(Dictionary<MethodBase, MethodStats> stats)
        {
            foreach (KeyValuePair<Assembly, ModStats> pair in ModsByAssembly)
            {
                foreach (Type type in TypesOf(pair.Key))
                {
                    try { ScanType(type, pair.Value, stats); }
                    catch { /* single broken type must not abort the scan */ }
                }
            }
        }
        internal static Type[] TypesOf(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                return e.Types.Where(t => t != null).ToArray();
            }
            catch
            {
                return Type.EmptyTypes;
            }
        }
        internal static List<MethodInfo> UnityMessagesOf(Type type)
        {
            if (type.IsInterface || type.ContainsGenericParameters || !typeof(MonoBehaviour).IsAssignableFrom(type))
                return NoMethods;
            var found = new List<MethodInfo>();
            foreach (MethodInfo method in type.GetMethods(DeclaredInstance))
                if (MethodShape.IsUnityMessage(method))
                    found.Add(method);
            return found;
        }
        internal static List<MethodInfo> OverridesOf(Type type)
        {
            if (type.IsInterface || type.ContainsGenericParameters || !MethodShape.HasForeignBase(type))
                return NoMethods;
            bool component = typeof(MonoBehaviour).IsAssignableFrom(type);
            List<MethodInfo> found = null;
            foreach (MethodInfo method in type.GetMethods(DeclaredInstance))
            {
                if (MethodShape.ForeignBaseOf(method) == null || (component && MethodShape.IsUnityMessage(method)))
                    continue;
                (found ?? (found = new List<MethodInfo>())).Add(method);
            }
            return found ?? NoMethods;
        }
        internal static MethodInfo StateMachineStepOf(Type type)
        {
            return type.IsInterface || type.ContainsGenericParameters || !MethodShape.IsCompilerStateMachine(type)
                ? null
                : type.GetMethod("MoveNext", DeclaredInstance, null, Type.EmptyTypes, null);
        }

        private static void ScanType(Type type, ModStats mod, Dictionary<MethodBase, MethodStats> stats)
        {
            if (type.ContainsGenericParameters)
            {
                NoteGenericType(type, mod);
                return;
            }

            if (Plugin.ProfileMonoBehaviours.Value)
            {
                foreach (MethodInfo method in UnityMessagesOf(type))
                    Instrument(method, $"{type.Name}.{method.Name}", "Unity", method.Name, null, mod, stats);
            }

            if (Plugin.ProfileCoroutines.Value)
            {
                MethodInfo method = StateMachineStepOf(type);
                if (method != null)
                    Instrument(method, StateMachineName(type), "Coroutine", "MoveNext", null, mod, stats);
            }
            if (Plugin.ProfileOverrides.Value)
            {
                foreach (MethodInfo method in OverridesOf(type))
                    Instrument(method, OverrideName(type, method), "Override", "Override", null, mod, stats,
                        replaces: MethodShape.ForeignBaseOf(method));
            }
        }

        private static string OverrideName(Type type, MethodInfo method) => $"{type.Name}.{method.Name} (override)";

        private const string GenericReason = "generic code, which Harmony cannot patch reliably";
        private static void NoteGenericType(Type type, ModStats mod)
        {
            if (type.IsInterface)
                return;
            if (Plugin.ProfileMonoBehaviours.Value && typeof(MonoBehaviour).IsAssignableFrom(type))
                foreach (MethodInfo method in type.GetMethods(DeclaredInstance))
                    if (!method.IsAbstract && MethodShape.IsUnityMessage(method))
                        NoteNotMeasurable(mod, $"{type.Name}.{method.Name}", GenericReason);
            if (Plugin.ProfileCoroutines.Value && MethodShape.IsCompilerStateMachine(type)
                && type.GetMethod("MoveNext", DeclaredInstance, null, Type.EmptyTypes, null) != null)
                NoteNotMeasurable(mod, StateMachineName(type), GenericReason);
            if (Plugin.ProfileOverrides.Value && MethodShape.HasForeignBase(type))
            {
                bool component = typeof(MonoBehaviour).IsAssignableFrom(type);
                foreach (MethodInfo method in type.GetMethods(DeclaredInstance))
                    if (MethodShape.ForeignBaseOf(method) != null && !(component && MethodShape.IsUnityMessage(method)))
                        NoteNotMeasurable(mod, OverrideName(type, method), GenericReason);
            }
        }

        private static readonly HashSet<(string, string)> NotMeasurableSeen = new HashSet<(string, string)>();

        private static void NoteNotMeasurable(ModStats mod, string displayName, string reason)
        {
            if (!NotMeasurableSeen.Add((mod.Name, displayName)))
                return;
            ProfilerCore.NotMeasurableCount++;
            List<ProfilerCore.PatchFailure> list = ProfilerCore.NotMeasurable;
            if (list.Count < ProfilerCore.MaxPatchFailureDetails)
                list.Add(new ProfilerCore.PatchFailure { Mod = mod.Name, Method = displayName, Reason = reason });
        }
        private static int ScanDelegates(Dictionary<MethodBase, MethodStats> stats)
        {
            DelegateScratch.Clear();
            try
            {
                GameDelegates.Collect(DelegateScratch);
            }
            catch (Exception e)
            {
                if (!_delegatesFailed)
                    Plugin.Log.LogWarning("could not list the delegates mods handed to the game - they are not "
                        + "measured: " + e.Message);
                _delegatesFailed = true;
            }

            int ofMods = 0;
            foreach (MethodInfo method in DelegateScratch)
            {
                Type type = method.DeclaringType;
                if (type == null || !ModsByAssembly.TryGetValue(type.Assembly, out ModStats mod))
                    continue;
                ofMods++;
                try
                {
                    Instrument(method, MethodShape.DelegateName(method), "Delegate", "Delegate", null, mod, stats);
                }
                catch (Exception)
                {
                }
            }
            DelegateScratch.Clear();
            return ofMods;
        }
        private static string StateMachineName(Type type)
        {
            Type ownerType = type.DeclaringType;
            while (ownerType != null && ownerType.Name.StartsWith("<", StringComparison.Ordinal))
                ownerType = ownerType.DeclaringType;
            string owner = ownerType != null ? ownerType.Name + "." : "";
            return $"{owner}{PrettyStateMachineName(type.Name)} (coroutine/async)";
        }
        private static string PrettyStateMachineName(string raw)
        {
            int lt = raw.IndexOf('<');
            int gt = raw.LastIndexOf('>');
            if (lt < 0 || gt <= lt + 1)
                return raw;
            string inner = raw.Substring(lt + 1, gt - lt - 1);
            if (inner.IndexOf('<') < 0)
                return inner;
            int innerGt = inner.LastIndexOf('>');
            string head = PrettyStateMachineName(inner.Substring(0, innerGt + 1));
            string tail = inner.Substring(innerGt + 1);
            return tail.Length > 0 ? head + "." + tail : head;
        }
        internal static ModStats VanillaMod;
        private static double _vanillaRaidSeenAt = -1.0;
        private static int _vanillaRaidWorldId;
        private static bool _vanillaCoverageChecked;
        private const double VanillaCoverageSeconds = 60.0;
        private static void InstrumentVanilla(Dictionary<MethodBase, MethodStats> stats)
        {
            if (VanillaMod == null)
            {
                string name = "EFT (vanilla)";
                if (ProfilerCore.Mods.Exists(m => m.Name == name))
                    name = "EFT (vanilla) [profiler]";
                VanillaMod = new ModStats(name, typeof(EFT.GameWorld).Assembly);
                ProfilerCore.Mods.Add(VanillaMod);
            }

            foreach (VanillaEntryPoint e in VanillaMethods.EntryPoints)
            {
                Type type = AccessTools.TypeByName(e.TypeName);
                MethodBase target = type != null
                    ? AccessTools.Method(type, e.MethodName, e.Parameters)
                    : null;
                if (target == null)
                {
                    RecordFailure(VanillaMod, $"{e.TypeName}.{e.MethodName}",
                        "method not found (game version drift?)");
                    continue;
                }
                Instrument(target, $"{e.TypeName}.{e.MethodName}", "EFT", e.Kind,
                    null, VanillaMod, stats, e.NestedUnder);
            }

            OrphanOrphanedNestedUnderRows();
        }
        private static void OrphanOrphanedNestedUnderRows()
        {
            var instrumented = new HashSet<string>();
            foreach (MethodStats m in VanillaMod.Methods)
                instrumented.Add(m.DisplayName);

            foreach (MethodStats m in VanillaMod.Methods)
            {
                if (m.NestedUnder == null)
                    continue;
                string[] alternatives = m.NestedUnder.Split(
                    new[] { " or " }, StringSplitOptions.None);
                bool anyParentPresent = false;
                foreach (string alt in alternatives)
                {
                    if (instrumented.Contains(alt))
                    {
                        anyParentPresent = true;
                        break;
                    }
                }
                if (!anyParentPresent)
                {
                    Plugin.Log.LogWarning($"{m.NestedUnder} failed to instrument - "
                        + $"{m.DisplayName} is no longer covered by its normal parent "
                        + "and is now counted directly in the EFT (vanilla) total instead, "
                        + "so per-call attribution may look off.");
                    m.NestedUnder = null;
                }
            }
        }
        internal static void CheckVanillaCoverageIfDue()
        {
            if (_vanillaCoverageChecked || VanillaMod == null)
                return;
            EFT.GameWorld world = VanillaMethods.RaidWorld();
            if (world == null)
            {
                _vanillaRaidSeenAt = -1.0;
                return;
            }
            int worldId = world.GetInstanceID();
            if (_vanillaRaidSeenAt < 0.0 || worldId != _vanillaRaidWorldId
                || ProfilerCore.MeasuredSeconds < _vanillaRaidSeenAt)
            {
                _vanillaRaidWorldId = worldId;
                _vanillaRaidSeenAt = ProfilerCore.MeasuredSeconds;
                VanillaMethods.LogUpdateQueueOnce(world);
                return;
            }
            if (ProfilerCore.MeasuredSeconds - _vanillaRaidSeenAt < VanillaCoverageSeconds)
                return;
            _vanillaCoverageChecked = true;
            foreach (MethodStats m in VanillaMod.Methods)
                if (m.TotalCalls == 0L)
                    Plugin.Log.LogWarning($"{m.DisplayName} recorded no calls in the first measured minute "
                        + "of this raid - either nothing in this raid ran it (an inactive UI container or a "
                        + "raid without bots counts too), or it was inlined before the patch could attach, "
                        + "and EFT (vanilla) undercounts it.");
        }
        private static void Instrument(MethodBase target, string displayName, string category, string kind,
            MethodBase original, ModStats mod, Dictionary<MethodBase, MethodStats> stats, string nestedUnder = null,
            MethodBase replaces = null)
        {
            if (stats.TryGetValue(target, out MethodStats known))
            {
                if (original != null && known.Targets != null && !known.Targets.Contains(original))
                {
                    known.Targets.Add(original);
                    RebuildPending.Add(original);
                    if (known.Kind.IndexOf(kind, StringComparison.Ordinal) < 0)
                        known.Kind = known.Kind + "+" + kind;
                    known.DisplayName = HarmonyDisplayName(target, known.Kind, known.Targets);
                }
                return;
            }
            if (Patched.Contains(target))
                return;
            if (target.IsAbstract)
                return;
            if (target.IsGenericMethod || target.ContainsGenericParameters
                || (target.DeclaringType != null && target.DeclaringType.IsGenericType))
            {
                NoteNotMeasurable(mod, displayName, GenericReason);
                return;
            }

            if (!ApplyTimer(target, out string reason))
            {
                if (reason == null)
                    return;
                RecordFailure(mod, displayName, reason);
                Plugin.Log.LogDebug($"could not instrument {target.DeclaringType?.FullName}.{target.Name}: {reason}");
                return;
            }

            Patched.Add(target);
            var methodStats = new MethodStats(target, displayName, category, kind, mod, nestedUnder);
            methodStats.Replaces = replaces;
            if (original != null)
            {
                methodStats.Targets = new List<MethodBase> { original };
                RebuildPending.Add(original);
            }
            Timers.Bind(target, methodStats);
            mod.Methods.Add(methodStats);
            stats[target] = methodStats;
        }

        private static void RecordFailure(ModStats mod, string displayName, string reason)
        {
            foreach (ProfilerCore.PatchFailure known in ProfilerCore.PatchFailureDetails)
                if (known.Mod == mod.Name && known.Method == displayName)
                {
                    known.Reason = reason;
                    return;
                }
            ProfilerCore.PatchFailures++;
            if (ProfilerCore.PatchFailureDetails.Count < ProfilerCore.MaxPatchFailureDetails)
                ProfilerCore.PatchFailureDetails.Add(new ProfilerCore.PatchFailure
                {
                    Mod = mod.Name,
                    Method = displayName,
                    Reason = reason,
                });
        }
        private static bool ApplyTimer(MethodBase target, out string reason)
        {
            reason = null;
            try
            {
                if (target.GetMethodBody() == null)
                    return false;
                Timers.Apply(target);
                return true;
            }
            catch (Exception e)
            {
                Exception cause = e;
                while (cause.InnerException != null)
                    cause = cause.InnerException;
                reason = (cause.Message ?? cause.GetType().Name).Split('\n')[0].Trim();
                if (reason.Length > 200)
                    reason = reason.Substring(0, 200) + "...";
                if (reason.Length == 0)
                    reason = cause.GetType().Name;
                if (MethodShape.EndsInsideHandler(target))
                    reason = "its code ends inside a catch or finally block (an endless loop around a try), "
                        + "which Harmony cannot wrap";
                return false;
            }
        }
    }
}
