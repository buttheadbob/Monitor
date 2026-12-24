# Example: a tour of the Monitor page

**In short:** This is a hands-on tour. Open the **Monitor** page in Quasar beside this page, follow the short steps, and check that you see what the text says. You can't break anything: the steps that measure on the server are marked.

## On this page

- [Before you start](#before-you-start)
- [Overview: is the server healthy now?](#overview-is-the-server-healthy-now)
- [Tree: where the frame goes](#tree-where-the-frame-goes)
- [Costs: grids, players, scripts and more](#costs-grids-players-scripts-and-more)
- [Mods: owners of code, over time](#mods-owners-of-code-over-time)
- [Network: sent, received, queued](#network-sent-received-queued)
- [World: what is in it](#world-what-is-in-it)
- [Incidents: what happened while you were away](#incidents-what-happened-while-you-were-away)
- [Compare: before and after](#compare-before-and-after)
- [Patches: who changes the game](#patches-who-changes-the-game)
- [Inside: look into a method](#inside-look-into-a-method)
- [Runs: measure now, keep the result](#runs-measure-now-keep-the-result)
- [Entities: the cost of each grid](#entities-the-cost-of-each-grid)
- [The full board](#the-full-board)

## Before you start

You need Monitor installed ([Install](Install)), a server that is running, and the **CanView** permission. For **Inside**, **Runs**, the audit and **Profile** you also need **CanControlServers**. See [Permissions](Permissions).

One word to know: a **frame** is one step of the game. The server tries to run 60 each second, so each may take 16.67 ms. Everything on the page is about who uses that time.

![The top of the Monitor page with the server list, the range list, the Live switch and the tabs](images/page-header.png)

*The top of the page, on a test server.*

**Try this:**

1. Click **Monitor** in Quasar's menu.
2. In **Server**, pick your server.
3. In **Range**, pick **1 hour**.
4. Turn **Live** off, wait a few seconds, and turn it on again.

**You should see:** the charts stand still while **Live** is off, and move again when it is on.

## Overview: is the server healthy now?

![The Overview tab: a green gauge at 1.00, number tiles, a notice about lag, and charts](images/overview.png)

*The Overview tab of a test server.*

**Try this:**

1. Look at the gauge. It shows [sim speed](Glossary#sim-speed), and 1.00 is full speed.
2. Look at the tile **Available, worst 1%**. It is the room left in the slowest frames.
3. In **What's using the frame, against sim speed**, find the thickest band. Its name is under the chart.
4. Drag across a part of that chart.
5. Double-click the chart.

**You should see:** the charts zoom in to the part you dragged over, and go back when you double-click.

**What it tells you:** a green gauge and a few ms available mean the server is fine. If a band grows while sim speed falls, that band is the problem.

## Tree: where the frame goes

![The Tree tab: a table of indented parts with their time](images/tree.png)

*The Tree tab of a test server. Parts inside another part are indented.*

**Try this:**

1. Click the **Tree** tab.
2. Find the biggest number under **Total ms/f**, below **Update**.
3. Look at the parts inside it, and find the biggest there.
4. Click the arrow beside a part you don't need.

**You should see:** the part closes, and the table gets shorter.

**What it tells you:** when a part has a large **Self ms/f**, the time is spent right there.

## Costs: grids, players, scripts and more

![The Costs tab with Scripts picked: a ring, a line chart and a table](images/costs-scripts.png)

*The Costs tab of a test server, with **List** set to **Scripts**.*

**Try this:**

1. Click the **Costs** tab.
2. In **List**, pick **Scripts**.
3. In the table, click the heading **Peak ms**.
4. In **List**, pick **Players**.

**You should see:** first the script with the slowest single call at the top, and then the players whose blocks cost the most.

**What it tells you:** who to talk to. See [Find laggy grids and players](Example-grids-and-players).

> **Tip:** An empty list isn't an error. It means nothing in it cost enough to show.

## Mods: owners of code, over time

![The Mods tab: a plugin's line rises at 13:30, and the parts of that plugin are listed below](images/mods.png)

*The Mods tab of a test server. One plugin became expensive at about 13:30.*

**Try this:**

1. Click the **Mods** tab.
2. Look for a line that jumps.
3. In the table, click the arrow beside the first row.

**You should see:** the page moves down to the parts of that mod or plugin, with a chart of their own.

**What it tells you:** which mod or plugin, and which part of it. If a line jumped, ask what changed at that time. See [Track a mod or a plugin](Example-mods-and-plugins).

## Network: sent, received, queued

![The Network tab: tiles, charts, and a table of players where one has a long queue](images/network.png)

*The Network tab with made-up data. One player has 87.9 KB waiting.*

**Try this:**

1. Click the **Network** tab.
2. Find the table **Players now**.
3. Compare **Queued KB** and **Ping ms** of the players.

**You should see:** one row for each player online, or "Nobody online".

**What it tells you:** if players jump back while they move and sim speed is 1.00, look for a player whose queue keeps growing. See [Lag from the network](Lag-network).

## World: what is in it

![The World tab: who was online, then charts of blocks, grids and ping, and a ring of blocks by faction](images/world.png)

*The World tab with made-up data.*

**Try this:**

1. Click the **World** tab, and set **Range** to **24 hours**.
2. Look at **Who was online**.
3. Look for **Costing time while offline**. It is only there when an owner who is away costs enough to be in the top 20. If you don't see it, go on.
4. Scroll to **Capacity**, and click **Work it out**.

**You should see:** a bar for each player's time online, perhaps a list of owners who are away but still cost time, and an estimate of how many players the server can hold. On a new server it can say "There isn't enough history yet."

## Incidents: what happened while you were away

![The Incidents tab with four incidents in a table](images/incidents.png)

*The Incidents tab of a test server.*

**Try this:**

1. Click the **Incidents** tab.
2. Click **View** on the latest one.
3. Read the line under its heading.
4. Look at the chart **What was using the frame**.

**You should see:** the time from 5 minutes before the lag began to 5 minutes after it ended, and the evidence below it.

If the page says "No lag noticed in the history kept.", your server had none.

![An open incident with its outcome, its chart, and the worst frames](images/incident-open.png)

*An open incident of the test server. The band that grew is the cause.*

See [Lag that comes and goes](Lag-comes-and-goes).

## Compare: before and after

![The Compare tab with tiles that say worse, and lists with a change column](images/compare.png)

*The Compare tab of a test server.*

**Try this:**

1. Click the **Compare** tab.
2. Click **Same time yesterday**. It compares the last 30 minutes with the same 30 minutes yesterday.
3. Read the tiles.
4. In the lists, find the biggest number under **Change**.

**You should see:** each tile says how much the figure changed, and if that is better or worse. If your server has no history from yesterday, the page tells you so.

**What it tells you:** after an update or a restart, pick that event in **Around**, and you see what it changed.

## Patches: who changes the game

![The Patches tab with two methods ticked and the button Audit 2 chosen](images/patches-audit.png)

*The Patches tab of a test server, with two methods ticked.*

A plugin can add its own code to the game's methods. This tab lists them.

**Try this:**

1. Click the **Patches** tab.
2. Read **By plugin**.
3. Tick two methods in the **Audit** column, and click **Audit 2 chosen**. 

> **Careful:** The audit measures on the server for the seconds in the box. Monitor rebuilds the two methods while the server runs.

**You should see:** the seconds count down, and then a table **Last audit** with the plugins' time beside the game's own time.

If no plugin patches the game, the page says "No other plugin has patched anything on this server."

## Inside: look into a method

> **Careful:** This tab rebuilds a method while the server runs, which takes a moment on the game thread. Try it at a quiet time first.

![The Inside tab with a result: tiles, and the calls inside the method](images/inside-result.png)

*The Inside tab of a test server. One call uses all of the time.*

**Try this:**

1. Click the **Inside** tab.
2. Type the name of one of your plugins in **Find**, and press Enter.
3. Click **Look inside** on a row whose name ends in **Update**.
4. Wait until the seconds are over.

**You should see:** a table of the calls it makes, with the time of each.

**What it tells you:** click **Look inside** on the biggest one, and go on until **Its own work** is large. See [Find which method call is slow](Example-method-calls).

## Runs: measure now, keep the result

> **Careful:** A run makes the server a little slower while it lasts.

![A finished run with tiles, and lists in panels](images/runs-result.png)

*A finished run on a test server.*

**Try this:**

1. Click the **Runs** tab.
2. Leave **Seconds** at 10, and click **Start run**.
3. Wait. The result opens by itself.
4. Click the heading of a panel, such as **Grids**.

**You should see:** the panel opens or closes. Your browser remembers it for next time.

**What it tells you:** these are the most exact numbers Monitor has. Do one run when the server is quiet and one when it is slow, open the slow one with **View**, and click **Compare** on the quiet one. A plus then means it got slower.

## Entities: the cost of each grid

![Quasar's Entities page with a column ms/f and Profile buttons](images/entities.png)

*Quasar's Entities page, on a test server.*

**Try this:**

1. Open **Entities** in Quasar's menu.
2. Find the column **ms/f**.
3. Click **Profile** on a grid. This is a run of 10 seconds for that grid.

> **Careful:** A run makes the server a little slower while it lasts.

**You should see:** "Measuring this grid for 10 seconds.", and a link **Open the Runs tab**.

A dash under **ms/f** means the grid wasn't among the 20 costliest.

## The full board

![The full board: tiles, gauges and charts in a dark window](images/board-top.png)

*The top of the full board of a test server.*

**Try this:**

1. Go back to the **Monitor** page, and click **Full charts**.
2. Scroll to **Where it goes**.
3. In **Grids over time**, click the name of a row.
4. Press Escape.

**You should see:** a line for that row above its cells, and then all rows again.

**What it tells you:** when each grid cost time, and how big it is beside the others. See [The full charts](Lag-full-charts).

---

**Next:** [The full charts](Lag-full-charts) · **See also:** [Reading the pages](Reading-the-pages), [Find lag](Find-lag), [Glossary](Glossary)
