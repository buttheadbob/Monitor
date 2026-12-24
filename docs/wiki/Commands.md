# Commands

**In short:** you type a command in the game chat, and Monitor answers there. This page lists every command, who can use it, how to write it, and how to read the reply.

You can type the commands in three places:

1. In the game chat, as a player.
2. On Quasar's **Chat** page. Pick the server, type the command in **Chat message**, and click **Send**.
3. Through a Discord bot that passes commands to the server.

> **Tip:** if the server lags right now, type `!monitor diagnose` first. [Find lag](Find-lag) then takes you from its reply to the cause.

## Every command

"Admin" means a player with the Admin role or higher in the game, and Quasar's Chat page. A **run** times every call on the server for some seconds, so it makes the server a little slower while it lasts. The other commands read what is already there.

| Command | What it tells you or does | Who | A run? |
|---|---|---|---|
| [`!monitor howto`](#monitor-howto) | What Monitor is and what its numbers mean | Everyone | No |
| [`!monitor mine`](#monitor-mine) | What your own grids cost | Players in the game | No |
| [`!monitor test`](#monitor-test) | Times one of your own grids | Players in the game | Yes, short |
| [`!monitor status`](#monitor-status) | How the server is doing right now | Admin | No |
| [`!monitor sim`](#monitor-sim) | Best, worst and average sim speed | Admin | No |
| [`!monitor frames`](#monitor-frames) | Where the time in a frame went | Admin | No |
| [`!monitor net`](#monitor-net) | Network traffic, by kind and by player | Admin | No |
| [`!monitor top LIST`](#monitor-top-list) | The costliest things, from the background | Admin | No |
| [`!monitor census`](#monitor-census) | What is in the world | Admin | No |
| [`!monitor health`](#monitor-health) | Whether Monitor's own measuring points work | Admin | No |
| [`!monitor patches`](#monitor-patches) | Which plugins change the game's code | Admin | No |
| [`!monitor sites`](#monitor-sites) | Each measuring point, for experts | Admin | No |
| [`!monitor cleangps`](#monitor-cleangps) | Removes the GPS markers Monitor sent you | Admin | No |
| [`!monitor diagnose`](#monitor-diagnose) | Everything, with the top of every list | Admin | Yes |
| [`!monitor grids`](#monitor-grids) | The costliest grids | Admin | Yes |
| [`!monitor blocktypes`](#monitor-blocktypes) | The costliest kinds of block | Admin | Yes |
| [`!monitor blocks`](#monitor-blocks) | The costliest exact blocks | Admin | Yes |
| [`!monitor players`](#monitor-players) | The costliest players | Admin | Yes |
| [`!monitor factions`](#monitor-factions) | The costliest factions | Admin | Yes |
| [`!monitor scripts`](#monitor-scripts) | The costliest programmable blocks | Admin | Yes |
| [`!monitor session`](#monitor-session) | The costliest session components | Admin | Yes |
| [`!monitor entities`](#monitor-entities) | The costliest kinds of entity | Admin | Yes |
| [`!monitor logic`](#monitor-logic) | The costliest game logic components | Admin | Yes |
| [`!monitor callbacks`](#monitor-callbacks) | The costliest callbacks | Admin | Yes |
| [`!monitor rpcs`](#monitor-rpcs) | The costliest network messages | Admin | Yes |
| [`!monitor mods`](#monitor-mods) | The costliest mods and plugins | Admin | Yes |
| [`!monitor physics`](#monitor-physics) | The costliest physics clusters | Admin | Yes |
| [`!monitor drill NAME`](#monitor-drill-name) | What one method calls | Admin | Times one method |
| [`!monitor detail`](#monitor-detail) | How much Monitor measures in the background | Admin | No |
| [`!monitor everything`](#monitor-everything) | Times every call all the time, on or off | Admin | No |
| [`!monitor watch`](#monitor-watch) | Lag alerts, on or off | Admin | No |
| [`!monitor trigger`](#monitor-trigger) | The same as `watch` | Admin | No |
| [`!monitor stop`](#monitor-stop) | Ends the run that is going | Admin | No |
| [`!monitor advanced`](#monitor-advanced) | Two extra measurements, on or off | Admin | No |
| [`!monitor debug`](#monitor-debug) | More lines in the server log, on or off | Admin | No |

## On this page

- [How to read a reply](#how-to-read-a-reply)
- [Player commands](#player-commands)
- [Admin commands: instant answers](#admin-commands-instant-answers)
- [Admin commands: runs](#admin-commands-runs), with [every option](#options)
- [Admin commands: looking inside a method](#admin-commands-looking-inside-a-method)
- [Admin commands: settings](#admin-commands-settings)

## How to read a reply

### The columns

Most replies have a table with these columns. "ms/f" means milliseconds per [frame](Glossary#frame). One frame has 16.67 ms. If it needs more, the game slows down.

| Column | Meaning |
|---|---|
| Main | Time on the game thread, in ms per frame. Only this time can slow a frame. |
| Frame | Main as a share of the average frame. |
| Work | Time on worker threads (helpers of the game thread), in ms per frame, added up over all workers. It can be more than a whole frame. |
| Peak | The slowest single call, in ms. |
| On | Where the time went: `M` the game thread, `W` worker threads, `M+W` both, `-` no time recorded. Not shown in the game. See [Thread tracking](Thread-tracking). |
| Calls/f | Calls per frame. |

Look at **Main** first. A row with a large Main holds the server up. A row with a small Main and a large **Peak** causes short stutters.

### The two layouts

- **In the game,** each row shows its name, with the numbers on the next line. The On column is left out, because Main and Work already show it. Frame is a whole number, such as 23%.
- **In Discord, in the server console and on Quasar's Chat page,** each row shows the numbers first, then the name.

The same reply in both layouts, with made-up names:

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

In Discord, `###`, `**` and the backticks become headings, bold text and code. Quasar's Chat page and the console show those marks as they are, as in this picture:

![Quasar's Chat page. The command !monitor census was sent, and the reply below it lists 39 grids, 250 blocks and the most common block types, with the formatting marks visible.](images/chat-census.png)

*A test server. !monitor census on Quasar's Chat page, with its reply right below.*

- A long reply comes in several messages.
- Names that players typed are made safe: a grid called `@everyone` can't ping anyone. For the same reason you can see a `\` in front of some characters in Quasar's chat.
- In the game, table rows wrap at 46 characters, so a long name goes on to a second line.

### The examples on this page

Most examples below are real replies from a small test server with 39 grids and no players. A plugin called Example plugin was made to cost 2 ms in every frame there, and a few scripts were made slow, so there is something to find. Examples that say "made-up data" come from Monitor's own reply code with invented names.

---

## Player commands

Everyone on the server can use these three. `mine` and `test` must come from a player in the game. The console and bots get "This command is for players in the game."

### `!monitor howto`

**What it does.** Shows a short help text. It costs nothing.

**How to write it.** `!monitor howto`. It has no options.

**The reply:**

```text
Players: !monitor mine shows what your grids cost, and !monitor test times one. Admins: !monitor diagnose finds what's causing lag. Times are per frame. Main is the game thread, which is what holds a frame up. Work is worker threads, added up, so it can pass the frame. Peak is the slowest single call. A frame has 16.67 ms before sim speed falls. Commands that time everything cost the server while they run, and each one says what timing added.
```

### `!monitor mine`

**What it does.** Lists your 10 costliest grids. It reads the latest background total, so it costs the server nothing.

**How to write it.** `!monitor mine`. It has no options. You can ask once every 5 seconds.

**A reply,** in the game, with made-up data:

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

**Line by line:**

| Line | Meaning |
|---|---|
| Estimates from a background total taken 12 s ago | The numbers are 12 seconds old, and are good for a first look. |
| Main | Time your grid takes on the game thread. This is what can slow the server. |
| Frame | The same as a share of a frame. 6% is about one sixteenth of a frame. |
| Work | Time on worker threads. It matters less. |
| Rank 3/1240 | Only 2 of 1240 grids cost more. Rank 211/1240 is a cheap grid. |
| All your grids ... | The totals over all your grids, also those not listed. |

If you have more than 10 grids, "And N more." follows. The reply shows only your own grids, and never names other players.

![A list of three grids, each with Main, Frame, Work and Rank, then the totals of all the player's grids. A second try right after gets: You can ask again in 4 s.](images/player-mine.png)

*A test server. A test tool typed the command for a player, so the lines with "probe" and "ran" are the tool's. The last line is what you get when you ask again too soon.*

**Other replies:**

| When | Reply |
|---|---|
| You asked less than 5 s ago | "You can ask again in N s." |
| None of your grids did any work | "None of your grids were in the latest total. A grid that does nothing costs nothing." |
| There is no total yet | "There's no total to read right now. They arrive every 30 seconds, so try again shortly." |
| A run is going | "Monitor is busy measuring. Try again in N s." |
| Admins turned detail off | "Admins have paused background totals, so there's nothing to read right now." |
| Admins turned the command off | "Admins have turned this command off." |

### `!monitor test`

**What it does.** Times one of your grids for 5 seconds, with every call timed. This is more exact than `mine`, and it shows which blocks and scripts in the grid cost the most.

**How to write it:**

| You type | Monitor tests |
|---|---|
| `!monitor test` | The grid you sit in. You must sit at its controls. |
| `!monitor test Drill Rig 7` | Your grid with exactly that name. |

You get two replies. The first comes at once: "Measuring 'Drill Rig 7' for 5 s. Results follow when it's done."

![Several tries of !monitor test. Without a seat: sit at the controls of your grid, or name it. With a wrong name: no grid of yours has exactly that name. With the right name: Measuring 'pb-light' for 5 s.](images/player-test-started.png)

*A test server, with the same test tool. Three tries: without a seat, with a name that doesn't exist, and with the right name.*

**The second reply** comes 5 seconds later. This one has made-up data:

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

**Line by line:**

| Line | Meaning |
|---|---|
| Measured 5.0 s, Sim speed 0.99 | How long it timed, and how fast the game ran meanwhile. |
| This grid | The whole grid. |
| Block types | The kinds of block in it that cost the most, up to 5. Here the cargo containers cost the game thread most. |
| Blocks | The same, by the exact block, up to 5. |
| Scripts | Its programmable blocks, up to 5. |

![The result of !monitor test for the grid pb-light: the whole grid, its block types, its blocks and its two scripts, each with Main, Frame, Work and Peak.](images/player-test-result.png)

*A test server. The result for the grid pb-light. It costs 0.01 ms per frame, so it is a cheap grid.*

**Limits.** A test costs the whole server, so it has limits. Admins can change them or turn the command off. See [Settings](Settings#player-settings).

| Limit | Default | Reply when it stops you |
|---|---|---|
| Time between two tests by the same player | 10 minutes | "You can test again in N s." A wait over 2 minutes reads like "9 min 43 s". |
| Time between any two tests on the server | 1 minute after the last one ends | "Someone else just ran a test. Try again in N s." |
| Another run is going, or ended less than 1 minute ago | 1 minute | "Another measurement is running or just ran. Try again in N s." |
| Lowest sim speed | 0.80 | "The server is busy, and a test would add to that. Try again when it's settled." |
| Which grids | Only grids you own | "You can only test your own grids." |
| A name search | Once every 5 s | "You can test again in N s." |

**Other replies:**

| When | Reply |
|---|---|
| You are not at the controls, and gave no name | "Sit at the controls of your grid, or name it: !monitor test My Ship" |
| No grid of yours has that name | "No grid of yours has exactly that name. !monitor mine lists your grids." and "Names are searched at most every 5 s." |
| The grid did almost nothing | "Nothing on this grid took any measurable time." |
| Monitor can't measure at the moment | "Measuring isn't available right now. Try again shortly." |

---

## Admin commands: instant answers

These commands answer at once from what Monitor has already measured. They do not start a run, and they cost almost nothing.

### `!monitor status`

**What it does.** Shows the server right now: sim speed, frame time, what the frame went on, memory, and the world.

**How to write it.** `!monitor status`. It has no options.

**A reply:**

```text
### Status
`Sim speed` **1.01**
`Frames/s ` **61**
`Simulated` **61**
`Frame p50` **9.42 ms**
`Frame p95` **22.12 ms**
`Frame p99` **27.85 ms**
`Frame max` **27.63 ms**
**Last hour**
`Sim speed         ` `▇████▇███████████▆▆▇▇█▇█` 0.94
`Physics           ` `▃▃▃▃▂▂▃▂▂▂▃▃▂▂▂▃▂▃▃▂▂▂▂▂` 15%
`Entities          ` `▁▁▁▁▁▁▁▁▁▁▁▁▁▁▁▁▁▁▁▁▁▁▁▁` 2%
`Session components` `▃▃▂▂▂▂▂▂▂▂▂▂▂▂▃▃▃▃▃▃▃▃▃▃` 29%
`Plugins           ` `▁▁▁▁▁▁▁▁▁▁▁▁▁▁▁▁▁▂▄▂▂▂▂▂` 14%
`Other             ` `▃▃▂▂▂▂▂▂▂▂▂▂▂▂▂▂▂▃▃▂▂▂▂▂` 12%
**Where the frame went**
> `ms/f` Part
> `2.07` Plugins
> `7.36` Session
> `0.01`  Replication before
> `7.30`  Components
> `2.39`   Physics
> `0.24`   Entities before
> `0.14`   Entities after
**Memory**
`GC mode  ` **Workstation, Interactive**
`Gen 0/1/2` **0 / 0 / 0**
`Allocated` **4442 KB/s**
**World**
`Players   ` **0**
`Factions  ` **3**
`Ping      ` **0.0 / 0 ms**
`Grids     ` **39**
`Blocks    ` **250**
`PCU       ` **4,024**
`Characters` **0**
`Floating  ` **0**
`Voxels    ` **1**
**Monitor**
`Own cost          ` **0.02 ms/f**
`Detail timing     ` **0.01 ms/f**
`Detail mode       ` **Grouped**
`Clock pair        ` **62 ns**
`Overhead taken out` **28 ns/call**
`Timed call        ` **84 ns**
*Measuring Grids and blocks, 86 of 120 frames in.*
```

**Line by line:**

| Line | Meaning |
|---|---|
| Sim speed | How fast the game runs. 1.00 is full speed. |
| Frames/s, Simulated | How many frames ran in the last second, and how many of them moved the game forward. |
| Frame p50, p95, p99, max | Frame times. p95 is the time that 95% of frames stay under. Here most frames take 9 ms, but the slowest take 28 ms. p50, p95 and p99 are rounded to within about 6%, so p99 can be a little above max. |
| Last hour | One bar for each 2.5 minutes. The sim speed bar shows the worst second in that time, so a short dip still shows. The other bars show how much of the frame each part used. Not shown in the game. |
| Where the frame went | The top of the frame tree. Indented parts are inside the part above them. Here **Components** take 7.30 of the 7.36 ms in **Session**. |
| GC mode | How .NET cleans up memory on this server. |
| Gen 0/1/2 | How many memory clean-ups of each size ran in the last second. Gen 2 is the full, slow one. |
| Allocated | How much new memory the server used in that second. |
| World | Players, factions, grids, blocks and more, from the last count. **Ping** is the average and the worst. |
| Own cost, Detail timing | What Monitor itself costs in each frame. |
| Detail mode | How much Monitor measures in the background. See [`detail`](#monitor-detail). |
| Clock pair, Overhead taken out, Timed call | What timing one call costs. They are for experts. You can ignore them. |
| Measuring Grids and blocks ... | Which group the background is measuring at the moment. |

![Quasar's Chat page with the end of the reply to !monitor status. It lists memory, world counts and Monitor's own cost, with the formatting marks visible.](images/chat-status.png)

*A test server. Quasar's Chat page with the end of a !monitor status reply. The stars and backticks are formatting marks for Discord.*

**Other replies:** "Monitor is waiting for the game to be ready.", "Monitor has no data yet, try again in a second.", and on a cluster node with no part of the world: "This node runs no part of the world now, so there's nothing to show."

### `!monitor sim`

**What it does.** Shows the best, worst and average sim speed over some time.

**How to write it:**

| You type | Covers |
|---|---|
| `!monitor sim` | The last 10 seconds |
| `!monitor sim --secs=300` | The last 5 minutes |
| `!monitor sim --secs=3600` | The last hour, which is the most |

**A reply:**

```text
### Sim speed
`Over       ` **10 s**
`Best       ` **0.99**
`Worst      ` **0.74**
`Average    ` **0.86**
`Worst frame` **52.97 ms**
```

**Line by line:** the server ran at 0.86 on average over 10 seconds. In the worst second it ran at 0.74. The slowest single frame took 53 ms, more than three times what a frame has.

### `!monitor frames`

**What it does.** Shows where frame time went, as a tree, and how much time is left in a frame.

**How to write it.** `!monitor frames` covers the last 10 seconds. `!monitor frames --secs=60` covers the last minute. The most is 3600.

**A reply:**

```text
### Frame time
`Over           ` **10 s**
`Sim speed      ` **0.99**
`Left in a frame` **1.91 ms**
> `ms/f` Part
> `0.00` Invoke queue
> `2.23` Plugins
> `9.21` Session
> `0.01`  Parallel callbacks
> `0.02`  Replication before
> `9.12`  Components
> `3.49`   Physics
> `0.32`   Entities before
> `0.18`   Entities after
> `0.00`   Entities simulate
> `0.01`  GPS
> `0.02`  Multiplayer tick
> `0.01`  Block limits
```

**Line by line:**

| Line | Meaning |
|---|---|
| Left in a frame | 16.67 ms minus the average frame. When it falls near 0, the server starts to lag. Here 1.91 ms is left. |
| Plugins | The updates of all plugins. |
| Session | The game's own work for the world. |
| Components | Inside Session. The parts of the game and of mods that run in each frame. |
| Physics, Entities before, Entities after | Inside Components. Movement and collisions, and the updates of grids and blocks. |

Find the largest number, then go to the parts under it. The [Tree tab](Reading-the-pages#tree) shows more parts.

### `!monitor net`

**What it does.** Shows what crosses the network, and for whom.

**How to write it.** `!monitor net` covers the last 10 seconds. `!monitor net --secs=60` covers the last minute. The most is 3600.

**A reply,** with made-up data:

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

**Line by line:**

| Line | Meaning |
|---|---|
| Sending, Receiving | All traffic from and to the server. |
| RPCs in | RPCs are network messages that ask the server to do something. This is how many come from players each second. |
| State sync | Positions and movement, sent again and again. |
| Events | The game's single events, sent as RPCs. |
| Replication | Things that come into and leave a player's view. It is large when grids stream in. |
| To them, From them | What the server sends to that player, and gets from them. |
| Queue | Data waiting to be sent to that player. |
| Biggest events sent | The 5 RPCs the server sends the most of. |

Here Player Three has 212.5 KB waiting. If that keeps growing, that player can't receive data fast enough. This often explains rubberbanding while sim speed is 1.00. See [Lag from the network](Lag-network).

The list has at most 10 players. A warning such as "The network has refused N packets since the server started." can follow.

### `!monitor top LIST`

**What it does.** Shows the costliest rows of one list, from the latest background total. The total comes every 30 seconds, so the answer costs nothing. It is an estimate. To name the cause of lag, use a run.

**How to write it.** `!monitor top` and one of these names:

| You type | Shows |
|---|---|
| `!monitor top grids` | Grids |
| `!monitor top blocktypes` | Kinds of block |
| `!monitor top blocks` | Exact blocks |
| `!monitor top players` | Players, by the blocks they own |
| `!monitor top factions` | Factions |
| `!monitor top scripts` | Programmable blocks |
| `!monitor top session` | Session components |
| `!monitor top entities` | Kinds of entity |
| `!monitor top logic` | Game logic components |
| `!monitor top callbacks` | Callbacks |
| `!monitor top mods` | Mods and plugins |
| `!monitor top rpcs` | RPCs from players |
| `!monitor top rpcssent` | The biggest RPCs the server sent, in KB/s and events per frame |
| `!monitor top allocs` | The code that uses up the most new memory. Needs [Who allocates](Advanced#who-allocates). |

A list has up to 20 rows, or 40 for mods.

**A reply** to `!monitor top mods`:

```text
### Background mods and plugins
*Taken 20 s ago. A run gives accurate numbers.*
> `Main  Work   Peak  On` Name
> `5.31  0.00  32.32   M` Mod: unnamed
> `4.74  0.00  16.29   M` Plugin: Example plugin
> `0.06  0.00   3.18   M` Mod: WeaponCore - 3.0
> `0.00  0.00   1.05   M` Plugin: Error Reporting
> `0.00  0.00   0.05   M` Mod: MagnetarMod
> `0.00  0.00   0.00   -` Plugin: LinuxCompat
> `0.00  0.00   0.00   -` Plugin: SenX.Monitor.QuasarCompanion
> `0.00  0.00   0.00   -` Plugin: DotNetCompat
*Main and Work are ms/f, Peak is ms. On is M for the game thread, W for workers, M+W for both, and - where no time was recorded.*
```

**Line by line:** the total is 20 seconds old. `Mod: unnamed`, which runs the scripts, takes 5.31 ms in each frame. `Plugin: Example plugin` takes 4.74 ms. `Peak` 32.32 means one call took 32 ms, two whole frames. The other rows cost almost nothing.

<details><summary>A reply to !monitor top allocs</summary>

```text
### Background allocations
*Taken 10 s ago. A run with --alloc gives accurate numbers.*
**scripts**
> `Alloc KB/f  Main  Work` Name
> `       0.2  0.67  0.00` 'pb-average' in 'pb-average'
> `       0.2  0.15  0.00` 'pb-outlier' in 'pb-average'
> `       0.2  0.01  0.00` 'pb-update1' in 'pb-timed'
> `       0.0  0.00  0.00` 'pb-fault' in 'pb-fault'
> `       0.0  0.00  0.00` 'pb-memory' in 'pb-memory'
**session components**
> `Alloc KB/f  Main  Work` Name
> `       1.6  4.99  0.00` Sandbox.Game.World.MySector
> `       0.4  3.10  0.00` Sandbox.Engine.Physics.MyPhysics
> `       0.3  0.04  0.00` CoreSystems.Session
> `       0.3  0.03  0.00` Sandbox.Game.SessionComponents.MySectorWeatherComponent
> `       0.1  0.24  0.00` VRage.Game.Components.Session.MyEntityComponentUpdater
**game logic**
> `Alloc KB/f  Main  Work` Name
> `       1.5  4.38  0.00` Sandbox.Game.EntityComponents.MyIngameScriptComponent
**mods and plugins**
> `Alloc KB/f  Main  Work` Name
> `       1.5  4.38  0.00` Mod: unnamed
> `       0.3  0.04  0.00` Mod: WeaponCore - 3.0
*Alloc KB/f is KB allocated per frame. Main and Work are ms/f.*
```

Up to 5 rows each for grids, block types, scripts, session components, game logic, callbacks and mods. **Alloc KB/f** is new memory in KB per frame. See [Lag from memory and garbage collection](Lag-memory-and-gc).

</details>

**Other replies:**

| When | Reply |
|---|---|
| The name is wrong | "No list is called 'nosuch'. Use grids, blocktypes, ..." |
| There is no total yet | "No background totals yet. They arrive every 30 seconds while detail is on." |
| Who allocates was off | "Who allocates was off. Turn it on with !monitor advanced allocs on." |
| Who allocates was just turned on | "Who allocates is on. The first total that measures it arrives within a minute." |

A total keeps only the top of each list. The time of the rows it leaves out is only on the Costs tab's top chart, so `top` never shows it.

### `!monitor census`

**What it does.** Says what is in the world: grids, blocks, PCU, and the 10 most common kinds of block. Monitor counts every 30 seconds, so this answers at once.

**How to write it.** `!monitor census`. It has no options.

**A reply:**

```text
### World census
*From the census 2 s ago.*
`Grids                       ` **39**
`Stations                    ` **19**
`Ships and other moving grids` **20**
`Blocks                      ` **250**
`Armor and simple blocks     ` **181**
`PCU                         ` **4,024**
`Concealed grids             ` **0**
`Concealed blocks            ` **0**
**Most common block types**
> `Blocks` Block type
> `    28` MyProgrammableBlock
> `    16` BatteryBlock
> `    14` CargoContainer
> `     3` MotorRotor
> `     3` MotorStator
> `     2` ShipConnector
> `     1` LandingGear
> `     1` MotorSuspension
> `     1` Wheel
```

**Line by line:**

| Line | Meaning |
|---|---|
| From the census 2 s ago | How old the count is. |
| Stations | Grids that can't move. |
| Ships and other moving grids | All other grids. |
| Armor and simple blocks | Blocks with no logic. The game doesn't count these by type, so they have one line of their own. |
| PCU | The game's own measure of how heavy blocks are. |
| Concealed grids, Concealed blocks | Grids that a concealment plugin has stopped. They cost almost nothing. |
| Most common block types | The game's kind of block. Every assembler counts as one kind, whatever its size or mod. |

**On a cluster,** each node counts the grids it runs, and not its copies of other nodes' grids. One of these notes tells you what the counts mean:

| Note | Meaning |
|---|---|
| "These are this node's own. It also holds copies of N of other nodes' grids, with N blocks." | The normal case. |
| "This node is the cluster's World Authority. It runs no grids itself, so what it counts belongs to other nodes." | Look at the other nodes. |
| "The cluster couldn't say which grids are this node's own, so copies of other nodes' grids can be in these counts." | Don't add this node's counts to the others. |

Before the first count, the reply is "No census yet. One runs every 30 seconds."

### `!monitor health`

**What it does.** Says whether Monitor's own measuring points are in place. Use it after a game update, or when a list is empty.

**How to write it.** `!monitor health`. It has no options.

**A reply:**

```text
### Monitor health
`Methods patched` **54**
`Took           ` **409 ms**
`Sites ok       ` **84**
`Drifted        ` **0**
`Unavailable    ` **0**
`Taken over     ` **0**
`Left alone     ` **0**
```

**Line by line.** A site is one place in the game's code where Monitor measures a call.

| Line | Meaning |
|---|---|
| Methods patched | How many of the game's methods Monitor measures in. |
| Took | How long it took to put them in place at the start. |
| Sites ok | Places that work. |
| Drifted | A game update changed the code there. Monitor still measures, but it can miss some calls. |
| Unavailable | Monitor couldn't find the call, so nothing is measured there. |
| Taken over | Another plugin rewrote the method, so Monitor can't see the call. |
| Left alone | Monitor didn't touch it, because the code wasn't in a shape it could change safely. |

Everything but **Methods patched**, **Took** and **Sites ok** should be 0. If not, up to 10 problems follow, then "And N more. The server log lists them all." See [Troubleshooting](Troubleshooting).

### `!monitor patches`

**What it does.** Says which other plugins change the game's own methods, and how many. Such a change is called a patch.

**How to write it.** `!monitor patches`. It has no options.

**A reply:**

```text
### 131 methods patched by other plugins
> `Methods  Patches` Plugin
> `     51       53` DotNetCompat
> `     46       46` LinuxCompat
> `     20       38` Quasar.Agent
> `     22       22` MagnetarInterim
```

**Line by line:** 131 methods are patched. DotNetCompat patches 51 methods with 53 patches, so some methods have two of them. A patch is not a problem by itself. To see the methods, and to measure what the patches cost, use the **Patches** tab. See [Example: which method is slow](Example-method-calls#audit-what-a-patch-costs).

With no such plugin, the reply is "No other plugin has patched anything."

### `!monitor sites`

**What it does.** Shows every place Monitor measures in the background, one by one. It is for experts and for bug reports.

**How to write it.** `!monitor sites`. It has no options.

**The reply** has the title "Detail sites". It has one table for each group of sites. The line above a table says how the group is measured: `every call`, or for example `1 call in 4`, and `measuring now` for the group whose turn it is.

| Column or line | Meaning |
|---|---|
| Site | The place. "(inside another site)" means its time is also in another row. |
| Calls/f, Main, Frame, Work, On | As in [the columns](#the-columns). |
| Threads without a block, Keys named, Slot faults | Monitor's own counters. A bug report can ask for them. |

Just after the start, the reply is "Detail hasn't started yet. It starts after a 30 second warm-up."

### `!monitor cleangps`

**What it does.** Removes the GPS markers that Monitor put on your map with `--gps` or `--takeme`.

**How to write it.** `!monitor cleangps`, from the game.

**The reply** is, for example, "Removed 3 markers." From the console it is "Only a player has GPS markers."

---

## Admin commands: runs

A **run** times every call on the server for some seconds, 10 by default. Runs give the most exact answers. They make the server a little slower while they last, and every reply says by how much.

What happens when you start one:

1. Monitor answers at once, for example "Measuring grids for 10 s, with every call timed. Results follow when it's done."
2. The run goes on for 10 seconds. You can keep playing.
3. The result comes as a second reply. In Quasar, it is also on the [Runs tab](Reading-the-pages#runs).

A run longer than 120 seconds also says "Nothing else can measure until it ends. !monitor stop ends it."

### The facts at the top of every run

```text
### Scripts
`Measured     ` **10.0 s**
`Frames       ` **525**
`Sim speed    ` **0.87**
`Frame avg    ` **17.64 ms**
`Frame worst  ` **64.06 ms**
`Timing cost  ` **0.02 ms/f**
`Main waiting ` **0.38 ms/f on workers**
`Parallel work` **0.09 ms/f across workers**
`Not running  ` **1.65 ms/f**
```

| Fact | Meaning |
|---|---|
| Measured | How long the run measured. |
| Frames | How many frames moved the game forward. |
| Sim speed | Average sim speed during the run. |
| Frame avg, Frame worst | The average and the slowest frame. |
| Timing cost | How much Monitor's timing added to each frame. The numbers in the reply include it. |
| Main waiting | How long the game thread waited for worker threads, per frame. This is the only way worker time slows a frame. It can read a little high, because it includes handing out the work. |
| Parallel work | Time on worker threads in the game's parallel updates, added up over all workers, per frame. It is not frame time. |
| Not running | How long the game thread was off its CPU core, per frame. Only when [Not running](Advanced#not-running) is on. |

Warnings can follow the facts:

| Warning | Meaning |
|---|---|
| "The server paused, so the run stopped early." | The run is shorter than you asked for. |
| "Only 98.5% of measured time fitted in the tables, so some rows read low." | There were too many different things to keep them all. |
| "N calls ran on threads with no block, and aren't counted." | A little is missing. |

### Options

You write options after the command, with a space between them. For example `!monitor grids --secs=20 --top=5`.

| Option | What it does | Default and limits |
|---|---|---|
| `--secs=N` | How many seconds to measure. | 10. From 1 to 600. |
| `--top=N` | How many rows in each list. | 10. From 1 to 50. |
| `--grid=ID` | Only this grid and its blocks. `--entity=ID` is the same. | |
| `--this` | Only the grid you control. You must sit at its controls. | |
| `--player=NAME` | Only blocks this player owns. NAME is a name, an identity id, or `sid/STEAMID`. | |
| `--faction=TAG` | Only blocks owned by members of this faction. TAG is a tag, a name or a faction id. | With `--player`, both must match. |
| `--block=TYPE` | Only blocks whose class name contains this text, for example `--block=Drill`. | Not with `--noblocks`. |
| `--noblocks` | Only the grids' own updates, without their blocks. | Not with `--block`. |
| `--details` | Each grid's id, owners and their factions. | |
| `--gps` | Sends you GPS markers for the grids in the list. | Only from a player. |
| `--alloc` | Orders the list by new memory, in KB per frame, and not by time. | Needs [Who allocates](Advanced#who-allocates). |

A name with spaces works as it is: `--player=Player One`.

**Which command takes which option:**

| Command | `--secs` `--top` | `--grid` `--this` `--player` `--faction` `--block` | `--noblocks` | `--alloc` | `--details` | `--gps` |
|---|---|---|---|---|---|---|
| `grids` | Yes | Yes | Yes | Yes | Yes | Yes |
| `players`, `factions` | Yes | Yes | Yes | Yes | No | No |
| `blocktypes`, `blocks`, `scripts` | Yes | Yes | No | Yes | No | No |
| `session`, `entities`, `logic`, `callbacks`, `mods` | Yes | No | No | Yes | No | No |
| `diagnose` | Yes | No | No | No | Yes | No |
| `physics`, `rpcs` | Yes | No | No | No | No | No |

`physics` also has `--inspect` and `--takeme`. See [physics](#monitor-physics).

[Example: laggy grids and players](Example-grids-and-players) shows every option with a real reply.

<details><summary>What Monitor says when an option is wrong</summary>

Monitor refuses an option it doesn't know, or one that doesn't fit the command. So a typing mistake can't measure the wrong thing.

| You type | Reply |
|---|---|
| `!monitor grids --secs 30` | "Write --secs=30, with = and no space." |
| `!monitor grids --secs=abc` | "--secs must be from 1 to 600." |
| `!monitor rpcs --sec=30` | "Unknown option '--sec=30'. This command takes --secs=N --top=N." Each command lists its own options. |
| `!monitor grids top` | "'top' isn't an option. Options start with --, for example --secs=30." |
| `!monitor blocks --details` | "--details only works with grids and diagnose." |
| `!monitor blocks --gps` | "--gps only works with grids." |
| `!monitor blocks --noblocks` | "--noblocks leaves out every block, so this list would be empty. It works with grids, players and factions." |
| `--block` with `--noblocks` | "--block and --noblocks can't be used together." |
| `!monitor mods --player=Bob` | "This list can't be limited to a grid, player, faction or block type, because its rows aren't tied to one." |
| `!monitor grids --grid=Iron` | "--grid needs a grid's entity id. !monitor grids --details shows each grid's id." |
| `--grid` with an id no grid has | "No grid has the id N." |
| `--this`, when you are not at the controls | "--this needs you to be controlling a grid." |
| `--this` from the console or a bot | "--this only works for a player in the game. Use --grid=ID." |
| `--gps` from the console or a bot | "--gps can only be used by a player." |
| `--player=Bob`, and nobody is called Bob | "No player matches 'Bob'. Use a name, an identity id, or sid/STEAMID." |
| `--player=Bob`, and two are called Bob | "2 identities are called 'Bob'. Use sid/STEAMID or the identity id." |
| `--faction=XYZ`, and there is none | "No faction matches 'XYZ'. Use a tag, a name or a faction id." |
| `--player` and `--faction` that don't belong together | "That player isn't in that faction." |
| `--block=Xyz`, and there is none | "No block class has 'Xyz' in its name." |
| `!monitor grids --gps=off` | "--gps doesn't take a value. Leave it out to keep it off, or write just --gps." |
| `!monitor sim --top=5` | "This only takes --secs=N, because it reads history for the whole server." |
| `!monitor sim 60` | "Write it as --secs=60." |
| `!monitor sim --secs=9999` | "--secs must be from 1 to 3600." |
| `!monitor rpcs --alloc` | "--alloc works with grids, blocktypes, blocks, players, factions, scripts, session, entities, logic, callbacks and mods." |
| `!monitor grids --inspect=0` | "--inspect and --takeme only work with !monitor physics." |
| `--alloc`, while Who allocates is off | "--alloc needs Who allocates. Turn it on with !monitor advanced allocs on, then run again." |

`--gps`, `--this`, `--details`, `--noblocks` and `--alloc` are on when they are there, so they never take `=`.

</details>

### When a run can't start

Only one run can go at a time. The reply says what is in the way:

| What is going on | Reply |
|---|---|
| Another admin's or player's run | "Player Two's grids run is going, about 25 s left. Try again after it." |
| Monitor's own run after it noticed lag | "Monitor's own lag run is going, about 4 s left. Its result goes to the Incidents tab." |
| A run that is finishing | "A run is finishing. Try again in a few seconds." |
| The server is paused | "The server is paused, so there's nothing to measure." |
| The world was ready less than 30 seconds ago | "Detail starts 30 seconds after the game is ready. Try again shortly." |
| Monitor stopped after an error | "Monitor has shut itself down, so it can't measure. The server log says why. A restart starts it again." |

### `!monitor diagnose`

**What it does.** Times everything, then shows the frame and the top of every list. This is the first command to use when the server lags.

**How to write it:**

| You type | Does |
|---|---|
| `!monitor diagnose` | 10 seconds, top 10 of every list. In the game, each list shows 3 rows. |
| `!monitor diagnose --top=3` | A shorter reply |
| `!monitor diagnose --secs=30 --details` | A longer run, with the owners of each grid |

**A reply** to `!monitor diagnose --secs=5 --top=3`. The [facts](#the-facts-at-the-top-of-every-run) come first and are left out here:

<details open><summary>The whole reply</summary>

```text
**Frame**
> `ms/f  Frame` Part
> `5.86  26.1%` Physics
> `0.42   1.9%` Entities before
> `0.28   1.3%` Entities after
> `0.02   0.1%` Callbacks
> `4.66  20.8%` Plugins
> `0.04   0.2%` GPS
**Top grids**
> `Main  Frame  Work  Peak   On` Grid
> `0.06   0.3%  0.00  1.05    M` rotor-parent-2 (7 blocks)
> `0.03   0.1%  0.00  6.71  M+W` pb-zone-safe (7 blocks)
> `0.01   0.0%  0.01  0.17  M+W` pb-single (5 blocks)
**Top block types**
> `Main  Frame  Work  Peak  On` Block type
> `0.08   0.4%  0.00  1.05   M` MyMotorStator
> `0.04   0.2%  0.00  6.71   M` MyBatteryBlock
> `0.01   0.0%  0.00  0.81   M` MyLandingGear
**Top players**
> `Main  Frame  Work  Peak   On` Player
> `0.15   0.7%  0.03  6.71  M+W` LivePlayer (21 grids)
> `0.02   0.1%  0.02  0.26  M+W` Probe Pilot 1 (3 grids)
> `0.01   0.0%  0.01  0.31  M+W` LiveRecent (4 grids)
**Top factions**
> `Main  Frame  Work  Peak   On` Faction
> `0.20   0.9%  0.07  6.71  M+W` <no faction> (36 grids)
> `0.00   0.0%  0.00  0.04  M+W` SPRT (3 grids)
**Top scripts**
> `Main  Frame  Work   Peak  On` Script
> `1.41   6.3%  0.00  32.64   M` 'pb-instant' in 'pb-instant'
> `1.32   5.9%  0.00  23.44   M` 'pb-zone-instant' in 'pb-zone-safe'
> `0.96   4.3%  0.00  10.73   M` 'pb-average' in 'pb-average'
**Top session components**
> `Main  Frame  Work   Peak  On` Component
> `6.16  27.4%  0.00  34.78   M` Sandbox.Game.World.MySector
> `5.87  26.2%  0.00  52.08   M` Sandbox.Engine.Physics.MyPhysics
> `0.24   1.1%  0.00   3.03   M` VRage.Game.Components.Session.MyEntityComponentUpdater
**Top RPCs received**
Nothing recorded.
**Top RPCs sent**
Nothing recorded.
**Top mods and plugins**
> ` Main  Frame  Work   Peak  On` Mod or plugin
> `12.53  55.9%  0.03  52.08   M` Game
> ` 5.32  23.7%  0.00  32.65   M` Mod: unnamed
> ` 4.35  19.4%  0.00  30.64   M` Plugin: Example plugin
**Top clusters**
Timed 2 of 2 active clusters, each alone in turn.
*This added at most 0.84 ms/f. Alone and Peak are ms per physics step, with every physics thread to itself, so they add up to more than normal physics.*
> `Grids   Km  Alone  Share   Peak` Cluster
> `   34  1.5   3.49  61.5%  11.43` [0] rotor-parent-2, pb-zone-safe
> `    5  0.1   2.18  38.5%  10.31` [1] planet-rotor-parent, planet-pad-2
*!monitor physics --inspect=N lists a cluster's grids. --takeme=N takes you there. --takeme=done brings you back.*
```

</details>

**How to read it, from the top:**

1. **Frame** says which part of the frame is large. Here **Physics** takes 26% and **Plugins** 21%.
2. **Top grids**, **Top block types** and **Top players** are small. So no grid is the cause.
3. **Top scripts** shows two scripts with a Main of 1.4 and 1.3 ms and a Peak over 20 ms. They cause stutters.
4. **Top mods and plugins** says `Plugin: Example plugin` takes 4.35 ms in every frame. It is the plugin that was made slow. This is the row to act on.
5. **Top clusters** says which group of grids costs physics the most. See [physics](#monitor-physics).

Some lists overlap, so don't add them together. A script that runs on its own schedule is counted in **Top scripts**, in `Mod: unnamed` and in a session component. It is not in its grid's row. See [Lag from a slow script](Lag-slow-script#a-script-is-not-counted-in-its-grid).

![Quasar's Chat page with the end of the reply to !monitor diagnose. It lists mods and plugins, then two physics clusters.](images/chat-diagnose.png)

*A test server. The end of a !monitor diagnose reply on Quasar's Chat page: the mods and plugins, then the physics clusters.*

### `!monitor grids`

**What it does.** Lists the costliest grids.

**How to write it:**

| You type | Shows |
|---|---|
| `!monitor grids` | The top 10 grids |
| `!monitor grids --details` | With ids, owners and factions |
| `!monitor grids --player=Player One` | Only that player's blocks |
| `!monitor grids --faction=HLR --top=5` | Only that faction's blocks, top 5 |
| `!monitor grids --gps` | And sends you GPS markers for them |

It takes [every option](#options).

**A reply** to `!monitor grids --details`, first 5 rows:

```text
> `Main  Frame  Work  Peak   On` Grid
> `0.04   0.3%  0.00  0.44    M` rotor-parent-2 #510000000000000024 (LivePlayer [<no faction>])
> `0.01   0.0%  0.01  0.09  M+W` pb-single #510000000000000059 (Probe Pilot 1 [<no faction>])
> `0.01   0.1%  0.00  0.35    M` rotor-parent #510000000000000019 (LivePlayer [<no faction>])
> `0.01   0.1%  0.00  0.23    M` planet-rotor-parent #510000000000000047 (LivePlayer [<no faction>])
> `0.01   0.0%  0.01  0.19  M+W` pb-light #510000000000000052 (Probe Pilot 1 [<no faction>])
```

**Line by line:**

| Part | Meaning |
|---|---|
| `0.04` | The grid takes 0.04 ms of game thread time in each frame. |
| `0.3%` | That is 0.3% of a frame. |
| `0.44` | Its slowest call took 0.44 ms. |
| `#510000000000000024` | The grid's id, for `--grid=ID`. Only with `--details`. |
| `(LivePlayer [<no faction>])` | The owner, and the owner's faction. Here the owner is in none. |

A grid removed during the run still shows, with "(removed)" after its name. With `--gps`, one more reply follows: "Sent 10 GPS markers. !monitor cleangps removes them." New markers replace the ones Monitor sent you before.

<details><summary>The same kind of reply in the game (made-up data)</summary>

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

</details>

### `!monitor blocktypes`

**What it does.** Lists the costliest kinds of block. Use it to find a kind that adds up, such as all rotors together.

**How to write it.** `!monitor blocktypes`, or for one grid `!monitor blocktypes --grid=ID`. See [options](#options).

**A reply:**

```text
> `Main  Frame  Work  Peak  On` Block type
> `0.07   0.4%  0.00  1.20   M` MyMotorStator
> `0.01   0.0%  0.00  0.18   M` MyBatteryBlock
> `0.00   0.0%  0.00  0.09   M` MyLandingGear
> `0.00   0.0%  0.00  0.08   M` MyShipConnector
> `0.00   0.0%  0.00  0.01   M` MyMotorSuspension
```

**Line by line:** all rotors together (`MyMotorStator`) take 0.07 ms in each frame. The names are the game's class names. You can give a part of one to `--block`.

### `!monitor blocks`

**What it does.** Lists the costliest exact blocks, by the game's block id. Use it to tell a large refinery from a small one, or a modded block from the game's own.

**How to write it.** `!monitor blocks`, or `!monitor blocks --block=Refinery`. See [options](#options).

**A reply:**

```text
> `Main  Frame  Work  Peak  On` Block
> `0.11   0.6%  0.00  5.48   M` LargeStator
> `0.01   0.0%  0.00  3.68   M` Connector
> `0.01   0.0%  0.00  0.14   M` LargeBlockBatteryBlock
> `0.00   0.0%  0.00  0.17   M` LargeBlockLandingGear
> `0.00   0.0%  0.00  0.01   M` Suspension1x1
```

**Line by line:** the large-grid rotor (`LargeStator`) costs the most. Its slowest call took 5.48 ms.

### `!monitor players`

**What it does.** Lists the costliest players. A player's cost is all the blocks they own, over all grids.

**How to write it.** `!monitor players`, or `!monitor players --top=20`. See [options](#options).

**A reply:**

```text
> `Main  Frame  Work  Peak   On` Player
> `0.09   0.7%  0.02  0.89  M+W` LivePlayer
> `0.01   0.1%  0.02  0.10  M+W` Probe Pilot 1
> `0.01   0.1%  0.01  0.27  M+W` LiveRecent
> `0.01   0.0%  0.00  0.13  M+W` Nobody
> `0.00   0.0%  0.00  0.10  M+W` Space Pirates
> `0.00   0.0%  0.00  0.04  M+W` LiveCombined
```

**Line by line:** the blocks of LivePlayer take 0.09 ms in each frame. `Nobody` is all blocks without an owner. `Space Pirates` is the game's own pirates.

### `!monitor factions`

**What it does.** Lists the costliest factions, by the blocks their members own.

**How to write it.** `!monitor factions`, or `!monitor factions --secs=30`. See [options](#options).

**A reply:**

```text
> `Main  Frame  Work  Peak   On` Faction
> `0.19   0.8%  0.07  3.04  M+W` <no faction>
> `0.01   0.1%  0.00  2.01  M+W` SPRT
```

**Line by line:** `<no faction>` is every owner who is in no faction. `SPRT` is the tag of the Space Pirates.

### `!monitor scripts`

**What it does.** Lists the costliest programmable blocks, as 'block name' in 'grid name'.

**How to write it.** `!monitor scripts`, or for one player `!monitor scripts --player=Player One`. See [options](#options).

**A reply,** first 5 rows:

```text
> `Main  Frame  Work   Peak  On` Script
> `1.29   7.3%  0.00  31.05   M` 'pb-instant' in 'pb-instant'
> `1.29   7.3%  0.00  30.42   M` 'pb-zone-instant' in 'pb-zone-safe'
> `0.72   4.1%  0.00   9.50   M` 'pb-average' in 'pb-average'
> `0.18   1.0%  0.00  10.32   M` 'pb-single' in 'pb-single'
> `0.17   1.0%  0.00  10.76   M` 'pb-zone-slow' in 'pb-zone-safe'
```

**Line by line:** `pb-instant` takes 1.29 ms per frame on average, but its slowest call took 31 ms. So it does nothing in most frames, and then a lot at once. That is a stutter. See [Lag from a slow script](Lag-slow-script).

### `!monitor session`

**What it does.** Lists the costliest session components. A session component is code that runs once per frame for the whole world. Many mods have one.

**How to write it.** `!monitor session`. It takes `--secs`, `--top` and `--alloc`.

**A reply,** first 5 rows:

```text
> `Main  Frame  Work   Peak  On` Component
> `5.28  32.1%  0.00  75.06   M` Sandbox.Game.World.MySector
> `4.23  25.7%  0.00  77.01   M` Sandbox.Engine.Physics.MyPhysics
> `0.19   1.2%  0.00   3.30   M` VRage.Game.Components.Session.MyEntityComponentUpdater
> `0.05   0.3%  0.00   3.55   M` CoreSystems.Session
> `0.03   0.2%  0.00   7.90   M` Sandbox.Game.SessionComponents.MySessionComponentTrash
```

**Line by line:** names that start with `Sandbox` or `VRage` are the game's own. `MySector` runs grids and scripts, and `MyPhysics` runs physics. `CoreSystems.Session` belongs to the mod WeaponCore.

### `!monitor entities`

**What it does.** Lists the costliest kinds of entity, such as grids or characters.

**How to write it.** `!monitor entities`. It takes `--secs`, `--top` and `--alloc`.

**A reply:**

```text
> `Main  Frame  Work  Peak   On` Entity type
> `0.07   0.4%  0.08  5.55  M+W` MyCubeGrid
> `0.12   0.6%  0.00  2.74    M` All blocks
```

**Line by line:** `MyCubeGrid` is the grids themselves. `All blocks` is every block together.

### `!monitor logic`

**What it does.** Lists the costliest game logic components. These are pieces of code tied to a block or a grid. Many mods use them.

**How to write it.** `!monitor logic`, or `!monitor logic --top=20`. It takes `--secs`, `--top` and `--alloc`.

**A reply:**

```text
> `Main  Frame  Work   Peak  On` Game logic
> `4.55  26.3%  0.00  22.41   M` Sandbox.Game.EntityComponents.MyIngameScriptComponent
> `0.01   0.0%  0.00   0.96   M` VRage.Game.Components.MyNullGameLogicComponent
```

**Line by line:** `MyIngameScriptComponent` is the part of the game that runs programmable blocks. Its 4.55 ms is the scripts.

### `!monitor callbacks`

**What it does.** Lists the costliest grid callbacks and deferred callbacks. These are jobs the game sets aside and runs a little later.

**How to write it.** `!monitor callbacks`. It takes `--secs`, `--top` and `--alloc`.

**A reply:**

```text
> `Main  Frame  Work  Peak   On` Callback
> `0.01   0.1%  0.03  0.22  M+W` MyResourceDistributorComponent.UpdateBeforeSimulation
```

**Line by line:** `MyResourceDistributorComponent` shares out power and gas in grids. It mostly runs on worker threads here, so Work is larger than Main.

### `!monitor rpcs`

**What it does.** Lists the costliest RPCs, the network messages that ask for something to be done. First the ones from players, then the biggest ones the server sent.

**How to write it.** `!monitor rpcs`, or `!monitor rpcs --secs=30`. It takes `--secs` and `--top`.

**A reply,** from the test server with no players, without the facts:

```text
**Received**
Nothing recorded.
**Sent**
Nothing recorded.
```

With players online, **Received** has a row for each RPC with its time, and **Sent** has KB/s and Events/f. An RPC with a large Main or a very high number of calls is the one to look at. See [Lag from the network](Lag-network).

### `!monitor mods`

**What it does.** Lists the costliest mods and plugins, by whose code took the time. The top 3 show up to 3 of their parts under them.

**How to write it.** `!monitor mods`. It takes `--secs`, `--top` and `--alloc`.

**A reply:**

```text
> `Main  Frame  Work   Peak  On` Mod or plugin
> `9.33  62.2%  0.03  46.02   M` Game
> `5.12  34.1%  0.00  46.02   M`  Sandbox.Game.World.MySector
> `3.83  25.5%  0.00  33.84   M`  Sandbox.Engine.Physics.MyPhysics
> `0.21   1.4%  0.00   1.96   M`  VRage.Game.Components.Session.MyEntityComponentUpdater
> `4.56  30.4%  0.00  45.25   M` Mod: unnamed
> `4.56  30.4%  0.00  45.25   M`  Sandbox.Game.EntityComponents.MyIngameScriptComponent
> `2.41  16.1%  0.00  17.16   M` Plugin: Example plugin
> `2.41  16.1%  0.00  17.16   M`  SenX.Monitor.LiveProbe.LiveProbePlugin
> `0.05   0.3%  0.00   1.43   M` Mod: WeaponCore - 3.0
> `0.00   0.0%  0.00   0.05   M` Mod: MagnetarMod
> `0.00   0.0%  0.00   0.00   M` Plugin: LinuxCompat
> `0.00   0.0%  0.00   0.00   M` Plugin: Error Reporting
> `0.00   0.0%  0.00   0.00   M` Plugin: SenX.Monitor.QuasarCompanion
> `0.00   0.0%  0.00   0.00   M` Plugin: DotNetCompat
```

**Line by line:**

| Row | Meaning |
|---|---|
| `Game` | The game's own code. Its parts are under it, a little to the right. |
| `Mod: unnamed` | Code the game runs as a script of no mod. Here it is the part that runs programmable blocks. |
| `Plugin: Example plugin` | A plugin, with its class under it. It takes 2.41 ms in every frame. |
| `Mod: WeaponCore - 3.0` | A Workshop mod. It costs almost nothing here. |

[Example: track a mod or a plugin](Example-mods-and-plugins) goes on from here.

<details><summary>With --alloc: ordered by memory</summary>

```text
> `Alloc KB/f   Main  Work` Mod or plugin
> `       2.5  10.34  0.03` Game
> `       1.5   4.67  0.00` Mod: unnamed
> `       0.3   0.06  0.00` Mod: WeaponCore - 3.0
```

**Alloc KB/f** is new memory in KB per frame. Memory that is thrown away again has to be cleaned up, and that can pause the server. See [Lag from memory and garbage collection](Lag-memory-and-gc).

</details>

### `!monitor physics`

**What it does.** Times physics, then lists the costliest physics clusters. A physics cluster is a group of grids and other objects close together, which the physics engine moves as one unit. It has nothing to do with a cluster of servers.

**How to write it.** `!monitor physics`. It takes `--secs` and `--top`.

**A reply,** without the facts:

```text
> `ms/f  Frame` Stage
> `4.02  23.0%` Physics
> `0.00   0.0%`  Raycasts
> `3.95  22.5%`  Step
> `0.06   0.3%`  Rigid bodies
Timed 2 of 2 active clusters, each alone in turn.
*This added at most 0.84 ms/f. Alone and Peak are ms per physics step, with every physics thread to itself, so they add up to more than normal physics.*
> `Grids   Km  Alone  Share   Peak` Cluster
> `   34  1.5   1.96  51.1%  16.41` [0] rotor-parent-2, pb-single
> `    5  0.1   1.87  48.9%  17.34` [1] planet-rotor-parent, planet-pad-2
*!monitor physics --inspect=N lists a cluster's grids. --takeme=N takes you there. --takeme=done brings you back.*
```

**Line by line:**

| Part | Meaning |
|---|---|
| Physics, Raycasts, Step, Rigid bodies | The stages of physics. **Step** is where things move and collide. |
| Timed 2 of 2 active clusters | Monitor lets each cluster run alone for a moment, to see what it costs. |
| `[0]` | The cluster's number, then its two costliest grids. |
| Grids, Km | How many grids are in it, and how wide it is. |
| Alone | How long it takes when it runs alone, with all physics threads for itself. Use it to rank clusters. |
| Share | Its share of all cluster time. |
| Peak | Its slowest step, in ms. |

**Then look at a cluster.** You can use these after `physics` or `diagnose`. Each admin has their own last result. The console and bots share one.

| You type | Does |
|---|---|
| `!monitor physics --inspect=0` | Lists the grids in cluster 0, sorted by faction and owner, at most 30. |
| `!monitor physics --takeme=0` | Moves you to a free spot by the biggest grid in cluster 0, and sends GPS markers for its grids. |
| `!monitor physics --takeme=done` | Takes you back to where you were before your first `--takeme`, and removes the markers. |

> **Careful:** `--takeme` moves your character. In gravity you arrive a few metres above the top of the grid, with your jetpack on. Leave your seat first, and be alive.

<details><summary>Everything --inspect and --takeme can reply</summary>

| When | Reply |
|---|---|
| `--takeme=0` worked | "You're near cluster 0 (positions from the run 25 s ago). --takeme=N goes to another. --takeme=done brings you back, unless you run physics or diagnose again first." |
| `--takeme=done` worked | "Back where you were. Your Monitor GPS markers are removed." |
| `--takeme=done` in a seat | "Leave your seat first, then --takeme=done brings you back." Your spot is kept. |
| Your spot is forgotten | "Your Monitor GPS markers are removed. There's no spot to take you back to: a new physics or diagnose run, a respawn or leaving the server forgets it." |
| You are dead | "You need a living character to do that." |
| There is no result yet | "Run !monitor physics or !monitor diagnose first." |
| You added another option | "--inspect and --takeme read the last result, so they take no other options." |
| `--takeme` from the console or a bot | "--takeme can only be used by a player." |
| `--inspect` found more than 30 grids | "And N more, not listed here. The Quasar Runs tab shows the 30 that cost most." |

</details>

Timing clusters changes how the game schedules physics for a short time. Monitor does it only when you ask, with `physics` or `diagnose`, and in its own lag runs when **Also time physics clusters** is on (see [Settings](Settings#lag-settings)). If it isn't safe, for example because another plugin changes the same physics code, the run goes ahead without clusters, and the reply says why: "Clusters weren't timed, because ...".

---

## Admin commands: looking inside a method

### `!monitor drill NAME`

**What it does.** Times everything that one method calls. A method is one named piece of a program. Use it when a list has named a mod, a plugin or a part of the game, and you want to know what in it is slow.

**How to write it:**

| You type | Looks inside |
|---|---|
| `!monitor drill UpdateAfterSimulation` | A method whose name contains this text |
| `!monitor drill 2` | Row 2 of the last result |
| `!monitor drill ExampleShield --secs=30` | A mod's method, for 30 seconds. From 1 to 120. 10 if you leave it out. |

You can search plugin updates, session components, methods that other plugins patched, and anything Monitor has already timed. If several methods match, the reply lists up to 10, and you pick one with its number.

**A reply** to `!monitor drill LiveProbePlugin.Update --secs=8`:

```text
### LiveProbePlugin.Update
`Owner   ` **Plugin: Example plugin**
`Over    ` **8 s**
`Calls   ` **1 /f**
`Main    ` **2.93 ms/f**
`Work    ` **0.00 ms/f**
`Own work` **0.01 ms/f**
> `Calls/f  Main  Work   Peak  On` Call
> `      1  2.91  0.00  16.01   M` [0] FrameCost.Spend (Plugin: Example plugin)
> `      1  0.00  0.00   0.00   M` [1] LiveProbePlugin.get_Cost (Plugin: Example plugin)
*Main and Work are ms/f, Peak is ms. On is M for the game thread, W for workers, M+W for both, and - where no time was recorded. !monitor drill N looks inside row N. The Inside tab shows the same.*
```

**Line by line:**

| Line | Meaning |
|---|---|
| Owner | Whose code it is. |
| Over | How long it was timed. |
| Calls 1 /f | The method runs once in every frame. |
| Main, Work | What the method takes, with everything it calls. |
| Own work | Time in the method itself, and not in the calls it makes. |
| `[0] FrameCost.Spend` | The costliest thing it calls. It takes 2.91 of the 2.93 ms, so the cause is in there. `!monitor drill 0` looks inside it. |

The reply shows up to 15 rows. [Example: which method is slow](Example-method-calls) follows a call down step by step.

**Other replies:**

| When | Reply |
|---|---|
| You gave no name | "Give part of a method's name, such as !monitor drill MyPlugin.Update, or a row number from the last result." |
| Nothing matches | "Nothing matches 'X'. Plugin updates, session components, patched methods and whatever timing has seen can be searched." |
| Several match | "3 matches. Pick one with !monitor drill N:" or "12 matches, first 10 shown. Type more of the name, or pick one with !monitor drill N:" |
| `drill 9`, with no row 9 | "There's no row 9 in the last result. Search with !monitor drill NAME first." |
| The method was forgotten since the search | "That method isn't known any more. Search again with !monitor drill NAME." |
| `--secs` is out of range | "A drill-down lasts from 1 to 120 seconds." |
| Another one is going | "A drill-down is already going, about N s left." |
| There is nothing to look into | "NAME has no code of its own to look inside, such as an interface or a delegate." |
| It was never called | "It never ran, or the compiler built it into its caller. Try the caller." |
| Timing cost more than 3 ms per frame | "Stopped early, because timing this was costing the server too much." |
| Timing added more than a tenth | "Timing added about 40% to its time, so these read high." |
| Timing cost as much as the method | "Timing cost as much as the method's own time, or more, so these read high." |

---

## Admin commands: settings

These commands change what Monitor does on this one server. `watch`, `advanced` and `debug` last until the server restarts, or until anyone saves Monitor's settings in Quasar. To change a setting for good, use the **Incidents** tab. See [Settings](Settings).

### `!monitor detail`

**What it does.** Sets how much Monitor measures in the background.

| You type | Reply |
|---|---|
| `!monitor detail grouped` | "Detail is grouped. One related group is measured at a time, so compare groups by share of the frame." This is the default. |
| `!monitor detail everything` | "Detail is everything. Every call is timed until you change it." This costs the server more. |
| `!monitor detail off` | "Detail is off. Runs still work, but background totals stop, so !monitor top, !monitor mine and the background charts have no new data." |
| Anything else | "Use grouped, everything or off." |

### `!monitor everything`

**What it does.** Times every call all the time, until you turn it off. It is the short way to write `detail everything` and back.

| You type | Reply |
|---|---|
| `!monitor everything on` | "Everything is on. Every call is timed until you turn it off." |
| `!monitor everything off` | "Everything is off. Detail is back to grouped." Or back to the mode you had before. |
| `!monitor everything off`, when it wasn't on | "Everything was already off. Detail is grouped." |

> **Careful:** this costs the server more in every frame. Turn it off when you are done. A restart also turns it off: detail is `grouped` again.

### `!monitor watch`

**What it does.** Turns lag alerts on or off. When they are on, Monitor watches for lag, tells admins, and measures by itself. See [Lag alerts and incidents](Lag-alerts-and-incidents).

| You type | Reply |
|---|---|
| `!monitor watch on` | "Watching for lag is on. Monitor posts alerts and gathers evidence when it notices lag." This is the default. |
| `!monitor watch off` | "Watching for lag is off: no alerts, incidents or automatic runs until the server restarts, or until Quasar sends its settings again." |

When Monitor notices lag, admins in the game get "Monitor noticed lag, and is gathering the evidence." When the evidence is in, they get, for example, "Monitor's evidence is in. The costliest grid was Iron Hauler (Player One [HLR]): 3.20 ms/f on the game thread. The Incidents tab has the rest." Both need the setting **Tell admins in the game**, which is on by default (see [Settings](Settings#lag-settings)).

### `!monitor trigger`

**What it does.** The same as [`watch`](#monitor-watch), with the same replies. Write `!monitor trigger on` or `!monitor trigger off`.

### `!monitor stop`

**What it does.** Ends the run that is measuring, without a result. Use it when a long run is in your way.

| When | Reply |
|---|---|
| A run was measuring | "Stopped the run. Nothing was reported." Whoever started it gets the same reply. |
| Nothing was going | "Nothing is running." |

### `!monitor advanced`

**What it does.** Turns two extra measurements on or off: [Not running](Advanced#not-running) and [Who allocates](Advanced#who-allocates). They cost the server something, so they are off until you want them.

| You type | Reply |
|---|---|
| `!monitor advanced` | "Not running: off. Who allocates: off. Use !monitor advanced notrunning on or off, or !monitor advanced allocs on or off." |
| `!monitor advanced notrunning on` | "Not running is on until the server restarts, or until Quasar sends its settings again. Runs now show how long the game thread was off its core for any reason: waiting on its own worker threads, locks, disk or garbage collection, or the machine being busy." On Linux one more sentence follows: "On Linux, Waiting for a core is the part where the machine was busy." |
| `!monitor advanced notrunning off` | "Not running is off." |
| `!monitor advanced allocs on` | "Who allocates is on until the server restarts, or until Quasar sends its settings again. See it with !monitor top allocs, or add --alloc to a run." |
| `!monitor advanced allocs off` | "Who allocates is off." |

<details><summary>When a measurement isn't available</summary>

| When | Reply |
|---|---|
| `!monitor advanced`, and the server can't make one | That one shows as "not available". |
| `notrunning on`, where it can't be measured | "Not running isn't available on this server, because Monitor can't read the game thread's CPU time here." |
| `allocs on`, where it can't be measured | "Who allocates isn't available on this server's .NET version." |
| `!monitor advanced`, when its memory failed | Who allocates shows as "on, but its memory couldn't be set up". |
| `allocs on`, while it is on but its memory failed | "Who allocates couldn't set up the memory it needs, so it measures nothing. Turning it off and on again tries again. The server log says why." |
| `allocs on` again, from off, after that | "Who allocates is on until the server restarts, or until Quasar sends its settings again. Its memory couldn't be set up last time, so Monitor is trying again. !monitor advanced shows whether it worked." |

</details>

### `!monitor debug`

**What it does.** Makes Monitor write its info and warning lines to the server log. Turn it on before you collect logs for a report.

| You type | Reply |
|---|---|
| `!monitor debug on` | "Debug logs are on until the server restarts, or until Quasar sends its settings again." |
| `!monitor debug off` | "Debug logs are off. Monitor writes only errors and the notes an admin must always see." This is the default. |

Those notes include who asked Monitor to change the server. See [Settings](Settings#history-and-logs).

<details><summary>On the unsupported Torch build</summary>

`watch`, `trigger`, `debug` and `advanced` save the change in Monitor's own settings there, so it lasts through restarts. The replies to `debug on`, `advanced notrunning on`, `advanced allocs on` and `watch off` say so, for example "Watching for lag is off, and that's saved: no alerts, incidents or automatic runs until it's turned on again." Turning something off, and `watch on`, are saved too, though the reply doesn't say so.

`!monitor advanced` on its own, or a refusal, saves nothing. If Monitor didn't start properly, a reply that changes something ends "Monitor didn't start properly, so this isn't saved and lasts until the server restarts."

</details>

---

**Next:** [Example: laggy grids and players](Example-grids-and-players) · **See also:** [Find lag](Find-lag), [Permissions](Permissions), [Settings](Settings), [Glossary](Glossary)
