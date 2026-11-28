# The full charts: heatmaps and treemaps

The lists in chat show the top few rows of one moment. The **Full charts** button on the Monitor page opens a board with every chart for the server, in a window of its own. Two of its charts answer questions that a list cannot: *when* did a row cost time, and *how big is it compared with everything else*.

Open it from the Monitor page with **Full charts**. With more than one server, **All servers** opens every server together. See [All servers view](All-servers-view).

## Heatmaps: when did it cost time?

A heatmap is a grid of coloured cells. Each row is a grid, a mod, a plugin or an owner. Time runs left to right. A bright cell means the row cost more in that minute. A gap means there is nothing to draw for those minutes.

![The board, zoomed in on a heatmap](images/example/heatmap-drag-zoom.png)

*The board after dragging across a stretch of time. The heatmap **Grids over time** has a row for each grid. Below it, **Mods and plugins over time** and **Owners over time** use the same time range.*

Here is how to use one:

- **Find the bright row.** A row that is bright all the time is a steady cost. A row that is bright in one place only is something that happened then.
- **Find the shape.** A row that lights up at the same time every day is a pattern, for example players logging in each evening.
- **Zoom.** Drag across a stretch of time on a heatmap, and every chart on the board zooms to it. A note says "Zoomed. Double-click a chart to go back.", and **Reset zoom** puts it back.
- **Look at one row.** Click a row, or choose it with Up and Down and press Enter, and the heatmap shows only that row.

In the example, the bright cells in **Mods and plugins over time** are in the row `Mod: unnamed`, and the other rows are dark. That is the programmable block runner from [Find lag](Find-lag), as a picture. The chart tells you which row, and when, in one look.

## Treemaps: how big is it?

A treemap is a set of boxes. The area of a box is how much that row costs. A big box is a big cost. You see at once whether the cost is spread over many things or held by one.

![The board with a treemap opened](images/example/treemap-opened.png)

*The treemaps. **Mods and their parts** has been opened on `Mod: unnamed`, and shows its one part, `MyIngameScriptComponent`, at 4.02 ms/f. **Grids** and **Block types** are next to it.*

- **Open a box that holds parts.** Click a mod or a plugin, such as `Mod: unnamed`, and the treemap shows what is inside it. A path above the boxes, `All › Mod: unnamed`, says where you are. Click `All`, or press Escape, to go back.
- **From the keyboard,** use the arrow keys to choose a box and Enter to open it.

A treemap is good for the first look: is one box far bigger than the others? In the **Grids** treemap above, the boxes are nearly the same size, so no grid stands out. In **Block types**, rotors (`MyMotorStator`) are the biggest box, and it is only 0.02 ms/f.

## The other charts

The board also has charts for sim speed, free frame time, where the frame went, network, memory and garbage collection, and the world: players, grids, blocks and PCU. They use the same range and the same zoom as the heatmaps. A dashed line marks an event, so a dip in sim speed that lines up with a **World saved** or a **Lag noticed** line has its cause drawn next to it. See [Reading the pages](Reading-the-pages#charts).

Use the **Range** list at the top to choose how far back to look: 5 minutes, 1 hour, 6 hours, 24 hours, 3 days or 7 days, as far as the history you keep.

## A way to use the board

1. Open **Full charts** and set the range to the time of the lag.
2. Look at the **frame** chart. Find the part that grew when sim speed fell.
3. Scroll to the heatmap for that kind of cost, for example **Grids over time**, and find the bright row at that time.
4. Click the row to look at it alone. Drag across the bright stretch to zoom everything to it.
5. Take the name to chat, and run `!monitor grids`, or `!monitor scripts`, or `!monitor drill`, for exact numbers. See [Find lag](Find-lag).
