using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using HarmonyLog = HarmonyLib.Tools.Logger;
using Logger = BepInEx.Logging.Logger;

namespace ModProfiler.Profiling
{
    internal static class Timers
    {
        internal const string OwnerId = Plugin.PluginGuid + ".timing";
        private static readonly Dictionary<MethodBase, TimerPatch> Patches = new Dictionary<MethodBase, TimerPatch>();
        internal static volatile MethodStats[] Rows = new MethodStats[1024];

        private static ModuleBuilder _module;
        private static int _count;
        private static ManualLogSource _muted;
        private static HarmonyLog.LogChannel? _harmonyChannels;
        private static readonly Harmony Rebuilder = new Harmony(Plugin.PluginGuid + ".rebuild");
        internal static void BeginScan()
        {
            _muted = TimerPatch.SptLog;
            if (_muted != null)
                Logger.Sources.Remove(_muted);
            _harmonyChannels = HarmonyLog.ChannelFilter;
            HarmonyLog.ChannelFilter &= HarmonyLog.LogChannel.Warn | HarmonyLog.LogChannel.Error;
        }
        internal static void EndScan()
        {
            if (_muted != null)
                Logger.Sources.Add(_muted);
            _muted = null;
            if (_harmonyChannels != null)
                HarmonyLog.ChannelFilter = _harmonyChannels.Value;
            _harmonyChannels = null;
        }
        internal static void Apply(MethodBase target)
        {
            if (!Patches.TryGetValue(target, out TimerPatch patch))
            {
                patch = Create(target, _count, nameof(TimerEntry.Enter), nameof(TimerEntry.Leave));
                Patches[target] = patch;
                _count++;
                if (_count > Rows.Length)
                {
                    MethodStats[] grown = new MethodStats[Rows.Length * 2];
                    Array.Copy(Rows, grown, Rows.Length);
                    Rows = grown;
                }
            }
            Enable(patch);
        }
        internal static void Bind(MethodBase target, MethodStats row)
        {
            Rows[Patches[target].Index] = row;
        }

        private static void Enable(TimerPatch patch)
        {
            try
            {
                patch.Enable();
            }
            catch
            {
                foreach (MethodInfo half in new[] { patch.Finalizer, patch.Prefix })
                {
                    try { Rebuilder.Unpatch(patch.Target, half); }
                    catch { /* the first reason is the one worth reporting */ }
                }
                throw;
            }
        }
        internal static void Rebuild(HashSet<MethodBase> originals)
        {
            if (originals.Count == 0)
                return;
            MethodInfo neverPatched = AccessTools.Method(typeof(Timers), nameof(NeverPatched));
            long started = Stopwatch.GetTimestamp();
            int built = 0;
            foreach (MethodBase original in originals)
            {
                Patches info = Harmony.GetPatchInfo(original);
                if (info == null || info.Owners.Count == 0 || !InlineGuard.MayHoldInlinedPatches(original, info))
                    continue;
                try
                {
                    Rebuilder.Unpatch(original, neverPatched);
                    built++;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"building the patches of {Instrumenter.TargetName(original)} again failed - "
                        + $"the patches of {string.Join(", ", info.Owners)} on it may not run until the game is restarted: {e}");
                }
            }
            Plugin.Log.LogDebug($"built the wrappers of {built} out of {originals.Count} patched methods again in "
                + $"{(Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency:F0} ms");
        }

        private static void NeverPatched()
        {
        }

        internal static void Calibrate() => Calibration.Run();
        internal static void ApplyProbe(MethodBase probe)
        {
            Enable(Create(probe, 0, nameof(TimerEntry.EnterProbe), nameof(TimerEntry.LeaveProbe)));
        }
        private static TimerPatch Create(MethodBase target, int index, string enter, string leave)
        {
            if (_module == null)
                _module = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("ModProfilerTimers"), AssemblyBuilderAccess.Run)
                    .DefineDynamicModule("ModProfilerTimers");

            string name = enter == nameof(TimerEntry.Enter) ? "T" + index : "Probe";
            TypeBuilder type = _module.DefineType(name, TypeAttributes.Public | TypeAttributes.Class, typeof(TimerPatch));
            type.DefineDefaultConstructor(MethodAttributes.Public);

            MethodBuilder prefix = type.DefineMethod("Prefix", MethodAttributes.Public | MethodAttributes.Static,
                typeof(void), new[] { typeof(TimerState).MakeByRefType() });
            prefix.DefineParameter(1, ParameterAttributes.Out, "__state");
            Mark(prefix, typeof(PatchPrefixAttribute), Priority.First);
            ILGenerator il = prefix.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, typeof(TimerEntry).GetMethod(enter));
            il.Emit(OpCodes.Ret);

            MethodBuilder finalizer = type.DefineMethod("Finalizer", MethodAttributes.Public | MethodAttributes.Static,
                typeof(void), new[] { typeof(TimerState), typeof(Exception) });
            finalizer.DefineParameter(1, ParameterAttributes.None, "__state");
            finalizer.DefineParameter(2, ParameterAttributes.None, "__exception");
            Mark(finalizer, typeof(PatchFinalizerAttribute), Priority.Last);
            il = finalizer.GetILGenerator();
            il.Emit(OpCodes.Ldc_I4, index);
            il.Emit(OpCodes.Ldarga_S, (byte)0);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Call, typeof(TimerEntry).GetMethod(leave));
            il.Emit(OpCodes.Ret);

            Type created = type.CreateType();
            var patch = (TimerPatch)Activator.CreateInstance(created);
            patch.Target = target;
            patch.Index = index;
            patch.Prefix = created.GetMethod("Prefix");
            patch.Finalizer = created.GetMethod("Finalizer");
            return patch;
        }

        private static void Mark(MethodBuilder method, Type attribute, int priority)
        {
            method.SetCustomAttribute(new CustomAttributeBuilder(attribute.GetConstructor(Type.EmptyTypes), new object[0]));
            method.SetCustomAttribute(new CustomAttributeBuilder(
                typeof(HarmonyPriority).GetConstructor(new[] { typeof(int) }), new object[] { priority }));
        }
    }
    public abstract class TimerPatch : ModulePatch
    {
        internal MethodBase Target;
        internal int Index;
        internal MethodInfo Prefix;
        internal MethodInfo Finalizer;
        internal static ManualLogSource SptLog => Logger;

        protected TimerPatch() : base(Timers.OwnerId)
        {
        }

        protected override MethodBase GetTargetMethod() => Target;
    }
    public struct TimerState
    {
        internal long Ticks;
        internal long Bytes;
        internal long OuterTicks;
        internal long OuterBytes;
    }
    public static class TimerEntry
    {
        [ThreadStatic] private static long innerTicks;
        [ThreadStatic] private static long innerBytes;
        public static void Enter(out TimerState state)
        {
            state = default;
            if (!ProfilerCore.Active)
                return;
            state.OuterTicks = innerTicks;
            state.OuterBytes = innerBytes;
            innerTicks = 0L;
            innerBytes = 0L;
            state.Bytes = GC.GetAllocatedBytesForCurrentThread();
            state.Ticks = Stopwatch.GetTimestamp();
        }
        public static void Leave(int index, in TimerState state, Exception exception)
        {
            if (state.Ticks == 0L)
                return;
            long elapsed = Stopwatch.GetTimestamp() - state.Ticks;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - state.Bytes;
            long selfTicks = elapsed - innerTicks;
            long selfBytes = bytes - innerBytes;
            innerTicks = state.OuterTicks + elapsed;
            innerBytes = state.OuterBytes + bytes;
            MethodStats row = Timers.Rows[index];
            if (row != null)
                row.Record(elapsed, selfTicks, Environment.CurrentManagedThreadId == ProfilerCore.MainThreadId,
                    exception != null, bytes, selfBytes);
        }
        public static void EnterProbe(out TimerState state)
        {
            state = default;
            if (!Calibration.On)
                return;
            state.OuterTicks = innerTicks;
            state.OuterBytes = innerBytes;
            innerTicks = 0L;
            innerBytes = 0L;
            state.Bytes = GC.GetAllocatedBytesForCurrentThread();
            state.Ticks = Stopwatch.GetTimestamp();
        }

        public static void LeaveProbe(int index, in TimerState state, Exception exception)
        {
            if (state.Ticks == 0L)
                return;
            long elapsed = Stopwatch.GetTimestamp() - state.Ticks;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - state.Bytes;
            long selfTicks = elapsed - innerTicks;
            long selfBytes = bytes - innerBytes;
            innerTicks = state.OuterTicks + elapsed;
            innerBytes = state.OuterBytes + bytes;
            Calibration.Lookup = Timers.Rows[index];
            Calibration.Record(elapsed, selfTicks, Environment.CurrentManagedThreadId == ProfilerCore.MainThreadId,
                exception != null, bytes, selfBytes);
        }
    }
}
