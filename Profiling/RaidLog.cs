using System;
using System.Collections.Generic;

namespace ModProfiler.Profiling
{
    internal sealed class RaidLog
    {
        internal const int MaxEntries = 20;

        internal sealed class Entry
        {
            internal long World;
            internal long Id;
            internal string Map;
            internal long FirstFrame;
            internal long Frames;
        }
        internal readonly List<Entry> Entries = new List<Entry>();

        private bool resumed;
        internal void Count(long world, long frame, Func<string> askMap, Func<long> askId)
        {
            Entry last = Entries.Count > 0 ? Entries[Entries.Count - 1] : null;
            bool same = last != null && last.World == world && last.FirstFrame + last.Frames == frame;
            string map = null;
            long id = 0L;
            bool asked = false;
            if (same && resumed)
            {
                map = askMap();
                id = askId();
                asked = true;
                same = id == last.Id && string.Equals(map, last.Map, StringComparison.Ordinal);
            }
            resumed = false;
            if (!same)
            {
                if (!asked)
                {
                    map = askMap();
                    id = askId();
                }
                last = new Entry { World = world, Id = id, Map = map, FirstFrame = frame };
                Entries.Add(last);
                if (Entries.Count > MaxEntries)
                    Entries.RemoveAt(0);
            }
            last.Frames++;
        }
        internal void Resume()
        {
            resumed = true;
        }
        internal void Reset()
        {
            Entries.Clear();
        }
    }
}
