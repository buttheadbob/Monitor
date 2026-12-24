# Quick start

**In short:** your first five minutes with Monitor. You check whether the server is fine, find what is slow if it isn't, and turn on alerts.

You need Monitor on your server first. See [Install](Install). Monitor starts to measure 30 seconds after the world is ready. You don't have to set anything up.

## On this page

- [Three words to know](#three-words-to-know)
- [Minute 1: open the page](#minute-1-open-the-page)
- [Minute 2: is the server fine?](#minute-2-is-the-server-fine)
- [Minute 3: find what is slow](#minute-3-find-what-is-slow)
- [Minute 4: look back in time](#minute-4-look-back-in-time)
- [Minute 5: get alerts](#minute-5-get-alerts)
- [Only chat, no Quasar](#only-chat-no-quasar)
- [For players: test your own grids](#for-players-test-your-own-grids)

## Three words to know

- **Frame:** one step of the game. A healthy server makes 60 frames each second, so each frame has 16.67 ms.
- **Sim speed:** how fast the game runs. 1.00 is full speed. At 0.50 everything happens at half speed.
- **Main:** time on the game thread. The game thread does the frame's work in order, so time there can slow the game. See [Thread tracking](Thread-tracking).

## Minute 1: open the page

1. Open Quasar in your browser.
2. Click **Monitor** in the menu on the left.
3. Pick your server under **Server**.
4. Pick how far back to look under **Range**.

![The top of the Monitor page: Server, Range, Live, Full charts and a row of tabs from Overview to Runs](images/page-header.png)

*The controls at the top of the page, on a test server.*

## Minute 2: is the server fine?

Look at the **Overview** tab. Read two numbers first:

| Number | Fine | Look closer |
|---|---|---|
| Sim speed | 1.00, or very near it | It stays below 0.90 |
| Frame p99: 99 of 100 frames are faster than this | Under 16.67 ms | Over 16.67 ms |

This server is not fine:

![The Overview tab with sim speed 0.75, frame p99 47.5 ms, and a notice that Monitor noticed lag and it hasn't recovered yet](images/overview-lag.png)

*A test server during lag. The notice at the top has an **Open incident** button.*

When Monitor notices lag, click **Open incident** in the notice. You see what Monitor measured when the lag began.

In chat, `!monitor status` shows the same kind of numbers.

## Minute 3: find what is slow

A **run** times everything on the server for a few seconds, then lists what cost the most.

1. Wait until the server lags. A run shows only what happens while it goes.
2. Open the **Runs** tab.
3. Leave the form as it is and click **Start run**.
4. Wait for the result, then look at the top of each list.

![The Runs tab with the form for a run, the Start run button, and a list of saved runs](images/runs-start.png)

*The form on a test server. **Seconds** is how long the run lasts.*

Look at the **Main ms/f** column first. Then go to the page that fits what is at the top:

| At the top | Read |
|---|---|
| A script | [Lag from a slow script](Lag-slow-script) |
| A grid | [Lag from a grid or a player](Lag-slow-grid) |
| A mod or a plugin | [Lag from a mod or a plugin](Lag-mod-or-plugin) |
| Physics | [Lag from physics](Lag-physics) |
| Nothing stands out | [Find lag](Find-lag) |

> **Tip:** You need the right to control servers to start a run. See [Permissions](Permissions).

## Minute 4: look back in time

The lag was last night? Open the **Incidents** tab. Monitor keeps an **incident** for each time it noticed lag, with what it measured.

![The Incidents tab with a list of four incidents: when each began, what set it off, how long it lasted and the lowest sim speed](images/incidents.png)

*Four incidents on a test server. Click **View** to open one.*

See [Lag alerts and incidents](Lag-alerts-and-incidents) for how to read one.

## Minute 5: get alerts

Monitor can write to a Discord channel when the server lags. You don't need a bot. Follow [Discord alerts](Discord-alerts).

Online admins also get a chat message in the game. That is on by default.

## Only chat, no Quasar

You can find the cause with chat commands alone. You must be an admin in the game.

1. Type `!monitor status`. You see sim speed, frame times and world counts.
2. If the server lags, type `!monitor diagnose`. Monitor times everything for 10 seconds, then shows the top of every list.
3. Look at **Main** in each list, then look closer with one of these:

| At the top of the reply | Type | To see |
|---|---|---|
| One grid | `!monitor grids --details` | Its owner and faction |
| One block type | `!monitor blocks` | Which blocks |
| A player | `!monitor grids --player=NAME` | That player's grids |
| A mod | `!monitor mods` | Each mod's parts |
| A script | `!monitor scripts` | Which programmable blocks |
| Physics | `!monitor physics` | The costliest groups of grids that are near each other |

![Quasar's Chat page with the end of a reply to !monitor diagnose, listing the top mods and plugins and the top physics clusters](images/chat-diagnose.png)

*The end of a `!monitor diagnose` reply on a test server, seen in Quasar's Chat page.*

All commands are on [Commands](Commands). `!monitor howto` shows a short help text in the game.

## For players: test your own grids

You don't have to be an admin for these two.

1. Type `!monitor mine`. You see your 10 costliest grids. A rank such as "12/340" means that 11 of 340 grids cost more.
2. Sit at the controls of a grid and type `!monitor test`. Or give its name: `!monitor test My Miner`.

Monitor times your grid for 5 seconds, then lists its block types, its costliest blocks and its scripts.

By default you can test once every 10 minutes, only your own grids, and only while sim speed is 0.80 or higher. An admin can change this or turn it off. See [Check your own grids](Lag-your-own-grids).

---

**Next:** [Find lag](Find-lag) · **See also:** [Reading the pages](Reading-the-pages), [Discord alerts](Discord-alerts), [Commands](Commands)
