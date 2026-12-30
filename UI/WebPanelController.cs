using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime.Attributes;
using ModProfiler.Profiling;
using UnityEngine;

namespace ModProfiler.UI
{
    internal sealed class WebPanelController : MonoBehaviour
    {
        internal static volatile bool OwnsHotkey;

        private bool shown;
        private float nextSnapshot;
        private readonly StringBuilder json = new StringBuilder(16 * 1024);
        private readonly StringBuilder reply = new StringBuilder(4 * 1024);
        private readonly List<MethodStats> methodScratch = new List<MethodStats>();
        private static string pageHtml;
        private bool blockingGameInput;
        public WebPanelController(IntPtr pointer) : base(pointer)
        {
        }

        private void Start()
        {
            if (!Plugin.PreferWebUi.Value || !WebOverlayGate.IsLoaded)
            {
                enabled = false;
                return;
            }
            if (!WebOverlayGate.IsUsable)
            {
                Plugin.Log.LogInfo("Anvil-WebOverlay " + WebOverlayGate.FoundVersion + " found, but "
                    + WebOverlayGate.MinimumVersion + " or newer is needed for the web window - using the IMGUI overlay.");
                enabled = false;
                return;
            }
            OwnsHotkey = true;
            Plugin.Log.LogDebug("Anvil-WebOverlay " + WebOverlayGate.FoundVersion + " found; the profiler uses the web window.");
        }

        private void Update()
        {
            WebOverlayGate.Pump();
            if (!enabled)
                return;
            bool live = WebOverlayGate.IsVisible();
            if (live != shown)
            {
                shown = live;
                if (live && !ProfilerCore.Instrumented)
                {
                    firstScanAt = Time.unscaledTime + FirstScanWaitSeconds;
                    WebOverlayGate.Post("firstscan", "");
                }
                else
                {
                    firstScanAt = float.PositiveInfinity;
                    ProfilerCore.SetActive(live);
                    if (live)
                        nextSnapshot = 0f;
                }
            }
            if (CsvExport.LastExportMessage != lastExportShown)
            {
                lastExportShown = CsvExport.LastExportMessage;
                nextSnapshot = 0f;
            }

            ManageRaidInput();
            ReportInputState();

            FollowDisplayMode();
            if (OwnsHotkey && !ProfilerWindow.IsOpen && ProfilerWindow.HotkeyFrame != Time.frameCount
                && Hotkey.IsPressed(Plugin.ToggleKey.Value))
                TogglePanel();
            if (shown && Time.unscaledTime >= firstScanAt)
                FirstScan();
            if (shown)
                Instrumenter.WatchPatches();
            if (shown && ProfilerCore.Instrumented && ProfilerCore.FramesObserved > 0
                && Time.unscaledTime >= nextSnapshot)
            {
                nextSnapshot = Time.unscaledTime + Plugin.RefreshInterval.Value;
                WebOverlayGate.Post("snap", BuildSnapshot());
            }
        }
        private void ManageRaidInput()
        {
            bool panelHoldsFocus = shown && ForegroundProbe.OverlayInFront();
            if (panelHoldsFocus)
            {
                if (!blockingGameInput)
                {
                    blockingGameInput = true;
                    GameInput.Request(GameInput.WebPanel, block: true, cursor: false);
                }
            }
            else
                ReleaseGameInput();
        }
        private void ReportInputState()
        {
            if (!Plugin.LogInputState.Value)
                return;
            string state = "shown=" + shown
                + " overlayInFront=" + ForegroundProbe.OverlayInFront()
                + " blocking=" + blockingGameInput
                + " blocked=" + GameInput.Blocking
                + " gameWindow=" + ForegroundProbe.GameWindowHandle.ToString("X")
                + " foreground=" + ForegroundProbe.ForegroundHandle.ToString("X");
            if (state == lastInputState)
                return;
            lastInputState = state;
            Plugin.Log.LogInfo("input: " + state);
        }

        private string lastInputState;
        private string lastExportShown;
        private void ReleaseGameInput()
        {
            if (!blockingGameInput)
                return;
            blockingGameInput = false;
            GameInput.Request(GameInput.WebPanel, block: false, cursor: false);
        }

        private void OnDestroy()
        {
            ReleaseGameInput();
            if (WebOverlayGate.IsUsable)
                WebOverlayGate.Shutdown();
        }
        private void FollowDisplayMode()
        {
            bool canShow = WebOverlayGate.CanShow();
            if (canShow == OwnsHotkey)
                return;
            OwnsHotkey = canShow;
            if (!canShow && shown)
                TogglePanel();
            Plugin.Log.LogInfo(canShow
                ? "the profiler uses the web window again"
                : "the game runs in exclusive fullscreen, where the web window cannot show - using the built-in overlay");
        }
        private const float FirstScanWaitSeconds = 3f;
        private float firstScanAt = float.PositiveInfinity;
        [HideFromIl2Cpp]
        private string FirstScan()
        {
            firstScanAt = float.PositiveInfinity;
            if (!WebOverlayGate.IsVisible())
                return "";
            if (!ProfilerCore.Instrumented)
            {
                Plugin.Log.LogInfo("first activation - instrumenting all mod code, this can take a moment...");
                Instrumenter.InstrumentAll();
            }
            if (!ProfilerCore.Active)
                ProfilerCore.ResetWindows();
            ProfilerCore.SetActive(true);
            nextSnapshot = 0f;
            return "first scan complete: " + ProfilerCore.StatsByMethod.Count + " methods instrumented";
        }

        private void TogglePanel()
        {
            if (!shown && ProfilerCore.Instrumented && !ProfilerCore.Active)
                ProfilerCore.ResetWindows();

            string html = LoadPage();
            if (html == null || !WebOverlayGate.Toggle(html, 960, 640,
                    Plugin.ToggleKey.Value,
                    onChannel: OnChannel,
                    onRequest: OnRequest,
                    onFailed: HandOverToImgui,
                    logWarning: w => Plugin.Log.LogWarning(w)))
            {
                HandOverToImgui();
                return;
            }

            shown = !shown;
            if (shown && !ProfilerCore.Instrumented)
            {
                shown = false;
                return;
            }
            firstScanAt = float.PositiveInfinity;
            ProfilerCore.SetActive(shown);
            if (shown)
                nextSnapshot = 0f;
        }
        private void HandOverToImgui()
        {
            OwnsHotkey = false;
            shown = false;
            firstScanAt = float.PositiveInfinity;
            ProfilerCore.SetActive(false);
            ReleaseGameInput();
            enabled = false;
        }

        [HideFromIl2Cpp]
        private static string LoadPage()
        {
            if (pageHtml != null)
                return pageHtml;
            try
            {
                using (Stream stream = typeof(WebPanelController).Assembly
                           .GetManifestResourceStream("ModProfiler.profiler.html"))
                {
                    if (stream == null)
                        throw new FileNotFoundException("embedded resource ModProfiler.profiler.html");
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                        pageHtml = reader.ReadToEnd();
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("could not load the profiler page: " + e.Message);
            }
            return pageHtml;
        }
        [HideFromIl2Cpp]
        private void OnChannel(string channel, string payload)
        {
            if (channel != "cmd" || payload == null)
                return;
            switch (payload)
            {
                case "pause":
                    ProfilerCore.SetActive(false);
                    nextSnapshot = 0f;
                    break;
                case "resume":
                    if (ProfilerCore.Instrumented)
                        ProfilerCore.SetActive(shown);
                    nextSnapshot = 0f;
                    break;
                case "reset":
                    ProfilerCore.ResetAll();
                    nextSnapshot = 0f;
                    break;
                case "close":
                    if (shown)
                        TogglePanel();
                    break;
            }
        }
        [HideFromIl2Cpp]
        private string OnRequest(string channel, string payload)
        {
            if (channel == "methods")
                return BuildMethods(payload);
            if (channel == "failures")
                return BuildFailures();
            if (channel != "action")
                return null;
            switch (payload)
            {
                case "csv":
                    if (!ProfilerCore.Instrumented)
                        return "nothing to export before the first scan";
                    try
                    {
                        return CsvExport.Begin(CsvExport.TriggerManual);
                    }
                    catch (Exception e)
                    {
                        Plugin.Log.LogError("CSV export failed: " + e.Message);
                        return "CSV export failed: " + e.Message;
                    }
                case "rescan":
                    if (lastRescanFrame != Time.frameCount)
                    {
                        lastRescanFrame = Time.frameCount;
                        Instrumenter.InstrumentAll();
                        nextSnapshot = 0f;
                    }
                    return "rescan complete: " + ProfilerCore.StatsByMethod.Count + " methods instrumented";
                case "state":
                    if (!ProfilerCore.Instrumented)
                        return "scan";
                    if (!float.IsPositiveInfinity(firstScanAt))
                        FirstScan();
                    return "ready";
                case "scan":
                    return FirstScan();
                default:
                    return null;
            }
        }

        private int lastRescanFrame = -1;
        [HideFromIl2Cpp]
        private string BuildFailures()
        {
            reply.Length = 0;
            reply.Append('[');
            AppendFailures(ProfilerCore.PatchFailureDetails, false);
            AppendFailures(ProfilerCore.NotMeasurable, true);
            reply.Append(']');
            return reply.ToString();
        }

        [HideFromIl2Cpp]
        private void AppendFailures(List<ProfilerCore.PatchFailure> failures, bool notMeasurable)
        {
            for (int i = 0; i < failures.Count; i++)
            {
                if (reply.Length > 1)
                    reply.Append(',');
                reply.Append("{\"m\":");
                AppendJsonString(reply, failures[i].Mod);
                reply.Append(",\"n\":");
                AppendJsonString(reply, failures[i].Method);
                reply.Append(",\"r\":");
                AppendJsonString(reply, failures[i].Reason);
                if (notMeasurable)
                    reply.Append(",\"u\":1");
                reply.Append('}');
            }
        }

        [HideFromIl2Cpp]
        private string BuildMethods(string modName)
        {
            ModStats mod = null;
            if (modName != null)
                foreach (ModStats candidate in ProfilerCore.Mods)
                    if (candidate.Name == modName)
                    {
                        mod = candidate;
                        break;
                    }
            if (mod == null)
                return "[]";

            int frames = Math.Max(1, ProfilerCore.FramesObserved);
            methodScratch.Clear();
            methodScratch.AddRange(mod.Methods);
            methodScratch.Sort((a, b) => b.WindowAvgMs(frames).CompareTo(a.WindowAvgMs(frames)));
            int n = Math.Min(Plugin.TopMethodsPerMod.Value, methodScratch.Count);
            MethodStats allocator = mod.TopAllocator(frames);
            for (int i = n; i < methodScratch.Count; i++)
                if (methodScratch[i] == allocator
                    || (methodScratch[i].Growth != null && methodScratch[i].Growth.Growing) || methodScratch[i].TotalExceptions > 0)
                    methodScratch[n++] = methodScratch[i];

            reply.Length = 0;
            reply.Append('[');
            for (int i = 0; i < n; i++)
            {
                MethodStats m = methodScratch[i];
                if (i > 0)
                    reply.Append(',');
                reply.Append("{\"n\":");
                AppendJsonString(reply, m.DisplayName);
                reply.Append(",\"c\":\"").Append(m.Category.Length > 0 ? m.Category[0] : '?').Append('"');
                if (m.NestedUnder != null)
                {
                    reply.Append(",\"nu\":");
                    AppendJsonString(reply, m.NestedUnder);
                }
                AppendNumbers(reply, m.WindowAvgMs(frames), m.WindowMaxMs(frames),
                    m.WindowCallsPerFrame(frames), m.TotalSelfTicks * ProfilerCore.MsPerTick, m.WindowKbPerFrame(frames));
                reply.Append(",\"incl\":").Append(m.WindowInclusiveMs(frames).ToString("F4", CultureInfo.InvariantCulture));
                AppendOffThread(reply, m.WindowOffMs(frames));
                if (m.Growth != null && m.Growth.Growing)
                {
                    reply.Append(",\"g\":");
                    AppendGrowth(reply, m.Growth);
                }
                if (m.TotalExceptions > 0)
                    reply.Append(",\"x\":").Append(m.TotalExceptions.ToString(CultureInfo.InvariantCulture));
                reply.Append('}');
            }
            reply.Append(']');
            return reply.ToString();
        }
        [HideFromIl2Cpp]
        private static void AppendGrowth(StringBuilder sb, GrowthTracker growth)
        {
            sb.Append('[');
            AppendGrowthValues(sb, growth);
            sb.Append(']');
        }
        [HideFromIl2Cpp]
        private static void AppendGrowthValues(StringBuilder sb, GrowthTracker growth)
        {
            double minutes = Math.Max(0.0, (ProfilerCore.MeasuredSeconds - growth.SinceSeconds) / 60.0);
            sb.Append(growth.From.ToString("F1", CultureInfo.InvariantCulture))
              .Append(',').Append(growth.To.ToString("F1", CultureInfo.InvariantCulture))
              .Append(',').Append(minutes.ToString("F1", CultureInfo.InvariantCulture));
        }
        [HideFromIl2Cpp]
        private string BuildSnapshot()
        {
            int frames = Math.Max(1, ProfilerCore.FramesObserved);

            json.Length = 0;
            json.Append("{\"frameMs\":").Append(ProfilerCore.AverageFrameMs().ToString("F2", CultureInfo.InvariantCulture))
                .Append(",\"active\":").Append(ProfilerCore.Active ? "true" : "false")
                .Append(",\"headless\":").Append(ProfilerCore.CaptureHeld ? "true" : "false")
                .Append(",\"methods\":").Append(ProfilerCore.StatsByMethod.Count)
                .Append(",\"frames\":").Append(frames)
                .Append(",\"profiled\":[").Append(ProfilerCore.ProfiledMainMs.ToString("F3", CultureInfo.InvariantCulture))
                .Append(',').Append(ProfilerCore.ProfiledOffMs.ToString("F3", CultureInfo.InvariantCulture)).Append(']')
                .Append(",\"parts\":[").Append(ProfilerCore.ModsMainMs.ToString("F3", CultureInfo.InvariantCulture))
                .Append(',').Append(ProfilerCore.ModsOffMs.ToString("F3", CultureInfo.InvariantCulture)).Append(']')
                .Append(",\"newPatches\":").Append(Instrumenter.PatchedSinceScan())
                .Append(",\"raidUnscanned\":").Append(ProfilerCore.RaidUnscanned ? "true" : "false")
                .Append(",\"failures\":").Append(ProfilerCore.PatchFailures)
                .Append(",\"unmeasured\":").Append(ProfilerCore.NotMeasurableCount)
                .Append(",\"gc\":").Append(ProfilerCore.GcCount())
                .Append(",\"gcOn\":").Append(ProfilerCore.GcModeEnabled ? "true" : "false")
                .Append(",\"gcRate\":").Append(ProfilerCore.GcPerSecond.ToString("F2", CultureInfo.InvariantCulture))
                .Append(",\"heapMb\":").Append(MbOrNull(ProfilerCore.HeapMb))
                .Append(",\"heapPeakMb\":").Append(MbOrNull(ProfilerCore.HeapPeakMb))
                .Append(",\"allocMbS\":").Append(GcHeapSource.Available
                    ? ProfilerCore.AllocMbS.ToString("F2", CultureInfo.InvariantCulture)
                    : "null")
                .Append(",\"allocSource\":\"").Append(GcHeapSource.SourceName).Append('"')
                .Append(",\"modHeap\":").Append(ModHeap())
                .Append(",\"limit\":").Append(LimitOrNull())
                .Append(",\"processMb\":").Append(NumberOrNull(MemorySource.Process.PrivateMb))
                .Append(",\"ramFreeMb\":").Append(NumberOrNull(MemorySource.Process.RamAvailableMb))
                .Append(",\"measuredFrames\":").Append(ProfilerCore.TotalFrames)
                .Append(",\"measuredSeconds\":").Append(ProfilerCore.MeasuredSeconds.ToString("F1", CultureInfo.InvariantCulture))
                .Append(",\"lastExport\":");
            AppendJsonString(json, CsvExport.LastExportMessage);
            json.Append(",\"lastExportAt\":");
            AppendJsonString(json, CsvExport.LastExportAt?.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
            if (!double.IsNaN(Calibration.FloorUs))
                json.Append(",\"floorUs\":").Append(Calibration.FloorUs.ToString("F3", CultureInfo.InvariantCulture));
            json.Append(",\"spikes\":[");

            int firstSpike = Math.Max(0, ProfilerCore.Spikes.Count - ProfilerCore.SpikesInSnapshot);
            for (int i = firstSpike; i < ProfilerCore.Spikes.Count; i++)
            {
                ProfilerCore.SpikeEntry spike = ProfilerCore.Spikes[i];
                if (i > firstSpike)
                    json.Append(',');
                json.Append("{\"t\":\"").Append(spike.Time).Append("\",\"ms\":")
                    .Append(spike.FrameMs.ToString("F1", CultureInfo.InvariantCulture))
                    .Append(",\"gc\":").Append(spike.Gc ? "true" : "false")
                    .Append(",\"r\":").Append(spike.InRaid == null ? "null" : spike.InRaid.Value ? "true" : "false")
                    .Append(",\"rt\":").Append(double.IsNaN(spike.JitMs) ? "null"
                        : "[" + spike.ModGcMs.ToString("F1", CultureInfo.InvariantCulture)
                        + "," + spike.JitMs.ToString("F1", CultureInfo.InvariantCulture)
                        + "," + spike.GameGcMs.ToString("F1", CultureInfo.InvariantCulture) + "]")
                    .Append(",\"gk\":").Append(spike.ModGcGen < 0 ? "null"
                        : spike.ModGcGen == 2 && spike.ModGcBackground ? "12"
                        : spike.ModGcGen.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"ft\":").Append(spike.Timing == null ? "null" : BusyTimes(spike.Timing.Value))
                    .Append(",\"st\":");
                if (spike.Stages == null)
                {
                    json.Append("null");
                }
                else
                {
                    json.Append('[');
                    for (int s = 0; s < spike.Stages.Length; s++)
                    {
                        if (s > 0)
                            json.Append(',');
                        json.Append(spike.Stages[s].ToString("F1", CultureInfo.InvariantCulture));
                    }
                    json.Append(']');
                }
                json.Append(",\"top\":[");
                for (int k = 0; k < spike.Top.Count; k++)
                {
                    ProfilerCore.SpikeContributor top = spike.Top[k];
                    if (k > 0)
                        json.Append(',');
                    json.Append('[');
                    AppendJsonString(json, top.Mod);
                    json.Append(',').Append(top.Ms.ToString("F1", CultureInfo.InvariantCulture)).Append(',');
                    AppendJsonString(json, top.Method);
                    json.Append(',').Append(top.MethodMs.ToString("F1", CultureInfo.InvariantCulture)).Append(']');
                }
                json.Append("]}");
            }

            json.Append("],\"mods\":[");

            bool firstMod = true;
            foreach (ModStats mod in ProfilerCore.Mods)
            {
                if (mod.Methods.Count == 0)
                    continue;
                if (!firstMod)
                    json.Append(',');
                firstMod = false;

                json.Append("{\"n\":");
                AppendJsonString(json, mod.Name);
                double avgMs = mod.WindowAvgMs(frames);
                AppendNumbers(json, avgMs, mod.WindowMaxMs(frames),
                    mod.WindowCallsPerFrame(frames), mod.TotalSelfTicks * ProfilerCore.MsPerTick,
                    mod.WindowKbPerFrame(frames));
                AppendOffThread(json, avgMs - mod.WindowMainAvgMs(frames));
                bool anyGrowth = false;
                foreach (MethodStats m in mod.Methods)
                {
                    if (m.Growth == null || !m.Growth.Growing)
                        continue;
                    json.Append(anyGrowth ? "," : ",\"grow\":[");
                    anyGrowth = true;
                    json.Append('[');
                    AppendJsonString(json, m.DisplayName);
                    json.Append(',');
                    AppendGrowthValues(json, m.Growth);
                    json.Append(']');
                }
                if (anyGrowth)
                    json.Append(']');
                long exceptions = mod.TotalExceptions();
                if (exceptions > 0L)
                    json.Append(",\"x\":").Append(exceptions.ToString(CultureInfo.InvariantCulture));
                json.Append('}');
            }

            json.Append("]}");
            return json.ToString();
        }

        [HideFromIl2Cpp]
        private static string ModHeap()
        {
            return "[" + ProfilerCore.ModGcCount.ToString(CultureInfo.InvariantCulture)
                + "," + ProfilerCore.ModHeapMb.ToString("F1", CultureInfo.InvariantCulture)
                + "," + ProfilerCore.ModAllocMbS.ToString("F2", CultureInfo.InvariantCulture)
                + "," + ProfilerCore.ModGcPerMinute.ToString("F1", CultureInfo.InvariantCulture)
                + "," + ProfilerCore.ModGcPauseMaxMs.ToString("F1", CultureInfo.InvariantCulture) + "]";
        }

        [HideFromIl2Cpp]
        private static string LimitOrNull()
        {
            if (!ProfilerCore.Limit.Summary(out int verdict, out double share, out FrameLimit.Timing average))
                return "null";
            return "[" + verdict.ToString(CultureInfo.InvariantCulture) + "," + share.ToString("F2", CultureInfo.InvariantCulture)
                + "," + BusyTimes(average) + "," + ProfilerCore.Limit.CapSourceInWindow().ToString(CultureInfo.InvariantCulture) + "]";
        }

        [HideFromIl2Cpp]
        private static string MbOrNull(double mb)
        {
            return double.IsNaN(mb) ? "null" : mb.ToString("F1", CultureInfo.InvariantCulture);
        }

        [HideFromIl2Cpp]
        private static string BusyTimes(FrameLimit.Timing t)
        {
            return "[" + t.MainMs.ToString("F1", CultureInfo.InvariantCulture)
                + "," + t.RenderMs.ToString("F1", CultureInfo.InvariantCulture)
                + "," + t.GpuMs.ToString("F1", CultureInfo.InvariantCulture) + "]";
        }

        [HideFromIl2Cpp]
        private static void AppendNumbers(StringBuilder sb, double avg, double max, double calls, double total, double kb)
        {
            sb.Append(",\"alloc\":").Append(kb.ToString("F2", CultureInfo.InvariantCulture))
              .Append(",\"avg\":").Append(avg.ToString("F4", CultureInfo.InvariantCulture))
              .Append(",\"max\":").Append(max.ToString("F3", CultureInfo.InvariantCulture))
              .Append(",\"calls\":").Append(calls.ToString("F1", CultureInfo.InvariantCulture))
              .Append(",\"total\":").Append(total.ToString("F0", CultureInfo.InvariantCulture));
        }
        [HideFromIl2Cpp]
        private static void AppendOffThread(StringBuilder sb, double offMs)
        {
            if (offMs >= 0.00005)
                sb.Append(",\"off\":").Append(offMs.ToString("F4", CultureInfo.InvariantCulture));
        }

        [HideFromIl2Cpp]
        private static void AppendJsonString(StringBuilder sb, string value)
        {
            JsonBuilder.AppendString(sb, value);
        }

        [HideFromIl2Cpp]
        private static string NumberOrNull(double value)
        {
            return double.IsNaN(value) || double.IsInfinity(value)
                ? "null"
                : value.ToString("F1", CultureInfo.InvariantCulture);
        }
    }
}
