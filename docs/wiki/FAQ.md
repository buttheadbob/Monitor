# FAQ

**In short:** short answers to common questions about Monitor. Is your problem a message or an error? Then use [Troubleshooting](Troubleshooting).

## On this page

- [What it costs your server](#what-it-costs-your-server)
- [What you need](#what-you-need)
- [Reading the numbers](#reading-the-numbers)
- [Players](#players)
- [Privacy and safety](#privacy-and-safety)
- [Updates, plugins and help](#updates-plugins-and-help)

## What it costs your server

### Does Monitor slow down my server?

Very little, and Monitor shows you how much. Type `!monitor status`. **Own cost** is what the measuring that is always on costs. **Detail timing** is what the background detail costs. Monitor aims to keep that to about 2% of a [frame](Glossary#frame).

A [run](Glossary#run) times every call, so it costs more while it goes. Every run says how much it added. The setting `everything` also times every call, all the time.

### Does Monitor cause garbage collection pauses?

No. A garbage collection is when .NET stops the game for a moment to clean up memory. Monitor sets its memory aside once, when the world is ready, and uses it again and again. So its measuring makes nothing to clean up.

<details>
<summary>The exact limits</summary>

The .NET runtime itself can allocate a few hundred bytes to a few kilobytes on that thread once or twice in a day. Monitor's day-long test allows for that. **Who allocates** gets its memory the first time you turn it on, and keeps it.

</details>

### Does Monitor write to the server's disk?

The Magnetar plugin writes no files of its own. On a server that isn't part of a Quasar cluster, Magnetar keeps two small files in its `PluginState` folder, `records.json` and `owner.lock`, because other plugins can ask Monitor for data.

Quasar writes the history to the `monitor` folder in its data folder.

## What you need

### Do I need Quasar?

No. Without Quasar every chat command works, and the server keeps about one hour of history in memory.

With Quasar you also get the Monitor page with charts, up to 7 days of history, [incidents](Lag-alerts-and-incidents), [Discord alerts](Discord-alerts), the [All servers view](All-servers-view) and, for a cluster, the [Universe view](Universe-view).

### Can I install it from MagnetarHub or QuasarHub?

No. Monitor isn't listed there. [Install](Install) shows how to install it from its source files.

### Does it work on Linux?

Yes, with Magnetar Interim. On Windows it works with Legacy and Interim.

### Does it work with Torch?

There is a Torch version as source code, but it isn't supported and gets no new features. Use Quasar and Magnetar.

## Reading the numbers

### Which number should I look at first?

**Main**. It is time on the [game thread](Glossary#game-thread), and time there is what slows the game. Then look at **Frame**, its share of the frame. See [Thread tracking](Thread-tracking).

### Why does a grid show more Work than a whole frame?

**Work** is added up over all worker threads, which run at the same time. Eight workers that are each busy for 3 ms make 24 ms of Work in one frame.

### What is the difference between background numbers and a run?

| Background numbers | A run |
|---|---|
| Measured all the time | You start it, or Monitor does when it notices lag |
| One group of related work at a time | Every call, for a few seconds |
| Cost almost nothing | Costs more while it goes |
| Good to see what changes over days | Exact. Good to find what causes lag |

### Why do the lists in `diagnose` add up to more than the frame?

Some lists count the same time in another way. Players and factions, for example, group the same grids again. Compare rows inside one list, not between lists.

A script is also not counted in its grid. See [Lag from a slow script](Lag-slow-script#a-script-is-not-counted-in-its-grid).

### Why was a long freeze not reported?

It was probably one of these:

- a [join hitch](Join-hitch);
- a long frame just after a world save;
- a freeze in the 5 minutes after an earlier alert.

See [Troubleshooting](Troubleshooting#no-alert-although-the-server-lagged).

## Players

### Can players see other players' grids?

No. `!monitor mine` and `!monitor test` show only the player's own grids. A rank such as "12/340" has no names.

### Can players lag the server with `!monitor test`?

Tests are limited. By default:

- a test lasts 5 seconds;
- a player can test once every 10 minutes;
- after one player's test, everyone waits 1 minute for the next test;
- there are no tests while sim speed is below 0.80.

Admins can change these limits, apart from the 1 minute, or turn the command off. See [Settings](Settings#player-settings).

### Who can see the Monitor page?

Everyone who has a role in Quasar. See [Permissions](Permissions).

## Privacy and safety

### Does Monitor collect IP addresses?

No.

### Is the Discord webhook address safe?

Monitor never shows it on a page and never writes it to a log. It is in `settings.json` in the `monitor` folder in Quasar's data folder, so keep that file private. Posts always go to `discord.com`.

## Updates, plugins and help

### Does Monitor still work after a game update?

Yes. If the game changed a part that Monitor times, Monitor leaves out that part and measures the rest. `!monitor health` lists what it left out. See [Install](Install#after-a-game-update).

### Can I use Monitor's data in my own plugin?

Yes, in a Quasar plugin and in a Magnetar plugin. See [API](API).

### Where do I report a bug?

At https://github.com/buttheadbob/Monitor/issues. See [Troubleshooting](Troubleshooting#still-stuck) for what to write.

---

**Next:** [Troubleshooting](Troubleshooting) · **See also:** [Glossary](Glossary), [Comparison](Comparison), [Install](Install)
