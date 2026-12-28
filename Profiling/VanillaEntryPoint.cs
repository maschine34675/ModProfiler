using System;

namespace ModProfiler.Profiling
{
    internal readonly struct VanillaEntryPoint
    {
        internal readonly string TypeName;
        internal readonly string MethodName;
        internal readonly Type[] Parameters;
        internal readonly string Kind;
        internal readonly string NestedUnder;

        internal VanillaEntryPoint(string typeName, string methodName, Type[] parameters, string kind, string nestedUnder)
        {
            TypeName = typeName;
            MethodName = methodName;
            Parameters = parameters;
            Kind = kind;
            NestedUnder = nestedUnder;
        }
    }
}
