// The browser driver for the live tour, on Playwright. It keeps the small API the tour was written against (go, shot, clickText, fill,
// hover, click, drag, key, evaluate), and adds axe(), which scans the page with axe-core for accessibility problems.
import { chromium, firefox, webkit } from "playwright";
import AxeBuilder from "@axe-core/playwright";
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";

export const BASE = process.env.BASE ?? "http://127.0.0.1:18080";
export const sleepMs = sleep;

const engines = { chromium, firefox, webkit };

export async function launch(outDir, width = 1500, height = 1000) {
    const name = process.env.MONITOR_LIVE_BROWSER || "chromium";
    if (!Object.hasOwn(engines, name)) throw new Error(`MONITOR_LIVE_BROWSER is '${name}', not one of ${Object.keys(engines).join(", ")}`);
    mkdirSync(outDir, { recursive: true });
    const browser = await engines[name].launch();
    const context = await browser.newContext({ viewport: { width, height }, deviceScaleFactor: 1 });
    const page = await context.newPage();
    const messages = [];
    page.on("pageerror", error => messages.push(`exception: ${error.message}`.slice(0, 300)));
    // Each message says which step was running and where the browser says it came from, so a failure points at its cause.
    // Taking a screenshot makes Playwright add a stylesheet to the page, which the board's strict Content-Security-Policy refuses in WebKit.
    // That refusal belongs to the screenshot tool, so one that arrives while a screenshot is being taken is counted and not treated as a problem.
    let shooting = false;
    const ignored = { count: 0 };
    page.on("console", message => {
        if (message.type() !== "error") return;
        if (shooting && /Refused to apply a stylesheet/.test(message.text())) {
            ignored.count++;
            return;
        }
        const where = message.location();
        messages.push(`[${api.step}] error: ${message.text()} @ ${where.url}:${where.lineNumber}`.slice(0, 420));
    });

    const violations = [];
    const escape = value => value.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

    const api = {
        step: "",
        browserName: name,
        messages,
        violations,
        ignored,
        evaluate: expression => page.evaluate(expression),
        url: () => page.url(),
        async go(path, wait = 3500) {
            await page.goto(path.startsWith("http") ? path : BASE + path, { waitUntil: "load" });
            // Quasar's pages run in the browser, and the first one loads the runtime before it shows anything.
            const ready = /^\/monitor(\?|$)/.test(path) ? ".monitor-surface" : path === "/chat" ? ".chat-console-card" : null;
            if (ready) await page.locator(ready).first().waitFor({ timeout: 90000 })
                .catch(() => { throw new Error(`${path} never showed ${ready}. The browser is at ${page.url()}`); });
            await sleep(wait);
            // Quasar's first-run question about administrator access sits over every page until it is answered.
            if (await page.evaluate(`document.body?.innerText.includes("Set up administrator access") ?? false`)) {
                await page.locator("button:visible").filter({ hasText: /^Cancel/ }).first().click();
                await sleep(700);
            }
        },
        async shot(file, { full = false } = {}) {
            const prefix = name === "chromium" ? "" : `${name}-`;
            shooting = true;
            try {
                await page.screenshot({ path: join(outDir, `${prefix}${file}.png`), fullPage: full });
                await sleep(200);
            } finally {
                shooting = false;
            }
            console.log("shot", prefix + file);
        },
        // Clicks the nth visible element of the selector whose text starts with the given text.
        async clickText(selector, text, index = 0) {
            const items = page.locator(`${selector}:visible`).filter({ hasText: new RegExp("^\\s*" + escape(text), "i") });
            if (await items.count() <= index) return false;
            const item = items.nth(index);
            await item.scrollIntoViewIfNeeded();
            await item.click();
            return true;
        },
        async click(x, y) { await page.mouse.click(x, y); },
        async hover(x, y) { await page.mouse.move(x, y); },
        async drag(x1, y1, x2, y2) {
            await page.mouse.move(x1, y1);
            await page.mouse.down();
            await page.mouse.move(x2, y2, { steps: 8 });
            await page.mouse.up();
        },
        async key(key) { await page.keyboard.press(key); },
        // Sets an input the way a person would: focus, select, type, and leave it, so the page sees the change.
        async fill(selector, value, index = 0) {
            const field = page.locator(selector).nth(index);
            if (await page.locator(selector).count() <= index) return false;
            await field.scrollIntoViewIfNeeded();
            await field.fill(String(value));
            await field.dispatchEvent("change");
            await field.blur();
            return true;
        },
        // The same, for a field with this label, which has to be the whole label.
        async fillLabel(label, value) {
            const field = page.getByLabel(label, { exact: true });
            if (await field.count() !== 1) return false;
            await field.scrollIntoViewIfNeeded();
            await field.fill(String(value));
            await field.blur();
            return true;
        },
        // Picks an entry by its text in the list with this label.
        async pickLabel(label, text) {
            const list = page.getByLabel(label, { exact: true });
            if (await list.count() !== 1 || !(await list.locator("option").allInnerTexts()).some(entry => entry.trim() === text)) return false;
            await list.selectOption({ label: text });
            return true;
        },
        // Scans the page, or the part of it that is Monitor's own, with axe-core. Serious and critical problems are returned so the tour can fail on
        // them, and every problem is kept for the report.
        async axe(label, include = ".monitor-surface, .board") {
            const present = await page.locator(include).count();
            let builder = new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "best-practice"]);
            if (present > 0) builder = builder.include(include);
            const result = await builder.analyze();
            const found = result.violations.map(v => ({
                page: label, rule: v.id, impact: v.impact, help: v.help, url: v.helpUrl,
                targets: v.nodes.slice(0, 5).map(node => node.target.join(" ")), count: v.nodes.length,
            }));
            violations.push(...found);
            return found.filter(v => v.impact === "serious" || v.impact === "critical");
        },
        async close() {
            writeFileSync(join(outDir, `axe-report${name === "chromium" ? "" : "-" + name}.json`), JSON.stringify(violations, null, 1));
            await browser.close();
        },
    };
    return api;
}
