# Settings

**In short:** every setting in Monitor, what it does, its default and its limits. The defaults are fine to start with, so change something only when you need to.

## On this page

- [Where the settings are](#where-the-settings-are)
- [Lag settings](#lag-settings)
- [Player settings](#player-settings)
- [History and logs](#history-and-logs)
- [Advanced](#advanced)
- [Discord settings](#discord-settings)
- [Background detail](#background-detail)
- [Who can change what](#who-can-change-what)
- [Where settings are saved](#where-settings-are-saved)

## Where the settings are

1. In Quasar, open **Monitor**.
2. Open the **Incidents** tab.
3. Click a part to open it.

![The Incidents tab with five closed parts: What counts as lag, What players can run, History and logs, Advanced, and Discord alerts](images/incidents.png)

*The five parts with settings, on a test server. The list of incidents is below them.*

You don't see these parts? Your account doesn't have the right for them. See [Permissions](Permissions).

How saving works:

- Each part has its own **Save**. It saves only that part.
- You should see **Saved.** next to it.
- If a number is too high or too low, the box changes it to the nearest one that is allowed. If two numbers don't fit together, such as **Recovered above** lower than **Sim speed under**, Monitor changes one when you save and says so.
- The settings apply to **all servers**. Only a Discord webhook can be for one server.
- Quasar sends the settings to each server when it starts, and again when anyone saves.

A Magnetar server without Quasar uses the defaults and saves nothing.

## Lag settings

Open **What counts as lag**. Here you choose when Monitor says that a server lags, and what it does then.

![The What counts as lag form with Watch for lag on, Sim speed under 0.9, For this many seconds 5, and the other default values](images/settings-lag.png)

*The lag settings on a test server, with their default values.*

Three words you need here:

- **Sim speed** is how fast the game runs. 1.00 is full speed.
- A [frame](Glossary#frame) is one step of the game. At full speed it takes at most 16.67 ms.
- **Frame p95** is the time that 95 of 100 frames stay under.

### When it counts as lag

| Setting | What it does | Default | Allowed |
|---|---|---|---|
| **Watch for lag** | Monitor reacts to lag by itself. Off: no alerts, incidents or automatic runs. | On | On or off |
| **Sim speed under** | A second below this counts as slow. | 0.90 | 0.1 to 0.98 |
| **For this many seconds** | How many slow seconds in a row it takes. | 5 | 1 to 600 |
| **Or frame p95 over, in ms** | A second with a frame p95 above this also counts as slow. | 0 (off) | 0 or more. Servers use at most 60000. |
| **Or one frame over, in ms** | One frame longer than this is lag by itself, a [spike](Glossary#spike). | 1000 | 0 (off) or more. Servers use at most 600000. |
| **Not within this many seconds of a spawn** | A spike this soon after a player spawns is not lag. See [Join hitch](Join-hitch). | 15 | 0 (off) to 120 |

### When it is over, and how often

| Setting | What it does | Default | Allowed |
|---|---|---|---|
| **Recovered above** | Sim speed has to get back above this before Monitor alerts again. An incident also ends on this. | 0.95 | At least 0.01 above **Sim speed under**, up to 0.99 |
| **At most every this many seconds** | The least time between two alerts, spikes too. | 300 | 60 to 86400 |

### What Monitor does then

| Setting | What it does | Default | Allowed |
|---|---|---|---|
| **Run for this many seconds** | How long Monitor times everything when lag begins. 0 keeps the evidence without a [run](Glossary#run). | 5 | 0 to 60 |
| **Also time physics clusters** | The run also times groups of grids that move together in physics. This changes how physics is scheduled, when nobody may be watching. | Off | On or off |
| **Tell admins in the game** | Online admins get a chat message. | On | On or off |

### Examples

| You want | Set |
|---|---|
| Fewer alerts on a busy server that often runs at 0.85 | **Sim speed under** 0.80, and **Recovered above** 0.82. If you leave that at 0.95, this server never counts as recovered, and you get no more sim speed alerts |
| Alerts only for long lag | **For this many seconds** 30 |
| No alerts for short freezes | **Or one frame over, in ms** 0 |
| More evidence | **Run for this many seconds** 15 |
| At most one alert an hour | **At most every this many seconds** 3600 |
| A new alert only when sim speed got fully back | **Recovered above** 0.99 |
| No chat messages, but still incidents and Discord posts | **Tell admins in the game** off |

> **Tip:** To stop alerts on one server only, type `!monitor trigger off` in its chat. It lasts until that server restarts, or until Quasar sends its settings again. Quasar does that whenever anyone saves a part of Monitor's settings.

<details>
<summary>A cooldown of 900 seconds becomes 300</summary>

A settings file saved by an older Monitor can hold 900 for **At most every this many seconds**, the old default. When Quasar first reads such a file, 900 becomes 300, even if you chose 900 yourself. Any other value stays.

</details>

## Player settings

Open **What players can run**. Players have two commands that cost or show something. Here you turn them on or off.

![The What players can run form: both commands on, a test lasts 5 seconds, 600 seconds between tests, not under sim speed 0.8](images/settings-players.png)

*The player settings on a test server, with their default values.*

| Setting | What it does | Default | Allowed |
|---|---|---|---|
| **!monitor mine** | Players can see what their own grids cost. | On | On or off |
| **!monitor test** | Players can time one of their own grids. This times every call on the server while it goes. | On | On or off |
| **A test lasts, in seconds** | How long one test takes. | 5 | 1 to 60 |
| **Seconds between a player's tests** | How long the same player waits before another test. | 600 | 60 to 86400 |
| **Not under sim speed** | Tests are refused when the server is slower than this. | 0.80 | 0 to 1 |

When a command is off, a player who types it is told so.

## History and logs

Open **History and logs**.

![The History and logs form: Keep history for is 3 days, and Debug logs is off](images/settings-history.png)

*History and logs on a test server, with the default values.*

| Setting | What it does | Default | Allowed |
|---|---|---|---|
| **Keep history for** | Older history is deleted, on all servers. With 1 day, Monitor can't learn what is normal, so **Unusual for this hour** never shows. | 3 days | 1 to 7 days |
| **Debug logs** | Monitor writes more to the server log and to Quasar's log. | Off | On or off |

When you choose fewer days, Monitor asks **Delete older history?** first. Click **Delete** to go on, or **Cancel** to keep the history. More days needs no answer.

> **Careful:** Deleted history can't be brought back.

Turn on **Debug logs** before you collect logs for a report. For one server, `!monitor debug on` does the same until that server restarts, or until Quasar sends its settings again.

<details>
<summary>How much space the history takes</summary>

Quasar keeps second-by-second data for 6 hours. It keeps minutes, background totals, block counts, events, incidents and runs for the number of days you choose. So the space grows with the days, and with how busy and how varied each server is.

An example: block counts are kept once a minute. Each block type takes 13 bytes plus its name. 60 types with names of about 11 letters take about 2 MB a day.

</details>

<details>
<summary>What Monitor always writes to the logs, also with Debug logs off</summary>

In the server log:

- **Notes, at Info:** who asked Monitor to change a live server. That is a plugin that starts a run, looks inside a method or measures patches. For example "PluginX asked Monitor to audit 3 patched methods for 10 s." Also "Other plugins reach Monitor as ID on this server, because it was loaded without its Monitor.xml."
- **Warnings:** problems an admin must know about. For example, other plugins can't reach Monitor, or the full "Monitor health" list when Monitor can't time a place, another plugin took it over, or it was left alone. A drifted place is still timed, so on its own it gives no warning.
- **Errors:** every real failure, such as "Could not patch X, so the calls inside it aren't measured."

In Quasar's log:

- **Notes:** who started a run, a look inside or a patch measurement, from a page or a plugin. For example "Sam asked Monitor to audit 3 patched methods on Main for 10 s." They are at Information, or at Warning when Quasar writes nothing lower, and at Error only when Quasar writes errors alone.
- **Errors:** every real failure. One that can come back again and again, such as writing history, is written once, then every 10 minutes while it lasts.

With **Debug logs** on, Quasar's log gets each line at its own level, or at the lowest level above it that Quasar writes. So the lines also show when Quasar writes only warnings or errors.

</details>

## Advanced

Open **Advanced**. These are two extra measurements. You don't need them for most problems. See [Advanced](Advanced).

![The Advanced form with Not running and Who allocates, both turned on](images/settings-advanced.png)

*The Advanced settings on a test server. Both are turned on here. By default they are off.*

| Setting | What it does | Default |
|---|---|---|
| **Not running** | Shows how long the game thread was off its processor core in the middle of a frame. | Off |
| **Who allocates** | Shows which code uses up memory that must be cleaned up later, which causes pauses. | Off |

If a server can't measure one of them, **n/a on this server** is next to it. See [Not available](Advanced#not-available).

## Discord settings

Open **Discord alerts**. Here you give Monitor a webhook, a secret web address that lets it post in a Discord channel.

![The Discord alerts form with no webhook set: the Webhook URL box, the For all servers switch, three buttons, and the box for the Quasar address](images/settings-discord.png)

*Discord alerts on a test server, before a webhook is set.*

| Setting | What it does | Default |
|---|---|---|
| **Webhook URL** | Where the alerts go. It is never shown again after you save it. | None |
| **For all servers** | On: the webhook is for every server without its own. Off: only for this server. | Off |
| **Quasar address for links in alerts** | The address you open Quasar at. Each alert then links to its incident. It is for all servers. | Empty: no link |

[Discord alerts](Discord-alerts) shows every step.

## Background detail

Monitor measures all the time, a little at a time. This is called background detail. You change it with a chat command on each server, not on the page: `!monitor detail` and one of these words. See [Commands](Commands#admin-commands-settings).

| Word | What it does |
|---|---|
| `grouped` | Times one group of related work at a time. This is the default, and it costs very little. |
| `everything` | Times every call, all the time. Exact, but it costs the server more. |
| `off` | No background detail. The **Tree** tab and runs still work. |

`everything` is never kept after a restart.

## Who can change what

| To see or change | You need this right in Quasar |
|---|---|
| Lag, players, history, Debug logs, Advanced | **CanEditConfigs** |
| Discord webhooks and the address for links | **CanManageDiscord** |

**CanView**, the right to look at the Monitor page, doesn't show any settings. All rights are on [Permissions](Permissions).

## Where settings are saved

Quasar saves them in `settings.json` in the `monitor` folder, in Quasar's data folder.

> **Careful:** This file also holds your Discord webhooks. Keep it private, and every copy of it too, such as `settings.json.damaged-TIME`.

If Quasar can't read the file, it uses the defaults and says so in its log. Discord alerts are then off, and history is kept for 7 days, so nothing is deleted. See [Troubleshooting](Troubleshooting#monitor-could-not-read-its-settings).

---

**Next:** [Discord alerts](Discord-alerts) · **See also:** [Example: set it up](Example-setup-and-options), [Permissions](Permissions), [Lag alerts and incidents](Lag-alerts-and-incidents)
