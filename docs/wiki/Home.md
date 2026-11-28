# Monitor

Monitor shows what slows down a Space Engineers dedicated server.

It measures the server while the server runs, and it keeps working during the worst lag. It tells you which grids, blocks, scripts, mods and players cost the most time.

![The Monitor page in Quasar, Overview tab, with made-up data](images/overview.png)

*The Overview tab in Quasar. The top row shows sim speed, the free time in each frame, frame times and players. The charts below show what uses the frame over time. All data in this picture is made up.*

## The two parts

| Part | Where it runs | What it does |
|---|---|---|
| Magnetar plugin | On each server that uses the Magnetar plugin loader | Measures the server. Answers chat commands. Notices lag. |
| Quasar plugin | In the Quasar server manager | Keeps history. Draws charts. Opens incidents. Sends Discord alerts. Shows all servers on one page. |

You can use the Magnetar plugin alone. Then all chat commands work, and the server keeps about one hour of history in memory. With Quasar you also get charts, history for up to 7 days, incidents and alerts.

## Status

Pre-release.

A Torch build exists as source code, but it is not supported. Quasar and Magnetar are the supported platforms.

## Find lag

Start with [Find lag](Find-lag). It shows the method, step by step, with real replies. Then pick the page that matches what you see:

| What you see | Page |
|---|---|
| A script at the top, or a stutter every few seconds | [Lag from a slow script](Lag-slow-script) |
| A grid or a player at the top | [Lag from a grid or a player](Lag-slow-grid) |
| A mod or a plugin at the top | [Lag from a mod or a plugin](Lag-mod-or-plugin) |
| Physics is the biggest part of the frame | [Lag from physics](Lag-physics) |
| Players rubberband and sim speed is 1.00 | [Lag from the network](Lag-network) |
| Short freezes with long frames in between | [Lag from memory and garbage collection](Lag-memory-and-gc) |
| It lags only sometimes, or at night | [Lag that comes and goes](Lag-comes-and-goes) |
| You want to see inside one method | [Look inside a method](Lag-look-inside) |
| You want to see everything over time | [The full charts](Lag-full-charts) |
| You are a player | [Check your own grids](Lag-your-own-grids) |

## Examples

Worked examples, with replies and pictures, for every feature:

| Page | Shows |
|---|---|
| [Find laggy grids and players](Example-grids-and-players) | Every option of the list commands, `top`, the Costs tab and the Entities page. |
| [Track a mod or a plugin](Example-mods-and-plugins) | Finding a slow mod or plugin, and following it over time. |
| [Find which method call is slow](Example-method-calls) | Look inside a method, the Inside tab, and patch audits. |
| [Set it up, and every option](Example-setup-and-options) | Every setting, in Quasar and in chat. |
| [A tour of the Monitor page](Example-quasar-tour) | Every tab, with something to try on each. |

## Pages in this wiki

| Page | Read it when you want to |
|---|---|
| [Install](Install) | Install Monitor in Quasar and on your Magnetar servers. |
| [Quick start](Quick-start) | Find out what is slow in five minutes. |
| [Find lag](Find-lag) | Learn the method for finding any kind of lag, with examples. |
| [Commands](Commands) | See every chat command, with examples of the replies. |
| [Reading the pages](Reading-the-pages) | Understand each tab of the Monitor page in Quasar. |
| [Lag alerts and incidents](Lag-alerts-and-incidents) | Learn how Monitor notices lag, and what it keeps as evidence. |
| [Join hitch](Join-hitch) | Learn why a long frame after a player joins is not an alert. |
| [Thread tracking](Thread-tracking) | Learn what Main, Worker and Mixed mean. |
| [All servers view](All-servers-view) | Watch every server on one page. |
| [Settings](Settings) | Change what counts as lag, what players can run, and how much history to keep. |
| [Advanced](Advanced) | Find out why frames are slow when no list shows a cause, and which code makes memory garbage. |
| [API](API) | Use Monitor's data from your own plugin. |
| [Troubleshooting](Troubleshooting) | Fix a problem. |
| [Comparison](Comparison) | See everything Monitor does on one page, and how it sits beside Quasar's own monitoring. |
| [FAQ](FAQ) | Find short answers to common questions. |
| [Glossary](Glossary) | Look up a word. |

## Links

- Source code: https://github.com/buttheadbob/Monitor
- Issues: https://github.com/buttheadbob/Monitor/issues
- License: MIT
