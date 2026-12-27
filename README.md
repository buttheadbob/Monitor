# Monitor

Monitor shows what slows down a Space Engineers dedicated server.

It measures the server while the server runs, and it keeps working during the worst lag. It tells you which grids, blocks, scripts, mods and players cost the most time.

![The Monitor page in Quasar, Overview tab, with a sim speed gauge, number tiles and a chart of what uses the frame](https://raw.githubusercontent.com/wiki/buttheadbob/Monitor/images/overview.png)

*The Overview tab in Quasar, on a test server.*

**Status:** released, on MagnetarHub and QuasarHub.

**Source:** https://github.com/buttheadbob/Monitor

## What it shows

- **Where frame time goes**: physics, grids, blocks, scripts, mods, plugins, session components, network and more, against sim speed.
- **Who costs the most**: grids with their owners, players, factions, block types and scripts.
- **Where the time goes, by block type**: every block type stacked over time, with the rest in one band, so the top is all the time blocks took.
- **What is built**: blocks by type over time, stations against ships, and `!monitor census` for the latest count in chat.
- **Lag, found by itself**: Monitor notices lag, measures it, and keeps the evidence as an incident, even at night. It can post to Discord.
- **Runs**: time every call for a few seconds, the accurate way to find a lag cause.
- **History and charts**: up to 7 days, for each server, for all servers on one page, and for a world that several servers run together.
- **Network**: what is sent, to whom, and players whose queue keeps growing.
- **Patches and Inside**: which plugins change the game's methods, what that costs, and what a method spends its time on.
- **Chat commands** for admins, and `!monitor mine` and `!monitor test` for players.
- **An API** for other plugins.

## Supported platforms

| Part | Where it runs | What it does |
|---|---|---|
| Magnetar plugin | On each server that uses the Magnetar plugin loader | Measures the server. Answers chat commands. Notices lag. |
| Quasar plugin | In the Quasar server manager | Keeps history. Draws charts. Opens incidents. Sends Discord alerts. |

The Magnetar plugin works alone too. Quasar adds the pages, history, incidents and alerts.

A Torch build exists as source code in `src/SenX.Monitor.Torch`. It is not supported and gets no new features. See [docs/Torch.md](docs/Torch.md).

## Where to start

Monitor needs Quasar 1.8.22 or newer, and Magnetar 2.4.2.3 or newer on the servers, because it uses Magnetar's plugin services.

All instructions are in the wiki:

- [Install](https://github.com/buttheadbob/Monitor/wiki/Install): put Monitor in Quasar and on your Magnetar servers.
- [What lag is](https://github.com/buttheadbob/Monitor/wiki/Lag-explained): the numbers, in plain words.
- [Quick start](https://github.com/buttheadbob/Monitor/wiki/Quick-start): find out what is slow in five minutes.
- [The wiki's home page](https://github.com/buttheadbob/Monitor/wiki) lists every page: commands, the Quasar pages, lag alerts, settings, the API and troubleshooting.

## Security notes

Monitor makes a few calls into the operating system. They are all in one file, `src/SenX.Monitor.Magnetar/Native/OsTrace.cs`. Each one only reads timing. None writes outside Monitor's own memory, and none needs extra rights. The Magnetar and Quasar plugins never start a process. The Torch build opens the admin's own browser when they press **Open full charts**, and serves those charts on `127.0.0.1` only (see [docs/Torch.md](docs/Torch.md)).

| System | Call | What it reads |
|---|---|---|
| Windows | `GetCurrentThread` (kernel32) | A handle to the calling thread. It needs no closing. |
| Windows | `QueryThreadCycleTime` (kernel32) | How many CPU cycles the calling thread has run. |
| Linux | `clock_gettime` (libc), with the thread CPU-time clock | How much CPU time the calling thread has used. |
| Linux | `syscall` (libc), only for `gettid` | The calling thread's id. |

The Torch build compiles the same file, `Native/OsTrace.cs`, so it makes the same calls.

On Linux, `gettid` is called only on x64, because the system call's number is different on other processors. On any other processor Monitor makes none of the Linux calls, and "Not running" shows as not available.

On Linux, Monitor also reads one file: `/proc/self/task/<thread id>/schedstat`, for how long the game thread waited for a CPU core. When the world is ready, Monitor makes these calls once: on Windows, for 20 ms off the game thread, to match CPU cycles to the clock; on Linux, to read the game thread's id. After that, the calls run only while the Advanced "Not running" setting is on.

On Linux, a timer ticks once a second from when the world is ready. While "Not running" is off, each tick only checks the setting and returns. It reads no file and makes no call. While it is on, each tick reads `schedstat` once. If that read fails, the timer stops for good, the wait for a core shows as not available, and the rest of Monitor carries on. If setting the calls up fails, Monitor logs it, "Not running" shows as not available, and the rest carries on.

The Advanced "Who allocates" setting makes no system call. It reads the .NET runtime's own count of the bytes each thread has allocated. Where the runtime can't give that count, Who allocates can't be turned on, and Quasar shows it as n/a.

### What Monitor sends out

Monitor sends only Discord posts, and only when a webhook is set. They go from Quasar, or from the server itself in the Torch build. A webhook URL is saved only when its host is `discord.com`, `ptb.discord.com`, `canary.discord.com` or `discordapp.com`, it uses https, and its path starts with `/api/webhooks/`. Every post goes to `https://discord.com/api/webhooks/`, with only the webhook's id, token and thread taken from the saved URL: the id and thread must be digits, and the token only letters, digits, `-` and `_`, so nothing saved can send a post anywhere else. Each post can contain:

- the server's name, and its cluster's name;
- grid names, with their owners' names and faction tags;
- mod, script and session component names, and the slowest calls;
- sim speed, frame times and when the lag started and ended;
- a link to the incident, only when an admin has set **Quasar address for links in alerts** under Discord alerts in Quasar. Without it, posts have no link. The Torch build has no box for it, so its posts have no link.

Mentions are turned off in every post, so a grid called "@everyone" can't ping anyone.

### What Monitor writes to disk

Quasar keeps everything in the `monitor` folder inside its install folder:

- `settings.json`: the settings, with a `Version` field that says which defaults the file was saved with. It also holds the Discord webhooks, which are never sent back to a page. If `settings.json` is damaged, a copy is kept beside it as `settings.json.damaged-` and the time, and never removed.
- One folder per server, with `server.json`, `position.json` and `runtime.json`, and history in tiers: `seconds` (one file an hour), and `minutes`, `groups`, `allocs`, `others`, `census`, `blocktypes`, `playersbyid`, `factionsbyid` and `markers` (one file a day each). The player and faction files hold names with the game's ids. Versions before 1.0.0.1 kept them without ids in `players` and `factions`. Those are still read, and are deleted like the rest.
- In each server's folder, `runs` and `incidents` folders, with one JSON file per run or incident.

History older than the days you keep is deleted. The Torch build keeps the same files in its own folder under Torch's storage folder.

On a Magnetar server, Monitor writes no files of its own. On a standalone Magnetar server (one that is not part of a cluster), Monitor offers its API to other plugins through Magnetar's plugin services, so Magnetar keeps their shared state in its `PluginState` folder, as `records.json` and `owner.lock`. If those services don't start, Monitor writes a warning to the server log after about a minute.

### What --takeme changes in the game

`!monitor physics --takeme=N` moves the admin's own character to a cluster, the same way as the game's own admin teleport. In gravity it turns the character's jetpack on, so they don't fall. It also adds GPS markers for the cluster's grids, for that admin only. `--takeme=done` moves them back and removes the markers. A dead character can't be moved. The spot to go back to is forgotten when the admin respawns, disconnects or runs a new cluster list. Nothing else in the world changes.

Monitor never asks for more rights, and has no feature that changes them.

## License

AGPL-3.0 or later. See [LICENSE](LICENSE). It covers all of Monitor, the API and the samples too.

Monitor's charts use [uPlot](https://github.com/leeoniya/uPlot) 1.6.32 by Leon Sorokin, under the MIT licence. The unchanged release files and their licence are in `src/SenX.Monitor/wwwroot/lib/uplot`. The Torch build's `Monitor.zip` carries both licences: `LICENSE` and `uPlot-LICENSE`.
