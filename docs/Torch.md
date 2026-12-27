# Monitor on Torch

The whole of Monitor for one Torch server: measuring, history, reports, commands, and the pages and charts in Torch's own window, with full chart boards in a browser. There are no clusters, because there's no Quasar.

**Status: not supported.** [What's left](#whats-left) lists what still needs checking on a real server.

The offline rewrite check in `tools/SenX.Monitor.Torch.Checks` reads all 54 methods Monitor rewrites with Torch's own IL reader, from the game DLLs Torch uses, rewrites them in memory, and exits with 0 only when all 84 sites in Monitor's table (90 call sites) change at the expected count. The fingerprints come from that same reader.

## What's built

| Part | Where |
|---|---|
| The plugin Torch loads | `src/SenX.Monitor.Torch/MonitorTorchPlugin.cs`, with `manifest.xml` |
| The worker: hooks, census, runs, incidents, reports | Linked from `src/SenX.Monitor.Magnetar`, unchanged |
| Patching on Torch's `PatchManager` | `Worker/MsilRewriter.cs`, `PatchEngine.Torch.cs`, `DrillDown.Torch.cs`, `PatchAudit.Torch.cs`, `TorchHost.cs` |
| Chat commands | `MonitorCommands.cs` |
| History, charts, incidents, baselines, Discord alerts | Linked from `src/SenX.Monitor/Services`, unchanged |
| Charts | `Ui/ChartView.cs`, `ChartBoard.cs`, and `Figures.cs` for donuts and the gauge |
| Full chart boards | The same page Quasar serves, from `Web/BoardWebServer.cs` |
| Eleven tabs | `Ui/Tabs`: Overview, Tree, Costs, Mods, Network, World, Incidents, Compare, Patches, Inside, Runs |
| A preview with no Torch or game | `samples/TorchPreview`, fed by the web preview's simulated server |
| The offline rewrite check | `tools/SenX.Monitor.Torch.Checks`, run through PatchCheck. The fingerprints come from PatchCheck too |

It isn't in `Monitor.slnx`, so the Quasar and Linux builds never see it. It has its own solution, `Monitor.Torch.slnx`.

## How it's put together

**Most of the code is shared, not ported.** The history and chart code and the worker code compile as they are. The worker only touches Harmony and Magnetar in a few places, and those sit in `*.Harmony.cs` and `*.Magnetar.cs` files beside what's shared, with Torch's versions in `Worker`. The frame loop is in `Worker.cs`, so both hosts run the same one.

What net48 lacks is in `Shims`, as small stand-ins for what the shared files call. This adds no assemblies, which matters because Torch's binding redirects are fixed and a plugin can't add to them. The zip holds the manifest and Monitor's own DLLs, each with its PDB, plus Monitor's `LICENSE` and uPlot's licence as `uPlot-LICENSE`, because the board's uPlot is built into the DLL. Torch loads only the DLLs.

**Patching uses Torch's own system, with no Harmony anywhere.** The Torch DLL has no reference to it. Harmony is only for the Magnetar build. If another plugin loads Harmony on a Torch server, it will break Torch's patching, so Monitor logs an error naming the plugin where it can tell. It only checks the assembly's name, and never calls into it. The table of what to measure is shared, and `MsilRewriter` makes the same three edits as the Magnetar build, on Torch's `MsilInstruction`. Some things about Torch's system shaped this:

- **Post-transpilers, not priorities.** Monitor has to run last, so other plugins' changes are inside what's timed and they never see Monitor's edits. Priority can't do that on Torch: its sort overruns its list when a low priority entry comes before a higher one, so any transpiler added to the method later would throw during world load. Post-transpilers run after everything. One that's first in a method's list takes the top priority, which nothing added later can be above, and one joining a list stays at the default, which is safe beside other defaults. Monitor won't add one beside a negative priority, because by the time Torch's sort throws it has already overwritten its list, which loses the other plugin's entry. `PatchContext.RemoveAll` leaves post-transpilers behind, so Monitor takes its own out by hand.
- **Drill-down is a normal transpiler,** so it runs first and sees the method's own calls, not Monitor's hooks.
- **Monitor commits for itself, one method at a time, at `TorchGameState.Created`.** Plugins load before the game exists, and Torch's own commit runs inside `MySandboxGame`'s constructor, where a failure would stop the server. Monitor waits until the game's static constructors have run and clears whatever else is waiting. Then it commits each method separately, because a commit stops at its first failure and doesn't say which method that was. A method that fails costs its own scopes, the rest still go in, any other plugin's patches on it are put back, and nothing is left waiting for a commit Monitor doesn't control.
- **A rebuild re-runs every transpiler,** including when another plugin changes a method later, so sites are counted afresh each time.
- **Torch can drop a `leave`.** When it writes a method back out, it drops the `leave` at the end of a `try` and uses the one the IL generator adds, which goes to the end of the handlers. If the original went somewhere else, the method changes: in `try { A(); return; } catch { } B();`, B would run after a success. One of Monitor's 54 methods has a `leave` like this, `MySandboxGame.Update`. Torch only drops one right before a handler, so Monitor's rewrites, drill-downs, audits and plugin timing all put a `nop` after it, which keeps it, and nothing ever reaches the `nop`. PatchCheck's `check --torch` lists the leaves Torch would drop, and the rewrite check in `tools/SenX.Monitor.Torch.Checks` proves none are left after Monitor's rewrite.
- **Audits are one post-transpiler.** Once a method is whole, with its prefixes and suffixes in place, the clock can be read around them with no shims and no priorities. So an audit can't trip Torch's sort, and it works on a method on a generic class.
- **Torch nests sibling catches.** It reads a `try` with several `catch` blocks as several tries and writes them back nested, so an exception thrown inside the first catch could reach the second. None of Monitor's 54 methods have this, and the tool checks. Drill-downs and plugin timing refuse a method that does. Audits don't need to, because a method being audited has already been rebuilt for the plugin that patched it.
- **Fingerprints are Torch's own.** Its reader and Harmony's don't see quite the same instructions, so the Torch build has its own table, `src/SenX.Monitor.Torch/Worker/Fingerprints.Generated.cs`, which PatchCheck's `lock --torch` writes. Run it after a game update, as [Build from source](https://github.com/buttheadbob/Monitor/wiki/Build-from-source#after-a-game-update) says.

```bash
PatchCheck lock tools/patch-sites.json --torch "<Torch folder>" --update --csharp src/SenX.Monitor.Torch/Worker/Fingerprints.Generated.cs --namespace SenX.Monitor.Magnetar.Patching
```

PatchCheck is a separate tool, in its own repository. The old `SenX.Monitor.Torch.Lock` tool is gone.

**The charts are drawn by hand.** Blazor can't run on net48. WebView2 isn't on many Windows Servers, and a chart library would bring assemblies the redirects don't cover. `ChartView` takes the same `ChartData` the browser gets, so a chart means the same thing on both: stacked bands, overlay lines, the second scale on the right, broken lines at gaps, timelines and dashed markers. The plot and the cursor are separate layers, so moving the mouse doesn't rebuild the lines.

**The pages are built in C#, not XAML.** A mistake in XAML only shows up as a crash when the page opens in Torch. In C#, the compiler checks every property and binding name.

**The plugin's window keeps the basic charts, and the detail is in a popup.** WPF can't reach what a browser can with charts, so its tabs hold the same few charts as Quasar's page, and **Open full charts** opens the same board Quasar shows, in the admin's own browser, with nothing to install and no Node.js. A small web server inside the plugin serves it. [Charts.md](Charts.md#full-boards) describes the board. The server is under 500 lines over a plain socket:

- **It only starts when someone opens a board,** and stops with the plugin. Until then there's no port and no thread.
- **It only listens on this computer,** on `127.0.0.1` and a port the system picks.
- **Every address holds a random secret,** made new on each start. Without it, nothing is served.
- **It checks the `Host` header,** so a web page can't reach it by pointing a name it owns at `127.0.0.1`.
- **It only reads what's collected.** Anything but GET is refused, and only the page, its four files and the board's data can be asked for. Having a board open does make history refresh every second, the same as the plugin's own window.
- **It runs 4 connection loops,** which wait until asked, and building and writing a board runs at below normal priority. A connection that sends nothing times out after 2 seconds, and a whole request has to arrive within about 5 seconds, so a stalled one holds up a loop for that long at most.
- **If it can't start,** the page says "The full charts' web server couldn't start on this computer. Torch's log says why."
- **A board's data is written straight to the connection,** so a big one never becomes one big string in the game's process.
- **The address stays on show beside the button,** in case the server has no browser of its own to open.

It uses a plain socket because `HttpListener` needs a URL reservation or admin rights, and http.sys isn't there under Proton. Reaching a board from another computer would need real sign-in, so it can't be done yet. Until then, a remote desktop session or an SSH tunnel to the port does it.

**Colours come from Torch's theme.** Torch hosts a plugin in a Frame, which stops text colour being inherited, and it clears a control's merged dictionaries on each theme change. So text and background follow the theme's own keys, surfaces are a grey that suits light and dark, and chart colours are the page's fallback colours.

**A failed page can't take the server down.** Torch has no handler for its UI thread, so anything that escaped these pages would end the process. `MonitorView` catches what comes from Monitor's own code, logs it and says so on the page. The collector does the same for its side: it logs a failure and starts again a minute later. A number that isn't a number is drawn as a gap, because one reaching WPF's render thread can end the process too.

## How it differs from Quasar

Some things read the same as Quasar's page. Numbers don't follow Windows' language: decimals use a point, counts use commas and have no decimals, such as 1,204, and dates read like 2026-11-19 13:47. A run report shows Not running when the run measured it, adds an Alloc KB/f column when Who allocates was on, and shows its lists in Quasar's order. Each block type's band has its own colour. The differences:

- **No server picker, and no All servers view.** There's one server.
- **No Entities page additions.** The cost column and the **Profile** button are extensions of Quasar's own page.
- **No permissions.** Whoever can open Torch's window can do everything.
- **No `IMonitorApi`.** That's for Quasar plugins. `IMonitorServerApi` gives Torch plugins the same tools, over all of Monitor's history, because it's all here, with `Latest()` and what a run is doing read straight from the worker.
- **Charts refresh every 2 seconds, not 1,** because they're built inside the game's process. Ranges over an hour still refresh every 30 seconds.
- **Dragging across a chart zooms every chart on the tab.** A double click goes back. On the web page, this is per chart.
- **Tables sort when you click a header.** It came free with the control, but there's no arrow showing which way, because the header's arrow goes with its default look.
- **A legend only shows values.** Clicking one doesn't hide a line, as it does on the web page.
- **A row's grids open by selecting the row,** on lists that have them, rather than with a disclosure arrow.
- **Times in Compare are typed,** because WPF has no date and time picker.
- **Discord alerts have one webhook,** with no "for all servers".
- **History is under `<Instance>/Monitor`.** Its JSON files aren't interchangeable with Quasar's.
- **The Patches tab reads Torch's private table of patches,** because it has no public list. If a later Torch moves it, the tab comes back empty, and physics cluster timing refuses to run rather than guessing.
- **Drill-down can't patch a method on a struct,** because Torch's rebuilt method takes its instance as an object.
- **A run's report reaches a caller in one of two ways.** Torch's console and a bot that subscribed to replies get it when it's ready. A command from any other thread is held until the report has gone, so it's in the replies Torch returns. A bot that calls on the game thread without subscribing has nothing listening when the report goes out, and gets no reply.
- **Commands read their options themselves,** because Torch can't fill a parameter array. Only `top` and `detail` take their word as a normal parameter. Every other command, `everything`, `watch`, `trigger`, `debug` and `advanced` among them, reads its words as typed.
- **Chat changes are saved.** `!monitor watch`, `trigger`, `debug` and `advanced` save the choice in Monitor's settings, so it lasts through restarts. The replies to `debug on`, `advanced notrunning on`, `advanced allocs on` and `watch off` say "and that's saved". Turning something off, and `watch on`, are saved too, though the reply doesn't say so. `!monitor advanced` on its own, a usage reply, or a refusal, such as on a server that can't measure it, saves nothing, and `advanced` saves only the switch it names. If Monitor didn't start properly, no reply says it's saved, and a reply that changes something ends "Monitor didn't start properly, so this isn't saved and lasts until the server restarts." The Incidents tab shows what chat changed: Watch for lag, Debug logs under **History and logs** (how long history is kept is chosen at the top of the page), and Not running and Who allocates under **Advanced**, which shows "n/a on this server" beside a measurement the server can't make. Saving there is saved the same way as a chat change.
- **Each part of the Incidents tab saves on its own, as on Quasar.** Saving one part keeps what's typed and not saved in the other. Beside the Save, it says "Saved.", then any value that had to change to fit its limits.
- **Who allocates counts each plugin's Update,** as on Magnetar.

## Limits

- **A post-transpiler added after Monitor's runs after it and sees its edits.** The Profiler adds its own after Monitor does, which is one reason Monitor warns when both are installed. On a method that already had one when Monitor joined the list, a later positive priority would still hit the overrun in Torch's sort.
- **A method with an exception filter can't be drilled into,** because Torch can't read or write filters.
- **Rebuilding a method while the game runs** writes a 12-byte jump that isn't atomic. Drill-downs and audits do this between frames on the game thread, as Harmony does, so a method running on a worker thread at that moment is the risk.
- **Monitor's `Dispose` only runs on a plugin reload,** because Torch ends the process to stop or restart. Nothing is lost beyond the last few seconds of history, and up to 30 seconds of an open incident's worst figures if the process is killed.

## What it costs the game

On Quasar, all of this runs in another process. On Torch it shares the game's, and a garbage collection stops the game's threads whoever caused it. So:

- **Only the tab on screen does anything.** Tabs aren't built until first opened, and the clock stops when the page isn't showing or Torch is minimized.
- **Almost nothing runs on the game thread.** Collection, chart building and file reads are all on other threads, and long reads don't hold up the page. What has to touch the game goes there briefly, in small batches: looking up names for new rows, and starting a run, a drill-down or an audit.
- **A full board only costs anything while it's open and showing.** Building one grows with its range, and what it allocates lands in the game's process, so long ranges refresh every 2 minutes.
- **Tables only rebuild when their rows change,** which for most lists is once in 30 seconds.
- **Collection keeps running with the page closed,** every 30 seconds, as it does on Quasar. That's what lets a problem overnight be looked at in the morning. About an hour of second-by-second rows stays in memory, and the rest is on disk.
- **History still goes through the same format Quasar reads,** rather than reading the rings directly. It's one path to prove, and it can change later if it shows up.

Monitor's Overview shows the game's GC and allocation, so Monitor's own effect on a Torch server can be read there.

## What's left

What still needs a real server, in order:

1. Do charts fill in, and do the cursor, zoom and double click work? Does **Open full charts** open a browser, and does the board keep up under a real server's data?
2. Do a run, a drill-down and an audit started from the pages all go in and come back out, leaving the method working? Each one rebuilds a method while the game runs.
3. Do commands reply properly from the game, the console and a bot, including a run's late reply?
4. Do `!monitor mine` and `!monitor test` work for a real player?
5. Do the pages read properly on all five of Torch's themes?
6. Does a chart stay usable on a server with no graphics card, where WPF draws in software?
7. Are saved settings, runs and incidents read back after a restart? They go through the Newtonsoft stand-in, so this is the one place the shared code isn't quite the same.

## Building

`DS64` finds Torch's folder, and `TorchDir` overrides it.

```powershell
.\build.ps1 torch
```

It raises the version shared with the Magnetar and Quasar builds first, as [Build from source](https://github.com/buttheadbob/Monitor/wiki/Build-from-source#versions) says. A Release build writes `artifacts/torch/Monitor.zip`, which goes in Torch's `Plugins` folder. With `LocalPlugins` on in Torch's config, that's all it takes. With it off, Torch skips a zip that isn't listed in `torch.cfg`, so its GUID, `f58cf508-46b1-4964-9836-fd42429adbe0`, needs adding there, unless `torch.cfg` lists no plugins yet. To see the pages with no Torch or game:

```bash
dotnet run --project samples/TorchPreview/TorchPreview.csproj -c Release
```

## Commands

Torch finds where a command's words start by searching the whole line for the first word, so the "on" of `!monitor everything on` is found in "monitor". Monitor gets the command's own name back as words, and `CaptureArgs.WordsAfter` takes it off again. Every command except `top` and `detail` reads its words this way instead of taking a parameter, because a parameter gets what Torch found.

## Logging

Every line goes to Torch's log under the logger name `Monitor`, which is what Torch's console and log window show and what a log rule matches. Lines from the pages and the shared history and chart services have the part of Monitor that wrote them in brackets at the front, such as `[HistoryStore] ...`. The worker's lines, such as patching, measuring and start-up, and the plugin's own lines don't.

- **Always written, whatever Debug logs says:** notes at INFO, such as who started a run; problems an admin must know at WARN, such as the Profiler plugin also being installed, call sites Monitor couldn't patch, or "Monitor can't time X's Update, so that plugin isn't measured, because ..."; and failures at ERROR, such as the same line when timing a plugin's Update threw an error.
- **Only with Debug logs on:** Monitor's other info and warning lines, the pages' warnings among them. Debug lines are written at INFO, because Torch's own rules drop anything lower.
