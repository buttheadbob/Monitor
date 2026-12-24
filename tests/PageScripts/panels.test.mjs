// Run with: node --test "tests/PageScripts/*.test.mjs"
import assert from "node:assert/strict";
import { test } from "node:test";
import { Element, load } from "./browser.mjs";

const grid = name => {
    const panel = new Element("details", { "data-panel": name });
    panel.dataset.panel = name;
    panel.open = true;
    return new Element("div", {}, [panel]);
};

const toggled = root => document.listeners.toggle({ target: root.children[0] });

test("a panel that opens before its grid is known keeps what was saved", async () => {
    const kept = new Map([["monitor.panel.b", "0"]]);
    globalThis.HTMLDetailsElement = Element;
    globalThis.MutationObserver = class {
        observe() {}
        disconnect() {}
    };
    Object.defineProperty(globalThis, "localStorage", {
        configurable: true,
        value: { getItem: name => kept.get(name) ?? null, setItem: (name, value) => kept.set(name, value) },
    });

    const script = await load("monitor-panels.js");
    script.remember(grid("a"));
    const late = grid("b");
    toggled(late);
    assert.equal(kept.get("monitor.panel.b"), "0");

    script.remember(late);
    assert.equal(late.children[0].open, false);

    late.children[0].open = true;
    toggled(late);
    assert.equal(kept.get("monitor.panel.b"), "1");
});

test("a panel added after its grid gets what was saved, until the grid is forgotten", async () => {
    const watchers = [];
    globalThis.HTMLDetailsElement = Element;
    globalThis.MutationObserver = class {
        constructor(changed) {
            this.changed = changed;
            watchers.push(this);
        }

        observe(root, what) {
            this.root = root;
            this.what = what;
        }

        disconnect() {
            this.root = null;
        }
    };
    Object.defineProperty(globalThis, "localStorage", {
        configurable: true,
        value: { getItem: name => name === "monitor.panel.closed" ? "0" : null, setItem() {} },
    });
    // Text between the elements is reported too, and has no panels to look for.
    const added = (watcher, ...nodes) => watcher.changed([{ addedNodes: [{ nodeType: 3 }, ...nodes.map(node => Object.assign(node, { nodeType: 1 }))] }]);

    const script = await load("monitor-panels.js");
    const root = grid("first");
    const id = script.remember(root);
    const [watcher] = watchers;
    assert.equal(watcher.root, root);
    assert.deepEqual(watcher.what, { childList: true, subtree: true });

    // Blazor can add a panel by itself, or inside something else it adds.
    const wrapped = grid("closed");
    const [bare] = grid("closed").children;
    const [unsaved] = grid("unsaved").children;
    added(watcher, wrapped, bare, unsaved);
    assert.equal(wrapped.children[0].open, false);
    assert.equal(bare.open, false);
    assert.equal(unsaved.open, true);

    script.forget(id);
    assert.equal(watcher.root, null);
});
