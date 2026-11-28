# Commands

All commands start with `!monitor`. You can type them in the game chat, in the server console, or through a Discord bot that passes commands to the server.

The example replies on this page come from Monitor's own reply code. The names and numbers in them are made up.

## Who can use them

- Players can use `howto`, `mine` and `test`.
- Only admins can use the other commands.
- `mine` and `test` must come from a player in the game. The console and bots cannot use them.

## How replies look

A run replies twice: once when it starts, and once with the result. Other commands reply once. A long reply comes in several pages.

- **In the game,** each row shows its name, with the numbers on the next line. The game chat font cannot line up columns. Table rows and facts wrap at 46 characters, so a long name or a long row of numbers goes on to a second line. Titles, notes and other sentences are left whole, so they can be longer. The On column is left out, because Main and Work already show it, and Frame is a whole number, such as 23%.
- **In Discord and in the console,** each row shows the numbers first, then the name. The numbers line up in columns.

The same reply in both layouts:

```text
Background grids
Taken 12 s ago. A run gives accurate numbers.
Iron Hauler
   Main 1.84 Work 0.62 Peak 6.10
Outpost Kappa
   Main 1.20 Work 0.03 Peak 3.40
Main and Work are ms/f, Peak is ms.
```

```text
### Background grids
*Taken 12 s ago. A run gives accurate numbers.*
> `Main  Work  Peak   On` Name
> `1.84  0.62  6.10  M+W` Iron Hauler
> `1.20  0.03  3.40    M` Outpost Kappa
*Main and Work are ms/f, Peak is ms. On is M for the game thread, W for workers, M+W for both, and - where no time was recorded.*
```

In Discord, `###`, `**` and the backticks become headings, bold text and code. Names that players typed are made safe: a grid called `@everyone` cannot ping anyone.

## The columns

| Column | Meaning |
|---|---|
| Main | Time on the game thread, in ms per frame. Only this time can slow a frame. |
| Frame | Main as a share of the average frame. |
| Work | Time on worker threads, in ms per frame, added up over all workers. It can be more than a whole frame. |
| Peak | The slowest single call, in ms. |
| On | Where the time went: `M` the game thread, `W` worker threads, `M+W` both, `-` no time recorded. Discord and the console only. See [Thread tracking](Thread-tracking). |
| Calls/f | Calls per frame. |

---

## Player commands

### `!monitor howto`

A short help text about Monitor and what its numbers mean. It costs nothing.

### `!monitor mine`

Your 10 costliest grids, from the latest background total, then "And N more." if you have more. The totals at the end cover all your grids. It costs the server nothing.

```text
!monitor mine
```

In the game:

```text
Your grids
Estimates from a background total taken 12 s ago. !monitor test measures one properly.
Main and Work are ms/f. Frame is Main as a share of a frame. Rank 3/40 means 2 grids cost more.
Drill Rig 7
   Main 0.85 Frame 6% Work 0.91 Rank 3/1240
Small Scout
   Main 0.02 Frame 0% Work 0.00 Rank 211/1240
All your grids, game thread 0.87 ms/f
All your grids, share of frame 6.1%
All your grids, work 0.91 ms/f
```

- **Rank** is where the grid stands among all grids. "3/1240" means only 2 of 1240 grids cost more.
- It shows only your own grids, and it never names other players.
- If none of your grids did any work in the last 30 seconds, the reply is "None of your grids were in the latest total. A grid that does nothing costs nothing."

| When | Reply |
|---|---|
| You asked less than 5 s ago | "You can ask again in N s." |
| Admins turned detail off | "Admins have paused background totals, so there's nothing to read right now." |
| A run is going | "Monitor is busy measuring. Try again in N s." |

### `!monitor test`

Times one of your grids, with every call timed. Examples:

| You type | Monitor tests |
|---|---|
| `!monitor test` | The grid you sit in. You must sit at its controls. |
| `!monitor test Drill Rig 7` | Your grid with that name. |

First it replies "Measuring 'Drill Rig 7' for 5 s. Results follow when it's done." Then, 5 seconds later:

```text
Test of 'Drill Rig 7'
Measured 5.0 s, Sim speed 0.99
This grid
   Main 0.86 Frame 6% Work 0.94 Peak 1.32
-- Block types --
MyShipDrill
   Main 0.01 Frame 0% Work 0.71 Peak 0.40
MyCargoContainer
   Main 0.83 Frame 6% Work 0.12 Peak 0.22
-- Blocks --
LargeBlockDrill
   Main 0.01 Frame 0% Work 0.71 Peak 0.40
LargeBlockLargeContainer
   Main 0.83 Frame 6% Work 0.12 Peak 0.22
-- Scripts --
'PB Drill Control' in 'Drill Rig 7'
   Main 0.02 Frame 0% Work 0.00 Peak 0.31
Main and Work are ms/f, Peak is ms.
```

A test costs the whole server, so it has limits:

| Limit | Default | Reply when it stops you |
|---|---|---|
| How long a test runs | 5 s | |
| Time between two tests by the same player | 10 minutes | "You can test again in N s." A wait over 2 minutes reads like "9 min 43 s". |
| Time between any two tests on the server | 1 minute after the last one ends | "Someone else just ran a test. Try again in N s." |
| Time after any other run | 1 minute | "Another measurement is running or just ran. Try again in N s." |
| Lowest sim speed | 0.80 | "The server is busy, and a test would add to that. Try again when it's settled." |
| Which grids | Only grids you own | "You can only test your own grids." |
| A name search | Once every 5 s | "You can test again in N s." |

If no grid of yours has the name you typed, the reply is "No grid of yours has exactly that name. !monitor mine lists your grids." and "Names are searched at most every 5 s."

The reply never says whose run is going. While a run is going, a test gets "Another measurement is running or just ran. Try again in N s."

Admins can change these limits or turn the command off. See [Settings](Settings#player-settings).

---

## Admin commands: instant answers

These commands answer at once from what Monitor has already measured. They do not start a run, and they cost almost nothing.

### `!monitor status`

The server right now. Examples: `!monitor status`.

From a Discord bot:

```text
### Status
`Sim speed` **0.98**
`Frames/s ` **60**
`Simulated` **59**
`Frame p50` **11.40 ms**
`Frame p95` **15.10 ms**
`Frame p99` **18.70 ms**
`Frame max` **33.20 ms**
**Last hour**
`Sim speed` `█████████▅▅██████▇██████` 0.99
`Physics  ` `▂▂▂▂▂▂▂▂▂▅▅▂▂▂▂▂▂▂▂▂▂▂▂▂` 20%
`Entities ` `▃▃▃▃▃▃▃▃▃▃▃▃▃▃▃▃▃▃▃▃▃▃▃▃` 29%
**Where the frame went**
> ` ms/f` Part
> ` 0.40` Network
> ` 0.30` Plugins
> `10.20` Session
> ` 0.90`  Task wait
> ` 8.60`  Components
> ` 3.30`   Physics
> ` 1.20`   Entities before
> ` 3.70`   Entities after
> ` 0.50`  Multiplayer tick
**Memory**
`GC mode  ` **Server, SustainedLowLatency**
`Gen 0/1/2` **41 / 12 / 1**
`Allocated` **5120 KB/s**
**World**
`Players   ` **14**
`Factions  ` **9**
`Ping      ` **62.4 / 180 ms**
`Grids     ` **1240**
`Blocks    ` **412,880**
`PCU       ` **1,904,215**
`Characters` **16**
`Floating  ` **37**
`Voxels    ` **112**
**Monitor**
`Own cost          ` **0.01 ms/f**
`Detail timing     ` **0.08 ms/f**
`Detail mode       ` **Grouped**
`Clock pair        ` **21 ns**
`Overhead taken out` **11 ns/call**
`Timed call        ` **58 ns**
```

How to read it:

- **Frames/s** is how many frames ran in the last second. **Simulated** is how many of them moved the game forward.
- **Last hour** (Discord only) has one bar for each 2.5 minutes. The sim speed bar shows the worst second in that time, so a short dip still shows. The other bars show how much of the frame each part used.
- **Where the frame went** is the top of the frame tree. Indented parts are inside the part above them.
- **Ping** is the average and the worst player ping.
- **Own cost** is what Monitor itself costs each frame.
- **Gen 0/1/2** is how many garbage collections of each generation ran in the last second. Gen 2 is the full, slow one. **Allocated** is the memory the server allocated in that second. See [Glossary](Glossary).
- **Clock pair**, **Overhead taken out** and **Timed call** are what timing one call costs Monitor. They are for experts, and you can ignore them.

### `!monitor sim`

Best, worst and average sim speed. Add `--secs=N` for the time span, from 1 to 3600 seconds. The default is 10. A bare number gets "Write it as --secs=60.", and `--secs 60` gets "Write --secs=60, with = and no space."

| You type | Covers |
|---|---|
| `!monitor sim` | The last 10 seconds |
| `!monitor sim --secs=300` | The last 5 minutes |
| `!monitor sim --secs=3600` | The last hour |

```text
Sim speed
Over 300 s, Best 1.00, Worst 0.71
Average 0.96, Worst frame 212.40 ms
```

### `!monitor frames`

Where frame time went, as a tree, and how much time is left in a frame. Takes `--secs=N`, up to 3600.

```text
!monitor frames --secs=60
```

```text
### Frame time
`Over           ` **60 s**
`Sim speed      ` **0.98**
`Left in a frame` **4.10 ms**
> ` ms/f` Part
> ` 0.12` Invoke queue
> ` 0.40` Network
> ` 0.30` Plugins
> `11.60` Session
> ` 0.90`  Task wait
> ` 0.20`  Parallel callbacks
> ` 9.80`  Components
> ` 3.30`   Physics
> ` 1.20`   Entities before
> ` 4.90`   Entities after
> ` 0.50`  Multiplayer tick
```

**Left in a frame** is 16.67 ms minus the average frame. When it falls near 0, the server starts to lag.

### `!monitor net`

What crosses the network, and for whom. Takes `--secs=N`, up to 3600.

```text
!monitor net --secs=60
```

```text
### Network
`Over     ` **60 s**
`Sending  ` **412.5 KB/s**
`Receiving` **38.2 KB/s**
`RPCs in  ` **96.0 /s**
**What's being sent**
`State sync ` **61%**
`Events     ` **22%**
`Replication` **14%**
`Other      ` **3%**
**Players**
> `To them  From them  RPC/s  Ping  Queue` Player
> `   48.2        3.1      9    45    0.0` Player One
> `   40.7        2.8      7    88    0.0` Player Two
> `   36.9        4.0     12   190  212.5` Player Three
*To them and From them are KB/s, Ping is ms, Queue is KB.*
**Biggest events sent**
> `KB/s  Events/f` RPC
> `31.4       0.8` MyCubeGrid.OnGridChangedRPC
> `12.0       2.1` MyInventory.OnInventoryContentChanged
```

**State sync**, **Events**, **Replication** and **Other** split what the server sends by kind: positions and movement, sent again and again; RPCs, the game's single events; things coming into and leaving a player's view, which is large when grids stream in; and the rest.

**To them** is what the server sends to that player, and **From them** is what it receives. **Queue** is data waiting to be sent to that player. Here Player Three has 212.5 KB waiting. If it keeps growing, that player cannot receive data fast enough. This often explains rubberbanding while sim speed is 1.00.

### `!monitor top LIST`

The latest background total for one list. LIST is one of `grids`, `blocktypes`, `blocks`, `players`, `factions`, `entities`, `session`, `logic`, `callbacks`, `rpcs`, `rpcssent`, `scripts`, `mods` or `allocs`.

| You type | Shows |
|---|---|
| `!monitor top grids` | The costliest grids |
| `!monitor top mods` | The costliest mods and plugins |
| `!monitor top rpcssent` | The biggest RPCs the server sent, in KB/s and events per frame |
| `!monitor top allocs` | The code that allocated the most memory: up to 5 rows each for grids, block types, scripts, session components, game logic, callbacks and mods. Needs [Who allocates](Advanced#who-allocates). |

```text
### Background grids
*Taken 12 s ago. A run gives accurate numbers.*
> `Main  Work  Peak   On` Name
> `1.84  0.62  6.10  M+W` Iron Hauler
> `1.20  0.03  3.40    M` Outpost Kappa
> `0.05  0.91  1.20  M+W` Drill Rig 7
*Main and Work are ms/f, Peak is ms. On is M for the game thread, W for workers, M+W for both, and - where no time was recorded.*
```

Background totals are cheap estimates for trends. To find the cause of lag, use a run.

A total keeps the top of each list. The time of the rows it leaves out is only on the Costs tab's top chart, so `top` never shows it as a row.

### `!monitor census`

What's in the world, from the latest census. A census runs every 30 seconds, so this answers at once and costs the game nothing. It shows grids, how many are stations and how many are ships and other moving grids, blocks, PCU, concealed grids and blocks, and the 10 most common block types.

A block type is the game's kind of block, so every assembler counts as "Assembler", whatever its size or mod. Armor and other blocks with no logic aren't counted by type, so they have one line of their own. On a cluster, each node counts the grids it holds.

From a Discord bot:

```text
### World census
*From the census 25 s ago.*
`Grids                       ` **1,250**
`Stations                    ` **400**
`Ships and other moving grids` **850**
`Blocks                      ` **412,880**
`Armor and simple blocks     ` **301,200**
`PCU                         ` **1,904,215**
`Concealed grids             ` **300**
`Concealed blocks            ` **96,400**
**Most common block types**
> ` Blocks` Block type
> `120,000` ConveyorConnector
> ` 40,000` Thrust
> ` 30,000` InteriorLight
> ` 15,000` CargoContainer
> `  7,000` BatteryBlock
> `  6,000` SolarPanel
> `  3,000` LargeGatlingTurret
> `  2,000` Cockpit
> `  1,000` ShipConnector
> `    900` Assembler
```

In game chat, each block type is its name with its count under it.

### Other instant commands

| Command | What it shows |
|---|---|
| `!monitor health` | Monitor's own patches, titled "Monitor health": how many methods, how long patching took, and how many patch sites are ok (a patch site is one call target in one method, and can cover the same call more than once), drifted, unavailable, taken over by another plugin, or left alone. It lists at most 10 problems, then "And N more. The server log lists them all." |
| `!monitor patches` | Which other plugins patch the game, and how many methods and patches each has. The Patches tab in Quasar lists the methods. |
| `!monitor sites` | For experts: call counts and sampling for each measuring point. |
| `!monitor cleangps` | Removes the GPS markers that Monitor sent you. The reply is, for example, "Removed 3 markers." |

---

## Admin commands: runs

A run times every call on the server for `--secs=N` seconds (10 by default). Runs give the most exact answers. They make the server a little slower while they last, and every reply says by how much.

When you start a run, Monitor replies at once, for example "Measuring grids for 10 s, with every call timed. Results follow when it's done." The result follows when the run ends. A run longer than 120 s also says "Nothing else can measure until it ends. !monitor stop ends it."

Only one run can go at a time. If one is going, the reply says whose it is:

| What is going | Reply |
|---|---|
| Another admin's or player's run | "Player Two's grids run is going, about 25 s left. Try again after it." |
| Monitor's own run after it noticed lag | "Monitor's own lag run is going, about 4 s left. Its result goes to the Incidents tab." |
| A run that is finishing | "A run is finishing. Try again in a few seconds." |
| The server is paused | "The server is paused, so there's nothing to measure." |
| Monitor has shut itself down after an error | "Monitor has shut itself down, so it can't measure. The server log says why. A restart starts it again." |

`!monitor stop` ends a run that is measuring. See [settings](#admin-commands-settings).

### The facts at the top of every run

```text
### Grids
`Measured     ` **10.0 s**
`Frames       ` **582**
`Sim speed    ` **0.97**
`Frame avg    ` **14.20 ms**
`Frame worst  ` **41.30 ms**
`Timing cost  ` **0.42 ms/f**
`Main waiting ` **1.85 ms/f on workers**
`Parallel work` **6.10 ms/f across workers**
```

With [Not running](Advanced#not-running) on, one more fact follows: `Not running`, in ms/f.

| Fact | Meaning |
|---|---|
| Measured | How long the run measured. |
| Frames | How many frames moved the game forward (simulated frames). |
| Sim speed | Average sim speed during the run. |
| Frame avg, Frame worst | The average and the slowest frame. |
| Timing cost | How much Monitor's timing added to each frame. The numbers in the reply include it. |
| Main waiting | How long the game thread waited for worker threads, per frame. This is the only way worker time slows a frame. It can read a little high, because it includes handing out the work. |
| Parallel work | Time on worker threads in the game's parallel updates, added up over all workers, per frame. It is not frame time. |

Warnings can follow the facts, for example "The server paused, so the run stopped early." or "Only 98.5% of measured time fitted in the tables, so some rows read low."

### Options

Write options after the command, for example `!monitor grids --secs=20 --top=5`.

| Option | What it does | Default and limits |
|---|---|---|
| `--secs=N` | How many seconds to measure. | 10. From 1 to 600. |
| `--top=N` | How many rows in each list. | 10. From 1 to 50. |
| `--grid=ID` | Only this grid and its blocks. `--entity=ID` is the same. | |
| `--this` | Only the grid you control now. You must sit at its controls. | |
| `--player=NAME` | Only blocks this player owns. NAME is a name, an identity ID, or `sid/STEAMID`. | |
| `--faction=TAG` | Only blocks owned by members of this faction. TAG is a tag, a name or a faction ID. | With `--player`, both must match. |
| `--block=TYPE` | Only blocks whose class name contains this text, for example `--block=Drill`. | Not with `--noblocks`. |
| `--noblocks` | Only the grids' own updates, without their blocks. | `grids`, `players` and `factions` only. Not with `--block`. |
| `--details` | Each grid's entity ID, owners and their factions, for example "Iron Hauler #144115188075855873 (Player One [HLR])". | `grids` and `diagnose` only. |
| `--gps` | Sends you GPS markers for the grids in the list. | `grids` only, and only from a player. |
| `--alloc` | Orders the list by memory allocated, in KB per frame (the Alloc KB/f column), instead of by time. Needs [Who allocates](Advanced#who-allocates); without it, Monitor refuses before it starts measuring. | `grids`, `blocktypes`, `blocks`, `players`, `factions`, `scripts`, `session`, `entities`, `logic`, `callbacks` and `mods`. |

A name with spaces works as it is: `--player=Player One`.

Monitor refuses an option it does not know, or one that does not fit the command, so a typing mistake cannot measure the wrong thing. For example:

| You type | Reply |
|---|---|
| `!monitor blocks --details` | "--details only works with grids and diagnose." |
| `!monitor blocks --noblocks` | "--noblocks leaves out every block, so this list would be empty. It works with grids, players and factions." `blocktypes` and `scripts` say the same, because every row there is a block. |
| `!monitor sim --secs 30` or `!monitor grids --secs 30` | "Write --secs=30, with = and no space." |
| `!monitor rpcs --sec=30` | "Unknown option '--sec=30'. This command takes --secs=N --top=N." Each command lists its own options. |
| `!monitor grids --grid=Iron` | "--grid needs a grid's entity id. !monitor grids --details shows each grid's id." |
| `--this` from the console or a bot | "--this only works for a player in the game. Use --grid=ID." |
| `--player=Bob`, when two identities are called Bob | "2 identities are called 'Bob'. Use sid/STEAMID or the identity id." |
| `!monitor grids --gps=off` | "--gps doesn't take a value. Leave it out to keep it off, or write just --gps." A switch such as `--gps`, `--this`, `--details`, `--noblocks` or `--alloc` is on when it's there, so it never takes `=`. |

The filters (`--grid`, `--this`, `--player`, `--faction`, `--block`, `--noblocks`) do not work with `diagnose`, `physics`, `session`, `entities`, `logic`, `callbacks`, `rpcs` or `mods`, because those rows do not belong to one grid or owner. `--noblocks` also does not work with `blocktypes`, `blocks` or `scripts`, because every row there is a block.

### `!monitor diagnose`

Times everything, then shows the frame and the top of every list. This is the first command to use when the server lags. It takes `--secs`, `--top` and `--details`.

| You type | Does |
|---|---|
| `!monitor diagnose` | 10 seconds, top 10 of every list |
| `!monitor diagnose --top=3` | A shorter reply. In the game, without `--top`, each list already shows 3 rows. |
| `!monitor diagnose --secs=30 --details` | A longer run, with grid owners |

The start of a reply, from a Discord bot (with `--top=2`; the full reply goes on to factions, scripts, session components, RPCs received and sent, mods and plugins, and clusters):

```text
### Diagnosis
`Measured     ` **10.0 s**
`Frames       ` **582**
`Sim speed    ` **0.91**
`Frame avg    ` **18.30 ms**
`Frame worst  ` **64.20 ms**
`Timing cost  ` **0.42 ms/f**
`Main waiting ` **1.85 ms/f on workers**
`Parallel work` **6.10 ms/f across workers**
*Every call was timed. Main and Work are ms/f, Peak is ms. On is M for the game thread, W for workers, M+W for both, and - where no time was recorded.*
**Frame**
> `ms/f  Frame` Part
> `4.10  22.4%` Physics
> `2.20  12.0%` Entities before
> `7.60  41.5%` Entities after
> `0.40   2.2%` Network
> `0.50   2.7%` Replication
> `0.30   1.6%` Plugins
**Top grids**
> `Main  Frame  Work  Peak   On` Grid
> `3.20  22.5%  1.10  9.04  M+W` Iron Hauler (2210 blocks)
> `1.75  12.3%  0.02  4.80    M` Outpost Kappa (5121 blocks)
**Top block types**
> `Main  Frame  Work  Peak  On` Block type
> `2.10  14.8%  0.00  3.10   M` MyAssembler
> `1.40   9.9%  0.00  2.20   M` MyRefinery
**Top players**
> `Main  Frame  Work  Peak   On` Player
> `3.90  27.5%  1.20  9.04  M+W` Player One (4 grids)
> `2.00  14.1%  0.10  4.80    M` Player Two (11 grids)
```

How to read it: "Entities after" uses 41.5% of the frame, and Iron Hauler alone uses 22.5%. A good next step is `!monitor grids --grid=ID` for that grid, or `!monitor blocktypes`.

Some lists overlap, so do not add them together. A script that runs on its own schedule (every 1, 10 or 100 ticks) is run by the game's script component, not by its grid's update. Its time is in "Top scripts", under "Mod: unnamed" in the mods list and in a session component, and its grid's row does not hold it. See [Lag from a slow script](Lag-slow-script#a-script-is-not-counted-in-its-grid).

### `!monitor grids`

The costliest grids.

| You type | Shows |
|---|---|
| `!monitor grids` | The top 10 grids |
| `!monitor grids --details` | With owners and factions |
| `!monitor grids --player=Player One` | Only that player's blocks |
| `!monitor grids --faction=HLR --top=5` | Only that faction's blocks, top 5 |
| `!monitor grids --gps` | And sends you GPS markers for them |

With `--details`, in the game:

```text
Grids
Measured 10.0 s, Frames 582, Sim speed 0.97
Frame avg 14.20 ms, Frame worst 41.30 ms
Timing cost 0.42 ms/f
Main waiting 1.85 ms/f on workers
Parallel work 6.10 ms/f across workers
Every call was timed. Main and Work are ms/f, Peak is ms.
Iron Hauler #144115188075855873 (Player One
[HLR])
   Main 3.20 Frame 23% Work 1.10 Peak 9.04
Outpost Kappa #144115188075855874 (Player Two
[KPA], Player Four [KPA])
   Main 1.75 Frame 12% Work 0.02 Peak 4.80
Drill Rig 7 #144115188075855875 (Player Three
[<no faction>])
   Main 0.06 Frame 0% Work 0.94 Peak 1.32
```

The number after `#` is the grid's entity ID, for `--grid=ID`. `[<no faction>]` means the owner is in no faction. A grid removed during the run still shows, with "(removed)" after its name.

With `--gps`, a second reply follows the result: "Sent 10 GPS markers. !monitor cleangps removes them."

### Other lists

These work like `grids` and give the same columns:

| Command | Lists | Example |
|---|---|---|
| `!monitor blocktypes` | Block types, for example "MyRefinery" | `!monitor blocktypes --grid=ID` |
| `!monitor blocks` | Block definitions, by the game's subtype id, for example "LargeRefinery" | `!monitor blocks --block=Refinery` |
| `!monitor players` | Players, by the blocks they own | `!monitor players --top=20` |
| `!monitor factions` | Factions | `!monitor factions --secs=30` |
| `!monitor scripts` | Programmable blocks, as 'block name' in 'grid name' | `!monitor scripts --player=Player One` |
| `!monitor session` | Session components. Many mods use these. | `!monitor session` |
| `!monitor entities` | Entity types | `!monitor entities` |
| `!monitor logic` | Game logic components. Many mods use these. | `!monitor logic --top=20` |
| `!monitor callbacks` | Grid callbacks and deferred callbacks | `!monitor callbacks` |
| `!monitor rpcs` | RPCs from clients, then the biggest RPCs the server sent (KB/s and Events/f) | `!monitor rpcs --secs=30` |
| `!monitor mods` | Mods and plugins, as "Mod: name", "Plugin: name" or "Game". Each plugin's own Update is included. The top 3 show up to 3 of their parts under them. | `!monitor mods` |

With `--alloc`, a list has the columns Alloc KB/f, Main and Work, and the note "Alloc KB/f is KB allocated per frame. Main and Work are ms/f."

The parts under the top 3 of `!monitor mods`, from a Discord bot:

```text
> `Main  Frame  Work  Peak   On` Mod or plugin
> `2.40  16.9%  0.30  5.10  M+W` Mod: Example Shields
> `1.90  13.4%  0.00  4.80    M`  ExampleShields.ShieldSession
> `0.50   3.5%  0.30  1.20  M+W`  ExampleShields.ShieldLogic
> `1.80  12.7%  2.10  3.30  M+W` Game
> `0.90   6.3%  0.00  2.10    M`  MyGridConveyorSystem
> `0.30   2.1%  0.00  0.90    M` Plugin: Example Plugin
> `0.30   2.1%  0.00  0.90    M`  ExamplePlugin.Update
*!monitor drill NAME looks inside one part.*
```

### `!monitor physics`

Times physics stages, then the costliest physics clusters. A cluster is a group of physics objects close together, which the physics engine steps as one unit.

```text
### Physics
`Measured     ` **10.0 s**
`Frames       ` **582**
`Sim speed    ` **0.94**
`Frame avg    ` **16.10 ms**
`Frame worst  ` **38.00 ms**
`Timing cost  ` **0.42 ms/f**
`Main waiting ` **1.85 ms/f on workers**
`Parallel work` **6.10 ms/f across workers**
*Every call was timed. Main and Work are ms/f, Peak is ms. On is M for the game thread, W for workers, M+W for both, and - where no time was recorded.*
> `ms/f  Frame` Stage
> `5.20  32.3%` Physics
> `0.30   1.9%`  Raycasts
> `4.40  27.3%`  Step
> `0.40   2.5%`  Rigid bodies
Timed 18 of 18 active clusters, each alone in turn.
*This added at most 0.55 ms/f. Alone and Peak are ms per physics step, with every physics thread to itself, so they add up to more than normal physics.*
> `Grids   Km  Alone  Share  Peak` Cluster
> `   41  2.1   2.90  48.2%  6.40` [0] Outpost Kappa, Iron Hauler
> `    3  0.4   0.80  13.3%  1.10` [1] Drill Rig 7, Small Scout
*!monitor physics --inspect=N lists a cluster's grids. --takeme=N takes you there. --takeme=done brings you back.*
```

| Column | Meaning |
|---|---|
| Cluster | The cluster's number, and its two costliest grids |
| Grids | How many grids are in it |
| Km | How wide it is |
| Alone | How long it takes when it steps alone, with all physics threads for itself. Use it to rank clusters. |
| Share | Its share of all cluster time |
| Peak | Its slowest step, in ms |

After `physics` or `diagnose` you can use these. Each admin has their own last result, and the console and bots share one.

| You type | Does |
|---|---|
| `!monitor physics --inspect=0` | Lists the grids in cluster 0, at most 30, then "And N more, not listed here. The Quasar Runs tab shows the 30 that cost most." |
| `!monitor physics --takeme=0` | Moves your character to a free spot by the biggest grid in cluster 0, and sends GPS markers for its grids. In gravity you arrive a few metres above the top of the grid, with your jetpack on. You must not sit in a seat, and your character must be alive ("You need a living character to do that."). The reply is "You're near cluster 0 (positions from the run 25 s ago). --takeme=N goes to another. --takeme=done brings you back, unless you run physics or diagnose again first." |
| `!monitor physics --takeme=done` | Takes you back to where you were before your first `--takeme`, and removes the markers: "Back where you were. Your Monitor GPS markers are removed." In a seat, the reply is "Leave your seat first, then --takeme=done brings you back.", and your spot is kept. The spot is forgotten when you respawn, disconnect or run a new cluster list (`physics`, or `diagnose` when it times clusters), and then only the markers are removed: "Your Monitor GPS markers are removed. There's no spot to take you back to: a new physics or diagnose run, a respawn or leaving the server forgets it." |

With no result yet, the reply is "Run !monitor physics or !monitor diagnose first." These options read the last result, so with any other option the reply is "--inspect and --takeme read the last result, so they take no other options."

Timing clusters changes how the game schedules physics for a short time. Monitor does it only when you ask, with `physics` or `diagnose`, and in its own lag runs when **Also time physics clusters** is on (see [Settings](Settings#lag-settings)). If Monitor can't time clusters safely, for example because another plugin changes the same physics code, the run still goes ahead without clusters, and the reply says why: "Clusters weren't timed, because ...".

---

## Admin commands: looking inside a method

### `!monitor drill NAME`

Times everything that one method calls. NAME is part of a method name, or a row number from the last result. Takes `--secs=N`, up to 120.

| You type | Looks inside |
|---|---|
| `!monitor drill UpdateAfterSimulation` | A method whose name contains this text |
| `!monitor drill 2` | Row 2 of the last result |
| `!monitor drill ExampleShield --secs=30` | A mod's method, for 30 seconds |

```text
### MyCubeGrid.UpdateAfterSimulation
`Owner   ` **Game**
`Over    ` **10 s**
`Calls   ` **1240 /f**
`Main    ` **3.10 ms/f**
`Work    ` **0.00 ms/f**
`Own work` **0.40 ms/f**
> `Calls/f  Main  Work  Peak  On` Call
> `   1240  1.60  0.00  2.10   M` [0] MyGridConveyorSystem.UpdateAfterSimulation (Game)
> `   12.5  0.70  0.00  4.40   M` [1] MyCubeGrid.UpdatePhysicsShape (Game)
> `      3  0.40  0.00  1.10   M` [2] ExampleShieldLogic.UpdateAfter (Mod: Example Shields)
*Main and Work are ms/f, Peak is ms. On is M for the game thread, W for workers, M+W for both, and - where no time was recorded. !monitor drill N looks inside row N. The Inside tab shows the same.*
```

When a name matches more than one method, the reply lists them, for example "12 matches, first 10 shown. Type more of the name, or pick one with !monitor drill N:" or "3 matches. Pick one with !monitor drill N:". Each admin has their own last result, so `drill N` picks from what you saw.

| When | Reply |
|---|---|
| `drill 3`, with no row 3 | "There's no row 3 in the last result. Search with !monitor drill NAME first." |
| The method was forgotten since the search | "That method isn't known any more. Search again with !monitor drill NAME." |
| Another drill-down is going | "A drill-down is already going, about N s left." |

- **Own work** is time in the method itself, not in the calls it makes.
- Monitor stops early if timing adds more than 3 ms to each frame. Then it says "Stopped early, because timing this was costing the server too much."
- If timing added more than a tenth of the method's own main thread time, the reply says by how much, for example "Timing added about 40% to its time, so these read high." When timing cost as much as the method itself, or more, it says "Timing cost as much as the method's own time, or more, so these read high."
- You can search plugin updates, session components, methods that other plugins patched, and anything Monitor has already timed.
- If the method never runs, or the compiler built it into its caller, the reply says "Try the caller."

---

## Admin commands: settings

| Command | Reply |
|---|---|
| `!monitor detail grouped` | "Detail is grouped. One related group is measured at a time, so compare groups by share of the frame." This is the default. |
| `!monitor detail everything` | "Detail is everything. Every call is timed until you change it." This costs the server more. |
| `!monitor detail off` | "Detail is off. Runs still work, but background totals stop, so !monitor top, !monitor mine and the background charts have no new data." |
| `!monitor everything on` | "Everything is on. Every call is timed until you turn it off." |
| `!monitor everything off` | "Everything is off. Detail is back to grouped." (or whichever mode you had before). If everything wasn't on, nothing changes: "Everything was already off. Detail is grouped." |
| `!monitor watch on` | "Watching for lag is on. Monitor posts alerts and gathers evidence when it notices lag." This is the default. |
| `!monitor watch off` | "Watching for lag is off: no alerts, incidents or automatic runs until the server restarts, or until Quasar sends its settings again." |
| `!monitor trigger on` or `off` | The same as `watch`. |
| `!monitor stop` | Ends the run that is measuring, without a result: "Stopped the run. Nothing was reported." Whoever started it gets the same reply. With nothing going: "Nothing is running." |
| `!monitor advanced` | Which [Advanced](Advanced) measurements are on, then how to change them, for example "Not running: off. Who allocates: on. Use !monitor advanced notrunning on or off, or !monitor advanced allocs on or off." A measurement the server can't make shows as "not available". Who allocates shows as "on, but its memory couldn't be set up" when that failed. |
| `!monitor advanced notrunning on` | "Not running is on until the server restarts, or until Quasar sends its settings again. Runs now show how long the game thread was off its core for any reason: waiting on its own worker threads, locks, disk or garbage collection, or the machine being busy." On Linux one more sentence follows: "On Linux, Waiting for a core is the part where the machine was busy." |
| `!monitor advanced allocs on` | "Who allocates is on until the server restarts, or until Quasar sends its settings again. See it with !monitor top allocs, or add --alloc to a run." |
| `!monitor advanced notrunning off` or `allocs off` | "Not running is off." or "Who allocates is off." |
| `!monitor advanced notrunning on`, where it can't be measured | "Not running isn't available on this server, because Monitor can't read the game thread's CPU time here." |
| `!monitor advanced allocs on`, where it can't be measured | "Who allocates isn't available on this server's .NET version." |
| `!monitor advanced allocs on`, after its memory couldn't be set up, from off | "Who allocates is on until the server restarts, or until Quasar sends its settings again. Its memory couldn't be set up last time, so Monitor is trying again. !monitor advanced shows whether it worked." |
| `!monitor advanced allocs on`, while it's on but its memory couldn't be set up | "Who allocates couldn't set up the memory it needs, so it measures nothing. Turning it off and on again tries again. The server log says why." |
| `!monitor debug on` | "Debug logs are on until the server restarts, or until Quasar sends its settings again." Monitor writes its info and warning lines to the server log. |
| `!monitor debug off` | "Debug logs are off. Monitor writes only errors and the notes an admin must always see." This is the default. Those notes include who asked Monitor to change the server. See [Settings](Settings#history-and-logs). |

`detail` takes only `grouped`, `everything` or `off`. Anything else, a number too, gets "Use grouped, everything or off."

On the unsupported Torch build, `watch`, `trigger`, `debug` and `advanced` save the change in Monitor's own settings, so it lasts through restarts. The replies to `debug on`, `advanced notrunning on`, `advanced allocs on` and `watch off` say so, for example "Watching for lag is off, and that's saved: no alerts, incidents or automatic runs until it's turned on again." Turning something off, and `watch on`, are saved too, though the reply doesn't say so. `!monitor advanced` on its own, a usage reply or a refusal saves nothing, and `advanced` saves only the switch it names. If Monitor didn't start properly, no reply says it's saved, and a reply that changes something ends "Monitor didn't start properly, so this isn't saved and lasts until the server restarts."

When watching is on and Monitor notices lag, admins in the game get "Monitor noticed lag, and is gathering the evidence." When the evidence is in, they get, for example, "Monitor's evidence is in. The costliest grid was Iron Hauler (Player One [HLR]): 3.20 ms/f on the game thread. The Incidents tab has the rest." Both messages need **Tell admins in the game**, which is on by default (see [Settings](Settings#lag-settings)).

`everything` is never kept after a restart. After a restart, detail is `grouped` again.

In the first 30 seconds after the world is ready, `detail`, `everything` and the admin runs reply "Detail starts 30 seconds after the game is ready. Try again shortly."
