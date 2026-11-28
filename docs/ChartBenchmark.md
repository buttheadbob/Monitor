# Chart libraries: uPlot and own drawing

Monitor's charts aim at the level of a Grafana dashboard, and heatmaps and treemaps help break a cost down into its parts. uPlot, which Monitor uses for time series, has no heatmap or treemap, so a choice had to be made for those.

**Decision:** uPlot for time series, and Monitor's own canvas code for heatmaps and treemaps, with gauges and donuts staying as own SVG. ECharts isn't used.

## What is in the repository

- **uPlot 1.6.32**, the unchanged release files, with their licence, in `src/SenX.Monitor/wwwroot/lib/uplot`. The minified script, `uPlot.iife.min.js`, is about 50 KB.
- **The heatmaps and treemaps,** drawn on plain canvas in `src/SenX.Monitor/wwwroot/board.js` (`heatView` and `treeView`).
- **Gauges and donuts** as SVG, in the page's own components.

## What was compared

An earlier comparison drew the same dashboard three ways: uPlot with own SVG and canvas, ECharts for everything, and uPlot with ECharts for the heatmaps and treemaps. Its harness and its figures aren't in this repository, so its numbers aren't repeated here.

## Why

- **uPlot for time series.** It is small, it is already what the page ships, and how a chart looks comes from panel design: titles, legends, units, threshold lines and tooltips, which Monitor's own code adds.
- **Own canvas code for heatmaps and treemaps.** It adds no library to download or keep up to date. The tradeoff is that anything beyond drawing and a tooltip, such as zooming or drilling down, has to be written here, and looked after.
- **None of this runs on the game server.** Drawing happens in the admin's browser. On Quasar, building a board's data runs in Quasar's process, and on Torch in the game's process, below normal priority (see [Charts.md](Charts.md#full-boards)).
