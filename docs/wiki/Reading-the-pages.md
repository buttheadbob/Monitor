# Reading the pages

Quasar has a **Monitor** page in its menu. You need the **CanView** permission to open it.

All pictures on this page come from Monitor's preview host with made-up data.

Times on the page, in tables, tiles, headings and the charts alike, are in your browser's time zone, not the zone of the machine Quasar runs on. Discord alerts give times in UTC, and Discord shows each post's own time in your zone beside it. If the browser doesn't say its time zone within 3 seconds, times on the page are in UTC, and the page says so: "Times on this page are in UTC, because the browser didn't say its time zone in time. The charts use your own clock. Reload the page to try again."

## The controls at the top

| Control | What it does |
|---|---|
| Server | Picks the server. **All servers** at the top of the list shows every server on one page. See [All servers view](All-servers-view). Servers that are not connected are under **Offline**. |
| Range | How far back the charts go: 5 minutes, 1 hour, 6 hours, 24 hours, 3 days or 7 days. You only see ranges that fit in the history you keep. Only tabs that use it show it. |
| Live | When on, the charts and tables move with new data. Turn it off to hold them still while you study them. Only tabs that use it show it. The **Incidents** tab has no Live switch, and always keeps up. |
| Full charts | Opens every chart for this server, with heatmaps and treemaps, in a window of its own. |
| All servers | (With more than one server) opens every server together in a window of its own. It is hidden when **All servers** is picked in the list. |

**Keep history for** is now on the **Incidents** tab, under **History and logs**. See [Settings](Settings#history-and-logs).

Below the controls are the tabs. The tab, the server and the range are in the address, so a reload or a bookmark keeps them. The browser tab's title says the server and the tab, for example "Monitor: Main Overview".

### A server that goes offline

If the server you are looking at goes offline, the page stays on it. A notice says "Offline since 03:12, showing history", and the history tabs keep working. Runs, audits and **Inside** need the server, so they are off until it comes back.

### Notices

Notices, such as lag going on or a server that isn't answering, sit in one place: under the tiles on Overview and Network, and under the tabs elsewhere. A notice coming or going never moves the tiles. The lag notice has **Open incident**, which opens the incident on the Incidents tab.

### Charts

- Drag across a chart to zoom in. A note says "Zoomed. Double-click a chart to go back.", with a **Reset zoom** button.
- On the full board, dragging across a heatmap zooms too, and clicking a heatmap row shows only that row. Clicking a treemap box that holds parts, such as a mod, opens it. Escape goes back. From the keyboard, Up and Down choose a heatmap row and Enter shows only that row, and the arrow keys and Enter do the same for treemap boxes.
- All the charts on a tab share one note, so two notes never sit in the same corner.
- Before the first data arrives, the note says "Loading…". If Quasar can't be reached or is slow, the note says so, for example "Quasar took too long to answer. Trying again.", and the charts fade until new data arrives. With Live off, charts that failed to load try again every 10 seconds. While the browser tab is hidden, charts don't load, and they load what they missed when the tab is shown again. If the charts can't be drawn, the note says "Monitor couldn't draw these charts. Reload the page if this stays." If they can't start at all in your browser, the page says "Monitor couldn't start its charts in this browser. Reload the page to try again."
- Under each chart, **Numbers** opens a small table with the least, average, most and latest value of each line. The table is filled in when you open it.
- A line with nothing to draw stays in the legend, so a line you hid stays hidden.
- Counts, such as players, blocks and PCU, always read as whole numbers.
- A chart with only one sample shows it as a point in the middle of a minute.
- On a narrow screen, names in tables stay on one line and end with "…". Point at a name to see all of it.
- **Copy as text** and **GPS** say "Copied." when it worked. If your browser blocks copying, as it does on plain http, the text shows in a box for you to select and copy.

## Overview

![Overview tab with a sim speed gauge and number tiles at the top, and charts below](images/overview.png)

*The Overview tab. At the top: a sim speed gauge and tiles with free frame time, frame p99, players, ping, data sent, grids, blocks, PCU, memory and GC mode. Below: what uses the frame against sim speed, sim speed, free frame time, what the game thread is doing now, and the latest events. A notice at the top says lag is going on.*

The Overview tab is the place to start. It shows:

- **A gauge and tiles**: sim speed over the last 30 seconds, free frame time (on average and in the worst 1% of frames), frame p99, players online, server ping, data sent, grids, blocks, PCU, memory and garbage collection mode. **GC mode** is the server's .NET garbage collection setting, such as "Server, SustainedLowLatency". It is worth a look when garbage collection pauses show up as lag. See [Glossary](Glossary). When no data came in for 30 seconds, the gauge says "No data since" and the time.
- **What's using the frame, against sim speed**: the parts of the frame as coloured areas, with sim speed as a line. When an area grows and sim speed falls, that part is the problem.
- **Sim speed** and **Available frame time** over the range.
- **Main thread now**: what the game thread spends each frame on, and how much is idle.
- **Unusual for this hour**: a notice that lists parts which cost more than usual for this hour of the day. See [Lag alerts and incidents](Lag-alerts-and-incidents#baselines).
- **New or jumped**: a notice that lists up to 5 rows from the latest totals that cost at least 1 ms/f and are new for this server, or cost more than twice their usual. It is often the first sign of what changed.
- **Thread changes**: things that moved between the game thread and worker threads. See [Thread tracking](Thread-tracking#thread-changes).
- **Events**: the latest markers, such as saves, restarts, lag trips, join hitches and mod changes.

### Chart markers

Dashed lines on the charts mark events:

| Marker | Meaning |
|---|---|
| Lag noticed | A lag trip. |
| World saved | A save ended. It shows how long the save took. Saves are not drawn on ranges over 6 hours. |
| World save failed | A save failed. |
| Server started | The server restarted. |
| Plugin or mod changed | A plugin or mod was added, removed or updated. |
| Run, Detail set to | A run started, or detail changed. Runs make frames a little slower, so the marker explains the bump. |
| Join hitch | A long frame after a player spawned. It has its own colour. |
| Thread change | Something moved between the game thread and worker threads. It has its own colour. |

## Tree

Where frame time went over the range, as a tree. Click a part to open it.

| Column | Meaning |
|---|---|
| Total ms/f | Time in this part, including the parts inside it. |
| Self ms/f | Time left after the parts inside it. A large Self means time that the parts below do not explain. |
| Share of frame | Total as a share of the frame. An Advanced row, such as **Game thread not running**, is a share of the frame on the points that measured it. **Waiting for a core** is never more than Not running. |
| Thread | All of the tree is game thread time. This column shows where the game thread waits for other threads: "Main, waits on workers" for Task wait and the two Parallel parts, and "Main, waits on physics threads" for the physics Step. |

## Costs

At the top, **Where the time goes, by block type** shows the time of every block type over the range. It is the same whatever you pick in **List**.

- Each block type is a band, and the bands sit on top of each other. The top of the stack is all the time blocks took.
- A background total keeps its top 20 types. **All other types** is the time of every type it left out, so nothing is missing.
- The time is main and worker time added up, in ms per frame.
- The biggest type over the range is at the top, and the legend reads down the stack in the same order. **All other types** is last.
- Each band has its own colour. Click a name in the legend to hide its band. The bands above it stay where they are.
- A band too small to show is left out. The bands above it then sit on the bands below it, so none of them drops to zero.

Below it, **List** picks any background list: grids, block types, blocks, players, factions, scripts, session components, game logic, callbacks, entity types, RPCs and mods.

- A donut chart shows the shares now: the top 8 by time, each in its own colour. It says "Top N by time" when it leaves rows out.
- A line chart shows the top 6 over the range.
- A table lists the rows, with Main, Work, Peak, Calls/f and the **Thread** column. For scripts, Calls/f is how many times each script ran per frame. Its caption says the time of the latest total, for example "Latest total, 03:12:30".

These are background numbers. They are good for trends. To find the cause of lag, use a run.

A list holds each background total's top 20. A dash means that row was not in the top of that stretch. It does not mean the row cost nothing. The time of the rows left out is kept too, but only the chart at the top shows it. It is never a row in a list, in chat, in Compare or in the API.

## Mods

Time by whose code it is: each mod, each plugin, and the game. Open a row with its arrow to see where that mod or plugin spends its time. The page scrolls to its parts below the list. With the CanControlServers permission, you can send a part to the **Inside** tab to look inside it.

## Network

- **Sent and received** in KB/s, and **What's being sent** by kind (state sync, events, replication, other).
- **RPCs from clients** and **RPCs sent**, with the costliest shown over time.
- **Players now**: Down KB/s, Up KB/s, RPCs/s, Queued KB, Refused and Ping ms for each player. **Refused** is how many sends the network layer refused for that player since the server started.

Sim speed can read 1.00 while players rubberband. That usually shows here: a queue that keeps growing means a player cannot take what the server sends. EOS (Epic Online Services, the network layer some players connect through) does not report queued data, so those players always show 0 there.

## World

- **Players online**, **Who was online**, **Online members by faction** and **Blocks by faction**.
- **Total blocks**, **PCU** and **Server ping**, with the worst and the mean ping. Full charts also has **Blocks and concealment**, with active and concealed blocks. Concealed grids are grids that a concealment plugin has stopped, so they cost almost nothing.
- **Grids: stations and ships**: two bands on top of each other. **Stations** are grids that can't move. **Ships and other moving grids** are all the rest. The top of the stack is every grid. A thin line shows **Concealed** grids, which are in the bands too.
- **Blocks by type**: how many blocks of each type there are, over the range. A type is the game's kind of block, so every assembler counts as "Assembler", whatever its size or mod.
  - It shows the 10 biggest types now as lines, and **Other types** for all the rest added together.
  - **Armor and other simple blocks** is in the table, not on the chart. The game doesn't count blocks with no logic, such as armor, by type, so this is every block that isn't in a type. It is usually many times bigger than any type, so on the chart it would flatten the other lines.
  - Below the chart, a table lists every type, with its count now and its change over the range shown. A type that is gone reads 0, with a minus change.
  - On a cluster, each node counts the grids it holds. Nothing is added up across nodes.
- **Costing time while offline**: owners who are not online, but whose grids still cost time.
- **Capacity**: how frame time moved with the number of players, over all the history kept. This reads many files, so it runs only when you ask.

## Incidents

![Incidents tab with one incident open, showing its evidence](images/incidents.png)

*An open incident. At the top, what set it off and a chart of what used the frame around it. Below, the run Monitor started when it noticed the lag, with its lists as panels.*

Every lag event with its evidence, and the lag settings. It has no Live switch, and always keeps up. See [Lag alerts and incidents](Lag-alerts-and-incidents) and [Settings](Settings).

## Compare

Two stretches of history side by side, for example before and after a restart or a mod change. Pick an event to fill in the time before and after it. Changing **Minutes each side** compares again. **Same time yesterday** compares the last minutes with the same minutes a day earlier. While a comparison runs, the boxes can't be changed.

The tiles say how much each figure changed, as a number and a percentage, and whether that is better or worse. Both come from the figures as the tiles show them, so a change too small to show at the tile's precision reads "No change". The lists include mods and plugins, and entity types. Long stretches read a lot of history, so the button says "Working…" while it reads.

These are background numbers. Use them for trends, and use a run to settle a cause.

## Patches

Which other plugins change the game's own methods, with the plugin names, and how many prefixes, postfixes and transpilers each method has. A prefix is a plugin's code that runs before the game's method, a postfix runs after it, and a transpiler rewrites the method's own code. See the [Glossary](Glossary).

With the CanControlServers permission you can start an **audit** of up to 8 methods. An audit measures what those changes cost by splitting each call into plugin prefixes, the original method and plugin postfixes. A method with several plugins shows their time together, because Monitor cannot tell one plugin's prefix from another's. While it runs, the page shows the seconds left.

The list shows up to 200 methods. Type in **Find** and press Enter to find others. The last result stays when you switch tabs.

**Calls Monitor can't time** lists calls that are gone from methods another plugin rewrote. What runs there reads low or empty on every chart and run. The server is not affected.

## Inside

Looks inside a method by timing what it calls. It works the same way as [`!monitor drill`](Commands#monitor-drill-name). You need the CanControlServers permission.

This rebuilds the method while the server runs, so it takes a moment on the game thread. It comes out by itself, and it stops early if the timing costs too much. While it times, the page shows the seconds left. Press Enter in **Find** to search. The last result stays when you switch tabs.

The table of every server that used to be the **Servers** tab is now in the [All servers view](All-servers-view#the-table).

## Runs

![Runs tab with a finished run shown as panels in two columns](images/runs-panels.png)

*A finished run. Each list is a panel in one of two columns. Click a panel's heading to open or close it.*

- **Start run** (with the CanControlServers permission). A run times every call for its length, then puts detail back as it was. This is the accurate way to find a lag cause. While one is going, the page says "A run by NAME ends at 03:12:40".
- The table of saved runs: every run, also the ones admins start from chat and the ones from lag trips. Players' tests aren't kept. **When** is when it ran, and **Started by** names who started it, or says **Lag** for a run from a lag trip. Results stay for as long as history is kept.
- A run you started opens by itself when it finishes. Someone else's run, or one from a lag trip, only joins the list.
- **View** opens a run and scrolls to it. Its heading says when it ran, how long, and who started it.
- **Compare**: pick a second run to compare with.
- **Delete** asks first, because it can't be undone.
- **Copy as text**: copies the result for a forum post or a ticket, with the server's name and every list. Each row starts with `M`, `W` or `M+W`, and the text says once what they mean. It is in a code block, so names can't ping anyone in Discord.

The lists sit in two columns of panels, and in one column on a narrow screen. Your browser remembers which panels are open. "Mods and plugins" always sits above "Entity types". Long names end with "…". Point at a name to see all of it.

## The Entities page

Monitor also adds to Quasar's own **Entities** page:

- An **ms/f** column for each grid, from the latest background total.
- A **Profile** button that times one grid for 10 seconds. Only users with the CanControlServers permission see it. After a click, the result shows next to the button, with a link to the Runs tab.
