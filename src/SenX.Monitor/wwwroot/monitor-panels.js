// Remembers which list panels are open, in this browser only. A panel is a <details data-panel="name">.
const key = name => "monitor.panel." + name;

// Each grid on the page, by the id remember() handed back, with the watcher that gives its new panels their state.
const grids = new Map();
let nextGrid = 1;

function apply(panel) {
    try {
        const saved = localStorage.getItem(key(panel.dataset.panel));
        if (saved !== null)
            panel.open = saved === "1";
    } catch {
        // Storage can be off, as in a private window. Panels then start open.
    }
}

function applyAll(root) {
    if (root.matches && root.matches("details[data-panel]"))
        apply(root);

    if (root.querySelectorAll)
        root.querySelectorAll("details[data-panel]").forEach(apply);
}

// Toggle doesn't bubble, so this listens on the way down.
function saveToggle(event) {
    const panel = event.target;
    if (!(panel instanceof HTMLDetailsElement) || !panel.dataset.panel)
        return;

    // A panel added open says so with a toggle of its own. That can come before its grid is here to give it its saved
    // state, and would then be saved over it.
    if (![...grids.values()].some(grid => grid.root.contains(panel)))
        return;

    try {
        localStorage.setItem(key(panel.dataset.panel), panel.open ? "1" : "0");
    } catch {
        // Storage can be off, as in a private window. The panel's state then isn't remembered.
    }
}

// Returns an id, because the page may no longer be able to name the element when it forgets it.
export function remember(root) {
    applyAll(root);

    // A grid Blazor took away without saying so stops being watched here.
    for (const [id, grid] of grids) {
        if (!grid.root.isConnected)
            forget(id);
    }

    // Panels come and go as results change, so each new one gets its saved state. Only this grid is watched, and only
    // until the page that shows it goes away.
    const watcher = new MutationObserver(records => {
        for (const record of records) {
            for (const node of record.addedNodes) {
                if (node.nodeType === 1)
                    applyAll(node);
            }
        }
    });
    watcher.observe(root, { childList: true, subtree: true });

    if (grids.size === 0)
        document.addEventListener("toggle", saveToggle, true);

    const id = nextGrid++;
    grids.set(id, { root, watcher });
    return id;
}

export function forget(id) {
    const grid = grids.get(id);
    if (!grid)
        return;

    grid.watcher.disconnect();
    grids.delete(id);

    if (grids.size === 0)
        document.removeEventListener("toggle", saveToggle, true);
}
