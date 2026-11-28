# Troubleshooting

Find the message or the problem you see, then follow the steps.

## Installing

### The Monitor page says "Monitor's server plugin isn't running on this server."

The Quasar part works, but that server does not run the Magnetar plugin.

1. Open that server's plugin list (in Quasar, or in MagnetarConfig under **Plugins**, **Hub**).
2. Turn on **Monitor**, from MagnetarHub or as a dev folder with `Monitor.xml`.
3. Restart the server.
4. If Monitor is already on, look in the server's log for a Monitor build error. Magnetar builds Monitor from source when the server starts, and a build error stops it from loading.

### There is no Monitor page in Quasar

1. Check that the `senx.monitor` folder is directly inside Quasar's `Plugins` folder, and contains `quasar-plugin.json`.
2. Restart Quasar.
3. Open Quasar's UI plugin settings page and look for a load error.
4. Check that your Quasar user has the **CanView** permission.

### The Monitor page is empty for a server

- Quasar collects every 30 seconds. Wait a minute.
- Check that the server is connected in Quasar.
- Check that the Magnetar plugin is installed on that server.
- Monitor starts measuring 30 seconds after the world is ready. A server that is still loading has nothing yet.

### The page stops showing new data for a server after an update

The Magnetar plugin and the Quasar plugin must come from the same version. Update both, then restart Quasar and the server.

## Chat commands

### "Monitor is waiting for the game to be ready." or "Detail starts 30 seconds after the game is ready."

Wait 30 seconds after the world loads, then try again.

### "No background totals yet." or "There's no total to read right now."

Background totals arrive every 30 seconds. Wait, then try again. Check that detail is not off: `!monitor detail grouped`.

### `!monitor mine` says "None of your grids were in the latest total."

Your grids did no work in the last 30 seconds. A grid that does nothing costs nothing.

### `!monitor test` is refused

The reply says why:

| Reply | What to do |
|---|---|
| "You can test again in N s." | Your own cooldown is not over. Wait. |
| "Someone else just ran a test. Try again in N s." | Wait for the time it gives. |
| "Another measurement is running or just ran. Try again in N s." | Another run is going, or just ended. Wait for the time it gives. |
| "The server is busy, and a test would add to that." | Sim speed is below the lowest sim speed for tests (0.80 by default). Try when the server is calmer. |
| "You can only test your own grids." | The grid belongs to someone else. |
| "No grid of yours has exactly that name. !monitor mine lists your grids." | Check the name, or sit in the grid and type `!monitor test`. Names are searched at most every 5 s. |
| "Another run is going, about N s left. Try again after it." | Rare: a run went on longer than Monitor expected. Wait until it ends. |
| "Sit at the controls of your grid, or name it" | You typed `!monitor test` without a name while not in a seat. |

### "--this needs you to be controlling a grid."

Sit at the controls of the grid (a cockpit or a remote control), then try again.

### "--takeme" says "Leave your seat first."

Stand up from your seat, then try again. `--takeme=done` says "Leave your seat first, then --takeme=done brings you back." It keeps the spot you came from, so stand up and run it again.

### "Who allocates isn't available on this server's .NET version."

The server's .NET runtime can't count the memory each thread allocates. Who allocates can't be turned on there, and Quasar shows it as n/a.

### A run is refused because another one is going

Only one run can go at a time on a server. The reply says whose run it is and how long it has left, for example "Player Two's grids run is going, about 25 s left. Try again after it." or "Monitor's own lag run is going, about 4 s left. Its result goes to the Incidents tab." Wait until it ends.

### An option is refused

Monitor refuses options it does not know, and options that do not fit the command. The reply says which. See the options table on [Commands](Commands#options).

### Discord replies from a bot show `*` marks

Some bots escape formatting, so the `**` and backtick marks show as plain characters instead of bold text and code. The reply is still readable.

## Measuring

### Clusters are not timed

The run still goes ahead without clusters, and the reply says why, for example "Clusters weren't timed, because the plugin P also changes StepWorldsParallel". The reply names the plugin, the game method that is missing, or that this game build's physics stepping differs from what Monitor has verified. `!monitor patches` shows which plugins patch the game.

### `!monitor health` shows "Taken over" or "Unavailable"

Another plugin rewrote some calls that Monitor times, or a game update changed them. Monitor skips only those parts, and everything else keeps working. Runs say when some numbers read low because of this. The **Patches** tab lists them under "Calls Monitor can't time".

### A run says "Only N% of measured time fitted in the tables"

The server had more objects than Monitor's tables hold in one run. Totals stay right, but some rows read low. Use a filter, for example `--grid=ID` or `--player=NAME`, to measure a smaller part.

### The `On` column shows `-`

No time was recorded for that row in that measurement.

### A thread change shows `#` and a number

The name is not known yet. It appears when that object shows up in a normal list. See [Thread tracking](Thread-tracking#thread-changes).

## Alerts

### A spike right after a player joins is not an alert

That is a join hitch. It is expected. See [Join hitch](Join-hitch).

### No alert although the server lagged

Check, in this order:

1. **Watch for lag** is ticked on the Incidents tab, and `!monitor trigger off` was not used since the server last restarted or Quasar last sent its settings.
2. The lag lasted long enough. By default sim speed must stay below 0.90 for 5 seconds.
3. The server recovered after the last trip. Monitor waits for sim speed to get above **Recovered above** (0.95 by default) before it can trip again, so one long stretch of lag is one alert.
4. The cooldown was over. By default it is 5 minutes after the last trip.
5. A run was not going at the time.
6. It was not a spike within 2 seconds of a save, or within the grace window after a spawn.

### Too many alerts

Lower **Sim speed under**, raise **For**, raise **Recovered above**, or raise **At most every**. See [Settings](Settings#lag-settings).

### Discord gets no posts

1. Check that **Watch for lag** is on. When it is off, the Discord panel says "Lag watching is off, so nothing will be posted."
2. Look for "Last post failed at ..." in the Discord panel. It says what went wrong, for example that the webhook no longer exists.
3. Click **Send a test** on the Incidents tab. Tick **For all servers** to test the shared webhook, or untick it to test this server's own.
4. Check that the URL is a Discord webhook address.
5. Check Quasar's log for a line that starts "Monitor could not post a Discord alert". It names the server.

### Two Discord messages for one lag event

Quasar's own sim speed alerts and Monitor post to the same channel. Give Monitor its own channel.

## Logs

Monitor writes only errors and a few important lines to the logs, unless **Debug logs** is on. That keeps the logs short.

These lines are always written, even with Debug logs off:

- notes on who asked Monitor to change a live server, such as a page or a plugin that starts a run, looks inside a method or audits patches. On the server they are at Info. On Quasar they are at Information, or at Warning when Quasar writes nothing lower, and at Error only when Quasar is set to write errors alone;
- warnings an admin must see, such as the call sites Monitor couldn't patch, other plugins being unable to reach Monitor, or on Torch, that the Profiler plugin is also installed;
- errors, such as "Could not patch X", when part of the game can't be measured.

[Settings](Settings#history-and-logs) lists them in full.

Turn on Debug logs before you collect logs for a report. It is on the **Incidents** tab under **History and logs**. On one server, `!monitor debug on` turns it on until the server restarts, or until Quasar sends its settings again.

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

Open an issue at https://github.com/buttheadbob/Monitor/issues. Turn on Debug logs first, then let the problem happen again. Include:

- the Monitor version and the Quasar version;
- Legacy or Interim, and Windows or Linux;
- the exact message, and the lines from the server log that start with "Monitor".

Remove player names and server addresses before you post.
