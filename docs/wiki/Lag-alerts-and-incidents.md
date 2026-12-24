# Lag alerts and incidents

**In short:** Monitor watches for lag by itself, measures it, and keeps what it found. This page helps you read an incident, so you can find the cause of lag that is already over.

## On this page

- [The short version](#the-short-version)
- [Open an incident](#open-an-incident)
- [Find the cause in an incident](#find-the-cause-in-an-incident)
- [How Monitor decides that the server lags](#how-monitor-decides-that-the-server-lags)
- [What happens then](#what-happens-then)
- [When an incident ends](#when-an-incident-ends)
- [Discord alerts](#discord-alerts)
- [Baselines](#baselines)
- [Turning it off](#turning-it-off)

## The short version

An **incident** is one time that the server lagged, with everything Monitor measured about it.

1. The server gets slow.
2. Monitor notices, and tells online admins in the chat.
3. Monitor times everything on the server for 5 seconds. This is a [run](Glossary#run).
4. Quasar opens an incident, and posts to Discord if you set that up.
5. When the server is fast again for a minute, the incident ends.

This is on by default. You don't have to do anything.

## Open an incident

1. In Quasar, open **Monitor** and pick your server.
2. Open the **Incidents** tab.
3. Click **View** next to an incident.

![The Incidents tab: five closed settings parts, then a table with four incidents and the columns When, What, Lasted, Lowest sim, Worst frame and Actions](images/incidents.png)

*Four incidents on a test server. The 1 ms limit in two of them was set only for this test. That limit is off if you don't turn it on.*

| Column | What it says |
|---|---|
| **When** | When the lag began |
| **What** | The limit it passed, for example "Sim speed under 0.90 (0.53 when noticed)" |
| **Lasted** | How long it went on |
| **Lowest sim** | The slowest [sim speed](Glossary#sim-speed). 1.00 is full speed. |
| **Worst frame** | The longest single [frame](Glossary#frame) |

An empty list says "No lag noticed in the history kept."

If the server lags right now, a notice at the top of the other tabs says so. Its **Open incident** button takes you there.

The incident opens below the list:

![An open incident: a chart where the Plugins band grows and sim speed falls, the 20 worst frames just before, and the run of 5 seconds with its figures](images/incident-open.png)

*An incident on a test server. The lag began at the red dashed line. The Plugins band grows there, and the sim speed line falls.*

**Copy as text** copies the whole incident, so you can paste it in Discord. Names in it can't ping anyone.

## Find the cause in an incident

1. Look at the chart **What was using the frame**. Which colour grows where sim speed falls? In the picture above it is **Plugins**.
2. Look at **Worst frames just before**. **Took most** names the part that took the most time in each frame.
3. Go down to the run and its lists. Look at the top of **Mods and plugins** and **Grids** first.
4. Look at **Slowest single calls**, if it is there. One very slow call points at one block, script or mod.
5. Nothing stands out? Start a longer run on the **Runs** tab while the lag goes on.

![The Mods and plugins list of the run. Plugin: Example plugin is at the top with 12.02 ms per frame, then Game with 7.43](images/incident-lists.png)

*The run of the same incident. "Example plugin" is the cause here: it takes 12.02 ms of each frame on the game thread. A frame has 16.67 ms.*

> **Tip:** The frames just before and the run can show different things. In this example the worst frames just before are mostly **Session components**, but the run and the chart show the plugin. The run measured the lag itself.

Then read the page for that kind of lag: [Find lag](Find-lag).

## How Monitor decides that the server lags

Monitor checks once each second. It looks only at the [game thread](Glossary#game-thread), because time there is what slows the game.

Monitor says that the server lags in three cases:

| Case | Default |
|---|---|
| Sim speed stays low, several seconds in a row | Below 0.90 for 5 seconds |
| [Frame p95](Glossary#p50-p95-p99) stays high for those seconds | Off |
| One frame takes very long (a **spike**) | More than 1000 ms |

It says nothing:

- in the first 30 seconds after the world is ready;
- while the server is paused;
- while a run is going, because a run's own cost is not lag;
- for a spike in the 2 seconds after a world save, because a save stops the game for a short time;
- for a spike just after a player spawns. See [Join hitch](Join-hitch).

### Why there is not an alert every minute

After an alert, Monitor waits for two things before the next one:

1. **The server must recover.** Sim speed has to get above **Recovered above** (0.95) for at least one second, with frames back under their limit. So one long lag is one alert.
2. **The cooldown must be over.** That is 5 minutes after the last alert, by default.

A spike is only one frame, so there is nothing to recover from. After a spike Monitor waits only for the cooldown.

You can change all these numbers in [Settings](Settings#lag-settings).

## What happens then

1. The charts get a **Lag** marker.
2. Online admins get a chat message: "Monitor noticed lag, and is gathering the evidence."
3. Monitor starts a run of 5 seconds. A spike gets no run, because it is already over.
4. Within about 30 seconds, Quasar opens the incident and posts to Discord.
5. Monitor keeps the evidence: the 20 slowest frames from the 30 seconds before, the slowest single calls, and the run. Quasar adds it to the incident.
6. Admins get a second chat message with the costliest grid or the slowest call.

<details>
<summary>More about the run, and the server log</summary>

- The run is like `!monitor diagnose`, but shorter.
- It doesn't time physics clusters unless you turn on **Also time physics clusters**. These are groups of grids that move together in physics, not server clusters.
- If there was no run, the incident says why: "No run for this one, because …".
- If evidence was lost, for example because the server restarted, the incident says so.
- With **Debug logs** on, the server log gets a line such as "Monitor noticed lag: sim speed 0.53, under 0.90 for 5 s. Measuring for 5 s; the evidence goes to the Incidents tab."

</details>

## When an incident ends

An incident ends after 60 seconds in a row with sim speed above **Recovered above** and frames under their limit.

- If lag comes back before those 60 seconds are over, it is the same incident, and the new evidence is added to it. Each time is a **Check** with its own fold.
- If lag comes back later, it is a new incident.
- Both need the [cooldown](Glossary#cooldown) to be over: 5 minutes since the last alert, if you didn't change it. Lag that comes back sooner gives no new alert or evidence until then.
- A server restart also ends it.
- On a cluster, an incident ends when the node has nothing left to do: "Node went idle".
- If Quasar was not running when the lag ended, the incident says "End not seen (Quasar was down)".

## Discord alerts

Monitor can post in a Discord channel when lag begins, when the evidence is there, and when the server has recovered. You need a webhook, not a bot.

[Discord alerts](Discord-alerts) shows how to set it up, what each post says, and what to do when no post arrives.

## Baselines

A server can be busy at 8 in the evening and quiet at 4 in the morning. Quasar learns what is normal for each server, for each hour of the day. This is its **baseline**.

- Quasar needs 90 minutes of data for an hour, over at least two days, before it says anything.
- Something is **unusual** when its last 5 minutes are more than a quarter above that hour's usual high, and at least 1 ms above normal.
- The **Overview** tab shows it as **Unusual for this hour**.
- Each incident keeps what was unusual when it began.

The hours are in UTC.

## Turning it off

| To stop | Do this |
|---|---|
| Everything, on all servers | Turn off **Watch for lag** under **What counts as lag** |
| Everything, on one server | Type `!monitor trigger off` in its chat. It lasts until the server restarts, or until anyone saves Monitor's settings in Quasar. |
| Only the chat messages to admins | Turn off **Tell admins in the game** |
| Only the Discord posts | [Remove the webhook](Discord-alerts#remove-a-webhook) |

---

**Next:** [Discord alerts](Discord-alerts) · **See also:** [Settings](Settings), [Join hitch](Join-hitch), [Lag that comes and goes](Lag-comes-and-goes)
