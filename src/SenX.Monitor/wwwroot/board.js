// A full board in its own window. Quasar and the Torch plugin serve this same page, so both get the same charts.
// The server decides which panels there are, and this only draws what it's sent. Time series use uPlot, which is what
// Grafana's panels use. Gauges and donuts are SVG, and heatmaps and treemaps are plain canvas: see docs/ChartBenchmark.md.
// Names come from players, so anything put into HTML goes through escape().
(() => {
    // The page loads uPlot's own script just before this one.
    const uPlot = window.uPlot;

    const PALETTE = {
        "monitor-c-physics": "#f2495c",
        "monitor-c-network": "#ff9830",
        "monitor-c-session": "#5794f2",
        "monitor-c-other": "#b877d9",
        "monitor-c-idle": "#73bf69",
        "monitor-c-0": "#8ab8ff",
        "monitor-c-1": "#fade2a",
        "monitor-c-2": "#37c9a4",
        "monitor-c-3": "#e0589f",
        "monitor-c-4": "#c4d44f",
        "monitor-c-5": "#a3a9b5",
        "monitor-c-6": "#6f7ff2",
        "monitor-c-7": "#c49a6c",
    };

    const AXIS_FONT = '11px "Segoe UI", Roboto, Helvetica, Arial, sans-serif';
    const AXIS_TEXT = "#8e8e9e";
    const GRID_LINE = "#24272d";
    const SYNC_KEY = "monitor-board";
    const LIVE_MS = 3000;
    const SLOW_MS = 30000;
    const SLOWEST_MS = 120000;
    const RETRY_MS = 10000;

    // A read that never answers would hold the board still for good, so it is given up on and tried again.
    const FETCH_MS = 60000;
    const SHORT_RANGE_MINUTES = 60;
    const MIDDLE_RANGE_MINUTES = 360;
    const LEGEND_ROW = 17;
    const LEGEND_ROWS_INCLUDED = 4;
    const LEGEND_ROWS_MOST = 13;
    const LEAST_ZOOM_PIXELS = 8;
    const MARKER_REACH = 0.01;
    const CLOSED_KEY = "monitor-board-closed";

    // One number style everywhere: a dot for decimals and a comma for thousands, the same as the plugin's pages.
    const NUMBERS = "en-US";

    // Whole numbers step by these on an axis, so a count never reads 2.5 players.
    const WHOLE_STEPS = [1, 2, 5, 10, 20, 50, 100, 200, 500, 1e3, 2e3, 5e3, 1e4, 2e4, 5e4, 1e5, 2e5, 5e5, 1e6, 2e6, 5e6, 1e7];

    const RANGES = [
        ["5 minutes", 5],
        ["15 minutes", 15],
        ["1 hour", 60],
        ["6 hours", 360],
        ["24 hours", 1440],
        ["3 days", 4320],
        ["7 days", 10080],
    ];

    const query = new URLSearchParams(location.search);
    const api = document.body.dataset.api;
    const root = document.getElementById("board");
    const views = new Map();
    const sections = new Map();

    const state = {
        server: query.get("server") ?? null,
        minutes: Number(query.get("minutes")) || 60,
        from: null,
        to: null,
        live: true,
        markers: [],
        request: 0,
        timer: 0,
        abort: null,
        waiting: false,
    };

    let closed = new Set();

    try {
        closed = new Set(JSON.parse(localStorage.getItem(CLOSED_KEY) ?? "[]"));
    } catch {
        // Nothing saved, or it can't be read. Every section starts open.
    }

    function escape(text) {
        return String(text).replace(/[&<>"']/g, c => `&#${c.charCodeAt(0)};`);
    }

    // A colour by rank, for charts with more lines than the palette has: the same steps as monitor-charts.js's rankColor,
    // as hex, because bands add their own transparency to it.
    const RANK_PREFIX = "monitor-rank-";
    const GOLDEN_ANGLE = 137.508;
    const RANK_LIGHTNESS = [0.58, 0.70, 0.48];
    const RANK_SATURATION = 0.62;

    function rankColor(rank) {
        const hue = (200 + rank * GOLDEN_ANGLE) % 360;
        const lightness = RANK_LIGHTNESS[rank % RANK_LIGHTNESS.length];
        const chroma = RANK_SATURATION * Math.min(lightness, 1 - lightness);
        const channel = n => {
            const k = (n + hue / 30) % 12;
            const value = lightness - chroma * Math.max(-1, Math.min(k - 3, 9 - k, 1));
            return Math.round(value * 255).toString(16).padStart(2, "0");
        };

        return `#${channel(0)}${channel(8)}${channel(4)}`;
    }

    function colorOf(name) {
        if (typeof name === "string" && name.startsWith(RANK_PREFIX)) {
            return rankColor(Number.parseInt(name.slice(RANK_PREFIX.length), 10) || 0);
        }

        // Only the palette's own names count, so a colour called "__proto__" or "constructor" can't return an inherited object.
        return Object.hasOwn(PALETTE, name) ? PALETTE[name] : AXIS_TEXT;
    }

    // One sample has no time span, and uPlot would then spread the axis over years. It goes in the middle of a minute
    // instead, with its points drawn, since a single value has no line to be on.
    const LONE_SPAN_SECONDS = 60;

    function timeRange(plot, min, max) {
        return min !== null && min !== undefined && min === max ? [min - LONE_SPAN_SECONDS / 2, max + LONE_SPAN_SECONDS / 2] : [min, max];
    }

    function loneSample(plot) {
        return (plot.data?.[0]?.length ?? 0) === 1;
    }

    // Building a number formatter is slow, so there is one for each number of decimals, made the first time it is asked for.
    const numberFormats = new Map();

    function number(value, decimals) {
        if (value === null || value === undefined) {
            return "-";
        }

        const size = Math.abs(value);
        const places = decimals ?? (size >= 100 ? 0 : size >= 10 ? 1 : 2);
        let format = numberFormats.get(places);

        if (!format) {
            format = new Intl.NumberFormat(NUMBERS, { minimumFractionDigits: places, maximumFractionDigits: places });
            numberFormats.set(places, format);
        }

        return format.format(value);
    }

    function withUnit(value, unit, decimals) {
        return value === null || value === undefined ? "-" : number(value, decimals) + (unit ?? "");
    }

    // Axes have little room, so big numbers shorten there and only there.
    function axisNumber(value) {
        const size = Math.abs(value);

        if (size >= 1e6) {
            return `${+(value / 1e6).toFixed(1)}M`;
        }

        if (size >= 1e4) {
            return `${+(value / 1e3).toFixed(1)}k`;
        }

        return `${+value.toFixed(2)}`;
    }

    function bandColor(bands, value) {
        if (!bands || value === null || value === undefined) {
            return bands ? AXIS_TEXT : PALETTE["monitor-c-session"];
        }

        return colorOf(bands.find(band => value <= band.limit)?.color);
    }

    // Times in 24 hours and dates by month name, such as "Nov 15 03:12:09", so no reader takes 11/12 for the wrong day.
    const monthFormat = new Intl.DateTimeFormat(NUMBERS, { month: "short" });

    function two(value) {
        return String(value).padStart(2, "0");
    }

    function when(seconds, withSeconds) {
        const date = new Date(seconds * 1000);
        const month = Number.isNaN(date.getTime()) ? "Invalid Date" : monthFormat.format(date);
        const time = `${two(date.getHours())}:${two(date.getMinutes())}` + (withSeconds ? `:${two(date.getSeconds())}` : "");
        return `${month} ${date.getDate()} ${time}`;
    }

    function clock(date) {
        return `${two(date.getHours())}:${two(date.getMinutes())}`;
    }

    // ---- The one tooltip, on top of everything so no panel clips it

    const tip = document.createElement("div");
    tip.className = "tip";
    document.body.appendChild(tip);

    let mouseX = 0;
    let mouseY = 0;

    document.addEventListener("mousemove", event => {
        mouseX = event.clientX;
        mouseY = event.clientY;
    }, { passive: true });

    // Colours reach the page through the style object once the markup is in, so the markup carries no style attributes and the
    // page's policy can refuse them. A swatch asks for a fill and a cell for its ink.
    function paint(root) {
        for (const element of root.querySelectorAll("[data-fill]")) {
            element.style.background = element.dataset.fill;
        }

        for (const element of root.querySelectorAll("[data-ink]")) {
            element.style.color = element.dataset.ink;
        }
    }

    // The tip is only rebuilt and measured when its words change. A pointer moving inside one cell or point asks for the
    // same words again and again, and then the tip is only moved.
    let tipHtml = null;
    let tipShown = false;
    let tipWidth = 0;
    let tipHeight = 0;
    let tipLeft = "";
    let tipTop = "";

    function showTip(html) {
        let measure = false;

        if (html !== tipHtml) {
            tip.innerHTML = html;
            paint(tip);
            tipHtml = html;
            measure = true;
        }

        if (!tipShown) {
            tip.style.display = "block";
            tipShown = true;
        }

        if (measure) {
            const box = tip.getBoundingClientRect();
            tipWidth = box.width;
            tipHeight = box.height;
        }

        const x = mouseX + 14 + tipWidth > innerWidth ? mouseX - tipWidth - 14 : mouseX + 14;
        const y = Math.min(mouseY + 14, innerHeight - tipHeight - 6);
        const left = `${Math.max(x, 4)}px`;
        const top = `${Math.max(y, 4)}px`;

        if (left !== tipLeft) {
            tip.style.left = left;
            tipLeft = left;
        }

        if (top !== tipTop) {
            tip.style.top = top;
            tipTop = top;
        }
    }

    function hideTip() {
        if (tipShown) {
            tip.style.display = "none";
            tipShown = false;
        }
    }

    function tipRow(color, name, value) {
        return `<div><span><i data-fill="${escape(color)}"></i>${escape(name)}</span><span>${escape(value)}</span></div>`;
    }

    // ---- Time series

    // Every line stays a series, so what's hidden stays hidden. One with nothing worth drawing is blanked, not taken away,
    // and keeps what it measured, so the legend still reads its real figures.
    function shownLines(chart) {
        const shown = chart.lines.map(line => line.overlay || line.values.some(value => (value ?? 0) >= chart.minimumToShow)
            ? line
            : { ...line, values: nullColumn(line.values.length), measured: line.values });
        const bands = [];
        const others = [];

        for (const line of shown) {
            (isBand(chart, line) ? bands : others).push(line);
        }

        return bands.concat(others);
    }

    // A blanked line has nothing but gaps, and one list of gaps does for every line of the same length. It is never written to.
    const nullColumns = new Map();

    function nullColumn(length) {
        let column = nullColumns.get(length);

        if (!column) {
            // Lengths change as a range moves, so only the recent ones are kept.
            if (nullColumns.size >= 16) {
                nullColumns.clear();
            }

            column = Object.freeze(new Array(length).fill(null));
            nullColumns.set(length, column);
        }

        return column;
    }

    function decimalsOf(chart, line) {
        return chart?.whole && !line?.secondScale ? 0 : undefined;
    }

    function isBand(chart, line) {
        return chart.stacked && !line.overlay;
    }

    // Each band sits on the total of those below it. A band with no value at a time (blanked as too small to show, or not
    // measured then) draws nothing there and adds nothing, so the ones above still sit on the total beneath them.
    // The lists a chart was last given are written over, so a refresh makes none of its own. A plot only reads what it is given.
    function stacked(bands, buffers) {
        const length = bands.length === 0 ? 0 : bands[0].values.length;
        const running = new Array(length).fill(0);

        return bands.map((line, band) => {
            const values = line.values;
            let totals = buffers[band];

            if (!totals || totals.length !== values.length) {
                totals = new Array(values.length);
                buffers[band] = totals;
            }

            for (let index = 0; index < values.length; index++) {
                const value = values[index];

                if (value === null || value === undefined) {
                    totals[index] = null;
                } else {
                    running[index] = (running[index] ?? 0) + value;
                    totals[index] = running[index];
                }
            }

            return totals;
        });
    }

    function isBlank(line) {
        return line.values === nullColumns.get(line.values.length) || line.values.every(value => value === null || value === undefined);
    }

    // What a line is known by for staying hidden: its name, and which of the lines with that name it is, so hiding one of
    // two servers with the same name hides only that one.
    function hideKeys(lines) {
        const seen = new Map();

        return lines.map(line => {
            const count = seen.get(line.name) ?? 0;
            seen.set(line.name, count + 1);
            return count === 0 ? line.name : `${line.name}#${count}`;
        });
    }

    function columns(chart, lines, buffers) {
        const bands = lines.filter(line => isBand(chart, line));
        return [chart.times, ...stacked(bands, buffers), ...lines.filter(line => !isBand(chart, line)).map(line => line.values)];
    }

    // A plot asks for each fill on every redraw. The gradient only changes with the plot's height, so each is made once and
    // kept until the plot is given another size.
    const gradients = new WeakMap();

    function gradient(plot, color) {
        // uPlot asks once while it starts, before the plot has a size.
        if (!Number.isFinite(plot.bbox.top)) {
            return color;
        }

        const { top, height } = plot.bbox;
        let byColor = gradients.get(plot);

        if (!byColor) {
            byColor = new Map();
            gradients.set(plot, byColor);
        }

        const kept = byColor.get(color);

        if (kept && kept.top === top && kept.height === height) {
            return kept.fill;
        }

        const fill = plot.ctx.createLinearGradient(0, top, 0, top + height);
        fill.addColorStop(0, `${color}55`);
        fill.addColorStop(1, `${color}05`);
        byColor.set(color, { top, height, fill });
        return fill;
    }

    function drawLevels(plot, levels) {
        const context = plot.ctx;
        const { left, top, width, height } = plot.bbox;
        const ratio = uPlot.pxRatio;

        for (const level of levels ?? []) {
            const y = plot.valToPos(level.value, "y", true);

            if (y >= top && y <= top + height) {
                context.save();
                context.strokeStyle = colorOf(level.color);
                context.lineWidth = ratio;
                context.setLineDash([6 * ratio, 4 * ratio]);
                context.beginPath();
                context.moveTo(left, y);
                context.lineTo(left + width, y);
                context.stroke();
                context.restore();
            }
        }
    }

    function drawMarkers(plot) {
        const context = plot.ctx;
        const { left, top, width, height } = plot.bbox;
        const ratio = uPlot.pxRatio;

        context.save();
        context.lineWidth = ratio;
        context.setLineDash([3 * ratio, 3 * ratio]);

        for (const marker of state.markers) {
            const x = plot.valToPos(marker.time, "x", true);

            if (x >= left && x <= left + width) {
                context.strokeStyle = colorOf(marker.color);
                context.beginPath();
                context.moveTo(x, top);
                context.lineTo(x, top + height);
                context.stroke();
            }
        }

        context.restore();
    }

    // Times along the bottom in 24 hours, with the date by month name once a range spans days.
    const TIME_TICKS = [
        [3600 * 24 * 365, "{YYYY}", null, null, null, null, null, null, 1],
        [3600 * 24 * 28, "{MMM}", "\n{YYYY}", null, null, null, null, null, 1],
        [3600 * 24, "{MMM} {D}", "\n{YYYY}", null, null, null, null, null, 1],
        [3600, "{HH}:{mm}", "\n{MMM} {D}", null, "\n{MMM} {D}", null, null, null, 1],
        [60, "{HH}:{mm}", "\n{MMM} {D}", null, "\n{MMM} {D}", null, null, null, 1],
        [1, "{HH}:{mm}:{ss}", "\n{MMM} {D}", null, "\n{MMM} {D}", null, null, null, 1],
    ];

    function axes(chart, secondScale) {
        const base = { stroke: AXIS_TEXT, font: AXIS_FONT, grid: { stroke: GRID_LINE, width: 1 }, ticks: { show: false } };

        const all = [
            { ...base, size: 42, values: TIME_TICKS },
            { ...base, size: 52, incrs: chart.whole ? WHOLE_STEPS : undefined, values: (plot, ticks) => ticks.map(axisNumber) },
        ];

        if (secondScale) {
            all.push({ ...base, scale: "ratio", side: 1, size: 34, grid: { show: false }, values: (plot, ticks) => ticks.map(tick => tick.toFixed(1)) });
        }

        return all;
    }

    function seriesFor(chart, lines) {
        return lines.map(line => {
            const color = colorOf(line.color);
            const band = isBand(chart, line);

            return {
                label: line.name,
                scale: line.secondScale ? "ratio" : "y",
                stroke: color,
                width: band ? 1 : 1.5,
                dash: line.dashed ? [6, 4] : undefined,
                points: { show: loneSample, size: 7 },
                paths: line.dashed ? undefined : uPlot.paths.spline(),
                fill: band ? `${color}55` : line.overlay ? undefined : plot => gradient(plot, color),
            };
        });
    }

    // Each band fills down to the nearest one under it that draws anything. The lowest fills down to zero.
    function bandsFor(chart, lines) {
        const bandLines = lines.filter(line => isBand(chart, line));
        const bands = [];

        for (let index = 1; index < bandLines.length; index++) {
            if (isBlank(bandLines[index])) {
                continue;
            }

            let under = index - 1;

            while (under >= 0 && isBlank(bandLines[under])) {
                under--;
            }

            if (under >= 0) {
                bands.push({ series: [index + 1, under + 1], fill: `${colorOf(bandLines[index].color)}55` });
            }
        }

        return bands;
    }

    function tooltip(view, plot) {
        const { idx } = plot.cursor;

        if (!view.hovered || idx === null || idx === undefined) {
            if (view.hovered) {
                hideTip();
            }

            return;
        }

        const { chart, lines, panel } = view;

        // The same point, lines, hidden lines and markers say the same words, and the cursor of another chart that shares this
        // one's crosshair asks again for each move, so the words are kept and only the tip is moved.
        const kept = view.tipFor;
        const min = plot.scales.x.min;
        const max = plot.scales.x.max;
        let same = kept !== null && kept.idx === idx && kept.lines === lines && kept.panel === panel && kept.markers === state.markers
            && kept.min === min && kept.max === max;

        for (let index = 0; same && index < lines.length; index++) {
            same = kept.shows[index] === plot.series[index + 1].show;
        }

        if (same) {
            showTip(view.tipHtml);
            return;
        }

        const time = chart.times[idx];
        const rows = lines
            .map((line, index) => ({ line, value: line.values[idx], shown: plot.series[index + 1].show }))
            .filter(row => row.shown && row.value !== null)
            .sort((a, b) => (b.line.secondScale ? -1 : 0) - (a.line.secondScale ? -1 : 0) || (b.value - a.value));

        const span = max - min;
        const near = state.markers.filter(marker => Math.abs(marker.time - time) <= span * MARKER_REACH);

        view.tipHtml = `<b>${escape(when(time, true))}</b>`
            + rows.map(row => tipRow(colorOf(row.line.color), row.line.name, chart.rows ? "" : withUnit(row.value, row.line.unit ?? panel.unit, decimalsOf(chart, row.line)))).join("")
            + near.map(marker => `<p>${escape(marker.text)}</p>`).join("");
        view.tipFor = { idx, lines, panel, markers: state.markers, min, max, shows: lines.map((line, index) => plot.series[index + 1].show) };
        showTip(view.tipHtml);
    }

    function timeView(element, body, legend) {
        // What the reader hid, by name, so it stays hidden when the chart is built again with other lines or another order.
        const view = {
            hovered: false, key: "", plot: null, chart: null, lines: [], keys: [], panel: null, hidden: new Set(), stack: [],
            legendHtml: "", legendHeight: "", legendMin: "", tipFor: null, tipHtml: "",
        };

        function destroyPlot() {
            view.plot?.destroy();
            view.plot = null;
            view.key = "";
        }

        function create(panel, chart, lines) {
            const secondScale = lines.some(line => line.secondScale);
            const timeline = !!chart.rows;

            const options = {
                width: Math.max(body.clientWidth, 100),
                height: Math.max(body.clientHeight, 60),
                legend: { show: false },
                padding: [8, secondScale ? 0 : 12, 0, 0],
                cursor: { y: false, sync: { key: SYNC_KEY }, points: { size: 6 }, drag: { x: true, y: false, setScale: false } },
                scales: {
                    x: { time: true, range: timeRange },
                    y: { range: timeline ? [-0.6, chart.rows.length - 0.4] : (plot, min, max) => [0, chart.maximum ?? (max > 0 ? max * 1.1 : 1)] },
                    ratio: { range: [0, 1.05] },
                },
                axes: axes(chart, secondScale),
                series: [{}, ...seriesFor(chart, lines).map((series, index) => ({ ...series, show: chart.stacked || !view.hidden.has(view.keys[index]) }))],
                bands: chart.stacked ? bandsFor(chart, lines) : undefined,
                hooks: {
                    draw: [plot => {
                        drawLevels(plot, view.panel.levels);
                        drawMarkers(plot);
                    }],
                    setCursor: [plot => tooltip(view, plot)],
                    setSelect: [plot => {
                        if (plot.select.width >= LEAST_ZOOM_PIXELS) {
                            const start = plot.posToVal(plot.select.left, "x");
                            const end = plot.posToVal(plot.select.left + plot.select.width, "x");
                            plot.setSelect({ left: 0, top: 0, width: 0, height: 0 }, false);
                            zoom(start, end);
                        }
                    }],
                },
            };

            if (timeline) {
                options.series = options.series.map((series, index) => index === 0 ? series : {
                    ...series,
                    width: 10,
                    paths: undefined,
                    fill: undefined,
                    points: { show: true, size: 9, fill: series.stroke, stroke: series.stroke },
                });
                options.axes[1] = {
                    stroke: "#ccccdc",
                    font: AXIS_FONT,
                    grid: { show: false },
                    ticks: { show: false },
                    size: 130,
                    splits: () => chart.rows.map((name, index) => index),
                    values: (plot, ticks) => ticks.map(tick => chart.rows[tick] ?? ""),
                };
            }

            view.plot = new uPlot(options, columns(chart, lines, view.stack), body);
            view.plot.over.addEventListener("mouseenter", () => { view.hovered = true; });
            view.plot.over.addEventListener("mouseleave", () => {
                view.hovered = false;
                hideTip();
            });
            view.plot.over.addEventListener("dblclick", resetZoom);
        }

        function drawLegend(panel, chart, lines) {
            if (!legend) {
                return;
            }

            const rows = lines.map((line, index) => {
                const values = line.measured ?? line.values;
                const unit = line.unit ?? panel.unit;
                const places = decimalsOf(chart, line);
                const hidden = view.hidden.has(view.keys[index]) && !chart.stacked ? ' class="off"' : "";
                let count = 0;
                let sum = 0;
                let least = Infinity;
                let most = -Infinity;
                let latest = null;

                for (let at = 0; at < values.length; at++) {
                    const value = values[at];

                    if (value !== null) {
                        count++;
                        sum += value;
                        least = value < least ? value : least;
                        most = value > most ? value : most;
                        latest = value;
                    }
                }

                const average = count === 0 ? null : sum / count;

                return `<tr data-series="${index + 1}"${hidden}><td title="${escape(line.name)}"><i data-fill="${escape(colorOf(line.color))}"></i>${escape(line.name)}</td>`
                    + `<td>${escape(withUnit(count ? least : null, unit, places))}</td>`
                    + `<td>${escape(withUnit(count ? most : null, unit, places))}</td>`
                    + `<td>${escape(withUnit(average, unit, places))}</td>`
                    + `<td>${escape(withUnit(latest, unit, places))}</td></tr>`;
            });

            // The same legend again is left as it is, so a row being selected isn't lost every refresh.
            const html = `<table><tr><th>Name</th><th>Min</th><th>Max</th><th>Avg</th><th>Current</th></tr>${rows.join("")}</table>`;

            if (html !== view.legendHtml) {
                legend.innerHTML = html;
                paint(legend);
                view.legendHtml = html;
            }

            const shownRows = Math.min(lines.length + 1, LEGEND_ROWS_MOST);
            const height = `${shownRows * LEGEND_ROW + 4}px`;
            const minHeight = `${panel.height + Math.max(shownRows - LEGEND_ROWS_INCLUDED, 0) * LEGEND_ROW}px`;

            if (height !== view.legendHeight) {
                legend.style.height = height;
                view.legendHeight = height;
            }

            if (minHeight !== view.legendMin) {
                element.style.minHeight = minHeight;
                view.legendMin = minHeight;
            }
        }

        if (legend) {
            legend.addEventListener("click", event => {
                const row = event.target.closest("tr[data-series]");

                // Hiding one band would leave those above it floating, so bands stay.
                if (row && view.plot && !view.chart.stacked) {
                    const series = Number(row.dataset.series);
                    const name = view.keys[series - 1];
                    const show = !view.plot.series[series].show;
                    view.plot.setSeries(series, { show });
                    row.classList.toggle("off", !show);

                    if (show) {
                        view.hidden.delete(name);
                    } else {
                        view.hidden.add(name);
                    }
                }
            });
        }

        return {
            update(panel) {
                const chart = panel.chart;
                const lines = chart ? shownLines(chart) : [];
                // Blanked lines are still there, so it's empty when no line has anything to draw.
                const empty = lines.every(isBlank) || chart.times.length === 0;

                view.panel = panel;
                view.chart = chart;
                view.lines = lines;
                view.keys = hideKeys(lines);
                setEmpty(body, empty);

                if (empty) {
                    destroyPlot();

                    if (legend) {
                        legend.textContent = "";
                        legend.style.height = "0";
                    }

                    // What the legend last held is gone, so the next one is written whatever it says.
                    view.legendHtml = "";
                    view.legendHeight = "";
                    view.legendMin = "";
                    element.style.minHeight = `${panel.height}px`;
                    return;
                }

                // A band that starts or stops drawing changes which band fills down to which, so that needs a new chart too.
                // Each name and colour carries its length, so no two different sets of lines make the same key.
                let key = `${chart.stacked ? 1 : 0}${chart.whole ? 1 : 0}`;

                for (const line of lines) {
                    key += `|${String(line.name).length}:${line.name}${String(line.color).length}:${line.color}${chart.stacked && isBand(chart, line) && isBlank(line) ? "b" : ""}`;
                }

                drawLegend(panel, chart, lines);

                if (view.key === key) {
                    view.plot.setData(columns(chart, lines, view.stack), true);
                } else {
                    destroyPlot();
                    create(panel, chart, lines);
                    view.key = key;
                }
            },
            resize(width, height) {
                view.plot?.setSize({ width, height });
            },
            destroy: destroyPlot,
        };
    }

    // ---- Stat tiles

    function statView(body) {
        const value = document.createElement("div");
        value.className = "stat-value";
        body.appendChild(value);

        let plot = null;
        let key = "";
        let shownColor = "";
        let shownHtml = null;

        function destroyPlot() {
            plot?.destroy();
            plot = null;
            key = "";
        }

        return {
            update(panel) {
                const color = bandColor(panel.bands, panel.value);
                const line = panel.chart?.lines[0];
                const html = panel.value === null || panel.value === undefined
                    ? "-"
                    : `${escape(number(panel.value, panel.decimals))}<span class="stat-unit">${escape(panel.unit ?? "")}</span>`;

                if (color !== shownColor) {
                    value.style.color = color;
                    shownColor = color;
                }

                if (html !== shownHtml) {
                    value.innerHTML = html;
                    shownHtml = html;
                }

                if (!line) {
                    destroyPlot();
                    return;
                }

                const data = [panel.chart.times, line.values];

                if (key === color) {
                    plot.setData(data, true);
                    return;
                }

                destroyPlot();
                key = color;

                plot = new uPlot({
                    width: Math.max(body.clientWidth, 60),
                    height: Math.max(body.clientHeight, 40),
                    legend: { show: false },
                    cursor: { show: false },
                    padding: [38, 0, 0, 0],
                    scales: { x: { time: true, range: timeRange }, y: { range: (self, min, max) => min === max ? [0, (max || 1) * 1.2] : [min - (max - min) * 0.2, max + (max - min) * 0.1] } },
                    axes: [{ show: false }, { show: false }],
                    series: [{}, { stroke: color, width: 1.5, points: { show: loneSample, size: 7 }, paths: uPlot.paths.spline(), fill: self => gradient(self, color) }],
                }, data, body);
            },
            resize(width, height) {
                plot?.setSize({ width, height });
            },
            destroy: destroyPlot,
        };
    }

    // ---- Gauges and donuts

    const SVG = "http://www.w3.org/2000/svg";

    function svgElement(name, attributes) {
        const element = document.createElementNS(SVG, name);

        for (const [key, value] of Object.entries(attributes)) {
            element.setAttribute(key, value);
        }

        return element;
    }

    function arcPath(radius, centreY, from, to) {
        const point = angle => `${50 + radius * Math.cos(angle)} ${centreY + radius * Math.sin(angle)}`;
        return `M ${point(from)} A ${radius} ${radius} 0 ${to - from > Math.PI ? 1 : 0} 1 ${point(to)}`;
    }

    function gaugeView(body) {
        const svg = svgElement("svg", { viewBox: "0 0 100 92", width: "100%", height: "100%" });
        body.appendChild(svg);

        const start = Math.PI * 0.75;
        const sweep = Math.PI * 1.5;
        const centre = 54;

        function arc(radius, from, to, color, width) {
            if (to > from) {
                svg.appendChild(svgElement("path", { d: arcPath(radius, centre, from, to), fill: "none", stroke: color, "stroke-width": width }));
            }
        }

        // What the gauge was last drawn from, so a refresh that says the same thing leaves it alone.
        let drawnFor = null;

        return {
            update(panel) {
                const signature = `${panel.minimum}|${panel.maximum}|${panel.value}|${panel.unit}|${panel.decimals}|${panel.bands.map(band => `${band.limit}:${band.color}`).join(",")}`;

                if (signature === drawnFor) {
                    return;
                }

                drawnFor = signature;

                const span = panel.maximum - panel.minimum;
                const at = value => start + sweep * (Math.min(Math.max(value, panel.minimum), panel.maximum) - panel.minimum) / span;
                const known = panel.value !== null && panel.value !== undefined;
                const color = bandColor(panel.bands, panel.value);
                let from = start;

                svg.textContent = "";

                for (const band of panel.bands) {
                    const to = at(band.limit);
                    arc(44, from, to, colorOf(band.color), 2);
                    from = to;
                }

                arc(36, start, start + sweep, "#2a2d33", 10);

                if (known) {
                    arc(36, start, at(panel.value), color, 10);
                }

                const text = svgElement("text", { x: 50, y: 60, fill: color, "font-size": 14, "font-weight": 500, "text-anchor": "middle" });
                text.textContent = withUnit(panel.value, panel.unit, panel.decimals);
                svg.appendChild(text);
            },
            resize() {},
            destroy() {},
        };
    }

    function donutView(body, legend) {
        const svg = svgElement("svg", { viewBox: "0 0 100 100", width: "100%", height: "100%" });
        body.appendChild(svg);

        // Each slice keeps its path from one refresh to the next, so the one under the pointer is not swapped for a new one, which
        // would never see the pointer leave and so would leave the tip showing.
        const slots = [];
        let hovering = null;
        let legendHtml = null;

        function slotFor(index) {
            let slot = slots[index];

            if (!slot) {
                const path = svgElement("path", { fill: "none", "stroke-width": 15 });
                slot = { path, d: "", stroke: "", tip: "" };

                path.addEventListener("mousemove", () => {
                    hovering = slot;
                    showTip(slot.tip);
                });
                path.addEventListener("mouseleave", () => {
                    hovering = null;
                    hideTip();
                });
                svg.appendChild(path);
                slots[index] = slot;
            }

            return slot;
        }

        return {
            update(panel) {
                const slices = panel.slices ?? [];
                const total = slices.reduce((sum, slice) => sum + slice.value, 0);
                let at = -Math.PI / 2;

                setEmpty(body, total === 0);

                slices.forEach((slice, index) => {
                    const slot = slotFor(index);
                    const to = at + (slice.value / total) * Math.PI * 1.999;
                    const d = arcPath(34, 50, at + 0.012, to - 0.012);
                    const stroke = colorOf(slice.color);

                    if (d !== slot.d) {
                        slot.path.setAttribute("d", d);
                        slot.d = d;
                    }

                    if (stroke !== slot.stroke) {
                        slot.path.setAttribute("stroke", stroke);
                        slot.stroke = stroke;
                    }

                    slot.tip = `<div><span>${escape(`${slice.name}: ${withUnit(slice.value, panel.unit, panel.decimals)}`)}</span></div>`;
                    at = to;
                });

                while (slots.length > slices.length) {
                    const slot = slots.pop();

                    if (hovering === slot) {
                        hovering = null;
                        hideTip();
                    }

                    slot.path.remove();
                }

                const html = "<table><tr><th>Name</th><th>Value</th><th>Percent</th></tr>"
                    + slices.map(slice => `<tr><td title="${escape(slice.name)}"><i data-fill="${escape(colorOf(slice.color))}"></i>${escape(slice.name)}</td>`
                        + `<td>${escape(withUnit(slice.value, panel.unit, panel.decimals))}</td><td>${escape(number(slice.value / total * 100, 1))}%</td></tr>`).join("")
                    + "</table>";

                legend.style.height = "auto";

                if (html !== legendHtml) {
                    legend.innerHTML = html;
                    paint(legend);
                    legendHtml = html;
                }
            },
            resize() {},
            destroy() {},
        };
    }

    // ---- Canvas panels

    function canvasFor(body) {
        const canvas = document.createElement("canvas");
        const context = canvas.getContext("2d");
        let offscreen = null;
        let offscreenContext = null;
        body.appendChild(canvas);

        return {
            canvas,
            context,
            size(width, height) {
                const ratio = devicePixelRatio;
                const wide = Math.round(width * ratio);
                const tall = Math.round(height * ratio);

                // Setting the size clears the canvas and drops its state, and costs a new backing store, so it is only set
                // when it changed. Otherwise a redraw on every pointer move would allocate one each time.
                if (canvas.width !== wide || canvas.height !== tall) {
                    canvas.width = wide;
                    canvas.height = tall;
                    canvas.style.width = `${width}px`;
                    canvas.style.height = `${height}px`;
                }

                context.setTransform(ratio, 0, 0, ratio, 0, 0);
                context.clearRect(0, 0, width, height);
                context.font = AXIS_FONT;
                context.textBaseline = "middle";
            },
            // What doesn't change while the pointer moves is drawn once into a second canvas of the same size, which is then copied
            // over in one step each time. It comes back cleared and set up like the canvas itself, ready to draw on.
            layer(width, height) {
                const ratio = devicePixelRatio;
                const wide = Math.round(width * ratio);
                const tall = Math.round(height * ratio);

                if (!offscreen) {
                    offscreen = document.createElement("canvas");
                    offscreenContext = offscreen.getContext("2d");
                }

                if (offscreen.width !== wide || offscreen.height !== tall) {
                    offscreen.width = wide;
                    offscreen.height = tall;
                }

                offscreenContext.setTransform(ratio, 0, 0, ratio, 0, 0);
                offscreenContext.clearRect(0, 0, width, height);
                offscreenContext.font = AXIS_FONT;
                offscreenContext.textBaseline = "middle";
                return offscreenContext;
            },
            // Copies that second canvas over the first, pixel for pixel, whatever the first's own scale is.
            show() {
                const ratio = devicePixelRatio;

                context.setTransform(1, 0, 0, 1, 0, 0);
                context.drawImage(offscreen, 0, 0);
                context.setTransform(ratio, 0, 0, ratio, 0, 0);
            },
        };
    }

    // One colour, from dark to bright, so darker always means less and the scale needs no key to read. Zero starts at a dim
    // shade of that colour that stands clear of the panel, so a measured zero never looks like a cell with nothing recorded.
    const STOPS = [[0, [84, 54, 26]], [1, [255, 152, 48]]];

    const SHADES = Array.from({ length: 64 }, (_, index) => {
        const value = index / 63;
        let stop = 0;

        while (stop < STOPS.length - 2 && value > STOPS[stop + 1][0]) {
            stop++;
        }

        const [low, from] = STOPS[stop];
        const [high, to] = STOPS[stop + 1];
        const share = (value - low) / (high - low);
        return `rgb(${from.map((part, i) => Math.round(part + (to[i] - part) * share)).join(",")})`;
    });

    // Drag across a heatmap to zoom the whole board to that stretch, the same as on a time chart. Click a row, or its name,
    // to show only that row, drawn as a line above its cells. Click again, or press Escape, to show every row.
    const FOCUS_BAND = 26;
    const ROW_TEXT = "#ccccdc";

    // A canvas's label changes as the keyboard moves over it, and a changed label isn't read out by itself, so what it
    // says is also put in a status that is on the page from the start and read when its text changes.
    const announcer = document.createElement("div");
    announcer.className = "board-visually-hidden";
    announcer.setAttribute("role", "status");
    (document.body ?? document.documentElement).appendChild(announcer);

    function announce(text) {
        announcer.textContent = text;
    }

    function heatView(element, body) {
        const surface = canvasFor(body);
        const { canvas, context } = surface;
        let panel = null;
        let width = 0;
        let height = 0;
        let area = null;
        let focus = null;
        let hover = null;
        let drag = null;
        let dragged = false;
        let frame = 0;

        canvas.tabIndex = 0;
        canvas.setAttribute("role", "application");
        const heatHint = "Heatmap. Up and down choose a row, Enter shows only that row, Escape shows every row. Drag with the mouse to zoom the whole board, or use the Range list.";
        canvas.setAttribute("aria-label", heatHint);

        // What the pointer's tooltip says, said by the canvas's label when a row is chosen from the keyboard.
        function describeRow(heat, row) {
            let latest = null;

            for (let column = heat.columns - 1; column >= 0 && latest === null; column--) {
                latest = heat.values[row * heat.columns + column];
            }

            const value = latest === null ? "nothing recorded" : `latest ${withUnit(latest, panel.unit, panel.decimals)}`;
            return `${heat.names[row]}, ${value}. ${focus === null ? "Enter shows only this row." : "Enter shows every row."} ${heatHint}`;
        }

        // Names repeat (two servers can share one), so a focused row is its place in the list and its name together, and it
        // only counts while both still agree or the name is unique.
        function focusedRow(heat) {
            if (focus === null) {
                return -1;
            }

            if (heat.names[focus.row] === focus.name) {
                return focus.row;
            }

            const first = heat.names.indexOf(focus.name);
            return first >= 0 && heat.names.lastIndexOf(focus.name) === first ? first : -1;
        }

        // Drawing waits for the next frame, so a burst of pointer moves draws once.
        function redraw() {
            if (frame === 0) {
                frame = requestAnimationFrame(() => {
                    frame = 0;
                    draw();
                });
            }
        }

        // The rows on show, kept until the data or the chosen row changes, because the pointer asks on every move.
        let shownFor = null;
        let shownFocus = null;
        let shownList = [];

        function shownRows(heat) {
            if (shownFor !== heat || shownFocus !== focus) {
                const only = focusedRow(heat);
                shownList = only < 0 ? heat.names.map((name, index) => index) : [only];
                shownFor = heat;
                shownFocus = focus;
            }

            return shownList;
        }

        function rowBox(heat, position, shownCount, bounds) {
            if (focus !== null && shownCount === 1) {
                return { y: bounds.bottom - FOCUS_BAND, h: FOCUS_BAND };
            }

            const rows = heat.names.length;
            const cellHeight = (bounds.bottom - bounds.top) / rows;
            return { y: bounds.top + position * cellHeight, h: cellHeight };
        }

        // One row drawn as a line above its cells. The points are worked out once into these lists, which are reused.
        let lineX = new Float64Array(0);
        let lineY = new Float64Array(0);

        function drawLine(ctx, heat, row, bounds) {
            const columns = heat.columns;
            const cellWidth = (bounds.right - bounds.left) / columns;
            const base = bounds.bottom - FOCUS_BAND - 8;
            const room = base - bounds.top - 14;
            let peak = 0;

            for (let column = 0; column < columns; column++) {
                peak = Math.max(peak, heat.values[row * columns + column] ?? 0);
            }

            if (lineX.length < columns) {
                lineX = new Float64Array(columns);
                lineY = new Float64Array(columns);
            }

            for (let column = 0; column < columns; column++) {
                lineX[column] = bounds.left + (column + 0.5) * cellWidth;
                lineY[column] = base - (peak > 0 ? (heat.values[row * columns + column] / peak) * room : 0);
            }

            ctx.strokeStyle = SHADES[63];
            ctx.fillStyle = SHADES[40];
            ctx.lineWidth = 1.5;
            ctx.globalAlpha = 0.35;

            // A run is the columns from first to last, with a value in each. It's filled once it has more than one.
            const flush = (first, last) => {
                if (first >= 0 && last > first) {
                    ctx.beginPath();
                    ctx.moveTo(lineX[first], base);

                    for (let column = first; column <= last; column++) {
                        ctx.lineTo(lineX[column], lineY[column]);
                    }

                    ctx.lineTo(lineX[last], base);
                    ctx.fill();
                }
            };

            let first = -1;

            for (let column = 0; column < columns; column++) {
                if (heat.values[row * columns + column] === null) {
                    flush(first, column - 1);
                    first = -1;
                } else if (first < 0) {
                    first = column;
                }
            }

            flush(first, columns - 1);
            ctx.globalAlpha = 1;

            ctx.beginPath();
            let pen = false;

            for (let column = 0; column < columns; column++) {
                if (heat.values[row * columns + column] === null) {
                    pen = false;
                    continue;
                }

                if (pen) {
                    ctx.lineTo(lineX[column], lineY[column]);
                } else {
                    ctx.moveTo(lineX[column], lineY[column]);
                    pen = true;
                }
            }

            ctx.stroke();
            ctx.lineWidth = 1;
            ctx.fillStyle = AXIS_TEXT;
            ctx.textAlign = "left";
            ctx.fillText(`Peak ${withUnit(peak, panel.unit, panel.decimals)}`, bounds.left + 4, bounds.top + 6);
        }

        // Everything that stays put while the pointer moves: the cells, the line of a chosen row, the time and value scales.
        // It is drawn into the second canvas once for each new set of data, size or chosen row, and copied over after that.
        let kept = null;

        function buildLayer(heat, shown, single) {
            const ctx = surface.layer(width, height);
            ctx.textAlign = "right";

            // The widest name sets how much room the names take, and that is only measured here.
            let longest = -Infinity;

            for (const row of shown) {
                longest = Math.max(longest, ctx.measureText(heat.names[row]).width);
            }

            const left = Math.min(Math.ceil(longest) + 12, width * 0.3);
            const bounds = { left, top: single ? 24 : 6, right: width - 60, bottom: height - 24 };
            const columns = heat.columns;
            const cellWidth = (bounds.right - bounds.left) / columns;
            const scale = heat.maximum > 0 ? heat.maximum : 1;
            const boxes = shown.map((row, position) => rowBox(heat, position, shown.length, bounds));

            shown.forEach((row, position) => {
                const { y, h } = boxes[position];
                const tall = Math.max(h - 1, 1);
                let last = -1;

                for (let column = 0; column < columns; column++) {
                    const value = heat.values[row * columns + column];

                    if (value !== null) {
                        // Square root, so one huge spike doesn't turn everything else the same colour.
                        const shade = Math.round(Math.sqrt(value / scale) * 63);

                        if (shade !== last) {
                            ctx.fillStyle = SHADES[shade];
                            last = shade;
                        }

                        ctx.fillRect(bounds.left + column * cellWidth, y, cellWidth + 0.6, tall);
                    }
                }
            });

            if (single) {
                drawLine(ctx, heat, shown[0], bounds);
                ctx.fillStyle = AXIS_TEXT;
                ctx.textAlign = "left";
                ctx.fillText("Click, or press Escape, to show every row", bounds.left, 10);
            }

            const ticks = Math.max(2, Math.min(7, Math.floor((bounds.right - bounds.left) / 120)));
            const span = heat.step * columns;
            const showDate = span > 86400;

            ctx.fillStyle = AXIS_TEXT;
            ctx.textAlign = "center";

            for (let tick = 0; tick < ticks; tick++) {
                const share = (tick + 0.5) / ticks;
                const label = showDate ? when(heat.start + share * span, false) : clock(new Date((heat.start + share * span) * 1000));

                ctx.fillText(label, bounds.left + share * (bounds.right - bounds.left), height - 10);
            }

            for (let shade = 0; shade < 64; shade++) {
                ctx.fillStyle = SHADES[63 - shade];
                ctx.fillRect(width - 52, bounds.top + (shade / 64) * (bounds.bottom - bounds.top), 10, (bounds.bottom - bounds.top) / 64 + 1);
            }

            ctx.fillStyle = AXIS_TEXT;
            ctx.textAlign = "left";
            ctx.fillText(axisNumber(heat.maximum), width - 38, bounds.top + 6);
            ctx.fillText(axisNumber(heat.maximum / 4), width - 38, (bounds.top + bounds.bottom) / 2);
            ctx.fillText("0", width - 38, bounds.bottom - 6);

            kept = { heat, panel, shown, width, height, ratio: devicePixelRatio, bounds, boxes };
        }

        function draw() {
            const heat = panel?.heat;

            if (!heat || width < 80 || height < 60) {
                return;
            }

            surface.size(width, height);

            const shown = shownRows(heat);

            if (!kept || kept.heat !== heat || kept.panel !== panel || kept.shown !== shown || kept.width !== width
                || kept.height !== height || kept.ratio !== devicePixelRatio) {
                buildLayer(heat, shown, focus !== null && shown.length === 1);
            }

            area = kept.bounds;
            surface.show();

            // What moves with the pointer is drawn over that: the outline of the cell under it and the names of the rows.
            const columns = heat.columns;
            const cellWidth = (area.right - area.left) / columns;

            shown.forEach((row, position) => {
                const { y, h } = kept.boxes[position];
                const hovered = hover?.row === row;

                if (hovered && hover.column >= 0) {
                    context.strokeStyle = "#ffffff";
                    context.strokeRect(area.left + hover.column * cellWidth + 0.5, y + 0.5, Math.max(cellWidth - 1, 1), Math.max(h - 2, 1));
                }

                context.fillStyle = hovered ? "#ffffff" : ROW_TEXT;
                context.textAlign = "right";
                context.fillText(heat.names[row], area.left - 6, y + h / 2, area.left - 8);
            });

            if (drag && Math.abs(drag.to - drag.from) >= LEAST_ZOOM_PIXELS) {
                context.fillStyle = "rgba(255,255,255,0.14)";
                context.fillRect(Math.min(drag.from, drag.to), area.top, Math.abs(drag.to - drag.from), area.bottom - area.top);
            }
        }

        // Which row and column a point on the canvas is over. A column of -1 is the row's name.
        function hitAt(x, y) {
            const heat = panel?.heat;

            if (!heat || !area || y < area.top || y >= area.bottom || x < 0 || x >= area.right) {
                return null;
            }

            const shown = shownRows(heat);
            const position = shown.length === 1 ? 0 : Math.floor((y - area.top) / ((area.bottom - area.top) / shown.length));
            const row = shown[position];

            if (row === undefined) {
                return null;
            }

            if (x < area.left) {
                return { row, column: -1 };
            }

            return { row, column: Math.min(Math.floor((x - area.left) / ((area.right - area.left) / heat.columns)), heat.columns - 1) };
        }

        function local(event) {
            const box = canvas.getBoundingClientRect();
            return { x: event.clientX - box.left, y: event.clientY - box.top };
        }

        function timeAt(heat, x) {
            const share = Math.min(Math.max((x - area.left) / (area.right - area.left), 0), 1);
            return heat.start + share * heat.step * heat.columns;
        }

        function move(event) {
            const heat = panel?.heat;

            if (!heat || !area) {
                return;
            }

            if (drag) {
                return;
            }

            const { x, y } = local(event);
            const next = hitAt(x, y);

            if (hover?.row !== next?.row || hover?.column !== next?.column) {
                hover = next;
                redraw();
            }

            if (!next) {
                hideTip();
                canvas.style.cursor = "";
                return;
            }

            canvas.style.cursor = next.column < 0 ? "pointer" : "crosshair";

            if (next.column < 0) {
                showTip(`<b>${escape(heat.names[next.row])}</b><p>${focus === null ? "Click to show only this row." : "Click to show every row."}</p>`);
                return;
            }

            const value = heat.values[next.row * heat.columns + next.column];
            showTip(`<b>${escape(heat.names[next.row])}</b>${tipRow("transparent", when(heat.start + next.column * heat.step), value === null ? "Not recorded" : withUnit(value, panel.unit, panel.decimals))}`
                + "<p>Drag to zoom. Click to show only this row.</p>");
        }

        // While a drag is on, the window follows the pointer, so letting go beyond the canvas still zooms to its edge.
        function track(event) {
            if (!drag || !area) {
                return;
            }

            drag.to = Math.min(Math.max(local(event).x, area.left), area.right);
            hideTip();
            redraw();
        }

        function release() {
            window.removeEventListener("mouseup", release);
            window.removeEventListener("mousemove", track);

            if (!drag) {
                return;
            }

            const heat = panel?.heat;
            const wide = Math.abs(drag.to - drag.from) >= LEAST_ZOOM_PIXELS;
            const from = drag.from;
            const to = drag.to;

            drag = null;

            if (!wide || !heat || !area) {
                draw();
                return;
            }

            // The click that follows a drag isn't a click on a row.
            dragged = true;

            const start = timeAt(heat, Math.min(from, to));
            const end = timeAt(heat, Math.max(from, to));

            draw();

            if (end - start >= heat.step) {
                zoom(start, end);
            }
        }

        canvas.addEventListener("mousedown", event => {
            if (event.button !== 0 || !area) {
                return;
            }

            const { x, y } = local(event);

            dragged = false;

            if (x >= area.left && x < area.right && y >= area.top && y < area.bottom) {
                drag = { from: x, to: x };
                hover = null;
                window.addEventListener("mouseup", release);
                window.addEventListener("mousemove", track);
            }
        });
        canvas.addEventListener("click", event => {
            const heat = panel?.heat;

            if (dragged) {
                dragged = false;
                return;
            }

            const { x, y } = local(event);
            const clicked = hitAt(x, y);

            if (clicked && heat) {
                focus = focus === null ? { row: clicked.row, name: heat.names[clicked.row] } : null;
                hover = null;
                hideTip();
                draw();
            }
        });
        canvas.addEventListener("mousemove", move);
        canvas.addEventListener("mouseleave", () => {
            hideTip();

            if (hover) {
                hover = null;
                redraw();
            }
        });
        canvas.addEventListener("dblclick", resetZoom);
        canvas.addEventListener("keydown", event => {
            const heat = panel?.heat;

            if (!heat) {
                return;
            }

            if (event.key === "Escape" && focus !== null) {
                focus = null;
                canvas.setAttribute("aria-label", heatHint);
                announce("Showing every row.");
                redraw();
            } else if (event.key === "ArrowDown" || event.key === "ArrowUp") {
                // Up and down walk the rows on show, standing in for the pointer, and Enter picks one.
                const rows = shownRows(heat);
                const step = event.key === "ArrowDown" ? 1 : -1;
                const at = hover ? rows.indexOf(hover.row) : -1;
                const next = at < 0 ? (step > 0 ? 0 : rows.length - 1) : Math.min(Math.max(at + step, 0), rows.length - 1);

                event.preventDefault();
                hover = { row: rows[next], column: -1 };
                const said = describeRow(heat, rows[next]);
                canvas.setAttribute("aria-label", said);
                announce(said.replace(heatHint, "").trim());
                redraw();
            } else if ((event.key === "Enter" || event.key === " ") && hover) {
                event.preventDefault();
                focus = focus === null ? { row: hover.row, name: heat.names[hover.row] } : null;
                const saying = focus === null ? "Showing every row." : `Showing only ${heat.names[hover.row]}. Enter or Escape shows every row.`;
                canvas.setAttribute("aria-label", focus === null ? heatHint : `${saying} ${heatHint}`);
                announce(saying);
                redraw();
            }
        });

        return {
            update(next) {
                panel = next;
                setEmpty(body, !next.heat);

                if (focus !== null && (!next.heat || focusedRow(next.heat) < 0)) {
                    focus = null;
                }

                if (hover !== null && (!next.heat || hover.row >= next.heat.names.length)) {
                    hover = null;
                }

                // Rows shouldn't stretch when there are few of them.
                const rows = next.heat?.names.length ?? 0;
                element.style.minHeight = `${rows === 0 ? 150 : Math.max(150, Math.min(next.height + 60, rows * 19 + 62))}px`;
                draw();
            },
            resize(nextWidth, nextHeight) {
                width = nextWidth;
                height = nextHeight;
                draw();
            },
            destroy() {
                window.removeEventListener("mouseup", release);
                window.removeEventListener("mousemove", track);
                cancelAnimationFrame(frame);
                frame = 0;
            },
        };
    }

    // Squarified, which keeps boxes close to square and so readable.
    function squarify(nodes, box) {
        const total = nodes.reduce((sum, node) => sum + node.value, 0);

        if (total <= 0 || box.w <= 0 || box.h <= 0) {
            return [];
        }

        const scale = (box.w * box.h) / total;
        const items = [...nodes].sort((a, b) => b.value - a.value).map(node => ({ node, area: node.value * scale }));
        const placed = [];
        let { x, y, w, h } = box;

        while (items.length > 0) {
            const side = Math.min(w, h);
            const row = [];
            let sum = 0;
            let worst = Infinity;
            let smallest = Infinity;
            let biggest = -Infinity;

            while (items.length > 0) {
                const area = items[0].area;
                const nextSum = sum + area;
                const low = Math.min(area, smallest);
                const high = Math.max(area, biggest);
                const nextWorst = Math.max((side * side * high) / (nextSum * nextSum), (nextSum * nextSum) / (side * side * low));

                if (row.length > 0 && nextWorst > worst) {
                    break;
                }

                row.push(items.shift());
                sum = nextSum;
                worst = nextWorst;
                smallest = low;
                biggest = high;
            }

            const thickness = sum / side;
            let along = 0;

            for (const item of row) {
                const length = item.area / thickness;
                placed.push(w >= h
                    ? { node: item.node, x, y: y + along, w: thickness, h: length }
                    : { node: item.node, x: x + along, y, w: length, h: thickness });
                along += length;
            }

            if (w >= h) {
                x += thickness;
                w -= thickness;
            } else {
                y += thickness;
                h -= thickness;
            }
        }

        return placed;
    }

    // Click a box that holds parts, such as a mod, to open it so its parts fill the panel. The names along the top, or Escape,
    // go back up. Boxes without parts have nothing to open.
    const CRUMB_HEIGHT = 22;

    function treeView(body) {
        const surface = canvasFor(body);
        const { canvas, context } = surface;
        let panel = null;
        let width = 0;
        let height = 0;
        let leaves = [];
        let groups = [];
        let crumbs = [];
        let tops = [];
        let path = [];
        let hover = null;
        const hint = "Treemap. Arrow keys move between boxes, Enter opens one that has parts, Escape goes back up. Clicking works too.";

        canvas.tabIndex = 0;
        canvas.setAttribute("role", "application");
        canvas.setAttribute("aria-label", hint);

        // The boxes on show: the top ones, or the parts of what's been opened. Names repeat (two servers can share one), so each
        // step is a place in the list and a name together. It follows the name if the order changed and the name is unique, and
        // closes back to what's left if the box has gone.
        function level() {
            let nodes = panel?.tree ?? [];
            const kept = [];

            for (const step of path) {
                let next = nodes[step.index]?.name === step.name ? nodes[step.index] : null;

                if (!next) {
                    const same = nodes.filter(node => node.name === step.name);
                    next = same.length === 1 ? same[0] : null;
                }

                if (!next || next.children.length === 0) {
                    break;
                }

                kept.push({ index: nodes.indexOf(next), name: next.name });
                nodes = next.children;
            }

            path = kept;
            return nodes;
        }

        // What the boxes were last worked out and painted for. Hovering changes none of it, so a move over the boxes only
        // copies the painted boxes over and draws the outline. New data, a new size or a step in or out of a box works it out again.
        let stale = true;
        let ready = false;
        let total = 0;
        let drawnRatio = 0;

        function label(ctx, box, node) {
            if (box.w > 52 && box.h > 30) {
                ctx.fillStyle = "#10131a";
                ctx.fillText(node.name, box.x + 4, box.y + 10, box.w - 8);
                ctx.fillText(withUnit(node.value, panel.unit, panel.decimals), box.x + 4, box.y + 24, box.w - 8);
            } else if (box.w > 40 && box.h > 14) {
                ctx.fillStyle = "#10131a";
                ctx.fillText(node.name, box.x + 3, box.y + box.h / 2, box.w - 6);
            }
        }

        function drawCrumbs(ctx) {
            crumbs = [];

            if (path.length === 0) {
                return 0;
            }

            const names = ["All", ...path.map(step => step.name)];
            let x = 4;

            ctx.textAlign = "left";

            names.forEach((name, depth) => {
                const last = depth === names.length - 1;
                const text = last ? name : `${name}  ›`;
                const size = ctx.measureText(text).width;

                ctx.fillStyle = last ? "#d8d9da" : "#6ea6ff";
                ctx.fillText(text, x, CRUMB_HEIGHT / 2, Math.max(width - x - 4, 1));
                crumbs.push({ x, w: size + 8, depth });
                x += size + 8;
            });

            return CRUMB_HEIGHT;
        }

        function build() {
            const nodes = level();

            leaves = [];
            groups = [];
            crumbs = [];
            tops = [];
            ready = false;
            stale = false;
            total = nodes.reduce((sum, item) => sum + item.value, 0);

            if (nodes.length === 0 || width < 40 || height < 40) {
                return;
            }

            const ctx = surface.layer(width, height);
            drawnRatio = devicePixelRatio;
            ctx.textAlign = "left";

            const top = drawCrumbs(ctx);

            for (const placed of squarify(nodes, { x: 1, y: top + 1, w: width - 2, h: height - top - 2 })) {
                const group = { ...placed, index: nodes.indexOf(placed.node) };
                const color = colorOf(group.node.color);

                tops.push(group);

                if (group.node.children.length === 0) {
                    ctx.fillStyle = color;
                    ctx.fillRect(group.x, group.y, Math.max(group.w - 2, 0.5), Math.max(group.h - 2, 0.5));
                    leaves.push({ ...group, group: null, open: null, openIndex: -1, top: group.index });
                    label(ctx, group, group.node);
                    continue;
                }

                const header = group.h > 34 ? 18 : 0;

                ctx.fillStyle = "#22252b";
                ctx.fillRect(group.x, group.y, Math.max(group.w - 2, 0.5), Math.max(group.h - 2, 0.5));
                groups.push(group);

                if (header > 0) {
                    ctx.fillStyle = "#d8d9da";
                    ctx.fillText(`${group.node.name}  ${withUnit(group.node.value, panel.unit, panel.decimals)}`, group.x + 4, group.y + 9, Math.max(group.w - 10, 1));
                }

                const inner = { x: group.x + 1, y: group.y + header + 1, w: Math.max(group.w - 4, 1), h: Math.max(group.h - header - 4, 1) };
                const count = group.node.children.length;

                squarify(group.node.children, inner).forEach((leaf, index) => {
                    ctx.globalAlpha = 1 - (index / count) * 0.55;
                    ctx.fillStyle = color;
                    ctx.fillRect(leaf.x, leaf.y, Math.max(leaf.w - 1, 0.5), Math.max(leaf.h - 1, 0.5));
                    ctx.globalAlpha = 1;
                    leaves.push({ ...leaf, group: group.node.name, open: group.node, openIndex: group.index, top: group.index });
                    label(ctx, leaf, leaf.node);
                });
            }

            ready = true;
        }

        function draw() {
            if (stale || (ready && drawnRatio !== devicePixelRatio)) {
                build();
            }

            if (!ready) {
                return;
            }

            surface.size(width, height);
            surface.show();

            if (hover) {
                const box = leaves.find(item => item.top === hover.top && item.group === hover.group && item.node.name === hover.name)
                    ?? groups.find(item => hover.group === null && item.index === hover.top);

                if (box) {
                    context.strokeStyle = "#ffffff";
                    context.strokeRect(box.x + 0.5, box.y + 0.5, Math.max(box.w - 2, 1), Math.max(box.h - 2, 1));
                }
            }
        }

        // Works the boxes out again, for when the data, the size or the box that is open has changed.
        function relayout() {
            stale = true;
            draw();
        }

        function local(event) {
            const box = canvas.getBoundingClientRect();
            return { x: event.clientX - box.left, y: event.clientY - box.top };
        }

        function inside(item, x, y) {
            return x >= item.x && x < item.x + item.w && y >= item.y && y < item.y + item.h;
        }

        // What's under a point: a part (which opens the box it belongs to), a box's own header or edge, or a name along the top.
        function hitAt(x, y) {
            const crumb = crumbs.find(item => x >= item.x && x < item.x + item.w && y < CRUMB_HEIGHT);

            if (crumb) {
                return { crumb };
            }

            const leaf = leaves.find(item => inside(item, x, y));

            if (leaf) {
                return { node: leaf.node, group: leaf.group, open: leaf.open, openIndex: leaf.openIndex, top: leaf.top };
            }

            const group = groups.find(item => inside(item, x, y));
            return group ? { node: group.node, group: null, open: group.node, openIndex: group.index, top: group.index } : null;
        }

        // A box's share is of the boxes on show, which were added up when they were laid out.
        function share(node) {
            return total > 0 ? ` (${number(node.value / total * 100, 1)}%)` : "";
        }

        function up(depth) {
            path = path.slice(0, depth);
            hover = null;
            hideTip();
            relayout();
        }

        canvas.addEventListener("mousemove", event => {
            const { x, y } = local(event);
            const hit = hitAt(x, y);
            const key = hit?.node ? { group: hit.group, name: hit.node.name, top: hit.top } : null;

            canvas.style.cursor = hit?.crumb || hit?.open ? "pointer" : "default";

            if (hover?.name !== key?.name || hover?.group !== key?.group || hover?.top !== key?.top) {
                hover = key;
                draw();
            }

            if (!hit) {
                hideTip();
                return;
            }

            if (hit.crumb) {
                showTip(`<p>${hit.crumb.depth === 0 ? "Back to every box." : "Back up to here."}</p>`);
                return;
            }

            const value = withUnit(hit.node.value, panel.unit, panel.decimals) + share(hit.node);
            showTip((hit.group ? `<b>${escape(hit.group)}</b>` : "") + tipRow(colorOf(hit.node.color), hit.node.name, value)
                + (hit.open ? `<p>Click to open ${escape(hit.open.name)}.</p>` : ""));
        });
        canvas.addEventListener("mouseleave", () => {
            hideTip();

            if (hover) {
                hover = null;
                draw();
            }
        });
        canvas.addEventListener("click", event => {
            const { x, y } = local(event);
            const hit = hitAt(x, y);

            if (hit?.crumb) {
                up(hit.crumb.depth);
            } else if (hit?.open) {
                path = [...path, { index: hit.openIndex, name: hit.open.name }];
                hover = null;
                hideTip();
                relayout();
            }
        });
        canvas.addEventListener("keydown", event => {
            if (event.key === "Escape" || event.key === "Backspace") {
                if (path.length > 0) {
                    event.preventDefault();
                    up(path.length - 1);
                }

                return;
            }

            if (tops.length === 0) {
                return;
            }

            if (event.key === "ArrowRight" || event.key === "ArrowDown" || event.key === "ArrowLeft" || event.key === "ArrowUp") {
                // The arrow keys walk the boxes on show, biggest first, standing in for the pointer.
                const step = event.key === "ArrowRight" || event.key === "ArrowDown" ? 1 : -1;
                const at = hover ? tops.findIndex(item => item.index === hover.top) : -1;
                const next = tops[at < 0 ? (step > 0 ? 0 : tops.length - 1) : (at + step + tops.length) % tops.length];

                event.preventDefault();
                hover = { group: null, name: next.node.name, top: next.index };
                const said = `${next.node.name}, ${withUnit(next.node.value, panel.unit, panel.decimals)}${next.node.children.length > 0 ? ", has parts. Enter opens it." : ""}.`;
                canvas.setAttribute("aria-label", `${said} ${hint}`);
                announce(said);
                draw();
            } else if ((event.key === "Enter" || event.key === " ") && hover) {
                const item = tops.find(box => box.index === hover.top);

                if (item && item.node.children.length > 0) {
                    event.preventDefault();
                    path = [...path, { index: item.index, name: item.node.name }];
                    hover = null;
                    canvas.setAttribute("aria-label", hint);
                    relayout();
                }
            }
        });

        return {
            update(next) {
                panel = next;
                setEmpty(body, (next.tree ?? []).length === 0);
                relayout();
            },
            resize(nextWidth, nextHeight) {
                width = nextWidth;
                height = nextHeight;
                relayout();
            },
            destroy() {},
        };
    }

    // ---- Tables

    function tableView(element, body) {
        const table = document.createElement("table");
        table.className = "board-table";
        body.appendChild(table);

        function cell(item) {
            const color = item.color ? ` data-ink="${escape(colorOf(item.color))}"` : "";

            if (item.server) {
                return `<td><a href="${escape(linkTo(item.server))}" target="_blank" rel="noopener">${escape(item.text)}</a></td>`;
            }

            return `<td${color}>${escape(item.time ? when(item.time) : item.text)}</td>`;
        }

        let shown = "";

        return {
            update(panel) {
                const markup = `<thead><tr>${panel.table.columns.map(name => `<th>${escape(name)}</th>`).join("")}</tr></thead>`
                    + `<tbody>${panel.table.rows.map(row => `<tr>${row.map(cell).join("")}</tr>`).join("")}</tbody>`;

                // The same table again is left as it is, so a link being tabbed to or a word being selected isn't lost every refresh.
                if (markup === shown) {
                    return;
                }

                shown = markup;
                table.innerHTML = markup;
                paint(table);
            },
            resize() {},
            destroy() {},
        };
    }

    // ---- The page around the panels

    function setEmpty(body, empty) {
        let note = body.querySelector(".empty");

        if (empty && !note) {
            note = document.createElement("div");
            note.className = "empty";
            note.textContent = "No data in this range";
            body.appendChild(note);
        } else if (!empty && note) {
            note.remove();
        }
    }

    function linkTo(server) {
        const params = new URLSearchParams({ server, minutes: state.minutes });
        return `${location.pathname}?${params}`;
    }

    const bar = document.createElement("header");
    bar.className = "bar";
    bar.innerHTML = `
        <h1 id="title">Monitor</h1>
        <label id="serverPicker" hidden>Server <select id="server"></select></label>
        <span class="spacer"></span>
        <span id="note" role="status"></span>
        <button type="button" id="reset" hidden>Reset zoom</button>
        <label>Range <select id="range"></select></label>
        <label title="Turn off to hold the charts still while you study them."><input type="checkbox" id="live" checked> Live</label>`;
    root.appendChild(bar);

    const content = document.createElement("main");
    root.appendChild(content);

    const titleElement = bar.querySelector("#title");
    const serverPicker = bar.querySelector("#serverPicker");
    const serverSelect = bar.querySelector("#server");
    const rangeSelect = bar.querySelector("#range");
    const liveBox = bar.querySelector("#live");
    const resetButton = bar.querySelector("#reset");
    const note = bar.querySelector("#note");

    const sizes = new ResizeObserver(entries => {
        for (const entry of entries) {
            const view = views.get(entry.target.dataset.panel);
            const { clientWidth, clientHeight } = entry.target;

            if (view && clientWidth > 0 && clientHeight > 0) {
                view.view.resize(clientWidth, clientHeight);
            }
        }
    });

    // A panel far from the screen, or in a section that is folded away, is not drawn again each refresh. The newest answer for it
    // is kept, and drawn when it comes near the screen or its section is opened. Its first draw is made at once, unless its section
    // is folded away, so a panel that is open already has its size and shape by the time anyone scrolls to it.
    const NEAR_PIXELS = 400;

    const nearness = new IntersectionObserver(entries => {
        for (const item of entries) {
            const entry = views.get(item.target.dataset.panel);

            if (entry) {
                entry.near = item.isIntersecting;
                deliver(entry);
            }
        }
    }, { rootMargin: `${NEAR_PIXELS}px 0px` });

    // Draws what is waiting for a panel, if it is somewhere it can be seen.
    function deliver(entry) {
        if (entry.waiting !== null && entry.near && !entry.grid.hidden) {
            const panel = entry.waiting;
            entry.waiting = null;
            entry.drawn = true;
            entry.view.update(panel);
        }
    }

    function refreshPanel(entry, panel) {
        entry.waiting = panel;

        if (entry.grid.hidden || (entry.drawn && !entry.near)) {
            return;
        }

        deliver(entry);
    }

    function sectionFor(title) {
        let section = sections.get(title);

        if (section) {
            return section;
        }

        const element = document.createElement("section");
        const heading = document.createElement("button");
        const grid = document.createElement("div");

        heading.type = "button";
        heading.className = "section-title";
        heading.textContent = title;
        heading.setAttribute("aria-expanded", String(!closed.has(title)));
        grid.className = "grid";
        grid.hidden = closed.has(title);

        heading.addEventListener("click", () => {
            grid.hidden = !grid.hidden;
            heading.setAttribute("aria-expanded", String(!grid.hidden));

            if (grid.hidden) {
                closed.add(title);
            } else {
                closed.delete(title);
            }

            try {
                localStorage.setItem(CLOSED_KEY, JSON.stringify([...closed]));
            } catch {
                // Not saved, so it opens as it was next time.
            }
        });

        element.append(heading, grid);
        content.appendChild(element);
        section = { element, grid };
        sections.set(title, section);
        return section;
    }

    function makeView(panel, element, body, legend) {
        switch (panel.kind) {
            case "stat": return statView(body);
            case "gauge": return gaugeView(body);
            case "donut": return donutView(body, legend);
            case "heatmap": return heatView(element, body);
            case "treemap": return treeView(body);
            case "table": return tableView(element, body);
            default: return timeView(element, body, legend);
        }
    }

    function panelFor(panel, section) {
        const existing = views.get(panel.id);

        if (existing) {
            return existing;
        }

        const element = document.createElement("article");
        const title = document.createElement("div");
        const body = document.createElement("div");
        let legend = null;

        element.className = `panel ${panel.kind}`;
        element.style.setProperty("--span", panel.span);
        element.style.minHeight = `${panel.height}px`;
        title.className = "panel-title";
        title.textContent = panel.title;

        if (panel.hint) {
            title.title = panel.hint;
            title.classList.add("has-hint");
        }

        body.className = "panel-body";
        body.dataset.panel = panel.id;

        // A table can scroll, and a part of the page that scrolls has to be reachable from the keyboard, so it takes the focus and has a name.
        if (panel.kind === "table") {
            body.tabIndex = 0;
            body.setAttribute("role", "region");
            body.setAttribute("aria-label", panel.title);
        }
        element.append(title, body);

        if (panel.kind === "time" || panel.kind === "donut") {
            legend = document.createElement("div");
            legend.className = "legend";
            element.appendChild(legend);
        }

        section.grid.appendChild(element);

        const entry = { element, body, grid: section.grid, view: makeView(panel, element, body, legend), near: true, drawn: false, waiting: null };
        views.set(panel.id, entry);
        sizes.observe(body);
        nearness.observe(body);
        return entry;
    }

    function removeStale(ids, titles) {
        for (const [id, entry] of views) {
            if (!ids.has(id)) {
                entry.view.destroy();
                sizes.unobserve(entry.body);
                nearness.unobserve(entry.body);
                entry.element.remove();
                views.delete(id);
            }
        }

        for (const [title, section] of sections) {
            if (!titles.has(title)) {
                section.element.remove();
                sections.delete(title);
            }
        }
    }

    function fillHeader(board) {
        document.title = `Monitor: ${board.title}`;
        titleElement.textContent = board.title;

        const options = board.servers.map(server => `<option value="${escape(server.id)}">${escape(server.name)}</option>`);

        if (board.servers.length > 1) {
            options.push('<option value="">All servers</option>');
        }

        const html = options.join("");

        if (serverSelect.dataset.html !== html) {
            serverSelect.innerHTML = html;
            serverSelect.dataset.html = html;
        }

        serverSelect.value = board.server;
        serverPicker.hidden = board.servers.length < 2;

        const ranges = RANGES.filter(range => range[1] <= board.retentionMinutes);

        // An address can ask for a length the list doesn't have. It shows as its own entry rather than a blank list.
        if (Number.isFinite(state.minutes) && !ranges.some(range => range[1] === state.minutes)) {
            ranges.push([`${state.minutes} minutes`, state.minutes]);
        }

        const rangeHtml = ranges.map(range => `<option value="${range[1]}">${range[0]}</option>`).join("");

        if (rangeSelect.dataset.html !== rangeHtml) {
            rangeSelect.innerHTML = rangeHtml;
            rangeSelect.dataset.html = rangeHtml;
        }

        rangeSelect.value = state.minutes;
    }

    function drawBoard(board) {
        const ids = new Set();
        const titles = new Set();

        state.markers = board.markers;
        fillHeader(board);

        for (const section of board.sections) {
            const holder = sectionFor(section.title);
            titles.add(section.title);

            for (const panel of section.panels) {
                ids.add(panel.id);
                refreshPanel(panelFor(panel, holder), panel);
            }
        }

        removeStale(ids, titles);
    }

    function address() {
        const params = new URLSearchParams();

        if (state.server !== null) {
            params.set("server", state.server);
        }

        if (state.from !== null) {
            params.set("from", Math.floor(state.from));
            params.set("to", Math.ceil(state.to));
        } else {
            params.set("minutes", state.minutes);
        }

        return `${api}?${params}`;
    }

    function delay() {
        if (!state.live || state.from !== null) {
            return 0;
        }

        // A long range barely changes in a minute, and it means reading a lot of history.
        if (state.minutes > MIDDLE_RANGE_MINUTES) {
            return SLOWEST_MS;
        }

        return state.server && state.minutes <= SHORT_RANGE_MINUTES ? LIVE_MS : SLOW_MS;
    }

    function schedule(retry = false) {
        clearTimeout(state.timer);

        const wait = delay();

        if (wait > 0) {
            // A failed read says it is trying again, so it doesn't wait out a long refresh period.
            state.timer = setTimeout(refresh, retry ? Math.min(wait, RETRY_MS) : wait);
        } else if (retry) {
            // Zoomed, or Live off, nothing refreshes by itself, and a failed read says it is trying again.
            state.timer = setTimeout(refresh, RETRY_MS);
        }
    }

    async function refresh() {
        if (document.hidden) {
            // Whatever was waiting to be asked again is asked when the page is shown.
            state.waiting = true;
            return;
        }

        state.waiting = false;

        // An older read that is still going is given up on, so it doesn't hold one of the server's few long-read places.
        state.abort?.abort();

        const request = ++state.request;
        const controller = new AbortController();
        const giveUp = setTimeout(() => controller.abort(), FETCH_MS);
        state.abort = controller;
        let retry = false;

        try {
            const response = await fetch(address(), { credentials: "same-origin", signal: controller.signal });
            const type = response.headers.get("content-type") ?? "";

            if (request !== state.request) {
                return;
            }

            if (!response.ok || !type.includes("json")) {
                const signedOut = response.status === 401 || response.redirected;

                // Signed out and unknown servers don't mend by asking again. The rest do, and the notes say so.
                retry = !signedOut && response.status !== 404;
                note.textContent = signedOut
                    ? "Signed out. Reload to sign in."
                    : response.status === 429
                        ? "Busy with other long ranges. Trying again."
                        : response.status === 404
                            ? "Monitor has no record of that server."
                            : "Monitor didn't answer. Trying again.";

                // The server picker is only filled by a board, and none came, so the way out is a link to every server.
                if (response.status === 404) {
                    const all = document.createElement("a");
                    all.href = location.pathname;
                    all.textContent = " Show all servers";
                    note.appendChild(all);
                }
            } else {
                const board = await response.json();

                if (request !== state.request) {
                    return;
                }

                state.server = board.server;
                drawBoard(board);
                note.textContent = state.from === null ? "" : "Zoomed. Double-click a chart to go back.";
            }
        } catch {
            if (request === state.request) {
                retry = true;
                note.textContent = "Can't reach Monitor. Trying again.";
            }
        } finally {
            clearTimeout(giveUp);
        }

        if (request === state.request) {
            schedule(retry);
        }
    }

    function zoom(start, end) {
        const from = Math.floor(start);
        const to = Math.ceil(end);

        // One drag runs the selection hook of every time chart that shares the cursor, and each would ask for the whole board.
        if (state.from === from && state.to === to) {
            return;
        }

        state.from = from;
        state.to = to;
        resetButton.hidden = false;
        hideTip();
        refresh();
    }

    function resetZoom() {
        if (state.from === null) {
            return;
        }

        state.from = null;
        state.to = null;
        resetButton.hidden = true;
        refresh();
    }

    function changed() {
        const params = new URLSearchParams();

        if (state.server !== null) {
            params.set("server", state.server);
        }

        params.set("minutes", state.minutes);
        history.replaceState(null, "", `${location.pathname}?${params}`);
        refresh();
    }

    serverSelect.addEventListener("change", () => {
        state.server = serverSelect.value;
        state.from = null;
        state.to = null;
        resetButton.hidden = true;
        changed();
    });

    rangeSelect.addEventListener("change", () => {
        state.minutes = Number(rangeSelect.value);
        state.from = null;
        state.to = null;
        resetButton.hidden = true;
        changed();
    });

    liveBox.addEventListener("change", () => {
        state.live = liveBox.checked;
        schedule();

        if (state.live) {
            refresh();
        }
    });

    resetButton.addEventListener("click", resetZoom);

    document.addEventListener("visibilitychange", () => {
        if (!document.hidden && (state.live || state.waiting)) {
            refresh();
        }
    });

    refresh();
})();
