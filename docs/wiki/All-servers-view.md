# All servers view

**In short:** The All servers view shows every connected server on one page: a gauge for each, a table, and charts with one line for each server. Use it to see at once which server needs you.

![The All servers view: four gauges with a red ring and the word Lag, a table below them, and charts](images/all-servers.png)

*Four preview servers with made-up data. Each has a red ring and the word **Lag**. The preview gives all four the same data, so their lines lie on top of each other.*

## On this page

- [Open it](#open-it)
- [The gauges](#the-gauges)
- [The table](#the-table)
- [The charts](#the-charts)
- [How fresh it is](#how-fresh-it-is)
- [What it costs](#what-it-costs)

## Open it

1. Open the **Monitor** page in Quasar.
2. Click the **Server** list at the top.
3. Pick **All servers**. It is the first entry.

You see it in the list when more than one server is connected. With one server, that server's own pages show more.

The tabs are hidden in this view, because they belong to one server. To go back, click a gauge or a server's name, or pick a server in the list.

> **Tip:** **Full charts** opens the charts of all servers in a window of its own. See [The full charts](Lag-full-charts#all-servers-on-one-board).

## The gauges

Each server has a card with a gauge. Click the card to open that server, on its **Overview** tab.

| You see | What it means |
|---|---|
| The number in the gauge | [Sim speed](Glossary#sim-speed), the average of the last 30 seconds. 1.00 is full speed. |
| A red ring and the word **Lag** | Monitor noticed lag on this server, and it isn't over. |
| "5 players, 7.2 ms free at worst" | How many players are on, and how much room is left in the slowest 1% of [frames](Glossary#frame). |
| **Idle** | The server is a [node](Glossary#node) of a cluster, and it runs no part of the world now. This isn't a fault. See [The nodes](Universe-view#the-nodes). |
| **No data** | Nothing has arrived from this server. The card says why, for example "Nothing collected yet". |

Servers of one cluster are grouped under the cluster's name. To see that cluster's world as a whole, open the [Universe view](Universe-view).

## The table

**Latest figures** has one row for each server. Click a name to open that server.

| Column | What it means |
|---|---|
| **Sim speed** | How fast the game runs, in the latest second. The gauge above is an average of 30 seconds, so the two can differ. |
| **Available** | Free time in a frame, in ms. |
| **Frame p99** | 99% of frames were faster than this. |
| **Players** | Players online. |
| **Ping** | The delay between the server and its players, on average. |
| **Grids**, **Blocks**, **PCU** | How big the world is. |

## The charts

There are 12 charts. Each has one line for each server, and a server keeps its colour on every chart. They follow the **Range** at the top.

| Chart | What it shows | Look for |
|---|---|---|
| **Sim speed** | How fast each game runs | A line that falls below 1.00 |
| **Available frame time, worst 1%** | Free time in the slowest frames | A line close to 0 |
| **Frame p99** | How long slow frames take | A line over 16.67 ms |
| **Game thread busy** | How many ms of each frame the game thread works | A line close to 16.67 ms |
| **Worker time, from background totals** | An estimate of the work on [worker threads](Glossary#worker-thread) | A sudden step |
| **Players online** | Players on each server | |
| **Server ping** | The ping of players | One server much higher than the rest |
| **Memory** | Memory each server uses | A line that never stops rising |
| **Garbage collections, gen 2** | Full memory clean-ups, which can pause the game | Many in a short time |
| **Network sent** | Data sent to players | |
| **RPCs from clients** | Messages from players | A sudden step |
| **PCU** | How heavy the blocks are in total | |

Click a server's name under a chart to hide its line. Drag across a chart to zoom in. [Charts](Reading-the-pages#charts) explains the rest.

With more than 8 servers, the colours start again with dashed lines, and after that with dotted lines.

## How fresh it is

| Servers | Gauges and table | Charts |
|---|---|---|
| 1 to 5 | Every 2 seconds | Every 5 seconds |
| More than 5 | Up to 30 seconds old | Every 30 seconds |

With many servers, the page uses what Quasar collects every 30 seconds anyway. This keeps the work small.

## What it costs

The view reads the history that Quasar keeps. With 5 servers or fewer, it also asks each server for the same one-second updates that the server's own page asks for. It doesn't start any measurement.

---

**Next:** [Universe view](Universe-view) · **See also:** [Reading the pages](Reading-the-pages), [The full charts](Lag-full-charts), [Lag alerts and incidents](Lag-alerts-and-incidents)
