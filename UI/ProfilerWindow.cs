using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using Il2CppInterop.Runtime.Attributes;
using ModProfiler.Profiling;
using UnityEngine;
using UnityEngine.EventSystems;
using Options = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.GUILayoutOption>;

namespace ModProfiler.UI
{
    internal sealed class ProfilerWindow : MonoBehaviour
    {
        private enum SortColumn
        {
            Name,
            Avg,
            Max,
            Calls,
            Percent,
            Alloc,
            Total
        }

        private sealed class MethodRow
        {
            internal string Name;
            internal string Growth;
            internal string NestedUnder;
            internal long Exceptions;
            internal bool TopAllocator;
            internal string Category;
            internal double AvgMs;
            internal double InclusiveMs;
            internal double OffMs;
            internal double MaxMs;
            internal double Calls;
            internal double AllocKb;
            internal double TotalMs;
            internal GUIContent[] Cells;
            internal readonly List<GUIContent> Notes = new List<GUIContent>();
        }

        private sealed class ModRow
        {
            internal ModStats Mod;
            internal double AvgMs;
            internal double MaxMs;
            internal double Calls;
            internal double Percent;
            internal double AllocKb;
            internal double TotalMs;
            internal bool Growing;
            internal long Exceptions;
            internal bool Expanded;
            internal List<MethodRow> Methods = new List<MethodRow>();
            internal GUIContent[] Cells;
        }

        private const int WindowId = 0x4D505246;

        private const float NameWidth = 340f;
        private const float NumWidth = 72f;
        private const float TotalWidth = 92f;

        private bool _visible;
        private bool _mouseMode;
        private EventSystem _suppressedEventSystem;
        private Rect _rect = new Rect(80f, 80f, 880f, 560f);
        private Vector2 _scroll;
        private readonly HashSet<ModStats> _expanded = new HashSet<ModStats>();
        private SortColumn _sort = SortColumn.Avg;
        private bool _sortDesc = true;
        private readonly List<ModRow> _rows = new List<ModRow>();
        private float _nextRefresh;
        private GUIContent _header;
        private GUIContent _memory;
        private GUIContent _limit;
        private GUIContent _status;
        private float _statusUntil;

        private GUIStyle _rowStyle;
        private GUIStyle _numStyle;
        private GUIStyle _methodStyle;
        private GUIStyle _methodNumStyle;
        private GUIStyle _headStyle;
        private Options _noOptions;
        private Options _nameWidth;
        private Options _numWidth;
        private Options _totalWidth;
        private Options _buttonWidth;
        private Options _mouseWidth;
        private Options _closeWidth;
        private GUIContent _title;
        private GUIContent _pause, _resume, _rescan, _reset, _csv, _mouse, _mouseOn, _close;
        private GUIContent _scanNotice;
        private int _scanIn;
        private GUIContent[] _heads;
        private GUI.WindowFunction _drawWindow;
        internal static bool IsOpen { get; private set; }
        internal static int HotkeyFrame { get; private set; } = -1;
        public ProfilerWindow(IntPtr pointer) : base(pointer)
        {
        }

        private void Start()
        {
            Plugin.Log.LogInfo($"profiler overlay component running (hotkey: {Plugin.ToggleKey.Value})");
        }

        private void Update()
        {
            FrameClock.OnUpdate();
            StageClock.Check();

            GameInput.Tick();
            if ((_visible || !WebPanelController.OwnsHotkey) && Hotkey.IsPressed(Plugin.ToggleKey.Value))
            {
                HotkeyFrame = Time.frameCount;
                Toggle();
            }
            HeadlessCapture.Poll();
            string exportMessage = CsvExport.Poll();
            if (exportMessage != null)
                SetStatus(exportMessage);
            CsvExport.AutoTick();

            if (!_visible)
                return;

            if (_scanIn > 0)
            {
                if (--_scanIn == 0)
                    FirstScan();
                return;
            }

            UpdateEventSystemSuppression();
            Instrumenter.WatchPatches();

            if (Time.unscaledTime >= _nextRefresh)
            {
                RefreshRows();
                _nextRefresh = Time.unscaledTime + Plugin.RefreshInterval.Value;
            }
        }
        private void FixedUpdate()
        {
            ProfilerCore.CountFixedStep();
            StageClock.FixedStepRan();
        }
        [HideFromIl2Cpp]
        private void SetStatus(string text)
        {
            _status = string.IsNullOrEmpty(text) ? null : new GUIContent(text);
            _statusUntil = Time.unscaledTime + 10f;
        }

        private void OnDestroy()
        {
            SetMouseMode(false);
            RestoreEventSystem();
        }

        [HideFromIl2Cpp]
        private void SetMouseMode(bool on)
        {
            _mouseMode = on;
            GameInput.Request(GameInput.ProfilerWindow, block: on, cursor: on);
        }
        private void UpdateEventSystemSuppression()
        {
            bool suppress = _mouseMode;
            if (!suppress && Cursor.visible && Cursor.lockState != CursorLockMode.Locked)
            {
                Vector3 mouse = Input.mousePosition;
                suppress = _rect.Contains(new Vector2(mouse.x, Screen.height - mouse.y));
            }

            if (suppress)
            {
                if (_suppressedEventSystem != null)
                    return;
                EventSystem current = EventSystem.current;
                if (current != null && current.enabled)
                {
                    current.enabled = false;
                    _suppressedEventSystem = current;
                }
            }
            else
            {
                RestoreEventSystem();
            }
        }

        private void RestoreEventSystem()
        {
            if (_suppressedEventSystem == null)
                return;
            if (_suppressedEventSystem)
                _suppressedEventSystem.enabled = true;
            _suppressedEventSystem = null;
        }

        private void Toggle()
        {
            if (_visible)
            {
                _visible = IsOpen = false;
                _scanIn = 0;
                ProfilerCore.SetActive(false);
                SetMouseMode(false);
                RestoreEventSystem();
                return;
            }

            _visible = IsOpen = true;
            if (!ProfilerCore.Instrumented)
            {
                _scanIn = ScanAfterFrames;
                return;
            }
            StartMeasuring();
        }
        private const int ScanAfterFrames = 4;

        private void FirstScan()
        {
            if (!ProfilerCore.Instrumented)
            {
                Plugin.Log.LogInfo("first activation - instrumenting all mod code, this can take a moment...");
                Instrumenter.InstrumentAll();
            }
            StartMeasuring();
        }

        private void StartMeasuring()
        {
            if (!ProfilerCore.Active)
                ProfilerCore.ResetWindows();
            ProfilerCore.SetActive(true);
            _nextRefresh = 0f;
        }

        private void RefreshRows()
        {
            int frames = Math.Max(1, ProfilerCore.FramesObserved);
            double frameAvgMs = ProfilerCore.AverageFrameMs();

            _rows.Clear();
            foreach (ModStats mod in ProfilerCore.Mods)
            {
                if (mod.Methods.Count == 0)
                    continue;

                var row = new ModRow
                {
                    Mod = mod,
                    Expanded = _expanded.Contains(mod),
                    AvgMs = mod.WindowAvgMs(frames),
                    MaxMs = mod.WindowMaxMs(frames),
                    Calls = mod.WindowCallsPerFrame(frames),
                    AllocKb = mod.WindowKbPerFrame(frames),
                    TotalMs = mod.TotalSelfTicks * ProfilerCore.MsPerTick
                };
                row.Percent = frameAvgMs > 0.0 ? mod.WindowMainAvgMs(frames) / frameAvgMs * 100.0 : 0.0;

                foreach (MethodStats m in mod.Methods)
                    if (m.Growth != null && m.Growth.Growing)
                        row.Growing = true;
                row.Exceptions = mod.TotalExceptions();

                if (row.Expanded)
                {
                    MethodStats allocator = mod.TopAllocator(frames);
                    var methods = new List<MethodRow>(mod.Methods.Count);
                    foreach (MethodStats m in mod.Methods)
                    {
                        methods.Add(new MethodRow
                        {
                            Name = m.DisplayName,
                            NestedUnder = m.NestedUnder,
                            Exceptions = m.TotalExceptions,
                            Growth = m.Growth != null && m.Growth.Growing
                                ? $"            growing: {m.Growth.From:F1} → {m.Growth.To:F1} per frame over " +
                                  $"{Math.Max(0.0, (ProfilerCore.MeasuredSeconds - m.Growth.SinceSeconds) / 60.0):F0} measured min" +
                                  " - a leak candidate if it never falls back"
                                : null,
                            Category = m.Category,
                            AvgMs = m.WindowAvgMs(frames),
                            InclusiveMs = m.WindowInclusiveMs(frames),
                            OffMs = m.WindowOffMs(frames),
                            MaxMs = m.WindowMaxMs(frames),
                            Calls = m.WindowCallsPerFrame(frames),
                            AllocKb = m.WindowKbPerFrame(frames),
                            TopAllocator = m == allocator,
                            TotalMs = m.TotalSelfTicks * ProfilerCore.MsPerTick
                        });
                    }
                    methods.Sort((a, b) => b.AvgMs.CompareTo(a.AvgMs));
                    int n = Math.Min(Plugin.TopMethodsPerMod.Value, methods.Count);
                    for (int i = n; i < methods.Count; i++)
                        if (methods[i].Growth != null || methods[i].Exceptions > 0 || methods[i].TopAllocator)
                            methods[n++] = methods[i];
                    row.Methods = methods.GetRange(0, n);
                    foreach (MethodRow method in row.Methods)
                        SetTexts(method);
                }
                row.Cells = Cells(
                    (row.Expanded ? "▼ " : "▶ ") + (row.Growing ? "▲ " : "") + (row.Exceptions > 0 ? "! " : "") + mod.Name,
                    row.AvgMs.ToString("F2"), row.MaxMs.ToString("F2"), row.Calls.ToString("F1"),
                    row.Percent.ToString("F1") + " %", row.AllocKb.ToString("F1"), row.TotalMs.ToString("F0"));
                _rows.Add(row);
            }

            SortRows();

            double fps = frameAvgMs > 0.0 ? 1000.0 / frameAvgMs : 0.0;
            TimeSpan measured = TimeSpan.FromSeconds(ProfilerCore.MeasuredSeconds);
            double modsMs = ProfilerCore.ModsMainMs;
            double modsOffMs = ProfilerCore.ModsOffMs;
            int newPatches = Instrumenter.PatchedSinceScan();
            _header = new GUIContent(
                $"Frame Ø {frameAvgMs:F1} ms ({fps:F0} FPS)  |  mods Σ {modsMs:F2} ms/frame" +
                (frameAvgMs > 0.0 ? $" ({modsMs / frameAvgMs * 100.0:F1} %)" : "") +
                (modsOffMs >= 0.01 ? $" (+{modsOffMs:F2} ms on other threads)" : "") + "  |  " +
                $"{ProfilerCore.StatsByMethod.Count} methods" +
                (newPatches > 0 ? $" (+{newPatches} patch {(newPatches == 1 ? "method" : "methods")} without rows - Rescan)"
                    : ProfilerCore.RaidUnscanned ? " (no scan in a raid yet - Rescan)" : "") +
                $", window {frames}, measured {ProfilerCore.TotalFrames:N0} frames " +
                $"/ {(int)measured.TotalMinutes}:{measured.Seconds:00}" +
                (CsvExport.LastExportAt.HasValue ? $"  |  exported {CsvExport.LastExportAt.Value:HH:mm:ss}" : "") +
                (ProfilerCore.PatchFailures > 0 ? $"  |  {ProfilerCore.PatchFailures} patch failures" : "") +
                (ProfilerCore.NotMeasurableCount > 0 ? $"  |  {ProfilerCore.NotMeasurableCount} methods not measurable" : ""));
            _memory = new GUIContent(
                "game: " +
                $"GC {(ProfilerCore.GcModeEnabled ? "on" : "off")}" +
                (ProfilerCore.GcModeEnabled ? $" {ProfilerCore.GcPerSecond:F1}/s" : "") +
                ", " +
                (double.IsNaN(ProfilerCore.HeapMb) ? "heap n/a"
                    : $"heap {ProfilerCore.HeapMb:F0} MB (peak {ProfilerCore.HeapPeakMb:F0})") +
                (GcHeapSource.Available
                    ? $", alloc {ProfilerCore.AllocMbS:F1} MB/s (heap delta)"
                    : ", alloc rate n/a") +
                $"  |  mods: GC {ProfilerCore.ModGcPerMinute:F1}/min (up to {ProfilerCore.ModGcPauseMaxMs:F0} ms), heap {ProfilerCore.ModHeapMb:F0} MB, " +
                $"alloc {ProfilerCore.ModAllocMbS:F1} MB/s" +
                ProcessText() +
                (ProfilerCore.CaptureHeld ? "  |  headless capture running (Capture/Headless)" : ""));
            string limit = LimitText();
            _limit = limit.Length > 0 ? new GUIContent(limit) : null;
        }

        [HideFromIl2Cpp]
        private static void SetTexts(MethodRow m)
        {
            string prefix = (m.NestedUnder != null ? "↳ " : (m.Growth != null ? "▲ " : "")) + (m.Exceptions > 0 ? "! " : "");
            m.Cells = Cells("      [" + m.Category[0] + "] " + prefix + m.Name,
                m.AvgMs.ToString("F3"), m.MaxMs.ToString("F3"), m.Calls.ToString("F1"),
                "", m.AllocKb.ToString("F2"), m.TotalMs.ToString("F0"));
            if (m.Growth != null)
                m.Notes.Add(new GUIContent(m.Growth));
            if (m.Exceptions > 0)
                m.Notes.Add(new GUIContent($"            {m.Exceptions:N0} measured calls ended in an exception since the last reset" +
                                           " - their time includes the throw; LogOutput.log has the ones nothing caught"));
            if (m.InclusiveMs - m.AvgMs >= 0.01)
                m.Notes.Add(new GUIContent($"            {m.InclusiveMs:F3} ms with the measured methods it calls, which have rows of their own" +
                                           " (a method that calls itself counts at every level here)"));
            if (m.OffMs >= 0.01)
                m.Notes.Add(new GUIContent($"            {m.OffMs:F3} ms of it on other threads, beside the frame: not in Max ms"));
            if (m.NestedUnder != null)
                m.Notes.Add(new GUIContent($"            runs inside {m.NestedUnder}, whose row is shown without this one's time"));
        }
        [HideFromIl2Cpp]
        private static GUIContent[] Cells(string name, string avg, string max, string calls, string percent, string alloc, string total)
        {
            return new[]
            {
                new GUIContent(name), new GUIContent(avg), new GUIContent(max), new GUIContent(calls), new GUIContent(percent),
                new GUIContent(alloc), new GUIContent(total)
            };
        }
        [HideFromIl2Cpp]
        private static string LimitText()
        {
            if (!ProfilerCore.Limit.Summary(out int verdict, out double share, out FrameLimit.Timing t))
                return "";
            string limit = verdict == FrameLimit.Cap
                ? CapNames[ProfilerCore.Limit.CapSourceInWindow()]
                : verdict < FrameLimit.Balanced ? "the " + LimitNames[verdict] : null;
            return (limit != null
                    ? $"limited by {limit} in {share * 100.0:F0} % of frames"
                    : verdict == FrameLimit.Balanced ? "no single limit" : "limit unknown") +
                $"  |  busy per frame: main thread {t.MainMs:F1} ms, render thread {t.RenderMs:F1} ms, " +
                (t.GpuMs > 0.0 ? $"graphics card {t.GpuMs:F1} ms" : "graphics card n/a");
        }

        private static readonly string[] LimitNames = { "main thread", "render thread", "graphics card" };
        private static readonly string[] CapNames = { "a frame rate cap", "the frame rate limit", "VSync" };
        [HideFromIl2Cpp]
        private static string ProcessText()
        {
            ProcessMemory.Reading memory = MemorySource.Process;
            string text = double.IsNaN(memory.PrivateMb) ? "" : $"process {memory.PrivateMb / 1000.0:F1} GB";
            if (!double.IsNaN(memory.RamAvailableMb))
                text += (text.Length > 0 ? ", " : "") + $"RAM available {memory.RamAvailableMb / 1000.0:F1} GB";
            return text.Length > 0 ? "  |  " + text : "";
        }

        private void SortRows()
        {
            Comparison<ModRow> cmp;
            switch (_sort)
            {
                case SortColumn.Name:
                    cmp = (a, b) => string.Compare(a.Mod.Name, b.Mod.Name, StringComparison.OrdinalIgnoreCase);
                    break;
                case SortColumn.Max:
                    cmp = (a, b) => a.MaxMs.CompareTo(b.MaxMs);
                    break;
                case SortColumn.Calls:
                    cmp = (a, b) => a.Calls.CompareTo(b.Calls);
                    break;
                case SortColumn.Percent:
                    cmp = (a, b) => a.Percent.CompareTo(b.Percent);
                    break;
                case SortColumn.Alloc:
                    cmp = (a, b) => a.AllocKb.CompareTo(b.AllocKb);
                    break;
                case SortColumn.Total:
                    cmp = (a, b) => a.TotalMs.CompareTo(b.TotalMs);
                    break;
                default:
                    cmp = (a, b) => a.AvgMs.CompareTo(b.AvgMs);
                    break;
            }
            _rows.Sort(cmp);
            if (_sortDesc)
                _rows.Reverse();
        }

        private void OnGUI()
        {
            if (!_visible)
                return;
            EnsureStyles();
            if (_drawWindow == null)
                _drawWindow = (Action<int>)DrawWindow;
            _rect = GUI.Window(WindowId, _rect, _drawWindow, _title);
        }

        private void EnsureStyles()
        {
            if (_rowStyle != null)
                return;
            _rowStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
            _numStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleRight };
            _methodStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleLeft };
            _methodStyle.normal.textColor = new Color(0.72f, 0.72f, 0.72f);
            _methodNumStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleRight };
            _methodNumStyle.normal.textColor = new Color(0.72f, 0.72f, 0.72f);
            _headStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleLeft };

            _noOptions = new GUILayoutOption[0];
            _nameWidth = Width(NameWidth);
            _numWidth = Width(NumWidth);
            _totalWidth = Width(TotalWidth);
            _buttonWidth = Width(70f);
            _mouseWidth = Width(80f);
            _closeWidth = Width(26f);

            _title = new GUIContent("ModProfiler — CPU time per mod");
            _pause = new GUIContent("Pause");
            _resume = new GUIContent("Resume");
            _rescan = new GUIContent("Rescan");
            _reset = new GUIContent("Reset");
            _csv = new GUIContent("CSV");
            _mouse = new GUIContent("Mouse");
            _mouseOn = new GUIContent("Mouse ✓");
            _close = new GUIContent("X");
            _scanNotice = new GUIContent("Looking at the code of every mod for the first time since the game started.\n" +
                                         "The game stands still for a few seconds - it has not crashed.");
        }

        [HideFromIl2Cpp]
        private static Options Width(float width)
        {
            return new[] { GUILayout.Width(width) };
        }

        private void DrawWindow(int id)
        {
            if (_scanIn > 0)
            {
                GUILayout.Label(_scanNotice, _rowStyle, _noOptions);
                GUI.DragWindow(new Rect(0f, 0f, 100000f, 20f));
                return;
            }

            GUILayout.BeginHorizontal(_noOptions);
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && !ProfilerCore.CaptureHeld;
            if (GUILayout.Button(ProfilerCore.Active ? _pause : _resume, _buttonWidth))
                ProfilerCore.SetActive(!ProfilerCore.Active);
            GUI.enabled = wasEnabled;
            if (GUILayout.Button(_rescan, _buttonWidth))
            {
                Instrumenter.InstrumentAll();
                _nextRefresh = 0f;
            }
            if (GUILayout.Button(_reset, _buttonWidth))
            {
                ProfilerCore.ResetAll();
                _nextRefresh = 0f;
            }
            if (GUILayout.Button(_csv, _buttonWidth))
                ExportCsv();
            if (GUILayout.Button(_mouseMode ? _mouseOn : _mouse, _mouseWidth))
                SetMouseMode(!_mouseMode);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(_close, _closeWidth))
                Toggle();
            GUILayout.EndHorizontal();
            if (_header != null)
            {
                GUILayout.Label(_header, _headStyle, _noOptions);
                GUILayout.Label(_memory, _headStyle, _noOptions);
            }
            if (_limit != null)
                GUILayout.Label(_limit, _headStyle, _noOptions);

            DrawHeaderRow();

            _scroll = GUILayout.BeginScrollView(_scroll, _noOptions);
            for (int i = 0; i < _rows.Count; i++)
                DrawModRow(_rows[i]);
            GUILayout.EndScrollView();

            if (_status != null && Time.unscaledTime < _statusUntil)
                GUILayout.Label(_status, _headStyle, _noOptions);

            GUI.DragWindow(new Rect(0f, 0f, 100000f, 20f));
        }

        private void DrawHeaderRow()
        {
            _heads ??= Cells(Head("Mod", SortColumn.Name), Head("Ø ms", SortColumn.Avg), Head("Max ms", SortColumn.Max),
                Head("Calls/F", SortColumn.Calls), Head("% Frame", SortColumn.Percent), Head("KB/F", SortColumn.Alloc),
                Head("Σ ms", SortColumn.Total));
            GUIContent[] heads = _heads;
            GUILayout.BeginHorizontal(_noOptions);
            int column = 0;
            SortButton(heads[column++], SortColumn.Name, _nameWidth);
            SortButton(heads[column++], SortColumn.Avg, _numWidth);
            SortButton(heads[column++], SortColumn.Max, _numWidth);
            SortButton(heads[column++], SortColumn.Calls, _numWidth);
            SortButton(heads[column++], SortColumn.Percent, _numWidth);
            SortButton(heads[column++], SortColumn.Alloc, _numWidth);
            SortButton(heads[column], SortColumn.Total, _totalWidth);
            GUILayout.EndHorizontal();
        }

        [HideFromIl2Cpp]
        private string Head(string label, SortColumn column)
        {
            return _sort == column ? label + (_sortDesc ? " ▼" : " ▲") : label;
        }

        [HideFromIl2Cpp]
        private void SortButton(GUIContent label, SortColumn column, Options width)
        {
            if (!GUILayout.Button(label, width))
                return;
            if (_sort == column)
            {
                _sortDesc = !_sortDesc;
            }
            else
            {
                _sort = column;
                _sortDesc = column != SortColumn.Name;
            }
            _heads = null;
            SortRows();
        }

        [HideFromIl2Cpp]
        private void DrawModRow(ModRow row)
        {
            GUILayout.BeginHorizontal(_noOptions);
            if (GUILayout.Button(row.Cells[0], _rowStyle, _nameWidth))
            {
                if (!_expanded.Remove(row.Mod))
                    _expanded.Add(row.Mod);
                _nextRefresh = 0f;
            }
            DrawNumbers(row.Cells, _numStyle);
            GUILayout.EndHorizontal();
            for (int i = 0; i < row.Methods.Count; i++)
            {
                MethodRow m = row.Methods[i];
                GUILayout.BeginHorizontal(_noOptions);
                GUILayout.Label(m.Cells[0], _methodStyle, _nameWidth);
                DrawNumbers(m.Cells, _methodNumStyle);
                GUILayout.EndHorizontal();
                for (int n = 0; n < m.Notes.Count; n++)
                    GUILayout.Label(m.Notes[n], _methodStyle, _noOptions);
            }
        }

        [HideFromIl2Cpp]
        private void DrawNumbers(GUIContent[] cells, GUIStyle style)
        {
            for (int i = 1; i < cells.Length; i++)
                GUILayout.Label(cells[i], style, i == cells.Length - 1 ? _totalWidth : _numWidth);
        }

        private void ExportCsv()
        {
            try
            {
                SetStatus(CsvExport.Begin(CsvExport.TriggerManual));
            }
            catch (Exception e)
            {
                SetStatus("CSV export failed: " + e.Message);
                Plugin.Log.LogError(_status.text);
            }
        }
    }
}
