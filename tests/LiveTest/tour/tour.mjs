// Opens every Monitor page in headless Chrome, clicks through the features, checks what each one shows, and takes screenshots.
//
//   node tour.mjs <screenshot folder> [step]
//
// A step is a feature. It passes when what it should show is on the page, fails when it is not or when the page throws, and the run
// exits with 1 if any step failed. A step name given as the second argument runs only the steps whose names start with it, and several can be given with commas.
// A name that no step starts with fails the run.
// The result of every step is also written to tour-log.txt beside the screenshots.
import { writeFileSync, mkdirSync, existsSync } from "node:fs";
import { join } from "node:path";
import { launch, sleepMs } from "./driver.mjs";
import { auditProblem, isPicked, newIncidents, outcome, prefixesIn, tabNeeds, tabProblems } from "./outcome.mjs";

const out = process.argv[2];
const only = prefixesIn(process.argv[3]);
const server = "monitorlive";
const page = await launch(out);
const log = [];
const ran = [];
let n = 1;
let failures = 0;

const shot = (name, opts) => page.shot(`${String(n++).padStart(2, "0")}-${name}`, opts);
const text = () => page.evaluate("document.body.innerText");
const tab = t => page.go(`/monitor?tab=${t}&minutes=60&server=${server}`, 4500);
const count = selector => page.evaluate(`document.querySelectorAll(${JSON.stringify(selector)}).length`);
const buttons = label => page.evaluate(`[...document.querySelectorAll("button")].filter(b => b.innerText.trim() === ${JSON.stringify(label)}).length`);
// The Chat page keeps only its latest rows, and an old reply can look exactly like a new one, so lines are never counted.
// A command is found by its own row, which says what was typed and when, and what follows that row is its reply.
const chatRows = () => page.evaluate(`[...document.querySelectorAll(".admin-chat-row")].map(r => r.innerText)`);
const chatEcho = (rows, command) => { for (let i = rows.length - 1; i >= 0; i--) if (rows[i].split("\n").slice(1).join("\n").trim() === `[Console] Server: ${command}`) return i; return -1; };
const chatText = row => row.split("\n").slice(1).join("\n").replace(/^\[Console\] Server: ?/, "");
let lastChat = "";
// Types a command on the Chat page, waits until its reply satisfies done (or the time is up), and returns the reply.
async function chatAsk(command, done, within = 20000) {
    const earlier = await chatRows();
    const earlierRow = earlier[chatEcho(earlier, command)];
    // The same command typed twice in one second would have the same row.
    if (command === lastChat) await sleepMs(1200);
    lastChat = command;
    expect(await page.fill(".chat-console-card input[list]", command, 0), `no command box on the Chat page for ${command}`);
    await sleepMs(500);
    expect(await page.clickText("button", "Run"), `no Run button for ${command}`);
    const until = Date.now() + within;
    let added = "";
    while (Date.now() < until) {
        await sleepMs(500);
        const rows = await chatRows();
        const at = chatEcho(rows, command);
        if (at >= 0 && rows[at] !== earlierRow) {
            added = rows.slice(at + 1).map(chatText).join("\n");
            if (done(added)) break;
        }
    }
    return added;
}
function expect(condition, message) {
    if (!condition) throw new Error(message);
}

// Looks until there is something to see or the time is up, and returns what it saw last.
async function waitFor(look, within) {
    const until = Date.now() + within;
    for (;;) {
        const seen = await look();
        if (seen || Date.now() >= until) return seen;
        await sleepMs(500);
    }
}

// The page's figures by name, and the cells of every row of its tables by the table's name. Quasar has written a table's name on the table itself, and
// before that on the box around it.
const figures = () => page.evaluate(`Object.fromEntries([...document.querySelectorAll(".monitor-surface .monitor-stat")].map(s => [s.querySelector("span")?.textContent.trim(), s.querySelector("b")?.textContent.trim() ?? ""]))`);
const tables = () => page.evaluate(`Object.fromEntries([...document.querySelectorAll(".monitor-surface table")].map(t => { const box = t.closest(".quasar-table-wrap"); return [t.getAttribute("aria-label") ?? box?.getAttribute("label") ?? box?.getAttribute("aria-label") ?? "", [...t.tBodies].flatMap(b => [...b.rows]).map(r => [...r.cells].map(c => c.textContent.trim()))]; }))`);
const notices = () => page.evaluate(`[...document.querySelectorAll(".monitor-surface .quasar-notice")].map(n => n.textContent.trim()).join(" | ")`);

// A comparison shows these three once it has worked. When it is refused, the page says why.
async function compared() {
    const wanted = ["Sim speed", "Frame average", "Frame worst"];
    const shown = await waitFor(async () => { const all = await figures(); return wanted.every(label => /\d/.test(all[label] ?? "")) ? all : null; }, 30000);
    expect(shown, `the comparison does not show ${wanted.join(", ")}. The page says: ${await notices() || "nothing"}`);
    return wanted.map(label => `${label} ${shown[label]}`).join(", ");
}

async function step(name, fn) {
    if (!isPicked(name, only)) return;
    ran.push(name);
    page.step = name;
    try {
        const note = await fn();
        log.push(`PASS  ${name}${note ? "  " + note : ""}`);
        console.log("PASS", name, note ?? "");
    } catch (error) {
        failures++;
        const message = String(error.message ?? error).slice(0, 1500);
        log.push(`FAIL  ${name}  ${message}`);
        console.log("FAIL", name, message);
        try { await shot(`FAILED-${name}`); } catch { /* ignore */ }
    }
}

const dialog = () => page.evaluate(`(() => { const d = document.querySelector("dialog"); return d ? { open: d.open, modal: d.matches(":modal"), named: !!(d.getAttribute("aria-labelledby") || d.getAttribute("aria-label")), text: d.innerText, active: document.activeElement?.innerText.trim() || document.activeElement?.getAttribute("aria-label") } : null; })()`);
// The settings' sections are Quasar's own disclosures, which follow a details element that was opened from outside.
const settingsParts = ".monitor-settings-list > details, details.monitor-settings-one";
const settingsOpen = () => page.evaluate(`document.querySelectorAll(${JSON.stringify(settingsParts)}).forEach(d => d.open = true)`);
const saveIn = heading => page.evaluate(`(() => { const d = [...document.querySelectorAll(${JSON.stringify(settingsParts)})].find(x => new RegExp(${JSON.stringify(heading)}, "i").test(x.querySelector("summary")?.innerText ?? "")); const b = [...d.querySelectorAll("button")].find(x => /^save/i.test(x.innerText.trim())); b.scrollIntoView({ block: "center" }); b.click(); })()`);
const webhookBox = 'input[type=password], input[placeholder*="webhook" i], input[placeholder*="discord" i]';
const saveWebhook = () => page.evaluate(`(() => { const box = document.querySelector(${JSON.stringify(webhookBox)}); const b = [...box.closest("details").querySelectorAll("button")].find(x => /^save/i.test(x.innerText.trim())); b.scrollIntoView({ block: "center" }); b.click(); return !!b; })()`);

try {
    // ---- Getting in: Quasar must treat this browser as a trusted one, or every page below is its sign-in page.
    await step("open-monitor", async () => {
        await page.go("/monitor", 5000);
        await shot("monitor-opens");
        expect(page.url().includes("/monitor"), `Quasar sent the browser to ${page.url()}, not to Monitor`);
        // Quasar's own menu says Monitor too, and the heading is there before the page has an answer. The tabs are drawn only with a server.
        const own = await page.evaluate(`document.querySelector(".monitor-surface")?.textContent ?? ""`);
        expect(own.includes("Overview"), `Monitor's page has no tabs. It says: ${own.replace(/\s+/g, " ").trim().slice(0, 300)}`);
    });

    // ---- Runs: start a measuring run, watch it, read its report
    await step("runs-start", async () => {
        await tab("Runs");
        await shot("runs-before", { full: true });
        expect(await buttons("Start run") === 1, "no Start run button");
        await page.fill("input[type=number]", "10", 0);
        await page.clickText("button", "Start run");
        await sleepMs(3000);
        await shot("runs-measuring");
        expect((await text()).includes("Measuring"), "the button never said Measuring");
        await sleepMs(16000);
        await shot("runs-first-result", { full: true });
        const t = await text();
        expect(await buttons("View") >= 1, "no saved run is listed after the run");
        expect(t.includes("Run of") && t.includes("started by"), "the run's report is not shown");
        expect(t.includes("Grids") && t.includes("Scripts"), "the report has no Grids and Scripts lists");
        return `${await buttons("View")} saved run(s)`;
    });
    await step("runs-second", async () => {
        const before = await buttons("View");
        await page.clickText("button", "Start run");
        await sleepMs(17000);
        await shot("runs-two-listed", { full: true });
        expect(await buttons("View") === before + 1, "the second run did not add a saved run");
    });
    await step("runs-compare", async () => {
        // The row's Compare button, not the Compare tab in the navigation bar: it shows the run beside the one that is open.
        expect(await page.clickText('button[aria-label^="Compare the run"]:not([disabled])', "Compare", 0), "no Compare button in a row");
        await sleepMs(3500);
        await shot("runs-compare-with-baseline", { full: true });
        const t = await text();
        expect(t.includes("Comparing with the run from"), "the run was not compared with the one shown");
        expect(t.includes("Sim speed") && t.includes("Frame average") && t.includes("Frame worst"), "the comparison does not show the sim speed and frame figures");
    });
    await step("runs-delete", async () => {
        await tab("Runs");
        const before = await buttons("View");
        expect(await page.clickText("button", "Delete", 0), "no Delete button");
        await sleepMs(1200);
        await shot("runs-delete-question");
        const d = await dialog();
        expect(d?.open && d.modal, "the question is not a modal dialog");
        expect(d.named, "the dialog has no name");
        expect(d.text.includes("can't be undone"), "the dialog does not say it can't be undone");
        // Quasar's dialog puts the focus on its first button, which closes it. Either way, Enter must not delete.
        expect(["Cancel", "Close dialog"].includes(d.active), `focus is on '${d.active}', not on a button that cancels`);
        await page.clickText("dialog button", "Cancel");
        await sleepMs(800);
        await shot("runs-delete-cancelled");
        expect(!(await dialog())?.open, "Cancel did not close the dialog");
        expect(await buttons("View") === before, "Cancel deleted a run");
        await page.clickText("button", "Delete", 0);
        await sleepMs(1000);
        await page.clickText("dialog button", "Delete");
        await sleepMs(3000);
        await shot("runs-deleted");
        expect(await buttons("View") === before - 1, "confirming did not delete exactly one run");
    });

    // ---- Inside: search for a method that runs on every frame, look inside it, then look inside one of the calls it made.
    // A method that never runs reads 0 calls and says so, so a result only counts when it has calls and names what was called.
    const calls = () => page.evaluate(`parseFloat(document.querySelector(".monitor-stat b")?.innerText ?? "0")`);
    // Waits for the look that was just started. The last result goes when one starts, so what shows after the timing is this one's.
    async function lookedInside(shotOfTiming) {
        const timing = async () => (await text()).includes("Timing what ");
        expect(await waitFor(timing, 15000), `the page never said it was timing. It says: ${await notices() || "nothing"}`);
        if (shotOfTiming) await shot(shotOfTiming, { full: true });
        const done = await waitFor(async () => !(await timing()) && /\d/.test((await figures())["Timing added"] ?? ""), 60000);
        expect(done, `no result was shown. The page says: ${await notices() || "nothing"}`);
    }
    const click = label => page.evaluate(`(() => { const b = document.querySelector('button[aria-label="Look inside ${label}"]'); if (b) b.click(); return !!b; })()`);
    await step("inside", async () => {
        await tab("Inside");
        await shot("inside-roots", { full: true });
        await page.fill("input[type=search]", "MyPhysics.Simulate");
        await page.clickText("button", "Search");
        await sleepMs(3500);
        await shot("inside-search-results", { full: true });
        await page.fill("input[type=number]", "8", 0);
        expect(await click("MyPhysics.Simulate"), "the search did not list MyPhysics.Simulate");
        await sleepMs(3500);
        await shot("inside-timing");
        expect((await text()).includes("Timing what MyPhysics.Simulate calls"), "the page did not say it was timing");
        await sleepMs(13000);
        await shot("inside-result", { full: true });
        let body = await text();
        expect(body.includes("Timing added"), "no result was shown");
        expect(!body.includes("It never ran"), "MyPhysics.Simulate runs on every frame, and Look inside says it never ran");
        expect(await calls() > 0, "Look inside counted no calls of MyPhysics.Simulate");
        expect(body.includes("MyPhysics.SimulateInternal"), "the result does not list MyPhysics.SimulateInternal, which Simulate calls");
        expect(await click("MyPhysics.SimulateInternal"), "the result has no Look inside for MyPhysics.SimulateInternal");
        await sleepMs(13000);
        await shot("inside-callee", { full: true });
        body = await text();
        expect(body.includes("Timing added") && !body.includes("It never ran"), "looking inside the call did not give a result");
        expect(await calls() > 0, "Look inside counted no calls of MyPhysics.SimulateInternal");
    });

    // ---- Player commands: !monitor mine and !monitor test answer only a player who is in the game, and the test server has no game client.
    // The probe plugin (tests/LiveTest/probe) puts one player inside the server, with grids, and runs Monitor's commands as that player through Magnetar's own command runner.
    await step("player-commands", async () => {
        await page.go("/chat", 5000);
        const ask = chatAsk;
        const has = (...words) => added => words.every(word => added.includes(word));
        async function run(command, expected, within) {
            const added = await ask(command, has(...expected), within);
            const missing = expected.filter(word => !added.includes(word));
            expect(missing.length === 0, `${command} did not reply with ${missing.map(w => `'${w}'`).join(", ")}. It said: ${added.slice(0, 600)}`);
            return added;
        }
        // A reply that only says to wait is not an answer. Other measurements and the settling of a run can hold a command back for a while.
        async function untilAnswered(command, answered) {
            let added = "";
            for (let tries = 0; tries < 12; tries++) {
                added = await ask(command, a => /message\(s\)/.test(a), 15000);
                if (answered(added)) return added;
                expect(/again in|busy|Try again/i.test(added), `${command} gave neither an answer nor a wait: ${added.slice(0, 600)}`);
                await sleepMs(10000);
            }
            throw new Error(`${command} was still being held back after two minutes: ${added.slice(0, 600)}`);
        }

        await run("!probe player", ["the game finds the player by Steam id: True, same identity: True", "grids owned: 3", "grid: pb-light"]);
        await untilAnswered("!probe as monitor mine", a => a.includes("Your grids"));
        // The wait is 5 seconds, and the Chat page can take longer than that to show a reply. So once the first wait is over, the command is sent
        // twice without waiting for an answer in between.
        await sleepMs(6000);
        await ask("!probe as monitor mine", () => true, 0);
        const mine = await ask("!probe as monitor mine", a => a.includes("again in"), 30000);
        await shot("player-mine");
        expect(mine.includes("You can ask again in"), `a second !monitor mine straight away was not held back: ${mine.slice(0, 400)}`);
        await run("!probe as monitor status", ["You do not have permission"]);
        await run("!probe as monitor test", ["Sit at the controls of your grid, or name it"]);
        await run("!probe as monitor test No Such Grid", ["No grid of yours has exactly that name"]);
        await sleepMs(6000);
        const started = await untilAnswered("!probe as monitor test pb-light", a => a.includes("Measuring 'pb-light'"));
        await shot("player-test-started");
        expect(/for \d+ s/.test(started), `the test did not say how long it would run: ${started.slice(0, 400)}`);
        let result = "";
        for (let tries = 0; tries < 24; tries++) {
            await sleepMs(5000);
            result = await ask("!probe replies", a => /\d+ message\(s\)/.test(a), 6000);
            if (/[2-9] message\(s\)/.test(result)) break;
        }
        await shot("player-test-result");
        expect(/[2-9] message\(s\)/.test(result), `the player's test never sent its result: ${result.slice(0, 600)}`);
        expect(result.includes("pb-light"), `the result does not name the grid: ${result.slice(0, 600)}`);
        return result.split("\n").join(" | ").slice(0, 2000);
    });

    // ---- Examples: the example plugin costs 2 ms in every frame, so the plugin lists have something in them.
    await step("examples-burn", async () => {
        await page.go("/chat", 5000);
        const said = await chatAsk("!probe burn 2", a => a.includes("2.0 ms"));
        expect(said.includes("2.0 ms"), `the example plugin was not switched on: ${said}`);
    });

    await step("examples-owners", async () => {
        await page.go("/chat", 5000);
        const said = await chatAsk("!monitor mods --secs=5", a => a.includes("### Mods and plugins"), 60000);
        return said.split("\n").filter(l => /Mod:|Plugin:|Game/.test(l)).join(" | ");
    });

    // ---- Examples: runs the commands that the wiki's guides show, and saves each reply as text in <screenshots>/examples. It is not part of the
    // default run (name it to run it: node tour.mjs <folder> examples). The wiki's example replies are copied from these files, so they are real.
    await step("examples", async () => {
        await page.go("/chat", 5000);
        mkdirSync(join(out, "examples"), { recursive: true });
        const rows = () => page.evaluate(`[...document.querySelectorAll(".admin-chat-row")].map(r => r.innerText)`);
        const reply = row => row.split("\n").slice(1).join("\n").replace(/^\[Console\] Server: ?/, "");
        let saved = 0;
        let kept = 0;
        async function capture(slug, command, { needs = [], within = 90000, quiet = 5000 } = {}) {
            // A reply that is already saved is kept, so a run that stopped part way can be run again. Delete the folder to take them all again.
            if (existsSync(join(out, "examples", `${slug}.txt`))) { kept++; return ""; }
            for (let tries = 0; tries < 8; tries++) {
                const echoOf = list => { for (let i = list.length - 1; i >= 0; i--) if (list[i].split("\n").slice(1).join("\n").trim() === `[Console] Server: ${command}`) return i; return -1; };
                const earlier = await rows();
                const earlierEcho = earlier[echoOf(earlier)];
                const repliesOf = list => { const at = echoOf(list); return at >= 0 && list[at] !== earlierEcho ? list.slice(at + 1) : null; };
                expect(await page.fill(".chat-console-card input[list]", command, 0), `no command box for ${command}`);
                await sleepMs(500);
                expect(await page.clickText("button", "Run"), `no Run button for ${command}`);
                const until = Date.now() + within;
                let last = Date.now();
                let seen = "";
                let all = [];
                while (Date.now() < until) {
                    await sleepMs(1000);
                    all = await rows();
                    const fresh = repliesOf(all);
                    const now = fresh ? fresh.join("|") : "";
                    if (now !== seen) { seen = now; last = Date.now(); }
                    const text = fresh ? fresh.map(reply).join("\n") : "";
                    const waiting = /Measuring|Timing what/.test(text) && !/###/.test(text.split(/Measuring[^\n]*\n|Timing what[^\n]*\n/).slice(1).join("\n"));
                    if (fresh && fresh.length > 0 && !waiting && Date.now() - last >= quiet && needs.every(word => text.includes(word))) break;
                }
                const text = (repliesOf(all) ?? []).map(reply).join("\n---\n");
                if (/another measurement|just ran|try again|busy measuring|already going/i.test(text)) { await sleepMs(15000); continue; }
                expect(needs.every(word => text.includes(word)), `${command} did not reply with ${needs.map(w => `'${w}'`).join(", ")}: ${text.slice(0, 500)}`);
                writeFileSync(join(out, "examples", `${slug}.txt`), `${command}\n\n${text}\n`);
                saved++;
                return text;
            }
            throw new Error(`${command} was still held back after several tries`);
        }
        await capture("howto", "!monitor howto");
        await capture("status", "!monitor status", { needs: ["Status"] });
        await capture("sim", "!monitor sim", { needs: ["Sim speed"] });
        await capture("frames", "!monitor frames", { needs: ["Frame time"] });
        await capture("net", "!monitor net", { needs: ["Network"] });
        await capture("census", "!monitor census", { needs: ["census"] });
        await capture("top-grids", "!monitor top grids", { needs: ["Background grids"] });
        await capture("top-scripts", "!monitor top scripts");
        await capture("top-blocktypes", "!monitor top blocktypes");
        await capture("health", "!monitor health");
        await capture("patches", "!monitor patches");
        await capture("diagnose", "!monitor diagnose --secs=10", { needs: ["Diagnosis"] });
        await capture("grids", "!monitor grids --secs=10", { needs: ["Grids"] });
        await capture("grids-details", "!monitor grids --secs=10 --details", { needs: ["Grids"] });
        await capture("scripts", "!monitor scripts --secs=10", { needs: ["Scripts"] });
        await capture("blocktypes", "!monitor blocktypes --secs=10", { needs: ["Block types"] });
        await capture("blocks", "!monitor blocks --secs=10", { needs: ["Block definitions"] });
        await capture("players", "!monitor players --secs=10");
        await capture("mods", "!monitor mods --secs=10", { needs: ["Mods"] });
        await capture("rpcs", "!monitor rpcs --secs=10");
        await capture("session", "!monitor session --secs=10", { needs: ["Session"] });
        await capture("entities", "!monitor entities --secs=10");
        await capture("logic", "!monitor logic --secs=10");
        await capture("callbacks", "!monitor callbacks --secs=10");
        await capture("physics", "!monitor physics --secs=10", { needs: ["Physics"] });
        // Options, one at a time. 510000000000000059 is the grid pb-single, whose id is the same in every world the kit makes.
        await capture("opt-grids-top", "!monitor grids --secs=5 --top=3", { needs: ["Grids"] });
        await capture("opt-grids-noblocks", "!monitor grids --secs=5 --noblocks --top=5", { needs: ["Grids"] });
        await capture("opt-grids-player", "!monitor grids --secs=5 --player=LivePlayer --top=5", { needs: ["Grids"] });
        await capture("opt-grids-faction", "!monitor grids --secs=5 --faction=SPRT --top=5", { needs: ["Grids"] });
        await capture("opt-grids-block", "!monitor grids --secs=5 --block=Stator --top=5", { needs: ["Grids"] });
        await capture("opt-grids-grid", "!monitor grids --secs=5 --grid=510000000000000059", { needs: ["Grids"] });
        await capture("opt-blocktypes-grid", "!monitor blocktypes --secs=5 --grid=510000000000000059", { needs: ["Block types"] });
        await capture("opt-blocks-block", "!monitor blocks --secs=5 --block=Battery --top=5", { needs: ["Block definitions"] });
        await capture("opt-scripts-player", "!monitor scripts --secs=5 --player=LivePlayer --top=5", { needs: ["Scripts"] });
        await capture("opt-scripts-grid", "!monitor scripts --secs=5 --grid=510000000000000059", { needs: ["Scripts"] });
        await capture("opt-players-top", "!monitor players --secs=5 --top=3", { needs: ["Players"] });
        await capture("opt-factions", "!monitor factions --secs=5", { needs: ["Factions"] });
        await capture("opt-diagnose-top", "!monitor diagnose --secs=5 --top=3", { needs: ["Diagnosis"] });
        await capture("opt-diagnose-details", "!monitor diagnose --secs=5 --top=3 --details", { needs: ["Diagnosis"] });
        await capture("opt-bad-secs", "!monitor grids --secs=abc");
        await capture("opt-bad-option", "!monitor grids --nosuch");
        await capture("opt-bad-switch", "!monitor grids --details=on");
        await capture("top-players", "!monitor top players");
        await capture("top-mods", "!monitor top mods");
        await capture("top-session", "!monitor top session");
        await capture("top-callbacks", "!monitor top callbacks");
        await capture("top-entities", "!monitor top entities");
        await capture("top-bad", "!monitor top nosuch");
        await capture("drill-update", "!monitor drill Game.UpdateInternal --secs=8", { needs: ["Game.UpdateInternal"] });
        await capture("drill-physics", "!monitor drill MyPhysics.Simulate --secs=8", { needs: ["MyPhysics.Simulate"] });
        await capture("drill-plugin", "!monitor drill LiveProbePlugin.Update --secs=8", { needs: ["LiveProbePlugin.Update"] });
        await capture("drill-plugin-1", "!monitor drill 0 --secs=8", { needs: ["###"] });
        await capture("drill-scripts", "!monitor drill MyIngameScriptComponent.UpdateAfterSimulation --secs=8", { needs: ["MyIngameScriptComponent"] });
        // Follow the time down: look inside a method, then inside the biggest call it made, and so on. Row 0 is the biggest.
        await capture("chain-1", "!monitor drill MyPhysics.Simulate --secs=8", { needs: ["MyPhysics.Simulate"] });
        await capture("chain-2", "!monitor drill 0 --secs=8", { needs: ["###"] });
        await capture("chain-3", "!monitor drill 0 --secs=8", { needs: ["###"] });
        await capture("chain-4", "!monitor drill 0 --secs=8", { needs: ["###"] });
        await capture("advanced-on", "!monitor advanced allocs on");
        await capture("mods-alloc", "!monitor mods --secs=8 --alloc", { needs: ["Mods and plugins"] });
        await capture("advanced-notrunning-on", "!monitor advanced notrunning on");
        await sleepMs(20000);
        await capture("top-allocs", "!monitor top allocs");
        await capture("scripts-alloc", "!monitor scripts --secs=10 --alloc", { needs: ["Scripts"] });
        await capture("grids-alloc", "!monitor grids --secs=10 --alloc", { needs: ["Grids"] });
        await capture("advanced-off", "!monitor advanced allocs off");
        await capture("advanced-notrunning-off", "!monitor advanced notrunning off");
        // The settings commands, each with its reply, then everything back as it was.
        await capture("set-detail-everything", "!monitor detail everything");
        await capture("set-detail-off", "!monitor detail off");
        await capture("set-detail-grouped", "!monitor detail grouped");
        await capture("set-detail-bad", "!monitor detail nosuch");
        await capture("set-everything-on", "!monitor everything on");
        await capture("set-everything-off", "!monitor everything off");
        await capture("set-watch-off", "!monitor watch off");
        await capture("set-watch-on", "!monitor watch on");
        await capture("set-trigger-off", "!monitor trigger off");
        await capture("set-trigger-on", "!monitor trigger on");
        await capture("set-debug-on", "!monitor debug on");
        await capture("set-debug-off", "!monitor debug off");
        await capture("set-advanced", "!monitor advanced");
        await capture("set-stop-nothing", "!monitor stop");
        await capture("set-cleangps", "!monitor cleangps");
        if (saved === 0) return `NOTHING NEW: all ${kept} replies were already in examples/ and were kept, so no command was run`;
        return `${saved} replies saved to examples/${kept ? `, and ${kept} that were already there kept` : ""}`;
    });

    // ---- Views: the screens that the wiki's guides show. Not part of the default run (name it to run it: node tour.mjs <folder> views).
    await step("views", async () => {
        const pick = (label, text) => page.pickLabel(label, text);
        const press = selector => page.evaluate(`(() => { const b = document.querySelector(${JSON.stringify(selector)}); if (b) b.click(); return !!b; })()`);

        // Costs: every list
        await tab("Costs");
        await sleepMs(2500);
        for (const [name, slug] of [["Grids", "grids"], ["Block types", "block-types"], ["Block definitions", "block-definitions"], ["Players", "players"], ["Factions", "factions"], ["Session components", "session-components"], ["Scripts", "scripts"], ["Mods and plugins", "mods"]]) {
            expect(await pick("List", name), `the Costs tab has no list called ${name}`);
            await sleepMs(3500);
            await shot(`costs-${slug}`, { full: true });
        }

        // Mods: a mod opened to show its parts
        await tab("Mods");
        await sleepMs(2500);
        expect(await press('button[aria-label="Parts of Plugin: Example plugin"]'), "the Mods tab has no row for the example plugin");
        await press('button[aria-label^="Parts of Mod: WeaponCore"]');
        await sleepMs(1500);
        await shot("mods-opened", { full: true });

        // Tree: every part is open at first. Closing the frame hides what's in it, and opening it brings that back.
        await tab("Tree");
        await sleepMs(2500);
        const treeRows = () => count("table tbody tr");
        const open = await treeRows();
        expect(await press("button.monitor-tree-toggle[aria-expanded=true]"), "the Tree tab has no part to close");
        await sleepMs(1000);
        const closed = await treeRows();
        expect(closed < open, `closing a part of the tree left ${closed} of ${open} rows`);
        expect(await press("button.monitor-tree-toggle[aria-expanded=false]"), "the closed part can't be opened");
        await sleepMs(1000);
        expect(await treeRows() === open, "opening the part again didn't bring its rows back");
        await shot("tree-opened", { full: true });

        await tab("World");
        await sleepMs(3000);
        await shot("world", { full: true });

        // Quasar's own Entities page, with Monitor's column and button
        await page.go("/entities", 6000);
        await shot("entities", { full: true });
        expect(await page.clickText("button", "Profile", 0), "the Entities page has no Profile button");
        const profiled = await waitFor(() => page.evaluate(`document.querySelector(".monitor-profile-note")?.textContent.trim() ?? ""`), 20000);
        expect(profiled.includes("Measuring"), `Profile did not start a run. It says: ${profiled || "nothing"}`);
        await sleepMs(16000);
        await shot("entities-profile", { full: true });

        // The settings, one section at a time
        await tab("Incidents");
        await sleepMs(2500);
        for (const [heading, slug] of [["What counts as lag", "lag"], ["What players can run", "players"], ["History and logs", "history"], ["Advanced", "advanced"], ["Discord alerts", "discord"]]) {
            await page.evaluate(`document.querySelectorAll(${JSON.stringify(settingsParts)}).forEach(d => d.open = new RegExp(${JSON.stringify("^" + heading)}, "i").test(d.querySelector("summary")?.innerText ?? ""))`);
            await sleepMs(800);
            await shot(`settings-${slug}`, { full: true });
        }

        // Compare, around the first event on the list
        await tab("Compare");
        const around = () => page.evaluate(`(() => { const s = [...document.querySelectorAll("select")].find(x => x.options[0]?.text === "Pick an event"); if (!s || s.options.length < 2) return false; s.value = s.options[1].value; s.dispatchEvent(new Event("change", { bubbles: true })); return true; })()`);
        expect(await waitFor(around, 20000), "the Compare tab has no event to pick");
        await compared();
        await sleepMs(1000);
        await shot("compare-event", { full: true });

        // Look inside the example plugin's part, from the Mods tab, which is where a reader would start. Then inside the biggest call it makes.
        await tab("Mods");
        await sleepMs(2500);
        await press('button[aria-label="Parts of Plugin: Example plugin"]');
        await sleepMs(1500);
        expect(await page.clickText("button", "Look inside", 0), "the example plugin's part has no Look inside button");
        // The Mods tab opens the Inside tab with the method found. Starting it is a second click.
        await sleepMs(3500);
        await shot("inside-mod-found", { full: true });
        expect(await press('.quasar-table-wrap button[aria-label^="Look inside"]'), "the Inside tab did not list the method");
        await lookedInside("inside-mod-timing");
        await shot("inside-mod-result", { full: true });
        expect(!(await text()).includes("It never ran"), "Look inside says the example plugin's update never ran");
        expect(await press('.quasar-table-wrap button[aria-label^="Look inside"]'), "the result has no Look inside for a call");
        await lookedInside();
        await shot("inside-mod-callee", { full: true });
        expect(!(await text()).includes("It never ran"), "Look inside says the call it listed never ran");
    });

    // ---- Views: Compare, with the two stretches set by hand: the four minutes before the last two, and the last two.
    // They are short and recent because the server may have been up for only a few minutes, and a stretch with no history is refused.
    await step("views-compare", async () => {
        await tab("Compare");
        await sleepMs(2500);
        // The boxes are on the browser's own clock.
        const now = Date.now();
        const set = (index, minutesAgo) => page.evaluate(`(() => { const i = [...document.querySelectorAll("input[type=datetime-local]")][${index}]; if (!i) return false; const at = new Date(${now - minutesAgo * 60000}); i.value = new Date(at.getTime() - at.getTimezoneOffset() * 60000).toISOString().slice(0, 19); i.dispatchEvent(new Event("input", { bubbles: true })); i.dispatchEvent(new Event("change", { bubbles: true })); return true; })()`);
        expect(await set(0, 6) && await set(1, 2) && await set(2, 2) && await set(3, 0), "the Compare tab has no time boxes");
        expect(await page.evaluate(`(() => { const b = [...document.querySelectorAll("button")].find(x => x.innerText.trim() === "Compare" && x.getAttribute("role") !== "tab"); if (b) b.click(); return !!b; })()`), "no Compare button");
        const shown = await compared();
        await sleepMs(1000);
        await shot("compare-plugin", { full: true });
        return shown;
    });

    // ---- Patches: audit
    await step("patches", async () => {
        await tab("Patches");
        await shot("patches-list", { full: true });
        const boxes = await count('input[type=checkbox][aria-label^="Audit "]');
        expect(boxes >= 10, `only ${boxes} patched methods are listed`);
        // The last audit stays on the page while the next one runs, so this one lasts another time than the one shown.
        const lastAudit = () => page.evaluate(`(() => { const h = [...document.querySelectorAll(".monitor-surface h2")].find(x => x.textContent.trim().startsWith("Last audit")); return h ? { heading: h.textContent.trim(), rows: [...h.closest("section").querySelectorAll("tbody tr")].map(r => [...r.cells].map(c => c.textContent.trim())) } : null; })()`);
        const heading = seconds => `Last audit, over ${seconds} s`;
        const seconds = (await lastAudit())?.heading === heading(8) ? 9 : 8;
        const methods = await page.evaluate(`[...document.querySelectorAll('input[type=checkbox][aria-label^="Audit "]')].slice(0, 2).map(el => { el.click(); return el.getAttribute("aria-label").slice("Audit ".length); })`);
        await sleepMs(800);
        await page.fill("input[type=number]", String(seconds), 0);
        expect(await page.clickText("button", "Audit"), "no Audit button");
        await sleepMs(3500);
        await shot("patches-auditing");
        expect((await text()).includes("Auditing"), "the page did not say it was auditing");
        const audit = await waitFor(async () => { const last = await lastAudit(); return last?.heading === heading(seconds) ? last : null; }, 60000);
        await shot("patches-audit-result", { full: true });
        expect(audit, `the audit of ${seconds} s never showed its result`);
        expect(!(await text()).includes("Auditing, "), "the page still says it is auditing");
        expect(methods.length > 0, "no method was picked for the audit");
        const wrong = methods.map(method => auditProblem(audit.rows, method)).filter(Boolean);
        expect(wrong.length === 0, wrong.join("; "));
    });

    // ---- Settings
    await step("incidents-settings", async () => {
        await tab("Incidents");
        await settingsOpen();
        await sleepMs(800);
        await shot("incidents-settings-open", { full: true });
        expect(await count(settingsParts) >= 5, "the settings sections are missing");
        expect(await count(webhookBox) >= 1, "no webhook box");
        expect(await count(".monitor-surface .quasar-input-hint") >= 10, "the field hints are missing");
    });
    await step("discord-notes", async () => {
        await tab("Incidents");
        await settingsOpen();
        await page.evaluate(`document.querySelector(${JSON.stringify(webhookBox)}).scrollIntoView({ block: "center" })`);
        await saveWebhook(); await sleepMs(1200); await shot("discord-empty-save-note");
        expect((await text()).includes("Paste a webhook URL"), "an empty box was not refused");
        await page.fill(webhookBox, "not a url");
        await saveWebhook(); await sleepMs(1200); await shot("discord-bad-url-note");
        expect((await text()).includes("That isn't a Discord webhook URL"), "a bad address was not refused");
        await page.fill(webhookBox, "https://discord.com/api/webhooks/123456789012345678/abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_");
        await saveWebhook(); await sleepMs(1200); await shot("discord-saved-note");
        expect((await text()).includes("Saved as this server's webhook"), "a good address was not saved");
        await page.clickText("button", "Remove"); await sleepMs(1200); await shot("discord-removed-note");
        expect((await text()).includes("Removed this server's webhook"), "the webhook was not removed");
    });
    await step("advanced-measurements", async () => {
        const boxes = "[...document.querySelectorAll('label')].filter(l => /not running|who allocates/i.test(l.innerText)).map(l => l.querySelector('input[type=checkbox]'))";
        const ticked = () => page.evaluate(`${boxes}.map(c => c?.checked)`);
        // Opens the page anew, so what it shows is what the server has saved.
        async function saved() {
            await tab("Incidents");
            await settingsOpen();
            await waitFor(async () => (await ticked()).length === 2, 20000);
            return ticked();
        }
        async function save(on) {
            await page.evaluate(`${boxes}.forEach(c => { if (c && c.checked !== ${on}) c.click(); })`);
            await sleepMs(500);
            await saveIn("advanced");
            const said = () => page.evaluate(`[...document.querySelectorAll(${JSON.stringify(settingsParts)})].some(d => /advanced/i.test(d.querySelector("summary")?.innerText ?? "") && [...d.querySelectorAll("[role=status]")].some(s => s.textContent.includes("Saved.")))`);
            expect(await waitFor(said, 15000), `turning the two measurements ${on ? "on" : "off"} was not saved`);
        }
        const before = await saved();
        expect(before.length === 2, `the Advanced section has ${before.length} of its two measurements`);
        // One that an earlier run left on would still be on if saving did nothing.
        if (before.some(Boolean)) {
            await save(false);
            expect((await saved()).every(on => on === false), "the two measurements did not stay off after a reload");
        }
        await save(true);
        await shot("advanced-saved");
        const after = await saved();
        expect(after.length === 2 && after.every(on => on === true), "the two measurements did not stay on after a reload");
    });
    // ---- Chat commands: Quasar's Chat page runs a "!" command on the server as an admin, and the reply comes back as console lines.
    // The commands for players alone (mine, test) need a player in the game, so the console is told so and nothing more is checked of them.
    await step("chat-commands", async () => {
        await page.go("/chat", 5000);
        async function run(command, expected, within = 20000) {
            const added = await chatAsk(command, a => expected.every(word => a.includes(word)), within);
            const missing = expected.filter(word => !added.includes(word));
            expect(missing.length === 0, `${command} did not reply with ${missing.map(w => `'${w}'`).join(", ")}`);
        }
        await run("!monitor howto", ["mine shows what your grids cost"]);
        await run("!monitor status", ["### Status", "Sim speed", "Frame p95", "Grids"]);
        await shot("chat-status");
        await run("!monitor sim", ["### Sim speed", "Best", "Worst"]);
        await run("!monitor frames", ["### Frame time", "Left in a frame"]);
        await run("!monitor net", ["### Network", "Sending", "Receiving"]);
        await run("!monitor top grids", ["### Background grids", "rotor-parent"]);
        await run("!monitor census", ["### World census", "Stations"]);
        await shot("chat-census");
        await run("!monitor nosuchcommand", ["Unknown command"]);
        await run("!monitor mine", ["player"]);
        await run("!monitor diagnose", ["Measuring everything for 10 s"]);
        await run("!monitor grids", ["is going"], 8000); // a run is going, so a second one is refused and says so
        await shot("chat-run-refused");
        await sleepMs(12000);
        await run("!monitor physics --secs=5", ["Measuring physics clusters for 5 s"]);
        await sleepMs(8000);
        await shot("chat-physics");
        const all = (await chatRows()).map(chatText).join("\n");
        expect(all.includes("### Diagnosis"), "the diagnose run's result never came back");
        expect(all.includes("### Physics"), "the physics run's result never came back");
    });

    // The incidents listed, newest first, or null while the list is still being read. The list shows 25 at a time.
    const incidents = async () => {
        const rows = (await tables())["Incidents"];
        if (rows) return rows.map(([when, what, lasted]) => ({ when, what, lasted }));
        return (await text()).includes("No lag noticed") ? [] : null;
    };
    const listed = async () => { const rows = await waitFor(incidents, 20000); expect(rows, `the incidents were not listed. The page says: ${await notices() || "nothing"}`); return rows; };
    async function saveLagLimits(p95) {
        await settingsOpen();
        const set = async (label, value) => expect(await page.fillLabel(label, value), "no field " + label);
        // A slow computer can bring sim speed under its usual limit first, so that is set as low as it goes.
        await set("Sim speed under", "0.1");
        await set("Or frame p95 over, in ms", p95);
        await set("For this many seconds", "3");
        await set("Run for this many seconds", "5");
        await set("At most every this many seconds", "60");
        await saveIn("what counts as lag");
        expect(await waitFor(async () => (await text()).includes("Saved."), 15000), "the lag settings were not saved");
    }
    // The incidents there were before the lag watch was set to trip. The new one can open before the next step begins, so they are read here.
    let earlier = null;
    async function provokeLag() {
        await tab("Incidents");
        // Lag that an earlier run provoked never ends by itself, and while it lasts no other incident opens. With the limit off it ends after a minute.
        if ((await listed()).some(incident => incident.lasted === "Still going")) {
            await saveLagLimits("0");
            const over = await waitFor(async () => { const rows = await incidents(); return rows && !rows.some(incident => incident.lasted === "Still going"); }, 180000);
            expect(over, "an earlier incident is still going, so no new one can open");
            await tab("Incidents");
        }
        const before = await listed();
        // A frame p95 over 1 ms is always true, so the watch trips after the seconds in a row.
        await saveLagLimits("1");
        earlier = before;
    }
    await step("lag-settings", async () => {
        await provokeLag();
        await shot("lag-settings-saved");
    });
    await step("lag-incident", async () => {
        if (!earlier) await provokeLag();
        await tab("Incidents");
        // Two alerts are at least the cooldown apart, and the one before can be from when that was five minutes.
        const opened = await waitFor(async () => newIncidents(earlier, await incidents() ?? []).find(incident => incident.what.includes("Frame p95 over")), 330000);
        const rows = await listed();
        const at = rows.findIndex(row => row.when === opened?.when && row.what === opened?.what);
        await shot("incidents-list-with-incident", { full: true });
        expect(opened, `the lag watch opened no new incident. There were ${earlier.length}, and now there are ${rows.length}, the latest: ${rows[0] ? `${rows[0].when} ${rows[0].what}` : "none"}`);
        expect(at >= 0 && await page.clickText('button[aria-label^="View the incident from"]', "View", at), "no View button for the incident");
        // The run comes after the lag was noticed, and the page fills the incident in as its evidence arrives.
        const wanted = [["Worst frames just before", "the incident has no worst frames"], ["Check 1", "the incident has no evidence check"], ["started by Monitor", "no run followed the lag"]];
        await waitFor(async () => { const t = await text(); return wanted.every(([words]) => t.includes(words)); }, 90000);
        await sleepMs(1000);
        await shot("incident-detail", { full: true });
        const t = await text();
        for (const [words, problem] of wanted) expect(t.includes(words), problem);
        return `${opened.when}, ${opened.what}`;
    });

    // ---- Every tab again, with history, Not running and Who allocates on
    for (const [t, needs] of Object.entries(tabNeeds)) {
        await step(`tab-${t}`, async () => {
            await tab(t);
            const own = () => page.evaluate(`document.querySelector(".monitor-surface")?.innerText ?? ""`);
            const problems = async () => tabProblems({ text: await own(), figures: await figures(), tables: await tables(), canvases: await count("canvas") }, needs);
            await waitFor(async () => (await problems()).length === 0, 30000);
            await sleepMs(2500);
            await shot(`tab-${t.toLowerCase()}`, { full: true });
            const wrong = await problems();
            expect(wrong.length === 0, `the ${t} tab does not show what it should: ${wrong.join("; ")}`);
        });
    }
    await step("overview-ranges", async () => {
        for (const m of [5, 360]) {
            await page.go(`/monitor?tab=Overview&minutes=${m}&server=${server}`, 5000);
            await shot(`overview-${m}min`, { full: true });
            expect(await count("canvas") >= 3, `no charts at ${m} minutes`);
        }
    });
    await step("compare", async () => {
        await tab("Compare");
        await page.clickText("button", "Same time yesterday");
        await sleepMs(500);
        await page.evaluate(`[...document.querySelectorAll("button")].filter(b => b.innerText.trim() === "Compare" && b.getAttribute("role") !== "tab").forEach(b => b.click())`);
        await sleepMs(4000);
        await shot("compare-result", { full: true });
        const t = await text();
        expect(!/unhandled error/i.test(t), "the Compare page shows an error");
        // A server that has not been up since yesterday has nothing to compare with, and says so. One that has, shows the comparison.
        expect(t.includes("no history for the first stretch") || t.includes("Frame"), "neither a comparison nor the message that there is no history");
    });

    // ---- The full board
    await step("board", async () => {
        await page.go(`/monitor/board?server=${server}&minutes=60`, 7000);
        await shot("board-top");
        const panels = await count("article.panel");
        expect(panels >= 30, `only ${panels} panels on the board`);
        expect(await count("article.panel.heatmap canvas") >= 3, "the heatmaps are missing");
        expect(await count("article.panel.treemap canvas") >= 3, "the treemaps are missing");
        const height = await page.evaluate("document.documentElement.scrollHeight");
        for (let y = 900, k = 1; y < height && k <= 6; y += 900, k++) {
            await page.evaluate(`window.scrollTo(0, ${y})`);
            await sleepMs(1200);
            await shot(`board-scroll-${k}`);
        }
        await page.evaluate("window.scrollTo(0, 0)");
        await shot("board-full", { full: true });
    });
    await step("board-heatmap-treemap", async () => {
        const rect = async (selector, i = 0) => page.evaluate(`(() => { const el = document.querySelectorAll(${JSON.stringify(selector)})[${i}]; if (!el) return null; el.scrollIntoView({block:"center"}); const r = el.getBoundingClientRect(); return { x: r.x, y: r.y, w: r.width, h: r.height }; })()`);
        const tip = () => page.evaluate(`(() => { const t = document.querySelector(".tip"); return t && t.style.display === "block" ? t.textContent : ""; })()`);
        let r = await rect("article.panel.heatmap canvas", 0);
        expect(r, "no heatmap");
        await sleepMs(500);
        r = await rect("article.panel.heatmap canvas", 0);
        // Towards the right, where the newest history is: a gap from a restart says Not recorded, which is right but shows no value.
        // Each restart leaves a gap, so the hover moves along until it is over a cell that holds a value.
        let hovered = false;
        for (const at of [0.97, 0.94, 0.9, 0.85, 0.8, 0.7, 0.6, 0.5, 0.4, 0.3, 0.2]) {
            await page.hover(r.x + r.w * at, r.y + r.h * 0.3);
            await sleepMs(400);
            if (/ms\/f/.test(await tip())) { hovered = true; break; }
        }
        await shot("heatmap-hover");
        expect(hovered, "the heatmap tooltip shows no ms/f value");
        await page.click(r.x + r.w * 0.8, r.y + r.h * 0.3);
        await sleepMs(500);
        await shot("heatmap-row-focus");
        await page.key("Escape");
        await sleepMs(300);
        await page.drag(r.x + r.w * 0.4, r.y + r.h * 0.5, r.x + r.w * 0.7, r.y + r.h * 0.5);
        await sleepMs(3500);
        await shot("heatmap-drag-zoom");
        expect((await text()).includes("Zoomed"), "dragging across the heatmap did not zoom the board");
        await page.evaluate(`[...document.querySelectorAll("button")].find(b => /reset zoom/i.test(b.innerText))?.click()`);
        await sleepMs(3000);
        let t = await rect("article.panel.treemap canvas", 0);
        expect(t, "no treemap");
        await sleepMs(500);
        t = await rect("article.panel.treemap canvas", 0);
        await page.hover(t.x + t.w * 0.3, t.y + t.h * 0.4);
        await sleepMs(500);
        await shot("treemap-hover");
        expect((await tip()).length > 0, "the treemap tooltip is empty");
        await page.click(t.x + t.w * 0.3, t.y + t.h * 0.4);
        await sleepMs(700);
        await shot("treemap-opened");
        await page.key("Escape");
        await sleepMs(500);
        await shot("treemap-back");
    });
    await step("board-ranges", async () => {
        for (const m of [5, 360, 1440]) {
            await page.go(`/monitor/board?server=${server}&minutes=${m}`, 7000);
            await shot(`board-${m}min`);
            expect(await count("article.panel") >= 20, `the board at ${m} minutes has too few panels`);
        }
    });
    await step("board-all-servers", async () => {
        await page.go(`/monitor/board?minutes=60`, 7000);
        await shot("board-all-servers-top");
        await shot("board-all-servers-full", { full: true });
        expect(await count("article.panel") >= 5, "the all-servers board has too few panels");
        expect((await text()).includes("Monitor live test"), "the server is not on the all-servers board");
    });
    await step("quasar-pages", async () => {
        await page.go("/", 4000);
        await shot("quasar-home");
        await page.go("/monitor", 5000);
        await shot("monitor-landing", { full: true });
        expect(!/unhandled error/i.test(await text()), "the Monitor page shows an error");
    });
    // ---- Accessibility: axe-core on every page, scoped to Monitor's own content. Serious and critical problems fail the run, and every
    // problem found goes to axe-report.json.
    await step("accessibility", async () => {
        const bad = [];
        for (const t of ["Overview", "Tree", "Costs", "Mods", "Network", "World", "Incidents", "Compare", "Patches", "Inside", "Runs"]) {
            await tab(t);
            await sleepMs(2500);
            if (t === "Incidents") await settingsOpen();
            bad.push(...await page.axe(`tab-${t.toLowerCase()}`));
        }
        for (const [label, path] of [["board", `/monitor/board?server=${server}&minutes=60`], ["board-all-servers", "/monitor/board?minutes=60"]]) {
            await page.go(path, 7000);
            bad.push(...await page.axe(label));
        }
        const summary = bad.slice(0, 6).map(v => `${v.page}: ${v.rule} (${v.impact}) on ${v.targets[0] ?? "?"}`).join("; ");
        expect(bad.length === 0, `${bad.length} serious or critical accessibility problem(s): ${summary}`);
        return `${page.violations.length} other finding(s) are in axe-report.json`;
    });
    await step("browser-console", async () => {
        // Named by itself it would have no pages to judge, so it opens them.
        const alone = ran.length === 1;
        if (alone) {
            for (const t of [...Object.keys(tabNeeds), "Incidents", "Compare", "Patches", "Inside", "Runs"]) await tab(t);
            await page.go(`/monitor/board?server=${server}&minutes=60`, 7000);
        }
        const problems = page.messages.filter(m => /exception|error/i.test(m));
        const distinct = [...new Set(problems)];
        expect(problems.length === 0, `${problems.length} problem(s) in the browser console, ${distinct.length} different: ${distinct.slice(0, 3).join(" | ")}`);
        const notes = [];
        if (alone) notes.push("no other step ran, so it opened every tab and the board itself, and nothing on them was clicked");
        if (page.ignored.count > 0) notes.push(`${page.ignored.count} stylesheet refusal(s) came from the screenshot tool and were not counted`);
        return notes.join("; ");
    });
} finally {
    const { passed, text: ending } = outcome(ran, only, failures);
    log.push(ending);
    writeFileSync(`${out}/tour-log.txt`, log.join("\n") + "\n");
    console.log(ending);
    await page.close();
    process.exitCode = passed ? 0 : 1;
}
