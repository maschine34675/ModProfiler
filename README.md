# maschine-ModProfiler

In-game profiler for SPT modeled after **Dubs Performance Analyzer** (RimWorld):
shows live how much CPU time each installed client mod costs per frame — to find the
culprit behind performance drops without having to disable mods one by one.

![The profiler window over a running game](assets/preview.png)

## Main features

- **One row per mod**: its CPU time per frame (average and peak), calls per frame,
  share of the frame and total; expand a mod for its most expensive methods.
- Every row shows its **own time**: what a method took without the measured methods it
  calls. The rows add up, and nothing is counted twice.
- A curated **`EFT (vanilla)`** row times the game's own main per-frame methods
  next to your mods.
- **Calls that end in an exception** are counted and timed, and a mod whose code
  keeps throwing is flagged.
- **Memory per mod**: how much each mod allocates per frame. What is allocated has to
  be cleaned up again, and on SPT 5.0 that stops the frame for 10 ms and more.
- **What limits the frame**: the main thread, the render thread, the graphics card, or
  a cap such as VSync or the frame rate limit. A mod costs FPS only while the main
  thread is the limit.
- A **GC & heap** line: the game's heap and that of the mods, how often each is cleaned
  up, the game's memory and the RAM still available.
- A **spike log** in the web window: every frame slower than a threshold, with the
  part of the frame, the measured mods and the garbage collection that took the time.
- **CSV export** with a sidecar file (per-mod totals, how often the game stuttered,
  spikes, patch failures, loaded plugins, machine context), on demand or on a timer,
  and a **headless capture** that measures without a window for scripted test runs.
- A **guide for AI agents**, [AGENT_GUIDE.md](AGENT_GUIDE.md), also in the mod's folder:
  with it an AI assistant can measure a stretch of your raid and explain the result —
  see [Headless capture](#headless-capture).

## Usage

- **F11** (configurable): open/close the profiler. The first time after the game
  started, the window opens with a notice and the game then stands still for a few
  seconds while the profiler puts its timers on all mod code — that is normal.
- If the [Anvil-WebOverlay](https://github.com/maschine34675/WebOverlay) library is
  installed (1.15.0 or newer), the profiler opens as **its own window on top of the
  game** (HTML UI):
  draggable with remembered position/size, sorting via column headers, filter field,
  per-mod trend sparklines and a frame history in the header. **Esc** or the toggle key
  closes it. A mouse mode is unnecessary here: while the window has focus it captures
  mouse and keyboard itself; one click into the game returns both. In exclusive
  fullscreen no other window can show, so the built-in overlay takes over for as long
  as the game runs in it.
- Without the library — or with `UI/PreferWebOverlay = false` — the built-in
  **IMGUI overlay** appears. There, the mouse cursor is left untouched on opening and you
  can keep playing normally. The **"Mouse"** button in its toolbar activates mouse mode:
  cursor free, all game controls blocked (shooting, movement, mouse look), so you can
  safely click inside the window; the same button switches back. If the block does not
  work — a game update changed how the game takes its input — the mod says so in the log
  the first time it is needed; the cursor is still freed, but the game keeps reacting.
  In menus (cursor already free), hovering over the window is enough: clicks then no
  longer reach the game UI underneath.
- Table: one row per mod with **avg ms/frame**, **max ms**, **calls/frame**, **% frame**,
  **KB/F** (memory it allocated per frame) and **Σ ms** (accumulated since activation).
  **Max ms** and **% frame** count the main thread only, which is what a frame is made
  of. What a mod does on other threads runs beside the frame: it is in the average.
  The web window says how much of it that is in the tooltip of a mod's average and at
  the end of a method's row, the built-in window on a line under the method.
  Clicking a column header sorts. The web window additionally shows **µs/call** (average cost of a single call):
  the profiler measures its own overhead on this machine at every scan (see
  [Known limitations](#known-limitations) below), and values within twice
  that calibrated floor — 2 µs until a scan has calibrated — are mostly measurement
  cost, and the ranking of such rows is not reliable either. The web window grays such a
  value out where the row has at least 50 calls per frame. There, all column headers,
  metrics and buttons also explain themselves via tooltips.
- Clicking a mod name expands the mod's most expensive methods
  (`[H]` Harmony patch, `[U]` a method Unity calls on a component, `[C]` coroutine/async,
  `[D]` a delegate the mod handed to the game, `[O]` a method that replaces one of the
  game, of Unity or of another mod, `[E]` the game's own). The method that
  allocates most is always among them.
- All numbers of a row are the method's **own**: the measured methods it calls are left
  out, they have rows of their own. Where that makes a difference of 0.01 ms per frame
  or more, the web window adds `incl. 0.42` at the end of the row and the IMGUI overlay
  a line under it: the time per frame with those calls. A method that calls itself
  counts at every level in that one number. A method that ran on other threads gets
  `off-thread 0.42` the same way: that much of its average ran beside the frame.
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
- The header's first line sets the mods against the frame: **mods Σ** is what the
  measured code of all mods together takes of an average frame on the main thread,
  with its share of the frame time in brackets — the sum of the mods' **% frame**. The
  game's own rows are not in it: they keep their line in the table, **EFT (vanilla)**.
  What is left of the frame is the rest of the game, mod code that has no row (see
  [Known limitations](#known-limitations)), the graphics driver and waiting for the
  next frame.
- The header's second line shows the **two heaps, the game's memory and the RAM still
  available** — see [GC & heap](#gc--heap) — and its third **what limits the frame** — see
  [What limits the frame](#what-limits-the-frame). Amber ticks on the web window's
  frame graph mark intervals in which a collection ran. The web window's **spike log**
  records frames slower than `UI/SpikeThresholdMs` (default 30 ms, and at least 1.5×
  the current average), one short line each: the time, the frame time, the part of
  Unity's frame that took most of it (a player-loop phase such as `Update` or
  `PostLateUpdate`, or `other` — waiting for the next frame and everything outside the
  six phases), the graphics card or the render thread if one of them held the frame up,
  what the runtimes took of it — **mods' GC** (cleaning up the mods' heap, an upper
  bound, with the kind of clean-up: `gen 0` for new objects only, `gen 1`, `gen 2` for
  the whole heap, `gen 2 bg` where .NET did that beside the mod code),
  **JIT** (compiling mod code the first time it runs) and **game GC** — and the
  measured mods by their time on the main thread, the first with its most expensive
  method. Runtimes and mods are named from 5 ms or a tenth of that frame on.
  "No mod stood out" points at the engine or at unmeasured code. Lines of frames
  outside a raid — in the menu, the hideout or a loading screen — are dimmed.
  Hovering a line shows all of it, with the frame's top three measured mods and their
  most expensive methods; the export carries the same.
- **Pause/Resume**: stop measuring, window stays open. **Rescan**: picks up patches
  created later (e.g. at raid start — press it once during the raid!). The profiler
  says when that is due. The web window's button reads **Rescan +3** when three patch
  methods of mods — Harmony prefixes, postfixes or finalizers — are in use that no scan
  has looked at: they have no rows yet. A patch method counts once, on however many
  methods it sits. Other code that came late, such as a component or a callback, is
  not in that number. Without such patches the button reads
  **Rescan (raid)** in a raid until one scan has run in a raid, because mods hook much
  of their raid code up only when a raid begins. The built-in window says the same in
  its header.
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
  level only, a failing one as `auto-export failed: ...`, once per distinct error,
  and retried after a full interval.

## GC & heap

On SPT 5.0 there are two heaps. The game's own objects live in one, managed by the
game (IL2CPP). Everything BepInEx, SPT and the mods allocate themselves lives in the
other, managed by .NET, which all mods share. Both UIs show both on a header line of
their own, and every CSV sidecar records them:

- **Mods: GC**: how often .NET has cleaned up the mods' heap, per measured minute since
  the last Reset (the plain number during the first minute), and the most that has cost
  a single frame. A clean-up stops every thread that runs mod code, and with it the
  frame: typically for 10 ms and more, up to a few times a minute. How often it happens
  follows from how much the mods allocate — which the **KB/F** column breaks down by
  mod. Next to it the heap's size and what all mods together allocate per second.
- **Game GC** (`on`/`off`): the collector of the game's own heap, read from
  `UnityEngine.Scripting.GarbageCollector.GCMode` every frame, with its rate
  (collections per second over the last 150 frames) while it is on. EFT switches it off
  for the whole raid on machines with a lot of RAM; that heap then **only ever grows** —
  expected, not a leak. It works in small steps and hardly ever stops a frame. A mode
  change is logged once, at most every 5 seconds.
- **Game heap**: its size, its peak since the last Reset, and by how much it grows per
  second over the last 150 frames. The rate comes from the change in size per frame, so
  it is exact while that collector is off and a lower bound while it is on. If the size
  cannot be read, both UIs show `n/a` and the sidecar writes `null`, never a silently
  wrong `0`.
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
Performance > Memory. The windows count 1 KB as 1000 bytes, 1 MB as 1,000,000 and 1 GB
as 1000 MB; Task Manager counts in steps of 1024 and so shows slightly smaller numbers.

**KB/F** counts what a mod's measured methods allocated in the mods' heap, to the byte
and on every thread. Like the times it is the method's own: what the measured methods
it calls allocated is in their rows. Two things are in no row: the game's own objects,
even if a mod created them, and what the bridge between game and mods allocates around a
patch to hand the game's objects over.

## What limits the frame

Main thread, render thread and graphics card work on a frame at the same time, and the
slowest of them decides how long it takes. Unity times all three for every finished
frame. The header names the one that limited most of the last 150 frames and how long
each of them was busy on average:

- **Main thread**: the game's and the mods' code. Only here does a mod's time in the
  table turn into lost FPS one to one.
- **Render thread**: handing the picture to the graphics card.
- **Graphics card**: a mod that takes 1 ms of the main thread costs nothing then, as
  long as the main thread still finishes first.
- **VSync**, **frame rate limit** or **frame rate cap**: the frames were held back on
  purpose; the machine could do more. The header says VSync where Unity's VSync is
  switched on, and frame rate limit where the game has set one, as it does in the menus.
  It says frame rate cap where neither is the case, so something else holds the frames
  back — the graphics driver's VSync or limiter, for example.
- **No single limit**: none of them fills the frame, or the graphics card and one of the
  threads both do. If both threads fill it, the longer one is named.
- **Limit unknown**: Unity gave no time for the graphics card. Single frames without one
  are normal and left out of its average.

A part counts as the limit when it was busy for at least 80 % of the frame, the same
rule Unity's own tools use. The sidecar has the counts since the last Reset under
`frame_limit`, and every spike carries the three times. Now and then Unity gives a
time for the graphics card that cannot be one; such a frame counts as one without.

## What is measured

1. **Harmony patches**: every prefix/postfix/finalizer method a mod has patched onto the
   game is itself wrapped with a stopwatch via Harmony and attributed to the assembly
   (= mod). The stopwatch stops in a finalizer, so a call that throws is counted and
   timed as well; the exception then continues exactly as before, stack trace
   included. On SPT 5.0 .NET likes to compile a short patch right into the patched
   method, where no stopwatch would see it: the profiler has every patch kept separate
   that exists when the game has finished loading its mods, and rebuilds the others
   during a scan.
2. **Unity messages**: the methods Unity calls on the components defined in mod
   assemblies. `Update`/`FixedUpdate`/`LateUpdate`/`OnGUI` every frame;
   `Awake`/`Start`/`OnEnable`/`OnDisable`/`OnDestroy`/`OnApplicationQuit` over a
   component's life; and the messages for rendering (`OnPreCull`, `OnRenderImage`, ...),
   physics (`OnTriggerEnter`, `OnCollisionEnter`, their 2D forms, ...), the mouse and
   Unity's UI events (`OnPointerClick`, `OnDrag`, ...). A method counts as one by its
   name and its parameters, so a mod's own `OnDisable(MapView)` does not.
3. **Coroutines & async**: `MoveNext` of the compiler-generated state machines from
   mod assemblies. A method that hands out the items of a list one by one (`yield
   return` in a method that returns `IEnumerable`) is not among them: that is a list
   someone walks through, not a coroutine. Its items have no row of their own; their
   time is in the measured code that walks the list, or in no row.
4. **Delegates handed to the game**: the methods a mod has given to the game or to
   Unity as a delegate — a handler of `Application.onBeforeRender` or of a button's
   `onClick`, a callback. No patch and no message leads to them, so they would
   otherwise be invisible. Their rows are named `Class.Method (delegate)`, or
   `Class.Method (lambda)` and `(lambda 2)` for a lambda written inside `Method`. A scan
   finds the delegates handed over until then: press **Rescan** once in the raid for the
   later ones. Delegates that only pass between mods are not among them.
5. **Overrides**: the methods of a mod that replace a method of the game, of Unity or
   of another mod, and are called through it. A bot mod built on BigBrain writes its
   layers and actions this way, and the library asks them for every bot; a mod can
   also give the game an operation of the player's hands or an entry of a context menu
   of its own. No patch and no message leads to such a method, so without a row of
   its own its time would count for the measured method around it — for a bot mod,
   the game's own bot rows — or nowhere. Their rows are named
   `Class.Method (override)`. Left out are methods that replace one of .NET
   (`ToString`, `Dispose`), of the mod loader or of the libraries patches are written
   with, methods that implement an interface, and property accessors. Turned off with
   `Profiling/Overrides`.
6. **A curated set of the game's own per-frame methods**, labeled `EFT (vanilla)` —
   not a mod. Five rows are messages Unity sends, or the one method that runs all bots.
   None of them is called from another, so their sum is honest:
   `EFT.GameWorldUnityTickListener.Update`, `.FixedUpdate` (which of the two runs the
   world depends on the raid) and `.LateUpdate`, `EFT.Player.LateUpdate` (what a player
   looks like) and `EFT.BotsController.UpdateByUnity` (all of the bots' thinking).
   Eight more show what those spend their time on: `EFT.GameWorld.DoWorldTick`,
   `EFT.Player.UpdateTick` and `.FixedUpdateTick`, `BallisticsCalculator.ManualUpdate`,
   `EFT.SpeakerManager.ManualUpdate`, `AICoreController.Update` (the bots' goals),
   `BotsList.UpdateByUnity` and `EFT.BotOwner.UpdateManual` (the bots' mechanics). They
   are nested rows (flagged `nested` in the CSV, prefixed `↳` in both UIs, a tooltip
   names the row that contains them): they run inside one of the five. Since every row
   shows its own time, the five show what is left without them, and all thirteen add up
   to the total of `EFT (vanilla)`.

   A mod's patch on one of these methods has a row of its own under its mod and is not
   in the game method's number. Neither is a mod's method that the game calls from
   inside one of them, where that method has a row: the layers of a bot mod are not in
   the bot rows.
   A curated method that has recorded no calls once a raid has been measured for a
   minute is named once in the log. Turned off with `Profiling/VanillaEngineMethods`.

   These are not the rows of the SPT 4.1 version: the game is compiled differently, two
   of the old methods never run any more, and the sum covers more. Do not compare the
   two.

**Own time.** Measured code often calls other measured code: a game method runs a mod's
patch, a mod's `Update` starts a coroutine step, one mod's patch sits on another mod's
method. Each of them has a row, and each row shows only its own part: the time and the
memory of a call, less those of the measured calls inside it. So the rows of a mod add
up to the mod, and the mods without **EFT (vanilla)** add up to **mods Σ** in the header
plus the part on other threads, which the header gives in brackets; the main thread's
part stays inside the frame time. The time with the calls inside is still there: as `incl.` in the
windows and as `total_ms` in the CSV. Two things remain in a caller's own time: code no
row times (see [Known limitations](#known-limitations)), and the small fixed cost of
each measured call inside it.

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
| `mod`, `category` | as in the table above; `category` is `Harmony` (a prefix/postfix/finalizer another mod applied), `Unity` (a method Unity calls on a component), `Coroutine` (`MoveNext` of a coroutine or async state machine), `Delegate` (a method the mod handed to the game as a delegate), `Override` (a method that replaces one of the game, of Unity or of another mod), or `EFT` (one of the curated `EFT (vanilla)` engine methods — see [What is measured](#what-is-measured)). |
| `kind` | `prefix` / `postfix` / `finalizer` / `MoveNext` / `Delegate` / `Override`, joined with `+` (such as `prefix+postfix`) where one patch method is attached to several originals in different roles; for `category=Unity` rows the name of the message, such as `Update`, `OnGUI`, `Awake` or `OnTriggerEnter`; for `category=EFT` rows: `WorldTick` / `WorldLate` / `PlayerVisual` / `PlayerUpdate` / `Ballistics` / `Audio` / `BotAI` / `BotAI-Goals` / `BotAI-Bots` / `BotAI-Mechanics` (see [What is measured](#what-is-measured)). |
| `method` | `Class.Method`, the same form as the table, but without the `(prefix -> target)`, `(coroutine/async)`, `(delegate)` or `(override)` suffix. A lambda keeps its `(lambda)` or `(lambda 2)`, which tells it from the method it was written in. |
| `target` | the patched original method(s) of a Harmony patch; `;`-separated when one patch method is attached to several originals. For `category=Override` rows the method that is replaced, such as `CustomLayer.IsActive`: its class says who calls the row. |
| `method_token` | the method's metadata token. Unique only together with `mod` — tokens are assigned per assembly, so different mods reuse the same token. |
| `frames` | frames this row has seen. A row added by a later Rescan has seen fewer frames than one instrumented from the start. |
| `calls`, `total_ms` | cumulative since the last Reset. `total_ms` is the time **with** the measured methods the row calls — the windows show the own time, which is `self_ms` below. |
| `ms_per_frame`, `calls_per_frame` | `total_ms`/`calls` divided by this row's own `frames` — not a session-wide total. |
| `avg_us_per_call` | the average cost of one call, in microseconds, with the measured methods it calls. |
| `max_ms_in_frame` | the most expensive single frame for this row since Reset, main thread only, with the measured methods it calls. |
| `off_thread_calls`, `off_thread_ms` | the share of calls and time measured on a thread other than the main thread. |
| `calls_delta`, `total_ms_delta`, `ms_per_frame_delta`, `calls_per_frame_delta` | since the previous export (see Delta semantics below); empty for rows flagged `new`. |
| `exceptions`, `exceptions_delta` | calls that ended in an exception, since Reset and since the previous export; the delta is empty for rows flagged `new`. |
| `alloc_bytes`, `alloc_bytes_per_frame`, `alloc_bytes_per_call`, `alloc_bytes_delta` | what the calls allocated in the mods' heap on any thread, with the measured methods they call: since Reset, per frame, per call and since the previous export (empty for rows flagged `new`). |
| `self_ms`, `self_ms_per_frame`, `self_ms_delta`, `self_ms_per_frame_delta` | the row's own time, without the measured methods it calls: since Reset, per frame of this row's own `frames`, and both since the previous export (empty for rows flagged `new`). These add up over all rows of a file without counting anything twice. |
| `alloc_self_bytes`, `alloc_self_bytes_delta` | what the row itself allocated, without the measured methods it calls: since Reset and since the previous export (empty for rows flagged `new`). |
| `flags` | space-separated, see below. |
| `csv_format` | `4`, so a script can recognize the file shape even without the sidecar. It changes whenever the columns do; files with `3` have no `alloc_` and no `self_` columns, files with `2` no `exceptions` columns either. |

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
| `nested` | this row runs inside another row of `EFT (vanilla)` (see [What is measured](#what-is-measured)), so its `total_ms` is already inside that row's. A script that wants a sum should add up `self_ms`: that needs no exclusions, here or where one mod's measured code calls another's. |

Rows with 0 calls are kept in the file on purpose: they document what was
instrumented even when it never ran, so a row that is missing was not
instrumented. The same number of rows in two exports does not make them
comparable by itself: match the rows by their key (see
[The row key and delta semantics](#the-row-key-and-delta-semantics)). Within
one series of exports, `rescan_count` and `instrumented_methods` in the sidecars
show whether a Rescan came in between and whether it added methods.

### Sidecar (`.meta.json`)

Alongside the CSV, per export: `format` (3; in files with 2 the times of a spike's
contributors include the measured methods they call), `profiler` version, `session_id`,
`export` (time, index, `trigger` — `manual` for the CSV button, `auto` for the
auto-export timer, `headless-start` / `headless-stop` for the two exports that
open and close a [headless capture](#headless-capture) — `dir`, the session
folder, `csv_file`, the name of the CSV, and `label`, the text of `CSV/ExportLabel` or `null`),
`game` (Unity, EFT, SPT, WebOverlay versions),
`machine` (CPU, GPU, RAM, resolution, refresh rate, VSync, target FPS,
`batchmode` — the game was started with `-batchmode` — and `graphics_null` — it
renders on no graphics device, as with `-nographics`; a Fika headless host usually
has both, and its frames are then a server tick rather than a rendered frame),
`measurement` (frames, seconds, average FPS, `raid_frames` — how many of the frames
lay in a running raid: from the moment the raid's clock starts, after loading and the
countdown, until the game has unloaded the raid's world, so the time after the player
died or left counts until then, and the menu and the hideout never do; `null` if the
game could not be asked —, `raids` — the raids those frames lay in, the last 20 since
the Reset: each with `map`, the map as the game names it, such as `factory4_day`
(`null` if it did not say), `first_frame`, what `measurement.frames` stood at with
the raid's first counted frame, and `frames`, how many of its frames were counted; a raid's
frames follow each other without a gap, so the two say exactly which frames were
its own; `null` if the game could not be asked —, `spike_count` — every spike since
the Reset, of which `spikes` lists the last 200 —, `raid_spike_count` — those of them
in a running raid; `null` if the game could not be asked —, active, `headless` — whether a
headless capture was running — reset/rescan counts,
instrumented method count, `patched_since_scan` — how many patch methods of mods (Harmony
prefixes, postfixes and finalizers, each once) are in use that no scan has looked at and
that so have no rows yet; 0 while `Profiling/HarmonyPatches` is off; a reason to rescan
and measure again if it is not 0 —, `scanned_in_raid` — whether any scan since
the game started ran in a running raid, where it finds what mods hook up when a raid
begins; `null` if the game could not be asked —, idle row count, patch-failure count, `not_measurable` — the
number of methods no timer can be put on, see [Known limitations](#known-limitations) —,
GC collections since Reset, `timers_intact` — false when another mod's global Harmony
`UnpatchAll()` has removed the profiler's own timing patches, checked on a sample of
the methods; the next Rescan reinstates them — `frame_start_drain`, see [Known limitations](#known-limitations), `stage_marks` (`running`;
`missing` while the profiler puts its phase marks back into the player loop;
`no_frame_start` while the marks run but `frame_start_drain` is false, since the
frame-start hook also starts the first phase; or `gave_up`; see
[Known limitations](#known-limitations)),
`self_ms_main_thread` / `self_ms_off_thread` — the own time of all rows since the last
Reset, by thread —, `mods_self_ms_main_thread` / `mods_self_ms_off_thread` — the same
without the rows of `EFT (vanilla)`: all mods together, the first being what the
header's **mods Σ** averages —,
`overhead_floor_us_per_call` / `overhead_detour_us_per_call`, the same
calibration numbers as the log line at each scan, `null` if calibration
failed, and `gc_mode_enabled` / `heap_mb` / `heap_peak_mb_since_reset` /
`alloc_mb_s` / `alloc_source` — the game's heap as the [GC & heap](#gc--heap) panel
shows it, `alloc_source` being `heap-delta` (a lower bound while
`gc_mode_enabled` is true) and `alloc_mb_s` `null` instead of `0` if it cannot be
read — `mods_heap_mb` / `mods_alloc_mb_s` / `mods_gc_collections_since_reset` /
`mods_gc_gen1_since_reset` / `mods_gc_gen2_since_reset` (how many of the clean-ups
reached generation 1 and generation 2; one that reached 2 counts in both) /
`mods_gc_mode` (how .NET is set to clean up, such as `workstation, concurrent`) /
`mods_gc_pause_ms_since_reset` / `mods_gc_pause_max_ms_in_frame` — the mods' heap, and
how long its clean-ups stopped mod code — `mods_alloc_bytes_since_reset` (everything
that was allocated on that heap in the frames whose time is in `seconds`, by any code
on any thread, measured or not: the whole that the rows' `alloc_` columns are a part
of, and what `mods_alloc_mb_s` gives as a rate over the last measured frames only, up
to 150 of them; a frame in which the profiler scanned or exported is left out) —
`jit_ms_since_reset` / `jit_max_ms_in_frame`
(compiling mod code on the main thread) — and the memory read for the export:
`process_private_mb` (memory the game has committed), `process_private_peak_mb` (its
highest value since the game started; a Reset does not touch it),
`process_working_set_mb` (the part in RAM right now), `system_ram_available_mb`,
`system_commit_available_mb` (how much more Windows will let the game commit;
allocations can fail near 0), `system_ram_available_min_mb` /
`system_commit_available_min_mb` (the least of each since the last Reset, read once a
second while measuring and for every export), `mono_heap_mb` (the game's heap including its free
blocks, `heap_mb` being the part in use) and `unity_reserved_mb`
(what Unity's own allocator has reserved), all in MB of 1,000,000 bytes and `null`
where the source gives nothing),
`delta` (`since`, which is `export` or `reset`, `frames`, `seconds`, `raid_frames`,
`spike_count`, `raid_spike_count` and `mods_alloc_bytes` — the counters of `measurement` over the delta's
frames —, `previous_file` and `valid`), `frame_limit` (what the frames since the last Reset waited for: `frames`,
`limited_by` with the number of frames per limit — `main_thread`, `render_thread`,
`gpu`, `frame_cap`, `balanced`, `unknown` —, `frame_cap_vsync` and
`frame_cap_fps_limit`, the `frame_cap` frames that VSync and that the game's frame rate
limit held back (the rest: neither was set), and the average `main_thread_ms`,
`render_thread_ms` and `gpu_ms`, see [What limits the frame](#what-limits-the-frame);
`null` if Unity gave no times), `frame_times` (how the frame times are spread: `total`
since the last Reset and `delta` over the delta's frames, then `raid_total` and
`raid_delta` for those of these frames that lay in a running raid, each with `frames`, `p50_ms`, `p95_ms`,
`p99_ms`, `p999_ms`, `max_ms` and `over_33ms` / `over_50ms` / `over_100ms` — the number of
frames that took more than 33, 50 or 100 ms; see below), `mods` (one entry per mod, see below), `spikes` (the last 200 entries of
the spike log, each with `frame` and `seconds` — what `measurement.frames` and
`measurement.seconds` stood at when it happened, which tells the spikes between two
exports from the others —, its `frame_ms`, `in_raid` — whether the frame lay in a running raid, as `raid_frames` counts them; `null` if the game could not be asked —, its `gc` flag — a collection of the game's heap ended in it —, `mods_gc_ms` (cleaning up the
mods' heap, at most), `mods_gc_gen` (the oldest generation that clean-up reached, 0 to
2, `null` without one) and `mods_gc_background` (for generation 2: whether .NET did it
beside the mod code instead of stopping it; `null` otherwise), `jit_ms` and `game_gc_ms`, the `main_thread_ms`,
`render_thread_ms` and `gpu_ms` each was busy with it (`null` for a spike in the last
few frames before the export, `gpu_ms` also where Unity gave no time), and its top contributors under `top` — the
mods that took most of the frame, which is their own time on the main thread: each with
`mod`, `ms_main_thread`, that time, and `ms`, the mod's own time in that frame on every
thread (work on other threads runs beside the frame, and a call there is booked whole
into the frame it ends in); every contributor also carries the `method` of the mod that
took most of the frame, with `method_ms_main_thread` and `method_ms` the same two ways,
both as own time; the web window shows the latest 20 with their main-thread times; `time` is the clock time as the window shows it, `time_iso` the same
with date and milliseconds, to find the spike in `LogOutput.log`; `stages` splits
the spike's `frame_ms` by Unity player-loop phase: `early_update_ms`,
`fixed_update_ms`, `pre_update_ms`, `update_ms`, `pre_late_update_ms`,
`post_late_update_ms` and `other_ms`, the rest of the frame time; `null` when the
profiler could not time every phase of that frame, see
[Known limitations](#known-limitations)), `growing` (one
entry per row currently marked, with `mod`, `method`, `from_per_frame`,
`to_per_frame` and `measured_minutes`), `patch_failures` (mod, method and reason
for the first 200 methods Harmony could not wrap), `not_measurable` (the same three
for the first 200 methods no timer can be put on; `measurement` has both counts in
full), `transpilers` (every transpiler and IL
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
counts are exact. `p999_ms` is the time one frame in a thousand exceeds; with fewer
than a thousand frames it is `max_ms`. `total` and `delta` count the menu, the hideout
and the loading screens as well, as far as they were measured; one frame of a raid load
can take several seconds and then sets `max_ms`. `raid_total` and `raid_delta` leave
those out: they count the frames `raid_frames` counts, so they are the ones to judge
stutter in a raid by, and `null` if the game could not be asked.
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
the rows that have a delta; `null` when none of the mod's rows has one),
`exceptions` / `exceptions_delta` (calls that ended in an exception, the same
two ways), and `alloc_bytes` / `alloc_bytes_delta` (what its methods allocated).
These sums take each row with the measured methods it calls, like the CSV columns
they come from. The mod's own time and memory are in `self_ms`, `self_ms_per_frame`,
`self_ms_delta`, `self_ms_per_frame_delta`, `alloc_self_bytes` and
`alloc_self_bytes_delta`, added up over all of its rows, the nested ones included:
these are the numbers the windows show, and they add up over all mods.
`self_ms_off_thread` and `self_ms_off_thread_delta` are the part of `self_ms` and
`self_ms_delta` that ran on other threads: beside the frame, so it did not lengthen
one. The
window's own averages and peaks are not in it: they cover the last 150 frames
only and would not match an interval of any other length.

### The row key and delta semantics

A row's key is `(mod, method_token)`, not `method_token` alone — the token is
only unique within its own assembly. It stays the same for as long as the mod's
DLL is the same build; a rebuilt mod numbers its methods anew.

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

**With an AI agent.** [AGENT_GUIDE.md](AGENT_GUIDE.md) — in the mod's folder,
`BepInEx/plugins/maschine-ModProfiler/` — tells an AI agent how to run a capture, how
to check that it covers the time that was asked for, and which fields answer which
question. What follows here is the reference it builds on. A request you can give your
agent while you are in the raid:

> Read `BepInEx/plugins/maschine-ModProfiler/AGENT_GUIDE.md` and follow it. Measure
> five minutes of the raid I am in. Which mods take the most CPU time, which allocate
> the most memory, and what could explain the stutters? Check the measurement, and put
> back the settings you changed.

An agent that can only read files will ask you to switch the capture on and off in the
F12 menu.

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
  of that first export follow a moment later. If the scan or the export cannot
  be started, the log says `headless capture could not start - ...` instead and
  nothing is measured; switching the setting off and on again tries once more.
  If only writing the first export fails, the log says `CSV export failed: ...`
  after the `running` line, and the capture runs without a baseline of its own.
- **While it runs.** Either window can be opened and closed; neither ends the
  capture or clears anything. **Pause** is disabled, because it could not stop a
  capture. **Rescan** works as usual. **Reset** works too, but it starts the
  counters over in the middle of the series (see below) and says so in the log:
  `counters reset while a headless capture is running - ...`.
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
  for the collectors. Rendering, culling and physics outside those curated methods
  stay invisible. If everything is green here but FPS still drop, it can still be such
  a mod or the base game — compare with the mod on/off, or use the SimpleMonoProfiler
  from [BepInEx.Debug](https://github.com/BepInEx/BepInEx.Debug).
- **A garbage collection lengthens whichever sample happens to be running** when it
  fires — which method's stopwatch absorbs the pause is essentially random, so an
  occasional max outlier can be the collector misattributed to an unrelated method. A
  spike that says **mods' GC** next to a mod is such a case. The figure is the length of
  the whole clean-up and thus an upper bound: a thread that is not in mod code at that
  moment goes on until it gets there.
- **Compiling mod code** (JIT) is likewise counted in the row of the method that runs
  for the first time, and named on the spike. It is over after the first minutes.
- **The calibration floor is a per-call lower bound, not a per-frame budget.** It is
  paid once per measured call, those of the `EFT (vanilla)` rows included, and some of
  those run once per living bot or player and frame. A frame with active combat and
  several bots therefore pays it many times over, with no automatic correction applied
  for it.
- **The profiler has no row of its own.** What its window costs is in the frame time, in
  the main thread's busy time and in the allocation rates of the header, but in no mod's
  number. The built-in overlay costs more than the web window, which draws outside the
  game: for a close measurement use the web window or a
  [headless capture](#headless-capture).
- **An exception inside a measured game method** (the `EFT (vanilla)` rows) is logged
  there and goes no further. For Unity's messages that is what the engine does anyway;
  for the nested rows it means the game method above goes on instead of being left as
  well. Every patch on a game method has this effect on SPT 5.0, whoever applies it.
- **Own time has two blind spots.** A row is shown without the measured calls inside
  it, but each of those calls leaves a small fixed cost in the caller (part of the
  *detour* described below), which adds up in a method that makes thousands of them
  per frame. And only calls on the same thread are taken off: a
  method that waits for measured work on another thread keeps its waiting time, and
  that work is counted once more in its own row.
- **`incl.` counts a method that calls itself at every level**, so for such a method it
  is larger than the time that really passed. The own time is not affected.
- **Coroutine and async rows** measure only the code between two `yield`/`await`
  points — never the waiting itself. A row with very few calls and a large
  `max_ms_in_frame` (see [CSV export](#csv-export) above) is therefore a genuine
  single-frame stall, not a multi-frame wait — and the profiler cannot tell that
  stall apart from a blocking wait on the main thread (`Task.Wait()`, `.Result` on
  an unfinished task); both freeze the frame the same way. Such rows are usually
  flagged `rare-heavy`.
- **Off-thread work** (async continuations, worker threads) is counted separately
  per row — `off_thread_calls` and `off_thread_ms` in the CSV export — and excluded
  from `max_ms_in_frame`, from **max ms** and **% frame** in the windows and from the
  choice of a spike's contributors, so a worker-thread call that runs for several
  seconds across many frames does not look like a single frame's stall. A mod's
  average and its `self_ms` do contain it; `self_ms_off_thread` per mod in the sidecar
  says how much of it that is.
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
  `post_late_update_ms`. A spike has `stages: null`
  when a phase did not run between its marks in that frame — the first frame after
  measuring starts, or a frame in which the marks were missing — and in every frame
  while `frame_start_drain` is false (`stage_marks` then reads `no_frame_start`, or
  `missing` / `gave_up` if the marks are gone as well). If
  another mod keeps resetting the player loop the profiler stops putting the marks
  back, logs it once, and `stage_marks` reads `gave_up`. The marks cost a fixed amount per frame, not per
  call; the log line at each scan gives its managed part in µs, and it is not part of
  the per-call calibration numbers.
- **What ran before the first scan is not counted.** `Awake`, `Start` and `OnEnable`
  are measured like every other Unity message, but only from the first activation on:
  for a component that already existed then, they are over. A mod's own start-up — its
  plugin's `Load` — is never measured. To see what a mod does at raid start, open the
  profiler before the raid.
- **Delegates** are found at a scan, and only those a mod has handed to the game by
  then. A handler registered later has no row until the next Rescan, and its time
  stays in whatever measured code calls it, or in no row at all.
- **Not every way into a mod has a row.** Besides patches, Unity's messages,
  coroutines, delegates and overrides, the game or another mod can call a mod through
  an interface the mod implements, or through a property it replaces. Such code has
  no row: its time stays in whatever measured code calls it, or in no row at all. The
  same goes for an override that returns a narrower type than the method it replaces,
  which is not recognised as one. And the row of a method that returns a list it
  hands out item by item (`yield return`) times the making of that list, not its
  items.
- The **instrumentation persists until the game is restarted**: even with the window
  closed or paused, all captured methods keep their (small) Harmony detour;
  only the timing itself is skipped. For before/after measurements of other mods,
  restart once without opening the profiler.
- **Patch failures** (the amber counter in the header) are methods Harmony could not
  wrap. The originals are untouched, but their cost is
  invisible here, so such a mod looks cheaper than it is. In the web window the
  counter is clickable and lists mod, method and Harmony's reason; the CSV export's
  sidecar carries the same list under `patch_failures`, plus the count, for offline
  reports. One case has a reason of its own: a coroutine or async method that is an
  endless loop around a `try` block ends inside a `catch` or `finally`, which Harmony
  cannot wrap.
- **Generic code is not measured.** Harmony cannot patch a generic method or a method
  of a generic type reliably, so the profiler leaves them alone. They are counted next
  to the patch failures (`9 not measurable`), listed with them in the web window and in
  the sidecar under `not_measurable`, and their cost stays in the measured code that
  calls them, or in no row.
- A very small method may have been compiled into its caller before the profiler could
  prevent it — the stopwatch is then never reached, so it shows up with 0 calls, not a
  low time. The CSV export flags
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
  do not throw pay only a few nanoseconds more for this.
- Every measured call carries a small fixed cost, and how large it is depends on the
  machine it runs on. At every scan the profiler measures it for itself instead of
  assuming a number: the **floor** (the share of that cost landing inside the measured
  value, so no row can read below it) and the **detour** (the total extra cost of an
  instrumented call, paid by the game around it and only entering a row when it wraps
  other measured calls). Both are lower bounds — one probe method called in a tight
  loop is the best case, which a real frame spread over hundreds of instrumented
  methods is not. The numbers are written to the log once per scan and to the CSV sidecar as
  `measurement.overhead_floor_us_per_call` / `overhead_detour_us_per_call` (see
  [CSV export](#csv-export) above); the web window grays out a
  `µs/Call` within twice the floor where the row has at least 50 calls per frame.
- **The growth marker** cannot see a leak hidden inside a population that swings by
  several instances — an ordinary loss can mask the climb. Components that are
  disabled instead of destroyed are invisible to it, since Unity stops calling their
  `Update`. And a population that genuinely follows bots or players nearby can be
  marked while it climbs; it clears again once the count falls back.

## Requirements and compatibility

- **SPT 5.0**, single player. Client-side only, no server component. This version does
  not run on SPT 4.1: use version 1.5.0 there. Settings and the config file carry over.
- **Optional:** [Anvil-WebOverlay](https://github.com/maschine34675/WebOverlay) 1.15.0
  or newer for the web window. Without it — or with an older version, which is
  reported in the log — the built-in IMGUI overlay is used instead. The web window
  additionally needs the Microsoft WebView2 runtime, which current Windows 10 and 11
  installations already include, and borderless windowed or windowed mode; in exclusive
  fullscreen the built-in overlay takes over.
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
| `Profiling/MonoBehaviours` | on | Measure the methods Unity calls on the mods' components: `Update`/`FixedUpdate`/`LateUpdate`/`OnGUI`, `Awake`/`Start`/`OnEnable`/`OnDisable`/`OnDestroy`, and the render, physics and UI event messages. |
| `Profiling/CoroutinesAndAsync` | on | Measure coroutine and async state machine steps. |
| `Profiling/Delegates` | on | Measure the methods mods have handed to the game as delegates, such as event handlers and callbacks. |
| `Profiling/Overrides` | on | Measure the methods of mods that replace a method of the game, of Unity or of another mod and are called through it, such as the layers and actions of a bot mod built on BigBrain. |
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
dotnet build Spt50/ModProfiler50.csproj -c Release
```

This writes the zip to `dist/`, named for the SPT version. The project gets its
references from NuGet, except two DLLs of an SPT 5.0 install with Anvil-WebOverlay: it
looks for that install in a folder named `SPT50` next to the SPT folder whose
`Development` folder holds the checkout (`-p:SPT50Path=...` for another place), and
copies nothing there unless told to with `-p:Deploy50=true`.

The web window is compiled against `Anvil-WebOverlay.dll`; it stays optional at
runtime.

## License and credits

MIT, see [LICENSE](LICENSE). The approach — wrapping other mods' Harmony patches with
a stopwatch instead of profiling the engine — is taken from **Dubs Performance
Analyzer** for RimWorld; no code is shared with it. For what this profiler cannot see,
the **SimpleMonoProfiler** from [BepInEx.Debug](https://github.com/BepInEx/BepInEx.Debug)
is the complement.
