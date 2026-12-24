// The tour's rules: which steps a run takes in, how the run ended, and what the pages have to show. They need no browser, so they can be tested
// without one.
// These make the wiki's examples, so they run only when named.
const onlyWhenNamed = ["examples", "views"];

// The names given on the command line, with commas between them. Each stands for every step that starts with it.
export const prefixesIn = given => (given ?? "").split(",").map(prefix => prefix.trim()).filter(Boolean);

export const isPicked = (name, only) =>
    only.length ? only.some(prefix => name.startsWith(prefix)) : !onlyWhenNamed.some(prefix => name.startsWith(prefix));

// A run that did nothing, or less than it was asked for, has not passed.
export function outcome(ran, only, failures) {
    const unknown = only.filter(prefix => !ran.some(name => name.startsWith(prefix)));
    const problems = [];
    if (failures > 0) problems.push(`${failures} STEP(S) FAILED`);
    if (unknown.length) problems.push(`NO STEP STARTS WITH ${unknown.join(", ")}`);
    else if (ran.length === 0) problems.push("NO STEP RAN");
    return { passed: problems.length === 0, text: problems.length ? problems.join(", ") : "ALL STEPS PASSED" };
}

// What Monitor's pages say when they have nothing to show, or only what an earlier answer said. "Some couldn't be measured" is not one of them.
const noAnswer = /[^.\n]*(?:couldn['’]t (?:be )?read|couldn['’]t get an answer|couldn['’]t start its charts|unhandled error|something went wrong)[^.\n]*|\bLoading[^.\n]*(?:\.\.\.|…)/i;

// What each tab must show on the test's server. Nobody is connected to it, so no list of players or of what they send is asked for.
export const tabNeeds = {
    Overview: { figures: ["Frame p99", "Grids", "Blocks"], canvases: 3 },
    Tree: { tables: ["Parts of the frame"] },
    Costs: { tables: ["Grids"] },
    Mods: { tables: ["Mods and plugins"] },
    Network: { figures: ["Sending", "Receiving"] },
    World: { tables: ["Block types"] },
};

// What is wrong with a tab, or nothing. seen has the page's text, its figures by name, each table's rows by the table's name, and how many canvases it has.
export function tabProblems(seen, { figures = [], tables = [], canvases = 0 }) {
    const problems = [];
    const said = noAnswer.exec(seen.text);
    if (said) problems.push(`it says '${said[0].trim()}'`);
    for (const name of figures) if (!/\d/.test(seen.figures[name] ?? "")) problems.push(`it shows no number for ${name}`);
    // A table with nothing in it can have one row that says so. A real row has a number in it.
    for (const name of tables) if (!(seen.tables[name] ?? []).some(cells => cells.length > 1 && cells.some(cell => /\d/.test(cell)))) problems.push(`its table '${name}' has no rows`);
    if (seen.canvases < canvases) problems.push(`it has ${seen.canvases} charts, not ${canvases} or more`);
    return problems;
}

// What is wrong with an audited method in the audit's table, or null. Its cells are the method, the plugins, the calls per frame and three times.
// A method that couldn't be timed has the reason where its plugins would be, and a transpiled one has "(transpiled)" after its name.
export function auditProblem(rows, method) {
    const row = rows.find(cells => cells[0] === method || cells[0]?.startsWith(`${method} (`));
    if (!row) return `the audit's result does not list ${method}`;
    if (/could\s?n[o'’]t be timed/i.test(row[1] ?? "")) return `the audit could not time ${method}: ${row[1]}`;
    if (!/^\d+(\.\d+)?$/.test(row[2] ?? "")) return `the audit has no calls per frame for ${method}: '${row[2] ?? ""}'`;
    return null;
}

// The rows of the incidents list that were not there before, by when they opened, which is to the minute. Two can have the same minute, so they are counted.
export function newIncidents(before, after) {
    const known = new Map();
    for (const { when } of before) known.set(when, (known.get(when) ?? 0) + 1);
    // The newest are first, so of two with the same minute the older one is the known one.
    return after.toReversed().filter(({ when }) => {
        const left = known.get(when) ?? 0;
        known.set(when, left - 1);
        return left <= 0;
    }).toReversed();
}
