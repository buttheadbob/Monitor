# Troubleshooting

**In short:** find the message or the problem you see, then follow the steps under it.

## On this page

- [Installing](#installing): no Monitor page, an empty page, or a build error
- [Chat commands](#chat-commands): a command is refused or shows nothing
- [Measuring](#measuring): notes about numbers that are missing or low
- [Alerts](#alerts): no alert, too many alerts, no Discord posts
- [Logs](#logs): what Monitor's messages in the logs mean
- [Still stuck](#still-stuck): how to ask for help

> **Tip:** Do you see a message? Press Ctrl+F in your browser and search this page for a few words of it.

## Installing

### The Monitor page says "Monitor's server plugin isn't running on this server."

The Quasar part works, but that server doesn't run the Magnetar plugin.

1. In Quasar, open **Configs** and pick the profile the server uses.
2. Open the **Plugins** tab. Check that **Monitor** is under **Plugins to load**. If it isn't, add it as [Install](Install#step-4-turn-monitor-on-for-your-servers) shows.
3. Click **Save profile**.
4. Restart the server.
5. If Monitor was already on, look in the server's log for a Monitor build error. Magnetar builds Monitor from its source files when the server starts. A build error stops it from loading. Check that Magnetar is 2.4.2.3 or newer.

Without Quasar's **Configs** page, use MagnetarConfig: open **Plugins**, **Hub**, and turn on Monitor.

### The page says "This server isn't answering. Monitor needs its worker running on the server."

The reason is in brackets after it. If it starts with "Monitor's server plugin isn't running on this server.", follow [the steps above](#the-monitor-page-says-monitors-server-plugin-isnt-running-on-this-server). If it says "Companion plugin 'senx.monitor' is not loaded or does not expose a Quasar handler":

1. Restart the server. Quasar gives it the companion when it starts.
2. If the server is a cluster node, see [On a Quasar cluster](Install#on-a-quasar-cluster).

### There is no Monitor page in Quasar

1. Check that the `senx.monitor` folder is directly inside the `Plugins` folder in Quasar's data folder, and holds `quasar-plugin.json`.
2. Stop Quasar and start it again.
3. Open **UI Plugins** in Quasar and look under **Load errors**. You need an admin account.
4. Check that your Quasar account has the **CanView** right. See [Permissions](Permissions).

### The Monitor page is empty for a server

- The page says "Nothing collected from this server yet"? Wait a minute. Quasar collects every 30 seconds.
- Check that the server is connected in Quasar. "No servers are connected." means that Quasar has none at the moment.
- Check that Monitor is turned on for that server.
- Is the server still loading? Monitor starts to measure 30 seconds after the world is ready.

### The page stops showing new data for a server after an update

The Magnetar plugin and the Quasar plugin must come from the same version. Update both, then restart Quasar and the server. See [Update](Install#update).

### Settings or buttons are missing on the page

Your Quasar account doesn't have the right for them. See [Permissions](Permissions#what-each-right-allows).

## Chat commands

### "You do not have permission to use that command."

Only admins can use that command. Players can use `!monitor howto`, `!monitor mine` and `!monitor test`.

### "Monitor is waiting for the game to be ready." or "Detail starts 30 seconds after the game is ready."

Wait 30 seconds after the world loads, then try again.

### "No background totals yet." or "There's no total to read right now."

Monitor makes a new total every 30 seconds. Wait, then try again. If it stays, type `!monitor detail grouped` to check that detail isn't off.

### `!monitor mine` says "None of your grids were in the latest total."

Your grids did no work in the last 30 seconds. A grid that does nothing costs nothing.

### `!monitor test` is refused

The reply says why:

| Reply | What to do |
|---|---|
| "You can test again in N s." | You tested a short time ago. Wait. |
| "Someone else just ran a test. Try again in N s." | Wait for the time it gives. |
| "Another measurement is running or just ran. Try again in N s." | Wait for the time it gives. |
| "The server is busy, and a test would add to that." | The server is too slow for a test now. Try when it is calmer. |
| "You can only test your own grids." | The grid belongs to someone else. |
| "No grid of yours has exactly that name. !monitor mine lists your grids." | Check the name, or sit in the grid and type `!monitor test`. Names are searched at most every 5 seconds. |
| "Another run is going, about N s left. Try again after it." | Wait until it ends. |
| "Sit at the controls of your grid, or name it" | Sit in the grid, or type its name after the command. |

### "--this needs you to be controlling a grid."

Sit at the controls of the grid, in a cockpit or a remote control, then try again.

### "--takeme" says "Leave your seat first."

Stand up from your seat, then try again. `--takeme=done` can say "Leave your seat first, then --takeme=done brings you back." It remembers the spot you came from, so stand up and type it again.

### "Who allocates isn't available on this server's .NET version."

This server can't count the memory that code uses up. **Who allocates** can't be turned on there. Quasar shows it as **n/a**. See [Not available](Advanced#not-available).

### A run is refused because another one is going

Only one [run](Glossary#run) can go at a time on a server. The reply says whose run it is and how long it has left. For example: "Player Two's grids run is going, about 25 s left. Try again after it." or "Monitor's own lag run is going, about 4 s left. Its result goes to the Incidents tab." Wait until it ends.

### An option is refused

Monitor refuses options it doesn't know, and options that don't fit the command. The reply says which one. See the options on [Commands](Commands#options).

### Replies show `*` marks

Quasar's **Chat** page and some Discord bots show the `**` and backtick marks as plain characters. The reply is still complete.

## Measuring

### Clusters are not timed

Here a cluster is a group of grids that move together in physics. The run goes on without them, and the reply says why. For example: "Clusters weren't timed, because the plugin P also changes StepWorldsParallel". It can also name a game method that is missing, or say that this game version does physics differently from what Monitor knows. `!monitor patches` shows which plugins change the game.

### `!monitor health` shows "Taken over" or "Unavailable"

Another plugin changed a part of the game that Monitor times, or a game update did. Monitor leaves out only those parts. Runs say when some numbers are too low because of this. The **Patches** tab lists the parts under **Calls Monitor can't time**.

After a game update, look for a newer Monitor. See [Install](Install#after-a-game-update).

### A run says "Only N% of measured time fitted in the tables"

The server had more objects than Monitor's tables hold in one run. The totals are right, but some rows are too low. Measure a smaller part with a filter, for example `--grid=ID` or `--player=NAME`.

### The `On` column shows `-`

No time was recorded for that row in that measurement.

### A thread change shows `#` and a number

The name isn't known yet. It appears when that object shows up in a normal list. See [Thread tracking](Thread-tracking#thread-changes).

## Alerts

### A spike right after a player joins is not an alert

That is a join hitch. It is normal. See [Join hitch](Join-hitch).

### No alert although the server lagged

Check these in order:

1. **Watch for lag** is on, under **What counts as lag** on the **Incidents** tab. Also, nobody typed `!monitor trigger off` since the server last restarted or Quasar last sent its settings.
2. The lag was long enough. By default, sim speed must stay below 0.90 for 5 seconds.
3. The server had recovered after the last alert. Sim speed must get above **Recovered above** (0.95 by default) before there can be another. So one long lag is one alert.
4. The wait after the last alert was over. By default that is 5 minutes.
5. No run was going at the time.
6. It was not one long frame just after a world save (2 seconds) or a player's spawn (15 seconds by default).

### Too many alerts

Under **What counts as lag**, do one or more of these:

- Lower **Sim speed under**.
- Raise **For this many seconds**.
- Raise **Recovered above**.
- Raise **At most every this many seconds**.

See [Settings](Settings#lag-settings).

### Discord gets no posts

1. Open the **Incidents** tab, then **Discord alerts**.
2. Read the panel. It says if this server has a webhook. It also says "Last post failed at" with the reason, or "Lag watching is off, so nothing will be posted."
3. Click **Send a test**. Turn **For all servers** on to test the shared webhook, or off to test this server's own.
4. If the test fails, do what the message says. All messages are on [Discord alerts](Discord-alerts#when-something-goes-wrong).
5. If the test works, there may have been no alert. See [No alert although the server lagged](#no-alert-although-the-server-lagged).

Quasar's log also has a line for a failed post. It starts with "Monitor could not post a Discord alert" and names the server.

### Two Discord messages for one lag event

Quasar has its own sim speed alerts. They and Monitor post in the same channel. Give Monitor its own channel.

## Logs

Monitor writes only errors and a few important lines to the logs, unless **Debug logs** is on. [Settings](Settings#history-and-logs) lists the lines that are always written.

Turn on **Debug logs** before you collect logs for a report:

1. Open the **Incidents** tab, then **History and logs**.
2. Turn on **Debug logs** and click **Save**.

For one server, `!monitor debug on` does the same until the server restarts, or until Quasar sends its settings again.

### "Monitor could not write history for SERVER in FOLDER."

Quasar could not write to that folder. The disk may be full, or Quasar may not have the rights to write there. Charts have a gap until it can write again. The line comes back every 10 minutes while the problem lasts.

### "Monitor's test post to the webhook for SERVER failed: ..."

**Send a test** didn't reach Discord. The line says what went wrong and what to do, for example "Monitor can't reach Discord. Check this machine's internet connection or the firewall." A test of the shared webhook says "the webhook for all servers".

### "Monitor could not read the saved runs in FOLDER, so they're missing from the Runs tab until Monitor starts again."

Quasar couldn't read that server's `runs` folder. Check that the disk is fine and Quasar may read the folder, then restart Quasar.

### "Monitor could not measure how fast the game thread's CPU cycles count, so "Not running" is not available. Everything else still works."

A warning in the server log, on Windows. Monitor couldn't match the game thread's CPU cycles to the clock when the world got ready, so [Not running](Advanced#not-running) can't be turned on until the server restarts.

### "Monitor could not set up the memory "Who allocates" needs, so it measures nothing until it's turned off and on again, which tries again, or the server restarts. Everything else still works."

An error in the server log, with the reason under it. Turning [Who allocates](Advanced#who-allocates) off and on again tries again.

### "Monitor could not read its settings"

This comes in three forms. In each, Discord alerts are off until the webhook is set again, and history is kept for 7 days for now, so nothing is deleted.

- "... so it's using defaults until it restarts. They won't be saved, so the file stays as it was." The file couldn't be opened, for example because another program holds it or Quasar may not read it. The file may be fine. Changes you make still apply, but aren't saved, and the log says "Monitor's settings changed but weren't saved, because the file on disk couldn't be read. Restart once that's fixed." Fix the cause and restart Quasar.
- "... so they're back to defaults. ... The old file is kept as settings.json.damaged-TIME." The file is damaged. The copy is next to it, in the `monitor` folder, and TIME is when it was made, in UTC, as year, month, day, hours, minutes and seconds. Set the settings again.
- "... and could not keep a copy, so they won't be saved over." The file is damaged and no copy could be made, so Monitor saves nothing over it, as in the first case, until Quasar restarts.

## Still stuck

Open an issue at https://github.com/buttheadbob/Monitor/issues. First turn on **Debug logs** and let the problem happen again. Then write down:

- the Monitor version and the Quasar version;
- Magnetar Legacy or Interim, and Windows or Linux;
- the exact message;
- the lines in the server log that start with "Monitor".

> **Careful:** Issues are public. Remove player names and server addresses before you post.

---

**Next:** [FAQ](FAQ) · **See also:** [Install](Install), [Settings](Settings), [Discord alerts](Discord-alerts)
