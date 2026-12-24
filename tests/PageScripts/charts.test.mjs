// Run with: node --test "tests/PageScripts/*.test.mjs"
import assert from "node:assert/strict";
import { before, test } from "node:test";
import { Element, load, until } from "./browser.mjs";

// What the charts showed at each step.
const seen = {};

before(async () => {
    globalThis.uPlot = class {
        constructor() {
            this.root = { isConnected: true };
            this.over = new Element("div");
        }
        setData() {}
        setSize() {}
        destroy() {}
    };
    globalThis.uPlot.paths = { spline: () => undefined };
    globalThis.ResizeObserver = class {
        observe() {}
        disconnect() {}
    };

    const numbers = {};
    const box = id => {
        numbers[id] = new Element("details", { "data-chart-numbers": id }, [new Element("div", { class: "monitor-numbers-body" })]);
        numbers[id].open = true;
        return new Element("figure", {}, [new Element("div", { "data-chart": id }), numbers[id]]);
    };
    const root = new Element("div", {}, [box("costs"), box("online")]);
    const shell = new Element("div", { "data-theme": "" }, [root]);
    shell.dataset.theme = "dark";
    globalThis.getComputedStyle = element => ({
        color: element === root ? "red" : shell.dataset.theme + "-ink",
        colorScheme: "normal",
        getPropertyValue: () => "",
    });

    const body = id => numbers[id].children[0].innerHTML;
    const keys = () => root.querySelectorAll(".monitor-marker-key").length;
    const line = (name, values) => ({ name, color: "c", values });
    const day = Date.UTC(2026, 10, 15, 12) / 1000;
    const answer = {
        ok: true,
        status: 200,
        headers: { get: () => "application/json" },
        json: async () => ({
            markers: [{ time: day, color: "m", text: "Saved", kind: "Save" }],
            charts: [
                { id: "costs", unit: " ms/f", minimumToShow: 0, times: [day, day + 60], lines: [line("Grid", [1, 2])] },
                {
                    id: "online",
                    unit: "",
                    minimumToShow: 0,
                    times: [day, day + 60, day + 120],
                    rows: ["<Ann>", "Bo"],
                    lines: [line("<Ann>", [0, null, 0]), line("Bo", [null, 1, null])],
                },
            ],
        }),
    };

    // The first address answers at once, and every other one when it's told to.
    let give;
    globalThis.fetch = url => (url === "first" ? Promise.resolve(answer) : new Promise(resolve => { give = resolve; }));

    const script = await load("monitor-charts.js");
    const board = await script.start(root, "/");
    script.show(board, "first", 0);
    await until(() => body("online") !== "");
    seen.first = { costs: body("costs"), online: body("online"), keys: keys() };

    script.show(board, "second", 0);
    seen.waiting = { text: body("costs") + body("online"), hidden: numbers.costs.hidden && numbers.online.hidden, keys: keys() };
    give(answer);
    await until(() => body("online") !== "");
    seen.second = body("costs");

    shell.dataset.theme = "light";
    script.show(board, "third", 0);
    give(answer);
    await until(() => body("online") !== "");
    seen.light = body("costs");
    script.stop(board);
});

test("another address leaves no figures of the one before", () => {
    assert.match(seen.first.costs, /Grid/);
    assert.equal(seen.first.keys, 2);
    assert.deepEqual(seen.waiting, { text: "", hidden: true, keys: 0 });
    assert.equal(seen.second, seen.first.costs);
});

test("switching the theme changes the colours even when its palette is the same", () => {
    assert.match(seen.second, /background:dark-ink/);
    assert.match(seen.light, /background:light-ink/);
});

test("the numbers name the last value for what it is and say who was online when", () => {
    const { costs, online } = seen.first;
    assert.ok(costs.includes('<th scope="col">Latest</th>'));
    assert.ok(!costs.includes(">Now<"));
    assert.ok(online.includes('<th scope="col">First seen</th><th scope="col">Last seen</th>'));
    assert.ok(online.includes("&lt;Ann&gt;</td><td>Nov 15, 12:00</td><td>Nov 15, 12:02</td><td>2 of 3</td>"));
    assert.ok(online.includes("Bo</td><td>Nov 15, 12:01</td><td>Nov 15, 12:01</td><td>1 of 3</td>"));
});
