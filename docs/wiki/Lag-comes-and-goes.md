# Lag that comes and goes

**In short:** find out what happened when nobody was looking. Monitor notices lag by itself, measures it, and keeps the result for you.

A player says "it was bad at 9 last night". When you look, everything is fine. You don't have to wait for the lag to come back.

## On this page

- [What happened when it lagged?](#what-happened-when-it-lagged)
- [Does it lag at the same time every day?](#does-it-lag-at-the-same-time-every-day)
- [Did it start after a restart or an update?](#did-it-start-after-a-restart-or-an-update)
- [Is it a freeze, not lag?](#is-it-a-freeze-not-lag)
- [What to do about it](#what-to-do-about-it)
- [How do I get told while it happens?](#how-do-i-get-told-while-it-happens)

## What happened when it lagged?

An **incident** is one time the server lagged, with everything Monitor measured.

1. Open the **Incidents** tab.
2. Find the time in the table. **Lowest sim** and **Worst frame** say how bad it was.
3. Click **View** in that row. The incident opens below the table.

![The Incidents tab. Five closed settings parts, and below them a table with four incidents, each with a View button.](images/incidents.png)

*The Incidents tab on a test server. Two of these were noticed by sim speed. The other two were noticed by a frame time limit that was set very low for the test.*

4. **Read the chart** **What was using the frame**. Find the colour that grew when the sim speed line fell.
5. **Read the check below it.** Monitor may check more than once during a long incident. The check with the slowest frame is open.
   - **Worst frames just before** lists the slowest frames before Monitor noticed, and what took most of each one.
   - Below that is a run. Monitor started it by itself. It has the same lists as a run you start.
6. **Find the biggest Main ms/f** in the lists of the run. That is your suspect. Open [the guide for it](Find-lag#which-guide-to-read).

![An open incident. In the chart the dark blue-green Plugins band jumps up at 13:30 while sim speed falls. Below it are the worst frames just before, and the tiles of a 5-second run with sim speed 0.78.](images/incident-open.png)

*An open incident on a test server. The dark blue-green **Plugins** band grew when sim speed fell.*

![The list Mods and plugins from that run. Plugin: Example plugin is at the top with 12.02 ms per frame.](images/incident-lists.png)

*A list from the run in the same incident. **Plugin: Example plugin** takes 12.02 ms of every frame, so it is the cause.*

> **Careful:** The frames in **Worst frames just before** are from before the run. They can point to another part than the run does, as in the picture above. If they differ, trust the chart and the run.

An incident for one very long frame has no run, because the frame is over before a run could start. It has **Slowest single calls** in its place.

**Copy as text** copies the whole incident, so you can send it to someone.

In chat you can't open an old incident. `!monitor sim --secs=3600` shows the best, worst and average sim speed over the last hour, and `!monitor frames --secs=3600` shows where the time went.

## Does it lag at the same time every day?

1. Open the **Overview** tab.
2. Under **Range**, pick **24 hours** or **3 days**.
3. Look for a dip in the sim speed line at the same time each day.

The page also tells you what is not normal. Monitor learns what is usual for each hour of the day:

| Notice on the Overview tab | Meaning |
|---|---|
| **Unusual for this hour** | A part of the frame costs more than it usually does at this hour |
| **New or jumped** | A grid, script, mod or other row is new, or costs more than twice as much as usual |

It needs history first: 90 minutes for that hour of the day, from at least two days.

On the **Full charts** page, a heat map shows all rows over time. A row that is brighter at the same time each day is easy to see. See [The full charts](Lag-full-charts).

![A heat map of grids over time. Each row is a grid, each column a moment, and brighter orange means more time. The row rotor-parent-2 is the brightest.](images/board-heatmap.png)

*The heat map **Grids over time** from the Full charts of a test server. Brighter means more time. The dark columns are moments without data.*

Ask yourself what else happens at that time: a backup, a scheduled restart, a group of players who come online. Backups and other programs on the machine show in the measurement [Not running](Advanced#not-running).

## Did it start after a restart or an update?

1. Open the **Compare** tab.
2. Under **Around**, pick the event, for example a server start, or a mod or plugin that was added or changed. Monitor fills in the times before and after it, and compares them.
3. Read the tiles. Each one shows the old value, the new value, and whether that is better or worse.
4. Read the lists. **Change** shows how much more or less time each row takes.

![The Compare tab. Sim speed went from 1.00 to 0.94, and in the list Frame the row Plugins went from 1.55 to 4.35 ms.](images/compare.png)

*A comparison on a test server. Sim speed went from 1.00 to 0.94, and **Plugins** went up by 2.80 ms per frame.*

- **Minutes each side** makes the two stretches longer or shorter. It starts at 30.
- **Same time yesterday** compares the last minutes with the same minutes one day earlier.
- You can also set the four times yourself. Then click **Compare**.

These are background numbers. They are good for seeing a change. Start a run to be sure of the cause.

## Is it a freeze, not lag?

Lag is slow for some time. A freeze is one long stop. The dashed lines on the charts help you. Lines for saves and runs only show when **Range** is 6 hours or less. The table **Events** on the **Overview** tab says what each one was.

| In Events | On the chart | What it means for you |
|---|---|---|
| **World saved** | **Save** | A save stops the game for a short time. The number in brackets is how long it took. |
| **Join hitch** | **Join hitch** | The game loaded files for a player who spawned. See [Join hitch](Join-hitch). |
| **Lag noticed** | **Lag** | There is an incident for it |

If the freeze matches none of these, read [Lag from memory and garbage collection](Lag-memory-and-gc).

## What to do about it

1. Open the incident and find the suspect, as above.
2. Is the incident not clear? Open **What counts as lag** on the **Incidents** tab, and set **Run for this many seconds** higher. The next incident then measures longer. The most is 60.
3. Is the lag going on now? Start a run on the **Runs** tab, or type `!monitor diagnose`.
4. After a change, wait for the time of day when it used to lag. Then check whether there is a new incident.

## How do I get told while it happens?

- **On the page:** a notice says "Monitor noticed lag at …, and it hasn't recovered yet." Click **Open incident**.
- **In the game:** admins get "Monitor noticed lag, and is gathering the evidence.", and a second message when the evidence is in.
- **On Discord:** see [Discord alerts](Discord-alerts).

Monitor counts it as lag when sim speed stays under 0.90 for 5 seconds, or when one frame takes more than 1000 ms. You can change both. See [Lag alerts and incidents](Lag-alerts-and-incidents) for all the limits, and [Settings](Settings) to change them.

---

**Next:** [Lag alerts and incidents](Lag-alerts-and-incidents) · **See also:** [Find lag](Find-lag), [The full charts](Lag-full-charts), [Reading the pages](Reading-the-pages)
