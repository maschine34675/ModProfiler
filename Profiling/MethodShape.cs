using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace ModProfiler.Profiling
{
    internal static class MethodShape
    {
        internal static bool EndsInsideHandler(MethodBase method)
        {
            try
            {
                MethodBody body = method.GetMethodBody();
                byte[] code = body?.GetILAsByteArray();
                if (code == null)
                    return false;
                foreach (ExceptionHandlingClause clause in body.ExceptionHandlingClauses)
                    if (clause.HandlerOffset + clause.HandlerLength >= code.Length)
                        return true;
                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }
        private static readonly Dictionary<string, string[]> UnityMessages = BuildUnityMessages();

        private static Dictionary<string, string[]> BuildUnityMessages()
        {
            var messages = new Dictionary<string, string[]>(StringComparer.Ordinal);
            void Add(string[] parameters, params string[] names)
            {
                foreach (string name in names)
                    messages[name] = parameters;
            }
            Add(new string[0],
                "Update", "FixedUpdate", "LateUpdate", "OnGUI",
                "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy", "OnApplicationQuit",
                "OnPreCull", "OnPreRender", "OnPostRender", "OnRenderObject", "OnWillRenderObject",
                "OnBecameVisible", "OnBecameInvisible",
                "OnAnimatorMove", "OnTransformParentChanged", "OnTransformChildrenChanged",
                "OnRectTransformDimensionsChange", "OnCanvasGroupChanged", "OnCanvasHierarchyChanged",
                "OnDidApplyAnimationProperties", "OnParticleTrigger", "OnParticleSystemStopped",
                "OnMouseDown", "OnMouseUp", "OnMouseUpAsButton", "OnMouseEnter", "OnMouseExit", "OnMouseOver",
                "OnMouseDrag");
            Add(new[] { "RenderTexture", "RenderTexture" }, "OnRenderImage");
            Add(new[] { "Int32" }, "OnAnimatorIK");
            Add(new[] { "Boolean" }, "OnApplicationFocus", "OnApplicationPause");
            Add(new[] { "Single" }, "OnJointBreak");
            Add(new[] { "Collider" }, "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit");
            Add(new[] { "Collision" }, "OnCollisionEnter", "OnCollisionStay", "OnCollisionExit");
            Add(new[] { "ControllerColliderHit" }, "OnControllerColliderHit");
            Add(new[] { "GameObject" }, "OnParticleCollision");
            Add(new[] { "Collider2D" }, "OnTriggerEnter2D", "OnTriggerStay2D", "OnTriggerExit2D");
            Add(new[] { "Collision2D" }, "OnCollisionEnter2D", "OnCollisionStay2D", "OnCollisionExit2D");
            Add(new[] { "Joint2D" }, "OnJointBreak2D");
            Add(new[] { "PointerEventData" }, "OnPointerClick", "OnPointerDown", "OnPointerUp", "OnPointerEnter",
                "OnPointerExit", "OnPointerMove", "OnInitializePotentialDrag", "OnBeginDrag", "OnDrag", "OnEndDrag",
                "OnDrop", "OnScroll");
            Add(new[] { "BaseEventData" }, "OnSelect", "OnDeselect", "OnUpdateSelected", "OnSubmit", "OnCancel");
            Add(new[] { "AxisEventData" }, "OnMove");
            return messages;
        }
        internal static bool IsUnityMessage(MethodInfo method)
        {
            if (!UnityMessages.TryGetValue(method.Name, out string[] expected))
                return false;
            try
            {
                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length != expected.Length)
                    return false;
                for (int i = 0; i < expected.Length; i++)
                    if (parameters[i].ParameterType.Name != expected[i])
                        return false;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
        internal static bool IsCompilerStateMachine(Type type)
        {
            if (typeof(IAsyncStateMachine).IsAssignableFrom(type))
                return true;
            return typeof(IEnumerator).IsAssignableFrom(type)
                && !typeof(IEnumerable).IsAssignableFrom(type)
                && type.IsDefined(typeof(CompilerGeneratedAttribute), false);
        }
        private static readonly string[] FrameworkAssemblies =
        {
            "mscorlib", "netstandard", "System", "Microsoft",
            "Il2Cppmscorlib", "Il2CppSystem", "Il2CppMicrosoft", "Il2CppMono", "Il2CppInterop",
            "BepInEx", "0Harmony", "MonoMod", "Mono",
            "SPTushonka.Reflection", "spt-reflection",
        };

        private static readonly Dictionary<Assembly, bool> FrameworkByAssembly = new Dictionary<Assembly, bool>();

        internal static bool IsFrameworkAssembly(string name)
        {
            foreach (string known in FrameworkAssemblies)
                if (name.StartsWith(known, StringComparison.OrdinalIgnoreCase)
                    && (name.Length == known.Length || name[known.Length] == '.'))
                    return true;
            return false;
        }
        private static bool IsFramework(Assembly assembly)
        {
            if (!FrameworkByAssembly.TryGetValue(assembly, out bool framework))
            {
                framework = IsFrameworkAssembly(assembly.GetName().Name ?? "");
                FrameworkByAssembly[assembly] = framework;
            }
            return framework;
        }
        internal static bool HasForeignBase(Type type)
        {
            try
            {
                for (Type above = type.BaseType; above != null; above = above.BaseType)
                    if (above.Assembly != type.Assembly && !IsFramework(above.Assembly))
                        return true;
                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }
        internal static string ReplacedName(MethodBase method)
        {
            Type owner = method.DeclaringType;
            if (owner == null)
                return method.Name;
            string name = owner.Name;
            int tick = name.IndexOf('`');
            return (tick > 0 ? name.Substring(0, tick) : name) + "." + method.Name;
        }
        internal static MethodInfo ForeignBaseOf(MethodInfo method)
        {
            if (method.IsStatic || !method.IsVirtual || method.IsAbstract || method.IsSpecialName
                || (method.Attributes & MethodAttributes.NewSlot) != 0)
                return null;
            try
            {
                MethodInfo first = method.GetBaseDefinition();
                Type owner = first.DeclaringType;
                Type own = method.DeclaringType;
                if (owner == null || own == null || owner.Assembly == own.Assembly || IsFramework(owner.Assembly))
                    return null;
                return first;
            }
            catch (Exception)
            {
                return null;
            }
        }
        internal static string DelegateName(MethodInfo method)
        {
            Type ownerType = method.DeclaringType;
            while (ownerType != null && ownerType.Name.StartsWith("<", StringComparison.Ordinal))
                ownerType = ownerType.DeclaringType;
            string owner = ownerType != null ? ownerType.Name + "." : "";

            string name = method.Name;
            int gt = name.IndexOf('>');
            if (name.Length == 0 || name[0] != '<' || gt < 2)
                return $"{owner}{name} (delegate)";
            string outer = name.Substring(1, gt - 1).TrimStart('.');
            string rest = name.Substring(gt + 1);
            if (rest.StartsWith("g__", StringComparison.Ordinal))
            {
                int bar = rest.IndexOf('|');
                string local = bar > 3 ? rest.Substring(3, bar - 3) : rest.Substring(3);
                return $"{owner}{outer}.{local} (delegate)";
            }
            int underscore = rest.LastIndexOf('_');
            int ordinal = 0;
            if (underscore >= 0)
                int.TryParse(rest.Substring(underscore + 1), out ordinal);
            return ordinal > 0 ? $"{owner}{outer} (lambda {ordinal + 1})" : $"{owner}{outer} (lambda)";
        }
    }
}
