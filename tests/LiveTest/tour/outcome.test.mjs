// Run with: node --test "tests/LiveTest/tour/*.test.mjs"
import assert from "node:assert/strict";
import { test } from "node:test";
import { auditProblem, isPicked, newIncidents, outcome, prefixesIn, tabNeeds, tabProblems } from "./outcome.mjs";

test("a run passes when every step it was asked for ran and none failed", () => {
    assert.deepEqual(outcome(["runs-start", "inside"], ["runs", "inside"], 0), { passed: true, text: "ALL STEPS PASSED" });
    assert.equal(outcome(["runs-start"], [], 0).passed, true);
});

test("a run in which nothing ran fails", () => {
    assert.deepEqual(outcome([], ["nosuch"], 0), { passed: false, text: "NO STEP STARTS WITH nosuch" });
    assert.deepEqual(outcome([], [], 0), { passed: false, text: "NO STEP RAN" });
});

test("a name that matches no step fails the run, even when the others ran", () => {
    assert.deepEqual(outcome(["inside"], ["inside", "nosuch"], 0), { passed: false, text: "NO STEP STARTS WITH nosuch" });
    assert.deepEqual(outcome(["inside"], ["inside", "nosuch"], 1), { passed: false, text: "1 STEP(S) FAILED, NO STEP STARTS WITH nosuch" });
});

test("a failed step fails the run", () => {
    assert.deepEqual(outcome(["inside"], [], 1), { passed: false, text: "1 STEP(S) FAILED" });
});

test("the steps that make the wiki's examples run only when named", () => {
    assert.equal(isPicked("views-compare", []), false);
    assert.equal(isPicked("views-compare", ["views"]), true);
    assert.equal(isPicked("inside", []), true);
    assert.equal(isPicked("inside", ["runs"]), false);
});

test("names are split at the commas", () => {
    assert.deepEqual(prefixesIn("runs, inside,"), ["runs", "inside"]);
    assert.deepEqual(prefixesIn(undefined), []);
});

const world = { text: "Every block type now", figures: {}, tables: { "Block types": [["BatteryBlock", "16", "0"]] }, canvases: 6 };

test("a tab passes when it shows what it must", () => {
    assert.deepEqual(tabProblems(world, tabNeeds.World), []);
    const overview = { text: "Some couldn't be measured, and show n/a.", figures: { "Frame p99": "3.1 ms", Grids: "39", Blocks: "250" }, tables: {}, canvases: 3 };
    assert.deepEqual(tabProblems(overview, tabNeeds.Overview), []);
    assert.deepEqual(tabProblems({ ...overview, canvases: 2 }, tabNeeds.Overview), ["it has 2 charts, not 3 or more"]);
});

test("a tab that says it has no answer fails, whatever else it shows", () => {
    for (const text of ["Monitor couldn't read this. It tries again by itself.", "Monitor couldn't get an answer from Quasar. It tries again by itself.", "Loading...", "Loading the settings...", "The patches couldn't be read. No."])
        assert.equal(tabProblems({ ...world, text: `Monitor\n${text}\nWorld` }, tabNeeds.World).length, 1, text);
    assert.deepEqual(tabProblems({ ...world, text: "x\nMonitor couldn't read this. It" }, tabNeeds.World), ["it says 'Monitor couldn't read this'"]);
});

test("a tab with no figures or no rows fails", () => {
    const empty = { text: "", figures: { Sending: "-" }, tables: { "Block types": [["Nothing 0 matches"]] }, canvases: 0 };
    assert.deepEqual(tabProblems(empty, tabNeeds.Network), ["it shows no number for Sending", "it shows no number for Receiving"]);
    assert.deepEqual(tabProblems(empty, tabNeeds.World), ["its table 'Block types' has no rows"]);
    assert.deepEqual(tabProblems(empty, tabNeeds.Tree), ["its table 'Parts of the frame' has no rows"]);
});

test("an audited method needs a number of calls and no reason why it wasn't timed", () => {
    const rows = [
        ["A.Run", "Example plugin", "0", "0.000", "0.000", "0.000"],
        ["B.Run (transpiled)", "Example plugin", "12.5", "0.001", "0.200", "0.000"],
        ["C.Run", "It could not be timed. The details are in the server log.", "0", "0.000", "0.000", "0.000"],
        ["D.Run", "Example plugin", "-", "-", "-", "-"],
    ];
    assert.equal(auditProblem(rows, "A.Run"), null);
    assert.equal(auditProblem(rows, "B.Run"), null);
    assert.match(auditProblem(rows, "C.Run"), /could not time C\.Run/);
    assert.match(auditProblem(rows, "D.Run"), /no calls per frame for D\.Run/);
    assert.match(auditProblem(rows, "A.Ru"), /does not list A\.Ru/);
});

test("only an incident that wasn't there before is new", () => {
    const at = (when, what = "") => ({ when, what });
    assert.deepEqual(newIncidents([at("10:00")], [at("10:00", "changed")]), []);
    assert.deepEqual(newIncidents([at("10:00")], [at("10:05"), at("10:00")]), [at("10:05")]);
    assert.deepEqual(newIncidents([at("10:00", "old")], [at("10:00", "new"), at("10:00", "old")]), [at("10:00", "new")]);
    assert.deepEqual(newIncidents([], [at("10:00")]), [at("10:00")]);
});
