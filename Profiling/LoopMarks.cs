using System;
using System.Collections.Generic;
using UnityEngine.LowLevel;

namespace ModProfiler.Profiling
{
    internal static class LoopMarks
    {
        internal struct ModProfilerFrameStart { }
        internal struct EarlyUpdateEnd { }
        internal struct FixedUpdateStart { }
        internal struct FixedUpdateEnd { }
        internal struct PreUpdateStart { }
        internal struct PreUpdateEnd { }
        internal struct UpdateStart { }
        internal struct UpdateEnd { }
        internal struct PreLateUpdateStart { }
        internal struct PreLateUpdateEnd { }
        internal struct PostLateUpdateStart { }
        internal struct PostLateUpdateEnd { }
        private static readonly Dictionary<Type, PlayerLoopSystem.UpdateFunction> Callbacks =
            new Dictionary<Type, PlayerLoopSystem.UpdateFunction>();
        internal static bool Contains(PlayerLoopSystem system, Type mark)
        {
            if (system.type == mark)
                return true;
            if (system.subSystemList == null)
                return false;
            foreach (PlayerLoopSystem sub in system.subSystemList)
            {
                if (Contains(sub, mark))
                    return true;
            }
            return false;
        }
        internal static bool Insert(ref PlayerLoopSystem root, Type phase, Type mark, Action callback, bool atEnd)
        {
            if (root.subSystemList == null)
                return false;
            for (int i = 0; i < root.subSystemList.Length; i++)
            {
                if (root.subSystemList[i].type != phase)
                    continue;
                if (!Callbacks.TryGetValue(mark, out PlayerLoopSystem.UpdateFunction function))
                    Callbacks[mark] = function = new PlayerLoopSystem.UpdateFunction(callback);
                PlayerLoopSystem target = root.subSystemList[i];
                var list = new List<PlayerLoopSystem>(target.subSystemList ?? new PlayerLoopSystem[0]);
                var system = new PlayerLoopSystem { type = mark, updateDelegate = function };
                if (atEnd)
                    list.Add(system);
                else
                    list.Insert(0, system);
                target.subSystemList = list.ToArray();
                root.subSystemList[i] = target;
                return true;
            }
            return false;
        }
    }
}
