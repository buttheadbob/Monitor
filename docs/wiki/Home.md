# Monitor

**In short:** Monitor shows what slows down a Space Engineers dedicated server. It tells you which grids, blocks, scripts, mods and players use the most time, while the server runs.

You don't need to know anything about programming to use it. If you can open a web page and read a table, you can find the cause of most lag.

![Quasar with Monitor open. Monitor is in the menu on the left. The page shows a sim speed gauge, tiles with numbers, a notice that Monitor noticed lag, and a chart of coloured bands.](images/quasar-menu.png)

*Monitor is a page inside Quasar, the web page you manage your servers with. This is a test server.*

## Where do you want to start?

| I want to… | Go to |
|---|---|
| Understand what lag is, in plain words | [What lag is](Lag-explained) |
| Put Monitor on my servers | [Install](Install) |
| Try it for the first time | [Quick start](Quick-start) |
| Find out why my server lags right now | [Find lag: start here](Find-lag) |
| Find out why it lagged last night | [Lag that comes and goes](Lag-comes-and-goes) |
| Get a message in Discord when it lags | [Discord alerts](Discord-alerts) |
| Check my own ship. I'm a player, not an admin | [Check your own grids](Lag-your-own-grids) |
| See everything Monitor can do | [All features](Features) |
| Look up a word I don't know | [Glossary](Glossary) |
| Use Monitor's numbers in my own plugin | [API](API) |
| Fix a problem with Monitor itself | [Troubleshooting](Troubleshooting) |

## The two parts of Monitor

| Part | Where it runs | What it does |
|---|---|---|
| Magnetar plugin | On each game server. [Magnetar](Glossary#magnetar) is the program that loads plugins into the server. | Measures the server. Notices lag. Answers the chat commands that start with `!monitor`. |
| Quasar plugin | In [Quasar](Glossary#quasar), the web page that manages your servers | Keeps the history. Draws the charts. Saves the evidence of lag. Posts to Discord. |

Use both when you can. The Magnetar plugin also works alone: then you use the chat commands, and the server remembers about the last hour.

## What you can find out

- **Is the server healthy?** One look at the [Overview tab](Reading-the-pages#overview).
- **Which part of the game uses the time?** Physics, grids, scripts, plugins and more, side by side.
- **Whose grid, script or mod is it?** Lists with names, owners and factions. The biggest is at the top.
- **When did it start, and what changed?** Charts over time, with a mark for each restart, save, and mod or plugin change.
- **What happened while I was asleep?** Monitor notices lag by itself, measures it, and keeps the evidence.

[All features](Features) lists everything, with the place to find it.

## Status and links

Monitor is a pre-release. Quasar and Magnetar are the supported platforms. A build for Torch exists as source code, but it isn't supported.

- Source code: https://github.com/buttheadbob/Monitor
- Report a problem: https://github.com/buttheadbob/Monitor/issues
- License: MIT

---

**Next:** [What lag is](Lag-explained) · **See also:** [Install](Install), [Quick start](Quick-start)
