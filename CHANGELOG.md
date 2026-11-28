# Changelog

What changed in each release, for server admins and plugin authors. The wiki has the details.

## 0.1.0

### Update both parts together

- The history format changed (from `MNH4` to `MNH5`). Monitor on the servers and the Quasar plugin now exchange history only when both come from this version. Until both are updated, Quasar gets no new history, incidents or lag alerts from that server, and Quasar's lag settings don't reach it, so it keeps Monitor's defaults. Update the Quasar plugin and every server's Monitor, then restart Quasar and the servers.

### For admins

- **Monitor needs Magnetar 2.4.2.1 or newer,** because it uses Magnetar's plugin services.
- **Lag has to recover before it can trip again.** A new setting, **Recovered above** on the Incidents tab (0.95 by default): after a trip on sim speed or frame time, lag can't trip again until sim speed is back over it, whatever the cooldown. So one long stretch of lag is one alert. An incident closes after 60 seconds in a row above it, with frames under their limit.
- **The lag cooldown is now 300 seconds by default, down from 900.** The cooldown (**At most every** on the Incidents tab) is the least time between two lag trips, spikes included, whether or not a run follows. Saved settings that had a cooldown of 900, the old default, move to 300 by themselves. Any other value stays.
- **Two Advanced measurements, both off by default.** **Not running** shows how long the game thread was off its CPU core in the middle of a frame, for any reason. **Who allocates** shows which code makes the memory garbage that leads to garbage collection pauses. Turn them on under **Advanced** on the Incidents tab, or with `!monitor advanced`. See the wiki page Advanced.
- **A mod's code shows under the mod's name.** A mod whose scripts are session components, which is most script mods, showed as `Plugin: 3154371364.sbm_CoreSystems`, with the mod's Workshop number in the name. It now shows as `Mod: WeaponCore - 3.0`, in every list, in chat and on the Mods tab. History kept before the update keeps the old name for those rows.
- **Scripts and plugins now show what they allocate.** With Who allocates on, the script list shows each script's own allocated memory, and each plugin's Update is counted for that plugin. `--alloc` and `!monitor top allocs` include scripts. A script's memory is also part of whatever ran it, so don't add the script list to the grid list.
- **`--noblocks` is refused for `blocktypes`, `blocks` and `scripts`.** Every row in those lists is a block, so with it they always answered "Nothing recorded". Their help no longer offers it.
- **`--takeme` says when the way back is forgotten.** `--takeme=N` now says `--takeme=done` works unless you run physics or diagnose again first, and `--takeme=done` with no spot to go back to says why.
- **A drill-down that reads high says by how much,** as a share of the method's own time, instead of a figure in ms/f that could read 0.00.
- **A switch given a value is refused.** A switch such as `--gps`, `--this` or `--details` is on when it's there, so `--gps=off` used to turn it on. Now the reply says to leave it out or write just `--gps`.
- **Logging.** With **Debug logs** off, Monitor writes errors, plus a few lines an admin must always see: notes on who asked Monitor to change a live server (at Info), and problems such as call sites it couldn't patch (at Warning). On Quasar, these notes are written at Information, or at Warning when Quasar writes nothing lower, and at Error only when Quasar is set to write errors alone. Page-started look-insides and audits are now logged too. A failure that can keep coming back, such as writing history, is written at most once every 10 minutes.
- **`!monitor trigger off` lasts until the server restarts or Quasar sends its settings again.** Quasar sends them whenever anyone saves Monitor's settings.
- **New commands:** `!monitor census` (what's in the world, from the latest census), `!monitor stop` (ends a run without a result), `!monitor watch` (the same as `trigger`) and `!monitor debug` (Debug logs on one server).
- **The Servers tab is gone.** Pick **All servers** in the server list for every server on one page.
- **Links in Discord alerts.** Set **Quasar address for links in alerts** under Discord alerts, and each post links to its incident.
- **New charts:** **Grids: stations and ships** and **Blocks by type** on the World tab, and **Where the time goes, by block type** on the Costs tab.
- **On a standalone Magnetar server,** Magnetar now keeps shared plugin state in its `PluginState` folder (`records.json` and `owner.lock`), because Monitor offers its API to other plugins there. Monitor itself still writes no files on the server.
- **Torch build (not supported):** `Monitor.zip` now holds Monitor's `LICENSE` and uPlot's licence (`uPlot-LICENSE`), because the board's uPlot is built into the DLL. `!monitor watch`, `trigger`, `debug` and `advanced` now save the choice in Monitor's settings, so it lasts through restarts. Every log line goes under the logger name `Monitor`. Lines from the pages and the shared history and chart services have the part of Monitor that wrote them in brackets at the front. The worker's lines, such as patching, measuring and start-up, don't.
- **A webhook is saved only if it can be posted to.** The id and the thread must be digits, the token letters, digits, `-` or `_`, and extra path parts are refused. One that was saved earlier and doesn't pass is dropped when the settings load.
- **A settings file that can't be read falls back to the defaults,** with 7 days of history, and the damaged file is kept beside it as `settings.json.damaged-` and the time.
- **"Sim speed under" tops out at 0.98.**
- **The Monitor page has an Open incident button,** and Discord gets a post when lag is still going and one for a freeze.
- **The board's tables can be reached with the keyboard,** the confirm dialog opens over the page with Cancel focused, and the "No data in this range" text is easier to read.
- **Garbage collection and allocation charts show the same units on every range.** Long ranges used to show the total for each minute beside per-second figures on short ones, so the same server read up to 60 times higher. Every range now shows per second.
- **Charts and the board send less.** Chart values are rounded to three decimals, which makes the data about 60% smaller, and the board's tables, legends, gauges and tiles are only redrawn when their figures change, so a selection or a focused link is kept.
- **A history file that can't be read for a moment is no longer replaced by a fresh start.** If where collection got to can't be read, nothing is stored until it can, so rows aren't collected and stored twice. A batch whose rows had impossible times is passed over, so the next pull starts after it.
- **Cancel on the shorter-history question puts the page back,** the question is named for screen readers, and Cancel has the focus. Save with an empty webhook box no longer deletes the webhook.
- **The board and the pages read out what the keyboard chooses.** Choosing a heatmap row or a treemap box from the keyboard is announced, status messages are announced when they change, help links and row buttons say what they are for, and a stale server address on the board offers a link to every server.
- **Names in Discord alerts are plain text.** A grid, player, script, server or cluster name shows as it was typed: links, formatting, and channel or role syntax in a name no longer work inside an alert.
- **The wiki has a guide to finding lag.** Find lag walks from the frame to the cause with real replies, ten guides cover scripts, grids and players, mods and plugins, physics, the network, memory, lag that comes and goes, looking inside a method, the full charts and a player's own grids, and five example pages show every option, every setting and every tab.
- **Heatmaps and treemaps on the full board.** Dragging across a heatmap zooms the whole board. Clicking a heatmap row, or choosing it with Up, Down and Enter, shows only that row. Clicking a treemap box that holds parts, or choosing it with the arrow keys and Enter, opens it, and Escape goes back.
- **One drag, one request.** Zooming a time chart used to ask for the whole board once for each chart on the page. It asks once, and a zoom that fails is tried again.
- **Server ids with capital letters get their own folder name.** A hash is added, as for ids with other characters, so `EU` and `eu` can't share history on Windows. Existing folders are renamed the next time Quasar starts.
- **A server whose clock is far ahead no longer breaks collection.** Rows dated more than a day ahead are skipped, with one warning in ten minutes. A pull ends after ten seconds, and a batch over 128 KB is refused.
- **Settings and saved runs are readable by their owner alone on Linux,** because the settings hold the Discord webhook. Treat `settings.json`, and every copy Monitor keeps of it, as a secret.
- **The board page has a Content-Security-Policy.** It loads only its own files, and its colours are set from script.
- **Things to know about, not changed:** on the Torch build the board's address, which holds its secret, is on the browser's command line while it opens, so another user of the same machine can read it. Every Quasar viewer sees every server, because Quasar has no per-server access. A player's `!monitor test` starts a timed run, limited by a cooldown for the player and a gap for the server.

### For plugin authors

- **Server plugins on Magnetar now reach Monitor through Magnetar's plugin message channel** (PluginSdk's `PluginCluster`), by topic, with JSON in and out. Nothing of Monitor's loads into your plugin, so it still loads when Monitor isn't installed. **`MonitorServerApi.Current` is now always null on Magnetar**, so a Magnetar plugin that used it must move to the topics. See `docs/PublicApi.md` and `samples/ServerApiConsumer`.
- API version 6: `IMonitorApi` stays at 5, and `IMonitorServerApi` is now 5. Adds `MonitorTopics`, `MonitorMessageReply<T>`, the request records and `MonitorServerApi.Unregister`. No type or member was removed. Quasar plugins are unchanged.
- API version 5 added `NotRunningMs` on runs and `AllocKb` on rows. Both are null when their Advanced setting was off.

### For developers

- `tests/LiveTest` runs Monitor for real in Docker: Quasar with a Magnetar server, a world made from the game's templates with programmable blocks running scripts, the Workshop mod WeaponCore, and a Playwright browser tour with an axe-core accessibility scan that passes or fails. It checks looking inside a method that runs on every frame, the `!monitor` chat commands, and `!monitor mine` and `!monitor test` for a player, which a small test-only Magnetar plugin (`tests/LiveTest/probe`) makes inside the server because a container has no game client. The same plugin can be made to cost time, so the plugin lists have something in them. Two steps that are not in the default run, `examples` and `views`, save the replies and screens that the wiki's guides show. `python tests/LiveTest/livetest.py all` runs all of it, and its README says what it needs.
- Chart building, history reads and the board's browser code allocate less: group totals are summed in one pass, a frame's parts are split into buffers the caller owns, history rows share their names, files are pre-sized, and the heatmap and treemap are drawn into a kept layer so a pointer move only draws the outline. No unsafe code is used.
- `tools/Package-Local.ps1` builds into a temporary folder and replaces the package only when everything has built, so a failed build leaves the installed package as it was. It refuses a destination that is the repository, a folder holding it, or a link.
- `tools/BoardCheck` drives the full board in headless Chrome against a host that serves it, such as `samples/PreviewHost`: zoom, row focus, opening a treemap box, the keyboard, and the page's Content-Security-Policy.
- The offline tools that checked Monitor's patch sites and wrote its fingerprints (`SenX.Monitor.Verify` and `SenX.Monitor.Torch.Lock`) are gone. PatchCheck, a separate project, does that now, and Monitor's own offline checks run through it. See "After a game update" on the wiki's Install page.
