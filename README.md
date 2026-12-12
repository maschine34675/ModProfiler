# maschine-ModProfiler

In-game profiler for SPT modeled after **Dubs Performance Analyzer** (RimWorld):
shows live how much CPU time each installed client mod costs per frame — to find the
culprit behind performance drops without having to disable mods one by one.

![The profiler window over a running game](assets/preview.png)

## Main features

- **One row per mod**: its CPU time per frame (average and peak), calls per frame,
  share of the frame and total; expand a mod for its most expensive methods.
- A curated **`EFT (vanilla)`** row times seven of the game's own per-frame methods
  next to your mods.
- **Calls that end in an exception** are counted and timed, and a mod whose code
  keeps throwing is flagged.
- A **GC & heap** line: whether the garbage collector is on, heap size and peak,
  allocation rate, the game's memory and the RAM still available.
- A **spike log** in the web window: every frame slower than a threshold, with the
  part of the frame and the measured mods that took the time.
- **CSV export** with a sidecar file (per-mod totals, how often the game stuttered,
  spikes, patch failures, loaded plugins, machine context), on demand or on a timer,
  and a **headless capture** that measures without a window for scripted test runs.

## Usage

- **F11** (configurable): open/close the profiler. The first activation instruments
  all mod code and can freeze the game for a few seconds — that is normal.
- If the [Anvil-WebOverlay](https://github.com/maschine34675/WebOverlay) library is
  installed (1.8.8 or newer), the profiler opens as **its own window on top of the
  game** (HTML UI):
  draggable with remembered position/size, sorting via column headers, filter field,
  per-mod trend sparklines and a frame history in the header. **Esc** or the toggle key
  closes it. A mouse mode is unnecessary here: while the window has focus it captures
  mouse and keyboard itself; one click into the game returns both.
- Without the library — or with `UI/PreferWebOverlay = false` — the built-in
  **IMGUI overlay** appears. There, the mouse cursor is left untouched on opening and you
  can keep playing normally. The **"Mouse"** button in its toolbar activates mouse mode:
  cursor free, all game controls blocked (shooting, movement, mouse look), so you can
  safely click inside the window; the same button switches back. If that block could not
  be installed — a game update changed what it hooks — the mod says so in the log at
  startup; the cursor is still freed, but the game keeps reacting.
  In menus (cursor already free), hovering over the window is enough: clicks then no
  longer reach the game UI underneath.
- Table: one row per mod with **avg ms/frame**, **max ms**, **calls/frame**, **% frame**
  and **Σ ms** (accumulated since activation). Clicking a column header sorts.
  The web window additionally shows **µs/call** (average cost of a single call):
  the profiler measures its own overhead on this machine at every scan (see
  [Known limitations](#known-limitations) below), and values within twice
  that calibrated floor — 2 µs until a scan has calibrated — are mostly measurement
  cost; such rows are grayed out, and their ranking is not reliable either. In the
  web window, all column headers, metrics and buttons also explain themselves via
  tooltips.
- Clicking a mod name expands the mod's most expensive methods
  (`[H]` Harmony patch, `[U]` Unity frame method, `[C]` coroutine/async).
- A **▲** marker flags a mod and its method (both UIs) whose calls per frame
  keep climbing without falling back — for Update/LateUpdate that is the live instance
  count, for FixedUpdate the count per physics step. Sampled every 20 measured
  seconds; confirmed once the lowest values have kept rising, never falling, for
  about 4 minutes and at least doubled, or for about 10 minutes with a smaller
  rise. Once confirmed, the marker is held for about 3 minutes after the last
  reconfirmation and fades on its own if the climb does not continue that long;
  it also clears at once if a sample drops back below where it was confirmed.
  It survives closing and reopening the window; only **Reset** clears it. The web
  window shows the exact numbers in a tooltip, the IMGUI overlay prints them on a line
  under the method: `growing: a → b per frame over n measured min`.
- A **⚠** marker (`!` in the IMGUI overlay) flags a mod and its method whose measured
  calls ended in an exception since the last Reset. The web window gives the count in
  a tooltip, the IMGUI overlay on a line under the method. Such a method is listed
  under its mod even when it is too cheap for the top entries. Its time includes
  the throw. An exception that nothing up the call chain catches is in `LogOutput.log`
  with its stack trace; one that the calling code catches may not be logged anywhere. One
  exception passing through several measured methods counts at each of them, one
  caught inside a method counts nowhere, and an `async` method never shows one (the
  compiler stores the exception in its task instead of letting it leave).
- A second header line in both windows shows the **GC mode, heap size, allocation
  rate, the game's memory and the RAM still available** — see [GC & heap](#gc--heap) below — and amber ticks on the web window's
  frame graph mark intervals in which a collection ran. The web window's **spike log**
  records frames slower than `UI/SpikeThresholdMs` (default 30 ms, and at least 1.5×
  the current average), one short line each: the time, the frame time, the part of
  Unity's frame that took most of it (a player-loop phase such as `Update` or
  `PostLateUpdate`, or `other` — waiting for the next frame and everything outside the
  six phases), a green **GC** mark if the garbage collector ran, and the measured mods
  that took at least 5 ms or a tenth of that frame, the first with its most expensive
  method.
  "No mod stood out" points at the engine, at unmeasured code or at the collector.
  Hovering a line shows every phase and the frame's top three measured mods, each
  with its most expensive method; the export carries the same phases and top mods.
- **Pause/Resume**: stop measuring, window stays open. **Rescan**: picks up patches
  created later (e.g. at raid start — press it once during the raid!).
  **Reset**: zero the counters. **CSV**: writes the current totals into
  `BepInEx/plugins/maschine-ModProfiler/exports/<session>/` — one folder per game
  session — as `modprofiler-<time>.csv` plus a `.meta.json` sidecar of the same
  name; see [CSV export](#csv-export) below. The button answers "writing
  `<file>`..." right away, then the status line shows "CSV written: `<path>`" once
  the background write has finished, so a slow disk does not hold up the game.
- **Auto-export**: set `CSV/AutoExportIntervalSeconds` (default 0 = off; values below
  10 count as 10) to also write a CSV/sidecar pair on its own, into the same
  per-session export folder as the button above, every that many seconds of
  *measured* time — a closed or paused window does not add up, unless a
  [headless capture](#headless-capture) is measuring. The status line then
  shows "auto-export written: `<file>`"; a successful auto-export is logged at debug
  level only, a failing one once per distinct error, and retried after a full
  interval.

## GC & heap

Both UIs show these live numbers on a header line of their own, and every CSV
sidecar records them:

- **GC mode** (`on`/`off`): Unity's garbage collector, read directly from
  `UnityEngine.Scripting.GarbageCollector.GCMode` every frame — never cached, so a mod
  that flips it mid-raid (ArenaMode is a known case) shows up on the very next sample.
  While it is on, the collection rate (collections per second over the last 150
  frames) stands next to it; the sidecar carries the count since the last Reset
  (`gc_collections_since_reset`) instead.
  EFT itself switches the collector off for the whole raid on machines with 25 GB of
  RAM or more (`InGameMemoryManagement.GCEnabled`). **With the collector off, the heap
  number only ever grows** — that is expected, not a leak; watch the allocation-rate
  figure for anomalies instead. A GC mode change is also logged once, at most every
  5 seconds.
- **Heap size** (`GC.GetTotalMemory(false)`) and its **peak since the last Reset**.
  Never forces a collection to read it — that would falsify the very "is it running"
  picture this panel exists to show.
- **Allocation rate**, MB/s, averaged over the last 150 frames like every other
  windowed number here. Roughly 7 MB/s is normal in an Arena deathmatch. The source is
  chosen once at startup: `GC.GetAllocatedBytesForCurrentThread()` where the runtime
  supports it - EFT's Boehm collector reports 0 for that counter, so on EFT the rate
  comes from per-frame deltas of the heap size instead, shown with a "(heap delta)"
  suffix: exact while the collector is off (the heap only grows then), a lower bound
  while it is on (a frame in which a collection ran contributes 0). The sidecar names
  the source in `alloc_source`. Only if even the heap size cannot be read do both UIs
  show `n/a` and the sidecar write `alloc_mb_s` as JSON `null`, never a silently wrong `0`.
- **Process memory and available RAM**, read once a second while measuring: the
  memory the whole game has committed as Windows counts it — textures, meshes, audio
  and native code as well as the managed heap, which is only a small part of it —
  and the RAM the machine can still hand out. Near 0 GB available RAM the game starts
  paging and stutters. Each export also records how much more memory Windows will let
  the game commit (`system_commit_available_mb`): near 0, the game's allocations can
  fail even with RAM to spare, unless Windows grows the page file first. A number
  Windows does not give shows as `n/a` in the web window and is left out of the
  IMGUI header.

In Task Manager, the process number is the **Commit size** column on the Details
tab, not the default Memory column, and the available RAM is **Available** under
Performance > Memory. The windows count 1 MB as 1,000,000 bytes and 1 GB as
1000 MB; Task Manager counts in steps of 1024 and so shows slightly smaller numbers.

## What is measured

1. **Harmony patches**: every prefix/postfix/finalizer method a mod has patched onto the
   game is itself wrapped with a stopwatch via Harmony and attributed to the assembly
   (= mod). The stopwatch stops in a finalizer, so a call that throws is counted and
   timed as well; the exception then continues exactly as before, stack trace
   included.
2. **MonoBehaviours**: `Update`/`FixedUpdate`/`LateUpdate`/`OnGUI` of all components
   defined in mod assemblies.
3. **Coroutines & async**: `MoveNext` of the compiler-generated state machines from
   mod assemblies.
4. **A curated set of the game's own per-frame methods**, labeled `EFT (vanilla)` —
   not a mod: `EFT.GameWorld.DoWorldTick`, `EFT.GameWorld.DoOtherWorldTick`,
   `AICoreController.Update` (bot goal/layer selection), `EFT.BotOwner.UpdateManual`
   (bot mechanics), `EFT.UI.InteractionButtonsContainer.Update` (the loot/door
   prompt) are five independent per-frame loops, so their sum is honest.
   `EFT.Player.ComplexUpdate` and `EFT.Ballistics.BallisticsCalculator.ManualUpdate`
   are measured too, but each is fully covered by those rows (`DoWorldTick`'s
   `PlayerTick` or the sibling `DoOtherWorldTick` for `ComplexUpdate`;
   `DoWorldTick`'s `BallisticsTick` for `ManualUpdate` — SPT has no per-player
   ballistics path, the hands controllers it runs inherit an empty
   `BallisticUpdate`), so both are
   nested rows (flagged `nested` in the CSV, prefixed `↳` in both UIs, tooltip
   names the covering row or rows by the exact name the row above is shown under)
   — they do not add to any row's total, and must not be added to one by hand
   either. Any mod Harmony patch attached directly to one of these seven methods
   is included in its number: this is not isolated engine code, the timer wraps
   outside every other patch on the same method the same way it does for mod
   code. A curated method that has recorded no calls once a raid has been measured
   for a minute is named once in the log — usually harmless (the loot/door prompt
   stays idle in an Arena match), otherwise a sign the game inlined it before the
   timer could attach. Turned off with `Profiling/VanillaEngineMethods`.

## CSV export

Each export writes two files into
`BepInEx/plugins/maschine-ModProfiler/exports/<session>/`, where `<session>` is
the game's start time (`yyyyMMdd-HHmmss`) — every export of one game session
lands in the same folder. A second export landing in the same second gets a
`_2` suffix instead of overwriting the first, which keeps sorting by file name in
export order:

- `modprofiler-<yyyyMMdd-HHmmss>.csv` — one row per instrumented method.
- `modprofiler-<yyyyMMdd-HHmmss>.meta.json` — the sidecar described below.

### Columns

| Column | Meaning |
|---|---|
| `mod`, `category` | as in the table above; `category` is `Harmony` (a prefix/postfix/finalizer another mod applied), `Unity` (`Update`/`FixedUpdate`/`LateUpdate`/`OnGUI` of a MonoBehaviour), `Coroutine` (`MoveNext` of a coroutine or async state machine), or `EFT` (one of the seven curated `EFT (vanilla)` engine methods — see [What is measured](#what-is-measured)). |
| `kind` | `prefix` / `postfix` / `finalizer` / `Update` / `FixedUpdate` / `LateUpdate` / `OnGUI` / `MoveNext`; for `category=EFT` rows: `WorldTick` / `BotAI-Goals` / `BotAI-Mechanics` / `UI` / `PlayerUpdate` / `Ballistics` (one per curated method, see [What is measured](#what-is-measured)). |
| `method` | `Class.Method`, the same form as the table, but without the `(prefix -> target)` or `(coroutine/async)` suffix. |
| `target` | the patched original method(s) of a Harmony patch; `;`-separated when one patch method is attached to several originals. |
| `method_token` | the method's metadata token. Unique only together with `mod` — tokens are assigned per assembly, so different mods reuse the same token. |
| `frames` | frames this row has seen. A row added by a later Rescan has seen fewer frames than one instrumented from the start. |
| `calls`, `total_ms` | cumulative since the last Reset, as in the table. |
| `ms_per_frame`, `calls_per_frame` | `total_ms`/`calls` divided by this row's own `frames` — not a session-wide total. |
| `avg_us_per_call` | the average cost of one call, in microseconds. |
| `max_ms_in_frame` | the most expensive single frame for this row since Reset, main thread only. |
| `off_thread_calls`, `off_thread_ms` | the share of calls and time measured on a thread other than the main thread. |
| `calls_delta`, `total_ms_delta`, `ms_per_frame_delta`, `calls_per_frame_delta` | since the previous export (see Delta semantics below); empty for rows flagged `new`. |
| `exceptions`, `exceptions_delta` | calls that ended in an exception, since Reset and since the previous export; the delta is empty for rows flagged `new`. |
| `flags` | space-separated, see below. |
| `csv_format` | `3`, so a script can recognize the file shape even without the sidecar. It changes whenever the columns do; files with `2` have no `exceptions` columns. |

### Flags

| Flag | Condition |
|---|---|
| `idle` | 0 calls, and not `maybe-inlined`. |
| `maybe-inlined` | 0 calls, although another patch on the same original method does have calls — the detour likely never fires because a caller was compiled (and inlined the target) before the patch was applied, or the patch failed. |
| `rare-heavy` | `calls_per_frame` below 0.01 and `max_ms_in_frame` at or above 10 ms: few calls, at least one of them a stall. The profiler cannot tell a blocking wait on the main thread from real computation — both stall the frame the same way. |
| `off-thread` | `off_thread_ms` is at least half of `total_ms`. |
| `multi-target` | `target` lists more than one method; `calls` and `total_ms` are summed over all of them. |
| `growing` | the growth marker (see [Usage](#usage) above) is currently active for this row: its calls per frame have kept climbing without falling back. Only `Update`/`LateUpdate`/`FixedUpdate` rows can carry it. The sidecar's `growing` list (below) gives the exact from/to per-frame values and how long it has been climbing. |
| `exceptions` | at least one call ended in an exception since Reset (see the `exceptions` column). |
| `new` | added since the previous export; the delta columns are empty. |
| `nested` | this row's time is already counted inside one of two parent rows (currently only the two `EFT (vanilla)` child rows, `EFT.Player.ComplexUpdate` and `EFT.Ballistics.BallisticsCalculator.ManualUpdate` — see [What is measured](#what-is-measured)). A script that sums `total_ms` across all rows must exclude rows flagged `nested`, or the same time is counted twice. |

Rows with 0 calls are kept in the file on purpose: a constant row count
across exports proves two exports are comparable, and the rows document what
was instrumented even when it never ran.

### Sidecar (`.meta.json`)

Alongside the CSV, per export: `format` (2), `profiler` version, `session_id`,
`export` (time, index, `trigger` — `manual` for the CSV button, `auto` for the
auto-export timer, `headless-start` / `headless-stop` for the two exports that
open and close a [headless capture](#headless-capture) — `dir`, the session
folder, the csv file, and `label`, the text of `CSV/ExportLabel` or `null`),
`game` (Unity, EFT, SPT, WebOverlay versions),
`machine` (CPU, GPU, RAM, resolution, refresh rate, VSync, target FPS,
`batchmode` — the game was started with `-batchmode` — and `graphics_null` — it
renders on no graphics device, as with `-nographics`; a Fika headless host usually
has both, and its frames are then a server tick rather than a rendered frame),
`measurement` (frames, seconds, average FPS, active, `headless` — whether a
headless capture was running — reset/rescan counts,
instrumented method count, idle row count, patch-failure count, GC collections
since Reset, `timers_intact` — false when another mod's global Harmony
`UnpatchAll()` has removed the profiler's own timing patches; the next Rescan
reinstates them — `frame_start_drain`, see [Known limitations](#known-limitations), `stage_marks` (`running`;
`missing` while the profiler puts its phase marks back into the player loop;
`no_frame_start` while the marks run but `frame_start_drain` is false, since the
frame-start hook also starts the first phase; or `gave_up`; see
[Known limitations](#known-limitations)),
`overhead_floor_us_per_call` / `overhead_detour_us_per_call`, the same
calibration numbers as the log line at each scan, `null` if calibration
failed, and `gc_mode_enabled` / `heap_mb` / `heap_peak_mb_since_reset` /
`alloc_mb_s` / `alloc_source` — the [GC & heap](#gc--heap) panel's numbers at export
time, `alloc_source` being `per-thread-counter` or `heap-delta` (a lower bound while
`gc_mode_enabled` is true), `alloc_mb_s` being `null` instead of `0` only if neither
source can be read — and the memory read for the export: `process_private_mb`
(memory the game has committed), `process_private_peak_mb` (its highest value since
the game started; a Reset does not touch it), `process_working_set_mb` (the part in
RAM right now), `system_ram_available_mb`, `system_commit_available_mb` (how much
more Windows will let the game commit; allocations can fail near 0), `mono_heap_mb` (the managed heap
including its free blocks, `heap_mb` being the part in use) and `unity_reserved_mb`
(what Unity's own allocator has reserved), all in MB of 1,000,000 bytes and `null`
where the source gives nothing),
`delta` (since export or Reset, frames, seconds, previous file,
validity), `frame_times` (how the frame times are spread: `total` since the last
Reset and `delta` over the delta's frames, each with `frames`, `p50_ms`, `p95_ms`,
`p99_ms`, `max_ms` and `over_33ms` / `over_50ms` / `over_100ms` — the number of
frames that took more than 33, 50 or 100 ms; see below), `mods` (one entry per mod, see below), `spikes` (the last 200 entries of the spike log, each with its `gc`
flag and its top contributors — every contributor also carries its own most
expensive `method` and `method_ms` in that frame; the web window shows the
latest 20; `time` is the clock time as the window shows it, `time_iso` the same
with date and milliseconds, to find the spike in `LogOutput.log`; `stages` splits
the spike's `frame_ms` by Unity player-loop phase: `early_update_ms`,
`fixed_update_ms`, `pre_update_ms`, `update_ms`, `pre_late_update_ms`,
`post_late_update_ms` and `other_ms`, the rest of the frame time; `null` when the
profiler could not time every phase of that frame, see
[Known limitations](#known-limitations)), `growing` (one
entry per row currently marked, with `mod`, `method`, `from_per_frame`,
`to_per_frame` and `measured_minutes`), `patch_failures` (mod, method and reason
for every method Harmony could not wrap), `transpilers` (every transpiler and IL
manipulator of a profiled mod, with `mod`, `patch`, `target` and `kind` — code no
row can time, see [Known limitations](#known-limitations)),
`shared_targets` (every method that more than one profiled mod patches, with
`target` and the `mods` — mod names as in the table, where a helper DLL a mod loads
on its own counts as a mod of its own), `plugins` (`guid`, `name` and `version` of
every plugin that loaded) and `settings_changed` (this profiler's own settings that
differ from their defaults, with `section`, `key` and `value` as in the settings
file). `transpilers` and `shared_targets` come from the last scan and are `null`
until a scan has looked at the Harmony patches — never while
`Profiling/HarmonyPatches` is off. `game.eft` is the client build as the executable reports it.

`frame_times` counts the same frames as `avg_fps`: a frame in which the profiler
scanned or exported is left out, so `frames` can be a few lower than the delta's.
The percentiles come from steps of 0.5 ms up to 100 ms and of 10 ms up to 2 s, so
below 100 ms they are exact to about half a millisecond; `max_ms` and the `over_`
counts are exact. A loading screen measured during a headless capture counts as
well; one frame of a raid load can take several seconds and then sets `max_ms`.
With no frames, the percentiles and `max_ms` are `null`.

`mods` is the CSV added up per mod, by the CSV's own rules, so a per-mod number
does not need the CSV at all. It has one entry for every mod that has rows in
the CSV (the mod count in the log lines also includes mods without any):
`name`, `methods` (the rows that were added up —
rows flagged `nested` are left out, their time is already inside another row),
`methods_new` (how many of them are flagged `new`), `calls`, `total_ms`,
`ms_per_frame` and `calls_per_frame` (since the last Reset, the sum of the mod's
rows in those columns), and `calls_delta`, `total_ms_delta`,
`ms_per_frame_delta`, `calls_per_frame_delta` (since the previous export, over
the rows that have a delta; `null` when none of the mod's rows has one), and
`exceptions` / `exceptions_delta` (calls that ended in an exception, the same
two ways). The
window's own averages and peaks are not in it: they cover the last 150 frames
only and would not match an interval of any other length.

### The row key and delta semantics

A row's key is `(mod, method_token)`, not `method_token` alone — the token is
only unique within its own assembly.

The `*_delta` columns are the change since the previous export. If a Reset
happened in between, they are since that Reset instead, and never negative;
the sidecar's `delta.since` says which one applies. For the very first
export of a session they are since the start. Rescanning does not invalidate
existing deltas; a method added by a Rescan gets `new` with empty delta
fields until the export after it.

### Number format

Numbers use a period as the decimal separator (invariant culture). A
German-locale Excel shows them as text on a plain double-click open; use
"Data > From Text/CSV" to import the file correctly instead.

## Headless capture

For automated test runs: measuring without opening the window, switched by a
setting instead of the hotkey, with the results read from the export files.
Nothing here is needed for ordinary use, and nothing changes while the setting
stays off.

`Capture/Headless` — an advanced setting, off by default — starts a capture when
it is switched on and ends it when it is switched off, from the F12 menu or from
any tool that changes BepInEx settings in the running game. It applies to the
running game only: a value still on when the game starts is switched back off,
with a line in the log, so one left behind in the settings file never starts a
capture on its own.

- **Start.** All mod code is scanned first — the scan of the first window
  opening, or a Rescan if one has run before, so patches other mods applied in
  the meantime are covered. That freezes the game for a few seconds. Then an
  export is begun (`trigger` `headless-start`) and the log says
  `headless capture running: N methods across M mods, exports in <session> from
  index <n>, pointer file latest-<machine>.json, ...`. Measuring runs from that
  line on; a script should wait for it rather than for a fixed time. The files
  of that first export follow a moment later.
- **While it runs.** Either window can be opened and closed; neither ends the
  capture or clears anything. **Pause** is disabled, because it could not stop a
  capture. **Rescan** works as usual. **Reset** works too, but it starts the
  counters over in the middle of the series (see below).
  `CSV/AutoExportIntervalSeconds` adds an export every interval, the first one a
  full interval after the start; at 0 only the start and the final export are
  written.
- **Stop.** A final export is written (`trigger` `headless-stop`), and once its
  files exist the log says `headless capture stopped: final export <path>`. If
  that export cannot be written, the log says `headless capture ended without a
  final export ...` instead — an error line that deliberately does not contain
  `stopped`.

Every export of a capture also replaces one more file,
`exports/latest-<machine>.json`: a copy of that export's sidecar under a name
that does not change, so a script has one file to poll. The machine name is
part of it because an exports folder that several computers share (a synced
install) would otherwise have them overwrite each other's file. It is replaced
as a whole, never written in place; if something else holds it open, the
profiler waits briefly and, failing that, leaves the old file and logs a
warning — the export itself is not affected.

For a script reading it:

- Take the session folder and the index from the `running` line and accept only
  a file whose `export.dir` is that folder and whose `export.index` is that
  index or higher. Do not compare `export.time` with another machine's clock.
  After a crash the last file stays behind and looks valid.
- Retry a file that is missing, locked, empty or does not parse, and expect a
  network share to show a change some seconds late.
- `mods` has the per-mod numbers (see the sidecar section above); the first
  export of a capture is its baseline, so every later export's `*_delta` values
  cover exactly the time since the export before it.
- The end of a capture is `export.trigger` `headless-stop`. In that export
  `measurement.headless` is false, and `measurement.active` is false unless a
  window is still measuring. The path in the `stopped` line is that export's
  CSV, with its sidecar next to it; should the line end in `(pointer file not
  updated)`, read that sidecar instead of the pointer file.
- A **Reset** during a capture raises `measurement.reset_count`; the next
  export's deltas are since that Reset and `delta.valid` is false.
- Switch it on inside the raid, not in the menu before it: some mods only apply
  their patches at raid start, and a capture started earlier does not see them
  (`rescan_count` and `instrumented_methods` show whether a later scan added
  any). Switching it off and on again scans again.
- Switch it off and wait for `headless capture stopped: final export` before
  closing the game. Quitting with the capture still running writes no final
  export.

## Known limitations

- **Transpilers** run only once, at patch time; their runtime cost lives inside the
  original method and cannot be attributed. The export's sidecar names them
  (`transpilers`: mod, transpiler and the method it changes), and each scan that
  finds any logs how many there are. Where one changes a method of the `EFT (vanilla)`
  rows, that mod's code is counted in the vanilla row.
- **Indirect costs are only partly captured.** A mod that spawns more bots or
  generates more loot causes load in the game engine (AI, world tick, GC), not in its
  own code — the `EFT (vanilla)` rows (see [What is measured](#what-is-measured)) give
  a partial answer for bot AI and world-tick load, and [GC & heap](#gc--heap) gives one
  for the collector. Rendering, culling and physics outside those seven curated methods
  stay invisible. If everything is green here but FPS still drop, it can still be such
  a mod or the base game — compare with the mod on/off, or use the SimpleMonoProfiler
  from [BepInEx.Debug](https://github.com/BepInEx/BepInEx.Debug).
- **A blocking GC still lengthens whichever sample happens to be running** when it
  fires — which method's stopwatch absorbs the pause is essentially random, so an
  occasional max outlier can be the GC misattributed to an unrelated method, not that
  method's own cost. [GC & heap](#gc--heap) shows the collector's mode, the heap
  size and the allocation rate, and the web window's amber frame-graph ticks mark
  exactly which intervals had a collection — but the profiler still cannot say which
  specific measured sample absorbed a given pause.
- **The calibration floor is a per-call lower bound, not a per-frame budget.** It is
  paid once per curated `EFT (vanilla)` call that ran or is nested that frame —
  `DoWorldTick` + `DoOtherWorldTick` + `AICoreController.Update` +
  `InteractionButtonsContainer.Update` (each once globally) + one `BotOwner.
  UpdateManual` per living bot (`BotsList.UpdateByUnity` calls it once per entry,
  not once globally) + one `ComplexUpdate` per living player +
  `BallisticsCalculator.ManualUpdate` (once globally through `DoWorldTick`'s own
  `BallisticsTick`). A frame with active combat and several bots therefore pays
  it well beyond seven times, scaling with bot/player count rather
  than a fixed number — with no automatic correction applied for it.
- Times are **inclusive**: if measured code calls other measured code, the time counts
  twice; the sum can therefore exceed 100% of a frame. This also applies across mods —
  a measured prefix of mod B on a measured method of mod A counts in both rows.
- **Coroutine and async rows** measure only the code between two `yield`/`await`
  points — never the waiting itself. A row with very few calls and a large
  `max_ms_in_frame` (see [CSV export](#csv-export) above) is therefore a genuine
  single-frame stall, not a multi-frame wait — and the profiler cannot tell that
  stall apart from a blocking wait on the main thread (`Task.Wait()`, `.Result` on
  an unfinished task); both freeze the frame the same way. Such rows are usually
  flagged `rare-heavy`.
- **Off-thread work** (async continuations, worker threads) is counted separately
  per row — `off_thread_calls` and `off_thread_ms` in the CSV export — and excluded
  from `max_ms_in_frame`, so a worker-thread call that runs for several seconds
  across many frames does not look like a single frame's stall.
- **Spike contributors** are matched to their frame by collecting the measurements at
  the very start of each frame, from a hook in Unity's player loop. If another mod
  resets the player loop so that the hook cannot stay, the profiler collects in its own
  Update instead and says so in the log, and the export sidecar reports
  `frame_start_drain` as false. Code that runs before the profiler in a frame can then
  be named one frame late, and spikes carry no stages.
- **Spike stages** come from marks the profiler puts at the start and the end of each
  of Unity's player-loop phases. `fixed_update_ms` adds up all physics steps of the
  frame and is 0 when none ran. `other_ms` is the frame time no phase covers: Unity's
  Initialization and its wait for the previous frame (frame limiter, VSync), and any
  system that sits before a start mark or after an end mark. Time the CPU spends
  waiting for the graphics card lands in the phase that waits, usually
  `post_late_update_ms`; there is no separate GPU figure. A spike has `stages: null`
  when a phase did not run between its marks in that frame — the first frame after
  measuring starts, or a frame in which the marks were missing — and in every frame
  while `frame_start_drain` is false (`stage_marks` then reads `no_frame_start`, or
  `missing` / `gave_up` if the marks are gone as well). If
  another mod keeps resetting the player loop the profiler stops putting the marks
  back, logs it once, and `stage_marks` reads `gave_up`. The marks cost a fixed amount per frame, not per
  call; the log line at each scan gives its managed part in µs, and it is not part of
  the per-call calibration numbers.
- **One-time lifecycle methods** (Awake/Start/OnEnable/OnDestroy) are not captured —
  a mod's loading and raid-start spikes stay invisible.
- The **instrumentation persists until the game is restarted**: even with the window
  closed or paused, all captured methods keep their (small) Harmony detour;
  only the timing itself is skipped. For before/after measurements of other mods,
  restart once without opening the profiler.
- **Patch failures** (the amber counter in the header) are methods Harmony could not
  wrap — most often because another mod's patch on the same method already uses a
  `__state` of a different type. The originals are untouched, but their cost is
  invisible here, so such a mod looks cheaper than it is. In the web window the
  counter is clickable and lists mod, method and Harmony's reason; the CSV export's
  sidecar carries the same list under `patch_failures`, plus the count, for offline
  reports.
- Very small patch methods may have been inlined by the JIT — the detour is then
  never reached, so they show up with 0 calls, not a low time. The CSV export flags
  such a row `idle`, or `maybe-inlined` when a sibling patch on the same original
  method does have calls (see [CSV export](#csv-export) above). A method that throws
  on every call is not among them: its calls are counted, and flagged `exceptions`.
- **Exceptions** are counted where they leave a measured method, so the number is
  what another mod's patch on the same method left of it: one that swallows the
  exception hides it, one that replaces it is counted with the replacement. A
  patch of another mod that throws before the profiler's own timer starts makes
  that call invisible. To count them, every measured method catches an exception
  that leaves it and passes it on unchanged, stack trace included — which makes a
  call that throws a little slower while the profiler is installed (on the machine it
  was measured on, about a microsecond per measured method the exception passes), and
  that extra time lands in the row of the measured method that called it. Calls that
  do not throw pay only a few nanoseconds more for this; the calibration line in the
  log gives the figure for your machine.
- Every measured call carries a small fixed cost, and how large it is depends on the
  machine it runs on. At every scan the profiler measures it for itself instead of
  assuming a number: the **floor** (the share of that cost landing inside the measured
  value, so no row can read below it) and the **detour** (the total extra cost of an
  instrumented call, paid by the game around it and only entering a row when it wraps
  other measured calls). Both are lower bounds — one probe method called in a tight
  loop is the best case, which a real frame spread over 1,500+ instrumented methods is
  not. The numbers are written to the log once per scan and to the CSV sidecar as
  `measurement.overhead_floor_us_per_call` / `overhead_detour_us_per_call` (see
  [CSV export](#csv-export) above); the web window greys out rows within twice the
  floor.
- **The growth marker** cannot see a leak hidden inside a population that swings by
  several instances — an ordinary loss can mask the climb. Components that are
  disabled instead of destroyed are invisible to it, since Unity stops calling their
  `Update`. And a population that genuinely follows bots or players nearby can be
  marked while it climbs; it clears again once the count falls back.

## Requirements and compatibility

- **SPT:** built and tested on 4.1.x, single player. Client-side only, no server
  component. Only one piece touches the game itself — the input mute described under
  Usage looks up `EFT.InputSystem.InputManager` by name — so a game update can disable
  that one feature (a warning appears in the log); the profiling itself keeps working.
  Other SPT lines are untested.
- **Optional:** [Anvil-WebOverlay](https://github.com/maschine34675/WebOverlay) 1.8.8
  or newer for the web window. Without it — or with an older version, which is
  reported in the log — the built-in IMGUI overlay is used instead. The web window
  additionally needs the Microsoft WebView2 runtime, which current Windows 10 and 11
  installations already include, and borderless windowed or windowed mode.
- **Fika (co-op):** not tested. The mod only measures and draws locally; it changes
  no game state and sends nothing over the network.

## Installation

Extract the zip over the SPT game directory (contains
`BepInEx/plugins/maschine-ModProfiler/`). Nothing else to set up: the profiler stays
idle until you press its hotkey.

## Configuration

Through the in-game config manager, or `BepInEx/config/com.maschine.ModProfiler.cfg`:

In the order the F12 menu shows them:

| Option | Default | Meaning |
|---|---|---|
| `General/ToggleOverlay` | F11 | Opens and closes the profiler. |
| `Diagnostics/LogInputState` | off | Advanced: writes one log line whenever the profiler's view of the foreground window or its muting of the game's input changes. Only useful when reporting a mouse or keyboard problem. |
| `UI/PreferWebOverlay` | on | Use the web window when the library is installed. Read once at startup. |
| `UI/RefreshInterval` | 0.5 s | Seconds between table refreshes. |
| `UI/TopMethodsPerMod` | 15 | How many methods an expanded mod row lists. |
| `UI/SpikeThresholdMs` | 30 ms | Frames slower than this enter the spike log; 0 disables it. |
| `CSV/AutoExportIntervalSeconds` | 0 s (off) | Writes a CSV export on its own every this many seconds of measuring (closed or paused time does not count, except during a headless capture), into the same folder as the CSV button; values below 10 count as 10. |
| `CSV/ExportLabel` | empty | Free text written into every export's sidecar as `export.label`, for example "without mod X", to tell runs apart later. |
| `Capture/Headless` | off | Advanced, only shown with the menu's advanced settings: measures without the window until switched off again — see [Headless capture](#headless-capture). Always off when the game starts. |
| `Profiling/HarmonyPatches` | on | Measure the Harmony patches other mods applied. |
| `Profiling/MonoBehaviours` | on | Measure mod `Update`/`FixedUpdate`/`LateUpdate`/`OnGUI`. |
| `Profiling/CoroutinesAndAsync` | on | Measure coroutine and async state machine steps. |
| `Profiling/IncludeSptCorePlugins` | on | Also profile the SPT core plugins. |
| `Profiling/VanillaEngineMethods` | on | Measure the curated `EFT (vanilla)` engine methods — see [What is measured](#what-is-measured). |

Two things do not take effect immediately. `UI/PreferWebOverlay` is read once at
startup, so changing it mid-session does nothing — restart the game. And changing
`Profiling/*` only affects methods that have not been instrumented yet; instrumentation
already applied also stays until the game restarts.

## Support

Report problems on the [issue tracker](https://github.com/maschine34675/ModProfiler/issues)
with your exact ModProfiler and SPT versions, what you expected and what happened,
short reproduction steps, and your complete `BepInEx/LogOutput.log` — not thousands of
pasted lines. A CSV export together with its `.meta.json` sidecar (the **CSV** button
writes both) is the most useful attachment for anything about the numbers themselves.

## Build

```
dotnet build -c Release
```

The project resolves BepInEx, Harmony and the Unity assemblies through relative paths
two levels up, so the checkout has to sit inside an SPT installation — clone it as
`<your SPT folder>/Development/ModProfiler`, or adjust the `HintPath`s. The optional
`Anvil-WebOverlay.dll` reference resolves from
`<your SPT folder>/BepInEx/plugins/Anvil-WebOverlay/`; without that library installed the
build fails, since the web window is compiled against it (it stays optional at runtime).

The tests cover the parts that need neither Unity nor the game and run without
building the plugin — always give the path:

```
dotnet test tests/ModProfiler.Tests
```

A second test project pins the behaviour of the Harmony library the game ships
that the profiler's timers rely on. It runs on .NET Framework and references
`BepInEx/core/0Harmony.dll` of the SPT installation the checkout sits in:

```
dotnet test tests/HarmonySemantics.Tests
```

A successful build copies the DLL to `..\..\BepInEx\plugins\maschine-ModProfiler\` and
creates the release zip next to the project file. Pass `-p:SkipDeploy=true` to build
without that copy step — useful for a scratch/worktree build that must not touch a live
install.

## License and credits

MIT, see [LICENSE](LICENSE). The approach — wrapping other mods' Harmony patches with
a stopwatch instead of profiling the engine — is taken from **Dubs Performance
Analyzer** for RimWorld; no code is shared with it. For what this profiler cannot see,
the **SimpleMonoProfiler** from [BepInEx.Debug](https://github.com/BepInEx/BepInEx.Debug)
is the complement.
