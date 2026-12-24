# The full charts

**In short:** **Full charts** opens a board with every chart of a server in one window. Use it to find *when* something cost time, and *how big* it is beside everything else.

![The top of the board: number tiles, four gauges, and charts of the frame](images/board-top.png)

*The top of the board of a test server, with a range of 1 hour.*

## On this page

- [Open the board](#open-the-board)
- [The controls](#the-controls)
- [The sections](#the-sections)
- [Tiles and gauges: is it healthy?](#tiles-and-gauges-is-it-healthy)
- [Time charts](#time-charts)
- [Heatmaps: when did it cost time?](#heatmaps-when-did-it-cost-time)
- [Treemaps: how big is it?](#treemaps-how-big-is-it)
- [Events](#events)
- [All servers on one board](#all-servers-on-one-board)
- [A way to use the board](#a-way-to-use-the-board)

## Open the board

1. Open the **Monitor** page in Quasar.
2. Pick your server.
3. Click **Full charts** at the top.

The board opens in a window of its own, so you can keep it beside the game or on a second screen. It starts with the range you had on the page.

## The controls

| Control | What it does |
|---|---|
| **Server** | Picks another server, or **All servers**. You see it with more than one server. |
| **Range** | How far back the charts go: from 5 minutes to 7 days, as far as you keep history. |
| **Live** | A check box. While it is ticked, the board loads new data by itself. |
| **Reset zoom** | Goes back to the whole range. You see it only while you are zoomed in. |

Click the heading of a section to close or open it. Your browser remembers it.

If the board says "Monitor has no record of that server.", click **Show all servers** beside it.

Some titles have an **ⓘ**. Point at it to read what the chart shows.

## The sections

| Section | What is in it |
|---|---|
| **Overview** | Tiles and gauges |
| **The frame** | What uses the frame, sim speed, free time, frame time, garbage collections and memory. **Game loop time** shows how much of each frame the game works (**Update**), and how much is left (**Idle**). In **Memory**, **Working set** is all the memory the server uses |
| **Costs** | Lines for the costliest grids, owners, block types, mods and plugins, scripts and more |
| **Where it goes** | Heatmaps and treemaps |
| **Network** | Data sent and received, for the server and for each player |
| **World** | Players, blocks, PCU, grids and ping. **Blocks and concealment** splits the blocks into **Active** and **Concealed**. Concealed ones are stopped by a [concealment](Glossary#concealed-grid) plugin and cost almost nothing |
| **Events** | Lag, saves, restarts, runs and mod changes |

<details>
<summary>A picture of the whole board</summary>

![The whole board from top to bottom, with all seven sections](images/board-full.png)

*The whole board of a test server.*

</details>

## Tiles and gauges: is it healthy?

A **tile** is a big number with a small line behind it. The line shows how the number moved over the range.

A **gauge** is a dial with colours. Green is good, amber is a warning, and red is bad.

| Gauge | Green | Amber | Red |
|---|---|---|---|
| **Sim speed** | Over 0.9 | 0.7 to 0.9 | Up to 0.7 |
| **Main thread busy** | Up to 70% | 70 to 90% | Over 90% |
| **Server CPU** | Up to 70% | 70 to 90% | Over 90% |
| **Server ping** | Up to 100 ms | 100 to 200 ms | Over 200 ms |

The sim speed gauge on the Monitor page uses other limits: it turns red below 0.60.

**Main thread busy** is how much of each [frame](Glossary#frame) the game thread works. When it comes near 100%, sim speed begins to fall. **Server ping** shows a dash when nobody is online.

## Time charts

A time chart has time from left to right, and one line or band for each thing.

- **Read a moment.** Point at a chart. A line appears at the same time on every chart, so you can see what else happened then.
- **Zoom in.** Drag across any time chart. The whole board zooms to that time, the tiles too.
- **Go back.** Double-click a chart, or click **Reset zoom**.
- **Hide a line.** Click its name under the chart. In a chart with stacked bands, a click doesn't hide a band.
- **Read the numbers.** The rows under a chart show the lowest, highest, average and current value of each line.

A dashed line marks an event, such as a save or lag. When sim speed dips right at a dashed line, you have a good hint about the cause.

## Heatmaps: when did it cost time?

A heatmap is a table of coloured cells. Each row is one thing, such as a grid. Time goes from left to right. **A brighter cell cost more.**

There are three, all in the section **Where it goes**.

**Grids over time** has one row for each grid:

![A heatmap with one row for each grid and time from left to right](images/pv-heat-a.png)

*Grids over time, with made-up data.*

**Mods and plugins over time** has one row for each mod or plugin:

![A heatmap with one row for each mod and plugin](images/pv-heat-b.png)

*Mods and plugins over time, with made-up data.*

**Owners over time** has one row for each player who owns blocks:

![A heatmap with one row for each owner](images/pv-heat-c.png)

*Owners over time, with made-up data.*

### How to read one

![A heatmap of a test server: one row is bright most of the time, and two rows are bright in one place only](images/board-heatmap.png)

*Grids over time on a test server. One row is brighter than the rest nearly all the time. Two others light up only for a moment, at about 13:32.*

| You see | What it means |
|---|---|
| A row that is bright all the time | A steady cost. This is the first thing to look at. |
| A row that is bright in one place | Something happened then. |
| A row that is bright at the same time each day | A pattern, for example players who log in each evening. Use a range of some days to see it. |
| An empty cell | The row wasn't among the costliest at that time. It doesn't mean it cost nothing. |
| A whole empty column | Monitor has no total for that moment. It says nothing about the rows. |

A heatmap shows the 20 costliest rows. The bar at the right side shows which colour is which cost. Point at a cell to read its time and value.

### Drag to zoom

1. Put the mouse at the start of the bright cells.
2. Hold the left button, and drag to the end of them.
3. Let go.

The whole board zooms to that time, not only the heatmap. A note says "Zoomed. Double-click a chart to go back." Now look at the other charts: they show what else happened then.

To go back, double-click, or click **Reset zoom**.

### Look at one row

1. Click a row, or its name. The heatmap shows only that row, with a line above its cells.
2. Click again, or press Escape, to see every row.

From the keyboard: Up and Down choose a row, Enter shows only that row, and Escape shows them all.

## Treemaps: how big is it?

A treemap is a set of boxes. **The bigger the box, the bigger the cost.** Each box is the average over the range on show. You see at once if one thing uses most of the time, or if it is spread over many.

There are three. **Mods and their parts** has one box for each mod and plugin:

![A treemap with boxes for mods and plugins](images/pv-tree-a.png)

*Mods and their parts, with made-up data.*

**Grids** has one box for each grid:

![A treemap with boxes for grids](images/pv-tree-b.png)

*Grids, with made-up data.*

**Block types** has one box for each kind of block:

![A treemap with boxes for block types](images/pv-tree-c.png)

*Block types, with made-up data.*

### Open a box

In **Mods and their parts**, a box can hold more boxes.

1. Click a box, such as **Mod: unnamed**.

   ![The treemap before the click, with one large box for Mod: unnamed and one for a plugin](images/board-treemap.png)

   *Before the click, on a test server. Two boxes hold most of the time.*

2. The treemap shows what is inside. The path above the boxes says where you are.

   ![The treemap after the click: the path All, Mod: unnamed, and one box inside it](images/board-treemap-open.png)

   *After the click. All of its time is in one part, `MyIngameScriptComponent`, which runs the scripts of programmable blocks.*

3. Click **All** in the path, or press Escape, to go back.

From the keyboard: the arrow keys choose a box, and Enter opens it.

> **Tip:** When all boxes are about the same size, nothing stands out. Then look at the total in [The frame](#the-sections) instead.

## Events

The last section lists up to 50 events of the range: lag, saves, restarts, runs, join hitches, and plugin or mod changes. Things that moved between threads aren't listed here. They are on the **Overview** tab of the Monitor page. This section isn't there when nothing happened in the range.

## All servers on one board

With more than one server, click **All servers** on the Monitor page, or pick **All servers** in the board's **Server** list.

![The board for all servers: a table with one row for each server, and charts with one line for each](images/board-all.png)

*The board for all servers, with made-up data.*

| Section | What is in it |
|---|---|
| **Servers** | A table with the figures of now. Click a name to open that server's board. |
| **Side by side** | Sim speed, available frame time, frame p99 and players, with one line for each server |
| **Where it goes** | A heatmap **Lost sim speed by server**, and treemaps of mods and grids for each server |

In the heatmap, a bright cell is a time when that server was slow. In the treemaps, click a server's box to see what is inside it.

## A way to use the board

1. Open **Full charts**, and set **Range** so that it covers the lag.
2. Look at **What's using the frame**. Find the band that grew when sim speed fell.
3. Drag across that time. The whole board zooms to it.
4. Scroll to **Where it goes**, and find the bright row.
5. Write down its name.
6. Start a [run](Reading-the-pages#runs) while it lags, to get exact numbers for that name.

<details>
<summary>How often the board loads new data</summary>

| The board shows | New data |
|---|---|
| One server, up to 1 hour | Every 3 seconds |
| One server, up to 6 hours | Every 30 seconds |
| All servers, up to 6 hours | Every 30 seconds |
| More than 6 hours | Every 2 minutes |

It stops while its window is hidden, and while **Live** isn't ticked.

</details>

---

**Next:** [Check your own grids](Lag-your-own-grids) · **See also:** [Reading the pages](Reading-the-pages#charts), [All servers view](All-servers-view), [Find lag](Find-lag)
