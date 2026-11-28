# Example: a tour of the Monitor page

Everything Monitor knows is on the **Monitor** page in Quasar, one tab for each kind of question. This page goes through the tabs in order. Each has a picture and a few things to try. Use it to find the tab that answers your question.

The pictures come from a small example server. The reference for every control is [Reading the pages](Reading-the-pages).

## Before you start

At the top of the page:

- **Server** picks the server. **All servers** shows every server together.
- **Range** is how far back the charts go, from 5 minutes to 7 days, as far as you keep history.
- **Live** keeps the charts moving. Turn it off to hold them still while you study them.
- **Full charts** opens the full board in a window of its own. See [The full charts](Lag-full-charts).

The tab, the server and the range are in the address, so a bookmark or a link keeps them. Send the link to another admin.

## Overview: is the server healthy now?

![The Overview tab](images/example/tab-overview.png)

*The Overview tab: a sim speed gauge and tiles at the top, and charts of what uses the frame below.*

Start here. The gauge and tiles show sim speed, free frame time, frame p99, players, ping, memory and more.

Try this:

- Look at **What's using the frame, against sim speed**. When an area grows and sim speed falls, that area is the problem.
- Set **Range** to 24 hours, and look for a bump at the same time each day.
- Read **Unusual for this hour** and **New or jumped**: they name the rows that cost more than usual.

## Tree: where the frame goes

![The Tree tab, opened down two levels](images/example/tree-opened.png)

*The Tree tab, with parts opened. Each part shows its own time, and the time of the parts inside it.*

The frame as a tree. Click a part to open it. **Total** includes the parts inside, and **Self** is what is left after them.

Try this: open the biggest part, then the biggest part inside it, until a **Self** is large. That is where the time is spent.

## Costs: grids, players, scripts and more

![The Costs tab, with scripts](images/example/costs-scripts.png)

*The Costs tab with List set to Scripts.*

Pick a list: grids, block types, block definitions, players, factions, entity types, session components, game logic, callbacks, RPCs, scripts, mods and plugins. A donut shows the shares now, a line chart shows the top 6 over time, and a table has the numbers.

Try this:

- Pick **Scripts**, and find the script with the biggest **Peak**.
- Pick **Players** to see whose grids cost the most.
- Turn on **Who allocates**, and set **Order** to **Allocations** to rank by memory.

See [Find laggy grids and players](Example-grids-and-players).

## Mods: owners of code, over time

![The Mods tab](images/example/mods-opened.png)

*The Mods tab with a mod opened to show its parts.*

Time by whose code it is: the game, each mod, each plugin. Open a row with its arrow to see the parts inside it. **Look inside** sends a part to the Inside tab.

Try this: find a step in a line, and ask what changed then. See [Track a mod or a plugin](Example-mods-and-plugins).

## Network: sent, received, queued

![The Network tab](images/example/tab-Network.png)

*The Network tab. This example server has no players, so the lines are flat.*

Sent and received data, what is being sent by kind, the costliest messages, and a table of players with their ping and queue.

Try this: when a player says it rubberbands and sim speed is 1.00, look for a queue that keeps growing. See [Lag from the network](Lag-network).

## World: what is in it

![The World tab](images/example/world.png)

*The World tab.*

Players online, blocks, PCU, ping, stations and ships, blocks by type, and the owners whose grids cost time while they are offline.

Try this: use **Costing time while offline** to find grids that are never used and still cost.

## Incidents: what happened while you were away

![The Incidents tab with the incident list](images/example/incidents-settings-open.png)

*The Incidents tab. The settings are on this tab, and the incidents are below them.*

Every time Monitor noticed lag, it opened an incident and kept the evidence. **View** opens one.

Try this: open the latest incident, and read **Worst frames just before**, then the run's lists. See [Lag that comes and goes](Lag-comes-and-goes). The settings are in [Set it up, and every option](Example-setup-and-options).

## Compare: before and after

![The Compare tab, before and after](images/example/compare-plugin.png)

*The Compare tab. The tiles say how much each figure changed, and the tables say which rows changed.*

Two stretches of history side by side. Pick an event in **Around**, or use **Same time yesterday**.

Try this: after a mod update or a restart, pick the event and look for the row that changed.

## Patches: who changes the game

![The Patches tab](images/example/patches-list.png)

*The Patches tab, with the patched methods.*

Which other plugins change the game's own methods, and how much each costs. Tick up to 8 methods and start an **audit**.

Try this: audit a method that a list showed as hot. See [Look inside a method](Example-method-calls).

## Inside: look into a method

![The Inside tab with a result](images/example/inside-mod-result.png)

*The Inside tab, after looking inside a plugin's update.*

Look inside a method by timing what it calls. Search for a name, press **Look inside**, and follow the biggest call down. See [Find which method call is slow](Example-method-calls).

## Runs: measure now, keep the result

![The Runs tab with a finished run](images/example/runs-first-result.png)

*The Runs tab with a finished run, shown as panels.*

**Start run** times every call for as long as you choose, then shows the lists. Every run is kept, also the ones started from chat and from lag trips. **Compare** puts two runs side by side.

Try this: start a run when the server is busy, and compare it with a run from a quiet time.

## Entities: the cost of each grid

![The Entities page](images/example/entities.png)

*Quasar's Entities page, with Monitor's ms/f column.*

Monitor adds a cost column to each grid on Quasar's own Entities page, and a **Profile** button that times one grid for 10 seconds. See [Find laggy grids and players](Example-grids-and-players).

## The full board

![The full board](images/example/board-top.png)

*The full board: every chart for the server in one window.*

Heatmaps and treemaps show when something cost time and how big it is. See [The full charts](Lag-full-charts).
