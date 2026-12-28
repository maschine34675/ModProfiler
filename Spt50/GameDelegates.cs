using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Il2CppInterop.Runtime;

namespace ModProfiler.Profiling
{
    internal static class GameDelegates
    {
        private static bool looked;
        private static Action<HashSet<MethodInfo>> withoutTarget;
        private static Action<HashSet<MethodInfo>> byTarget;
        internal static void Collect(HashSet<MethodInfo> into)
        {
            Look();
            withoutTarget?.Invoke(into);
            byTarget?.Invoke(into);
        }

        private static void Look()
        {
            if (looked)
                return;
            looked = true;
            withoutTarget = ReaderOf(Table("ConvertedStatic"));
            byTarget = ReaderOf(Table("ConvertedByTarget"));
            if (withoutTarget == null || byTarget == null)
                Plugin.Log.LogWarning("this version of Il2CppInterop keeps the delegates mods hand to the game "
                    + "differently - " + (withoutTarget == null && byTarget == null ? "they are" : "part of them is")
                    + " not measured");
        }

        private static object Table(string name) =>
            typeof(DelegateSupport).GetField(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                ?.GetValue(null);
        internal static Action<HashSet<MethodInfo>> ReaderOf(object table)
        {
            if (table == null)
                return null;
            Type methods = table.GetType();
            string reader = nameof(AddMethods);
            if (IsMade(methods, typeof(ConditionalWeakTable<,>), typeof(object)))
            {
                methods = methods.GetGenericArguments()[1];
                reader = nameof(AddMethodsByTarget);
            }
            if (!IsMade(methods, typeof(ConcurrentDictionary<,>), typeof((MethodInfo, Type))))
                return null;
            return typeof(GameDelegates).GetMethod(reader, BindingFlags.Static | BindingFlags.NonPublic)
                .MakeGenericMethod(methods.GetGenericArguments()[1])
                .CreateDelegate<Action<HashSet<MethodInfo>>>(table);
        }

        private static bool IsMade(Type type, Type of, Type key) =>
            type.IsGenericType && type.GetGenericTypeDefinition() == of && type.GetGenericArguments()[0] == key;

        private static void AddMethods<T>(ConcurrentDictionary<(MethodInfo, Type), T> table, HashSet<MethodInfo> into)
        {
            foreach (KeyValuePair<(MethodInfo, Type), T> entry in table)
                if (entry.Key.Item1 != null)
                    into.Add(entry.Key.Item1);
        }

        private static void AddMethodsByTarget<T>(
            ConditionalWeakTable<object, ConcurrentDictionary<(MethodInfo, Type), T>> table, HashSet<MethodInfo> into)
        {
            foreach (KeyValuePair<object, ConcurrentDictionary<(MethodInfo, Type), T>> target in table)
                AddMethods(target.Value, into);
        }
    }
}
