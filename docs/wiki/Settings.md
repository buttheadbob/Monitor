# Settings

Most settings are on the **Incidents** tab of the Monitor page in Quasar. They apply to every server, apart from a Discord webhook saved for one server. Quasar sends them to each server when the server starts and when you change them.

A Magnetar server without Quasar uses the defaults, and saves nothing.

## Lag settings

Open the **Incidents** tab, then **What counts as lag**. These apply to all servers.

Each part of the tab has its own **Save**, which saves only that part. After a save, the form shows what is saved now, so it never puts back what another admin changed. If a value was outside its limits, the page says what it was set to, for example "Sim speed was set to 0.10, the lowest allowed."

| Setting on the page | Meaning | Default | Allowed |
|---|---|---|---|
| Watch for lag | Monitor reacts to lag by itself. | On | On or off |
| Sim speed under | A second below this counts as slow. | 0.90 | 0.1 to 0.98 |
| Or frame p95 over | A second with frame p95 above this counts as slow. | 0 (off) | 0 or more ms |
| For | How many slow seconds in a row start a trip. | 5 | 1 to 600 |
| Or one frame over | A spike: one frame above this starts a trip. | 1000 ms | 0 (off) or more |
| Not within | The grace window after a player spawns. See [Join hitch](Join-hitch). | 15 s | 0 (off) to 120 |
| Recovered above | After a trip, sim speed has to come back above this before there can be another trip. An incident also closes on this. | 0.95 | Above "Sim speed under", up to 0.99 |
| Run for | How long a triggered run lasts. 0 keeps the evidence without a run. | 5 s | 0 to 60 |
| At most every | The least time between two lag trips, spikes included, whether or not a run follows. | 300 s | 60 to 86400 |
| Also time physics clusters | Triggered runs also time physics clusters: grids that move together in physics, not server clusters. This changes physics scheduling when nobody watches, so it is off. | Off | On or off |
| Tell admins in the game | Send a chat message to online admins on a trip. | On | On or off |

### Examples

| You want | Set |
|---|---|
| Fewer alerts on a busy server that often runs at 0.85 | Sim speed under 0.80 |
| Alerts only for long lag | For 30 |
| No alerts for short freezes | Or one frame over 0 |
| A longer run as evidence | Run for 15 |
| Alerts at most once an hour | At most every 3600 |
| A new alert only when sim speed got fully back | Recovered above 0.99 |
| Silence in the game, but still incidents and Discord posts | Untick Tell admins in the game |

`!monitor trigger off` turns off **Watch for lag** on one server until that server restarts, or until Quasar sends its settings again. Quasar sends them again whenever anyone saves any part of Monitor's settings.

Settings saved by an older Monitor could hold the old default cooldown of 900 seconds. When Quasar first reads such a file, a cooldown of 900 moves to the new 300 seconds, even if you chose 900 yourself. Any other value stays.

## Player settings

Open the **Incidents** tab, then **What players can run**.

| Setting on the page | Meaning | Default | Allowed |
|---|---|---|---|
| !monitor mine | Players can use `mine`. | On | On or off |
| !monitor test | Players can use `test`. | On | On or off |
| For | How long a test runs. | 5 s | 1 to 60 |
| At most every | Time between two tests by the same player. | 600 s | 60 to 86400 |
| Not under sim speed | Tests are refused below this sim speed. | 0.80 | 0 to 1 |

When a command is off, players who use it get a reply that says so.

## Discord settings

Open the **Incidents** tab, then **Discord alerts**.

- Enter the webhook URL.
- To use it for every server that has no webhook of its own, tick **For all servers**.
- Click **Save**.
- Click **Send a test**, then check the channel.
- Optional: in **Quasar address for links in alerts**, enter the address you open Quasar at, such as `https://quasar.example.com/`, and click **Save**. Each alert then links to its incident. It must start with `https://` or `http://`. Empty means no link. It is for all servers.

See [Lag alerts and incidents](Lag-alerts-and-incidents#discord-alerts).

## History and logs

Open the **Incidents** tab, then **History and logs**.

| Setting | Meaning | Default | Allowed |
|---|---|---|---|
| Keep history for | Older history is deleted, on all servers. | 3 days | 1 to 7 days |
| Debug logs | Monitor writes its info and warning lines to the server log and Quasar's log. Off writes only errors, and the lines below. On Quasar, a line is written at its own level, or at the lowest level above it that Quasar writes, so it still shows when Quasar is set to write only warnings or errors. | Off | On or off |

When you keep history for fewer days, the page asks first: "This deletes everything older than N days, on all servers, now." Keeping more days needs no answer.

Turn on **Debug logs** before you collect logs for a report. `!monitor debug on` turns it on for one server until that server restarts, or until Quasar sends its settings again.

These lines are always written, even with Debug logs off.

In the server log:

- **Notes, at Info:** who asked Monitor to change a live server. That is a plugin that starts a run, looks inside a method or audits patched methods, for example "PluginX asked Monitor to audit 3 patched methods for 10 s." or "Monitor is measuring for 10 s, for PluginX." Also, when Monitor was loaded without its `Monitor.xml`, the id other plugins reach it by: "Other plugins reach Monitor as ID on this server, because it was loaded without its Monitor.xml."
- **Warnings:** problems an admin must know about. For example, other plugins being unable to reach Monitor, on Torch that the Profiler plugin is also installed, and the full "Monitor health" list when a patch site is unavailable, taken over by another plugin or left alone. Drifted sites are still measured, so on their own they don't make this warning: `!monitor health` and Debug logs show them.
- **Errors:** every real failure, such as "Could not patch X, so the calls inside it aren't measured."

In Quasar's log:

- **Notes:** who started a run, a look inside or an audit, from a page or from a plugin. For example "Sam asked Monitor to audit 3 patched methods on Main for 10 s." or "Monitor is measuring Main for 10 s, for Sam." They are written at Information, or at Warning when Quasar writes nothing lower, and at Error only when Quasar is set to write errors alone.
- **Errors:** every real failure. A failure that can come back again and again, such as saving a run or an incident, reading or writing history, or deleting old history, is written once, then again every 10 minutes while it lasts.

Quasar keeps second-by-second data for 6 hours. It keeps minutes, background totals, block counts by type, events, incidents and runs for the number of days you choose, so the space used grows with the days you keep and with how busy and how varied each server is. Block counts by type, for example, keep one pass a minute: each type takes 13 bytes plus its name, so 60 types with names of about 11 letters take about 2 MB a day.

## Background detail

Background detail is set with a chat command on each server. See [Commands](Commands#admin-commands-settings).

| Mode | Meaning |
|---|---|
| grouped | One group of related work is measured at a time. This is the default. It costs very little. |
| everything | Every call is timed, all the time. Exact, but it costs the server more. |
| off | No background detail. The frame tree and the runs still work. |

`everything` is never kept after a restart.

## Advanced

Open the **Incidents** tab, then **Advanced**. See [Advanced](Advanced) for what they measure.

| Setting on the page | Meaning | Default | Allowed |
|---|---|---|---|
| Not running | How long the game thread was off its CPU core in the middle of a frame. | Off | On or off |
| Who allocates | Which code allocates the memory that leads to garbage collection pauses. | Off | On or off |

Where a server can't make a measurement, "n/a on this server" shows next to it, with a line that says why and that it measures nothing there.

## Who can change what

| Quasar permission | Allows |
|---|---|
| CanView | Open the Monitor page and read everything. |
| CanControlServers | Start and delete runs, profile a grid, start a patch audit, look inside a method. |
| CanEditConfigs | Change the lag settings, the player settings, the history length, Debug logs and the Advanced measurements. |
| CanManageDiscord | Set the Discord webhook. |

In the game, `howto`, `mine` and `test` are open to every player. All other commands need admin rights.

## Where settings are saved

- **Quasar:** `settings.json` in the `monitor` folder inside Quasar's install folder. If the file can't be read, Quasar uses the defaults and says so in its log: Discord alerts are off until the webhook is set again, and history is kept for 7 days, so nothing is deleted. A damaged file is kept beside it as `settings.json.damaged-TIME`. See [Troubleshooting](Troubleshooting#monitor-could-not-read-its-settings).
- **Magnetar without Quasar:** nothing is saved. The defaults are used.

Webhook addresses are kept in the same file. Treat the file as a secret, and so every copy of it that Monitor keeps, such as the `settings.json.damaged-*` file it saves when it can't read the settings.
