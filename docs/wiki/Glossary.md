# Glossary

**In short:** Every special word that Monitor uses, in plain words, from A to Z. To find one quickly, press Ctrl+F in your browser and type it.

## If you are new, read these first

[Frame](#frame) · [ms/f](#msf) · [Frame budget](#frame-budget) · [Sim speed](#sim-speed) · [Game thread](#game-thread) · [Worker thread](#worker-thread) · [Lag](#lag) · [Run](#run) · [Incident](#incident)

## On this page

- **A**: [All other](#all-other), [Alloc KB/f](#alloc-kbf), [Alone](#alone), [Armor and other simple blocks](#armor-and-other-simple-blocks), [Audit](#audit), [Available frame time](#available-frame-time)
- **B**: [Background total](#background-total), [Baseline](#baseline), [Block definition](#block-definition), [Block type](#block-type)
- **C**: [Callback](#callback), [Calls/f](#callsf), [CanControlServers](#cancontrolservers), [CanEditConfigs](#caneditconfigs), [CanManageDiscord](#canmanagediscord), [CanView](#canview), [Capacity](#capacity), [Census](#census), [Class name](#class-name), [Cluster (physics)](#cluster-physics), [Cluster (Quasar)](#cluster-quasar), [Concealed grid](#concealed-grid), [Cooldown](#cooldown), [Copy](#copy), [Coverage](#coverage)
- **D**: [Dash](#dash), [Debug logs](#debug-logs), [Detail](#detail), [Drifted](#drifted), [Drill](#drill)
- **E**: [Entity type](#entity-type), [EOS](#eos), [Events](#events), [Everything else](#everything-else), [Evidence](#evidence)
- **F**: [Fingerprint](#fingerprint), [Frame](#frame), [Frame (column)](#frame-column), [Frame budget](#frame-budget)
- **G**: [Game logic](#game-logic), [Game thread](#game-thread), [GC](#gc), [GC mode](#gc-mode), [Gen 0/1/2](#gen-012), [GPS](#gps), [Grace window](#grace-window), [Grid](#grid)
- **H**: [Heatmap](#heatmap), [History](#history)
- **I**: [Identity ID](#identity-id), [Idle](#idle), [Incident](#incident), [Its own work](#its-own-work)
- **J**: [Join hitch](#join-hitch)
- **L**: [Lag](#lag), [Lag trip](#lag-trip), [Left alone](#left-alone), [Live](#live)
- **M**: [Magnetar](#magnetar), [Main](#main), [Main waiting](#main-waiting), [Main, Worker, Mixed](#main-worker-mixed), [Marker](#marker), [Method](#method), [Mod](#mod), [ms](#ms), [ms/f](#msf)
- **N**: [n/a](#na), [Node](#node), [Not running](#not-running)
- **O**: [On](#on), [Other types](#other-types), [Owner](#owner)
- **P**: [p50, p95, p99](#p50-p95-p99), [Parallel work](#parallel-work), [Part](#part), [Patch](#patch), [Patch site](#patch-site), [PatchCheck](#patchcheck), [PCU](#pcu), [Peak](#peak), [Ping](#ping), [Plugin](#plugin), [Postfix](#postfix), [Prefix](#prefix), [Profile](#profile), [Programmable block](#programmable-block)
- **Q**: [Quasar](#quasar), [Queue](#queue)
- **R**: [Range](#range), [Rank](#rank), [Recovered above](#recovered-above), [Refused](#refused), [Replication](#replication), [RPC](#rpc), [Rubberbanding](#rubberbanding), [Run](#run)
- **S**: [Sample](#sample), [Script](#script), [SeenShare](#seenshare), [Self](#self), [Session component](#session-component), [Sim speed](#sim-speed), [Spike](#spike), [State sync](#state-sync), [Station](#station), [Steam ID](#steam-id)
- **T**: [Thread](#thread), [Thread change](#thread-change), [Timing cost](#timing-cost), [Torch](#torch), [Transpiler](#transpiler), [Treemap](#treemap)
- **U**: [Universe](#universe)
- **W**: [Waiting for a core](#waiting-for-a-core), [Webhook](#webhook), [Who allocates](#who-allocates), [Work](#work), [Worker thread](#worker-thread), [World Authority](#world-authority)

---

### All other

The time of every row that a [background total](#background-total) left out of a list, added together. Only the top chart on the **Costs** tab shows it, as **All other types**.

### Alloc KB/f

How much memory something used up, in KB per [frame](#frame). A lot of it makes more [garbage collections](#gc). It is measured only when [Who allocates](#who-allocates) is on.

### Alone

How long one [physics cluster](#cluster-physics) takes when it is timed by itself. Use it to see which cluster costs the most. Only the physics lists show it.

### Armor and other simple blocks

Blocks with no logic, such as armor. The game doesn't count these by type. Monitor counts every block that isn't in a type.

### Audit

A measurement on the **Patches** tab. It splits a method's time into the code that plugins added and the game's own code. See [Patches](Reading-the-pages#patches).

### Available frame time

The part of the [frame budget](#frame-budget) that is still free. With 16.67 ms to spend and 12 ms used, 4.67 ms are available. Near 0, the server is about to slow down.

### Background total

Every 30 seconds, Monitor adds up what it measured in the background. These numbers cost almost nothing and are good for trends. For exact numbers, use a [run](#run).

### Baseline

What is normal for your server at each hour of the day. Quasar learns it from history. See [Baselines](Lag-alerts-and-incidents#baselines).

### Block definition

One exact block, such as one size of one thruster. A [block type](#block-type) can hold many of them.

### Block type

The game's kind of block, such as Assembler. Every size and every mod of that kind counts as one type.

### Callback

A small piece of code that a grid or the game calls back, or puts off for later.

### Calls/f

Calls per [frame](#frame): how often something ran in each frame, on average.

### CanControlServers

A Quasar permission. With it you can start and delete runs, start an audit, and use **Inside** and **Profile**. See [Permissions](Permissions).

### CanEditConfigs

A Quasar permission. With it you can read and change Monitor's settings. See [Permissions](Permissions).

### CanManageDiscord

A Quasar permission. With it you can see and change the Discord alerts. See [Permissions](Permissions).

### CanView

A Quasar permission. With it you can open the **Monitor** page and read what it shows. See [Permissions](Permissions).

### Capacity

An estimate of how many players the server can hold before it slows down. You find it on the **World** tab.

### Census

Monitor's count of what is in the world: players, factions, grids, blocks, [PCU](#pcu) and more. It runs every 30 seconds. `!monitor census` shows the latest one.

### Class name

The game's code name for a kind of block or object, such as `MyShipDrill`. Runs show it, and the option `--block` uses it.

### Cluster (physics)

A group of objects that are close together. The physics engine works on each cluster as one unit. See [Lag from physics](Lag-physics).

### Cluster (Quasar)

A group of servers that run one world together. Each of them is a [node](#node). Monitor shows the whole cluster in the [Universe view](Universe-view).

### Concealed grid

A grid that a concealment plugin has stopped, usually because nobody is near. It costs almost nothing.

### Cooldown

The shortest time between two [lag trips](#lag-trip). It is 5 minutes if you don't change it.

### Copy

A grid that a [node](#node) shows but doesn't run. Another node runs it. Monitor doesn't count copies in the totals.

### Coverage

In a [run](#run): how much of the measured time fits in the lists. Near 100% means almost nothing is missing.

### Dash

A dash in place of a number means Monitor doesn't have the value. In a list of costs it means the row wasn't among the costliest then. It doesn't mean zero.

### Debug logs

A setting that makes Monitor write more to the logs. It is off if you don't change it. Monitor then writes only errors and the notes an admin must always see, such as who started a run.

### Detail

How much Monitor measures in the background: `grouped`, `everything` or `off`. See [Background detail](Settings#background-detail).

### Drifted

A game update changed code that Monitor measures. Monitor still times it, but can miss some calls there. `!monitor health` lists these places.

### Drill

Looking inside one method by timing everything it calls. You do it with `!monitor drill` or on the **Inside** tab.

### Entity type

The game's kind of object in the world, such as a grid or a character.

### EOS

Epic Online Services, a network that some players connect through. It doesn't report waiting data, so these players always show a [queue](#queue) of 0.

### Events

Two meanings. On the **Network** tab: single messages the server sends, one kind of [RPC](#rpc). On the **Overview** tab and the full board: the list of things that happened, such as saves, restarts and lag.

### Everything else

A box in the [treemap](#treemap) **Mods and their parts**. It holds the time of a mod or plugin that none of its listed parts explains.

### Evidence

What Monitor keeps when it notices lag: the slowest frames just before, the slowest single calls, and a run.

### Fingerprint

A short code worked out from a game method. When a game update changes the method, the fingerprint changes, and Monitor marks the place as [drifted](#drifted).

### Frame

One step of the game. The server tries to run 60 frames each second. In each one it moves things, runs blocks and scripts, and talks to players.

### Frame (column)

In chat replies: the time on the game thread as a share of the average frame.

### Frame budget

The time one frame may take: 16.67 ms. When frames take longer, the game slows down.

### Game logic

Code that a mod attaches to a block or another object.

### Game thread

The one line of work that runs each frame from start to end. It is also called the main thread, or **Main**. When it is slow, the frame is slow.

### GC

Garbage collection: the server frees memory it doesn't need any more. A full one can pause the game for a moment. See [Lag from memory](Lag-memory-and-gc).

### GC mode

The setting for how the server's garbage collection works, such as "Server, SustainedLowLatency". It matters when garbage collections show up as lag.

### Gen 0/1/2

The three kinds of garbage collection. Gen 0 and gen 1 are small and quick. Gen 2 is the full one, and it can pause the server.

### GPS

A marker in the game. A **GPS** button copies a line that you paste into the game to get a marker at that grid.

### Grace window

The seconds after a player appears during which one long frame counts as a [join hitch](#join-hitch) and not as lag. It is 15 seconds if you don't change it.

### Grid

A ship, a station or any other thing built from blocks.

### Heatmap

A chart made of coloured cells. Each row is one thing, time goes from left to right, and a brighter cell cost more. See [The full charts](Lag-full-charts#heatmaps-when-did-it-cost-time).

### History

What Quasar keeps of the past, so that charts can go back in time. You choose how long. See [History and logs](Settings#history-and-logs).

### Identity ID

The number the game gives to a player in one world. You can use it in place of the player's name.

### Idle

A [node](#node) that runs no part of the world now. It waits until it is needed. This isn't a fault.

### Incident

A record of one stretch of lag, from its start to its end, with the [evidence](#evidence). You find them on the **Incidents** tab.

### Its own work

On the **Inside** tab: time a method spends itself, not in anything it calls. When it is large, you have found the place.

### Join hitch

One long frame just after a player's character appears, while the game loads files for the asteroids around it. Monitor doesn't count it as lag. See [Join hitch](Join-hitch).

### Lag

The game runs slower than normal. [Sim speed](#sim-speed) falls below 1.00.

### Lag trip

The moment Monitor decides that the server is lagging. A trip opens an [incident](#incident), and can start a run and send alerts.

### Left alone

A place in the game's code that Monitor found but didn't touch, because it couldn't do so safely. Nothing is measured there.

### Live

A switch at the top of the page. While it is on, the charts move with new data. Turn it off to hold them still.

### Magnetar

The program that loads plugins into a Space Engineers server. Monitor's server part is a Magnetar plugin.

### Main

Time on the [game thread](#game-thread), in ms per frame. This is the time that can slow a frame, so look at it first.

### Main waiting

In a [run](#run): how long the game thread waited for worker threads, per frame.

### Main, Worker, Mixed

The labels in the **Thread** column. They say if the time went on the game thread, on [worker threads](#worker-thread), or on both. See [Thread tracking](Thread-tracking).

### Marker

A dashed line on a chart. It marks an event, such as a save, a restart or lag.

### Method

A named piece of code that does one job. Names look like `MyCubeGrid.UpdateAfterSimulation`: first the owner, then the job.

### Mod

An addition from the Steam Workshop that belongs to a world. Players download it too. Monitor shows it as **Mod:** and its name.

### ms

Millisecond: one thousandth of a second.

### ms/f

Milliseconds per frame: the time something takes in each frame, on average. Compare it with the 16.67 ms of the [frame budget](#frame-budget).

### n/a

Not available. Monitor couldn't measure this value here, and it shows no number instead of a wrong one. See [Not available](Advanced#not-available).

### Node

One server of a [Quasar cluster](#cluster-quasar). Each node runs one or more parts of the world.

### Not running

Time in a frame when the game thread wasn't working on a CPU core, for any reason. It is measured only when you turn it on. See [Not running](Advanced#not-running).

### On

In chat replies from Discord and the console: the thread label. `M` is the game thread, `W` is worker threads, `M+W` is both, and `-` is no time.

### Other types

On the **World** tab: all block types that aren't among the 10 biggest, added together.

### Owner

The player who owns a grid or a block. Costs are added up by owner in the list **Players**.

### p50, p95, p99

Ways to say how slow the slow frames are. p95 is the time that 95% of frames stay under. p99 is the same for 99%, and p50 is the middle frame.

### Parallel work

In a [run](#run): work on [worker threads](#worker-thread), added up over all of them, per frame. It isn't frame time.

### Part

Two meanings. In the [Tree](Reading-the-pages#tree): one piece of the game's work. In a [cluster](#cluster-quasar): one piece of the world that a node runs.

### Patch

A change that a plugin makes to a game method while the server runs. There are three kinds: [prefix](#prefix), [postfix](#postfix) and [transpiler](#transpiler).

### Patch site

One call inside one game method that Monitor times. `!monitor health` counts them.

### PatchCheck

A tool for developers. It checks Monitor's [patch sites](#patch-site) against a game version without running a server.

### PCU

Performance cost units: the game's own measure of how heavy blocks are. It is not a measured time.

### Peak

The slowest single call, in ms. A high peak with a low average means something is quick most of the time and slow now and then.

### Ping

The delay between the server and a player, in ms. A high ping makes the game feel slow for that player only.

### Plugin

An addition to the server program itself. Players don't download it. Monitor shows it as **Plugin:** and its name.

### Postfix

Code of a plugin that runs after a game method.

### Prefix

Code of a plugin that runs before a game method.

### Profile

A button on Quasar's **Entities** page. It times one grid for 10 seconds. See [The Entities page](Reading-the-pages#the-entities-page).

### Programmable block

A block in the game that runs a player's [script](#script).

### Quasar

The program that manages your servers from a web page. Monitor adds the **Monitor** page to it.

### Queue

Data that waits to be sent to a player. If it keeps growing, the player's connection can't keep up. The page calls it **Queued KB**.

### Range

How far back the charts go, from 5 minutes to 7 days.

### Rank

In `!monitor mine`: where your grid stands among all grids. 12/340 means that 11 of 340 grids cost more.

### Recovered above

The sim speed the server has to get back above before lag counts as over. It is 0.95 if you don't change it.

### Refused

How many sends the network refused for a player since the server started.

### Replication

Data about things that come into or leave a player's view. It is large when a player arrives at a place with many grids.

### RPC

A message over the network that asks the server, or a player's game, to do something.

### Rubberbanding

A player moves, and then jumps back. It often comes from the network and not from the server's speed. See [Lag from the network](Lag-network).

### Run

Monitor times every call on the server for some seconds. It gives the most exact answer. See [Runs](Reading-the-pages#runs).

### Sample

A [background total](#background-total) that Monitor keeps for other programs that use its [API](API). It keeps one every 2 minutes, or every minute while sim speed is low.

### Script

A program that a player writes for a [programmable block](#programmable-block). See [Lag from a slow script](Lag-slow-script).

### SeenShare

In the [API](API): the share of background totals in which a row appeared.

### Self

On the **Tree** tab: time in a part that the parts inside it don't explain.

### Session component

Code that runs for the whole world, not for one grid. Many mods use one.

### Sim speed

How fast the game runs, compared with normal. 1.00 is full speed. At 0.50, everything takes twice as long.

### Spike

One frame that takes very long, for example a whole second.

### State sync

Data about positions and movement. The server sends it again and again.

### Station

A grid that can't move. Every other grid counts as a ship or another moving grid.

### Steam ID

The long number that belongs to a player's Steam account. In Monitor you type `sid/` in front of it.

### Thread

A line of work that a computer does. A server has one [game thread](#game-thread) and several [worker threads](#worker-thread).

### Thread change

Something moved between the game thread and worker threads and stayed there. The charts call it **Thread jump**. See [Thread changes](Thread-tracking#thread-changes).

### Timing cost

In a [run](#run): how much Monitor's own timing added to each frame. The page calls it **Timing added**.

### Torch

Another program that runs a Space Engineers server with plugins. Monitor can be built for it, but that isn't supported. See [Torch](Install#torch).

### Transpiler

A change that rewrites the code inside a game method.

### Treemap

A chart made of boxes. The bigger the box, the bigger the cost. See [The full charts](Lag-full-charts#treemaps-how-big-is-it).

### Universe

One world that several servers run together. See [Universe view](Universe-view).

### Waiting for a core

Linux only: the part of [Not running](#not-running) when the game thread was ready to work, but every CPU core was busy.

### Webhook

An address that lets Monitor post messages to a Discord channel. See [Discord alerts](Discord-alerts).

### Who allocates

A measurement that shows which code uses up memory. It works only when you turn it on. See [Who allocates](Advanced#who-allocates).

### Work

Time on [worker threads](#worker-thread), in ms per frame, added up over all of them. It can be more than a whole frame, and it doesn't slow the frame by itself.

### Worker thread

A helper that works beside the [game thread](#game-thread), on another CPU core. The game gives it work that can be done at the same time.

### World Authority

A [node](#node) that keeps what the other nodes share. It runs no grids.

---

**Next:** [Reading the pages](Reading-the-pages) · **See also:** [Commands](Commands), [Lag explained](Lag-explained), [FAQ](FAQ)
