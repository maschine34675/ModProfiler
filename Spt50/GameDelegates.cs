using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;

namespace ModProfiler.Profiling
{
    internal static class GameDelegates
    {
        private static bool looked;
        private static ConcurrentDictionary<(MethodInfo, Type), Il2CppObjectBase> withoutTarget;
        private static ConditionalWeakTable<object, ConcurrentDictionary<(MethodInfo, Type), Il2CppObjectBase>> byTarget;
        internal static void Collect(HashSet<MethodInfo> into)
        {
            Look();
            if (withoutTarget != null)
                foreach (KeyValuePair<(MethodInfo, Type), Il2CppObjectBase> entry in withoutTarget)
                    Add(entry.Key.Item1, into);
            if (byTarget != null)
                foreach (KeyValuePair<object, ConcurrentDictionary<(MethodInfo, Type), Il2CppObjectBase>> target in byTarget)
                    foreach (KeyValuePair<(MethodInfo, Type), Il2CppObjectBase> entry in target.Value)
                        Add(entry.Key.Item1, into);
        }

        private static void Add(MethodInfo method, HashSet<MethodInfo> into)
        {
            if (method != null)
                into.Add(method);
        }

        private static void Look()
        {
            if (looked)
                return;
            looked = true;
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            withoutTarget = typeof(DelegateSupport).GetField("ConvertedStatic", flags)?.GetValue(null)
                as ConcurrentDictionary<(MethodInfo, Type), Il2CppObjectBase>;
            byTarget = typeof(DelegateSupport).GetField("ConvertedByTarget", flags)?.GetValue(null)
                as ConditionalWeakTable<object, ConcurrentDictionary<(MethodInfo, Type), Il2CppObjectBase>>;
            if (withoutTarget == null || byTarget == null)
                Plugin.Log.LogWarning("this version of Il2CppInterop keeps the delegates mods hand to the game "
                    + "differently - " + (withoutTarget == null && byTarget == null ? "they are" : "part of them is")
                    + " not measured");
        }
    }
}
