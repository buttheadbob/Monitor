// Draws Monitor's charts in the browser with uPlot on a canvas. The page only says what to show. Data
// comes over plain HTTP, so it never touches the page's live connection, and fetching stops while the
// tab is hidden. Quasar already loads uPlot on every page, so Monitor's own copy is only the fallback.

const SYNC_KEY = "senx-monitor";
const HEIGHT = 220;

// How close to a dashed line the pointer must be for its words to show, as a share of the chart's width.
const MARKER_REACH = 0.012;

// Whole numbers step by these on an axis, so a count never reads 2.5 players.
const WHOLE_STEPS = [1, 2, 5, 10, 20, 50, 100, 200, 500, 1e3, 2e3, 5e3, 1e4, 2e4, 5e4, 1e5, 2e5, 5e5, 1e6, 2e6, 5e6, 1e7];

// One sample has no time span, and uPlot would then spread the axis over years. It goes in the middle of a minute
// instead, with its points drawn, since a single value has no line to be on.
const LONE_SPAN_SECONDS = 60;

function timeRange(plot, min, max) {
    // With one sample, the library asks for years after it rather than for no time at all.
    if (loneSample(plot) && min !== null && min !== undefined)
        max = min;

    return min !== null && min !== undefined && min === max ? [min - LONE_SPAN_SECONDS / 2, max + LONE_SPAN_SECONDS / 2] : [min, max];
}

function loneSample(plot) {
    return (plot.data?.[0]?.length ?? 0) === 1;
}

const boards = new Map();
let nextBoard = 1;

function addScript(url) {
    return new Promise((resolve, reject) => {
        const script = document.createElement("script");
        script.src = url;
        script.onload = resolve;
        script.onerror = reject;
        document.head.appendChild(script);
    });
}

async function ensureLibrary(assetBase) {
    if (window.uPlot) {
        return;
    }

    const style = document.createElement("link");
    style.rel = "stylesheet";
    style.href = assetBase + "lib/uplot/uPlot.min.css";
    document.head.appendChild(style);

    await addScript(assetBase + "lib/uplot/uPlot.iife.min.js");
}

// A colour by rank, for charts with more lines than the palette has. Each is the golden angle round the colour wheel from
// the one before, so no two are the same however many there are, and lightness steps too, so neighbours stand apart.
const RANK_PREFIX = "monitor-rank-";
const GOLDEN_ANGLE = 137.508;
const RANK_LIGHTNESS = [58, 70, 48];

function rankColor(rank) {
    const hue = (200 + rank * GOLDEN_ANGLE) % 360;
    return `hsl(${hue.toFixed(1)} 62% ${RANK_LIGHTNESS[rank % RANK_LIGHTNESS.length]}%)`;
}

// Colours come from the page's stylesheet, which has a set for a light theme and one for a dark one. A hidden element
// resolves them, and what it said is kept until the theme changes, because asking makes the page work out its styles again.
const resolved = new WeakMap();

// With whether the theme is light or dark, what the colours go by. If none of these has changed, no colour has.
const THEME_PROPERTIES = [
    "--quasar-palette-error", "--quasar-palette-warning", "--quasar-palette-primary", "--quasar-palette-secondary",
    "--quasar-palette-success", "--quasar-palette-info", "--quasar-palette-text-secondary", "--quasar-palette-table-lines",
];

// Reads the theme once, as a refresh starts. It forgets the colours kept for this board if the theme is not what it was.
function readTheme(root) {
    const style = getComputedStyle(root);
    const signature = [
        root.closest("[data-theme]")?.dataset.theme, style.color, style.colorScheme,
        ...THEME_PROPERTIES.map(name => style.getPropertyValue(name)),
    ].join("|");
    const kept = resolved.get(root);

    if (!kept || kept.signature !== signature) {
        resolved.set(root, { signature, colors: new Map() });
    }

    return {
        text: style.getPropertyValue("--quasar-palette-text-secondary").trim() || "#9aa4b2",
        grid: style.getPropertyValue("--quasar-palette-table-lines").trim() || "rgba(128,128,128,0.24)",
    };
}

function resolveColor(root, className) {
    if (className.startsWith(RANK_PREFIX)) {
        return rankColor(Number.parseInt(className.slice(RANK_PREFIX.length), 10) || 0);
    }

    const colors = resolved.get(root)?.colors;
    const kept = colors?.get(className);

    if (kept !== undefined) {
        return kept;
    }

    const probe = document.createElement("span");
    probe.className = className;
    probe.style.color = "var(--monitor-color)";
    probe.hidden = true;
    root.appendChild(probe);

    const color = getComputedStyle(probe).color;
    probe.remove();
    colors?.set(className, color);
    return color;
}

// One number style everywhere: a dot for decimals and a comma for thousands, the same as the tables, whatever the browser's language.
const NUMBERS = "en-US";

// Building a number formatter is slow, so there is one for each number of decimals, made the first time it is asked for.
const numberFormats = new Map();

function fixed(value, decimals) {
    let formatter = numberFormats.get(decimals);

    if (!formatter) {
        formatter = new Intl.NumberFormat(NUMBERS, { maximumFractionDigits: decimals, minimumFractionDigits: decimals });
        numberFormats.set(decimals, formatter);
    }

    return formatter.format(value);
}

function format(value, unit, whole) {
    if (value === null || value === undefined) {
        return "-";
    }

    const size = Math.abs(value);
    const decimals = whole ? 0 : size >= 100 ? 0 : size >= 10 ? 1 : 2;
    return fixed(value, decimals) + unit;
}

// An axis keeps one number of decimals, as many as its step needs to read exactly, so 15, 10, 5 and 0 all read alike
// and a step of 2.5 reads 2.5, 5.0, 7.5 rather than rounding to 3 and 8. How close counts as exact goes by the step's own
// size, so a step of 0.000001 still needs its 6 decimals rather than reading 0 at every tick.
const MOST_AXIS_DECIMALS = 9;

function stepDecimals(step) {
    let decimals = 0;

    while (decimals < MOST_AXIS_DECIMALS) {
        const scaled = step * 10 ** decimals;

        if (Math.abs(scaled - Math.round(scaled)) <= 1e-6 * scaled) {
            break;
        }

        decimals++;
    }

    return decimals;
}

function axisValues(ticks) {
    const step = ticks.length > 1 ? Math.abs(ticks[1] - ticks[0]) : Math.abs(ticks[0] ?? 1);
    const decimals = step === 0 || !Number.isFinite(step) ? 0 : stepDecimals(step);
    return ticks.map(tick => fixed(tick, decimals));
}

// What the values are, along the left axis. A chart can name it, or it comes from its unit.
function axisLabel(chart) {
    if (chart.axisLabel) {
        return chart.axisLabel;
    }

    const unit = (chart.unit ?? "").trim();
    return unit === "ms/f" ? "ms per frame" : unit || undefined;
}

// Times in 24 hours and dates by month name, so no reader takes 11/12 for the wrong day. The date shows once, under the first tick.
const TIME_TICKS = [
    [3600 * 24 * 365, "{YYYY}", null, null, null, null, null, null, 1],
    [3600 * 24 * 28, "{MMM}", "\n{YYYY}", null, null, null, null, null, 1],
    [3600 * 24, "{MMM} {D}", "\n{YYYY}", null, null, null, null, null, 1],
    [3600, "{HH}:{mm}", "\n{MMM} {D}", null, "\n{MMM} {D}", null, null, null, 1],
    [60, "{HH}:{mm}", "\n{MMM} {D}", null, "\n{MMM} {D}", null, null, null, 1],
    [1, "{HH}:{mm}:{ss}", "\n{MMM} {D}", null, "\n{MMM} {D}", null, null, null, 1],
];

// Every line the server sent stays a series, so a hidden or zoomed chart keeps its state. One with nothing worth
// drawing is blanked rather than taken away, and the order a chart started with is kept while its lines stay the same.
// A blanked line keeps what it measured, so its exact figures under the chart still read.
function shownLines(chart, entry) {
    const lines = chart.lines.map(line => line.overlay || line.values.some(value => (value ?? 0) >= chart.minimumToShow)
        ? line
        : { ...line, values: nullColumn(line.values.length), measured: line.values });

    if (!entry || !entry.order || isBandChart(chart)) {
        return lines;
    }

    // Two lines can share a name, as two servers called the same can, and then the order can't be found by name.
    const byName = new Map(lines.map(line => [line.name, line]));

    if (byName.size !== lines.length) {
        return lines;
    }

    return entry.order.every(name => byName.has(name)) && entry.order.length === lines.length
        ? entry.order.map(name => byName.get(name))
        : lines;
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

// What a line is known by for staying hidden: its name, and which of the lines with that name it is, so hiding one of two
// servers with the same name hides only that one.
function hideKeys(lines) {
    const seen = new Map();

    return lines.map(line => {
        const count = seen.get(line.name) ?? 0;
        seen.set(line.name, count + 1);
        return count === 0 ? line.name : `${line.name}#${count}`;
    });
}

function isBandChart(chart) {
    return chart.stacked;
}

function isBand(chart, line) {
    return chart.stacked && !line.overlay;
}

// Bands sit on top of each other, so each line is the running total of those before it. With the first band on top, it
// is the running total of those after it instead, and the legend reads down the stack. A band with no value at a time
// (blanked as too small to show, or not measured then) draws nothing there and adds nothing, so the ones above it still
// sit on the total beneath them rather than dropping to zero.
function stack(lines, topFirst) {
    const totals = new Array(lines.length);
    const running = new Array(lines.length === 0 ? 0 : lines[0].values.length).fill(0);

    for (let step = 0; step < lines.length; step++) {
        const at = topFirst ? lines.length - 1 - step : step;

        totals[at] = lines[at].values.map((value, index) => {
            if (value === null || value === undefined) {
                return null;
            }

            running[index] = (running[index] ?? 0) + value;
            return running[index];
        });
    }

    return totals;
}

function isBlank(line) {
    return line.values === nullColumns.get(line.values.length) || line.values.every(value => value === null || value === undefined);
}

// Each band fills down to the nearest one under it that draws anything. The lowest fills down to zero.
function bandsFor(lines, topFirst) {
    const bands = [];

    for (let at = 0; at < lines.length; at++) {
        if (isBlank(lines[at])) {
            continue;
        }

        let under = topFirst ? at + 1 : at - 1;

        while (under >= 0 && under < lines.length && isBlank(lines[under])) {
            under += topFirst ? 1 : -1;
        }

        if (under >= 0 && under < lines.length) {
            bands.push({ series: [at + 1, under + 1] });
        }
    }

    return bands;
}

// Fades a line's colour down to nothing beneath it, the way Grafana's panels do.
// A plot asks for each fill on every redraw. The gradient only changes with the plot's height, so each is made once and kept
// until the plot is given another size.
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
    fill.addColorStop(0, `color-mix(in srgb, ${color} 32%, transparent)`);
    fill.addColorStop(1, `color-mix(in srgb, ${color} 2%, transparent)`);
    byColor.set(color, { top, height, fill });
    return fill;
}

// One row per name, drawn wherever a row has a value. The rows share the crosshair with other charts.
function timelineOptions(options, chart, axes) {
    const rows = chart.rows;

    options.height = heightOf(chart);
    options.legend = { show: false };
    options.scales.y = { range: [-0.6, rows.length - 0.4] };
    options.series = options.series.map((series, index) => index === 0 ? series : {
        ...series,
        paths: undefined,
        fill: undefined,
        width: 10,
        points: { show: true, size: 9, fill: series.stroke, stroke: series.stroke },
    });
    options.axes[1] = {
        stroke: axes.text,
        grid: { show: false },
        ticks: { show: false },
        size: 130,
        splits: () => rows.map((name, index) => index),
        values: (plot, ticks) => ticks.map(tick => rows[tick] ?? ""),
    };
}

// A timeline is as tall as its rows, so a few players don't sit in a big empty box.
function heightOf(chart) {
    return chart.rows ? 44 + (Math.max(chart.rows.length, 1) * 20) : HEIGHT;
}

// Dashed lines for saves, restarts and plugin or mod changes, the same on every chart on the board.
function drawMarkers(board, plot) {
    const ratio = window.uPlot.pxRatio;
    const { left, top, width, height } = plot.bbox;
    const context = plot.ctx;

    context.save();
    context.lineWidth = ratio;
    context.setLineDash([4 * ratio, 4 * ratio]);

    for (const marker of board.markers) {
        const x = plot.valToPos(marker.time, "x", true);

        if (x >= left && x <= left + width) {
            context.strokeStyle = marker.stroke;
            context.beginPath();
            context.moveTo(x, top);
            context.lineTo(x, top + height);
            context.stroke();
        }
    }

    context.restore();
}

// Resolving a colour touches the page, so each one is done once.
function markerLines(board, markers) {
    const strokes = new Map();

    return markers.map(marker => {
        if (!strokes.has(marker.color)) {
            strokes.set(marker.color, resolveColor(board.root, marker.color));
        }

        return { time: marker.time, stroke: strokes.get(marker.color), text: marker.text, kind: marker.kind };
    });
}

function escapeHtml(text) {
    return String(text).replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]);
}

// The dashed lines near the pointer, in words, over the chart.
function showMarkerTip(board, plot, entry) {
    const tip = entry.tip;
    const left = plot.cursor.left;

    if (left === undefined || left < 0) {
        entry.tipAt = null;
        hideTip(tip);
        return;
    }

    // Every chart that shares the crosshair is asked for each move, and a chart whose pointer, scale, size and markers are
    // as they were has the same words to say, in the same place.
    const min = plot.scales.x.min;
    const max = plot.scales.x.max;
    const at = entry.tipAt;

    if (at && at.left === left && at.min === min && at.max === max && at.width === plot.width && at.markers === board.markers) {
        return;
    }

    entry.tipAt = { left, min, max, width: plot.width, markers: board.markers };

    const time = plot.posToVal(left, "x");
    const span = max - min;
    const near = board.markers.filter(marker => Math.abs(marker.time - time) <= span * MARKER_REACH);

    if (near.length === 0) {
        hideTip(tip);
        return;
    }

    setHtml(tip, near.map(marker => `<div><i style="border-color:${marker.stroke}"></i>${escapeHtml(marker.text)}</div>`).join(""));
    tip.hidden = false;

    // Beside the pointer, on whichever side has room.
    const width = plot.over.clientWidth;
    tip.style.top = "6px";
    tip.style.left = left < width / 2 ? `${left + 12}px` : "";
    tip.style.right = left < width / 2 ? "" : `${width - left + 12}px`;
}

function hideTip(tip) {
    if (!tip.hidden) {
        tip.hidden = true;
    }
}

// Under each chart, the kinds of dashed line it shows, so a line always has a name.
function drawKey(board, container, chart) {
    const figure = container.parentElement;
    let key = figure.querySelector(".monitor-marker-key");

    const first = chart.times[0];
    const last = chart.times[chart.times.length - 1];
    const kinds = new Map();

    for (const marker of board.markers) {
        if (marker.kind && marker.time >= first && marker.time <= last && !kinds.has(marker.kind)) {
            kinds.set(marker.kind, marker.stroke);
        }
    }

    if (kinds.size === 0) {
        key?.remove();
        return;
    }

    if (!key) {
        key = document.createElement("ul");
        key.className = "monitor-marker-key";
        container.after(key);
    }

    setHtml(key, [...kinds].map(([kind, stroke]) => `<li><i style="border-color:${stroke}"></i>${escapeHtml(kind)}</li>`).join(""));
}

// What each element was last given, so one that would come out the same is left alone and a selection in it stays.
const written = new WeakMap();

function setHtml(element, html) {
    if (written.get(element) !== html) {
        written.set(element, html);
        element.innerHTML = html;
    }
}

// Whether the reader has text selected inside this element, which a rebuild would take away.
function selectingIn(element) {
    const selection = typeof document.getSelection === "function" ? document.getSelection() : null;
    return !!selection && !selection.isCollapsed && !!selection.anchorNode && element.contains(selection.anchorNode);
}

// Under each chart, folded away: the least, average, most and latest of each line, for reading exact figures. It is
// built only while open, and not while the reader is selecting in it; opening it builds it from the latest figures.
function drawNumbers(board, chart, lines, colors) {
    const details = board.root.querySelector(`[data-chart-numbers="${chart.id}"]`);

    if (!details) {
        return;
    }

    details.hidden = false;
    board.numbers.set(chart.id, { chart, lines, colors });

    if (!board.numbersBound.has(details)) {
        board.numbersBound.add(details);
        details.addEventListener("toggle", () => {
            const latest = board.numbers.get(chart.id);

            if (details.open && latest) {
                fillNumbers(details, latest.chart, latest.lines, latest.colors);
            }
        });
    }

    if (details.open && !selectingIn(details)) {
        fillNumbers(details, chart, lines, colors);
    }
}

// Takes away what was drawn from another address: its figures, and what its dashed lines were.
function clearNumbers(board) {
    for (const details of board.root.querySelectorAll("[data-chart-numbers]")) {
        details.hidden = true;
        setHtml(details.querySelector(".monitor-numbers-body"), "");
    }

    board.root.querySelectorAll(".monitor-marker-key").forEach(key => key.remove());
}

const MOMENT = new Intl.DateTimeFormat(NUMBERS, { month: "short", day: "numeric", hour: "2-digit", minute: "2-digit", hourCycle: "h23" });

// A timeline has no figures, only when each of its rows was there. Its times are the counts that found anyone.
function timelineRows(chart, lines, colors) {
    return lines.map((line, index) => {
        const seen = chart.times.filter((time, at) => line.values[at] !== null && line.values[at] !== undefined);
        const moment = time => time === undefined ? "-" : escapeHtml(MOMENT.format(new Date(time * 1000)));

        return `<tr>${nameCell(line, colors[index])}<td>${moment(seen[0])}</td><td>${moment(seen.at(-1))}</td><td>${seen.length} of ${chart.times.length}</td></tr>`;
    });
}

function nameCell(line, color) {
    return `<td title="${escapeHtml(line.name)}"><i style="background:${color}"></i>${escapeHtml(line.name)}</td>`;
}

function fillNumbers(details, chart, lines, colors) {
    const headings = chart.rows ? ["Name", "First seen", "Last seen", "Counts seen in"] : ["Name", "Min", "Average", "Max", "Latest"];
    const rows = chart.rows ? timelineRows(chart, lines, colors) : figureRows(chart, lines, colors);
    const head = headings.map(heading => `<th scope="col">${heading}</th>`).join("");

    setHtml(details.querySelector(".monitor-numbers-body"), `<table class="monitor-table"><thead><tr>${head}</tr></thead><tbody>${rows.join("")}</tbody></table>`);
}

function figureRows(chart, lines, colors) {
    return lines.map((line, index) => {
        const values = (line.measured ?? line.values).filter(value => value !== null && value !== undefined);
        const unit = line.unit ?? chart.unit;
        const show = value => escapeHtml(format(value, unit, chart.whole && !line.secondScale));
        const average = values.length === 0 ? null : values.reduce((sum, value) => sum + value, 0) / values.length;

        return `<tr>${nameCell(line, colors[index])}`
            + `<td>${show(values.length ? Math.min(...values) : null)}</td><td>${show(average)}</td>`
            + `<td>${show(values.length ? Math.max(...values) : null)}</td><td>${show(values.at(-1) ?? null)}</td></tr>`;
    });
}

function createPlot(board, entry, container, chart, lines, colors) {
    const axes = board.axes;
    const raw = lines.map(line => line.values);
    const secondScale = lines.some(line => line.secondScale);
    const keys = hideKeys(lines);

    const series = [{ value: "{MMM} {D} {HH}:{mm}:{ss}" }].concat(lines.map((line, index) => ({
        label: line.name,
        scale: line.secondScale ? "ratio" : "y",
        stroke: colors[index],
        width: isBand(chart, line) ? 1 : 1.5,
        dash: line.dashed ? [6, 4] : line.dotted ? [2, 3] : undefined,
        points: { show: loneSample, size: 7 },
        paths: line.dashed || line.dotted ? undefined : window.uPlot.paths.spline(),
        fill: isBand(chart, line) ? colors[index] : line.overlay || chart.plain ? undefined : plot => gradient(plot, colors[index]),
        alpha: isBand(chart, line) ? 0.85 : 1,
        show: !entry.hidden.has(keys[index]),
        // A band holds a running total, so the legend reads the real value.
        value: (plot, value, seriesIndex, dataIndex) =>
            format(isBand(chart, line) && dataIndex !== null ? raw[seriesIndex - 1][dataIndex] : value, line.unit ?? chart.unit, chart.whole && !line.secondScale),
    })));

    const options = {
        width: Math.max(container.clientWidth, 200),
        height: HEIGHT,
        cursor: {
            sync: {
                key: SYNC_KEY,
                filters: {
                    pub: () => true,
                    // uPlot hands a double click on one chart to every other chart with the same key, and those zoom
                    // back out too without seeing the click, so they stop being zoomed here, before their scale moves.
                    sub: type => {
                        if (type === "dblclick") {
                            unzoom(entry);
                        }

                        return true;
                    },
                },
            },
            drag: { x: true, y: false },
        },
        scales: {
            x: { time: true, range: timeRange },
            y: {
                range: (plot, min, max) => [0, chart.maximum ?? (max > 0 ? max * 1.1 : 1)],
            },
            ratio: { range: [0, 1.05] },
        },
        axes: [
            { stroke: axes.text, grid: { stroke: axes.grid }, ticks: { stroke: axes.grid }, values: TIME_TICKS, space: 80 },
            {
                stroke: axes.text,
                grid: { stroke: axes.grid },
                ticks: { stroke: axes.grid },
                size: 56,
                incrs: chart.whole ? WHOLE_STEPS : undefined,
                values: (plot, ticks) => axisValues(ticks),
                label: axisLabel(chart),
                labelSize: axisLabel(chart) ? 18 : undefined,
                labelFont: "12px system-ui, sans-serif",
            },
        ].concat(secondScale ? [{
            scale: "ratio",
            side: 1,
            stroke: axes.text,
            grid: { show: false },
            ticks: { stroke: axes.grid },
            size: 44,
            values: (plot, ticks) => ticks.map(tick => tick.toFixed(1)),
        }] : []),
        series,
        bands: chart.stacked ? bandsFor(lines.filter(line => isBand(chart, line)), chart.topFirst) : undefined,
        hooks: {
            setSelect: [plot => {
                if (plot.select.width > 0) {
                    entry.zoomed = true;
                    showStatus();

                    // The zoom lands after this, so its range is read once it has.
                    queueMicrotask(() => {
                        entry.range = [plot.scales.x.min, plot.scales.x.max];
                    });
                }
            }],
            setScale: [(plot, key) => {
                if (key === "x" && entry.zoomed) {
                    entry.range = [plot.scales.x.min, plot.scales.x.max];
                }
            }],
            setSeries: [plot => {
                entry.hidden = new Set(plot.series.slice(1).flatMap((item, index) => item.show ? [] : [keys[index]]));
            }],
            draw: [plot => drawMarkers(board, plot)],
            setCursor: [plot => showMarkerTip(board, plot, entry)],
        },
    };

    if (chart.rows) {
        timelineOptions(options, chart, axes);
    }

    const plot = new window.uPlot(options, dataFor(chart, lines), container);

    entry.tip.className = "monitor-marker-tip";
    entry.tip.hidden = true;
    plot.over.appendChild(entry.tip);
    plot.over.addEventListener("mouseleave", () => {
        entry.tipAt = null;
        entry.tip.hidden = true;
    });

    // uPlot's double click zooms back out, and live updates follow the latest data again.
    plot.over.addEventListener("dblclick", () => unzoom(entry));

    // A chart built again keeps the zoom it had.
    if (entry.zoomed && entry.range) {
        plot.setScale("x", { min: entry.range[0], max: entry.range[1] });
    }

    entry.raw = raw;
    entry.order = lines.map(line => line.name);
    return plot;
}

function unzoom(entry) {
    entry.zoomed = false;
    entry.range = null;
    showStatus();
}

// Bands come first, so overlays draw over them and series numbers match the bands.
function dataFor(chart, lines) {
    const bands = lines.filter(line => isBand(chart, line));
    const others = lines.filter(line => !isBand(chart, line)).map(line => line.values);
    return [chart.times].concat(stack(bands, chart.topFirst), others);
}

function destroy(entry) {
    entry.resize?.disconnect();
    entry.plot?.destroy();
}

function draw(board, chart) {
    const container = board.root.querySelector(`[data-chart="${chart.id}"]`);
    if (!container) {
        return;
    }

    let entry = board.charts.get(chart.id);
    const lines = shownLines(chart, entry);
    const empty = lines.every(isBlank) || chart.times.length === 0;
    const note = board.root.querySelector(`[data-chart-empty="${chart.id}"]`);

    if (note) {
        // Every line can be measured and still be too small to be worth drawing, which isn't the same as no data.
        const small = empty && lines.some(line => line.measured && line.measured.some(value => value !== null && value !== undefined));

        note.textContent = small
            ? "Nothing here reached " + chart.minimumToShow + chart.unit + ", so there is nothing to draw."
            : "No data for this range yet.";
        note.hidden = !empty;
    }

    if (empty) {
        if (entry) {
            destroy(entry);
            board.charts.delete(chart.id);
        }

        container.parentElement.querySelector(".monitor-marker-key")?.remove();
        const numbers = board.root.querySelector(`[data-chart-numbers="${chart.id}"]`);

        if (numbers) {
            numbers.hidden = true;
        }

        return;
    }

    drawKey(board, container, chart);

    const colors = lines.map(line => resolveColor(board.root, line.color));
    // A band that starts or stops drawing changes which band fills down to which, so that needs a new chart too.
    const blank = chart.stacked ? lines.map(line => isBand(chart, line) && isBlank(line)) : null;
    const key = JSON.stringify([lines.map(line => line.name), colors, board.axes, chart.whole ?? false, blank]);

    drawNumbers(board, chart, lines, colors);

    // Same lines in the same order just get new data. Anything else needs a new chart, which keeps what was hidden and the
    // zoom. So does a chart whose box the page took away and put back, since the old plot is no longer on screen.
    if (entry && entry.key === key && entry.container === container && entry.plot.root.isConnected) {
        entry.raw.splice(0, entry.raw.length, ...lines.map(line => line.values));
        entry.plot.setData(dataFor(chart, lines), !entry.zoomed);
        return;
    }

    const kept = entry ? { hidden: entry.hidden, zoomed: entry.zoomed, range: entry.range } : { hidden: new Set(), zoomed: false, range: null };

    if (entry) {
        destroy(entry);
    }

    entry = { key, ...kept, container, raw: [], order: null, tip: document.createElement("div") };
    entry.plot = createPlot(board, entry, container, chart, lines, colors);
    entry.resize = new ResizeObserver(() => {
        entry.plot.setSize({ width: Math.max(container.clientWidth, 200), height: heightOf(chart) });
    });
    entry.resize.observe(container);
    board.charts.set(chart.id, entry);
}


// What the charts are doing: loading, a problem fetching, or zoomed with a way back. Zooming one chart zooms every board's
// charts, so the page shows one box for all its boards, the first one's, and two boxes never sit in the same corner.
function showStatus() {
    const shown = [...boards.values()].filter(board => board.root.isConnected && board.root.querySelector("[data-charts-status]"));
    const zoomed = shown.some(board => [...board.charts.values()].some(entry => entry.zoomed));
    const problem = shown.find(board => board.problem !== null)?.problem ?? null;
    const loading = shown.some(board => !board.loaded);

    shown.forEach((board, index) => {
        const status = board.root.querySelector("[data-charts-status]");
        board.root.classList.toggle("monitor-stale", board.problem !== null && board.loaded);

        if (index > 0) {
            status.hidden = true;
            return;
        }

        const text = status.querySelector("[data-charts-note]");
        const reset = status.querySelector("[data-charts-reset]");

        text.textContent = problem ?? (loading ? "Loading…" : zoomed ? "Zoomed. Double-click a chart to go back." : "");
        reset.hidden = !zoomed;
        status.hidden = text.textContent === "" && !zoomed;

        // Said by a status that is always there, because one that appears with its text is often not read out.
        const announce = board.root.querySelector("[data-charts-announce]");

        if (announce && announce.textContent !== text.textContent) {
            announce.textContent = text.textContent;
        }
    });
}

// Zooming syncs across every board, so going back does too.
function resetZoom() {
    for (const board of boards.values()) {
        for (const entry of board.charts.values()) {
            if (entry.zoomed) {
                entry.zoomed = false;
                entry.range = null;
                const times = entry.plot.data[0];

                if (times.length > 0) {
                    entry.plot.setScale("x", { min: times[0], max: times[times.length - 1] });
                }
            }
        }
    }

    showStatus();
}

// The same words as the full board, so a problem reads the same in both.
function problemOf(response) {
    if (response.status === 401 || response.redirected) {
        return "Signed out. Reload to sign in.";
    }

    if (response.status === 429) {
        return "Busy with other long ranges. Trying again.";
    }

    if (response.status === 404) {
        return "Monitor has no record of that server.";
    }

    return "Monitor didn't answer. Trying again.";
}

// The problems that say "Trying again." are the ones worth trying again.
function retries(response) {
    return !(response.status === 401 || response.redirected || response.status === 404);
}

// A fetch that never settles would hold the board still for good, so one that takes this long is given up and tried again.
const FETCH_TIMEOUT_MS = 60000;

// With Live off no timer fetches again, so a fetch that failed is tried again after this long. Nothing is being held
// still then: the charts are empty, or the problem already says they're out of date.
const RETRY_MS = 10000;

function fetchSignal() {
    return typeof AbortSignal !== "undefined" && typeof AbortSignal.timeout === "function" ? AbortSignal.timeout(FETCH_TIMEOUT_MS) : undefined;
}

async function refresh(board) {
    // Blazor can take the element away before it asks to stop, so a board also stops itself.
    if (!board.root.isConnected) {
        stop(board.id);
        return;
    }

    if (board.busy || !board.url) {
        return;
    }

    // A hidden tab doesn't fetch, and fetches what it skipped once it's shown again.
    if (document.hidden) {
        board.skipped = true;
        watchVisibility();
        return;
    }

    board.skipped = false;
    board.busy = true;
    const url = board.url;

    try {
        await load(board, url);
    } finally {
        board.busy = false;
        showStatus();
    }

    if (boards.get(board.id) !== board) {
        return;
    }

    // What's shown changed while that fetch was out, and with Live off or a long range no timer would fetch it soon.
    if (url !== board.url) {
        refresh(board);
        return;
    }

    if (board.retry && board.timer === 0) {
        clearTimeout(board.retryTimer);
        board.retryTimer = setTimeout(() => refresh(board), RETRY_MS);
    }
}

let watchingVisibility = false;

function watchVisibility() {
    if (watchingVisibility || typeof document.addEventListener !== "function") {
        return;
    }

    watchingVisibility = true;
    document.addEventListener("visibilitychange", () => {
        if (document.hidden) {
            return;
        }

        for (const board of [...boards.values()]) {
            if (board.skipped) {
                refresh(board);
            }
        }
    });
}

// Whether the board this answer is for is still on the page. One stopped while its fetch was out draws nothing.
function current(board) {
    return boards.get(board.id) === board && board.root.isConnected;
}

// Fetches and draws one answer. An answer for what's no longer shown is dropped, and so is any problem with it.
async function load(board, url) {
    let data;
    board.retry = false;

    try {
        const response = await fetch(url, { credentials: "same-origin", signal: fetchSignal() });
        const type = response.headers.get("content-type") ?? "";

        if (url !== board.url || !current(board)) {
            return;
        }

        if (!response.ok || !type.includes("json")) {
            board.problem = problemOf(response);
            board.retry = retries(response);
            return;
        }

        data = await response.json();
    } catch (error) {
        if (url === board.url && current(board)) {
            board.problem = error?.name === "TimeoutError"
                ? "Quasar took too long to answer. Trying again."
                : error?.name === "SyntaxError" ? "Monitor didn't answer. Trying again." : "Can't reach Quasar. Trying again.";
            board.retry = true;
        }

        console.warn("Monitor couldn't fetch its charts.", error);
        return;
    }

    if (url !== board.url || !current(board)) {
        return;
    }

    try {
        board.axes = readTheme(board.root);
        board.markers = markerLines(board, data.markers);

        for (const chart of data.charts) {
            draw(board, chart);
        }

        board.problem = null;
        board.loaded = true;
    } catch (error) {
        board.problem = "Monitor couldn't draw these charts. Reload the page if this stays.";
        console.warn("Monitor couldn't draw its charts.", error);
    }
}

// Returns an id, because the page may no longer be able to name the element when it stops.
export async function start(root, assetBase) {
    await ensureLibrary(assetBase);

    const id = nextBoard++;
    const board = {
        id, root, charts: new Map(), markers: [], axes: null, url: null, timer: 0, busy: false, loaded: false, problem: null,
        numbers: new Map(), numbersBound: new WeakSet(), skipped: false, retry: false, retryTimer: 0,
    };
    boards.set(id, board);

    root.querySelector("[data-charts-reset]")?.addEventListener("click", resetZoom);
    showStatus();
    return id;
}

// Called whenever what's shown changes.
export function show(id, url, refreshMs) {
    const board = boards.get(id);
    if (!board) {
        return;
    }

    if (board.url !== url) {
        for (const entry of board.charts.values()) {
            destroy(entry);
        }

        board.charts.clear();
        board.numbers.clear();
        clearNumbers(board);
        board.loaded = false;
        board.problem = null;
    }

    const sameCharts = board.url === url;

    board.url = url;
    clearInterval(board.timer);
    clearTimeout(board.retryTimer);
    board.timer = 0;
    board.retryTimer = 0;
    showStatus();

    if (refreshMs > 0) {
        board.timer = setInterval(() => refresh(board), refreshMs);
    }

    // Holding still shouldn't redraw what's being studied, but charts that never came, or that a problem left behind,
    // are still fetched, so "Trying again." stays true.
    if (refreshMs > 0 || !sameCharts || !board.loaded || board.problem !== null) {
        refresh(board);
    }
}

export function stop(id) {
    const board = boards.get(id);
    if (!board) {
        return;
    }

    clearInterval(board.timer);
    clearTimeout(board.retryTimer);

    for (const entry of board.charts.values()) {
        destroy(entry);
    }

    board.charts.clear();
    boards.delete(id);

    // Another board on the page may now be the one that shows the box.
    showStatus();
}
