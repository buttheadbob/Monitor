# Lag that comes and goes

The hardest lag to fix is the lag that is gone when you look. A player says "it was awful at 9 pm", and when you log in everything is fine. Monitor notices lag by itself and keeps evidence, so you can look at it afterwards.

This page covers the questions you ask after the fact:

- [What happened when it lagged?](#what-happened-when-it-lagged)
- [Does it lag at the same time every day?](#does-it-lag-at-the-same-time-every-day)
- [Did it start after a restart or an update?](#did-it-start-after-a-restart-or-an-update)
- [Is it a freeze, not lag?](#is-it-a-freeze-not-lag)
- [How do I get told while it happens?](#how-do-i-get-told-while-it-happens)

## What happened when it lagged?

Open the **Incidents** tab. Every time Monitor noticed lag, it opened an incident, and it measured at that moment. You do not need to have been there.

![The Incidents tab with one incident open](images/example/incident-detail.png)

*An open incident. The list at the top has one row for each time. Below it are a chart of what used the frame around that time, the worst frames just before, and the run that Monitor started by itself, with its lists as panels. The limit here was set very low, to make an example.*

Each row of the list has when it started, what set it off, how long it lasted, the lowest sim speed and the worst frame. Press **View** to open one.

### Read an incident in four steps

1. **The chart.** It shows what used the frame, over the minutes around the lag, against sim speed. Find the part that grew when sim speed fell. Dashed lines mark events such as a save or a restart.
2. **Worst frames just before.** This table lists the slowest frames before Monitor noticed, with what took most of each. In the example, the biggest were "Session components" at 4 ms and "Other" at 8 ms. If one part is the largest in most of the frames, that part is the cause. If it is different every time, look at the next step.
3. **The run's lists.** Monitor timed every call for a few seconds and kept the lists: grids, block types, players, scripts, session components, mods and the rest, the same as `!monitor diagnose`. Start with the top row of the list that matches the part from step 2. See [Find lag](Find-lag).
4. **Slowest single calls.** One slow call points at one block, script or mod. In the example, the slowest calls are all `Sandbox.Game.World.MySector`, 4 ms each, so it is one part of the game doing the same thing every frame, not a single bad event.

If nothing stands out, start a longer run on the **Runs** tab while the lag is going on.

**Copy as text** copies the whole incident for a forum post or a ticket. It is in a code block, so names in it cannot ping anyone on Discord.

### The banner

While lag is going on, a banner at the top of every tab says "Monitor noticed lag at 11:36:25, and it hasn't recovered yet." with an **Open incident** button.

## Does it lag at the same time every day?

Quasar learns what is normal for each hour of the day, and shows what is unusual now.

- On the **Overview** tab, **Unusual for this hour** lists parts that cost more than usual for this hour of the day. **New or jumped** lists rows that are new, or cost more than twice their usual.
- Set the range to **24 hours** or **3 days**. A lag that returns every evening is a bump in the same place each day.
- On the full board (**Full charts**), a heatmap shows every row against time at once. A row that lights up at the same time every day is easy to spot. See [The full charts](Lag-full-charts).

A baseline needs 90 minutes of data for that hour over at least two days before it says anything. See [Lag alerts and incidents](Lag-alerts-and-incidents#baselines).

## Did it start after a restart or an update?

Use the **Compare** tab. It puts two stretches of history side by side.

1. Choose an event in **Around**, for example the restart or the mod change. The two stretches fill in, before and after it, and Monitor compares them.
2. Change **Minutes each side** if you want a longer look. It compares again.
3. To compare any two stretches, set the **Before** and **After** times yourself and press **Compare**.

The tiles say how much each figure changed, as a number and a percentage, and whether that is better or worse. The lists below include mods, plugins and entity types, so a mod that got slower after its update shows up.

**Same time yesterday** compares the last minutes with the same minutes a day earlier. Use it when you know it is bad now and was fine yesterday.

These are background numbers. They are good for trends. To settle a cause, run a measurement.

You can also compare two runs on the **Runs** tab. Pick **Compare** on a saved run and choose a second run.

## Is it a freeze, not lag?

A long frame after a player joins is not an alert, because it is the game loading what that player needs. See [Join hitch](Join-hitch).

A freeze with no pattern, and no list that explains it, may be memory. See [Lag from memory and garbage collection](Lag-memory-and-gc).

Dashed markers on the charts help you tell them apart:

| Marker | Meaning |
|---|---|
| Lag noticed | A lag trip. |
| World saved | A save ended. It shows how long the save took. |
| Server started | The server restarted. |
| Join hitch | A long frame after a player spawned. |
| Plugin or mod changed | A plugin or a mod was added, removed or updated. |

If the lag lines up with **World saved**, the save is the cause. Monitor does not count a spike in the 2 seconds after a save as lag, because a save stops the game for a short time.

## How do I get told while it happens?

Monitor decides once each second, from the game thread. It starts a **lag trip** when:

- sim speed stays below 0.90 for 5 seconds, or
- one frame takes more than 1000 ms, or
- frame p95 stays above a limit you set, which is off by default.

It does not start one in the first 30 seconds after the world is ready, while a run is going, or while the server is paused. After a trip it waits for the server to recover, and for a cooldown of 5 minutes, so one long stretch of lag is one alert.

When Monitor notices lag, admins in the game get "Monitor noticed lag, and is gathering the evidence." When the evidence is in, they get a second message with the costliest grid. Discord can get a post too, with a link to the incident.

Change the limits under **Incidents**, **What counts as lag**. See [Settings](Settings#lag-settings) and [Lag alerts and incidents](Lag-alerts-and-incidents).

To turn alerts off for now, type `!monitor watch off`. It lasts until the server restarts.

![The incident list](images/example/incidents-list-with-incident.png)

*The Incidents tab with its settings closed. Each row has a View button.*
