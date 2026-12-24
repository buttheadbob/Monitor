# Find lag: start here

**In short:** this page takes you from "the server lags" to the name of the thing that causes it. Follow six steps, then open the guide that fits what you found.

[Lag](Lag-explained) means the server can't finish its work in time. The game wants to run 60 steps every second. One step is a [frame](Glossary#frame), and it has about 16.7 ms (thousandths of a second). When the work takes longer, sim speed falls under 1.00 and everything in the world moves slower. Your job is to find which part of the work is too big.

You don't have to know where to look. Follow the biggest number.

## On this page

- [The first path](#the-first-path)
- [Which guide to read](#which-guide-to-read)
- [An example, from start to end](#an-example-from-start-to-end)
- [The same path in chat](#the-same-path-in-chat)
- [Background numbers and runs](#background-numbers-and-runs)
- [Rules that save time](#rules-that-save-time)

## The first path

You need Quasar with Monitor installed, and an account that may view Monitor. Starting a run in step 4 also needs permission to control servers. See [Permissions](Permissions).

1. **Open Monitor.** In Quasar's menu, click **Monitor**. Pick your server under **Server**. You see the **Overview** tab.
2. **Read the sim speed.** Look at **Sim speed, last 30 s**.
   - Under 0.90 for more than a few seconds: the server is lagging. Go on with step 3.
   - From 0.90 to 0.98: the server is a little slow. Go on with step 3 if players notice it.
   - About 1.00, but players say they jump back or that blocks react late: read [Lag from the network](Lag-network).
   - About 1.00, and the lag is over: read [Lag that comes and goes](Lag-comes-and-goes).
3. **Find the band that grew.** Look at the chart **What's using the frame, against sim speed**. Each colour is one part of the work. The red dashed line is the time a frame may take. Find the colour that got bigger when the sim speed line fell, and remember its name. The names are under the chart. Is the sim speed line low all the way? Then the lag began earlier: pick **1 hour** or more under **Range** at the top.

![The Overview tab during lag. The sim speed dial shows 0.75, a notice says Monitor noticed lag, and in the chart the dark blue-green Plugins band jumps over the red dashed line while the sim speed line falls.](images/overview-lag.png)

*Lag on a test server. The dark blue-green band, **Plugins**, grew at 13:30 and pushed the frame over the red line. Sim speed fell at the same moment.*

4. **Start a run.** Open the **Runs** tab. Leave everything as it is and click **Start run**. The button changes to **Measuring…**. A run times every call on the server for 10 seconds.

![The Runs tab with the fields Seconds, Also time physics clusters, Player, Faction and Block type, the Start run button, and a table of saved runs.](images/runs-start.png)

*The Runs tab on a test server. **Seconds** is 10, and the other fields are empty, so the run measures everything.*

5. **Find the biggest number.** The result opens by itself. It has many lists: **Grids**, **Block types**, **Scripts**, **Mods and plugins** and more. In each list, look at the top row under **Main ms/f**. That is the time the row takes in every frame. The largest one is your first suspect. Skip the row **Game** in **Mods and plugins**: it is the game's own code, and it is always there.
6. **Open the guide for it.** Use the table below.

> **Tip:** Is the server lagging right now? Do step 4 first. A run during the lag tells you more than a run after it.

## Which guide to read

| What you see | Read |
|---|---|
| **Scripts** has a large row, or there is a stutter every few seconds | [Lag from a slow script](Lag-slow-script) |
| One grid, or one player's grids, are at the top. The **Entities** band is big | [Lag from a grid or a player](Lag-slow-grid) |
| A mod or a plugin is at the top. The **Plugins** band is big | [Lag from a mod or a plugin](Lag-mod-or-plugin) |
| The **Physics** band is the biggest | [Lag from physics](Lag-physics) |
| Sim speed is 1.00, but players jump back or react late | [Lag from the network](Lag-network) |
| The game stops for a moment, then goes on. No list explains it | [Lag from memory and garbage collection](Lag-memory-and-gc) |
| It lags only sometimes, or it's over now | [Lag that comes and goes](Lag-comes-and-goes) |
| One long stop when a player joins | [Join hitch](Join-hitch) |
| You know what is slow and want to know why | [Look inside a method](Lag-look-inside) |
| You want to see everything at once, over time | [The full charts](Lag-full-charts) |
| You are a player and want to check your own grids | [Check your own grids](Lag-your-own-grids) |

The **Session components** band needs one more look. A session component is code that runs once in every frame for the whole world. Programmable blocks run inside one, and many mods have their own. So look at the **Scripts** list first, and then at **Mods and plugins**.

## An example, from start to end

These pictures are from a test server where a plugin was made slow on purpose.

1. The **Overview** tab showed sim speed 0.75. The band that grew was **Plugins**. That is the picture in step 3 above.
2. Monitor had noticed the lag by itself and measured it. This is the **Mods and plugins** list from that measurement:

![A list called Mods and plugins. The top row is Plugin: Example plugin with 12.02 main ms per frame. Game has 7.43 and Mod: unnamed has 4.44.](images/incident-lists.png)

*One list from the measurement. **Plugin: Example plugin** takes 12.02 ms of every frame. A frame may take 16.7 ms.*

3. The **Mods** tab showed when it started: the plugin's line goes from about 2 ms to about 12 ms at the time of the lag. You can see that picture in [Lag from a mod or a plugin](Lag-mod-or-plugin#did-it-get-slower).
4. So the cause has a name, a size and a time. That is what you need to act on it, or to ask its author.

## The same path in chat

An admin can do all of this in the game's chat, or on Quasar's **Chat** page.

| Step | Type | What you get |
|---|---|---|
| 2 and 3 | `!monitor status` | Sim speed, frame times, and where the frame went, part by part |
| 4 and 5 | `!monitor diagnose` | A 10-second run, then the top of every list |
| 6 | `!monitor scripts`, `!monitor grids`, `!monitor mods`, `!monitor physics` | A 10-second run, then one list with more rows |

![Quasar's Chat page with the end of the reply to monitor diagnose: the lists Top mods and plugins and Top clusters.](images/chat-diagnose.png)

*The end of a `!monitor diagnose` reply on Quasar's Chat page, from a test server. This page shows the marks `**` and `>` as they are.*

The columns have short names in chat:

| In chat | On the page | Meaning |
|---|---|---|
| `Main` | **Main ms/f** | Time on the [game thread](Glossary) in every frame. This is what slows the server. |
| `Frame` | (not shown) | Main as a share of the average frame |
| `Work` | **Work ms/f** | Time on helper threads. It doesn't slow the frame by itself. |
| `Peak` | **Peak ms** | The slowest single call |
| `On` | **Thread** | Which threads the time was on. See [Thread tracking](Thread-tracking). |

All commands are on the [Commands](Commands) page.

## Background numbers and runs

Monitor has two kinds of numbers. Know which one you are reading.

| | Background numbers | A run |
|---|---|---|
| Where | **Costs**, **Mods**, **Compare**, **Full charts**, `!monitor top` | **Runs**, **Incidents**, `!monitor diagnose` and the list commands |
| How | Monitor times part of the calls, all the time, and adds them up every 30 seconds | Monitor times every call, for a few seconds |
| Good for | Looking back, and seeing what changed | Being sure what the cause is |
| Cost | Almost nothing | A little, while it runs. **Timing added** says how much. |

Use background numbers to look around. Use a run to be sure.

## Rules that save time

- **Read Main first.** Only game thread time slows a frame directly. A row with a large **Work** and a small **Main** is seldom the cause.
- **A row with Main 1.20 takes 1.20 ms of every frame.** That is 7% of the 16.7 ms.
- **Look at Peak too.** A small Main with a big Peak is something that runs now and then, and is slow when it does. Players feel that as a stutter.
- **Don't add lists together.** The same time can be in more than one list. A grid's time is also in the block type, player and faction lists.
- **Change one thing, then measure again.** On the **Runs** tab, open the new run and click **Compare** next to the old one.

---

**Next:** the guide from [the table](#which-guide-to-read) · **See also:** [What lag is](Lag-explained), [Reading the pages](Reading-the-pages), [Lag alerts and incidents](Lag-alerts-and-incidents)
