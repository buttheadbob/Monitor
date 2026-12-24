// Checks the full board's heatmaps and treemaps in headless Chrome, with no window. It needs a running host that serves the board,
// such as samples/PreviewHost, and Node 22 or later.
//
//   node drive.mjs <folder for screenshots> [board address]
//
// Set CHROME to the browser's path if it isn't in the usual place. The board's data is replaced in the page with a
// heatmap and a treemap that have something in them, because a freshly started preview host has no cost history yet.
import { spawn } from "node:child_process";
import { mkdirSync, mkdtempSync, writeFileSync, rmSync, readFileSync, existsSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, parse, resolve as resolvePath } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";

const out = process.argv[2];

// The screenshots go in this folder, so it has to be a folder given on purpose, not a drive root.
if (!out || resolvePath(out) === parse(resolvePath(out)).root) {
    throw new Error("Give a folder for the screenshots as the first argument.");
}

const url = process.argv[3] ?? "http://127.0.0.1:5188/monitor/board?server=preview&minutes=60";

// Chrome's debugging port has no password, so the browser is only pointed at a page on this computer.
if (!["127.0.0.1", "localhost", "[::1]"].includes(new URL(url).hostname)) {
    throw new Error("The board address has to be on this computer (127.0.0.1 or localhost).");
}

// The browser's profile is a new folder made for this run, and removed at the end, so nothing already there is touched.
const profile = mkdtempSync(join(tmpdir(), "boardcheck-")).replaceAll("\\", "/");
mkdirSync(out, { recursive: true });

const chrome = spawn(process.env.CHROME ?? "C:/Program Files/Google/Chrome/Application/chrome.exe", [
    "--headless=new", "--remote-debugging-port=0", `--user-data-dir=${profile}`, "--window-size=1500,1100",
    "--disable-gpu", "--no-first-run", "--no-default-browser-check", "about:blank",
], { stdio: "ignore" });

// A browser that can't be started, as with a wrong CHROME path, says so and leaves nothing behind.
chrome.on("error", error => {
    console.error(`Could not start the browser: ${error.message}. Set CHROME to its path.`);
    rmSync(profile, { recursive: true, force: true });
    process.exit(2);
});

const results = [];
const check = (name, ok, detail = "") => { results.push({ name, ok, detail }); console.log(`${ok ? "PASS" : "FAIL"}  ${name}${detail ? "  " + detail : ""}`); };

let socket;
let nextId = 1;
const pending = new Map();
const consoleMessages = [];

function send(method, params = {}) {
    return new Promise((resolve, reject) => {
        const id = nextId++;
        pending.set(id, { resolve, reject });
        socket.send(JSON.stringify({ id, method, params }));
    });
}

async function evaluate(expression) {
    const reply = await send("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true });
    if (reply.exceptionDetails) throw new Error(reply.exceptionDetails.exception?.description ?? reply.exceptionDetails.text);
    return reply.result.value;
}

async function connect() {
    for (let attempt = 0; attempt < 60; attempt++) {
        try {
            // Chrome picks a free port and writes it to the profile folder, so no fixed port is open to other programs.
            const portFile = `${profile}/DevToolsActivePort`;

            if (!existsSync(portFile)) {
                await sleep(250);
                continue;
            }

            const port = readFileSync(portFile, "utf8").split("\n")[0].trim();
            const targets = await (await fetch(`http://127.0.0.1:${port}/json`)).json();
            const page = targets.find(target => target.type === "page");
            if (page) {
                socket = new WebSocket(page.webSocketDebuggerUrl);
                await new Promise((resolve, reject) => { socket.onopen = resolve; socket.onerror = reject; });
                socket.onmessage = event => {
                    const message = JSON.parse(event.data);
                    if (message.id && pending.has(message.id)) {
                        const { resolve, reject } = pending.get(message.id);
                        pending.delete(message.id);
                        message.error ? reject(new Error(message.error.message)) : resolve(message.result);
                    } else if (message.method === "Runtime.consoleAPICalled" || message.method === "Runtime.exceptionThrown") {
                        consoleMessages.push(JSON.stringify(message.params).slice(0, 300));
                    }
                };
                return;
            }
        } catch { /* Chrome isn't up yet. */ }
        await sleep(250);
    }
    throw new Error("Chrome didn't start");
}

// The page's data, with a heatmap and a treemap that have something in them.
const patch = `
(() => {
    const original = window.fetch.bind(window);
    window.__requests = [];
    window.__csp = [];
    document.addEventListener("securitypolicyviolation", event => window.__csp.push(event.violatedDirective + " " + event.blockedURI));

    function synthetic(board) {
        const names = ["Mod A", "Mod B", "Mod C", "Mod D", "Mod E", "Mod F", "Mod G", "Mod H"];
        const columns = 120;
        const now = Math.floor(Date.now() / 1000);
        const step = 30;
        const values = [];
        let maximum = 0;

        names.forEach((name, row) => {
            for (let column = 0; column < columns; column++) {
                let value = (Math.sin(column / 9 + row) + 1.2) * (8 - row) * 0.3;
                if (column % 37 === row) value *= 6;
                if (row === 5 && column > 40 && column < 60) value = null;
                if (value !== null) maximum = Math.max(maximum, value);
                values.push(value);
            }
        });

        const tree = [
            { name: "Alpha Mod", value: 0, color: "monitor-c-physics", children: [{ name: "Session A", value: 3.2 }, { name: "Update A", value: 1.1 }, { name: "Logic A", value: 0.7 }] },
            { name: "Beta Mod", value: 0, color: "monitor-c-session", children: [{ name: "Session B", value: 2.4 }, { name: "Callbacks B", value: 1.9 }] },
            { name: "Gamma Plugin", value: 0, color: "monitor-c-network", children: [{ name: "Update G", value: 1.3 }, { name: "Patch G", value: 0.5 }, { name: "Other G", value: 0.3 }, { name: "Misc G", value: 0.2 }] },
            { name: "Lone Entry", value: 1.0, color: "monitor-c-idle", children: [] },
        ];
        tree.forEach(node => { if (node.children.length) { node.children.forEach(child => { child.color = node.color; child.children = []; }); node.value = node.children.reduce((sum, child) => sum + child.value, 0); } });

        for (const section of board.sections) {
            for (const panel of section.panels) {
                if (panel.kind === "heatmap") { panel.heat = { names, columns, step, start: now - columns * step, maximum, values }; panel.unit = " ms/f"; panel.decimals = 2; }
                if (panel.kind === "treemap") { panel.tree = JSON.parse(JSON.stringify(tree)); panel.unit = " ms/f"; panel.decimals = 2; }
            }
        }

        return board;
    }

    window.fetch = async (input, init) => {
        const address = String(input);
        if (!address.includes("api/monitor/board")) return original(input, init);
        window.__requests.push(address);
        const real = await original(input, init);
        const board = synthetic(await real.json());
        return new Response(JSON.stringify(board), { status: 200, headers: { "content-type": "application/json" } });
    };
})();
`;

async function rectOf(selector, index = 0) {
    return evaluate(`(() => {
        const element = document.querySelectorAll(${JSON.stringify(selector)})[${index}];
        if (!element) return null;
        element.scrollIntoView({ block: "center" });
        const box = element.getBoundingClientRect();
        return { x: box.x, y: box.y, w: box.width, h: box.height };
    })()`);
}

async function mouse(type, x, y, extra = {}) {
    await send("Input.dispatchMouseEvent", { type, x, y, button: "left", buttons: type === "mouseReleased" ? 0 : 1, clickCount: 1, ...extra });
}

async function click(x, y) {
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x, y });
    await mouse("mousePressed", x, y);
    await mouse("mouseReleased", x, y);
}

async function shot(name) {
    const reply = await send("Page.captureScreenshot", { format: "png" });
    writeFileSync(`${out}/${name}.png`, Buffer.from(reply.data, "base64"));
}

try {
    await connect();
    await send("Runtime.enable");
    await send("Page.enable");
    await send("Emulation.setDeviceMetricsOverride", { width: 1500, height: 1100, deviceScaleFactor: 1, mobile: false });
    await send("Page.addScriptToEvaluateOnNewDocument", { source: patch });
    await send("Page.navigate", { url });
    await sleep(2500);

    const panels = await evaluate(`[...document.querySelectorAll("article.panel.heatmap, article.panel.treemap")].map(a => a.className + ":" + a.querySelector(".panel-title").textContent)`);
    console.log("panels:", panels.join(" | "));
    check("heatmaps and treemaps are on the page", panels.length >= 6, String(panels.length));

    // The page's own Content-Security-Policy must be sent, and the page must work inside it.
    const policy = await evaluate(`fetch(location.href).then(response => response.headers.get("content-security-policy"))`);
    check("the board page sends a Content-Security-Policy", /default-src 'self'/.test(policy ?? "") && /frame-ancestors 'none'/.test(policy ?? ""), policy ?? "none");
    const violations = await evaluate(`window.__csp.join(" | ")`);
    check("the page breaks none of its own Content-Security-Policy", violations === "", violations);

    // With no inline styles allowed, the legend swatches are coloured from script, so they have to show a colour.
    const swatches = await evaluate(`(() => {
        const all = [...document.querySelectorAll(".legend i")];
        return { all: all.length, painted: all.filter(item => getComputedStyle(item).backgroundColor !== "rgba(0, 0, 0, 0)").length };
    })()`);
    check("the legend swatches are painted", swatches.all > 0 && swatches.painted === swatches.all, `${swatches.painted} of ${swatches.all}`);

    // ---- Heatmap
    let rect = await rectOf("article.panel.heatmap canvas");
    await shot("heat-1-start");
    const rowHeight = (rect.h - 6 - 24) / 8;
    const cellsX = rect.x + rect.w * 0.5;

    // Hover shows a tooltip with the zoom hint.
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: cellsX, y: rect.y + 6 + rowHeight * 2.5 });
    await sleep(150);
    const tip = await evaluate(`(() => { const t = document.querySelector(".tip"); return t && t.style.display === "block" ? t.textContent : ""; })()`);
    check("heatmap hover tooltip names the row, time and hint", /Mod C/.test(tip) && /ms\/f|Not recorded/.test(tip) && /Drag to zoom/.test(tip), tip.slice(0, 90));
    await shot("heat-2-hover");

    // Click a row: it alone is shown.
    await click(cellsX, rect.y + 6 + rowHeight * 2.5);
    await sleep(150);
    await shot("heat-3-focus");
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: cellsX, y: rect.y + rect.h / 2 });
    await sleep(100);
    const focusTip = await evaluate(`(() => { const t = document.querySelector(".tip"); return t && t.style.display === "block" ? t.textContent : ""; })()`);
    check("after a click only the clicked row is hit-tested", /Mod C/.test(focusTip), focusTip.slice(0, 60));

    // Panels above fill in while this runs and push the heatmap down, so it is measured again before each step.
    const measure = async () => { rect = await rectOf("article.panel.heatmap canvas"); };

    // Click again: every row again.
    await measure();
    await click(cellsX, rect.y + rect.h - 40);
    await sleep(150);
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: cellsX, y: rect.y + 6 + rowHeight * 5.5 });
    await sleep(100);
    const backTip = await evaluate(`(() => { const t = document.querySelector(".tip"); return t && t.style.display === "block" ? t.textContent : ""; })()`);
    check("clicking again shows every row", /Mod F/.test(backTip), backTip.slice(0, 60));

    // Escape also goes back.
    await measure();
    await click(cellsX, rect.y + 6 + rowHeight * 0.5);
    await evaluate(`document.querySelector("article.panel.heatmap canvas").focus()`);
    await send("Input.dispatchKeyEvent", { type: "keyDown", key: "Escape", code: "Escape", windowsVirtualKeyCode: 27 });
    await send("Input.dispatchKeyEvent", { type: "keyUp", key: "Escape", code: "Escape", windowsVirtualKeyCode: 27 });
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: cellsX, y: rect.y + 6 + rowHeight * 6.5 });
    await sleep(100);
    const escTip = await evaluate(`(() => { const t = document.querySelector(".tip"); return t && t.style.display === "block" ? t.textContent : ""; })()`);
    check("Escape shows every row again", /Mod G/.test(escTip), escTip.slice(0, 60));

    // Keyboard: Down, Down, Enter picks the second row, and Escape shows every row again.
    const press = async (name, code) => {
        await send("Input.dispatchKeyEvent", { type: "keyDown", key: name, code: name, windowsVirtualKeyCode: code });
        await send("Input.dispatchKeyEvent", { type: "keyUp", key: name, code: name, windowsVirtualKeyCode: code });
    };
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: 5, y: 5 });
    await sleep(100);
    await measure();
    await evaluate(`document.querySelector("article.panel.heatmap canvas").focus()`);
    await press("ArrowDown", 40);
    await press("ArrowDown", 40);
    await press("Enter", 13);
    await sleep(150);
    const keyed = await tipAt(cellsX, rect.y + rect.h / 2);
    check("keyboard: Down, Down, Enter shows only the second row", /Mod B/.test(keyed), keyed.slice(0, 60));
    await press("Escape", 27);
    await sleep(150);
    const keyedAll = await tipAt(cellsX, rect.y + 6 + rowHeight * 6.5);
    check("keyboard: Escape shows every row again", /Mod G/.test(keyedAll), keyedAll.slice(0, 60));

    // Drag: zooms the board.
    await measure();
    const before = await evaluate(`window.__requests.length`);
    const y = rect.y + 6 + rowHeight * 3.5;
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: rect.x + rect.w * 0.30, y });
    await mouse("mousePressed", rect.x + rect.w * 0.30, y);
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: rect.x + rect.w * 0.45, y, buttons: 1 });
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: rect.x + rect.w * 0.60, y, buttons: 1 });
    await shot("heat-4-dragging");
    await mouse("mouseReleased", rect.x + rect.w * 0.60, y);
    await sleep(800);
    const requests = await evaluate(`window.__requests.slice(${before})`);
    const zoomed = requests.find(request => /from=\d+&to=\d+/.test(request));
    check("dragging a heatmap asks for that stretch (from and to)", !!zoomed, zoomed ?? requests.join(" | "));
    if (zoomed) {
        const [, from, to] = zoomed.match(/from=(\d+)&to=(\d+)/);
        const span = Number(to) - Number(from);
        check("zoomed stretch is about 30% of the 3600 s shown", span > 800 && span < 1500, `${span} s`);
    }
    const resetShown = await evaluate(`!document.querySelector("#reset").hidden`);
    check("Reset zoom button appears", resetShown);

    // Double click resets.
    rect = await rectOf("article.panel.heatmap canvas");
    await send("Input.dispatchMouseEvent", { type: "mousePressed", x: cellsX, y: rect.y + 30, button: "left", clickCount: 1 });
    await send("Input.dispatchMouseEvent", { type: "mouseReleased", x: cellsX, y: rect.y + 30, button: "left", clickCount: 1 });
    await send("Input.dispatchMouseEvent", { type: "mousePressed", x: cellsX, y: rect.y + 30, button: "left", clickCount: 2 });
    await send("Input.dispatchMouseEvent", { type: "mouseReleased", x: cellsX, y: rect.y + 30, button: "left", clickCount: 2 });
    await sleep(600);
    const resetHidden = await evaluate(`document.querySelector("#reset").hidden`);
    check("double click resets the zoom", resetHidden);

    // A drag that lets go beyond the canvas still zooms to its edge.
    rect = await rectOf("article.panel.heatmap canvas", 1);
    const beforeOutside = await evaluate(`window.__requests.length`);
    const yOutside = rect.y + 30;
    const beyond = rect.x + rect.w + 120;
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: rect.x + rect.w * 0.3, y: yOutside });
    await mouse("mousePressed", rect.x + rect.w * 0.3, yOutside);
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: rect.x + rect.w * 0.6, y: yOutside, buttons: 1 });
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: beyond, y: yOutside, buttons: 1 });
    await mouse("mouseReleased", beyond, yOutside);
    await sleep(800);
    const outside = (await evaluate(`window.__requests.slice(${beforeOutside})`)).find(request => /from=\d+&to=\d+/.test(request));
    check("a drag released beyond the canvas zooms to its edge", !!outside && Number(outside.match(/to=(\d+)/)[1]) > Date.now() / 1000 - 150, outside ?? "no from/to request");
    await evaluate(`document.querySelector("#reset").click()`);
    await sleep(500);

    // One drag across a time chart asks for the board once, not once for each chart that shares the cursor.
    const chart = await evaluate(`(() => {
        const all = [...document.querySelectorAll(".uplot .u-over")].sort((a, b) => b.getBoundingClientRect().width * b.getBoundingClientRect().height - a.getBoundingClientRect().width * a.getBoundingClientRect().height);
        const element = all[0];
        element.scrollIntoView({ block: "center" });
        const box = element.getBoundingClientRect();
        return { x: box.x, y: box.y, w: box.width, h: box.height, charts: all.length };
    })()`);
    await sleep(300);
    const beforeChart = await evaluate(`window.__requests.length`);
    const yChart = chart.y + chart.h / 2;
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: chart.x + chart.w * 0.3, y: yChart });
    await mouse("mousePressed", chart.x + chart.w * 0.3, yChart);
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: chart.x + chart.w * 0.45, y: yChart, buttons: 1 });
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: chart.x + chart.w * 0.6, y: yChart, buttons: 1 });
    await mouse("mouseReleased", chart.x + chart.w * 0.6, yChart);
    await sleep(1200);
    const chartRequests = (await evaluate(`window.__requests.slice(${beforeChart})`)).filter(request => /from=\d+&to=\d+/.test(request));
    check("one drag across a time chart asks for the board once", chartRequests.length === 1, `${chartRequests.length} requests, ${chart.charts} charts on the page`);
    await evaluate(`document.querySelector("#reset").click()`);
    await sleep(500);

    // ---- Treemap
    // The first treemap in the page with synthetic data.
    const tree = await rectOf("article.panel.treemap canvas");
    await shot("tree-1-start");

    async function tipAt(x, y) {
        await send("Input.dispatchMouseEvent", { type: "mouseMoved", x, y });
        await sleep(120);
        return evaluate(`(() => { const t = document.querySelector(".tip"); return t && t.style.display === "block" ? t.textContent : ""; })()`);
    }

    // Find a point inside a child box of the first group: sweep a grid and read tooltips.
    let opened = null;
    for (let fy = 0.1; fy < 0.95 && !opened; fy += 0.08) {
        for (let fx = 0.05; fx < 0.95 && !opened; fx += 0.08) {
            const text = await tipAt(tree.x + tree.w * fx, tree.y + tree.h * fy);
            if (/Click to open/.test(text)) opened = { fx, fy, text };
        }
    }
    check("a part of a mod offers to open its mod", !!opened, opened?.text.slice(0, 80) ?? "");

    if (opened) {
        const name = opened.text.match(/Click to open (.+?)\./)[1];
        await click(tree.x + tree.w * opened.fx, tree.y + tree.h * opened.fy);
        await sleep(200);
        await shot("tree-2-opened");
        const crumb = await tipAt(tree.x + 20, tree.y + 11);
        check("opening shows a way back along the top", /Back to every box/.test(crumb), crumb.slice(0, 60));

        // Inside, a part now has no further box to open.
        const inside = await tipAt(tree.x + tree.w * 0.5, tree.y + tree.h * 0.6);
        check("opened box shows only its own parts", inside !== "" && !/Click to open/.test(inside) && !/Lone Entry/.test(inside), `${name}: ${inside.slice(0, 70)}`);

        // The name along the top goes back.
        await click(tree.x + 14, tree.y + 11);
        await sleep(200);
        let back = "";
        for (let fy = 0.2; fy < 0.9 && !/Lone Entry|Click to open/.test(back); fy += 0.1) back = await tipAt(tree.x + tree.w * 0.9, tree.y + tree.h * fy);
        check("the top name goes back to every box", /Lone Entry|Click to open/.test(back), back.slice(0, 60));

        // Open again, then Escape.
        await click(tree.x + tree.w * opened.fx, tree.y + tree.h * opened.fy);
        await evaluate(`document.querySelector("article.panel.treemap canvas").focus()`);
        await send("Input.dispatchKeyEvent", { type: "keyDown", key: "Escape", code: "Escape", windowsVirtualKeyCode: 27 });
        await send("Input.dispatchKeyEvent", { type: "keyUp", key: "Escape", code: "Escape", windowsVirtualKeyCode: 27 });
        await sleep(150);
        const again = await tipAt(tree.x + tree.w * opened.fx, tree.y + tree.h * opened.fy);
        check("Escape goes back up", /Click to open/.test(again), again.slice(0, 60));
    }

    // Keyboard: Right picks the first box, Enter opens it when it has parts, and Escape goes back.
    await evaluate(`document.querySelectorAll("article.panel.treemap canvas")[0].focus()`);
    await press("ArrowRight", 39);
    await press("Enter", 13);
    await sleep(150);
    const keyCrumb = await tipAt(tree.x + 18, tree.y + 11);
    check("keyboard: Right then Enter opens the first box", /Back to every box/.test(keyCrumb), keyCrumb.slice(0, 50));
    await press("Escape", 27);
    await sleep(150);
    const keyBack = await tipAt(tree.x + 18, tree.y + 11);
    check("keyboard: Escape goes back up", !/Back to every box/.test(keyBack), keyBack.slice(0, 50));

    // The board survives a refresh while something is opened.
    await click(tree.x + tree.w * (opened?.fx ?? 0.3), tree.y + tree.h * (opened?.fy ?? 0.3));
    const beforeRefresh = await evaluate(`window.__requests.length`);
    await sleep(3500);
    check("the board asked again while the box was open", await evaluate(`window.__requests.length`) > beforeRefresh);
    await shot("tree-3-after-refresh");
    const crumbStill = await tipAt(tree.x + 20, tree.y + 11);
    check("an opened box stays open through a refresh", /Back to every box/.test(crumbStill), crumbStill.slice(0, 50));

    check("no errors in the page", !consoleMessages.some(message => /exception|Uncaught|TypeError|ReferenceError/i.test(message)), consoleMessages.slice(0, 2).join(" ; "));
} catch (error) {
    check("driver ran to the end", false, String(error.stack ?? error));
} finally {
    try { await send("Browser.close"); } catch { /* already gone */ }
    chrome.kill();
    await sleep(500);
    rmSync(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
    const failed = results.filter(result => !result.ok).length;
    console.log(`\n${results.length - failed} passed, ${failed} failed`);
    process.exit(failed === 0 ? 0 : 1);
}
