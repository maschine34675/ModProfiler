# Measuring with an AI agent

This guide is for an AI agent that a player has asked to measure their game with
ModProfiler and to explain the result. A typical request:

> Measure five minutes of the raid I am in. Which mods take the most CPU time, which
> allocate the most memory, and what could explain the stutters? Check the measurement,
> and put back the settings you changed.

This guide gives the order of the steps, the checks that tell a valid run from one
that only looks like one, and the fields that answer the questions. The
[README](README.md) is the reference for every field, log line and limit named here.

The guide describes the profiler on SPT 5.0. Its exports say `format` 3 in the sidecar
and `csv_format` 4 in the CSV; for other files see
[Exports of older versions](#exports-of-older-versions).

## One rule before anything else

A measurement is the time between two exports you can name: the one that begins your
capture and the one that ends it. Every number in your answer comes from that pair.

Three things look like the result and can cover another stretch of time:

- **The newest file** in the exports folder, and the pointer file
  `latest-<machine>.json`. Either can belong to an earlier capture. After a crash the
  pointer file stays behind and still looks valid.
- **The `_delta` values of the last export.** They cover the time since the export
  before it. With automatic exports in between, that is the last interval and not the
  capture.
- **The values since Reset**: every CSV column without `_delta` and the flags worked
  out from them, the same fields in `mods[]`, `frame_times.total` and
  `frame_times.raid_total`, `frame_limit`, `measurement.frames`, `seconds`,
  `raid_frames`, `raids`, `spike_count`, `raid_spike_count`, `avg_fps`, the four
  `self_ms` sums and the two `_min_mb` values, and the `measurement` fields ending in
  `_since_reset` or `_max_ms_in_frame`. Starting
  a capture resets none of them, so they also hold what the profiler measured earlier
  in the same game session: an earlier capture, or the player's own look at the
  profiler window.

The ranking of the mods can come out differently in each of the three.

There are two ways to take a number from the pair, here called `start` and `stop`:

- **The `_delta` values of `stop`**, when the export before `stop` is `start`. The
  [checks](#check-the-run-before-you-read-it) say when that is so.
- **`stop` minus `start`** for a value that is a counter since Reset: frames, seconds,
  calls, times, bytes, numbers of frames or collections. That needs the same
  `measurement.reset_count` in both. A largest value, a peak or a percentile since
  Reset cannot be taken apart this way, and an average only where this guide says how.

## What you can do yourself

A capture is switched on and off by the setting `Capture/Headless` **in the running
game**. The profiler has no command line and no network interface, and the game does
not read its settings file again after it has started. What you have decides who does
the switching:

| You have | Switching the capture |
|---|---|
| Files and logs only | The player does it in the configuration manager that comes with SPT: **F12**, tick **Advanced settings**, open `maschine-ModProfiler`, switch **Headless Capture**. You say when, watch the log and read the exports. |
| Control of the player's desktop | You do the same in the F12 menu. Agree with the player on the moment you take mouse and keyboard, and leave the game in front for the whole capture: read files before and after it, or with a tool that does not change the window. |
| A tool that changes BepInEx settings in the running game | You set plugin `com.maschine.ModProfiler`, section `Capture`, key `Headless` to `true` and to `false`. |

A run uses two more settings: `CSV/AutoExportIntervalSeconds` (**Auto-Export Every
(s)** in the menu) and `CSV/ExportLabel` (**Export Label**). They are changed the same
way.

- **The F12 menu** lies over the game while it is open. Close it right after each
  switch, say in the report that it was open at the beginning and the end of the run,
  and be careful with slow frames at those two moments. If **Advanced settings** was
  not ticked before, untick it again at the end.
- **A tool that is itself a mod** in the game is measured like every other mod. Say in
  the report that part of its numbers is your own doing.
- **The settings file** is `BepInEx/config/com.maschine.ModProfiler.cfg`. Do not edit it
  while the game runs: the game does not see the change, and it writes the file anew
  when a setting changes in the game. With the game closed, the file is the place to
  change the two CSV settings. `Capture/Headless` cannot be switched on through it at
  all: a value still on when the game starts is switched off, with a line in the log.
- **Reading the settings.** Take them from the game where you can. The file usually
  shows the same, but a tool can change a setting in the game without saving it. Every
  sidecar records under `settings_changed` which of the profiler's settings differed
  from their defaults when it was written.

## The standard run: one stretch of gameplay

Paths are relative to the game folder. The log is `BepInEx/LogOutput.log`; where a log
tool gives it another name, take the newest `BepInEx/LogOutput*.log`. Exports go to
`BepInEx/plugins/maschine-ModProfiler/exports/<session>/`, one folder per game start.

1. **Agree on what is measured**: the situation, such as the map and whether there is
   fighting, and for how long. The player has to be in that situation before the
   capture starts and stay in it to the end. For a raid that means after loading and
   the countdown: some mods apply their patches only at raid start, the scan that
   opens the capture is what finds them, and a loading screen inside the capture
   counts as slow frames.
2. **Write down the three settings** as they are now. If `Capture/Headless` is already
   on, somebody else has switched a capture on, whether it runs or its start failed:
   leave it alone and ask the player. Do not press **Reset** in the profiler window to
   get clean totals. It clears what the player has measured, and you do not need it.
3. **Prepare.** Set `CSV/AutoExportIntervalSeconds` to `0` and `CSV/ExportLabel` to a
   text that only this run has, such as `agent-run-1830`. With automatic exports off,
   the capture writes exactly two exports, and the deltas of the second cover the whole
   capture. Note where the log ends now, so that the lines of an earlier capture
   cannot be taken for yours.
4. **Switch `Capture/Headless` on.** The profiler first scans all mod code, which can
   freeze the game for a few seconds. Then a **new** log line says
   `headless capture running: N methods across M mods, exports in <session> from index
   <n>, pointer file latest-<machine>.json, ...`. Measuring starts with this line.
   Keep `<session>` and `<n>`. Count the time from the moment you read this line, on
   your own clock, and not by the log or the file names: a log line may show no time,
   and the times that do appear are the game PC's clock, which need not agree with
   yours. Without a clock, ask the player to say when the time is up. A changed
   setting proves nothing by itself: without this line there is no capture.
5. **Find the start export**: the sidecar in `exports/<session>/` whose `export.index`
   is `<n>` and whose `export.trigger` is `headless-start`. Its files appear a moment
   after the line, and a log line `CSV written: <path>` names them. Until you switch
   the capture off, leave the three settings alone, and nobody presses **CSV** or
   **Reset** in the profiler window (one writes an export, the other starts the
   counters over) or **Rescan** (it can add methods in the middle of the run). The
   window itself may be opened, but it costs frame time of its own; a close
   measurement leaves it shut.
6. **Switch `Capture/Headless` off** when the time is up, or earlier if the player
   leaves the situation: dies, extracts, or the raid ends. If you cannot see the game,
   ask the player beforehand to tell you when that happens. Then wait for the log line
   `headless capture stopped: final export <path>`. `<path>` is the CSV of the stop
   export; its sidecar lies next to it, ending in `.meta.json` instead of `.csv`. Only
   after this line may the game be closed.
7. **Put the settings back** once the `stopped` line is there, and not before: the
   label goes into each export when it is written. Change back only what you changed,
   and only where a setting still has the value you gave it. If it has another one,
   somebody changed it in the meantime: leave it and say so. Then read all three once
   more and report what they are.

The time you waited is only a guide. What was measured is `delta.seconds` of the stop
export; the scan before the `running` line is not part of it.

### When it does not go to plan

Whatever happens, the last thing you do is step 7. If no `stopped` line can come any
more, do it as soon as that is clear, and make sure `Capture/Headless` is off.

| What you see | What it means and what to do |
|---|---|
| No `running` line after a minute | Read the new log lines and the value the setting has in the game. `headless capture could not start` means that nothing is measured. Switch the setting off; no further line follows, because no capture was running. Switching it on again tries once more. |
| `CSV export failed` after the `running` line | The start export is missing. The capture runs, but nothing marks where it began: switch it off and start again. If it was run to its end all the same, the deltas of `stop` reach back to the last export written before it, the one `delta.previous_file` names, and hold whatever was measured in between as well. That is not the run that was asked for; see [Several exports in one capture](#several-exports-in-one-capture) for what can still be said. |
| `headless capture ended without a final export` | There is no stop export, and none will come. The run is incomplete. |
| The `stopped` line ends in `(pointer file not updated)` | The export is fine. Read the sidecar next to the path in the line, not the pointer file. |
| No `stopped` line a minute after switching off | Look for `headless capture ending - writing the final export`. Without it, the setting is still on in the game: read it there, or ask the player, and switch it off. With it, the export is still being written: wait, and do not close the game. |
| The game closed or crashed during the capture | No stop export was written. The last files in the folder and the pointer file end before the run did. Only `Capture/Headless` is switched off at the next start. Your label and your interval stay as the settings file has them: look there, and put them back in the file while the game is closed, or in the game once it runs again. |
| `counters reset while a headless capture is running` | Somebody pressed Reset. See the check for `reset_count` below. |

An incomplete run is reported as incomplete. Its files can still show something, as
long as you say which stretch of time they cover; see
[Several exports in one capture](#several-exports-in-one-capture).

## Check the run before you read it

Read both sidecars. For the standard run all of this has to hold:

| Check | Expected | If not |
|---|---|---|
| Same capture | `session_id` and `export.dir` are equal in both, `export.dir` is `<session>`, `start.export.index` is `<n>`, `stop.export.index` is higher, and `export.label` is your label in both | You are reading the files of another capture. |
| Beginning and end | `start.export.trigger` is `headless-start`, `stop.export.trigger` is `headless-stop` | This is not a complete capture. |
| No Reset | `measurement.reset_count` is equal in both | The counters started over during the run, and the spike list with them. The values since Reset of `stop` then cover only the time since that Reset, and every entry of its `spikes` is from that stretch. Its deltas cover the same stretch only if no export lies between the Reset and `stop`: its `delta.since` is then `reset` and its `delta.valid` false. Report that stretch as what was measured, or repeat the run. `start` can no longer be subtracted from `stop`, or from any other export after the Reset. With exports in between, see [Several exports in one capture](#several-exports-in-one-capture). |
| No export in between | `stop.delta.valid` is true, `stop.delta.since` is `export`, and `stop.delta.previous_file` is `start.export.csv_file` | With `since` `reset`, see the row above. Otherwise another export lies in between, and the deltas of `stop` begin there: go on with [Several exports in one capture](#several-exports-in-one-capture). |
| Same code measured | `measurement.rescan_count` and `measurement.instrumented_methods` are equal in both | A Rescan ran during the capture. If `instrumented_methods` went up, it added methods: their rows are flagged `new` in the CSV and have no deltas, `methods_new` of a mod says how many of its rows that is, and the mod's `_delta` values lack them; its values since Reset include them. If only `rescan_count` differs, nothing was added. |
| Nothing patched later | `stop.measurement.patched_since_scan` is 0 | That many patch methods of mods (Harmony prefixes, postfixes and finalizers, each counted once) were in use at the export that no scan had looked at: mods put some patches on late, when a raid begins or a screen opens. That code has no rows; its time is in the measured method around it, or in no row. Other code that came late, such as a component or a callback, is not in the number, and it is always 0 while `Profiling/HarmonyPatches` is off. Say so, and for a complete picture repeat the run with the capture started in the situation itself, since a capture scans when it starts. |
| The scan saw the raid's code | For a run in a raid: `stop.measurement.scanned_in_raid` is true | No scan since the game started ran in a running raid, the one at the start of the capture included. Mods hand many of their methods to the game only when a raid begins, and put patches on then: that code has no rows, and its time is in the measured method around it, or in no row. Say so, and repeat the run with the capture started in the raid. `null`: the game could not be asked, so this is not known. |
| Something was measured | `stop.delta.frames`, `stop.delta.seconds` and `stop.frame_times.delta.frames` are above 0 | There is nothing to read. |
| Timers in place | `measurement.timers_intact` is true in both | Another mod removed the profiler's timers at some point. The numbers are too low by an unknown amount. The export looks at a sample of the methods: false proves a loss, true does not rule out that single timers are gone. |
| The situation that was asked for | The player stayed in it from the `running` line to the switching off: ask. For a raid the files show one part of that: `stop.delta.raid_frames` equals `stop.delta.frames`. A frame counts as raid from the moment the raid's clock starts, after loading and the countdown, until the game has unloaded the raid's world. For a run in the menu or the hideout it is 0 | For as many frames as are missing, no raid was running: loading, the countdown, the screens after a raid, the hideout or the menu. The run is then a mix; see below the table. A full count does not show that the player was alive throughout: the frames after a death or an extraction count until the world is unloaded. Which map it was is in `stop.measurement.raids`, see [Read the result](#read-the-result); what happened there, only the player knows. If `raid_frames` is `null`, the profiler could not ask the game, and the files do not show the situation. |
| The settings of the run | In `stop.settings_changed`: no `Profiling` entry, and `UI/SpikeThresholdMs` absent or as you expect it | A `Profiling` setting that is off leaves a whole kind of mod code unmeasured; name it. `UI/SpikeThresholdMs` 0 means that no spikes were recorded at all, and another value changes what counts as one. |

Three things in the files are as they should be, although they may look wrong:

- `start.delta.valid` can be false. The first export of a game session has nothing
  before it.
- `stop.measurement.headless` is false. The stop export is written after the capture
  has let go. `stop.measurement.active` is true if a profiler window is still measuring;
  whether a window was open between two exports, the files do not say.
- `stop.delta.frames` can be a few higher than `stop.frame_times.delta.frames`. A frame
  in which the profiler scanned or exported counts for the calls, but its time is left
  out.

Then look at the size and the reach of the run:

- **Length.** `stop.delta.seconds` is the time that was measured. Give it next to the
  time that was asked for.
- **Code without a timer.** `measurement.patch_failures` and
  `measurement.not_measurable` are counts; the lists of the same names give the mod, the
  method and the reason, and `transpilers` lists code no row can time. Name the mods
  they concern: their numbers do not include that code.
- **Spikes.** If `measurement.frame_start_drain` is false, the mods named for a spike
  can be off by one frame and spikes carry no stages. If only
  `measurement.stage_marks` is not `running`, spikes can lack their stages; the mods
  named are not affected.

If a check fails, say what the files cover instead. Do not present them as the
measurement that was asked for.

A mixed run cannot be taken apart afterwards. The files say how many of its frames lay
in a raid, but every other number covers all frames together, and frames are not time:
a menu runs at another frame rate than a raid. Values per frame are then spread over
frames in which the code of a raid did not run. Report such a run as a mix, with the
share of its frames that lay in a raid and with that warning, or repeat it. Only
exports in between let you pick a part of it: see
[Several exports in one capture](#several-exports-in-one-capture).

## Read the result

Read from `stop`, and where it says CSV, from the CSV next to it. "Difference" means
`stop` minus `start`, as described under the [one rule](#one-rule-before-anything-else);
a field that is `null` in `start` because nothing had been measured yet counts as 0.
If the run had a Reset, take the values since Reset of `stop` as they are, subtract
nothing, and count every entry of `spikes`: they are the stretch since the Reset. Its
`_delta` values are the same only if no export lies between the Reset and `stop`.
Where an export was written between `start` and the Reset, that stretch is only the
last part of the run: see
[Several exports in one capture](#several-exports-in-one-capture).

| Question | Where the answer is |
|---|---|
| Which mods took the most CPU time? | `mods[]`, sorted by `self_ms_per_frame_delta`, largest first; `name` is the mod. `EFT (vanilla)` is the game's own code and not a mod: list it apart. |
| Which methods of a mod? | The CSV rows with that `mod`, sorted by `self_ms_per_frame_delta`. `method`, `category`, `kind` and `target` say what a row is. |
| Which mods allocated the most memory? | `mods[].alloc_self_bytes_delta`, divided by `delta.frames` for bytes per frame or by `delta.seconds` for bytes per second. |
| How much was allocated in all? | `delta.mods_alloc_bytes`: everything the heap of all mods took, in measured code or not. Divided by `delta.seconds` it is the average rate of the run. See [below](#how-much-of-the-allocation-the-rows-show). |
| How fast did the game run? | The average FPS is `frame_times.delta.frames / delta.seconds`. The average frame took `1000 * delta.seconds / frame_times.delta.frames` ms. |
| How uneven was it? | `frame_times.delta`: `p50_ms`, `p95_ms`, `p99_ms`, `p999_ms` (one frame in a thousand took longer; with fewer than a thousand frames it is `max_ms`), `max_ms`, and the number of frames over 33, 50 and 100 ms. `frame_times.raid_delta` has the same for the frames in a running raid alone: use it for a raid whose run also holds loading, the countdown or the screens after it. |
| How much of the frame did all mods take together? | The difference of `measurement.mods_self_ms_main_thread` between `stop` and `start`, divided by `delta.frames`: the own time of every mod's rows on the main thread per frame, without `EFT (vanilla)`. Set it against the average frame time. `mods_self_ms_off_thread` is what they did beside the frame. |
| Did memory run short? | `measurement.system_ram_available_min_mb` and `system_commit_available_min_mb`: the least RAM the machine could still hand out and the least the game could still commit, in any reading since the Reset, taken once a second while measuring. They cover everything since the Reset and cannot be subtracted: with a capture on a profiler that measured before, they may be from before the run. Near 0 the game pages or fails to allocate. |
| Which slow frames belong to the run? | The entries of `spikes` with `start.measurement.frames < frame <= stop.measurement.frames`. `delta.spike_count` is how many there were: the list keeps the last 200 since the Reset, so it can hold fewer. |
| Which map was it? | `measurement.raids`: one entry for every raid in which frames were counted since the Reset, the last 20. The frames of a raid are those from `first_frame` up to `first_frame + frames - 1`, counted like a spike's `frame`: the entry that holds the frames of the run is its raid. `map` is the game's own name for the map, which is not always the one players use, such as `factory4_day` for Factory by day or `bigmap` for Customs: where you are not sure, ask the player. `map` is `null` if the game did not say, and `raids` is `null` if it could not be asked. |
| What limited the frames? | The difference of each count in `frame_limit.limited_by`, as a share of the difference of `frame_limit.frames`; the same for `frame_cap_vsync` and `frame_cap_fps_limit`. See [below](#what-limited-the-frames) for the three averages. |
| How often was memory cleaned up, and what did it cost? | The differences of `measurement.mods_gc_collections_since_reset`, `mods_gc_gen1_since_reset`, `mods_gc_gen2_since_reset` and `mods_gc_pause_ms_since_reset` for the heap the mods share, of `gc_collections_since_reset` for the game's heap (a count of all collections between the two exports, in measured time or not; the files hold no time for them), and of `jit_ms_since_reset` for compiling. |
| Did mod code throw? | `exceptions_delta`, per mod in `mods[]` and per method in the CSV. |

Rank and add up by the `self_` fields. They are a row's own time and memory, and they
add up without counting anything twice. `total_ms_delta`, `ms_per_frame_delta` and
`alloc_bytes_delta` include the measured methods a row calls, so the same work is in
several rows.

A mod's share of the frame is its own time on the main thread. `self_ms_off_thread_delta`
in `mods[]` is the part of `self_ms_delta` that ran on other threads, beside the frame:
take it off, then divide by `delta.frames` and by the average frame time. Rank such a
mod by its own time like the others, and where a tenth or more of it ran on other
threads, say so next to its rank. For a single method, `off_thread_ms` and
`off_thread_calls` in the CSV count since Reset, with the measured methods a row
calls, and the flag `off-thread` is worked out from them: for the run, take the
difference between the two CSVs, with the rows matched by `(mod, method_token)`.

### How much of the allocation the rows show

The rows count what measured methods allocated. `delta.mods_alloc_bytes` is everything
the heap of all mods took in that time, whoever allocated it. Add up
`alloc_self_bytes_delta` over all entries of `mods[]` and set the sum against it; for
a run of several exports, set the differences of `alloc_self_bytes` against the
difference of `measurement.mods_alloc_bytes_since_reset`. Where the rows come to well
under half of it, the ranking says who allocates most in measured code, and not who is
behind the clean-ups of that heap. Say so, with both numbers. The rest was allocated
where no row measures: by the bridge between the game and the mods around a patch, for
example, or by a method without a timer.

The two numbers do not cover exactly the same frames, since the frame of an export is
in the rows only, and the heap counts in steps of some kilobytes. Over a run of minutes
that changes nothing; over a few seconds the comparison is rough.

`measurement.mods_alloc_mb_s` is not the rate of the run. It is the rate over the last
measured frames before the export, up to 150 of them, and shows how the run ended.

### What limited the frames

`limited_by` counts for each frame which part was busy for at least 80 % of it. Where
none was, the frame is `frame_cap` if the main thread waited to hand it over, and
`balanced` if it did not. `frame_cap_vsync` and `frame_cap_fps_limit` count the capped
frames that the game's VSync and its frame rate limit held back; in the others neither
was set, and something else did it, the graphics driver for example. `balanced` is
also a frame that the graphics card and a thread both filled, and `unknown` one
without a time for the graphics card.

The files do not say which of its two cases a `balanced` frame was. The averages are
over all frames, so they hint at it only where most frames are `balanced`:

- `main_thread_ms` and `render_thread_ms` are means over `frame_limit.frames`. For the
  run, take (mean times frames of `stop`, minus mean times frames of `start`), divided
  by the difference of the frames.
- `gpu_ms` is a mean over the frames that had a time for the graphics card, and the
  file does not say how many those were. Give the value of `stop` and say that it is
  since Reset: it holds everything the profiler measured since then, a menu or a
  loading screen before the run included.

A main thread that is busy for 80 % or more of the average frame is a limit, whatever
the counts say. If the graphics card needs about as long, less time on the main thread
shortens the frame only down to what the graphics card needs.

### What could explain the stutters

Work from the frames to the causes, and keep what the files show apart from what you
conclude from it.

1. **How bad was it?** Set `frame_times.delta` against the average frame time; for a
   run that was not in a raid throughout, `frame_times.raid_delta`, and say that the
   figures are those of its raid frames. With a
   `p99_ms` close to the `p50_ms` and a `max_ms` of no more than about three average
   frames, the run was smooth, whatever the ranking of the mods says. One slow frame
   in a long run is a single hitch, not stuttering: report it as that. The percentiles
   are exact to about half a millisecond, which is coarse where a frame takes 5 ms.
   If the player speaks of stutters and the run shows none, it did not contain them:
   say that, and do not explain stutters that were not measured.
2. **Which frames?** The spikes of the run. A spike is a frame over
   `UI/SpikeThresholdMs` that also took at least 1.5 times the current average, so the
   `over_` counts can be higher than the number of spikes. The threshold is 30 ms
   unless `settings_changed` lists another value; at 0 no spikes are recorded, which
   is not the same as a run without any. The first 30 frames of a capture that starts
   on an idle profiler never count. `delta.spike_count` says how many spikes the run
   had. The list holds the last 200 since the last Reset: where it has fewer of the
   run than that, the earlier ones are gone, and what you find covers only the later
   part of the run. Say so. `in_raid` of a spike says whether its frame lay in a
   running raid, and `delta.raid_spike_count` how many of the run's spikes did.
   Spikes outside a raid are mostly loading and screens opening: list them apart.

   On a fast game the threshold is coarse: with an average frame of 5 ms, a frame of
   25 ms is felt, and it is in no spike and in no `over_` count. The clean-ups show
   such frames anyway: the difference of `mods_gc_pause_ms_since_reset`, divided by
   the difference of `mods_gc_collections_since_reset`, is the average pause of the
   run. If that is several average frames, clean-ups can have been hitches, recorded
   or not: single ones were shorter or longer than the average, and a frame can have
   lost less than the whole pause. For a closer look, offer a second run with
   `UI/SpikeThresholdMs` at about four average frames: one more setting to write down
   and to put back.
3. **What took the time in them?** Each spike carries:
   - `top`: the measured mods that took most of that frame, each with `mod`,
     `ms_main_thread` and the `method` of the mod that took most of it, with
     `method_ms_main_thread`. These are own times on the main thread, which is what a
     frame is made of. A mod whose `ms_main_thread` is a large part of the spike's
     `frame_ms` is the direct candidate. `EFT (vanilla)` can be among them: a spike
     that lists nothing else names no mod. `ms` and `method_ms` also count what the
     mod did on other threads, where a long call is booked into the frame in which it
     ends: do not read them as a share of the frame.
   - `mods_gc_ms` above 0: .NET cleaned up the heap all mods share. `mods_gc_gen` says
     how far the clean-up went; it is `null` when none began in that frame. How often
     that happens follows from how much the mods allocate together, so look at the
     allocation ranking; no single mod owns a clean-up. The time is an upper bound. It
     is also inside whichever method was running at that moment, so a mod in `top` of
     such a spike may be there by chance.
   - `game_gc_ms` above 0, or `gc` true: the game's own heap was collected.
   - `jit_ms`: mod code was compiled because it ran for the first time. That is over
     after the first minutes and does not repeat.
   - `main_thread_ms`, `render_thread_ms`, `gpu_ms` and `stages`: where in the frame the
     time went. If the main thread was busy for well under `frame_ms`, the frame was
     waiting: for the render thread, the graphics card or a frame limit. Mod code on
     the main thread did not cause such a spike. If the other two were short as well,
     the files do not say where the time went: report the spike as unexplained.
4. **Does it repeat?** One mod or one cause in many spikes is a finding. A single spike
   is an observation.
5. **What is left?** A spike with a busy main thread that names no mod, no clean-up
   and no compiling went into the game's own code or into code the profiler cannot
   time. Say that; do not put the top mod of the ranking in its place.

### What the numbers do not say

- A ranking names candidates. It does not say how many FPS the player gains without a
  mod: time on the main thread costs FPS only while the main thread limits the frame
  (README: *What limits the frame*). [What limited the frames](#what-limited-the-frames)
  says how to get that for the run.
- A mod's own time includes what its code did on other threads
  (`self_ms_off_thread_delta`), and that part does not lengthen the frame.
- In a short run, a cost that falls once can put a mod at the top: a first call, the
  start of the raid. A row with few calls and most of its time in one of them is such
  a cost (the flag `rare-heavy` marks the plain cases). Name it as a one-off, not as a
  cost per frame. Memory can be allocated in one go as well: where there are exports
  in between, look at `alloc_self_bytes_delta` of the top mods in each of them, and
  name what fell into one interval as that.
- Allocated bytes are what was asked for, not what stays in use. They matter because
  more allocation means more clean-ups. Two things are in no row: the game's own
  objects, even where a mod created them, and what the bridge between the game and the
  mods allocates around a patch.
- A mod can cost time in the game's code instead of its own: more bots, more loot, more
  to draw. The `EFT (vanilla)` rows show part of that and no row shows the rest (README:
  *Known limitations*).
- A row whose `avg_us_per_call` is within twice
  `measurement.overhead_floor_us_per_call` (within 2 µs if that is `null`) is mostly the
  cost of measuring. Such rows stay in a mod's total; do not rank them, and say so
  when most of a mod's time comes from them.
- A measured value that is `null` or missing is unknown, not zero. A few fields use
  `null` for "none": `mods_gc_gen` and `mods_gc_background` of a spike, `export.label`
  and `delta.previous_file`.

## The report

Say what was measured before you say what was found. A report that holds up has these
parts; the fields in brackets are where each line comes from.

```text
Measured
  <profiler> on SPT <game.spt>, EFT <game.eft>
  Customs, ten minutes into the raid, fighting scavs              (from the player)
  Asked for 300 s; measured 298.4 s, 17 912 frames, 60.0 FPS on average
                                        (delta.seconds, frame_times.delta.frames)
  Start export: <session>/modprofiler-<time>.meta.json, index 3
  Stop export:  <session>/modprofiler-<time>.meta.json, index 4
Quality
  All checks passed. Every frame lay in a running raid on bigmap, which is Customs
  (delta.raid_frames, measurement.raids); the fight is as the player says.
  Switched in the F12 menu, which was open at the start and the end of the run.
  482 methods measured. 1 method of Mod C could not be patched; 9 are not measurable.
  Spike threshold 30 ms.                 (measurement, the lists, settings_changed)
Frame times                                                   (frame_times.delta)
  p50 16.4 ms, p95 19.8 ms, p99 31.0 ms, max 212 ms
  41 frames over 33 ms, 12 over 50 ms, 6 over 100 ms
What limited the frames                              (frame_limit, stop - start)
  Main thread in 71 % of the frames, graphics card in 22 %, no single limit in 7 %
  Main thread busy for 14.9 ms of the average 16.7 ms
CPU time: own time per frame                    (mods[].self_ms_per_frame_delta)
  1. Mod A          1.21 ms   7.3 % of the average frame; mostly Foo.Update
  2. Mod B          0.48 ms
  EFT (vanilla)     3.90 ms   the game's own measured methods
Memory allocated                (mods[].alloc_self_bytes_delta / delta.frames)
  1. Mod B          41 KB per frame
  2. Mod A           6 KB per frame
  Measured code allocated 2.8 of the 3.4 MB per second that the mods' heap took.
                                                        (delta.mods_alloc_bytes)
  The mods' heap was cleaned up 14 times, 190 ms in all.   (measurement, stop - start)
Stutters           (delta.spike_count, spikes with a frame number inside the run)
  23 spikes in the run, all of them in the list.
  In 14 of them Foo.Update of Mod A took 25 to 60 ms of the frame.
  5 carry a clean-up of the mods' heap of 12 to 18 ms.
  4 name no mod and no clean-up, with a busy main thread.
What this suggests
  Mod A is the candidate for most of the stutters. Playing the same situation without
  it would confirm that.
  Not known: what the 4 unexplained spikes were.
Settings
  Capture/Headless is off. CSV/AutoExportIntervalSeconds is back at 30 and
  CSV/ExportLabel is empty again; all three read back after the run.
```

With exports in between, give the percentiles as a range over the intervals. Where the
run is in several parts, name the files of each part, two for a pair and one for a
part read from the values since Reset, and give the figures of each next to their sum.

Leave out no part because it is empty: "no spikes in the run" and "no code without a
timer" are results too. Where a tool that is itself a mod did the switching, name it
under *Quality* and say that part of its numbers is from the measuring.

## Several exports in one capture

With `CSV/AutoExportIntervalSeconds` above 0 (values below 10 count as 10) the capture
writes one more export every interval, with `export.trigger` `auto`. A click on **CSV**
in the profiler window adds one with `manual`. Each export's deltas cover the time
since the export before it, so the stop export no longer covers the capture.

**For the whole capture**, take the difference between `stop` and `start`. Every check
of the table except **No export in between** still has to hold; where a check reads a
delta of `stop`, read the difference instead.

- Frames and seconds: the differences of `measurement.frames` and
  `measurement.seconds`. The frames in a raid, the spikes and the bytes the mods' heap
  took: those of `measurement.raid_frames`, `measurement.spike_count`,
  `measurement.raid_spike_count` and `measurement.mods_alloc_bytes_since_reset`.
- A mod's own time: the difference of `mods[].self_ms`, divided by the frames for time
  per frame. A mod that is missing in `start` counts from 0 there. The same with
  `alloc_self_bytes`, `calls` and `exceptions`, and per method with the CSV columns of
  the same names, the rows matched by `(mod, method_token)`. The same also with
  `self_ms_off_thread`, which only `mods[]` has.
- Average FPS: the difference of `frame_times.total.frames`, divided by the seconds.
  The `over_33ms`, `over_50ms` and `over_100ms` counts of `frame_times.total` can be
  subtracted the same way, and so can `frames` and the counts of
  `frame_times.raid_total`.
- Percentiles cannot be subtracted or averaged. The p95 of a capture is not the mean of
  its intervals' p95: give the percentiles per interval, and `max_ms` as the largest
  of them.

**For a part of it**, any two exports of one game session with the same `reset_count`
can be the pair, the earlier one as `start`: from an automatic export to the stop
export when the capture began too early, or up to the last automatic export when the
stop export is missing. Name the two files, and say why you chose them. The spikes of
that part are the entries in the `spikes` of its later export with a `frame` between
the two values of `measurement.frames`. `gpu_ms` of that export still holds everything
since the Reset.

The check for the situation works for each export by itself, with its
`delta.raid_frames` and its `delta.frames`: it shows which intervals lay in a raid
throughout. For a raid, choose the pair so that every interval between its two exports
is such a one. The intervals in which the raid began and ended are mixes: leave them
out, and say how many raid frames that leaves out. Their spikes are not among your
figures. Which of them fell in the raid is in each spike's `in_raid`, and
`measurement.raids` says which frames were the raid's: those from `first_frame` up to
`first_frame + frames - 1`.

**With a Reset in the capture** there are two parts, and one more for each further
Reset with an export between it and the Reset before. The first ends at the last
export before the Reset, and is a pair like any other. A part that begins with a Reset
is in the values since Reset of every export written before the next Reset, so it can
end at any of them: for a raid, at the last one up to which every interval since the
Reset lay in the raid throughout. Where the first interval after the Reset is a mix
already, take two later exports as a pair instead, chosen as above. An export after a
Reset no longer holds the spikes from before it, and its frame numbers have started
over. What was measured between the last export before a Reset and that Reset is in no
file. Work out each part by itself. Frames, seconds, times, calls and bytes of the
parts can be added; say that there is a gap between them.

**For how a run develops**, read the exports as a chain. `delta.previous_file` of each
is the `export.csv_file` of the one before it, back to the start export; a gap in the
chain is a gap in what you can say. An automatic export that could not be written
(`auto-export failed: ...` in the log) leaves no gap: the next one covers its time as
well. After a Reset the chain starts anew: the first export after it has `delta.since`
`reset`, `delta.valid` false and `delta.previous_file` `null`, and its deltas count
from the Reset. A mod with `self_ms_delta` `null`, or with `methods_new` above 0, was not
measured in full in that interval: say so instead of counting it as 0.

## A capture you did not run

The player may come with the files of a capture that is already over. The checks stay
the same, but you have to find the pair first:

- In the log, every `headless capture running` line names the session folder and the
  index of a start export, and the `stopped` line after it names the stop export. If
  there are several, go by the time and the label of their exports, or ask which one
  is meant. Unless it was set up otherwise, the log covers only the last start of the
  game.
- Without the log, take the sidecars of one session folder in the order of
  `export.index`. A capture begins with `headless-start` and runs up to the next
  `headless-stop`. If another `headless-start` or the end of the folder comes first,
  it has no stop export.
- Leave the label out of the **Same capture** check. It is read when each export is
  written, so the two differ if it was changed during the capture; say so if they do.
  The session folder, the order of `export.index` and the triggers pair the files.
- Ask the player whether the capture is theirs, and what they did during it.
- Change no settings. Say what `settings_changed` of the two exports shows for the
  run. What the settings are now, only the game or the settings file can say.

## Comparing two runs

"Is it better without mod X?" or "since the update?" takes two standard runs. Their
difference means something only if the runs are alike:

- The same map, the same phase of the raid, the same number of bots around the player,
  the same route or spot, and the same length. Bot AI alone moves the frame time more
  than most mods do. `measurement.raids` names the map of each run; the rest only
  the player can say.
- The same graphics settings, resolution and frame rate limit. `machine` in the sidecar
  records part of that, and `settings_changed` the profiler's own settings.
- A warm-up before each capture: the first minute after loading compiles code and fills
  caches.
- For both runs, record `profiler`, `game`, the `plugins` list and the checks above, and
  give each run its own `CSV/ExportLabel`.
- Compare rows by `(mod, method_token)`, and only while the mod's DLL is the same build
  in both runs: a rebuilt mod numbers its methods anew. The same number of rows in two
  files does not make them comparable.
- A change to the mod list means restarting the game. Agree that with the player; do
  not remove or disable mods on your own.

One pair of runs shows a difference, not its cause. If you can, measure the same setup
twice as well, and give the difference between those two next to your result.

## Exports of older versions

Read `profiler`, `game.spt` and `format` before anything else in a file, name them in
the report, and do not mix files of different versions in one comparison.

Files of versions 2.0.0 and 2.0.1 have the `format` and the `csv_format` this guide
describes, and lack what came after them. `profiler` names the version. What differs:

- `frame_times` has no `raid_total` and no `raid_delta`, and its blocks have no
  `p999_ms`. For a run that was not in a raid throughout, such a file has no frame
  times of the raid alone: choose intervals that lay in a raid throughout.
- `measurement` has no `raid_spike_count`, no `patched_since_scan`, no
  `scanned_in_raid`, no `mods_self_ms_main_thread` and `mods_self_ms_off_thread`, and
  no `_min_mb` values.
  For the mods together, take `measurement.self_ms_main_thread` less the `self_ms` of
  the `EFT (vanilla)` entry in `mods[]`, both as the difference of `stop` and `start`.
  That is right as far as the game's rows ran on the main thread: the `off_thread_ms`
  of their CSV rows says whether they did. Whether mods patched methods after the
  scan, and whether a scan ran in a raid, such a file does not say.
- There are no rows of `category` `Override`. A method of a mod that the game or
  another mod calls through a class the mod derives from had no timer: its time is in
  the measured method around it, or in no row. For a bot mod built on BigBrain that is
  the game's bot rows under `EFT (vanilla)`, so the mod and BigBrain look cheaper and
  the game more expensive than in a later file. Do not compare a mod that has such
  rows, the mod that calls it or `EFT (vanilla)` between a file with these rows and
  one without.
- Some rows of `category` `Coroutine` are no coroutines but methods that hand out a
  list item by item, with one call per item. Later versions do not time them; their
  time is then in the measured method that walks the list, or in no row.
- A file of version 2.0.0 written on SPT 5.0.1 (`game.spt`) has no rows of `category`
  `Delegate`. Their time is in the measured method that calls them, or in no row: do
  not compare a mod that has such rows in the other file.
- A spike's `top` has `ms` and `method_ms` only, and its mods and methods were picked
  by them. Both count time on other threads, and a long call there is booked into the
  frame in which it ends: before you name a method, see in the CSV whether its row
  has off-thread time.
- `mods[]` has no `self_ms_off_thread`. Where a tenth or more of a mod's time ran on
  other threads, give no share of the frame for it. To see that, take the difference of
  `off_thread_ms` over the mod's CSV rows against that of `total_ms`. The two columns
  count a call again in every measured row above it, so the result is rough: near a
  tenth, or with one large row that ran mostly on other threads, give no share either.
- There is no `spike_count`. The list of spikes is complete unless it has 200 entries;
  if it has, and the oldest lies inside your run, earlier ones are gone.
- There is no `raids` and no `in_raid`. Which map it was, only the player knows. For
  the spikes of an interval in which a raid began or ended, use that the frames of one
  raid are one unbroken block. The frames of an interval are those with a `frame`
  above its export's `measurement.frames` minus `delta.frames`, up to
  `measurement.frames`. In the interval in which the raid began, the raid's frames are
  the last `delta.raid_frames` of them; in the one in which it ended, the first. An
  interval that holds a whole raid, or the end of one raid and the beginning of the
  next, does not show where the raid's frames lie.

A sidecar with `format` 2 and a CSV with `csv_format` 3 were written by version 1.5.0
on SPT 4.1. The steps and checks of this guide apply to them as well. What differs, on
top of the list above:

- There are no `self_` fields. Rank by `ms_per_frame_delta`, and say that these times
  include the measured methods a row calls, so that the same work can be in two rows.
  For a difference between two exports use `total_ms`.
- The times in a spike's `top` include the measured methods a row calls as well. One
  call can be counted more than once, and `ms` can be higher than `frame_ms`: do not
  read it as the mod's share of the frame.
- There are no `alloc_bytes` and `alloc_self_bytes` fields: such a file cannot say which
  mod allocates. Its `measurement.alloc_mb_s` is one rate for the heap that the game and
  the mods share there.
- A spike has its frame time, `gc`, `stages` and `top`, but no times for the two heaps'
  clean-ups, for compiling or for the threads.
- There is no `frame_limit` and no `not_measurable`. Such a file says neither what
  limited the frames nor which generic code has no timer.
- There is no `raid_frames` either. Such a file does not show whether a raid was
  running: go by what the player says.
- The `EFT (vanilla)` rows are another set of methods. Do not compare them with those
  of SPT 5.0 (README: *What is measured*).
