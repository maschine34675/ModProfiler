using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine.LowLevel;

namespace ModProfiler.Profiling
{
    internal static class LoopMarks
    {
        internal class ModProfilerFrameStart : Il2CppSystem.Object { public ModProfilerFrameStart(IntPtr p) : base(p) { } }
        internal class EarlyUpdateEnd : Il2CppSystem.Object { public EarlyUpdateEnd(IntPtr p) : base(p) { } }
        internal class FixedUpdateStart : Il2CppSystem.Object { public FixedUpdateStart(IntPtr p) : base(p) { } }
        internal class FixedUpdateEnd : Il2CppSystem.Object { public FixedUpdateEnd(IntPtr p) : base(p) { } }
        internal class PreUpdateStart : Il2CppSystem.Object { public PreUpdateStart(IntPtr p) : base(p) { } }
        internal class PreUpdateEnd : Il2CppSystem.Object { public PreUpdateEnd(IntPtr p) : base(p) { } }
        internal class UpdateStart : Il2CppSystem.Object { public UpdateStart(IntPtr p) : base(p) { } }
        internal class UpdateEnd : Il2CppSystem.Object { public UpdateEnd(IntPtr p) : base(p) { } }
        internal class PreLateUpdateStart : Il2CppSystem.Object { public PreLateUpdateStart(IntPtr p) : base(p) { } }
        internal class PreLateUpdateEnd : Il2CppSystem.Object { public PreLateUpdateEnd(IntPtr p) : base(p) { } }
        internal class PostLateUpdateStart : Il2CppSystem.Object { public PostLateUpdateStart(IntPtr p) : base(p) { } }
        internal class PostLateUpdateEnd : Il2CppSystem.Object { public PostLateUpdateEnd(IntPtr p) : base(p) { } }
        private static readonly Dictionary<Type, PlayerLoopSystem.UpdateFunction> Callbacks =
            new Dictionary<Type, PlayerLoopSystem.UpdateFunction>();
        private static readonly Dictionary<Type, Il2CppSystem.Type> Known = new Dictionary<Type, Il2CppSystem.Type>();

        private static Il2CppSystem.Type TypeOf(Type type)
        {
            if (Known.TryGetValue(type, out Il2CppSystem.Type known))
                return known;
            if (type.DeclaringType == typeof(LoopMarks) && !ClassInjector.IsTypeRegisteredInIl2Cpp(type))
                ClassInjector.RegisterTypeInIl2Cpp(type);
            return Known[type] = Il2CppType.From(type);
        }

        private static bool Same(Il2CppSystem.Type a, Il2CppSystem.Type b) =>
            a != null && b != null && a.Pointer == b.Pointer;
        internal static bool Contains(PlayerLoopSystem system, Type mark) => Contains(system, TypeOf(mark));

        private static bool Contains(PlayerLoopSystem system, Il2CppSystem.Type mark)
        {
            if (Same(system.type, mark))
                return true;
            Il2CppReferenceArray<PlayerLoopSystem> subs = system.subSystemList;
            if (subs == null)
                return false;
            for (int i = 0; i < subs.Length; i++)
            {
                if (Contains(subs[i], mark))
                    return true;
            }
            return false;
        }
        internal static bool Insert(ref PlayerLoopSystem root, Type phase, Type mark, Action callback, bool atEnd)
        {
            Il2CppReferenceArray<PlayerLoopSystem> phases = root.subSystemList;
            if (phases == null)
                return false;
            Il2CppSystem.Type phaseType = TypeOf(phase);
            for (int i = 0; i < phases.Length; i++)
            {
                PlayerLoopSystem target = phases[i];
                if (!Same(target.type, phaseType))
                    continue;
                if (!Callbacks.TryGetValue(mark, out PlayerLoopSystem.UpdateFunction function))
                    Callbacks[mark] = function = callback;
                Il2CppReferenceArray<PlayerLoopSystem> old = target.subSystemList;
                int count = old == null ? 0 : old.Length;
                var list = new Il2CppReferenceArray<PlayerLoopSystem>((long)(count + 1));
                int shift = atEnd ? 0 : 1;
                for (int k = 0; k < count; k++)
                    list[k + shift] = old[k];
                list[atEnd ? count : 0] = new PlayerLoopSystem { type = TypeOf(mark), updateDelegate = function };
                target.subSystemList = list;
                phases[i] = target;
                return true;
            }
            return false;
        }
    }
}
