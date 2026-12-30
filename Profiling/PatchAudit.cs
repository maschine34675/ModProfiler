using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using ModProfiler.UI;

namespace ModProfiler.Profiling
{
    internal sealed class PatchAudit
    {
        internal sealed class Rewrite
        {
            internal string Mod;
            internal string Patch;
            internal string Target;
            internal string Kind;
        }

        internal sealed class SharedTarget
        {
            internal string Target;
            internal List<string> Mods;
        }
        private static MethodBase[] look;
        private static int lookNext;
        private static int lookCount;
        private static readonly HashSet<MethodBase> Fresh = new HashSet<MethodBase>();
        internal static bool LookUnderWay => look != null;
        internal static int NewPatchMethods(HashSet<MethodBase> seen, Func<MethodInfo, bool> counts, bool remember)
        {
            look = null;
            if (!LookStep(seen, counts, int.MaxValue, out int count))
                return -1;
            if (remember)
                seen.UnionWith(Fresh);
            return count;
        }
        internal static bool LookStep(HashSet<MethodBase> seen, Func<MethodInfo, bool> counts, int budget, out int count)
        {
            count = 0;
            try
            {
                if (look == null)
                {
                    IEnumerable<MethodBase> patched = HarmonyLib.Public.Patching.PatchManager.GetPatchedMethods();
                    look = patched as MethodBase[] ?? patched.ToArray();
                    lookNext = 0;
                    lookCount = 0;
                    Fresh.Clear();
                }
                int end = budget < look.Length - lookNext ? lookNext + budget : look.Length;
                for (; lookNext < end; lookNext++)
                {
                    PatchInfo info = HarmonyLib.Public.Patching.PatchManager.GetPatchInfo(look[lookNext]);
                    if (info == null)
                        continue;
                    lookCount += Unseen(info.prefixes, seen, counts);
                    lookCount += Unseen(info.postfixes, seen, counts);
                    lookCount += Unseen(info.finalizers, seen, counts);
                }
                if (lookNext < look.Length)
                    return false;
                look = null;
                count = lookCount;
                return true;
            }
            catch (Exception)
            {
                look = null;
                return false;
            }
        }

        private static int Unseen(Patch[] patches, HashSet<MethodBase> seen, Func<MethodInfo, bool> counts)
        {
            int count = 0;
            for (int i = 0; i < patches.Length; i++)
            {
                MethodInfo method = patches[i].PatchMethod;
                if (method == null || seen.Contains(method) || !Fresh.Add(method))
                    continue;
                if (counts(method))
                    count++;
            }
            return count;
        }

        internal readonly List<Rewrite> Rewrites = new List<Rewrite>();
        internal readonly List<SharedTarget> SharedTargets = new List<SharedTarget>();

        private readonly Func<MethodInfo, string> modOf;
        private readonly Func<MethodBase, string> targetName;
        private readonly List<string> owners = new List<string>(4);
        internal PatchAudit(Func<MethodInfo, string> modOf, Func<MethodBase, string> targetName)
        {
            this.modOf = modOf;
            this.targetName = targetName;
        }

        internal void Add(MethodBase original, Patches info)
        {
            if (original == null || info == null)
                return;
            string target = targetName(original);

            AddRewrites(info.Transpilers, "transpiler", target);
            AddRewrites(info.ILManipulators, "ilmanipulator", target);

            owners.Clear();
            AddOwners(info.Prefixes);
            AddOwners(info.Postfixes);
            AddOwners(info.Finalizers);
            AddOwners(info.Transpilers);
            AddOwners(info.ILManipulators);
            if (owners.Count > 1)
            {
                var mods = new List<string>(owners);
                mods.Sort(StringComparer.OrdinalIgnoreCase);
                SharedTargets.Add(new SharedTarget { Target = target, Mods = mods });
            }
        }
        internal void Finish()
        {
            Rewrites.Sort((a, b) =>
            {
                int c = StringComparer.OrdinalIgnoreCase.Compare(a.Mod, b.Mod);
                if (c == 0)
                    c = StringComparer.Ordinal.Compare(a.Target, b.Target);
                return c != 0 ? c : StringComparer.Ordinal.Compare(a.Patch, b.Patch);
            });
            SharedTargets.Sort((a, b) =>
            {
                int c = StringComparer.Ordinal.Compare(a.Target, b.Target);
                return c != 0 ? c : StringComparer.Ordinal.Compare(string.Join("|", a.Mods), string.Join("|", b.Mods));
            });
        }
        internal static void WriteJson(JsonBuilder json, PatchAudit audit)
        {
            if (audit == null)
            {
                json.Value("transpilers", (string)null)
                    .Value("shared_targets", (string)null);
                return;
            }
            json.BeginArray("transpilers");
            foreach (Rewrite rewrite in audit.Rewrites)
                json.BeginObject()
                    .Value("mod", rewrite.Mod)
                    .Value("patch", rewrite.Patch)
                    .Value("target", rewrite.Target)
                    .Value("kind", rewrite.Kind)
                .EndObject();
            json.EndArray()
                .BeginArray("shared_targets");
            foreach (SharedTarget shared in audit.SharedTargets)
            {
                json.BeginObject()
                    .Value("target", shared.Target)
                    .BeginArray("mods");
                foreach (string mod in shared.Mods)
                    json.Item(mod);
                json.EndArray().EndObject();
            }
            json.EndArray();
        }
        internal int RewritingMods()
        {
            var mods = new HashSet<string>(StringComparer.Ordinal);
            foreach (Rewrite r in Rewrites)
                mods.Add(r.Mod);
            return mods.Count;
        }

        private void AddRewrites(ReadOnlyCollection<Patch> patches, string kind, string target)
        {
            if (patches == null)
                return;
            foreach (Patch patch in patches)
            {
                MethodInfo method = patch.PatchMethod;
                string mod = method != null && method.DeclaringType != null ? modOf(method) : null;
                if (mod == null)
                    continue;
                Rewrites.Add(new Rewrite
                {
                    Mod = mod,
                    Patch = method.DeclaringType.Name + "." + method.Name,
                    Target = target,
                    Kind = kind,
                });
            }
        }

        private void AddOwners(ReadOnlyCollection<Patch> patches)
        {
            if (patches == null)
                return;
            foreach (Patch patch in patches)
            {
                MethodInfo method = patch.PatchMethod;
                string mod = method != null && method.DeclaringType != null ? modOf(method) : null;
                if (mod != null && !owners.Contains(mod))
                    owners.Add(mod);
            }
        }
    }
}
