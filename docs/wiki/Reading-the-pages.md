# Reading the pages

**In short:** This page explains every tab of the **Monitor** page in Quasar: what it is for, how to read each part, and what to click. If you want to try things out first, take the [tour](Example-quasar-tour).

## On this page

- [Before you start](#before-you-start)
- [The controls at the top](#the-controls-at-the-top)
- [Notices](#notices)
- [Charts](#charts)
- [Overview](#overview): is the server healthy?
- [Tree](#tree): which part of the game uses the time?
- [Costs](#costs): which grid, player or script uses the time?
- [Mods](#mods): which mod or plugin uses the time?
- [Network](#network): what is sent, and to whom?
- [World](#world): who and what is in the world?
- [Incidents](#incidents): what happened when it lagged?
- [Compare](#compare): what changed between two times?
- [Patches](#patches): which plugins change the game?
- [Inside](#inside): what does one method spend its time on?
- [Runs](#runs): measure exactly, and keep the result
- [The Entities page](#the-entities-page): the cost beside each grid

## Before you start

You need the **CanView** permission to open the page. Some buttons need one more permission. This page says so where it matters, and [Permissions](Permissions) has the full list.

Five words appear on almost every tab:

- A **frame** is one step of the game. The server tries to run 60 of them each second.
- **ms** is a millisecond, one thousandth of a second. A frame may take 16.67 ms. This is the [frame budget](Glossary#frame-budget).
- **ms/f** is milliseconds per frame: the time something takes in each frame, on average.
- **Sim speed** is how fast the game runs. 1.00 is full speed, and 0.50 is half speed.
- The **game thread**, also called **Main**, is the one line of work that has to finish before the next frame can start. [Worker threads](Glossary#worker-thread) help beside it.

Some pictures here come from a test server, and some show made-up data. The line under each picture says which.

## The controls at the top

**What it is for:** pick the server, and pick how far back you look.

![The top of the Monitor page: a server list, a range list, a Live switch, a link to Full charts, and a row of tabs below](images/page-header.png)

*The controls and the row of tabs, on a test server.*

| Control | What it does |
|---|---|
| **Server** | Picks the server. **All servers** shows them all on one page: see [All servers view](All-servers-view). A world that several servers run together is under **Universes**: see [Universe view](Universe-view). Servers that aren't connected are under **Offline**. When you pick another server, the page says "Loading..." and the tabs come back when it is ready. |
| **Range** | How far back the charts go: 5 minutes, 1 hour, 6 hours, 24 hours, 3 days or 7 days. You only see the ranges that fit in the history you keep. |
| **Live** | A switch. While it is on, the page moves with new data. Turn it off to hold the charts still while you study them. |
| **Full charts** | Opens every chart of this server in a window of its own. See [The full charts](Lag-full-charts). |
| **All servers** | Opens the charts of all servers in a window of its own. You see it when more than one server is connected. |

**Range** and **Live** show only on the tabs that use them: Overview, Tree, Costs, Mods, Network and World.

> **Tip:** The server, the tab and the range are in the page's address. Bookmark the page, or send the address to another admin, and it opens the same view.

Times on the page are in your browser's time zone. If the browser doesn't say its time zone, the times are in UTC, and a notice tells you so. The charts can then show another time than the tables. Discord alerts give their times in UTC.

## Notices

A notice is a line of text in a box. It tells you about something that needs your eye. On Overview and Network it is under the tiles. On the other tabs it is under the row of tabs.

| The notice says | What it means |
|---|---|
| "Monitor noticed lag at 13:30:31, and it hasn't recovered yet." | The server lags now. Click **Open incident** to see the evidence. |
| "Offline since …, showing history." | The server isn't connected. You can still read its history. Runs, audits and **Inside** need it back online. **Patches** and **Inside** ask again by themselves when it is back, and every 30 seconds while it doesn't answer. |
| "The server didn't answer, so the run may or may not have started." | The answer didn't come in time. Wait as long as the run takes, then look at the list on **Runs** before you start another. On **Patches** and **Inside** you can get the same message. There, wait, and then try again. |
| "The server couldn't do that." | The reason is behind it. If it says that a plugin isn't loaded, see [Troubleshooting](Troubleshooting#the-page-says-this-server-isnt-answering-monitor-needs-its-worker-running-on-the-server). |
| "This server isn't answering." | Quasar sees the server, but Monitor on it doesn't answer. Check that Monitor is installed there: see [Install](Install#check-that-it-works). |
| "Its count of grids and players has stopped." | Monitor on that server can't count the world. The server's log says why. |
| "Monitor couldn't get an answer from Quasar." | The page tries again by itself. |
| "These figures are from the last answer…" | The newest answer didn't come. What you see is a little old. The page tries again by itself. |
| "No servers are connected." | Start a server, or check its connection in Quasar. |

## Charts

All charts work the same way.

- **Read a moment.** Point at a chart. The line of names under it shows the values at that moment.
- **Zoom in.** Drag across a chart. The note says "Zoomed. Double-click a chart to go back." You can also click **Reset zoom**.
- **Hide a line.** Click its name under the chart. Click the name again to bring it back.
- **See the numbers.** Click **Numbers** under a chart. A small table opens with **Min**, **Average**, **Max** and **Latest** for each line.

### The dashed lines

A dashed vertical line marks an event. Point near it to read what happened. The names of the kinds are under the chart.

| Name under the chart | What happened |
|---|---|
| **Lag** | Monitor noticed lag. |
| **Save** | The world was saved. The text says how long it took, or that the save failed. Saves aren't drawn on ranges over 6 hours. |
| **Restart** | The server started. |
| **Plugin or mod change** | A plugin or mod was added, removed or updated. |
| **Run or detail change** | A [run](Glossary#run) was made, or the background [detail](Glossary#detail) was changed. A run makes frames a little slower, so this explains a small bump. These lines aren't drawn on ranges over 6 hours. |
| **Join hitch** | One long frame just after a player's character appeared. See [Join hitch](Join-hitch). |
| **Thread jump** | Something moved between the game thread and worker threads. See [Thread tracking](Thread-tracking#thread-changes). |

<details>
<summary>What the chart notes mean</summary>

| Note | What it means |
|---|---|
| "Loading…" | The first data is on its way. |
| "No data for this range yet." | Monitor has nothing for that time. |
| "Nothing here reached 0.1 ms/f, so there is nothing to draw." | Everything was measured, and all of it is too small to matter. |
| "Quasar took too long to answer. Trying again." | The charts fade until new data arrives. They try again by themselves. |
| "Everything here is too small to draw." | On a ring: there is data, but no part is big enough to see. |
| "Can't reach Quasar. Trying again." | The same, when Quasar doesn't answer at all. |
| "Busy with other long ranges. Trying again." | Quasar is reading long ranges for others. Wait, or pick a shorter range. |
| "Signed out. Reload to sign in." | Your Quasar login ended. Reload the page. |
| "Monitor couldn't draw these charts. Reload the page if this stays." | Reload the page. |
| "Monitor couldn't start its charts in this browser. Reload the page to try again." | Reload the page, or try another browser. |

While the browser tab is hidden, the charts don't load. They catch up when you come back.

</details>

<details>
<summary>Copy as text, and GPS</summary>

Some places have a **Copy as text** or a **GPS** button. The button says "Copied." when it worked. Some browsers block copying, for example when the page is on plain http. Then the text shows in a box, and you select and copy it yourself.

</details>

## Overview

**What it is for:** see in a few seconds if the server is healthy.

![The Overview tab: a green sim speed gauge at 1.00, number tiles, a lag notice, charts of the frame, and a table of events](images/overview.png)

*The Overview tab on a test server, with a range of 1 hour. A plugin began to use much more time at about 13:30, and sim speed fell.*

### The gauge and the tiles

The gauge **Sim speed, last 30 s** is green from 0.90, amber from 0.60, and red below that.

| Tile | What it tells you |
|---|---|
| **Available** | Room left in a frame, on average. Near 0 means the server has nothing to spare. |
| **Available, worst 1%** | Room left in the slowest frames. This one falls first when trouble starts. |
| **Frame p99** | 99% of frames were faster than this. Over 16.67 ms means some frames are too slow. |
| **Players online** | Players on the server. |
| **Server ping** | The delay between the server and its players, on average. |
| **Sending** | Data sent to players, in KB each second. |
| **Grids**, **Blocks**, **PCU** | How big the world is. [PCU](Glossary#pcu) is the game's own measure of how heavy blocks are. |
| **Memory** | Memory the server uses. |
| **GC mode** | How the server cleans up its memory. See [GC mode](Glossary#gc-mode). |

A dash means Monitor doesn't know the value. With no fresh data, the gauge says "No data since" and a time. A [cluster](Glossary#cluster-quasar) node that has nothing to run says "Idle since" and a time.

### The charts

- **What's using the frame, against sim speed** is the most useful chart. Each part of the game is a coloured band. The dashed line is the frame budget. The sim speed line uses the scale on the right. When a band grows and sim speed falls, that band is your problem.
- **Sim speed** shows how fast the game ran.
- **Available frame time** shows the free time in the average frame and in the worst 1% of frames.
- **Main thread now** is a ring that shows what the game thread does at the moment, and how much of the frame is free.
- **Game thread not running** shows only when the setting [Not running](Advanced#not-running) is on.

![The Overview tab during lag: an amber gauge at 0.75, a tile with 0.0 ms available, and a band that jumps over the dashed budget line](images/overview-lag.png)

*The same test server while it lags, with a range of 5 minutes. The **Plugins** band jumps over the budget line, and sim speed falls at the same moment.*

### The notices and tables

- **Unusual for this hour** lists parts that cost more than they normally do at this hour of the day. Monitor needs at least two days of history to know what is normal. See [Baselines](Lag-alerts-and-incidents#baselines).
- **New or jumped** lists up to 5 things that cost at least 1 ms/f and are new, or cost more than twice their usual. It is often the first sign of what changed.
- **Thread changes** lists things that moved between the game thread and worker threads.
- **Events** lists the latest saves, restarts, lag, runs and mod changes.

**What to do next:** remember the name of the band that grew, and open [Tree](#tree) or [Costs](#costs).

## Tree

**What it is for:** find which part of the game uses the frame.

![The Tree tab: a table of indented parts with their time, their share of the frame, and the thread](images/tree.png)

*The Tree tab on a test server, with every part open.*

A part that is indented is inside the part above it. Click the arrow beside a part to close or open it.

| Column | What it means |
|---|---|
| **Part** | The part of the game. |
| **Total ms/f** | Its time, with everything inside it. |
| **Self ms/f** | The time that the parts inside it don't explain. |
| **Share of frame** | Its total as a part of the whole frame. |
| **Thread** | All of the tree is game thread time. "Main, waits on workers" and "Main, waits on physics threads" mark places where the game thread waits for others. |

How to read it:

1. Skip **Frame** and **Update**, because they hold everything else. Find the biggest **Total** below **Update**.
2. Look at the parts inside it, and find the biggest there.
3. Go on until **Self** is large. That is where the time goes.

<details>
<summary>What the main parts are</summary>

| Part | What it is |
|---|---|
| **Network** | Reading and sending network data. |
| **Plugins** | The update of each server plugin. |
| **Session** | The world: everything below it belongs to the world's update. |
| **Task wait** | The game thread waits for worker threads. |
| **Components** | [Session components](Glossary#session-component): code that runs for the whole world, from the game and from mods. |
| **Physics** | Movement and collisions. See [Lag from physics](Lag-physics). |
| **Entities before**, **Entities after** | Grids, blocks and characters, updated before and after physics. |
| **Replication send** | Working out what each player needs to receive. |
| **Monitor** | What Monitor itself costs. Inside **Network** there is another **Monitor**: that one is the game's own network monitor. |

The other names come from the game's code. You rarely need them. When one of them is big, this is the method of the game that takes the time:

| Part | The method |
|---|---|
| **Invoke queue** | `MySandboxGame.ProcessInvoke`: work that other code left for the game thread to do |
| **Client states** | `UpdateClientStateGroups` of the game's replication, which keeps players up to date |
| **Replication before** | `UpdateBefore` of the replication |
| **Parallel callbacks** | `Parallel.RunCallbacks`: what runs on the game thread when a worker thread is done |
| **GPS** | `MyGpsCollection.Update` |
| **Multiplayer tick** | `Tick` of the game's multiplayer code. **Replication send** is inside it |
| **Block limits** | `MyPlayerCollection.SendDirtyBlockLimits` |
| **Every 10**, **Every 100** | Updates that a block or grid asks for once in 10 or 100 frames |
| **Entities simulate**, **Entities once** | `DispatchSimulate`, and `DispatchOnceBeforeFrame` |
| **Cleanup** | `MyEntities.DeleteRememberedEntities`: taking removed objects out of the world |

A part under 0.005 ms isn't shown. **n/a** means it wasn't measured. The **?** button next to it opens the page that explains why.

</details>

**What to do next:** if the time is in **Entities**, open [Costs](#costs). If it is in **Plugins** or **Components**, open [Mods](#mods).

## Costs

**What it is for:** put names to the time. Which grid, which player, which script?

![The Costs tab: stacked bands of block types at the top, a list box set to Scripts, a ring, a line chart and a table](images/costs.png)

*The Costs tab on a test server, with **List** set to **Scripts**.*

1. Click **List**, and pick what you want to see.
2. Look at the ring. It shows who has the biggest share now. **Top 6 by time** under it means that smaller rows aren't in the ring. They are in the table.
3. Look at the line chart. It shows the 6 costliest over the range, so you see when something grew.
4. Read the table for the numbers. Click a heading to sort by it.

| List | One row for each |
|---|---|
| **Grids** | Ship, station or other grid |
| **Block types** | Kind of block, such as all assemblers |
| **Block definitions** | Exact block, such as one size of one thruster |
| **Players** | Owner of blocks |
| **Factions** | Faction |
| **Entity types** | Kind of object in the world |
| **Session components** | Piece of code that runs for the whole world |
| **Game logic** | Piece of mod code attached to a block or object |
| **Callbacks** | Small piece of code that a grid or the game calls back, or puts off for later |
| **RPCs** | Kind of message from players |
| **Scripts** | Programmable block |
| **Mods and plugins** | Mod or plugin |

| Column | What it means |
|---|---|
| **Main ms/f** | Time on the game thread. This is the time that slows a frame, so look here first. |
| **Work ms/f** | Time on worker threads, added up. |
| **Peak ms** | The slowest single call. |
| **Calls/f** | How often it ran per frame. |
| **Alloc KB/f** | Memory it used up per frame. This column shows only when [Who allocates](Advanced#who-allocates) is on. |
| **Thread** | **Main**, **Worker** or **Mixed**. See [Thread tracking](Thread-tracking). |

![The Costs tab with List set to Mods and plugins, where a plugin stands out in the ring and the line chart rises at 13:30](images/costs-mods.png)

*The same tab with **Mods and plugins** picked, on the test server. The line chart shows when the plugin became expensive.*

### Where the time goes, by block type

The chart at the top stays the same whatever you pick in **List**. Each block type is a band, and the top of the stack is the time of all blocks together. **All other types** holds the types that are too small for the list, so nothing is missing. Click a name to hide its band.

If the page says "No totals yet", wait 30 seconds. If the list stays empty, look on the **Patches** tab: another plugin may have changed the game code it comes from.

> **Careful:** These numbers come from [background totals](Glossary#background-total). They are cheap estimates, made every 30 seconds, and they keep the top 20 rows. A row that isn't there can still cost a little. To be sure about a cause, start a [run](#runs).

## Mods

**What it is for:** see which mod or plugin uses the time, and which part of it.

![The Mods tab: a line chart where one plugin rises at 13:30, a table of mods and plugins, and the parts of the opened plugin below](images/mods.png)

*The Mods tab on a test server, with a plugin opened. Its line rises from about 2 ms to about 12 ms at 13:30.*

1. Look at **Mods and plugins, costliest 6**. A line that jumps shows when something changed.
2. In the table, click the arrow beside a mod or plugin. The page moves down to its parts.
3. Read **Where … spends its time**. The part with the most time is the place to look.
4. Click **Look inside** on a part to open it on the [Inside](#inside) tab. This needs the **CanControlServers** permission, and the server has to be online.

Names start with **Mod:** or **Plugin:**. The game itself isn't in this list. It is in the lists of a run, as **Game**. See [Track a mod or a plugin](Example-mods-and-plugins).

## Network

**What it is for:** find out why players see lag while sim speed is fine.

![The Network tab: tiles for data sent and received, charts by kind, and a table of players with ping and queue](images/network.png)

*The Network tab with made-up data. One player has 87.9 KB waiting, which is far more than the others.*

- The tiles **Sending**, **Receiving** and **RPCs from clients** show the traffic now. An [RPC](Glossary#rpc) is one message that asks the server to do something.
- **Sent and received** shows the traffic over time.
- **What's being sent** splits it by kind. **State sync** is positions and movement. **Events** are single messages. **Replication** is things that come into a player's view. **Other** is the rest.
- **RPCs from clients** shows how many messages players send, and **RPCs received, costliest 6** shows which of them take the most time.

### Players now

The numbers are averages since the last count, about 30 seconds.

| Column | What it means |
|---|---|
| **Down KB/s** | What the server sends to this player. |
| **Up KB/s** | What this player sends to the server. |
| **RPCs/s** | Messages from this player each second. |
| **Queued KB** | Data that waits to be sent. If it keeps growing, the player's connection can't keep up. |
| **Refused** | How many sends the network refused for this player since the last count, about 30 seconds ago. |
| **Ping ms** | The delay between the server and this player. |

Players who connect through [EOS](Glossary#eos) always show 0 for **Queued KB**, because EOS doesn't report it.

Two more tables follow. **RPCs sent** lists the biggest messages the server sends, with **KB/s** and **Events/f**. **RPCs from clients** lists what players send, with its cost. **Look inside** opens the code behind a message.

**What to do next:** see [Lag from the network](Lag-network).

## World

**What it is for:** see who was online, how big the world is, and what is growing.

![The World tab: a timeline of players, charts of blocks, grids and ping, and a ring of blocks by faction](images/world.png)

*The World tab with made-up data.*

- **Who was online** has one row for each player. A bar shows when they were on. **Numbers** under it shows **First seen** and **Last seen**.
- **Players online**, **Total blocks**, **PCU** and **Server ping** show how these moved over the range. Ping has a line for the worst and one for the average.
- **Grids: stations and ships** has a band for **Stations**, which can't move, and a band for **Ships and other moving grids**. The thin line **Concealed** counts grids that a [concealment](Glossary#concealed-grid) plugin has stopped. They are in the bands too.
- **Blocks by faction** and **Online members by faction** show the shares of each faction.
- **Blocks by type** shows the 10 biggest types as lines. The table below lists every type, with **Blocks now** and **Change** over the range. **Armor and other simple blocks** is only in the table, because it is so big that it would flatten the chart.
- **Players online** and **Factions** are tables with who is on, and how much each faction has.

### Costing time while offline

This table lists owners who aren't online, but whose grids still cost time. It is a good place to start when you clean up a world. It only looks at the top 20 owners of the latest background total. If nobody there is offline, this table isn't shown.

### Capacity

Capacity answers: how many players can this server hold?

1. Click **Work it out**. Monitor reads all the history it kept, so it can take a moment.
2. Read the table. The columns are explained below.
3. Read the sentence below. It says at about how many players the server reaches its frame budget.

| Column | What it means |
|---|---|
| **Players** | How many players were online, in steps. |
| **Frame ms** | The average frame time with that many players. |
| **Worst 1% ms** | The slowest it got with that many players: 1% of the frames took longer than this. |
| **Census passes** | How many counts of the world this row is made from. More is safer. |

It can also say:

- "There isn't enough history yet." Wait some days and try again.
- "The history doesn't fit a line well enough to say where the limit is." The number of players isn't what decides your frame time.
- The line "leaves no room in the frame budget for even one player". The world itself is too heavy. Look at what costs time first.

> **Tip:** This is an estimate from the past. It gets better with more days of history, and with days that had many players.

## Incidents

**What it is for:** see what happened when the server lagged, even if nobody was watching.

![The Incidents tab: closed setting panels at the top, and a table of four incidents with their times and a View button](images/incidents.png)

*The Incidents tab on a test server, with four incidents. The 1 ms limit in two of them was set only for this test. That limit is off if you don't turn it on.*

An [incident](Glossary#incident) is a record of one stretch of lag. Monitor opens it by itself and keeps the evidence.

At the top are the settings, in panels that open with a click: **What counts as lag**, **What players can run**, **History and logs**, **Advanced** and **Discord alerts**. See [Settings](Settings). You need **CanEditConfigs** to read or change them, and **CanManageDiscord** for the Discord panel.

The table shows **When** it began, **What** set it off, how long it **Lasted**, the **Lowest sim** speed and the **Worst frame**. Click **View** to open one.

![An open incident: a sentence with the outcome, a chart of the frame around it, and tables of the worst frames](images/incident-open.png)

*An open incident on the test server. Sim speed fell to 0.50 and recovered after 2 minutes.*

Read an open incident from the top:

1. The heading says what set it off, and when. The line below says if it recovered, and how bad it got.
2. **What was using the frame** shows from 5 minutes before the lag began to 5 minutes after it ended. Look for the band that grew.
3. Each **Check** panel holds the evidence of one moment. The worst one is open.
4. **Worst frames just before** shows the slowest frames, and what took most of each.
5. **Slowest single calls** shows the single calls that took longest. If there was a run, this is the last list inside it.
6. The run below it lists grids, scripts, mods and more, with exact numbers.

![The list Mods and plugins inside an incident, with Example plugin at the top at 12.02 ms per frame](images/incident-lists.png)

*The same incident, further down. The list names the cause: a plugin with 12.02 ms/f.*

**Copy as text** copies the incident for a ticket or a forum post.

This tab has no **Range** and no **Live** switch. It always keeps up. See [Lag alerts and incidents](Lag-alerts-and-incidents).

## Compare

**What it is for:** see what changed between two times, for example before and after an update.

![The Compare tab: boxes for two stretches of time, tiles that say better or worse, and lists with a change column](images/compare.png)

*The Compare tab on a test server. Sim speed went from 1.00 to 0.94, and the tile says it is worse.*

1. In **Around**, pick an event, such as a restart. Monitor fills in the time before and after it, and compares at once.
2. To look at more or less time, change **Minutes each side**.
3. To set the times yourself, fill in the **Before** and **After** boxes, and click **Compare**.
4. To check the last 30 minutes against the same 30 minutes yesterday, click **Same time yesterday**. **Minutes each side** changes the length.

The tiles say how much each figure changed, and if that is better or worse. Below them, each list has **Before ms/f**, **After ms/f** and **Change**. Look for the biggest change. A dash means the row wasn't in the top 20 at that time. It doesn't mean it cost nothing.

These are background numbers. To be sure about a cause, start a [run](#runs).

## Patches

**What it is for:** see which plugins change the game's own code, and what that costs.

A plugin can add its own code to a method of the game. This is called a [patch](Glossary#patch). A **prefix** runs before the method, a **postfix** runs after it, and a **transpiler** rewrites the method itself.

![The Patches tab: an audit result, a table by plugin, and a list of patched methods with check boxes](images/patches.png)

*The Patches tab on a test server, after an audit of two methods.*

- **By plugin** counts the methods and patches of each plugin.
- **Patched methods** lists each method. Type in **Find** to make the list shorter.
- **Calls Monitor can't time** lists calls that are gone because another plugin rewrote the method. What runs there reads low or empty in Monitor. The server itself isn't affected. **Method rewritten by** names the plugin.
- **Refresh** reads the list again.

### Measure what the patches cost

An **audit** splits a method's time into the plugins' code and the game's own code. It needs the **CanControlServers** permission.

1. In the **Audit** column, tick the methods you want, up to 8.
2. Set **Audit for this many seconds**, from 1 to 120.
3. Click the button. It says how many you chose, such as **Audit 2 chosen**.
4. Wait. The page shows the seconds left. Then read **Last audit** at the top.

![The list of patched methods with two boxes ticked, and a button that says Audit 2 chosen](images/patches-audit.png)

*Two methods are ticked, and the button says **Audit 2 chosen**. From a test server.*

**Prefixes** and **Postfixes** are plugin code, and **Original** is the method itself with any transpiler changes in it. A method with such changes has **(transpiled)** after its name. When several plugins patch one method, their time is shown together.

## Inside

**What it is for:** find which call inside a method takes the time.

You need the **CanControlServers** permission. The chat command [`!monitor drill`](Commands#monitor-drill-name) does the same.

1. Type part of the name of a method, a plugin or a mod in **Find**, and click **Search**, or press Enter.

   ![The Inside tab with a search box and one method found](images/inside-found.png)

   *A search on a test server found one method.*

2. Click **Look inside** beside the method. Monitor times it, 10 seconds if you don't change the box **Time for this many seconds**. The page shows the seconds left.

   ![The Inside tab while it times a method, with 7 seconds left](images/inside-timing.png)

   *Timing on the test server, with 7 seconds left.*

3. Read the result. Each row is a call that the method makes. The biggest **Main** is where the time goes.

   ![The result: tiles for the method, and a table with one call that uses all of its time](images/inside-result.png)

   *On the test server, one call uses all of the time.*

4. Click **Look inside** on that row to go one step deeper. The buttons above the result take you back.

   ![One step deeper: the calls inside the call, with a notice that the figures read high](images/inside-callee.png)

   *One step deeper on the test server. A notice says that timing made these figures read high.*

**Its own work** is time in the method itself, not in anything it called. When it is large, you have found the place. The tiles and the other columns are explained in [Find which method call is slow](Example-method-calls).

| Notice | What it means |
|---|---|
| "It never ran in that time, or the compiler built it into whatever calls it." | Look inside the method that calls it. |
| "It stopped early, because timing this was costing the server too much." | Monitor protects the server. What you see covers a shorter time. |
| "Another method is being timed…" | Your new search waits in the box. Click **Search** when the timing is done. |
| "Timing added enough here that these figures read high." | Use the figures to compare rows, not as exact times. |

> **Careful:** Monitor rebuilds the method while the server runs. That takes a moment on the game thread. It is taken out again by itself.

See [Find which method call is slow](Example-method-calls).

## Runs

**What it is for:** measure everything exactly for a few seconds, and keep the result.

A **run** times every call on the server. It is the best way to find a cause. The server gets a little slower while it lasts, and the result says by how much.

### Start a run

You need the **CanControlServers** permission.

![The form on the Runs tab: seconds, a switch for physics clusters, boxes for player, faction and block type, and Start run](images/runs-start.png)

*The form on a test server.*

1. Leave **Seconds** at 10, or type a number from 1 to 600.
2. Leave the other boxes empty to measure everything.
3. Click **Start run**. The page says when it ends.
4. Wait. A run you started opens by itself.

![The Runs tab while a run is going, with a line that says when it ends](images/runs-going.png)

*A run is going on the test server. It ends at 13:41:24.*

<details>
<summary>The other boxes</summary>

| Box | What it does |
|---|---|
| **Also time physics clusters** | A switch, on by default. Times each group of close objects by itself. See [Lag from physics](Lag-physics). |
| **Player** | Measures only blocks this player owns. Type a name, an identity ID, or `sid/` and a Steam ID. |
| **Faction** | Measures only blocks of this faction. Type a tag, a name or an ID. |
| **Block type** | Measures only blocks whose class name holds this text, such as `Drill`. |

</details>

### Read the result

![A finished run: a row of tiles, and lists in panels in two columns](images/runs-result.png)

*A finished run on the test server, with a sim speed of 0.79.*

First the tiles:

| Tile | What it means |
|---|---|
| **Measured** | How long the run was, and how many frames it saw. |
| **Sim speed** | The average during the run. |
| **Frame average**, **Frame worst** | The average and the slowest frame. |
| **Timing added** | How much the run itself added to each frame. |
| **Main waiting** | How long the game thread waited for worker threads. |
| **Parallel work** | Work on the worker threads, added up. It isn't frame time. |
| **Not running** | Shows only when [Not running](Advanced#not-running) is on. |
| **Coverage** | How much of the time fits in the lists. Near 100% is good. |

Then the lists. Each list is a panel. Click its heading to open or close it. Your browser remembers which are open. Start with the list that matches what you know: **Grids**, **Scripts**, or **Mods and plugins**. **GPS** on a grid copies a line that you paste into the game to get a marker.

**Copy as text** copies the whole run. Each row starts with `M` for the game thread, `W` for worker threads, or `M+W` for both.

### Saved runs

![The table of saved runs, with who started each one and buttons to view, compare and delete](images/runs.png)

*Saved runs on the test server.*

The table holds runs from this page, runs that admins start from chat, and runs that Monitor starts when it notices lag. For those, **Started by** says **Lag**. **Trusted network** is Quasar's name for someone it lets in without signing in. Tests that players make aren't kept.

- **View** opens a run.
- **Compare** puts a run beside the one that is open. The run you click is **Before**, and the open run is **After**. So open the slow run with **View** first, then click **Compare** on the quiet run. A plus then means it got slower.
- **Delete** asks first. It can't be undone, and it needs **CanControlServers**.

![Two runs compared: tiles with both values, and lists with a change column](images/runs-compare.png)

*Two runs of the test server side by side. The time physics clusters take isn't compared.*

Runs stay for as long as you keep history. See [Settings](Settings#history-and-logs).

## The Entities page

**What it is for:** see the cost of a grid where you already look at your grids.

This page isn't a tab of Monitor. It is Quasar's own **Entities** page, and Monitor adds two things to it.

![Quasar's Entities page with a column ms/f and a Profile button on each grid](images/entities.png)

*The Entities page of a test server.*

- **ms/f** is what the grid costs per frame, on the game thread and worker threads together. It comes from the latest background total. A dash means the grid wasn't in the top 20.
- **Profile** times one grid for 10 seconds. You see it when you have the **CanControlServers** permission.

![The Entities page after a click on Profile, with the text Measuring this grid for 10 seconds and a link to the Runs tab](images/entities-profile.png)

*After a click on **Profile**, on the test server. **Open the Runs tab** takes you to the full result.*

---

**Next:** [The full charts](Lag-full-charts) · **See also:** [A tour of the page](Example-quasar-tour), [Glossary](Glossary), [Find lag](Find-lag)
