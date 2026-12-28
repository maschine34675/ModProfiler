using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using EFT.InputSystem;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ModProfiler.UI
{
    internal static class GameInput
    {
        internal const int ProfilerWindow = 1;
        internal const int WebPanel = 2;

        private static int _blockOwners;
        private static int _cursorOwners;
        private static bool _engaged;
        private static bool _unavailable;
        private static bool _cursorFlagSet;
        internal static bool Blocking => _blockOwners != 0;
        internal static void Install()
        {
        }

        internal static void Request(int owner, bool block, bool cursor)
        {
            _blockOwners = block ? _blockOwners | owner : _blockOwners & ~owner;
            _cursorOwners = cursor ? _cursorOwners | owner : _cursorOwners & ~owner;
            Apply();
        }
        internal static void Tick()
        {
            if (_engaged || (_blockOwners | _cursorOwners) != 0)
                Apply();
        }

        private static void Apply()
        {
            if (_unavailable)
            {
                GlobalFlag(_cursorOwners != 0);
                return;
            }

            try
            {
                if ((_blockOwners | _cursorOwners) != 0)
                    _engaged |= Node.Hold(_blockOwners != 0, _cursorOwners != 0);
                else if (_engaged)
                {
                    _engaged = false;
                    Node.Release();
                }
            }
            catch (Exception error)
            {
                _unavailable = true;
                try { Disarm(); } catch { }
                Plugin.Log.LogWarning("the input tree could not be used (" + error.GetType().Name + ": "
                    + error.Message + "); the game reacts to mouse and keys behind the profiler window.");
                GlobalFlag(_cursorOwners != 0);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Disarm()
        {
            ProfilerInputNode.Block = false;
            ProfilerInputNode.WantsCursor = false;
        }
        private static void GlobalFlag(bool on)
        {
            if (on == _cursorFlagSet)
                return;
            try
            {
                RaiseCursorEvent(on);
                _cursorFlagSet = on;
            }
            catch
            {
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RaiseCursorEvent(bool on) =>
            EFT.GlobalEvents.GlobalEventsController.Instance
                .CreateCommonEvent<EFT.GlobalEvents.ToggleShowInGameCursorEvent>()
                .Invoke(on);

        private static class Node
        {
            private static InputTree _tree;
            private static ProfilerInputNode _node;
            [MethodImpl(MethodImplOptions.NoInlining)]
            internal static bool Hold(bool block, bool cursor)
            {
                if (_tree == null)
                {
                    GameObject input = GameObject.Find("___Input");
                    _tree = input == null ? null : input.GetComponent<InputTree>();
                    if (_tree == null)
                        return false;
                }

                if (_node == null)
                {
                    if (!ClassInjector.IsTypeRegisteredInIl2Cpp<ProfilerInputNode>())
                        ClassInjector.RegisterTypeInIl2Cpp<ProfilerInputNode>();
                    var host = new GameObject("ModProfiler_InputNode");
                    UnityEngine.Object.DontDestroyOnLoad(host);
                    _node = host.AddComponent<ProfilerInputNode>();
                }

                var children = _tree._children;
                bool last = children != null && children.Count > 0
                    && children[children.Count - 1] != null
                    && children[children.Count - 1].Pointer == _node.Pointer;
                if (!last)
                {
                    if (_tree.Contains(_node))
                        _tree.Remove(_node);
                    _tree.Add(_node);
                }

                ProfilerInputNode.Block = block;
                ProfilerInputNode.WantsCursor = cursor;
                return true;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            internal static void Release()
            {
                ProfilerInputNode.Block = false;
                ProfilerInputNode.WantsCursor = false;
                if (_tree != null && _node != null && _tree.Contains(_node))
                    _tree.Remove(_node);
            }
        }
    }
    internal sealed class ProfilerInputNode : InputNode
    {
        internal static bool Block;
        internal static bool WantsCursor;

        private static HashSet<ECommand> _ending;

        public ProfilerInputNode(IntPtr pointer) : base(pointer)
        {
        }
        public override ETranslateResult TranslateCommand(ECommand command)
        {
            try
            {
                return Block && !EndsSomething(command) ? ETranslateResult.Block : ETranslateResult.Ignore;
            }
            catch
            {
                return ETranslateResult.Ignore;
            }
        }

        public override void TranslateAxes(ref Il2CppStructArray<float> axes)
        {
            try
            {
                if (Block)
                    axes = null;
            }
            catch
            {
            }
        }

        public override ECursorResult ShouldLockCursor() =>
            WantsCursor ? ECursorResult.ShowCursor : ECursorResult.Ignore;
        [HideFromIl2Cpp]
        private static bool EndsSomething(ECommand command)
        {
            if (_ending == null)
            {
                var found = new HashSet<ECommand>();
                foreach (ECommand value in Enum.GetValues<ECommand>())
                {
                    string name = value.ToString();
                    if (name != "ScrollToEnd"
                        && (name.StartsWith("End", StringComparison.Ordinal)
                            || name.StartsWith("Finish", StringComparison.Ordinal)
                            || name.StartsWith("Release", StringComparison.Ordinal)
                            || name.StartsWith("Stop", StringComparison.Ordinal)
                            || name.StartsWith("ReturnFrom", StringComparison.Ordinal)
                            || name.EndsWith("End", StringComparison.Ordinal)))
                        found.Add(value);
                }

                _ending = found;
            }

            return _ending.Contains(command);
        }
    }
}
