# Comparison

**In short:** this page says what Monitor does, and how it fits beside other tools you may already use. Read it to decide whether you need Monitor.

## On this page

- [Do you need it?](#how-to-choose)
- [Beside other tools](#beside-other-tools)
- [What Monitor does](#what-monitor-does)

## How to choose

| You | Do this |
|---|---|
| Want to know why a server lags | Use Monitor. Start with `!monitor diagnose`. See [Find lag](Find-lag). |
| Run Magnetar servers under Quasar | Use Quasar's own monitoring and Monitor together. Monitor shows what causes the lag. |
| Run Magnetar servers without Quasar | Use Monitor's Magnetar plugin alone. It answers every chat command, and keeps about one hour of history in memory. |
| Run Torch servers | The supported Monitor does not run on them. See below. |

## Beside other tools

Each tool's own documentation says best what that tool does, so this page doesn't describe them for it.

- **Quasar's own monitoring** comes with Quasar. Monitor works beside it on the same servers, and changes nothing in it.
- **Quasar's own sim speed alerts** can post to Discord too. If both post to the same channel, one lag event gives two messages. Give Monitor a channel of its own.
- **Torch servers** don't run Magnetar plugins, so the supported Monitor doesn't run on them. A Torch build exists as source code, but it is not supported. See `docs/Torch.md` in the source.

## What Monitor does

Words such as run, game thread and incident are explained in the [Glossary](Glossary).

### Where it runs and how you use it

| Feature | Monitor |
|---|---|
| **Runs on** | Magnetar servers (Windows Legacy and Interim, Linux Interim), with Quasar or alone |
| **How you use it** | Chat commands `!monitor ...`, and the **Monitor** page in Quasar |
| **Several servers on one page** | The [All servers view](All-servers-view), and the [Universe view](Universe-view) for clusters |
| **Charts** | The Monitor page and [Full charts](Lag-full-charts) |
| **Licence** | MIT |

### What it records all the time

| Feature | Monitor |
|---|---|
| **Sim speed** | Every second |
| **History kept** | 1 to 7 days in Quasar (3 by default), with every second for the last 6 hours. About 1 hour on a server without Quasar |
| **Where the frame goes** | A tree of more than 40 parts, always on, with "Self" time for each part |
| **CPU use** | **Server CPU** on a server's Full charts, a **CPU %** column in the table of Full charts for all servers, and `CpuPercent` in the [API](API) |
| **Memory use** | Yes, with garbage collection counts |
| **The world** | Players, PCU, grids and entities, plus blocks, blocks by type, stations and ships, factions, characters, floating objects, and concealed grids and blocks |
| **Player ping** | For each player, and the average and the worst |
| **Network** | `!monitor net` and the **Network** tab: data sent and received, RPCs, and each player's traffic and queue. **RPCs sent** is a table there. Its chart is on Full charts |
| **What is normal for this hour** | Baselines for each hour of the day |

### How it finds what costs time

| Feature | Monitor |
|---|---|
| **Time per grid, block type, block definition, entity type, player and faction** | In runs, in background totals and in history |
| **Scripts, session components, game logic, grid callbacks** | Yes |
| **Mods and plugins** | Time by mod and by plugin, with each plugin's own update, and the parts inside each one |
| **Physics clusters** | `!monitor physics`. Clusters are timed one at a time through the game's own code, and the time this adds is limited. Only on request |
| **Game thread and worker threads** | Rows are labelled Main, Worker or Mixed. Runs show how long the game thread waited for workers. Thread changes are marked. See [Thread tracking](Thread-tracking) |
| **Filters for a run** | `--grid`, `--entity`, `--this`, `--player`, `--faction`, `--block`, `--noblocks`. Also `--top`, `--secs`, `--gps`, `--details` and `--alloc` |
| **Unknown options** | Refused, so a typing mistake can't measure the wrong thing |
| **Look inside a method** | `!monitor drill` and the **Inside** tab, with no help from the method's author |
| **Patches by other plugins** | Lists which plugins patch which game methods. An audit measures what those patches cost |

### How it tells you

| Feature | Monitor |
|---|---|
| **Lag alerts** | When the server lags, Monitor starts a run, keeps the evidence, tells admins in the game, and can post the cause to Discord. See [Lag alerts and incidents](Lag-alerts-and-incidents) |
| **Incidents** | Start, end, worst frames, slowest calls and the run |
| **Join hitch** (a long frame when a player spawns) | Recognised, and not counted as lag. See [Join hitch](Join-hitch) |
| **Commands for players** | `!monitor mine` and `!monitor test`, for the player's own grids only, with limits |
| **API for other plugins** | `IMonitorApi` for Quasar plugins, and topics on PluginSdk's message channel for Magnetar server plugins. See [API](API) |

---

**Next:** [Install](Install) · **See also:** [Features](Features), [FAQ](FAQ), [Find lag](Find-lag)
