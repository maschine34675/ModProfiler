# Changelog

## [2.1.0]

### Forge version notes

- **New: the code of bot mods is measured.** A method of a mod that replaces one of the
  game, of Unity or of another mod, and is called through it, now has a row (`[O]` in
  the table): the layers and actions of a bot mod built on BigBrain, or an operation of
  the player's hands that a mod adds. Until now the time of such a method counted for
  the measured method around it, or nowhere. For a bot mod that was the game's own bot
  rows under `EFT (vanilla)`: the mod looked cheaper than it is, and the game more
  expensive. Measure such a mod again with this version, and do not compare its
  numbers, those of BigBrain or those of `EFT (vanilla)` with an older measurement. The
  new setting `Profiling/Overrides` switches these rows off.
- **Changed: a spike names the mods that held up its frame.** The mods and methods
  listed for a spike are now those with the most time on the main thread. Work on
  other threads runs beside the frame, and a long download or file write no longer
  heads the list of the spike it happened to end in. `Max ms` and `% Frame` in the
  table follow the same rule, and a method that ran on other threads says how much of
  its average that was.
- **Fixed:** a method that hands out the items of a list one by one (`yield return` in
  a method that returns `IEnumerable`) was measured as a coroutine, with a timer on
  every item. These rows are gone, and such a loop is no longer slowed down while the
  profiler measures.
- **New: what all mods together take of the frame.** The header's sum used to hold
  the game's own measured methods as well. It is now `mods Σ`, the measured code of
  all mods per frame with its share of the frame time. The game's methods keep their
  line in the table, `EFT (vanilla)`.
- **Changed: the window opens before the first scan.** The first press of the hotkey
  froze the game for a few seconds with nothing to see. Now the window comes up first
  and says that the game is about to stand still.
- The profiler says when a Rescan is due: when mods have put on patches that no scan
  has looked at, and in a raid until one scan has run in a raid.
- **Fixed:** when the web window failed, for example without the WebView2 runtime or
  when its browser process died, the hotkey could do nothing until the game was
  restarted. The built-in window now takes over on the next press.
- The export names the map of each raid, says for every spike whether it lay in a
  raid, and counts all spikes, not only the 200 it lists. It has the frame times of the
  raid alone, without the menu and the loading screens, and the least RAM that was
  available.
- Works on SPT 5.0.0 and 5.0.1.

### Added

- Rows for overrides (`category` `Override`, `kind` `Override`, named
  `Class.Method (override)`): every method of a mod that replaces a virtual method
  declared in another assembly. The CSV's `target` column names the replaced method,
  such as `CustomLayer.IsActive`. Left out are methods that replace one of .NET, of
  the mod loader or of the libraries patches are written with, methods that implement
  an interface, and property accessors. An override that returns a narrower type than
  the method it replaces is not recognised as one. An override in generic code is
  listed under `not_measurable`. Like the other ways into a mod, these methods are
  kept from being compiled into their caller when the game starts.
- Sidecar, all as new fields (`format` stays 3):
  - `measurement.raids`: the raids the counted frames lay in, the last 20 since the
    Reset, each with `map`, `first_frame` and `frames`.
  - `spikes[].in_raid`: whether the spike's frame lay in a running raid.
  - `measurement.spike_count` and `delta.spike_count`: every spike, where `spikes`
    keeps the last 200.
  - `ms_main_thread` and `method_ms_main_thread` for each contributor of a spike.
  - `self_ms_off_thread` and `self_ms_off_thread_delta` per mod: the part of its own
    time that ran on other threads.
  - `frame_times.raid_total` and `frame_times.raid_delta`: the frame times of the
    frames in a running raid alone.
  - `p999_ms` in every block of `frame_times`: the time one frame in a thousand
    exceeds.
  - `measurement.raid_spike_count` and `delta.raid_spike_count`: the spikes that lay
    in a running raid.
  - `measurement.mods_self_ms_main_thread` and `mods_self_ms_off_thread`: the own time
    of all rows without those of `EFT (vanilla)`.
  - `measurement.patched_since_scan`: how many patch methods of mods (Harmony
    prefixes, postfixes and finalizers) are in use that no scan has looked at.
  - `measurement.scanned_in_raid`: whether any scan since the game started ran in a
    running raid.
  - `measurement.system_ram_available_min_mb` and `system_commit_available_min_mb`:
    the least of each since the Reset.
- Both windows say how many patch methods of mods are in use that no scan has looked
  at, and that so have no rows yet: the web window on its Rescan button, the built-in
  window in its header. In a raid they ask for a Rescan until one scan has run in a
  raid, since mods hook much of their raid code up only when a raid begins.
- The web window dims the spike lines of frames outside a raid.

### Changed

- A spike's contributors are picked and ranked by their own time on the main thread,
  and so is the method named for each. `ms` and `method_ms` keep their meaning, the
  time on every thread; a mod that only worked on other threads in that frame is no
  longer listed.
- `Max ms` in both windows is the most a mod or method took of one frame on the main
  thread, and `% Frame` is the main thread's share. The average still contains the
  time on other threads; the web window names that part in the tooltip of a mod's
  average and at the end of a method's row, the built-in window on a line under the
  method.
- The header's `measured Σ` is now `mods Σ` with its share of the frame time. The
  rows of `EFT (vanilla)` are no longer in it.
- The first scan after the game started runs once the window is on screen, a moment
  after the press of the hotkey, and the window says so beforehand. A headless capture
  scans as before.

### Fixed

- The state machine the compiler makes of a method that returns `IEnumerable` is no
  longer taken for a coroutine. A coroutine returns `IEnumerator`.
- A web window that reported a failure after it had been asked for, be it while it
  started or later, left the hotkey with the web window, which was gone: the key did
  nothing until the game was restarted. The built-in window now gets it, as the log
  line of the failure has always said.

## [2.0.1]

### Forge version notes

- **Fixed for SPT 5.0.1:** the methods a mod hands to the game as event handlers or
  callbacks (`[D]` in the table) are measured again. With version 2.0.0 these rows are
  missing on SPT 5.0.1, and the log has one warning about it. Their time then counts
  for whatever measured method calls them, or nowhere, so a mod that uses them looks
  cheaper than it is. Measure such a mod again with this version.
- Works on SPT 5.0.0 and 5.0.1.

### Fixed

- The library that connects mods to the game (Il2CppInterop) keeps the delegates it has
  converted in a different form since SPT 5.0.1, and the scan no longer recognised its
  tables. It now reads only which methods are in them.

## [2.0.0]

### Forge version notes

- For SPT 5.0. On SPT 4.1 stay on version 1.5.0.
- **New: memory per mod.** The table has a column `KB/F`: how much each mod allocates
  per frame. On SPT 5.0 all mods share one .NET heap, and cleaning it up stops the
  frame, typically for 10 ms and more. Now you can see who fills it.
- **New: every row shows its own time.** A method's numbers no longer contain the
  measured methods it calls, so nothing is counted twice: the rows add up to the mod,
  and the mods to the `measured Σ` in the header plus what it shows in brackets for
  other threads. A mod that patches a method of
  another mod, or of the game's own rows, no longer inflates that row. The time with
  the calls inside is still shown, as `incl.` on the method's row.
- **New: more of a mod's code is measured.** `Awake`, `Start`, `OnEnable`, `OnDisable`,
  `OnDestroy` and Unity's render, physics and UI event messages now have rows, and so
  do the methods a mod hands to the game as event handlers or callbacks (`[D]` in the
  table). For handlers a mod registers later, press Rescan once in the raid. The new
  setting `Profiling/Delegates` switches the latter off.
- **New: what limits the frame.** The header says whether your main thread, the render
  thread, the graphics card or a cap decides how long most frames take, and names the
  cap where it can: VSync or the game's frame rate limit. A mod only costs FPS while
  the main thread is the limit.
- **New: what a spike was.** Each spike now also says how much of it went into cleaning
  up the mods' heap and what kind of clean-up that was, into compiling mod code for the
  first time and into the game's own garbage collector, and whether the graphics card
  held the frame up.
- **New: a guide for AI agents.** `AGENT_GUIDE.md` in the mod's folder tells an AI
  assistant how to measure a stretch of your raid without the window, how to check the
  measurement and how to read it. The README has a request to copy.
- The counter of methods that could not be measured now also names generic code, which
  no timer can be put on, and lists it with the patch failures.
- The header shows two heaps, the game's and that of the mods. On SPT 5.0 these are
  separate.
- The `EFT (vanilla)` rows are different ones from those of the SPT 4.1 version, because
  the game is compiled differently. Do not compare the two.
- The web window needs Anvil-WebOverlay 1.15.0 or newer. In exclusive fullscreen, where
  no other window can show, the built-in one takes over.
- The CSV has ten new columns before `flags`: `alloc_bytes` and its variants, and
  `self_ms`, `alloc_self_bytes` and their variants for the own time and memory
  (`csv_format` is now 4). The existing columns such as `total_ms` still contain the
  measured methods a row calls. Scripts that read the CSV should look columns up by
  name, not by position, and add up `self_ms` where they want a sum.
- The sidecar's `format` is now 3: the times of a spike's contributors are own times.

### Added

- A build for **SPT 5.0** (`Spt50/ModProfiler50.csproj`), from the same sources as the
  SPT 4.1 one.
- Allocations per method and mod (SPT 5.0), counted to the byte on every thread by the
  same timers: column `KB/F` in both windows, `alloc_bytes`, `alloc_bytes_per_frame`,
  `alloc_bytes_per_call` and `alloc_bytes_delta` in the CSV, `alloc_bytes` and
  `alloc_bytes_delta` per mod in the sidecar. An expanded mod always lists the method
  that allocates most, however fast it is.
- Own time and memory per method and mod (SPT 5.0): every number in both windows, the
  header's `measured Σ` with the part on other threads next to it, `incl.` on a method
  that calls other measured methods, `self_ms`, `self_ms_per_frame`, `self_ms_delta`,
  `self_ms_per_frame_delta`, `alloc_self_bytes` and `alloc_self_bytes_delta` in the CSV
  and per mod in the sidecar, and `self_ms_main_thread` / `self_ms_off_thread` under
  `measurement`.
- Rows for more of Unity's messages (`Awake`, `Start`, `OnEnable`, `OnDisable`,
  `OnDestroy`, `OnApplicationQuit`, and the render, physics, mouse and UI event
  messages), told by name and parameters, and for the methods mods have handed to the
  game as delegates (category `Delegate`, setting `Profiling/Delegates`).
- What limits the frame (SPT 5.0), from Unity's own frame timing: a header line in both
  windows, `frame_limit` in the sidecar, and `main_thread_ms`, `render_thread_ms` and
  `gpu_ms` per spike. A cap is named VSync, frame rate limit or frame rate cap from
  what Unity has switched on (`frame_cap_vsync`, `frame_cap_fps_limit`).
- What the runtimes took of a spike (SPT 5.0): `mods_gc_ms`, `jit_ms` and `game_gc_ms`
  per spike, and for the first two also the total and the most in one frame since the
  last Reset (`mods_gc_pause_ms_since_reset`, `mods_gc_pause_max_ms_in_frame`,
  `jit_ms_since_reset`, `jit_max_ms_in_frame`). The generation a clean-up of the mods'
  heap reached, and whether a full one ran in the background: `mods_gc_gen` and
  `mods_gc_background` per spike.
- The mods' own heap (SPT 5.0) in both headers and in the sidecar: `mods_heap_mb`,
  `mods_alloc_mb_s`, `mods_gc_collections_since_reset`, `mods_gc_gen1_since_reset`,
  `mods_gc_gen2_since_reset`, `mods_gc_mode`. Everything that heap took, measured code
  or not, as `mods_alloc_bytes_since_reset` under `measurement` and `mods_alloc_bytes`
  under `delta`: the whole that the rows' `alloc_` columns are a part of.
- `raid_frames` under `measurement` and `delta` in the sidecar: how many of the frames
  lay in a running raid, from the start of the raid's clock until its world is
  unloaded.
- Generic methods and methods of generic types, which Harmony cannot patch reliably,
  are counted and listed as not measurable: next to the patch failures in both
  headers, in the web window's list, and as `measurement.not_measurable` and
  `not_measurable` in the sidecar.
- A coroutine or async method that is an endless loop around a `try` block is refused
  with a reason that says so.
- The built-in window takes over while the game runs in exclusive fullscreen, and hands
  the hotkey back afterwards (SPT 5.0).
- `AGENT_GUIDE.md`, shipped in the SPT 5.0 package next to the README: the procedure
  for an AI agent that measures with a headless capture — who can switch it, the
  standard run, the checks on the pair of start and stop export, the fields that answer
  which question, several exports in one capture, comparing two runs, and files of
  older versions.

### Changed

- On SPT 5.0 every timer is a patch class of its own, as SPT requires there, and a timed
  call produces no garbage.
- On SPT 5.0 the profiler keeps the Unity messages, coroutine steps and patches of all
  mods from being compiled into their callers when the game starts; otherwise many of
  them would show 0 calls. This happens at every start and takes about a hundredth of a
  second.
- The `EFT (vanilla)` rows on SPT 5.0: thirteen instead of seven, eight of which run
  inside one of the other five. An exception inside one of these methods is logged there
  and goes no further, as with any patch on a game method on SPT 5.0.
- The first activation on SPT 5.0 takes about three seconds.
- The built-in window keeps its texts between two refreshes instead of building them
  anew for every frame, so it takes less time and produces far less garbage while open.
- `csv_format` is 4, the sidecar's `format` 3.
- The setting `Profiling/MonoBehaviours` now covers all of Unity's messages it measures,
  not only the four per-frame ones.
- The start-up line about memory names the game's heap and that of the mods apart.
- The zips a build writes are named for their SPT version, `-SPT4.1` and `-SPT5.0`, and
  lie in `dist/`.

### Fixed

- A method Harmony refuses counted as another patch failure with every Rescan.

## [1.5.0]

### Forge version notes

- The profiler now also counts calls that end in an exception. A mod whose code
  throws over and over used to look idle in the table; it is now measured and
  flagged with a ⚠ marker (`!` in the IMGUI overlay). The web window gives the count
  in a tooltip, the IMGUI overlay on a line under the method.
- New setting `CSV/ExportLabel`: a short text such as "without mod X" that every
  export carries, so you can tell your test runs apart later.
- The export now also lists your loaded plugins with their versions, so a bug
  report needs nothing else to say which mods were running.
- The GC & heap line now also shows how much memory the whole game uses and how
  much RAM your PC has left. The heap shown so far is only a small part of the
  game's memory. Every export also records how much more memory Windows will let
  the game take; when that runs low, the game can no longer get memory.
- Every export now says how often the game stuttered: how many frames took longer
  than 33, 50 and 100 ms, the longest frame, and the frame time that 50, 95 and
  99 percent of the frames stayed under, both since the last Reset and since the
  previous export.
- Each spike now also says which part of the frame took the time: the web window
  names the slowest part of Unity's frame (for example `Update`) right after the
  frame time, and the export lists all of them. A spike where no mod stands out
  then still shows whether the time went into game logic, physics or rendering.
- The spike log is easier to read: each line only names mods that took at least
  5 ms or a tenth of the frame, and only the first one with its method. Hover a
  line for the full list; the export carries the same.
- The CSV has two new columns, `exceptions` and `exceptions_delta`, before `flags`
  (`csv_format` is now 3). Scripts that read the CSV should look columns up by
  name, not by position.
- The `EFT (vanilla)` rows now also include other mods' finalizers on those
  methods, so compare them with numbers from earlier versions with care.

### Added

- Per-row exception counts: the CSV has new `exceptions` and `exceptions_delta`
  columns and an `exceptions` flag, the sidecar's `mods` entries carry
  `exceptions` and `exceptions_delta`, and both windows mark affected mods and
  methods. A throwing method is listed under its mod even when it is too cheap
  for the top entries.
- The calibration log line also says how much of the per-call cost comes from
  counting exceptions.
- Sidecar: `transpilers` (every transpiler and IL manipulator of a profiled mod,
  with the method it changes) and `shared_targets` (methods several profiled mods
  patch), both from the last scan of Harmony patches; `plugins` (GUID, name,
  version); `settings_changed` (this profiler's settings that differ from their
  defaults); `export.label`; `machine.batchmode` and `machine.graphics_null`;
  `spikes[].time_iso` (date and milliseconds). A scan that finds transpilers or
  shared methods logs how many.
- `CSV/ExportLabel` setting.
- Process and machine memory: both windows show the game's committed memory and
  the available RAM, read once a second; the sidecar's `measurement` adds
  `process_private_mb`, `process_private_peak_mb`, `process_working_set_mb`,
  `system_ram_available_mb`, `system_commit_available_mb`, `mono_heap_mb` and
  `unity_reserved_mb`. One log line at startup gives all of them.
- Sidecar `frame_times` with `total` (since Reset) and `delta` (since the previous
  export): `frames`, `p50_ms`, `p95_ms`, `p99_ms`, `max_ms`, `over_33ms`,
  `over_50ms`, `over_100ms`.
- Spike stages: `spikes[].stages` in the sidecar splits each spike's frame time by
  Unity player-loop phase (`early_update_ms`, `fixed_update_ms`, `pre_update_ms`,
  `update_ms`, `pre_late_update_ms`, `post_late_update_ms`, `other_ms`), or is
  `null` when not every phase was timed (always while `frame_start_drain` is
  false); `measurement.stage_marks` says whether the phase marks are in place. The
  scan logs what the marks cost per frame.
- All sidecar additions are additive; the sidecar `format` stays 2.
- A test project that pins the Harmony behaviour the timers rely on
  (`tests/HarmonySemantics.Tests`).

### Changed

- The web window's spike line shows the time, the frame time, the largest
  player-loop phase, the GC mark and only the mods with at least 5 ms or 10 % of
  the frame time, the first with its method shortened to class and method; its
  tooltip lists every phase and all top contributors with their full method names.
- The timers stop in a Harmony finalizer instead of a postfix, so calls that
  throw are counted and timed. Their time includes the throw. While the profiler
  is installed a throwing call is a little slower (on the test machine about a
  microsecond per measured method the exception passes, in the calling method's
  row); another mod's patch that swallows or replaces the exception decides what is
  counted, and a call that another mod's patch makes throw before the profiler's
  timer starts is not seen. README, Known limitations, has the details.
- `csv_format` is now 3: the two exception columns come before `flags`.
- The `EFT (vanilla)` rows now also include other mods' finalizers on those
  methods, so their numbers are not directly comparable with earlier versions.

## [1.4.0]

### Forge version notes

- Automated test runs can now measure without opening the profiler window: the
  new advanced setting `Capture/Headless` starts and ends a capture, and a
  script reads the results from the export files. Nothing changes for you if
  you never touch it.
- The export's sidecar file now has one entry per mod, so a per-mod total no
  longer means adding up the CSV by hand.

### Added

- `Capture/Headless` (advanced, default off): measures without either window
  from the moment it is switched on until it is switched off. Switching it on
  scans all mod code first (a Rescan if a scan has run before), writes an
  export with `trigger` `headless-start` and logs `headless capture running:
  ...`; switching it off writes one with `trigger` `headless-stop` and logs
  `headless capture stopped: final export <path>` once its files exist (or,
  as an error, `headless capture ended without a final export ...`).
  `CSV/AutoExportIntervalSeconds` adds exports in between, the first a full
  interval after the start. The windows can be opened and closed meanwhile
  without ending the capture. The setting applies to the running game only:
  a value still on when the game starts is switched back off, with a log
  line.
- A pointer file `exports/latest-<machine>.json`, written only for the exports
  of a headless capture: a copy of the newest sidecar under a fixed name,
  replaced as a whole. A file held open by something else is waited for
  briefly; a failure to replace it is logged as a warning and never fails the
  export.
- Sidecar: `mods` (per mod that has rows: `name`, `methods`, `methods_new`, `calls`,
  `total_ms`, `ms_per_frame`, `calls_per_frame`, and the four `*_delta` values
  since the previous export — the CSV's rows of that mod added up, rows flagged
  `nested` left out), `export.dir` (the session folder) and
  `measurement.headless`. All additive; `format` stays 2.
- The `instrumented N methods ...` log line now ends with how long the scan
  took.
- A test project (`tests/ModProfiler.Tests`) for the parts that need neither
  Unity nor the game: what keeps the profiler measuring, when a headless
  capture starts and stops, and the pointer file.

### Changed

- **Pause** is disabled in both windows while a headless capture is running,
  and the header says that one is.
- Opening a window while the profiler is already measuring (only possible
  during a headless capture) no longer clears the sliding window.

## [1.3.0]

### Forge version notes

- A new **GC & heap panel**, in both UIs' headers and in the CSV sidecar,
  answers "is this heap growth a leak, or did the game just switch its
  garbage collector off" — EFT turns the collector off for the whole raid
  on machines with 25 GB of RAM or more, and once it is off the heap
  number only ever grows. The panel shows the collector's live on/off
  state (it follows a mid-raid switch, e.g. by ArenaMode, on the very
  next sample), the managed heap size and its peak since the last Reset,
  and the allocation rate.
- A new curated **`EFT (vanilla)`** row measures seven of the game's own
  per-frame methods next to your mods — world tick (both of the
  engine's alternating per-frame call trees), bot AI, player update,
  ballistics, the interaction prompt — answering "is this stutter my
  mod, or the base game itself". Honestly labeled: it includes any mod
  Harmony patch attached directly to the same method, and two of the
  seven rows (`Player.ComplexUpdate`, `BallisticsCalculator.ManualUpdate`)
  are flagged as already counted inside one of the other five top-level
  rows (`ComplexUpdate` under whichever of the two world-tick trees
  produced the call, `ManualUpdate` under `DoWorldTick`) rather than
  silently summed into an inflated total.

### Added

- GC mode (on/off, read live every frame), managed heap size, its peak
  since the last Reset, and the allocation rate (MB/s, averaged over the
  last 150 frames) on a header line of their own in both UIs and in the
  CSV sidecar's `measurement` object (`gc_mode_enabled`, `heap_mb`,
  `heap_peak_mb_since_reset`, `alloc_mb_s`, `alloc_source`). The rate's
  source is chosen once at startup: the per-thread allocation counter
  where the runtime supports it, otherwise - and that is the case on
  EFT, whose Boehm collector reports 0 for that counter - per-frame
  deltas of the heap size, marked "(heap delta)" in both UIs and
  `heap-delta` in the sidecar: exact while the collector is off, a lower
  bound while it is on. Only if neither can be read do both UIs show
  `n/a` and the sidecar write `alloc_mb_s` as JSON `null`, never a
  silently wrong `0`. A GC mode change is logged once, at most every 5
  seconds.
- An `EFT (vanilla)` mod row: `GameWorld.DoWorldTick`,
  `GameWorld.DoOtherWorldTick`, `AICoreController.Update`,
  `BotOwner.UpdateManual` and `InteractionButtonsContainer.Update` are
  five independent per-frame loops, summed as the row's own total;
  `Player.ComplexUpdate` and `BallisticsCalculator.ManualUpdate` are
  measured too, but each is fully covered by those rows (`ComplexUpdate`
  by `DoWorldTick`'s own tick or the sibling `DoOtherWorldTick` call tree
  the engine also reaches it from, `ManualUpdate` by `DoWorldTick`'s
  `BallisticsTick`) and so do not add to that total. `DoOtherWorldTick`
  exists specifically so that coverage is complete — without it, half of
  `ComplexUpdate`'s real cost would be silently dropped from the vanilla
  total instead of counted once. There is no per-player ballistics row:
  SPT never creates the online client's `ClientFirearmController`, and
  the hands controllers it does run inherit an empty `BallisticUpdate`.
  New `EFT` category value and `nested` flag value in the CSV export. A
  script that sums `total_ms` across all CSV rows should exclude rows
  flagged `nested` to avoid counting that time twice.
- `Profiling/VanillaEngineMethods` config entry (default on) turns the
  `EFT (vanilla)` bucket off.
- A one-time log warning, once a raid has been measured for a minute
  (time in the menu and the hideout does not count), for any curated
  `EFT (vanilla)` method that has recorded no calls at all — either the
  JIT inlined it before Harmony could attach the timer, or nothing in
  that raid ran it (the loot/door prompt stays idle in an Arena match,
  the bot rows in a raid without bots).

### Changed

- The web window's GC collection rate is now computed by the game, over
  the same 150-frame window as the other header numbers, instead of
  accumulated in the page from raw counter deltas, and shows a dash
  while the collector is off. The overlay window, which had no GC figure
  before, shows the same number.

## [1.2.0]

### Forge version notes

- A **growth marker** (▲) now flags a mod or method whose per-frame call count —
  its live instance count — keeps climbing for several minutes without falling
  back: an answer to a leak too cheap in milliseconds to show up anywhere else.
- CSV exports can now write themselves on a timer instead of only on a button
  press (`CSV/AutoExportIntervalSeconds`), so a long raid still leaves a trail of
  exports if you forget to click.
- The web window's spike log now names each contributor's own most expensive
  method in that frame, and marks a frame in which the garbage collector ran.
- The profiler now measures its own measurement overhead on your machine at
  every scan instead of assuming a number; the web window's µs/Call column
  greys out against that measured floor.

### Added

- `CSV/AutoExportIntervalSeconds` (display name "Auto-Export Every (s)",
  default 0 = off, values below 10 count as 10): writes a CSV/sidecar pair on
  its own every that many seconds of measured time (a closed or paused window
  does not count) into the same per-session export folder as the CSV button.
  The sidecar's `export.trigger` records `manual` or `auto`, the status line
  shows "auto-export written: `<file>`", a successful write is logged at debug
  level only, and a failing one is logged once per distinct error and retried
  after a full interval.
- Growth marker: samples every Update/LateUpdate/FixedUpdate row's calls per
  frame (FixedUpdate: per physics step) every 20 measured seconds, and marks a
  row when its lowest values keep rising, never falling — over about 4 minutes
  if the count has at least doubled, or over about 10 minutes for a smaller
  rise — holding the mark for about 3 minutes after the last reconfirmation and
  clearing it at once if a sample falls back below the confirmed floor. Survives
  closing and reopening the window; cleared by Reset. Shown as a ▲ on the mod
  and method rows in both UIs (a tooltip in the web window, a line under the
  method in the IMGUI overlay), carried in the CSV `growing` flag and the
  sidecar's `growing` list (`mod`, `method`, `from_per_frame`, `to_per_frame`,
  `measured_minutes`).
- Calibration: at every scan the profiler now measures, on the machine it runs
  on, the floor (the share of a measured call's own cost that lands inside its
  value) and the detour (the total extra cost of an instrumented call) of its
  own instrumentation. Both are lower bounds, logged once per scan, and carried
  in the sidecar as `measurement.overhead_floor_us_per_call` /
  `overhead_detour_us_per_call` (`null` if calibration failed).
- Spike log: each contributor now carries its own most expensive method in that
  frame (`method`, `method_ms` in the sidecar; shown in the web window's log
  line), and a spike entry records whether the garbage collector ran in it
  (`gc`; a green "GC" mark in the web window).
- Header (both UIs): shows the frames and time measured since the last Reset,
  and the time of the last export.

### Changed

- The web window's `µs/Call` column now greys rows against the calibrated
  measurement floor (twice the floor, or 2 µs before a scan has calibrated)
  instead of a fixed ~1 µs guess.

### Fixed

- After **Reset**, a method that runs once per frame is counted exactly once
  per measured frame again. The frame in which Reset was pressed was counted
  although part of it had already been thrown away with the old totals, so
  such a method stayed one call behind the exported `frames` for the rest of
  the session. That frame is now left out, as the frame in which measuring is
  switched on already was.

## [1.1.0]

### Forge version notes

- The CSV export explains itself now: every row carries the frames it has
  seen, so totals turn into per-frame values without guessing a denominator,
  plus deltas since the last export and flags for idle, maybe-inlined,
  off-thread and rare-heavy rows. A sidecar file next to the CSV adds
  measured seconds, the spike log and patch failures.
- Every export of one game session now lands in its own folder instead of
  piling up next to the plugin. If you have scripts reading the export: the
  files moved, `avg_ms_per_call` is now `avg_us_per_call`, and the `method`
  column lost its `(prefix -> target)` suffix in favour of a `target` column.
- The CSV button no longer waits on the write: it answers immediately, and
  the status line reports once the file is actually written, so a slow disk
  does not hold up the game.
- The spike log now names the mods that actually made a frame slow. Before,
  work that ran early in a frame was blamed on the frame before it.

### Added

- CSV export: a `frames` column per row (how many frames it has seen since
  it was instrumented — a row added by a later Rescan has seen fewer),
  `target` for the patched original method(s) of a Harmony patch
  (`;`-separated when one patch method is attached to several), `method_token`,
  `ms_per_frame` and `calls_per_frame`, `max_ms_in_frame` (main thread only),
  `off_thread_calls`/`off_thread_ms`, delta columns since the previous export
  (`calls_delta`, `total_ms_delta`, `ms_per_frame_delta`,
  `calls_per_frame_delta`, empty for new rows), a `flags` column (`idle`,
  `maybe-inlined`, `rare-heavy`, `off-thread`, `multi-target`, `new`) and a
  constant `csv_format` column.
- A `.meta.json` sidecar next to every CSV: session id, game and machine
  info, measured frames and seconds, reset and rescan counts, the last 200
  entries of the spike log, the patch-failure list with reasons, and whether
  the profiler's own timing patches are still intact (`timers_intact`).
- Exports now go into
  `BepInEx/plugins/maschine-ModProfiler/exports/<session>/`, one folder per
  game session; a second export landing in the same second gets a `_2`
  suffix instead of overwriting the first, so the files sort by name in the
  order they were written.
- Off-thread calls and time are now measured and reported per row
  (`off_thread_calls`, `off_thread_ms`) instead of only being described as a
  limitation in the README.
- The CSV button now answers "writing `<file>`..." immediately while the
  file is built and written on a background thread; the status line then
  shows "CSV written: `<path>`" once it is done. The export frame itself is
  kept out of the spike log and the frame-time window, so the export does not
  show up as a stutter of its own making.

### Changed

- `avg_ms_per_call` is replaced by `avg_us_per_call` (microseconds instead of
  milliseconds) — a script reading the old column needs a one-line change to
  the new name and unit.
- The `method` column no longer carries the `(prefix -> target)` or
  `(coroutine/async)` suffix. A Harmony patch's target method(s) now have
  their own `target` column; the coroutine/async distinction was already in
  `category`. A script matching on the old suffix needs a one-line change to
  read `target` and `category` instead.
- CSV exports move from
  `BepInEx/plugins/maschine-ModProfiler/modprofiler-<time>.csv` to
  `BepInEx/plugins/maschine-ModProfiler/exports/<session>/modprofiler-<time>.csv`
  — a script pointed at the old flat folder needs a one-line change to the
  new per-session subfolder.

### Fixed

- The spike log names the right contributors. Measurements were collected
  during the profiler's own Update but compared against the length of the
  previous frame, so everything that ran earlier in the frame - most other
  plugins among it - was blamed on the frame before. A slow frame could show
  a mod with 4 ms that had in fact taken 197 ms of it. Measurements are now
  collected at the very start of each frame, where frame length and work
  line up; if another mod removes that hook from Unity's player loop, the old
  timing takes over and the log says so.
- A measured sample that straddled Pause and Resume no longer lands as a
  false peak in the first frame after Resume.
- The frame in which a Rescan runs counts like any other frame: its samples go
  into the totals and it adds one to the frame count, so a once-per-frame
  method's calls match the exported `frames` exactly, also across rescans.
  Only its frame time stays out of the window, as before. The frame in which
  measuring is switched on is left out entirely, since only its second half
  was measured.
- The display name of a coroutine or async state machine nested inside a
  lambda no longer reads as the truncated `<Prefix`.
- The profiler's own timing patches now survive another mod calling
  Harmony's global `UnpatchAll()`: a Rescan detects the missing patches and
  reinstates them, and says so in the log.

## [1.0.1]

### Forge version notes

- Fixed: with the profiler window open you can look around again. Needs
  Anvil-WebOverlay 1.8.8 or newer for its own window; with an older library the
  built-in overlay is used instead, as before.

### Fixed

- With the profiler window open, the mouse no longer stops turning the player.
  The window covers the middle of the picture, and that is the exact point the
  game reads mouse movement from while you turn - so the movement went to the
  profiler and the player stood still, with nothing anywhere to say why. The
  mouse now reaches the game whenever the game is the window in front; press
  F11 to bring the profiler back.
- The cursor is asked for through the game's own input tree instead of being
  set directly. Writing `Cursor.visible` meant the game disagreed and set it
  back every frame, which is what made the cursor flicker; a vote in the input
  tree makes the game agree instead of being overruled.

### Changed

- Needs Anvil-WebOverlay **1.8.8** or newer for the profiler's own window,
  raised from 1.8.0 - that is the first release where the mouse fix behaves.
  This is not a break: with an older library the built-in overlay takes over,
  which is what it has always done, and the log says which case applied.
- `Diagnostics / LogInputState` is marked advanced and shows as
  **Log Input State**. It answers one kind of bug report and is of no use
  otherwise; it stays rather than being removed, because the fault it was
  written for could not be told apart from correct behaviour without it.

## [1.0.0]

### Forge version notes

- Shows live how much CPU time each installed client mod costs per frame, so you
  can find what is slowing your game down without disabling mods one by one.
- Press **F11** to open it. With the optional
  [Anvil-WebOverlay](https://sp-mod.com/mod/2879/weboverlay) library (1.8.0 or
  newer) it opens as its own window over the game, with a sortable table, a
  filter field, per-mod trend graphs, a frame-time history, the garbage-collector
  rate and a spike log that names the top contributors of a stuttering frame.
  Without the library a built-in overlay shows the core table instead.
- Read the "Limits" section of the README before drawing conclusions from the
  numbers: they rank mods usefully, they are not a frame-exact truth.

### Added

- Per-mod CPU profiling on the Dubs Performance Analyzer principle: the Harmony
  patch methods other mods applied to the game are themselves Harmony-patched
  with a stopwatch, as are the Unity frame methods and compiler-generated
  coroutine/async state machines of every mod assembly. Each sample is
  attributed to the assembly that owns the code.
- Core table in both interfaces: average and peak milliseconds per frame, calls
  per frame, share of the frame and the accumulated total, with sorting,
  expandable per-method detail, pause/resume, a rescan for patches created later
  (raid start), reset and CSV export.
- Web window through the optional Anvil-WebOverlay library: draggable with
  remembered position and size, filter field, per-mod trend sparklines, frame
  history, GC rate with markers on the frame graph, a spike log for frames over
  `UI/SpikeThresholdMs`, a clickable patch-failure counter listing the methods
  Harmony could not wrap and why, and tooltips on every column, metric and
  button. It also adds a `µs/Call` column that greys out rows whose value
  approaches the ~1 µs measurement overhead, because such a row is mostly
  profiler cost and its ranking is not reliable.
- Built-in IMGUI overlay as the fallback, with a mouse mode that frees the
  cursor and mutes the game's controls. It takes over when the library is
  missing, too old, or the window fails at runtime, with the cause in the log.
