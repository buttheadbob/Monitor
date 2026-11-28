# Lag alerts and incidents

Monitor watches for lag by itself, measures it, and keeps the evidence. A problem at night can still be looked at in the morning.

## How Monitor decides that the server lags

Monitor checks once each second. It looks only at the game thread: sim speed and frame times. Worker threads are recorded and shown, but they never start an alert. See [Thread tracking](Thread-tracking).

Monitor starts a **lag trip** in three cases:

| Case | Default |
|---|---|
| Sim speed stays low for several seconds in a row | Below 0.90 for 5 seconds |
| Frame p95 stays high for those seconds | Off |
| One frame takes very long (a spike) | More than 1000 ms |

Monitor does **not** start a trip:

- in the first 30 seconds after the world is ready;
- while the server is paused;
- while a run is going, because a run's own timing is not lag;
- for a spike in the 2 seconds after a world save, because a save stops the game for a short time;
- for a spike in the grace window after a player spawns. See [Join hitch](Join-hitch).

After a trip of slow sim speed or slow frames, Monitor waits for the server to **recover** before it can trip again. Recovered means sim speed above **Recovered above** (0.95 by default) for at least one second, with frames back under their limit. Recovery counts at any time after the trip, also during the cooldown. One long stretch of lag is one alert, and lag that comes back after a recovery is a new alert.

The **cooldown** is the least time between two lag trips, spikes included, whether or not a run follows: 5 minutes by default. A trip waits for both: recovery, and the end of the cooldown.

A spike is one frame, so there is nothing to recover from. A spike only waits for the cooldown.

You can change all of these numbers. See [Settings](Settings#lag-settings).

## What happens on a trip

1. Monitor marks the time on the charts with **Lag noticed**.
2. With **Debug logs** on, the server log gets a line, for example "Monitor noticed lag: sim speed 0.53, under 0.90 for 5 s. Measuring for 5 s; the evidence goes to the Incidents tab." With Debug logs off, this line isn't written. See [Settings](Settings#history-and-logs).
3. Online admins get a chat message, when **Tell admins in the game** is on: "Monitor noticed lag, and is gathering the evidence."
4. For slow sim speed or slow frames, Monitor starts a run of 5 seconds. A spike gets no run, because it is over before a run could start.
5. Within about 30 seconds, Quasar collects the **Lag noticed** marker, opens an incident, and posts to Discord if you set a webhook. This usually comes before the evidence.
6. Monitor keeps the evidence: the 20 slowest frames from the 30 seconds before the trip, the slowest single calls, and the run. Quasar adds it to the incident.
7. Admins get a second message with what the evidence shows.

When to expect each Discord post:

| When | Post |
|---|---|
| Within about 30 seconds of the trip | "Lag on" the server, with the sim speed |
| About 30 to 60 seconds later | What's behind the lag, from the evidence |
| 60 recovered seconds after the lag ends | The server recovered |

A spike (one long frame) gets one post only, "Freeze on" the server, when its evidence arrives. If the evidence takes more than about a minute, the post goes without it. If a spike turns into longer lag, or a restart ends it, before its first post has gone, its start and its end go out together in one post, so no post says lag is going on after it ended.

Quasar collects from each server every 30 seconds, so the first post comes before the evidence. After a trip, Monitor waits for the server to recover before it can trip again, so lag that carries on without a break makes no new trip. Lag that comes back after a recovery trips again. If that happens within a minute of recovering, the incident is still open, so the new evidence joins it and Discord gets a "still going" post. Later than that, it is a new incident with a new alert.

A triggered run is like `!monitor diagnose`. Physics clusters are not timed in a triggered run unless you turn on **Also time physics clusters**. Physics clusters are grids that move together in physics. They are not server clusters. Timing them changes how physics is scheduled when nobody is watching.

## Incidents

![Incidents tab with one incident open](images/incidents.png)

*An open incident, with made-up data. The title says what set it off. The chart shows what used the frame around it. Below is the run Monitor started when it noticed the lag, with its lists as panels.*

Incidents are on the **Incidents** tab of the Monitor page in Quasar.

- An incident opens at the trip.
- Its title says what set it off and the limit it passed, for example "Sim speed under 0.90 (0.53 when noticed)", "Frame p95 over 30 ms (31.5 ms when noticed)" or "One frame took 2140 ms (limit 1000 ms)".
- It closes after 60 recovered seconds in a row: sim speed above **Recovered above**, with frames under their limit. This is the same recovery Monitor waits for before it can trip again.
- If more evidence comes in while it is open, the new evidence joins the same incident.
- A server restart closes the incident.
- If Quasar was down when an incident ended, Quasar closes it at its next start with "End not seen (Quasar was down)". Only the newest can still be open.
- The list shows when it started, what set it off, how long it lasted, the lowest sim speed and the worst frame. Long lag reads like "17 h 41 min".
- **View** opens an incident below the list and scrolls to it. Each check's evidence is in its own fold, and the one with the slowest frame starts open.
- The lag banner at the top of the other tabs has **Open incident**, which opens the incident that is still going.
- **Copy as text** copies the whole incident, with the server name, every check's time and evidence, and the reasons a run was skipped or evidence was lost. The text is in a code block, so names can't ping anyone when you paste it in Discord.

### How to use an incident

1. Look at **Worst frames just before**. If one part took most of a frame, that part is the cause.
2. Look at the run's lists. Start with the top grids and the top mods and plugins.
3. Look at **Slowest single calls**. A single slow call points at one block, script or mod.
4. If nothing stands out, start a longer run on the **Runs** tab while the lag goes on.

## Discord alerts

Monitor can post to a Discord channel through a webhook. You do not need a bot.

| Post | When |
|---|---|
| "Lag on SERVER: sim speed 0.62", when it started, the limit it passed, and what looked unusual | An incident opens |
| What caused it: top grids with owners and factions, mods, scripts and session components in game thread ms/f, and slow calls | The evidence arrives |
| "Lag on SERVER is still going (35 min): latest measurement" | Lag came back less than a minute after recovering, so its evidence joined the open incident |
| "SERVER recovered after 4 min", with the lowest sim speed and the worst frame | The incident closes |
| "Freeze on SERVER", one post with the frame time and the slowest calls | A spike's evidence arrives |
| A grey post, "SERVER restarted during lag": "Ended by a server restart." | The server restarted during lag |
| A grey post, "SERVER: lag ended while Quasar was down" | Quasar was down when the lag ended, so how long it lasted isn't known |

Titles name the server, with its cluster in brackets when it has one. Each post has the time the event happened. It links to the incident when **Quasar address for links in alerts** is set under Discord alerts. Failed or lost evidence gets a post that says so.

To set it up:

1. In Discord, open the channel's settings, then **Integrations**, then **Webhooks**, and create a webhook. Copy its URL.
2. In Quasar, open the Monitor page, the **Incidents** tab, then **Discord alerts**.
3. Paste the URL. To use it for every server that has no webhook of its own, tick **For all servers**.
4. Click **Save**.
5. Click **Send a test**, then check the channel. The test uses the webhook the box is about: the shared one when **For all servers** is ticked, or this server's own one.
6. Optional: enter **Quasar address for links in alerts**, such as `https://quasar.example.com/`, and click **Save** beside it. Each post then links to its incident. It must start with `https://` or `http://`. Leave it empty for no link.

The **Remove** button names what it removes: "Remove this server's webhook" or "Remove the shared webhook".

If a post fails, the Discord panel shows the last failure, for example "Last post failed at 03:12: the webhook no longer exists." Quasar's log has the same line, with the server's name. When the webhook no longer exists, create a new one and save it.

When **Watch for lag** is off, the panel says that nothing will be posted.

Good to know:

- Only Discord webhook addresses are accepted.
- Mentions are off. A grid called `@everyone` cannot ping anyone.
- The webhook address is a secret. Monitor never shows it on a page and never writes it to a log.
- Commands cannot be sent through a webhook. Use your bot or Quasar's chat page to run commands.
- Quasar has its own sim speed alerts. If both use the same channel, one lag event gives two messages. Give Monitor its own channel.
- You need the **CanManageDiscord** permission to set the webhook.

## Baselines

Quasar learns what is normal for each server, for each hour of the day.

- A baseline needs 90 minutes of data for that hour, over at least two days, before it says anything.
- Something is **unusual** when its last 5 minutes are more than a quarter above that hour's usual high. It must also be at least 1 ms above normal.
- The Overview tab shows what is unusual now. Each incident records what was unusual when it began.

## Turning it off

- For one server: `!monitor trigger off`. It lasts until the server restarts, or until Quasar sends its settings again, which happens whenever anyone saves Monitor's settings.
- For all servers: untick **Watch for lag** on the Incidents tab.
- Only the admin chat messages: untick **Tell admins in the game**.
