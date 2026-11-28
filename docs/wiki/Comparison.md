# Comparison

This page says what Monitor does, and how it sits beside the other tools an admin may already use. Each tool's own documentation says best what that tool does, so this page doesn't describe them for it.

## Beside other tools

- **Quasar's own monitoring** comes with Quasar. Monitor works beside it on the same servers, and changes nothing in it.
- **Quasar's own sim speed alerts** can post to Discord too. If both post to the same channel, one lag event gives two messages. Give Monitor its own channel.
- **Torch servers** don't run Magnetar plugins, so the supported Monitor doesn't run on them. A Torch build exists as source code, but it is not supported. See `docs/Torch.md` in the source.

## What Monitor does

| Feature | Monitor |
|---|---|
| **Runs on** | Magnetar servers (Windows Legacy and Interim, Linux Interim), with Quasar or alone |
| **How you use it** | Chat commands `!monitor ...`, and the Monitor page in Quasar |
| **Sim speed over time** | Every second |
| **CPU use** | **Server CPU** on a server's Full charts, a **CPU %** column in the table of Full charts for all servers, and `CpuPercent` in the API |
| **Memory use** | Yes, with garbage collection counts |
| **Players, PCU, grids and entities over time** | Yes, plus blocks, blocks by type, stations and ships, factions, characters, floating objects, and concealed grids and blocks |
| **Player ping** | For each player, and the average and the worst |
| **History kept** | 1 to 7 days in Quasar (3 by default), with seconds for 6 hours. About 1 hour on a server without Quasar. |
| **Where the frame goes** | A tree of more than 40 parts, always on, with "Self" time for each part |
| **Time per grid, block type, block definition, entity type, player and faction** | In runs, in background totals and in history |
| **Scripts, session components, game logic, grid callbacks** | Yes |
| **Mods and plugins** | Time by mod and by plugin, with each plugin's own Update, and a page for each mod's parts |
| **Physics clusters** | `!monitor physics`. Clusters are timed one at a time through the game's own code, and the time this adds is limited. Only on request. |
| **Network** | `!monitor net` and a Network page: data sent and received, RPCs, and each player's traffic and queue |
| **Game thread and worker threads** | Rows ordered by time are labelled Main, Worker or Mixed. Runs show how long the game thread waited for workers. Thread changes are marked. See [Thread tracking](Thread-tracking). |
| **Filters for a run** | `--grid`, `--entity`, `--this`, `--player`, `--faction`, `--block`, `--noblocks`, `--top`, `--secs`, `--gps`, `--details`, `--alloc` |
| **Unknown options** | Refused, so a typing mistake cannot measure the wrong thing |
| **Commands for players** | `!monitor mine` and `!monitor test`, for the player's own grids only, with limits |
| **Look inside a method** | `!monitor drill` and the Inside tab: any method, with no help from its author |
| **Patches by other plugins** | Lists which plugins patch which game methods. An audit measures what those patches cost. |
| **Lag alerts** | A lag trip starts a run, keeps the evidence, tells admins in the game, and can post the cause to Discord. See [Lag alerts and incidents](Lag-alerts-and-incidents). |
| **Lag incidents with evidence** | Start, end, worst frames, slowest calls and the run |
| **Join hitch** (a long frame when a player spawns) | Recognised, and not counted as lag. See [Join hitch](Join-hitch). |
| **What is normal for this hour** | Baselines for each hour of the day |
| **Several servers on one page** | The [All servers view](All-servers-view) |
| **Charts** | The Monitor page and Full charts |
| **API for other plugins** | `IMonitorApi` for Quasar plugins, and topics on PluginSdk's message channel for Magnetar server plugins. See [API](API). |
| **Licence** | MIT |

## How to choose

- **You run Magnetar servers under Quasar:** use Quasar's own monitoring and Monitor together. Monitor shows what causes lag.
- **You want to know why a server lags:** use Monitor. Start with `!monitor diagnose`.
- **You run Magnetar servers without Quasar:** the Magnetar plugin alone answers every chat command, and keeps about one hour of history in memory.
