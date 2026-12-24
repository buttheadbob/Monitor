# Example: set it up, and every option

**In short:** Monitor works without any setup. This page helps you change what it does: when it warns you, what players can do, how long it keeps history, and where it posts alerts.

## On this page

- [Where the settings are](#where-the-settings-are)
- [What counts as lag](#what-counts-as-lag)
- [What players can run](#what-players-can-run)
- [History and logs](#history-and-logs)
- [Advanced](#advanced)
- [Discord alerts](#discord-alerts)
- [How much to measure](#how-much-to-measure)
- [Small commands that help](#small-commands-that-help)
- [A starting set for a busy server](#a-starting-set-for-a-busy-server)

## Where the settings are

1. Open **Monitor** in Quasar's menu.
2. Click the **Incidents** tab.
3. You should see up to five sections above the list of incidents. Click one to open it.
4. Change what you want, and click **Save** in that section. A save changes only that section.

| Section | What it is for |
|---|---|
| **What counts as lag** | When Monitor decides the server lags, and what it does then |
| **What players can run** | Whether players can use `!monitor mine` and `!monitor test`, and their limits |
| **History and logs** | How long to keep history, and more lines in the logs |
| **Advanced** | Two extra measurements that cost something, so they are off |
| **Discord alerts** | Where to post alerts |

You see the first four only if you may edit configs in Quasar, and **Discord alerts** only if you may manage Discord. See [Permissions](Permissions).

The settings apply to every server, except a Discord webhook that you save for one server. Quasar sends them to each server when it starts, and whenever you save.

You can also change some things on one server with a chat command. Such a change lasts until the server restarts, or until someone saves Monitor's settings in Quasar. Each section below shows the command. The full list of values is on the [Settings](Settings) page.

## What counts as lag

Monitor looks at the server once each second. When sim speed stays low, or one [frame](Glossary#frame) takes very long, it opens an incident, measures, and tells you.

![The section What counts as lag, open. Switches Watch for lag and Tell admins in the game are on. Boxes: sim speed under 0.9, for 5 seconds, frame p95 0, one frame over 1000 ms, spawn 15, recovered above 0.95, run for 5, at most every 300.](images/settings-lag.png)

*A test server. What counts as lag, with the default values.*

| Setting | Default | What it does |
|---|---|---|
| **Watch for lag** | On | Turns all of this on or off. |
| **Sim speed under** | 0.90 | A second below this counts as slow. |
| **For this many seconds** | 5 | How many slow seconds in a row it takes. |
| **Or frame p95 over, in ms** | 0 (off) | Also counts a second as slow when 5% of its frames take longer than this. |
| **Or one frame over, in ms** | 1000 | One frame this long is enough. 0 turns it off. |
| **Not within this many seconds of a spawn** | 15 | A player who spawns can cause one long frame. It is not counted as lag. See [Join hitch](Join-hitch). |
| **Recovered above** | 0.95 | Sim speed has to come back above this before there can be another alert. |
| **Run for this many seconds** | 5 | How long Monitor measures by itself. 0 keeps the evidence without a run. |
| **At most every this many seconds** | 300 | The least time between two alerts. |
| **Also time physics clusters** | Off | Its own runs also time groups of grids in physics. |
| **Tell admins in the game** | On | A chat message to admins. |

### What to set

| You want | Set |
|---|---|
| Fewer alerts on a server that often runs at 0.85 | **Sim speed under** to 0.80 |
| Alerts only for lag that lasts | **For this many seconds** to 30 |
| No alerts for single freezes | **Or one frame over, in ms** to 0 |
| To hear about slow frames before sim speed drops | **Or frame p95 over, in ms** to 25 |
| A longer measurement as evidence | **Run for this many seconds** to 15 |
| At most one alert an hour | **At most every this many seconds** to 3600 |
| No chat messages, but still incidents and Discord posts | **Tell admins in the game** off |
| Evidence without slowing the server with a run | **Run for this many seconds** to 0 |

If a value is out of range, Monitor uses the nearest one it allows, and says so: "Sim speed was set to 0.10, the lowest allowed."

### In chat, for one server

```text
!monitor watch off
Watching for lag is off: no alerts, incidents or automatic runs until the server restarts, or until Quasar sends its settings again.

!monitor watch on
Watching for lag is on. Monitor posts alerts and gathers evidence when it notices lag.
```

Use `watch off` to silence one server while you work on it. `!monitor trigger off` and `on` do the same.

## What players can run

Players can use [`!monitor mine`](Commands#monitor-mine) and [`!monitor test`](Commands#monitor-test) to check their own grids. See [Check your own grids](Lag-your-own-grids).

![The section What players can run. The switches !monitor mine and !monitor test are on. A test lasts 5 seconds, 600 seconds between tests, not under sim speed 0.8.](images/settings-players.png)

*What players can run, with the default values.*

| Setting | Default | What it does |
|---|---|---|
| **!monitor mine** | On | Players can see what their own grids cost. It costs the server nothing. |
| **!monitor test** | On | Players can time one of their own grids. This times every call on the server while it runs. |
| **A test lasts, in seconds** | 5 | How long a test runs. |
| **Seconds between a player's tests** | 600 | How long one player has to wait for the next test. |
| **Not under sim speed** | 0.80 | Below this sim speed, tests are refused, so players can't add to lag. |

### What to set

| You want | Set |
|---|---|
| Players can look, but not test | **!monitor test** off |
| Tests only while the server runs well | **Not under sim speed** to 0.95 |
| One test an hour for each player | **Seconds between a player's tests** to 3600 |
| Neither command for players | Both switches off |

When a command is off, a player who types it gets "Admins have turned this command off."

## History and logs

![The section History and logs. Keep history for is set to 3 days. The switch Debug logs is off.](images/settings-history.png)

*History and logs, with the default values.*

| Setting | Default | What it does |
|---|---|---|
| **Keep history for** | 3 days | From 1 to 7 days, on all servers. Older history is deleted. |
| **Debug logs** | Off | Monitor also writes its info and warning lines to the logs. |

> **Careful:** if you keep history for fewer days, the older part is deleted at once, on all servers. The page asks first: "This deletes everything older than 1 day, on all servers, now."

More days make the **Compare** tab more useful, because you can compare with last week.

Turn on **Debug logs** before you collect logs for a report. In chat, for one server:

```text
!monitor debug on
Debug logs are on until the server restarts, or until Quasar sends its settings again.

!monitor debug off
Debug logs are off. Monitor writes only errors and the notes an admin must always see.
```

## Advanced

Two extra measurements. They cost the server something, so they are off until you want them.

![The section Advanced with two switches, Not running and Who allocates, both on. Each has a round question mark button.](images/settings-advanced.png)

*Advanced. Both are on in this picture. They are off until you turn them on. The question marks open the help.*

| Measurement | What it shows |
|---|---|
| **Not running** | How long the game thread was not on its CPU core while a frame was going. It tells you when the machine, and not the game, is slow. |
| **Who allocates** | Which code uses up new memory. Cleaning that memory up can pause the server. |

If a server can't make one of them, the page shows **n/a on this server** next to it. See [Advanced](Advanced#not-available).

In chat, for one server:

```text
!monitor advanced
Not running: off. Who allocates: off. Use !monitor advanced notrunning on or off, or !monitor advanced allocs on or off.

!monitor advanced allocs on
Who allocates is on until the server restarts, or until Quasar sends its settings again. See it with !monitor top allocs, or add --alloc to a run.

!monitor advanced allocs off
Who allocates is off.
```

[Advanced](Advanced) explains both. [Lag from memory and garbage collection](Lag-memory-and-gc) has an example.

## Discord alerts

Monitor can post to a Discord channel. For lag, it posts when it notices it, when the evidence is in, and when it ends. For a freeze, which is one very long frame, it posts once.

![The section Discord alerts: a box for the webhook URL, a switch For all servers, buttons Save webhook, Send a test and Remove this server's webhook, a box for the Quasar address, and Save address.](images/settings-discord.png)

*Discord alerts, with nothing set.*

1. In Discord, make a webhook for the channel, and copy its URL. A webhook is an address that Monitor can post to.
2. In Quasar, open **Discord alerts**. Paste the URL into **Webhook URL**.
3. To use it for every server that has none of its own, turn on **For all servers**.
4. Click **Save webhook**.
5. Click **Send a test**. You should see a message in the channel.
6. If you like, type the address you open Quasar at into **Quasar address for links in alerts**, such as `https://quasar.example.com/`, and click **Save address**. Each alert then links to its incident.

> **Careful:** anyone who has the webhook URL can post to your channel. Keep it secret. Monitor never shows it again after you save it, but it is in Monitor's settings file.

If the text is not a Discord webhook, you get "That isn't a Discord webhook URL." If a post fails, this section shows when and why. See [Discord alerts](Discord-alerts).

## How much to measure

Monitor always measures a little in the background. The command `!monitor detail` sets how much, on one server.

| You type | What happens | Use it |
|---|---|---|
| `!monitor detail grouped` | One related group of things is measured at a time, in turn. This is the default. | Always, unless you have a reason |
| `!monitor detail everything` | Every call is timed, all the time. It costs the server more. | For a while, when you want exact background numbers |
| `!monitor detail off` | Nothing is measured in the background. Runs still work. | To check whether Monitor itself is the problem |

The replies:

```text
!monitor detail everything
Detail is everything. Every call is timed until you change it.

!monitor detail grouped
Detail is grouped. One related group is measured at a time, so compare groups by share of the frame.

!monitor detail off
Detail is off. Runs still work, but background totals stop, so !monitor top, !monitor mine and the background charts have no new data.
```

`!monitor everything on` and `off` are a short way to turn `everything` on and to go back. After a restart, detail is `grouped` again.

## Small commands that help

| Command | When you need it | Reply |
|---|---|---|
| `!monitor stop` | A long run is in your way | "Stopped the run. Nothing was reported." or "Nothing is running." |
| `!monitor cleangps` | Monitor's GPS markers fill your map. Type it in the game. | "Removed 3 markers." |
| `!monitor health` | After a game update, or when a list stays empty | See below |

```text
### Monitor health
`Methods patched` **54**
`Took           ` **409 ms**
`Sites ok       ` **84**
`Drifted        ` **0**
`Unavailable    ` **0**
`Taken over     ` **0**
`Left alone     ` **0**
```

Everything but **Methods patched**, **Took** and **Sites ok** should be 0. [Commands](Commands#monitor-health) explains each line.

## A starting set for a busy server

These are suggestions, not defaults. Change them when you know your server.

| Setting | Value | Why |
|---|---|---|
| **Sim speed under** | 0.85 | Busy servers often dip a little. You want to hear about the real trouble. |
| **For this many seconds** | 10 | A dip that lasts 10 seconds is worth a look. |
| **Run for this many seconds** | 10 | A longer run gives better evidence. |
| **At most every this many seconds** | 900 | One alert in a quarter of an hour is enough. |
| **Keep history for** | 7 days | You can compare with last week. |
| **Tell admins in the game** | On | Admins hear about it without opening Quasar. |
| **Discord alerts** | Set, with the Quasar address | The alert reaches you when you are away, and links to the incident. |

---

**Next:** [Settings](Settings) · **See also:** [Lag alerts and incidents](Lag-alerts-and-incidents), [Discord alerts](Discord-alerts), [Permissions](Permissions), [Advanced](Advanced)
