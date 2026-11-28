# FAQ

### Does Monitor slow down my server?

Very little, and Monitor shows how much. `!monitor status` shows what the always-on frame tree costs under "Own cost", and what background detail costs under "Detail timing". Background detail keeps each group's timing to about 2% of a frame: a group that costs more is sampled on its next turn.

Runs and `everything` time every call, so they cost more while they last. Every run reply says how much timing added.

### Does Monitor cause garbage collection pauses?

No. The measuring code keeps its data in arrays it allocates once, when the world is ready, and reuses for as long as the server runs, so its own work creates no garbage while it runs. The runtime itself can allocate a few hundred bytes to a few kilobytes on that thread once or twice in a day, which Monitor's day-long test allows for. Who allocates gets its arrays the first time you turn it on, and keeps them.

### Does Monitor write to the server's disk?

The Magnetar plugin writes no files of its own. On a standalone Magnetar server, Magnetar keeps the state that plugins share in its `PluginState` folder (`records.json` and `owner.lock`), because Monitor offers its API to other plugins there. Quasar writes history to its own `monitor` folder.

### Do I need Quasar?

No. Without Quasar, every chat command works and the server keeps about one hour of history in memory. Quasar adds charts, history for up to 7 days, incidents, Discord alerts and the All servers view.

### Does it work on Linux?

Monitor is built for Magnetar Interim servers on Linux, and for Legacy and Interim on Windows. On Linux it reads the game thread's CPU time with the system calls the README's security notes list.

### Does it work with Torch?

A Torch build exists as source code, but it is not supported and gets no new features. Quasar and Magnetar are the supported platforms.

### Which number should I look at first?

**Main**. It is time on the game thread, and only that time slows a frame. Then look at **Frame**, its share of the frame. See [Thread tracking](Thread-tracking).

### Why does a grid show more Work than a whole frame?

Work is added up over all worker threads, which run at the same time. Eight workers each busy for 3 ms make 24 ms of Work in one frame.

### What is the difference between background numbers and a run?

Background numbers measure one group of related work at a time, for almost no cost. They are good for trends. A run times every call for a few seconds. It is exact, and it is the way to find what causes lag.

### Why do the lists in `diagnose` add up to more than the frame?

Some lists overlap. A script that runs on its own schedule is run by the game's script component, so its time is in "Top scripts" and not in its grid's row. Players and factions are another way to group the same grids. Compare rows inside one list, not across lists. See [Lag from a slow script](Lag-slow-script#a-script-is-not-counted-in-its-grid).

### Why was a long freeze not reported?

It was probably a join hitch, a spike right after a world save, or it came during the cooldown after an earlier trip. See [Troubleshooting](Troubleshooting#no-alert-although-the-server-lagged).

### Can players see other players' grids?

No. `!monitor mine` and `!monitor test` show only the player's own grids. A rank is a number such as "12/340", with no names.

### Can players lag the server with `!monitor test`?

Tests are limited: 5 seconds each, once every 10 minutes per player, a 1-minute gap between any two runs on the server, and no tests below sim speed 0.80. Admins can change these limits or turn the command off.

### Does Monitor collect IP addresses?

No.

### Is the Discord webhook address safe?

Monitor never shows it on a page and never writes it to a log. It is stored in Quasar's `monitor/settings.json`, so protect that file. Posts always go to `discord.com`: only the webhook's id, token and thread are taken from the address.

### Does Monitor still work after a game update?

Yes. A changed method is skipped and everything else keeps working, and `!monitor health` lists what was skipped. Developers check every patch site against the new game build with PatchCheck, a separate tool that does this without running a server, as [Install](Install#after-a-game-update) says.

### Can I use Monitor's data in my own plugin?

Yes. A Quasar plugin uses the API directly, and a server plugin on Magnetar asks through PluginSdk's message channel. See [API](API).

### Where do I report a bug?

At https://github.com/buttheadbob/Monitor/issues. See [Troubleshooting](Troubleshooting#still-stuck) for what to include.
