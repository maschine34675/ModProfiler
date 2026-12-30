using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using BepInEx;
using BepInEx.Configuration;
using ModProfiler.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace ModProfiler.UI
{
    internal static class CsvExport
    {
        internal const int SidecarFormat = 3;
        internal const int CsvFormat = 4;
        internal const string TriggerManual = "manual";
        internal const string TriggerAuto = "auto";
        internal const string TriggerHeadlessStart = "headless-start";
        internal const string TriggerHeadlessStop = "headless-stop";
        internal static DateTime? LastExportAt;
        internal static string LastExportMessage;

        private struct RowBaseline
        {
            internal MethodStats Row;
            internal long Ticks;
            internal long Calls;
            internal long Exceptions;
            internal long Bytes;
            internal long SelfTicks;
            internal long OffSelfTicks;
            internal long SelfBytes;
        }
        private struct ModRow
        {
            internal string Name;
            internal int Methods;
            internal int MethodsNew;
            internal long Calls;
            internal double TotalMs;
            internal double MsPerFrame;
            internal double CallsPerFrame;
            internal bool HasDelta;
            internal long CallsDelta;
            internal double MsDelta;
            internal double MsPerFrameDelta;
            internal double CallsPerFrameDelta;
            internal long Exceptions;
            internal long ExceptionsDelta;
            internal long Bytes;
            internal long BytesDelta;
            internal double SelfMs;
            internal double SelfMsPerFrame;
            internal double SelfMsDelta;
            internal double SelfMsPerFrameDelta;
            internal double SelfOffMs;
            internal double SelfOffMsDelta;
            internal long SelfBytes;
            internal long SelfBytesDelta;
        }

        private sealed class Outcome
        {
            internal string Trigger;
            internal string BaseName;
            internal string Path;
            internal bool Ok;
            internal string Error;
            internal string PointerError;
            internal DateTime Time;
            internal int Index;
            internal long Frames;
            internal double Seconds;
            internal long RaidFrames;
            internal long SpikeCount;
            internal long RaidSpikeCount;
            internal long ModAllocBytes;
            internal int ResetCount;
            internal List<RowBaseline> Rows;
            internal FrameTimeHistogram.Mark FrameTimes;
            internal FrameTimeHistogram.Mark RaidFrameTimes;
        }

        private static readonly ConcurrentQueue<Outcome> finished = new ConcurrentQueue<Outcome>();
        private static readonly PointerFile pointer = new PointerFile();
        private static string lastPointerError;

        internal static string ExportsRoot =>
            Path.Combine(BepInEx.Paths.PluginPath, "maschine-ModProfiler", "exports");
        internal static string SessionFolder =>
            ProfilerCore.SessionStart.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        internal static string PointerFileName => PointerFile.NameFor(Environment.MachineName);
        private static readonly HashSet<string> inFlight = new HashSet<string>();
        internal static string Begin(string trigger)
        {
            if (ProfilerCore.Active)
                ProfilerCore.SkipNextFlush = true;

            string sessionFolder = SessionFolder;
            string dir = Path.Combine(ExportsRoot, sessionFolder);
            Directory.CreateDirectory(dir);
            string pointerPath = ProfilerCore.CaptureHeld || trigger == TriggerHeadlessStop
                ? Path.Combine(ExportsRoot, PointerFileName)
                : null;

            DateTime now = DateTime.Now;
            string baseName = UniqueBaseName(dir, "modprofiler-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            string csvPath = Path.Combine(dir, baseName + ".csv");
            string jsonPath = Path.Combine(dir, baseName + ".meta.json");
            int committed = ProfilerCore.ExportCommitted;
            long deltaFrames = ProfilerCore.TotalFrames - ProfilerCore.ExportFrames;
            double deltaSeconds = ProfilerCore.MeasuredSeconds - ProfilerCore.ExportSeconds;
            long deltaRaidFrames = ProfilerCore.RaidFrames - ProfilerCore.ExportRaidFrames;
            long deltaModAllocBytes = ProfilerCore.ModAllocBytes - ProfilerCore.ExportModAllocBytes;
            bool sinceReset = committed == 0 || ProfilerCore.ResetSinceExport;
            bool deltaValid = committed > 0 && !ProfilerCore.ResetSinceExport;
            string previousFile = ProfilerCore.ExportFile;
            int index = ++ProfilerCore.ExportIndex;

            bool timersIntact = Instrumenter.TimersIntact(20);
            if (!timersIntact)
                Plugin.Log.LogWarning("export: some of this mod's timer patches are missing - another mod's " +
                                      "Harmony.UnpatchAll() may have removed them; press Rescan to reinstate them");

            var rows = new List<RowBaseline>(ProfilerCore.StatsByMethod.Count);
            var mods = new List<ModRow>(ProfilerCore.Mods.Count);
            string csv = BuildCsv(committed, deltaFrames, rows, mods, out int idleRows);
            FrameTimeHistogram.Mark frameMark = ProfilerCore.FrameTimes.Begin(index,
                out FrameTimeHistogram.Summary framesTotal, out FrameTimeHistogram.Summary framesDelta);
            FrameTimeHistogram.Mark raidFrameMark = ProfilerCore.RaidFrameTimes.Begin(index,
                out FrameTimeHistogram.Summary raidFramesTotal, out FrameTimeHistogram.Summary raidFramesDelta);
            string json = BuildSidecar(now, index, trigger, sessionFolder, baseName + ".csv", sinceReset, deltaValid,
                deltaFrames, deltaSeconds, deltaRaidFrames, deltaModAllocBytes, previousFile, idleRows, timersIntact,
                mods, framesTotal, framesDelta, raidFramesTotal, raidFramesDelta);

            var outcome = new Outcome
            {
                Trigger = trigger,
                BaseName = baseName,
                Path = csvPath,
                Index = index,
                Frames = ProfilerCore.TotalFrames,
                Seconds = ProfilerCore.MeasuredSeconds,
                RaidFrames = ProfilerCore.RaidFrames,
                SpikeCount = ProfilerCore.SpikeCount,
                RaidSpikeCount = ProfilerCore.RaidSpikeCount,
                ModAllocBytes = ProfilerCore.ModAllocBytes,
                ResetCount = ProfilerCore.ResetCount,
                Rows = rows,
                FrameTimes = frameMark,
                RaidFrameTimes = raidFrameMark,
            };
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    File.WriteAllText(csvPath, csv, new UTF8Encoding(false));
                    File.WriteAllText(jsonPath, json, new UTF8Encoding(false));
                    outcome.Ok = true;
                }
                catch (Exception e)
                {
                    outcome.Error = e.Message;
                }
                if (outcome.Ok && pointerPath != null)
                {
                    try
                    {
                        pointer.Write(pointerPath, json, index);
                    }
                    catch (Exception e)
                    {
                        outcome.PointerError = e.Message;
                    }
                }
                outcome.Time = DateTime.Now;
                finished.Enqueue(outcome);
            });

            return "writing " + baseName + ".csv ...";
        }
        internal static string Poll()
        {
            string message = null;
            while (finished.TryDequeue(out Outcome outcome))
            {
                inFlight.Remove(outcome.BaseName);
                bool auto = outcome.Trigger == TriggerAuto;
                bool stop = outcome.Trigger == TriggerHeadlessStop;
                if (outcome.Ok)
                {
                    Commit(outcome);
                    LastExportAt = outcome.Time;
                    lastAutoError = null;
                    if (auto)
                    {
                        message = "auto-export written: " + Path.GetFileName(outcome.Path);
                        Plugin.Log.LogDebug("CSV written: " + outcome.Path);
                    }
                    else
                    {
                        message = "CSV written: " + outcome.Path;
                        Plugin.Log.LogInfo(!stop ? message
                            : "headless capture stopped: final export " + outcome.Path
                              + (outcome.PointerError != null ? " (pointer file not updated)" : ""));
                    }
                    if (outcome.PointerError != null && (stop || outcome.PointerError != lastPointerError))
                        Plugin.Log.LogWarning("export written, but the pointer file " + PointerFileName
                            + " could not be replaced: " + outcome.PointerError);
                    lastPointerError = outcome.PointerError;
                }
                else
                {
                    message = (auto ? "auto-export failed: " : "CSV export failed: ") + outcome.Error;
                    if (!auto || outcome.Error != lastAutoError)
                        Plugin.Log.LogError(stop
                            ? "headless capture ended without a final export - writing it failed: " + outcome.Error
                            : message);
                    if (auto)
                        lastAutoError = outcome.Error;
                }
            }
            if (message != null)
                LastExportMessage = message;
            return message;
        }

        private static string lastAutoError;
        private static double autoExportedAt;
        internal static void AutoTick()
        {
            float interval = Plugin.AutoExportIntervalSeconds.Value;
            if (interval <= 0f || !ProfilerCore.Active || !ProfilerCore.Instrumented)
                return;
            if (interval < MinAutoExportSeconds)
                interval = MinAutoExportSeconds;
            double now = ProfilerCore.MeasuredSeconds;
            if (now < autoExportedAt)
                autoExportedAt = 0.0;
            if (now - autoExportedAt < interval)
                return;
            autoExportedAt = now;
            try
            {
                Begin(TriggerAuto);
            }
            catch (Exception e)
            {
                LastExportMessage = "auto-export failed: " + e.Message;
                if (e.Message != lastAutoError)
                    Plugin.Log.LogError(LastExportMessage);
                lastAutoError = e.Message;
            }
        }
        internal const float MinAutoExportSeconds = 10f;
        internal static void RestartAutoInterval()
        {
            autoExportedAt = ProfilerCore.MeasuredSeconds;
        }

        private static void Commit(Outcome outcome)
        {
            if (outcome.ResetCount != ProfilerCore.ResetCount || outcome.Index < ProfilerCore.ExportCommitted)
                return;
            ProfilerCore.ExportCommitted = outcome.Index;
            ProfilerCore.ExportFrames = outcome.Frames;
            ProfilerCore.ExportSeconds = outcome.Seconds;
            ProfilerCore.ExportRaidFrames = outcome.RaidFrames;
            ProfilerCore.ExportSpikeCount = outcome.SpikeCount;
            ProfilerCore.ExportRaidSpikeCount = outcome.RaidSpikeCount;
            ProfilerCore.ExportModAllocBytes = outcome.ModAllocBytes;
            ProfilerCore.ExportFile = outcome.BaseName + ".csv";
            ProfilerCore.ResetSinceExport = false;
            foreach (RowBaseline b in outcome.Rows)
            {
                b.Row.ExportTicks = b.Ticks;
                b.Row.ExportCalls = b.Calls;
                b.Row.ExportExceptions = b.Exceptions;
                b.Row.ExportBytes = b.Bytes;
                b.Row.ExportSelfTicks = b.SelfTicks;
                b.Row.ExportOffSelfTicks = b.OffSelfTicks;
                b.Row.ExportSelfBytes = b.SelfBytes;
                b.Row.SeenAtExport = outcome.Index;
            }
            ProfilerCore.FrameTimes.Commit(outcome.Index, outcome.FrameTimes);
            ProfilerCore.RaidFrameTimes.Commit(outcome.Index, outcome.RaidFrameTimes);
        }
        private static string UniqueBaseName(string dir, string baseName)
        {
            string candidate = baseName;
            for (int n = 2; ; n++)
            {
                bool taken = inFlight.Contains(candidate)
                    || File.Exists(Path.Combine(dir, candidate + ".csv"))
                    || File.Exists(Path.Combine(dir, candidate + ".meta.json"));
                if (!taken)
                    break;
                candidate = baseName + "_" + n;
            }
            inFlight.Add(candidate);
            return candidate;
        }

        private static string BuildCsv(int committed, long deltaFrames, List<RowBaseline> rows, List<ModRow> mods,
            out int idleRows)
        {
            idleRows = 0;
            var targetsThatRan = new HashSet<MethodBase>();
            foreach (ModStats mod in ProfilerCore.Mods)
                foreach (MethodStats m in mod.Methods)
                    if (m.Targets != null && m.TotalCalls > 0)
                        foreach (MethodBase target in m.Targets)
                            targetsThatRan.Add(target);

            var sb = new StringBuilder(256 * 1024);
            sb.Append("mod,category,kind,method,target,method_token,frames,calls,total_ms,ms_per_frame,")
              .Append("calls_per_frame,avg_us_per_call,max_ms_in_frame,off_thread_calls,off_thread_ms,")
              .Append("calls_delta,total_ms_delta,ms_per_frame_delta,calls_per_frame_delta,")
              .Append("exceptions,exceptions_delta,alloc_bytes,alloc_bytes_per_frame,alloc_bytes_per_call,alloc_bytes_delta,")
              .Append("self_ms,self_ms_per_frame,self_ms_delta,self_ms_per_frame_delta,alloc_self_bytes,alloc_self_bytes_delta,")
              .Append("flags,csv_format")
              .AppendLine();

            var flags = new List<string>(4);
            foreach (ModStats mod in ProfilerCore.Mods)
            {
                var sum = new ModRow { Name = mod.Name };
                foreach (MethodStats m in mod.Methods)
                {
                    bool counted = m.NestedUnder == null;
                    long frames = m.FramesSeen();
                    double totalMs = m.TotalTicks * ProfilerCore.MsPerTick;
                    double maxMs = m.MaxMainFrameTicks * ProfilerCore.MsPerTick;
                    double offMs = m.OffThreadTicks * ProfilerCore.MsPerTick;
                    double msPerFrame = frames > 0 ? totalMs / frames : 0.0;
                    double callsPerFrame = frames > 0 ? (double)m.TotalCalls / frames : 0.0;
                    double usPerCall = m.TotalCalls > 0 ? totalMs * 1000.0 / m.TotalCalls : 0.0;
                    double selfMs = m.TotalSelfTicks * ProfilerCore.MsPerTick;
                    double selfMsPerFrame = frames > 0 ? selfMs / frames : 0.0;
                    double selfMsDelta = 0.0;
                    double selfMsPerFrameDelta = 0.0;
                    sum.SelfMs += selfMs;
                    sum.SelfMsPerFrame += selfMsPerFrame;
                    sum.SelfOffMs += m.TotalOffSelfTicks * ProfilerCore.MsPerTick;
                    sum.SelfBytes += m.TotalSelfBytes;
                    bool isNew = committed > 0 && m.SeenAtExport != committed;
                    if (counted)
                    {
                        sum.Methods++;
                        if (isNew)
                            sum.MethodsNew++;
                        sum.Calls += m.TotalCalls;
                        sum.TotalMs += totalMs;
                        sum.MsPerFrame += msPerFrame;
                        sum.CallsPerFrame += callsPerFrame;
                        sum.Exceptions += m.TotalExceptions;
                        sum.Bytes += m.TotalBytes;
                    }

                    flags.Clear();
                    if (m.TotalCalls == 0)
                    {
                        bool siblingRan = false;
                        if (m.Targets != null)
                            foreach (MethodBase target in m.Targets)
                                if (targetsThatRan.Contains(target))
                                {
                                    siblingRan = true;
                                    break;
                                }
                        flags.Add(siblingRan ? "maybe-inlined" : "idle");
                        idleRows++;
                    }
                    if (callsPerFrame < 0.01 && maxMs >= 10.0)
                        flags.Add("rare-heavy");
                    if (totalMs > 0.0 && offMs >= 0.5 * totalMs)
                        flags.Add("off-thread");
                    if (m.Targets != null && m.Targets.Count > 1)
                        flags.Add("multi-target");
                    if (m.Growth != null && m.Growth.Growing)
                        flags.Add("growing");
                    if (m.TotalExceptions > 0)
                        flags.Add("exceptions");
                    if (isNew)
                        flags.Add("new");
                    if (m.NestedUnder != null)
                        flags.Add("nested");

                    Quote(sb, mod.Name).Append(',')
                      .Append(m.Category).Append(',')
                      .Append(m.Kind).Append(',');
                    Quote(sb, PlainName(m)).Append(',');
                    Quote(sb, TargetList(m)).Append(',')
                      .Append(m.Method.MetadataToken.ToString(CultureInfo.InvariantCulture)).Append(',')
                      .Append(frames.ToString(CultureInfo.InvariantCulture)).Append(',')
                      .Append(m.TotalCalls.ToString(CultureInfo.InvariantCulture)).Append(',');
                    Num(sb, totalMs, 3).Append(',');
                    Num(sb, msPerFrame, 5).Append(',');
                    Num(sb, callsPerFrame, 4).Append(',');
                    Num(sb, usPerCall, 2).Append(',');
                    Num(sb, maxMs, 3).Append(',')
                      .Append(m.OffThreadCalls.ToString(CultureInfo.InvariantCulture)).Append(',');
                    Num(sb, offMs, 3).Append(',');

                    if (isNew)
                        sb.Append(",,,,");
                    else
                    {
                        long callsDelta = m.TotalCalls - m.ExportCalls;
                        double msDelta = (m.TotalTicks - m.ExportTicks) * ProfilerCore.MsPerTick;
                        long intervalFrames = Math.Min(deltaFrames, frames);
                        double msPerFrameDelta = intervalFrames > 0 ? msDelta / intervalFrames : 0.0;
                        double callsPerFrameDelta = intervalFrames > 0 ? (double)callsDelta / intervalFrames : 0.0;
                        sb.Append(callsDelta.ToString(CultureInfo.InvariantCulture)).Append(',');
                        Num(sb, msDelta, 3).Append(',');
                        Num(sb, msPerFrameDelta, 5).Append(',');
                        Num(sb, callsPerFrameDelta, 4).Append(',');
                        selfMsDelta = (m.TotalSelfTicks - m.ExportSelfTicks) * ProfilerCore.MsPerTick;
                        selfMsPerFrameDelta = intervalFrames > 0 ? selfMsDelta / intervalFrames : 0.0;
                        sum.SelfMsDelta += selfMsDelta;
                        sum.SelfMsPerFrameDelta += selfMsPerFrameDelta;
                        sum.SelfOffMsDelta += (m.TotalOffSelfTicks - m.ExportOffSelfTicks) * ProfilerCore.MsPerTick;
                        sum.SelfBytesDelta += m.TotalSelfBytes - m.ExportSelfBytes;
                        if (counted)
                        {
                            sum.HasDelta = true;
                            sum.CallsDelta += callsDelta;
                            sum.MsDelta += msDelta;
                            sum.MsPerFrameDelta += msPerFrameDelta;
                            sum.CallsPerFrameDelta += callsPerFrameDelta;
                            sum.ExceptionsDelta += m.TotalExceptions - m.ExportExceptions;
                            sum.BytesDelta += m.TotalBytes - m.ExportBytes;
                        }
                    }

                    sb.Append(m.TotalExceptions.ToString(CultureInfo.InvariantCulture)).Append(',');
                    if (!isNew)
                        sb.Append((m.TotalExceptions - m.ExportExceptions).ToString(CultureInfo.InvariantCulture));
                    sb.Append(',');
                    sb.Append(m.TotalBytes.ToString(CultureInfo.InvariantCulture)).Append(',');
                    Num(sb, frames > 0 ? (double)m.TotalBytes / frames : 0.0, 1).Append(',');
                    Num(sb, m.TotalCalls > 0 ? (double)m.TotalBytes / m.TotalCalls : 0.0, 1).Append(',');
                    if (!isNew)
                        sb.Append((m.TotalBytes - m.ExportBytes).ToString(CultureInfo.InvariantCulture));
                    sb.Append(',');
                    Num(sb, selfMs, 3).Append(',');
                    Num(sb, selfMsPerFrame, 5).Append(',');
                    if (!isNew)
                        Num(sb, selfMsDelta, 3);
                    sb.Append(',');
                    if (!isNew)
                        Num(sb, selfMsPerFrameDelta, 5);
                    sb.Append(',');
                    sb.Append(m.TotalSelfBytes.ToString(CultureInfo.InvariantCulture));
                    sb.Append(',');
                    if (!isNew)
                        sb.Append((m.TotalSelfBytes - m.ExportSelfBytes).ToString(CultureInfo.InvariantCulture));
                    sb.Append(',')
                      .Append(string.Join(" ", flags)).Append(',')
                      .Append(CsvFormat).AppendLine();

                    rows.Add(new RowBaseline
                    {
                        Row = m,
                        Ticks = m.TotalTicks,
                        Calls = m.TotalCalls,
                        Exceptions = m.TotalExceptions,
                        Bytes = m.TotalBytes,
                        SelfTicks = m.TotalSelfTicks,
                        OffSelfTicks = m.TotalOffSelfTicks,
                        SelfBytes = m.TotalSelfBytes
                    });
                }
                if (sum.Methods > 0)
                    mods.Add(sum);
            }
            return sb.ToString();
        }
        private static string PlainName(MethodStats m)
        {
            int cut = m.DisplayName.IndexOf(" (", StringComparison.Ordinal);
            if (cut <= 0 || string.CompareOrdinal(m.DisplayName, cut, " (lambda", 0, 8) == 0)
                return m.DisplayName;
            return m.DisplayName.Substring(0, cut);
        }

        private static string TargetList(MethodStats m)
        {
            if (m.Replaces != null)
                return MethodShape.ReplacedName(m.Replaces);
            if (m.Targets == null || m.Targets.Count == 0)
                return "";
            if (m.Targets.Count == 1)
                return Instrumenter.TargetName(m.Targets[0]);
            var names = new string[m.Targets.Count];
            for (int i = 0; i < names.Length; i++)
                names[i] = Instrumenter.TargetName(m.Targets[i]);
            return string.Join(";", names);
        }

        private static void AppendFrameTimes(JsonBuilder json, string name, FrameTimeHistogram.Summary s)
        {
            json.BeginObject(name)
                .Value("frames", s.Frames)
                .ValueOrNull("p50_ms", s.P50Ms, 2)
                .ValueOrNull("p95_ms", s.P95Ms, 2)
                .ValueOrNull("p99_ms", s.P99Ms, 2)
                .ValueOrNull("p999_ms", s.P999Ms, 2)
                .ValueOrNull("max_ms", s.MaxMs, 2);
            for (int i = 0; i < FrameTimeHistogram.OverThresholdsMs.Length; i++)
                json.Value("over_" + FrameTimeHistogram.OverThresholdsMs[i].ToString(CultureInfo.InvariantCulture) + "ms", s.Over[i]);
            json.EndObject();
        }

        private static string BuildSidecar(DateTime now, int index, string trigger, string sessionFolder,
            string csvFile, bool sinceReset, bool deltaValid, long deltaFrames, double deltaSeconds,
            long deltaRaidFrames, long deltaModAllocBytes,
            string previousFile, int idleRows, bool timersIntact, List<ModRow> mods,
            FrameTimeHistogram.Summary framesTotal, FrameTimeHistogram.Summary framesDelta,
            FrameTimeHistogram.Summary raidFramesTotal, FrameTimeHistogram.Summary raidFramesDelta)
        {
            ModStats game = Instrumenter.VanillaMod;
            long gameMainTicks = game?.TotalMainSelfTicks ?? 0L;
            long gameOffTicks = game != null ? game.TotalSelfTicks - game.TotalMainSelfTicks : 0L;
            MemorySource.Refresh();
            ProcessMemory.Reading memory = MemorySource.Process;
            var sb = new StringBuilder(16 * 1024);
            var json = new JsonBuilder(sb);
            json.BeginObject()
                .Value("format", SidecarFormat)
                .Value("profiler", Plugin.PluginName + " " + Plugin.PluginVersion)
                .Value("session_id", ProfilerCore.SessionId.ToString())
                .BeginObject("export")
                    .Value("time", now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture))
                    .Value("index", index)
                    .Value("trigger", trigger)
                    .Value("dir", sessionFolder)
                    .Value("csv_file", csvFile)
                    .Value("label", ExportLabelOrNull())
                .EndObject()
                .BeginObject("game")
                    .Value("unity", Application.unityVersion)
                    .Value("eft", GameVersion())
                    .Value("spt", PluginVersion(Platform.SptCoreGuid))
                    .Value("weboverlay", WebOverlayGate.FoundVersion?.ToString())
                .EndObject()
                .BeginObject("machine")
                    .Value("cpu", SystemInfo.processorType)
                    .Value("gpu", SystemInfo.graphicsDeviceName)
                    .Value("ram_mb", SystemInfo.systemMemorySize)
                    .Value("resolution", Screen.currentResolution.width + "x" + Screen.currentResolution.height)
                    .Value("refresh_hz", Screen.currentResolution.refreshRateRatio.value, 2)
                    .Value("vsync", QualitySettings.vSyncCount)
                    .Value("target_fps", Application.targetFrameRate)
                    .Value("batchmode", Application.isBatchMode)
                    .Value("graphics_null", SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                .EndObject()
                .BeginObject("measurement")
                    .Value("frames", ProfilerCore.TotalFrames)
                    .Value("seconds", ProfilerCore.MeasuredSeconds, 3)
                    .Value("avg_fps", ProfilerCore.MeasuredSeconds > 0.0
                        ? (ProfilerCore.TotalFrames - ProfilerCore.SkippedFrames) / ProfilerCore.MeasuredSeconds : 0.0, 1)
                    .ValueOrNull("raid_frames", RaidValue(ProfilerCore.RaidFrames), 0);
            if (!RaidProbe.Available)
            {
                json.Value("raids", (string)null);
            }
            else
            {
                json.BeginArray("raids");
                foreach (RaidLog.Entry raid in ProfilerCore.Raids.Entries)
                    json.BeginObject()
                        .Value("map", raid.Map)
                        .Value("first_frame", raid.FirstFrame)
                        .Value("frames", raid.Frames)
                    .EndObject();
                json.EndArray();
            }
            json
                    .Value("spike_count", ProfilerCore.SpikeCount)
                    .ValueOrNull("raid_spike_count", RaidValue(ProfilerCore.RaidSpikeCount), 0)
                    .Value("active", ProfilerCore.Active)
                    .Value("headless", ProfilerCore.CaptureHeld)
                    .Value("reset_count", ProfilerCore.ResetCount)
                    .Value("rescan_count", ProfilerCore.RescanCount)
                    .Value("instrumented_methods", ProfilerCore.StatsByMethod.Count)
                    .Value("patched_since_scan", Instrumenter.PatchedSinceScan(now: true));
                if (RaidProbe.Available)
                    json.Value("scanned_in_raid", Instrumenter.ScannedInRaid);
                else
                    json.Value("scanned_in_raid", (string)null);
                json
                    .Value("rows_idle", idleRows)
                    .Value("patch_failures", ProfilerCore.PatchFailures)
                    .Value("not_measurable", ProfilerCore.NotMeasurableCount)
                    .Value("gc_collections_since_reset", ProfilerCore.GcCount() - ProfilerCore.GcCollectionsAtReset)
                    .Value("timers_intact", timersIntact)
                    .Value("frame_start_drain", FrameClock.Aligned)
                    .Value("stage_marks", StageClock.State)
                    .Value("self_ms_main_thread", ProfilerCore.TotalMainSelfTicks * ProfilerCore.MsPerTick, 3)
                    .Value("self_ms_off_thread", ProfilerCore.TotalOffSelfTicks * ProfilerCore.MsPerTick, 3)
                    .Value("mods_self_ms_main_thread", (ProfilerCore.TotalMainSelfTicks - gameMainTicks) * ProfilerCore.MsPerTick, 3)
                    .Value("mods_self_ms_off_thread", (ProfilerCore.TotalOffSelfTicks - gameOffTicks) * ProfilerCore.MsPerTick, 3)
                    .ValueOrNull("overhead_floor_us_per_call", Calibration.FloorUs, 3)
                    .ValueOrNull("overhead_detour_us_per_call", Calibration.DetourUs, 3)
                    .Value("gc_mode_enabled", ProfilerCore.GcModeEnabled)
                    .ValueOrNull("heap_mb", ProfilerCore.HeapMb, 1)
                    .ValueOrNull("heap_peak_mb_since_reset", ProfilerCore.HeapPeakMb, 1)
                    .ValueOrNull("alloc_mb_s", GcHeapSource.Available ? ProfilerCore.AllocMbS : double.NaN, 2)
                    .Value("alloc_source", GcHeapSource.SourceName)
                    .ValueOrNull("mods_heap_mb", ProfilerCore.ModHeapMb, 1)
                    .ValueOrNull("mods_alloc_mb_s", ProfilerCore.ModAllocMbS, 2)
                    .ValueOrNull("mods_alloc_bytes_since_reset", ProfilerCore.ModAllocBytes, 0)
                    .ValueOrNull("mods_gc_collections_since_reset", ProfilerCore.ModGcMeasured, 0)
                    .ValueOrNull("mods_gc_gen1_since_reset", ProfilerCore.ModGcGen1Measured, 0)
                    .ValueOrNull("mods_gc_gen2_since_reset", ProfilerCore.ModGcGen2Measured, 0)
                    .Value("mods_gc_mode", RuntimeCosts.ModGcMode())
                    .ValueOrNull("mods_gc_pause_ms_since_reset", ProfilerCore.ModGcPauseMs, 1)
                    .ValueOrNull("mods_gc_pause_max_ms_in_frame", ProfilerCore.ModGcPauseMaxMs, 1)
                    .ValueOrNull("jit_ms_since_reset", ProfilerCore.JitMs, 1)
                    .ValueOrNull("jit_max_ms_in_frame", ProfilerCore.JitMaxMs, 1)
                    .ValueOrNull("process_private_mb", memory.PrivateMb, 1)
                    .ValueOrNull("process_private_peak_mb", memory.PrivatePeakMb, 1)
                    .ValueOrNull("process_working_set_mb", memory.WorkingSetMb, 1)
                    .ValueOrNull("system_ram_available_mb", memory.RamAvailableMb, 1)
                    .ValueOrNull("system_commit_available_mb", memory.CommitAvailableMb, 1)
                    .ValueOrNull("system_ram_available_min_mb", MemorySource.RamAvailableMinMb, 1)
                    .ValueOrNull("system_commit_available_min_mb", MemorySource.CommitAvailableMinMb, 1)
                    .ValueOrNull("mono_heap_mb", MemorySource.MonoHeapMb, 1)
                    .ValueOrNull("unity_reserved_mb", MemorySource.UnityReservedMb, 1)
                .EndObject()
                .BeginObject("delta")
                    .Value("since", sinceReset ? "reset" : "export")
                    .Value("frames", deltaFrames)
                    .Value("seconds", deltaSeconds, 3)
                    .ValueOrNull("raid_frames", RaidValue(deltaRaidFrames), 0)
                    .Value("spike_count", ProfilerCore.SpikeCount - ProfilerCore.ExportSpikeCount)
                    .ValueOrNull("raid_spike_count", RaidValue(ProfilerCore.RaidSpikeCount - ProfilerCore.ExportRaidSpikeCount), 0)
                    .ValueOrNull("mods_alloc_bytes", deltaModAllocBytes, 0)
                    .Value("previous_file", sinceReset ? null : previousFile)
                    .Value("valid", deltaValid)
                .EndObject();
            AppendFrameLimit(json);
            json.BeginObject("frame_times");
            AppendFrameTimes(json, "total", framesTotal);
            AppendFrameTimes(json, "delta", framesDelta);
            if (RaidProbe.Available)
            {
                AppendFrameTimes(json, "raid_total", raidFramesTotal);
                AppendFrameTimes(json, "raid_delta", raidFramesDelta);
            }
            else
            {
                json.Value("raid_total", (string)null).Value("raid_delta", (string)null);
            }
            json.EndObject()
                .BeginArray("mods");
            foreach (ModRow mod in mods)
            {
                json.BeginObject()
                    .Value("name", mod.Name)
                    .Value("methods", mod.Methods)
                    .Value("methods_new", mod.MethodsNew)
                    .Value("calls", mod.Calls)
                    .Value("total_ms", mod.TotalMs, 3)
                    .Value("ms_per_frame", mod.MsPerFrame, 5)
                    .Value("calls_per_frame", mod.CallsPerFrame, 4)
                    .ValueOrNull("calls_delta", mod.HasDelta ? mod.CallsDelta : double.NaN, 0)
                    .ValueOrNull("total_ms_delta", mod.HasDelta ? mod.MsDelta : double.NaN, 3)
                    .ValueOrNull("ms_per_frame_delta", mod.HasDelta ? mod.MsPerFrameDelta : double.NaN, 5)
                    .ValueOrNull("calls_per_frame_delta", mod.HasDelta ? mod.CallsPerFrameDelta : double.NaN, 4)
                    .Value("exceptions", mod.Exceptions)
                    .ValueOrNull("exceptions_delta", mod.HasDelta ? mod.ExceptionsDelta : double.NaN, 0)
                    .ValueOrNull("alloc_bytes", mod.Bytes, 0)
                    .ValueOrNull("alloc_bytes_delta", mod.HasDelta ? mod.BytesDelta : double.NaN, 0)
                    .Value("self_ms", mod.SelfMs, 3)
                    .Value("self_ms_per_frame", mod.SelfMsPerFrame, 5)
                    .ValueOrNull("self_ms_delta", mod.HasDelta ? mod.SelfMsDelta : double.NaN, 3)
                    .ValueOrNull("self_ms_per_frame_delta", mod.HasDelta ? mod.SelfMsPerFrameDelta : double.NaN, 5)
                    .Value("self_ms_off_thread", mod.SelfOffMs, 3)
                    .ValueOrNull("self_ms_off_thread_delta", mod.HasDelta ? mod.SelfOffMsDelta : double.NaN, 3)
                    .ValueOrNull("alloc_self_bytes", mod.SelfBytes, 0)
                    .ValueOrNull("alloc_self_bytes_delta", mod.HasDelta ? mod.SelfBytesDelta : double.NaN, 0)
                .EndObject();
            }
            json.EndArray()
                .BeginArray("spikes");
            foreach (ProfilerCore.SpikeEntry spike in ProfilerCore.Spikes)
            {
                json.BeginObject()
                    .Value("time", spike.Time)
                    .Value("time_iso", spike.When.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture))
                    .Value("frame", spike.Frame)
                    .Value("seconds", spike.Seconds, 3)
                    .Value("frame_ms", spike.FrameMs, 1);
                if (spike.InRaid.HasValue)
                    json.Value("in_raid", spike.InRaid.Value);
                else
                    json.Value("in_raid", (string)null);
                json
                    .Value("gc", spike.Gc)
                    .ValueOrNull("mods_gc_ms", spike.ModGcMs, 2)
                    .ValueOrNull("mods_gc_gen", spike.ModGcGen >= 0 ? spike.ModGcGen : double.NaN, 0);
                if (spike.ModGcGen == 2)
                    json.Value("mods_gc_background", spike.ModGcBackground);
                else
                    json.Value("mods_gc_background", (string)null);
                json
                    .ValueOrNull("jit_ms", spike.JitMs, 2)
                    .ValueOrNull("game_gc_ms", spike.GameGcMs, 2)
                    .ValueOrNull("main_thread_ms", spike.Timing?.MainMs ?? double.NaN, 2)
                    .ValueOrNull("render_thread_ms", spike.Timing?.RenderMs ?? double.NaN, 2)
                    .ValueOrNull("gpu_ms", spike.Timing?.GpuMs > 0.0 ? spike.Timing.Value.GpuMs : double.NaN, 2);
                if (spike.Stages == null)
                {
                    json.Value("stages", (string)null);
                }
                else
                {
                    json.BeginObject("stages");
                    for (int s = 0; s < StageTimes.JsonNames.Length; s++)
                        json.Value(StageTimes.JsonNames[s], spike.Stages[s], 2);
                    json.EndObject();
                }
                json.BeginArray("top");
                foreach (ProfilerCore.SpikeContributor top in spike.Top)
                    json.BeginObject()
                        .Value("mod", top.Mod)
                        .Value("ms", top.AllThreadsMs, 2)
                        .Value("ms_main_thread", top.Ms, 2)
                        .Value("method", top.Method)
                        .Value("method_ms", top.MethodAllThreadsMs, 2)
                        .Value("method_ms_main_thread", top.MethodMs, 2)
                    .EndObject();
                json.EndArray().EndObject();
            }
            json.EndArray()
                .BeginArray("growing");
            foreach (ModStats mod in ProfilerCore.Mods)
                foreach (MethodStats m in mod.Methods)
                {
                    if (m.Growth == null || !m.Growth.Growing)
                        continue;
                    json.BeginObject()
                        .Value("mod", mod.Name)
                        .Value("method", m.DisplayName)
                        .Value("from_per_frame", m.Growth.From, 2)
                        .Value("to_per_frame", m.Growth.To, 2)
                        .Value("measured_minutes", Math.Max(0.0, (ProfilerCore.MeasuredSeconds - m.Growth.SinceSeconds) / 60.0), 1)
                    .EndObject();
                }
            json.EndArray()
                .BeginArray("patch_failures");
            foreach (ProfilerCore.PatchFailure failure in ProfilerCore.PatchFailureDetails)
                json.BeginObject()
                    .Value("mod", failure.Mod)
                    .Value("method", failure.Method)
                    .Value("reason", failure.Reason)
                .EndObject();
            json.EndArray()
                .BeginArray("not_measurable");
            foreach (ProfilerCore.PatchFailure skipped in ProfilerCore.NotMeasurable)
                json.BeginObject()
                    .Value("mod", skipped.Mod)
                    .Value("method", skipped.Method)
                    .Value("reason", skipped.Reason)
                .EndObject();
            json.EndArray();
            PatchAudit.WriteJson(json, Instrumenter.Audit);
            AppendPlugins(json);
            AppendChangedSettings(json);
            json.EndObject();
            sb.AppendLine();
            return sb.ToString();
        }
        private static void AppendFrameLimit(JsonBuilder json)
        {
            FrameLimit limit = ProfilerCore.Limit;
            if (limit.TotalFrames == 0L)
            {
                json.Value("frame_limit", (string)null);
                return;
            }
            json.BeginObject("frame_limit")
                .Value("frames", limit.TotalFrames)
                .BeginObject("limited_by");
            for (int i = 0; i < FrameLimit.Count; i++)
                json.Value(FrameLimit.JsonNames[i], limit.Totals[i]);
            json.EndObject()
                .Value("frame_cap_vsync", limit.CapTotals[FrameLimit.CapVsync])
                .Value("frame_cap_fps_limit", limit.CapTotals[FrameLimit.CapFpsLimit])
                .Value("main_thread_ms", limit.Sum.MainMs / limit.TotalFrames, 3)
                .Value("render_thread_ms", limit.Sum.RenderMs / limit.TotalFrames, 3)
                .ValueOrNull("gpu_ms", limit.GpuFrames > 0L ? limit.Sum.GpuMs / limit.GpuFrames : double.NaN, 3)
                .EndObject();
        }

        private static double RaidValue(double value) => RaidProbe.Available ? value : double.NaN;

        private static string ExportLabelOrNull()
        {
            string label = Plugin.ExportLabel?.Value;
            return string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        }
        private static void AppendPlugins(JsonBuilder json)
        {
            var infos = new List<PluginInfo>();
            foreach (PluginInfo info in Platform.Plugins)
                if (info != null && info.Instance != null && info.Metadata != null)
                    infos.Add(info);
            infos.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Metadata.GUID, b.Metadata.GUID));
            json.BeginArray("plugins");
            foreach (PluginInfo info in infos)
                json.BeginObject()
                    .Value("guid", info.Metadata.GUID)
                    .Value("name", info.Metadata.Name)
                    .Value("version", info.Metadata.Version?.ToString())
                .EndObject();
            json.EndArray();
        }
        private static void AppendChangedSettings(JsonBuilder json)
        {
            json.BeginArray("settings_changed");
            ConfigFile settings = Plugin.Settings;
            if (settings != null)
                foreach (KeyValuePair<ConfigDefinition, ConfigEntryBase> pair in settings)
                {
                    ConfigEntryBase entry = pair.Value;
                    string value;
                    string defaultValue;
                    try
                    {
                        value = entry.GetSerializedValue();
                        defaultValue = TomlTypeConverter.ConvertToString(entry.DefaultValue, entry.SettingType);
                    }
                    catch
                    {
                        continue;
                    }
                    if (string.Equals(value, defaultValue, StringComparison.Ordinal))
                        continue;
                    json.BeginObject()
                        .Value("section", pair.Key.Section)
                        .Value("key", pair.Key.Key)
                        .Value("value", value)
                    .EndObject();
                }
            json.EndArray();
        }

        private static string gameVersion;
        private static string GameVersion()
        {
            if (gameVersion != null)
                return gameVersion;
            try
            {
                gameVersion = FileVersionInfo.GetVersionInfo(BepInEx.Paths.ExecutablePath).FileVersion;
            }
            catch
            {
                gameVersion = null;
            }
            if (string.IsNullOrEmpty(gameVersion))
                gameVersion = Application.version;
            return gameVersion;
        }

        private static string PluginVersion(string guid)
        {
            return Platform.TryGetPlugin(guid, out PluginInfo info) && info.Metadata != null
                ? info.Metadata.Version.ToString()
                : null;
        }

        private static StringBuilder Quote(StringBuilder sb, string value)
        {
            return sb.Append('"').Append(value.Replace("\"", "\"\"")).Append('"');
        }

        private static StringBuilder Num(StringBuilder sb, double value, int decimals)
        {
            JsonBuilder.AppendNumber(sb, value, decimals);
            return sb;
        }
    }
}
