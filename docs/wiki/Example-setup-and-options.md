# Example: set it up, and every option

Monitor works with no setup. It starts measuring 30 seconds after the world is ready. This page is for when you want to change what it does: what counts as lag, what players can run, how long to keep history, and which extra measurements to turn on.

There are two places for settings: the **Incidents** tab in Quasar, and `!monitor` commands in chat. This page shows both, with what each one does. The full list of values is on the [Settings](Settings) page.

## Where the settings are

Open the **Monitor** page in Quasar, then the **Incidents** tab. Five sections sit above the list of incidents. Each has its own **Save**, and a save changes only that section.

![The Incidents tab with the lag settings open](images/example/settings-lag.png)

*The Incidents tab with **What counts as lag** open. The other four sections are closed below it. Under each box, a line says what it does.*

| Section | Is for |
|---|---|
| What counts as lag | When Monitor decides the server lags, and what it does then. |
| What players can run | Whether players can use `mine` and `test`, and their limits. |
| History and logs | How long to keep history, and debug logs. |
| Advanced | Two extra measurements that cost something, so they are off. |
| Discord alerts | Where to post alerts. |

These apply to every server, except a Discord webhook that is saved for one server. Quasar sends them to each server when the server starts and whenever you save.

## What counts as lag

![The lag settings](images/example/settings-lag.png)

Monitor checks once each second. A **lag trip** starts when sim speed stays low, or one frame takes very long. Then Monitor opens an incident, measures, and tells you. The settings, with the defaults:

| Setting | Default | What it does |
|---|---|---|
| Watch for lag | On | Turns the whole thing on or off. |
| Sim speed under | 0.90 | A second below this counts as slow. |
| Or frame p95 over | 0 (off) | A second with frame p95 above this counts as slow. |
| For | 5 seconds | How many slow seconds in a row start a trip. |
| Or one frame over | 1000 ms | One frame this long starts a trip, a spike. 0 turns it off. |
| Not within | 15 s | The grace window after a player spawns. See [Join hitch](Join-hitch). |
| Recovered above | 0.95 | Sim speed has to come back above this before there can be another trip. |
| Run for | 5 seconds | How long the automatic run lasts. 0 keeps the evidence without a run. |
| At most every | 300 seconds | The least time between two trips. |
| Also time physics clusters | Off | Triggered runs also time physics clusters. |
| Tell admins in the game | On | A chat message to admins when it trips. |

### Examples: what to set

| You want | Set |
|---|---|
| Fewer alerts on a busy server that often runs at 0.85 | **Sim speed under** 0.80 |
| Alerts only for lag that lasts | **For** 30 |
| No alerts for single freezes | **Or one frame over** 0 |
| Catch a frame that is only a little slow, often | **Or frame p95 over** 25 |
| A longer run as evidence | **Run for** 15 |
| At most one alert an hour | **At most every** 3600 |
| A new alert only after sim speed got fully back | **Recovered above** 0.99 |
| No chat messages, but still incidents and Discord posts | Untick **Tell admins in the game** |
| Evidence from a freeze, without slowing the server with a run | **Run for** 0 |

If you give a value that is out of range, the page says what it used: "Sim speed was set to 0.10, the lowest allowed."

### In chat

```text
!monitor watch off
Watching for lag is off: no alerts, incidents or automatic runs until the server restarts, or until Quasar sends its settings again.

!monitor watch on
Watching for lag is on. Monitor posts alerts and gathers evidence when it notices lag.
```

`!monitor trigger off` and `on` do the same. Use it to silence one server while you work on it. It lasts until the server restarts, or until anyone saves Monitor's settings in Quasar.

## What players can run

![The player settings](images/example/settings-players.png)

Players can use `!monitor mine` and `!monitor test`. See [Check your own grids](Lag-your-own-grids).

| Setting | Default | What it does |
|---|---|---|
| `!monitor mine` | On | Players can see what their own grids cost. |
| `!monitor test` | On | Players can time one of their own grids. |
| For | 5 s | How long a test runs. |
| At most every | 600 s | The time between two tests by the same player. |
| Not under sim speed | 0.80 | Tests are refused below this sim speed. |

### Examples

| You want | Set |
|---|---|
| Players can look but not test | Untick `!monitor test` |
| Tests only on a quiet server | **Not under sim speed** 0.95 |
| Tests once an hour | **At most every** 3600 |
| No player commands at all | Untick both |

When a command is off, a player who uses it is told so.

## History and logs

![The history settings](images/example/settings-history.png)

| Setting | Default | What it does |
|---|---|---|
| Keep history for | 3 days | Older history is deleted, on all servers. From 1 to 7 days. |
| Debug logs | Off | Monitor writes its info and warning lines to the logs. |

If you keep history for fewer days, the page asks first: "This deletes everything older than N days, on all servers, now." Keeping more days needs no answer. Longer history makes the **Compare** tab and the baselines more useful, because "same time yesterday" needs yesterday.

Turn on **Debug logs** before you collect logs for a report. `!monitor debug on` does it for one server until it restarts:

```text
!monitor debug on
Debug logs are on until the server restarts, or until Quasar sends its settings again.

!monitor debug off
Debug logs are off. Monitor writes only errors and the notes an admin must always see.
```

## Advanced

![The Advanced section](images/example/settings-advanced.png)

Two measurements that cost something, so they are off until you want them.

| Measurement | What it shows |
|---|---|
| Not running | How long the game thread was off its CPU core in the middle of a frame, for any reason. |
| Who allocates | Which code makes the memory garbage that causes pauses. |

In chat:

```text
!monitor advanced
Not running: off. Who allocates: off. Use !monitor advanced notrunning on or off, or !monitor advanced allocs on or off.

!monitor advanced allocs on
Who allocates is on until the server restarts, or until Quasar sends its settings again. See it with !monitor top allocs, or add --alloc to a run.

!monitor advanced notrunning on
Not running is on until the server restarts, or until Quasar sends its settings again. Runs now show how long the game thread was off its core for any reason: waiting on its own worker threads, locks, disk or garbage collection, or the machine being busy. On Linux, Waiting for a core is the part where the machine was busy.

!monitor advanced allocs off
Who allocates is off.
```

See [Advanced](Advanced) for what each one shows, and [Lag from memory and garbage collection](Lag-memory-and-gc) for an example.

## How much to measure

Monitor measures all the time at a low cost, and it can measure harder when you ask. The command is `detail`:

```text
!monitor detail grouped
Detail is grouped. One related group is measured at a time, so compare groups by share of the frame.
```

This is the default. Monitor measures one related group of things at a time, all the time.

```text
!monitor detail everything
Detail is everything. Every call is timed until you change it.
```

Every call is timed all the time. It costs the server more. Use it for a while when you want the background numbers to be exact, and then put it back.

```text
!monitor detail off
Detail is off. Runs still work, but background totals stop, so !monitor top, !monitor mine and the background charts have no new data.
```

Turns background measuring off. Use it only to rule Monitor out.

```text
!monitor detail nosuch
Use grouped, everything or off.
```

`!monitor everything on` and `off` is the same as `detail everything` and back:

```text
!monitor everything on
Everything is on. Every call is timed until you turn it off.

!monitor everything off
Everything is off. Detail is back to grouped.
```

`everything` is never kept after a restart.

## Ending a run, and other housekeeping

```text
!monitor stop
Nothing is running.
```

While a run is measuring, `!monitor stop` ends it without a result, and whoever started it gets the same reply.

```text
!monitor cleangps
Only a player has GPS markers.
```

In the game, `!monitor cleangps` removes the GPS markers that Monitor sent you.

```text
!monitor health
### Monitor health
`Methods patched` **54**
`Sites ok ` **84**
`Drifted ` **0**
`Unavailable ` **0**
`Taken over ` **0**
`Left alone ` **0**
```

`!monitor health` says whether Monitor's own measuring points are in place. See [Troubleshooting](Troubleshooting).

## Discord alerts

![The Discord section](images/example/settings-discord.png)

Monitor can post to a Discord channel when it notices lag, when lag is still going, and when there is a freeze.

1. In Discord, make a webhook for the channel.
2. Open **Discord alerts**, paste the address, and click **Save**.
3. To use it for every server that has none of its own, tick **For all servers**.
4. Click **Send a test**, and check the channel.
5. Optional: in **Quasar address for links in alerts**, enter the address you open Quasar at, such as `https://quasar.example.com/`, and click **Save**. Each alert then links to its incident.

A webhook is saved only if it can be posted to. Treat the webhook address as a secret: the settings file holds it. See [Lag alerts and incidents](Lag-alerts-and-incidents#discord-alerts).

## A starting set for a busy server

| Setting | Value | Why |
|---|---|---|
| Sim speed under | 0.85 | The server often dips a little, and you want the real trouble. |
| For | 10 | A dip of 10 seconds is the one to look at. |
| Run for | 10 | A longer run gives better evidence. |
| At most every | 900 | One alert per quarter hour is enough. |
| Keep history for | 7 days | A week to compare against. |
| Tell admins in the game | On | The first sign, with no need to open Quasar. |
| Discord alerts | On, with a link | The alert reaches you when you are away. |
