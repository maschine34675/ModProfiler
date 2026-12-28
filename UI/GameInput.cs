namespace ModProfiler.UI
{
    internal static class GameInput
    {
        internal const int ProfilerWindow = 1;
        internal const int WebPanel = 2;

        private static bool _cursorWanted;
        internal static bool Blocking => GameInputBlocker.Blocked;
        internal static void Install() => GameInputBlocker.Apply();
        internal static void Request(int owner, bool block, bool cursor)
        {
            if (owner == ProfilerWindow && cursor != _cursorWanted)
            {
                _cursorWanted = cursor;
                CursorRequestNode.Want(cursor);
            }
            GameInputBlocker.Blocked = block;
        }
        internal static void Tick()
        {
        }
    }
}
