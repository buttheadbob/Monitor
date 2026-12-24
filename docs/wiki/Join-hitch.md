# Join hitch

**In short:** a join hitch is one long freeze just after a player spawns. It is normal, so Monitor doesn't send an alert for it. This page helps you tell it from real lag.

## Why it happens

When a player's character spawns, the game loads the files of the asteroids near it. The first time after a server start, the [game thread](Glossary#game-thread) does this loading. The game thread also runs the game, so everyone waits. One [frame](Glossary#frame) can then take several seconds.

An admin can't fix this. An alert for it would only teach you to ignore alerts.

## Join hitch or real lag?

| Join hitch | Real lag |
|---|---|
| One long frame | Many slow frames, or low sim speed for seconds |
| Right after a player spawns | At any time |
| Mostly after a server start | Again and again |
| A **Join hitch** marker on the chart | A **Lag** marker, and an incident |

To check it yourself:

1. Open the Monitor page in Quasar and pick your server.
2. Open the **Overview** tab.
3. Pick a **Range** that covers the time of the freeze.
4. Look for dashed vertical lines on the charts. Each one marks an event, and each kind has its own colour. The names of the kinds are under the chart.

> **Tip:** Do players complain about freezes long after a restart? Look for many **Join hitch** markers. They mean that many asteroids are loaded for the first time, for example because players spawn in new places.

## What Monitor does

A very long frame in the 15 seconds after a player's character spawns counts as a join hitch. These 15 seconds are the **grace window**. Then:

- there is no alert, no [run](Glossary#run) and no incident;
- the wait between two alerts (the [cooldown](Glossary#cooldown)) doesn't start;
- the charts get a **Join hitch** marker.

## What still counts as lag

Only single long frames are excused. If sim speed stays low, or frames stay slow, in the 15 seconds after a spawn, that is lag. Monitor alerts you as usual.

Only real players open the grace window. NPCs and bots, for example from Modular Encounters Systems (MES), don't. Otherwise a server with many NPC spawns would excuse long frames almost all the time.

## Change the grace window

1. Open the Monitor page in Quasar, then the **Incidents** tab.
2. Open **What counts as lag**.
3. Change **Not within this many seconds of a spawn**.
4. Click **Save**.

You should see **Saved.** You need the right to edit configs. See [Permissions](Permissions).

| Value | What it does |
|---|---|
| 15 | The default |
| 1 to 120 | A shorter or longer window |
| 0 | Off: a very long frame after a spawn is lag |

![The What counts as lag form, with Not within this many seconds of a spawn set to 15](images/settings-lag.png)

*The lag settings on a test server, with their default values.*

<details>
<summary>When Monitor looks for join hitches, and what it writes down</summary>

Monitor looks for a join hitch only when it would look for a long frame at all:

- **Watch for lag** is on;
- **Or one frame over, in ms** isn't 0;
- the world has been ready for 30 seconds;
- no run is going.

At other times a join hitch isn't recorded.

With **Debug logs** on, the server log gets one line, for example:

```text
Monitor noticed a join hitch: one frame took 6786 ms just after a character spawned. That's the game loading voxel files, so there's no alert or run.
```

Other plugins get a `JoinHitch` event. See [API](API).

</details>

---

**Next:** [Lag alerts and incidents](Lag-alerts-and-incidents) · **See also:** [Settings](Settings#lag-settings), [Lag that comes and goes](Lag-comes-and-goes)
